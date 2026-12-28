using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Sandbox;
using Sandbox.Rendering;

namespace SpellVfx;

public sealed partial class ClientVfxSystem
{
	[ConVar( "spellvfx_gpu_particles" )]
	public static bool UseGpuParticles { get; set; } = true;

	[ConVar( "spellvfx_gpu_stage" )]
	public static int GpuParticlesStage { get; set; } = 0; // 0 = AfterTransparent, 1 = AfterOpaque

	private const int MaxSparkDrawCameras = 4;
	private const int MaxSparkSubsteps = 1024;
	private const int MaxGpuSparkSpawnPerFrame = MaxAdditiveParticles * 4;
	private const int GpuSparkThreadGroupSize = 64;

	private const int SparkModeImpact = 0;
	private const int SparkModeZone = 1;
	private const int SparkModeFireHit = 2;
	private const int SparkModeFireDash = 3;
	private const int SparkModeFireAura = 4;

	private const int CsModeClearAll = 0;
	private const int CsModeSpawn = 1;
	private const int CsModeSimulate = 2;
	private const int CsModePrepareCamera = 3;
	private const int CsModeBuildCamera = 4;

	[StructLayout( LayoutKind.Sequential )]
	private struct GpuSparkParticle
	{
		public Vector4 PositionAndAge;  // xyz = position (or aura-local pos), w = age
		public Vector4 VelocityAndLife; // xyz = velocity (or aura-local vel), w = life
		public Vector4 OriginAndSeed;   // xyz = burstOrigin, w = noiseSeed
		public Vector4 CurlAndScale;    // xyz = curlOffset, w = scale (or auraIndex in Mode 4)
		public Vector4 SizeAndAlpha;    // x = sizeX, y = sizeY, z = alpha, w = alive (0/1)
		public Vector4 Params;          // x = drag, y = baseSize, z = startTime, w = gravityDown (or buoy-grav)
		public Vector4 Extra;           // x = mode (0..4), y = curlStrength, z = secondaryFlag, w = auraGeneration
	}

	[StructLayout( LayoutKind.Sequential )]
	private struct GpuAuraAnchor
	{
		public Vector4 PosePosAndScale;
		public Vector4 PoseRot;
		public Vector4 FollowPosAndScale;
		public Vector4 FollowRot;
		public Vector4 Meta; // x = visible (0/1), y = generation
	}

	[StructLayout( LayoutKind.Sequential )]
	private struct GpuSparkRenderInstance
	{
		public Vector4 CenterAndAlpha;
		public Vector4 RightAndSeed;
		public Vector4 UpAndUnused;
		public Vector4 ParticleData;
	}

	private struct SparkSubstep
	{
		public float Dt;
		public int SpawnOffset;
		public int SpawnCount;
	}

	private struct SparkCameraEntry
	{
		public CameraComponent Camera;
		public CommandList CommandList;
		public Stage Stage;
		public RenderAttributes Attributes;
		public int LastFrameSeen;
	}

	private ComputeShader _sparkComputeShader;
	private Material _sparkGpuMaterial;

	private GpuBuffer<GpuSparkParticle> _gpuSparks;
	private GpuBuffer<uint> _gpuSparkFreeIndices;
	private GpuBuffer<int> _gpuSparkFreeCount;
	private GpuBuffer<GpuSparkParticle> _gpuSparkSpawnQueue;
	private GpuBuffer<GpuAuraAnchor> _gpuAuraAnchors;
	private GpuBuffer<GpuSparkRenderInstance> _gpuSparkRenderInstances;
	private GpuBuffer<GpuBuffer.IndirectDrawArguments> _gpuSparkIndirectArgs;

	private readonly GpuSparkParticle[] _sparkSpawnStaging = new GpuSparkParticle[MaxGpuSparkSpawnPerFrame];
	private readonly GpuAuraAnchor[] _auraAnchorStaging = new GpuAuraAnchor[MaxFireAuraTargets];
	private readonly List<SparkSubstep> _sparkSubsteps = new( 16 );
	private readonly SparkCameraEntry[] _sparkCameraEntries = new SparkCameraEntry[MaxSparkDrawCameras];
	private readonly float[] _gpuSparkExpiries = new float[MaxAdditiveParticles];

	private static readonly ProfilingSampler SparkSimSampler = new( "SpellVfx.SparkComputeSim" );
	private static readonly ProfilingSampler SparkDrawSampler = new( "SpellVfx.SparkCameraDraw" );

	private CommandList _sparkSimCommandList;
	private CameraComponent _sparkSimCamera;
	private Stage _sparkSimStage;
	private int _sparkSpawnStagingCount;
	private int _sparkSubstepSpawnCursor;
	private bool _gpuSparkClearRequested;
	private bool _gpuSparkLastEnabled;
	private bool _gpuSparkInitialized;
	private int _gpuSparkLastReportedCount;
	private int _gpuSparkFrameCounter;
	private int _gpuSparkCpuCursor;
	private float _gpuSparkCpuClock;
	private bool _gpuSparkWarmupPending;

	private Stage DesiredGpuSparkStage => GpuParticlesStage == 1 ? Stage.AfterOpaque : Stage.AfterTransparent;

	private void InitializeGpuSparks()
	{
		if ( Application.IsHeadless || _gpuSparkInitialized )
			return;

		_sparkGpuMaterial = Manifest.FireSparkGpuMaterial;
		_sparkComputeShader = new ComputeShader( SpellVfxManifest.SparkComputeShaderPath );

		_gpuSparks = new GpuBuffer<GpuSparkParticle>( MaxAdditiveParticles, GpuBuffer.UsageFlags.Structured, "SpellVfx_Sparks" );
		_gpuSparkFreeIndices = new GpuBuffer<uint>( MaxAdditiveParticles, GpuBuffer.UsageFlags.Structured, "SpellVfx_SparkFreeIndices" );
		_gpuSparkFreeCount = new GpuBuffer<int>( 1, GpuBuffer.UsageFlags.Structured, "SpellVfx_SparkFreeCount" );
		_gpuSparkSpawnQueue = new GpuBuffer<GpuSparkParticle>( MaxGpuSparkSpawnPerFrame, GpuBuffer.UsageFlags.Structured, "SpellVfx_SparkSpawnQueue" );
		_gpuAuraAnchors = new GpuBuffer<GpuAuraAnchor>( MaxFireAuraTargets, GpuBuffer.UsageFlags.Structured, "SpellVfx_AuraAnchors" );
		_gpuSparkRenderInstances = new GpuBuffer<GpuSparkRenderInstance>( MaxAdditiveParticles, GpuBuffer.UsageFlags.Structured, "SpellVfx_SparkInstances" );
		_gpuSparkIndirectArgs = new GpuBuffer<GpuBuffer.IndirectDrawArguments>( 1,
			GpuBuffer.UsageFlags.Structured | GpuBuffer.UsageFlags.IndirectDrawArguments, "SpellVfx_SparkIndirectArgs" );

		_gpuSparkClearRequested = true;
		_gpuSparkLastEnabled = UseGpuParticles;
		_gpuSparkInitialized = true;
	}

	private void DisposeGpuSparks()
	{
		DetachAllGpuSparkCommandLists();

		_gpuSparks?.Dispose();
		_gpuSparkFreeIndices?.Dispose();
		_gpuSparkFreeCount?.Dispose();
		_gpuSparkSpawnQueue?.Dispose();
		_gpuAuraAnchors?.Dispose();
		_gpuSparkRenderInstances?.Dispose();
		_gpuSparkIndirectArgs?.Dispose();

		_gpuSparks = null;
		_gpuSparkFreeIndices = null;
		_gpuSparkFreeCount = null;
		_gpuSparkSpawnQueue = null;
		_gpuAuraAnchors = null;
		_gpuSparkRenderInstances = null;
		_gpuSparkIndirectArgs = null;
		_sparkComputeShader = null;
		_sparkGpuMaterial = null;
		_sparkSpawnStagingCount = 0;
		_sparkSubstepSpawnCursor = 0;
		_sparkSubsteps.Clear();
		_gpuSparkLastReportedCount = 0;
		_gpuSparkCpuCursor = 0;
		_gpuSparkCpuClock = 0f;
		_gpuSparkWarmupPending = false;
		Array.Clear( _gpuSparkExpiries );
		_gpuSparkInitialized = false;
	}

	private void DetachAllGpuSparkCommandLists()
	{
		if ( _sparkSimCamera.IsValid() && _sparkSimCommandList is not null )
		{
			_sparkSimCamera.RemoveCommandList( _sparkSimCommandList, _sparkSimStage );
		}
		_sparkSimCommandList = null;
		_sparkSimCamera = null;

		for ( int i = 0; i < _sparkCameraEntries.Length; i++ )
		{
			ref SparkCameraEntry entry = ref _sparkCameraEntries[i];
			if ( entry.Camera.IsValid() && entry.CommandList is not null )
			{
				entry.Camera.RemoveCommandList( entry.CommandList, entry.Stage );
			}
			entry = default;
		}
	}

	private void ResetGpuSparks()
	{
		_sparkSpawnStagingCount = 0;
		_sparkSubstepSpawnCursor = 0;
		_sparkSubsteps.Clear();
		_gpuSparkClearRequested = true;
		_gpuSparkLastReportedCount = 0;
		_gpuSparkCpuCursor = 0;
		_gpuSparkCpuClock = 0f;
		Array.Clear( _gpuSparkExpiries );
	}

	private void EnqueueGpuSpark( in GpuSparkParticle particle )
	{
		if ( !_gpuSparkInitialized || _sparkSpawnStagingCount >= MaxGpuSparkSpawnPerFrame )
			return;
		_sparkSpawnStaging[_sparkSpawnStagingCount++] = particle;
		// Mirror GPU FreeList saturation refusal with O(1) short-circuit when the pool is already full.
		if ( _gpuSparkLastReportedCount >= MaxAdditiveParticles )
			return;
		for ( int i = 0; i < _gpuSparkExpiries.Length; i++ )
		{
			int idx = (_gpuSparkCpuCursor + i) % _gpuSparkExpiries.Length;
			if ( _gpuSparkExpiries[idx] <= _gpuSparkCpuClock )
			{
				_gpuSparkExpiries[idx] = _gpuSparkCpuClock + particle.VelocityAndLife.w;
				_gpuSparkCpuCursor = (idx + 1) % _gpuSparkExpiries.Length;
				_gpuSparkLastReportedCount++;
				return;
			}
		}
		_gpuSparkLastReportedCount = MaxAdditiveParticles;
	}

	private void UpdateGpuSparkCpuCount( float dt )
	{
		_gpuSparkCpuClock += dt;
		int alive = 0;
		for ( int i = 0; i < _gpuSparkExpiries.Length; i++ )
		{
			if ( _gpuSparkExpiries[i] > _gpuSparkCpuClock )
				alive++;
		}
		_gpuSparkLastReportedCount = alive;
	}

	private void RecordGpuSparkSubstep( float dt )
	{
		if ( !UseGpuParticles && !_gpuSparkWarmupPending )
			return;
		if ( !_gpuSparkInitialized )
			return;

		int spawnCount = _sparkSpawnStagingCount - _sparkSubstepSpawnCursor;
		if ( dt <= 0f && spawnCount <= 0 )
			return;

		if ( _sparkSubsteps.Count < MaxSparkSubsteps )
		{
			_sparkSubsteps.Add( new SparkSubstep
			{
				Dt = dt,
				SpawnOffset = _sparkSubstepSpawnCursor,
				SpawnCount = spawnCount
			} );
			_sparkSubstepSpawnCursor = _sparkSpawnStagingCount;
		}

		if ( dt > 0f )
			UpdateGpuSparkCpuCount( dt );
	}

	private void SyncGpuSparksToggle()
	{
		if ( UseGpuParticles == _gpuSparkLastEnabled )
			return;

		_gpuSparkLastEnabled = UseGpuParticles;
		ClearPool( _sparkParticlePool );
		ResetGpuSparks();
		if ( !UseGpuParticles )
		{
			if ( _translucentRenderer is not null )
				_translucentRenderer.RenderingEnabled = true;
			DisposeGpuGeometry();
			DetachAllGpuSparkCommandLists();
		}
	}

	private void UpdateGpuSparks()
	{
		if ( Application.IsHeadless )
			return;

		if ( !_gpuSparkInitialized )
			InitializeGpuSparks();

		SyncGpuSparksToggle();
		bool runForWarmup = _gpuSparkWarmupPending;
		if ( (!UseGpuParticles && !runForWarmup) || _sparkComputeShader is null || _sparkGpuMaterial is null )
			return;

		Stage stage = DesiredGpuSparkStage;
		CameraComponent primaryCamera = Scene?.Camera;
		if ( !primaryCamera.IsValid() )
			return;

		_gpuSparkFrameCounter++;
		if ( _translucentRenderer is not null )
			_translucentRenderer.RenderingEnabled = !UseGpuParticles;
		UpdateAuraAnchorsStaging();
		EnsureSimCommandList( primaryCamera, stage );
		RecordSparkSimulation( _sparkSimCommandList );
		EnsurePrimaryCameraSlot( primaryCamera );

		// Attach draw command list to every enabled camera in the scene (slot 0 reserved for Scene.Camera).
		foreach ( CameraComponent cam in Scene.GetAllComponents<CameraComponent>() )
		{
			if ( !cam.IsValid() || !cam.Enabled || !cam.GameObject.Active )
				continue;

			int slot = GetOrAttachSparkCameraEntry( cam, stage, cam == primaryCamera );
			if ( slot < 0 )
				continue;

			_sparkCameraEntries[slot].LastFrameSeen = _gpuSparkFrameCounter;
			RecordSparkCameraDraw( ref _sparkCameraEntries[slot], slot );
		}

		// Detach stale camera entries.
		for ( int i = 0; i < _sparkCameraEntries.Length; i++ )
		{
			ref SparkCameraEntry entry = ref _sparkCameraEntries[i];
			if ( entry.CommandList is not null && entry.LastFrameSeen != _gpuSparkFrameCounter )
			{
				if ( entry.Camera.IsValid() )
					entry.Camera.RemoveCommandList( entry.CommandList, entry.Stage );
				entry = default;
			}
		}

		if ( runForWarmup && _warmupFramesRemaining <= 0 )
		{
			_gpuSparkWarmupPending = false;
			if ( !UseGpuParticles )
			{
				ResetGpuSparks();
				DetachAllGpuSparkCommandLists();
			}
		}
	}

	private void EnsureSimCommandList( CameraComponent camera, Stage stage )
	{
		if ( _sparkSimCamera == camera && _sparkSimCommandList is not null && _sparkSimStage == stage )
			return;

		if ( _sparkSimCamera.IsValid() && _sparkSimCommandList is not null )
		{
			_sparkSimCamera.RemoveCommandList( _sparkSimCommandList, _sparkSimStage );
		}

		_sparkSimCommandList = new CommandList( "SpellVfxSparkSim" );
		_sparkSimStage = stage;
		_sparkSimCamera = camera;
		// Priority -10 ensures simulation always runs before per-camera draw command lists (priority 0).
		camera.AddCommandList( _sparkSimCommandList, stage, -10 );
	}

	private void EnsurePrimaryCameraSlot( CameraComponent primaryCamera )
	{
		if ( _sparkCameraEntries[0].Camera == primaryCamera )
			return;

		// Purge stale/inactive entries first so free slots are reclaimed before demoting or evicting.
		for ( int i = 0; i < _sparkCameraEntries.Length; i++ )
		{
			ref SparkCameraEntry entry = ref _sparkCameraEntries[i];
			if ( entry.CommandList is not null && (!entry.Camera.IsValid() || !entry.Camera.Enabled || !entry.Camera.GameObject.Active) )
			{
				if ( entry.Camera.IsValid() )
					entry.Camera.RemoveCommandList( entry.CommandList, entry.Stage );
				entry = default;
			}
		}

		// If the new primary camera already occupies a secondary slot, swap entries without detaching CommandLists.
		for ( int i = 1; i < _sparkCameraEntries.Length; i++ )
		{
			if ( _sparkCameraEntries[i].Camera == primaryCamera )
			{
				SparkCameraEntry tmp = _sparkCameraEntries[0];
				_sparkCameraEntries[0] = _sparkCameraEntries[i];
				_sparkCameraEntries[i] = tmp;
				return;
			}
		}

		// Otherwise demote the old primary camera to a secondary slot, evicting the last secondary if all slots are full.
		if ( _sparkCameraEntries[0].CommandList is not null )
		{
			int targetSlot = -1;
			for ( int i = 1; i < _sparkCameraEntries.Length; i++ )
			{
				if ( _sparkCameraEntries[i].CommandList is null )
				{
					targetSlot = i;
					break;
				}
			}

			if ( targetSlot < 0 )
			{
				targetSlot = _sparkCameraEntries.Length - 1;
				ref SparkCameraEntry evicted = ref _sparkCameraEntries[targetSlot];
				if ( evicted.Camera.IsValid() && evicted.CommandList is not null )
					evicted.Camera.RemoveCommandList( evicted.CommandList, evicted.Stage );
				evicted = default;
			}

			_sparkCameraEntries[targetSlot] = _sparkCameraEntries[0];
			_sparkCameraEntries[0] = default;
		}
	}

	private int GetOrAttachSparkCameraEntry( CameraComponent camera, Stage stage, bool isPrimary )
	{
		if ( isPrimary )
		{
			ref SparkCameraEntry primaryEntry = ref _sparkCameraEntries[0];
			if ( primaryEntry.Camera == camera && primaryEntry.CommandList is not null )
			{
				if ( primaryEntry.Stage != stage )
				{
					camera.RemoveCommandList( primaryEntry.CommandList, primaryEntry.Stage );
					primaryEntry.Stage = stage;
					camera.AddCommandList( primaryEntry.CommandList, stage, 0 );
				}
				return 0;
			}

			var primaryCmd = new CommandList( "SpellVfxSparkDraw_0" );
			camera.AddCommandList( primaryCmd, stage, 0 );
			primaryEntry = new SparkCameraEntry
			{
				Camera = camera,
				CommandList = primaryCmd,
				Stage = stage,
				Attributes = new RenderAttributes(),
				LastFrameSeen = _gpuSparkFrameCounter
			};
			return 0;
		}

		int freeSlot = -1;
		for ( int i = 1; i < _sparkCameraEntries.Length; i++ )
		{
			ref SparkCameraEntry entry = ref _sparkCameraEntries[i];
			if ( entry.Camera == camera )
			{
				if ( entry.Stage != stage && entry.CommandList is not null )
				{
					camera.RemoveCommandList( entry.CommandList, entry.Stage );
					entry.Stage = stage;
					camera.AddCommandList( entry.CommandList, stage, 0 );
				}
				return i;
			}
			if ( entry.CommandList is null && freeSlot < 0 )
				freeSlot = i;
		}

		if ( freeSlot < 0 )
			return -1;

		var cmd = new CommandList( $"SpellVfxSparkDraw_{freeSlot}" );
		camera.AddCommandList( cmd, stage, 0 );
		_sparkCameraEntries[freeSlot] = new SparkCameraEntry
		{
			Camera = camera,
			CommandList = cmd,
			Stage = stage,
			Attributes = new RenderAttributes(),
			LastFrameSeen = _gpuSparkFrameCounter
		};
		return freeSlot;
	}

	private void UpdateAuraAnchorsStaging()
	{
		int count = Math.Min( _fireAuras.Length, _auraAnchorStaging.Length );
		for ( int i = 0; i < count; i++ )
		{
			ref readonly FireAuraSlot aura = ref _fireAuras[i];
			bool valid = aura.Visible && aura.DistanceTier == SpellVfxDistanceTier.NearFull && aura.Target.IsValid() && aura.Target.Active;
			Rotation poseRot = aura.Pose.Rotation;
			Rotation followRot = aura.FollowPose.Rotation;
			_auraAnchorStaging[i] = new GpuAuraAnchor
			{
				PosePosAndScale = new Vector4( aura.Pose.Position.x, aura.Pose.Position.y, aura.Pose.Position.z, aura.Pose.UniformScale ),
				PoseRot = new Vector4( poseRot.x, poseRot.y, poseRot.z, poseRot.w ),
				FollowPosAndScale = new Vector4( aura.FollowPose.Position.x, aura.FollowPose.Position.y, aura.FollowPose.Position.z, aura.FollowPose.UniformScale ),
				FollowRot = new Vector4( followRot.x, followRot.y, followRot.z, followRot.w ),
				Meta = new Vector4( valid ? 1f : 0f, aura.Generation, 0f, 0f )
			};
		}
	}

	private void BindSharedSparkComputeBuffers( CommandList.AttributeAccess attrs )
	{
		attrs.Set( "SparkParticles", _gpuSparks );
		attrs.Set( "SparkFreeIndices", _gpuSparkFreeIndices );
		attrs.Set( "SparkFreeCount", _gpuSparkFreeCount );
		attrs.Set( "SparkSpawnRequests", _gpuSparkSpawnQueue );
		attrs.Set( "AuraAnchors", _gpuAuraAnchors );
		attrs.Set( "SparkInstances", _gpuSparkRenderInstances );
		attrs.Set( "SparkIndirectArgs", _gpuSparkIndirectArgs );
		attrs.Set( "MaxSparks", MaxAdditiveParticles );
	}

	private void RecordSparkSimulation( CommandList cmd )
	{
		cmd.Reset();
		if ( !_gpuSparkClearRequested && _sparkSubsteps.Count == 0 )
			return;

		using ( cmd.ProfileScope( SparkSimSampler ) )
		{
			CommandList.AttributeAccess attrs = cmd.Attributes;
			BindSharedSparkComputeBuffers( attrs );

			int simGroups = (MaxAdditiveParticles + GpuSparkThreadGroupSize - 1) / GpuSparkThreadGroupSize;

			if ( _gpuSparkClearRequested )
			{
				attrs.Set( "DispatchMode", CsModeClearAll );
				cmd.DispatchCompute( _sparkComputeShader, simGroups, 1, 1 );
				cmd.UavBarrier( _gpuSparks );
				cmd.UavBarrier( _gpuSparkFreeIndices );
				cmd.UavBarrier( _gpuSparkFreeCount );
				_gpuSparkClearRequested = false;
			}

			if ( _sparkSpawnStagingCount > 0 )
			{
				_gpuSparkSpawnQueue.SetData( _sparkSpawnStaging.AsSpan( 0, _sparkSpawnStagingCount ), 0 );
			}

			for ( int i = 0; i < _sparkSubsteps.Count; i++ )
			{
				SparkSubstep step = _sparkSubsteps[i];
				if ( step.SpawnCount > 0 )
				{
					int spawnGroups = (step.SpawnCount + GpuSparkThreadGroupSize - 1) / GpuSparkThreadGroupSize;
					attrs.Set( "DispatchMode", CsModeSpawn );
					attrs.Set( "SpawnOffset", step.SpawnOffset );
					attrs.Set( "SpawnCount", step.SpawnCount );
					cmd.DispatchCompute( _sparkComputeShader, spawnGroups, 1, 1 );
					cmd.UavBarrier( _gpuSparks );
					cmd.UavBarrier( _gpuSparkFreeCount );
				}

				if ( step.Dt > 0f )
				{
					attrs.Set( "DispatchMode", CsModeSimulate );
					attrs.Set( "StepDt", step.Dt );
					cmd.DispatchCompute( _sparkComputeShader, simGroups, 1, 1 );
					cmd.UavBarrier( _gpuSparks );
					cmd.UavBarrier( _gpuSparkFreeIndices );
					cmd.UavBarrier( _gpuSparkFreeCount );
				}
			}
		}

		// Clear staging immediately after recording so simulation NEVER advances twice.
		_sparkSubsteps.Clear();
		_sparkSpawnStagingCount = 0;
		_sparkSubstepSpawnCursor = 0;
	}

	private void RecordSparkCameraDraw( ref SparkCameraEntry entry, int cameraSlot )
	{
		CommandList cmd = entry.CommandList;
		CameraComponent camera = entry.Camera;
		cmd.Reset();

		using ( cmd.ProfileScope( SparkDrawSampler ) )
		{
			_gpuAuraAnchors.SetData( _auraAnchorStaging.AsSpan( 0, _auraAnchorStaging.Length ), 0 );

			CommandList.AttributeAccess csAttrs = cmd.Attributes;
			BindSharedSparkComputeBuffers( csAttrs );

			Rotation camRot = camera.WorldRotation;
			csAttrs.Set( "CameraPos", camera.WorldPosition );
			csAttrs.Set( "CameraFwd", camRot.Forward );
			csAttrs.Set( "CameraRight", camRot.Right );

			csAttrs.Set( "DispatchMode", CsModePrepareCamera );
			cmd.DispatchCompute( _sparkComputeShader, 1, 1, 1 );
			cmd.UavBarrier( _gpuSparkIndirectArgs );

			int buildGroups = (MaxAdditiveParticles + GpuSparkThreadGroupSize - 1) / GpuSparkThreadGroupSize;
			csAttrs.Set( "DispatchMode", CsModeBuildCamera );
			cmd.DispatchCompute( _sparkComputeShader, buildGroups, 1, 1 );
			cmd.UavBarrier( _gpuSparkRenderInstances );
			cmd.ResourceBarrierTransition( _gpuSparkIndirectArgs, ResourceState.IndirectArgument );

			entry.Attributes.Set( "SparkInstances", _gpuSparkRenderInstances );
			if ( UseGpuParticles )
			{
				RecordUnifiedTranslucentPass( ref entry, cameraSlot );
			}
			else
			{
				cmd.DrawInstancedIndirect( _sparkGpuMaterial, _gpuSparkIndirectArgs, 0, entry.Attributes, Graphics.PrimitiveType.Triangles );
			}
		}
	}

	private void RequestGpuSparkWarmup( Vector3 anchor, float warmupDuration )
	{
		if ( !_gpuSparkInitialized )
			InitializeGpuSparks();
		if ( !_gpuSparkInitialized || _sparkGpuMaterial is null )
			return;

		_gpuSparkWarmupPending = true;
		EnqueueGpuSpark( new GpuSparkParticle
		{
			PositionAndAge = new Vector4( anchor.x, anchor.y, anchor.z, 0f ),
			VelocityAndLife = new Vector4( 0f, 0f, 1f, warmupDuration ),
			OriginAndSeed = new Vector4( anchor.x, anchor.y, anchor.z, 0f ),
			CurlAndScale = new Vector4( 0f, 0f, 0f, 1f ),
			SizeAndAlpha = new Vector4( 1f, 1f, 0.01f, 1f ),
			Params = new Vector4( 2f, 1f, 0f, 0f ),
			Extra = new Vector4( SparkModeImpact, 0f, 0f, 0f )
		} );
		RecordGpuSparkSubstep( 0f );
	}

	[ConCmd( "spellvfx_spark_parity_test" )]
	public static void RunSparkParityTestCommand()
	{
		Scene scene = Game.ActiveScene;
		ClientVfxSystem sys = scene is null ? null : System.Linq.Enumerable.FirstOrDefault( scene.GetAllComponents<ClientVfxSystem>() );
		if ( sys is null )
		{
			Log.Warning( "[SparkParity] No active ClientVfxSystem in scene." );
			return;
		}
		sys.RunSparkParityTest();
	}

	private void RunSparkParityTest()
	{
		if ( !_gpuSparkInitialized )
			InitializeGpuSparks();
		if ( _sparkComputeShader is null )
		{
			Log.Warning( "[SparkParity] Compute shader not initialized." );
			return;
		}

		const int testCount = 32;
		const float dt = 1f / 60f;
		int[] stepTargets = { 3, 15, 30 }; // ~0.05s, 0.25s, 0.50s
		var rng = new Random( 1337 );
		Vector3 origin = Vector3.Zero;
		Vector3 curlSeed = new Vector3( 0.65f, 0.125f, 0.37f ) * ((float)rng.NextDouble() * 4096f);
		float burstStart = 10f;

		var cpuPos = new Vector3[testCount];
		var cpuVel = new Vector3[testCount];
		var cpuAge = new float[testCount];
		var cpuLife = new float[testCount];
		var cpuDrag = new float[testCount];
		var gpuRequests = new GpuSparkParticle[testCount];

		for ( int i = 0; i < testCount; i++ )
		{
			float z = (float)rng.NextDouble() * 2f - 1f;
			float yaw = (float)rng.NextDouble() * MathF.Tau;
			float r = MathF.Sqrt( MathF.Max( 0f, 1f - z * z ) );
			Vector3 dir = new( MathF.Cos( yaw ) * r, MathF.Sin( yaw ) * r, z );
			float speed = 1068.52063f * (1f + (float)rng.NextDouble() * 0.5f) * InchesPerCm;
			float life = 0.50f + (float)rng.NextDouble() * 0.50f;
			float drag01 = (float)rng.NextDouble();
			float baseSize = 1.583845f * (0.55f + 0.45f * (float)rng.NextDouble()) * InchesPerCm;

			cpuPos[i] = origin;
			cpuVel[i] = dir * speed;
			cpuAge[i] = 0f;
			cpuLife[i] = life;
			cpuDrag[i] = 2f + drag01;

			gpuRequests[i] = new GpuSparkParticle
			{
				PositionAndAge = new Vector4( origin.x, origin.y, origin.z, 0f ),
				VelocityAndLife = new Vector4( cpuVel[i].x, cpuVel[i].y, cpuVel[i].z, life ),
				OriginAndSeed = new Vector4( origin.x, origin.y, origin.z, (float)rng.NextDouble() ),
				CurlAndScale = new Vector4( curlSeed.x, curlSeed.y, curlSeed.z, 1f ),
				SizeAndAlpha = new Vector4( baseSize, baseSize * SparkLengthLut[0], 0f, 1f ),
				Params = new Vector4( 2f + drag01, baseSize, burstStart, 980f ),
				Extra = new Vector4( SparkModeImpact, 2555f, 0f, 0f )
			};
		}

		// Create temporary parity buffers so we never disturb live VFX state.
		using var pBuf = new GpuBuffer<GpuSparkParticle>( testCount, GpuBuffer.UsageFlags.Structured, "Parity_Sparks" );
		using var fiBuf = new GpuBuffer<uint>( testCount, GpuBuffer.UsageFlags.Structured, "Parity_FreeIndices" );
		using var fcBuf = new GpuBuffer<int>( 1, GpuBuffer.UsageFlags.Structured, "Parity_FreeCount" );
		using var qBuf = new GpuBuffer<GpuSparkParticle>( testCount, GpuBuffer.UsageFlags.Structured, "Parity_Queue" );
		using var aBuf = new GpuBuffer<GpuAuraAnchor>( 32, GpuBuffer.UsageFlags.Structured, "Parity_Anchors" );
		using var rBuf = new GpuBuffer<GpuSparkRenderInstance>( testCount, GpuBuffer.UsageFlags.Structured, "Parity_Instances" );
		using var iBuf = new GpuBuffer<GpuBuffer.IndirectDrawArguments>( 1, GpuBuffer.UsageFlags.Structured | GpuBuffer.UsageFlags.IndirectDrawArguments, "Parity_Indirect" );

		pBuf.SetData( gpuRequests );
		qBuf.SetData( gpuRequests );
		fcBuf.SetData( new[] { 0 } );

		var attrs = new RenderAttributes();
		attrs.Set( "SparkParticles", pBuf );
		attrs.Set( "SparkFreeIndices", fiBuf );
		attrs.Set( "SparkFreeCount", fcBuf );
		attrs.Set( "SparkSpawnRequests", qBuf );
		attrs.Set( "AuraAnchors", aBuf );
		attrs.Set( "SparkInstances", rBuf );
		attrs.Set( "SparkIndirectArgs", iBuf );
		attrs.Set( "MaxSparks", testCount );
		attrs.Set( "DispatchMode", CsModeSimulate );
		attrs.Set( "StepDt", dt );

		int currentStep = 0;
		foreach ( int target in stepTargets )
		{
			while ( currentStep < target )
			{
				currentStep++;
				_sparkComputeShader.DispatchWithAttributes( attrs, 1, 1, 1 );
				for ( int i = 0; i < testCount; i++ )
				{
					if ( cpuAge[i] >= cpuLife[i] ) continue;
					cpuAge[i] += dt;
					if ( cpuAge[i] >= cpuLife[i] ) continue;
					cpuPos[i] += cpuVel[i] * dt;
					Vector3 localCm = (cpuPos[i] - origin) / InchesPerCm;
					localCm.y = -localCm.y;
					Vector3 curl = SpellVfxCurlField.Sample( localCm, curlSeed, 22f, Vector3.Forward, burstStart + cpuAge[i] );
					curl.y = -curl.y;
					Vector3 accel = (Vector3.Down * 980f + curl * 2555f) * InchesPerCm;
					cpuVel[i] = (cpuVel[i] + accel * dt) / (1f + cpuDrag[i] * dt);
				}
			}

			var gpuOut = new GpuSparkParticle[testCount];
			pBuf.GetData( gpuOut.AsSpan() );
			float maxPosErr = 0f;
			float maxLifeErr = 0f;
			int aliveMismatch = 0;
			for ( int i = 0; i < testCount; i++ )
			{
				bool cpuAlive = cpuAge[i] < cpuLife[i];
				bool gpuAlive = gpuOut[i].SizeAndAlpha.w > 0.5f;
				if ( cpuAlive != gpuAlive ) { aliveMismatch++; continue; }
				if ( !cpuAlive ) continue;
				Vector3 gp = new( gpuOut[i].PositionAndAge.x, gpuOut[i].PositionAndAge.y, gpuOut[i].PositionAndAge.z );
				maxPosErr = MathF.Max( maxPosErr, (gp - cpuPos[i]).Length );
				maxLifeErr = MathF.Max( maxLifeErr, MathF.Abs( gpuOut[i].PositionAndAge.w - cpuAge[i] ) * 1000f );
			}
			Log.Info( $"[SparkParity] t={target * dt:F3}s ({target} steps): maxPosErr={maxPosErr:F6} u, maxAgeErr={maxLifeErr:F6} ms, aliveMismatch={aliveMismatch}" );
		}

		RunSparkFreeListParityTest();
	}

	private void RunSparkFreeListParityTest()
	{
		const int poolCap = 64;
		const int shortTarget = 32;
		const int longTarget = 32;
		const int overflowSpawn = 32;
		const int reuseSpawnCount = shortTarget + 16;
		const int groupsPerPool = (poolCap + GpuSparkThreadGroupSize - 1) / GpuSparkThreadGroupSize;

		using var pBuf = new GpuBuffer<GpuSparkParticle>( poolCap, GpuBuffer.UsageFlags.Structured, "ParityFL_Sparks" );
		using var fiBuf = new GpuBuffer<uint>( poolCap, GpuBuffer.UsageFlags.Structured, "ParityFL_FreeIndices" );
		using var fcBuf = new GpuBuffer<int>( 1, GpuBuffer.UsageFlags.Structured, "ParityFL_FreeCount" );
		using var qBuf = new GpuBuffer<GpuSparkParticle>( poolCap, GpuBuffer.UsageFlags.Structured, "ParityFL_Queue" );
		using var aBuf = new GpuBuffer<GpuAuraAnchor>( 32, GpuBuffer.UsageFlags.Structured, "ParityFL_Anchors" );
		using var rBuf = new GpuBuffer<GpuSparkRenderInstance>( poolCap, GpuBuffer.UsageFlags.Structured, "ParityFL_Instances" );
		using var iBuf = new GpuBuffer<GpuBuffer.IndirectDrawArguments>( 1, GpuBuffer.UsageFlags.Structured | GpuBuffer.UsageFlags.IndirectDrawArguments, "ParityFL_Indirect" );

		var attrs = new RenderAttributes();
		attrs.Set( "SparkParticles", pBuf );
		attrs.Set( "SparkFreeIndices", fiBuf );
		attrs.Set( "SparkFreeCount", fcBuf );
		attrs.Set( "SparkSpawnRequests", qBuf );
		attrs.Set( "AuraAnchors", aBuf );
		attrs.Set( "SparkInstances", rBuf );
		attrs.Set( "SparkIndirectArgs", iBuf );
		attrs.Set( "MaxSparks", poolCap );

		var state = new GpuSparkParticle[poolCap];
		var freeCountOut = new int[1];

		// 1. ClearAll: all slots dead, FreeCount == poolCap.
		attrs.Set( "DispatchMode", CsModeClearAll );
		_sparkComputeShader.DispatchWithAttributes( attrs, groupsPerPool, 1, 1 );
		pBuf.GetData( state.AsSpan() );
		fcBuf.GetData( freeCountOut.AsSpan() );
		int aliveAfterClear = 0;
		for ( int i = 0; i < poolCap; i++ )
			if ( state[i].SizeAndAlpha.w > 0.5f ) aliveAfterClear++;

		// 2. Deterministic fill: spawn exactly 32 short-lived (0.05s, IDs 1..32) + 32 long-lived (2.0s, IDs 33..64).
		var fillReqs = new GpuSparkParticle[poolCap];
		for ( int i = 0; i < poolCap; i++ )
		{
			float life = i < shortTarget ? 0.05f : 2.0f;
			fillReqs[i] = new GpuSparkParticle
			{
				PositionAndAge = new Vector4( 0f, 0f, 0f, 0f ),
				VelocityAndLife = new Vector4( 0f, 0f, 0f, life ),
				OriginAndSeed = new Vector4( 0f, 0f, 0f, i + 1 ),
				CurlAndScale = new Vector4( 0f, 0f, 0f, 1f ),
				SizeAndAlpha = new Vector4( 1f, 1f, 1f, 1f ),
				Params = new Vector4( 0f, 1f, 0f, 0f ),
				Extra = new Vector4( SparkModeImpact, 0f, 0f, 0f )
			};
		}
		qBuf.SetData( fillReqs );
		attrs.Set( "DispatchMode", CsModeSpawn );
		attrs.Set( "SpawnOffset", 0 );
		attrs.Set( "SpawnCount", poolCap );
		_sparkComputeShader.DispatchWithAttributes( attrs, groupsPerPool, 1, 1 );

		pBuf.GetData( state.AsSpan() );
		fcBuf.GetData( freeCountOut.AsSpan() );
		int aliveAfterFill = 0;
		int freeAfterFill = freeCountOut[0];
		int shortCount = 0;
		int longCount = 0;
		var uniqueIds = new HashSet<int>();
		for ( int i = 0; i < poolCap; i++ )
		{
			if ( state[i].SizeAndAlpha.w <= 0.5f ) continue;
			aliveAfterFill++;
			int reqId = (int)MathF.Round( state[i].OriginAndSeed.w );
			uniqueIds.Add( reqId );
			if ( reqId >= 1 && reqId <= shortTarget ) shortCount++;
			else if ( reqId > shortTarget && reqId <= poolCap ) longCount++;
		}

		// 3. Separate overflow dispatch: 32 extra requests (IDs 201..232) into the already full pool.
		var overflowReqs = new GpuSparkParticle[overflowSpawn];
		for ( int i = 0; i < overflowSpawn; i++ )
		{
			overflowReqs[i] = new GpuSparkParticle
			{
				PositionAndAge = new Vector4( 0f, 0f, 0f, 0f ),
				VelocityAndLife = new Vector4( 0f, 0f, 0f, 5.0f ),
				OriginAndSeed = new Vector4( 0f, 0f, 0f, 201 + i ),
				CurlAndScale = new Vector4( 0f, 0f, 0f, 1f ),
				SizeAndAlpha = new Vector4( 1f, 1f, 1f, 1f ),
				Params = new Vector4( 0f, 1f, 0f, 0f ),
				Extra = new Vector4( SparkModeImpact, 0f, 0f, 0f )
			};
		}
		qBuf.SetData( overflowReqs.AsSpan( 0, overflowSpawn ), 0 );
		attrs.Set( "DispatchMode", CsModeSpawn );
		attrs.Set( "SpawnOffset", 0 );
		attrs.Set( "SpawnCount", overflowSpawn );
		_sparkComputeShader.DispatchWithAttributes( attrs, 1, 1, 1 );

		pBuf.GetData( state.AsSpan() );
		fcBuf.GetData( freeCountOut.AsSpan() );
		int aliveAfterOverflow = 0;
		int freeAfterOverflow = freeCountOut[0];
		int overflowAccepted = 0;
		int intactAfterOverflow = 0;
		for ( int i = 0; i < poolCap; i++ )
		{
			if ( state[i].SizeAndAlpha.w <= 0.5f ) continue;
			aliveAfterOverflow++;
			int reqId = (int)MathF.Round( state[i].OriginAndSeed.w );
			if ( reqId >= 201 ) overflowAccepted++;
			else if ( reqId >= 1 && reqId <= poolCap ) intactAfterOverflow++;
		}

		// 4. Simulate dt=0.10s so all 32 short-lived particles expire while all 32 long-lived ones survive.
		attrs.Set( "DispatchMode", CsModeSimulate );
		attrs.Set( "StepDt", 0.10f );
		_sparkComputeShader.DispatchWithAttributes( attrs, groupsPerPool, 1, 1 );

		pBuf.GetData( state.AsSpan() );
		fcBuf.GetData( freeCountOut.AsSpan() );
		int aliveAfterExpiry = 0;
		int freeAfterExpiry = freeCountOut[0];
		int survivingLongAfterExpiry = 0;
		for ( int i = 0; i < poolCap; i++ )
		{
			if ( state[i].SizeAndAlpha.w <= 0.5f ) continue;
			aliveAfterExpiry++;
			int reqId = (int)MathF.Round( state[i].OriginAndSeed.w );
			if ( reqId > shortTarget && reqId <= poolCap ) survivingLongAfterExpiry++;
		}

		// 5. Spawn 48 new requests (IDs 1001..1048): exactly 32 freed slots must be reused, 32 long-lived intact.
		var reuseReqs = new GpuSparkParticle[reuseSpawnCount];
		for ( int i = 0; i < reuseSpawnCount; i++ )
		{
			reuseReqs[i] = new GpuSparkParticle
			{
				PositionAndAge = new Vector4( 0f, 0f, 0f, 0f ),
				VelocityAndLife = new Vector4( 0f, 0f, 0f, 3.0f ),
				OriginAndSeed = new Vector4( 0f, 0f, 0f, 1001 + i ),
				CurlAndScale = new Vector4( 0f, 0f, 0f, 1f ),
				SizeAndAlpha = new Vector4( 1f, 1f, 1f, 1f ),
				Params = new Vector4( 0f, 1f, 0f, 0f ),
				Extra = new Vector4( SparkModeImpact, 0f, 0f, 0f )
			};
		}
		qBuf.SetData( reuseReqs.AsSpan( 0, reuseSpawnCount ), 0 );
		attrs.Set( "DispatchMode", CsModeSpawn );
		attrs.Set( "SpawnOffset", 0 );
		attrs.Set( "SpawnCount", reuseSpawnCount );
		_sparkComputeShader.DispatchWithAttributes( attrs, (reuseSpawnCount + GpuSparkThreadGroupSize - 1) / GpuSparkThreadGroupSize, 1, 1 );

		pBuf.GetData( state.AsSpan() );
		fcBuf.GetData( freeCountOut.AsSpan() );
		int aliveAfterReuse = 0;
		int freeAfterReuse = freeCountOut[0];
		int survivingLongAfterReuse = 0;
		int reusedNewCount = 0;
		for ( int i = 0; i < poolCap; i++ )
		{
			if ( state[i].SizeAndAlpha.w <= 0.5f ) continue;
			aliveAfterReuse++;
			int reqId = (int)MathF.Round( state[i].OriginAndSeed.w );
			if ( reqId > shortTarget && reqId <= poolCap ) survivingLongAfterReuse++;
			else if ( reqId >= 1001 ) reusedNewCount++;
		}

		bool passed = aliveAfterClear == 0
			&& aliveAfterFill == poolCap
			&& uniqueIds.Count == poolCap
			&& shortCount == shortTarget
			&& longCount == longTarget
			&& freeAfterFill == 0
			&& aliveAfterOverflow == poolCap
			&& freeAfterOverflow == 0
			&& overflowAccepted == 0
			&& intactAfterOverflow == poolCap
			&& aliveAfterExpiry == longTarget
			&& survivingLongAfterExpiry == longTarget
			&& freeAfterExpiry == shortTarget
			&& aliveAfterReuse == poolCap
			&& freeAfterReuse == 0
			&& survivingLongAfterReuse == longTarget
			&& reusedNewCount == shortTarget;

		string status = passed ? "PASS" : "FAIL";
		Log.Info( $"[SparkParity][FreeList] {status} | clear(alive={aliveAfterClear}) | fill(alive={aliveAfterFill}/{poolCap}, short={shortCount}/{shortTarget}, long={longCount}/{longTarget}, unique={uniqueIds.Count}, free={freeAfterFill}) | overflow(accepted={overflowAccepted}, intact={intactAfterOverflow}/{poolCap}, free={freeAfterOverflow}) | expiry(alive={aliveAfterExpiry}/{longTarget}, free={freeAfterExpiry}/{shortTarget}) | reuse(alive={aliveAfterReuse}/{poolCap}, free={freeAfterReuse}, longIntact={survivingLongAfterReuse}/{longTarget}, new={reusedNewCount}/{shortTarget})" );
	}
}
