using System;
using System.Runtime.InteropServices;
using Sandbox;
using Sandbox.Rendering;

namespace SpellVfx;

public sealed partial class ClientVfxSystem
{
	private const int PrimaryCameraUnifiedGpuVertices = 262_144;
	private const int SecondaryCameraUnifiedGpuVertices = 65_536;
	private const int InitialUnifiedVertexStagingCapacity = 16_384;
	private const int MaxUnifiedGpuVerticesTotal = PrimaryCameraUnifiedGpuVertices + (MaxSparkDrawCameras - 1) * SecondaryCameraUnifiedGpuVertices;
	private const int MaxGpuOctagonInstancesPerCamera = 4096;
	private const int MaxGpuOctagonInstances = MaxGpuOctagonInstancesPerCamera;
	private const int OctagonBucketCount = 4; // 0 = Smoke, 1 = Flame, 2 = ZoneFlame, 3 = Core
	private const int MaxGpuOctagonInstancesTotal = MaxSparkDrawCameras * MaxGpuOctagonInstancesPerCamera;
	private const int MaxGpuOctagonIndirectTotal = MaxSparkDrawCameras * OctagonBucketCount;

	[StructLayout( LayoutKind.Sequential )]
	private struct GpuOctagonInstance
	{
		public Vector4 CenterAndAlpha; // xyz = worldPos, w = particleAlpha
		public Vector4 RightAndFrame;  // xyz = halfRight, w = frameCursor
		public Vector4 UpAndUnused;    // xyz = halfUp, w = 0
		public Vector4 ParticleData;   // x = intensityScale, y = heatBias, z = apparentFraction, w = viewDepth
	}

	private GpuBuffer<Vertex> _gpuUnifiedVertices;
	private GpuBuffer<GpuOctagonInstance> _gpuOctagonInstances;
	private GpuBuffer<GpuBuffer.IndirectDrawArguments> _gpuOctagonIndirectArgs;
	private Vertex[] _unifiedVertexStaging;
	private GpuOctagonInstance[] _octagonStaging;
	private readonly GpuBuffer.IndirectDrawArguments[] _octagonIndirectStaging = new GpuBuffer.IndirectDrawArguments[OctagonBucketCount];
	private readonly RenderAttributes[] _octagonBucketAttrs = new RenderAttributes[MaxGpuOctagonIndirectTotal];

	private int _gpuUnifiedVertexCursor;
	private int _gpuUnifiedVertexDrops;
	private float _nextUnifiedVertexDropWarnTime;
	private int _gpuOctagonCursor;
	private int _activeCameraSlot;
	private CommandList _activeDrawCmd;
	private bool _overrideCamera;
	private Vector3 _overrideCamPos;
	private Rotation _overrideCamRot;
	private Vector3 _overrideCamFwd;

	private static int GetUnifiedVertexCapacityForCamera( int cameraSlot ) =>
		cameraSlot == 0 ? PrimaryCameraUnifiedGpuVertices : SecondaryCameraUnifiedGpuVertices;

	private static int GetUnifiedVertexBaseForCamera( int cameraSlot ) =>
		cameraSlot == 0 ? 0 : PrimaryCameraUnifiedGpuVertices + (cameraSlot - 1) * SecondaryCameraUnifiedGpuVertices;

	private void InitializeGpuGeometry()
	{
		if ( Application.IsHeadless || _gpuUnifiedVertices is not null )
			return;
		_unifiedVertexStaging = new Vertex[InitialUnifiedVertexStagingCapacity];
		_octagonStaging = new GpuOctagonInstance[MaxGpuOctagonInstancesPerCamera];
		_gpuUnifiedVertices = new GpuBuffer<Vertex>( MaxUnifiedGpuVerticesTotal, GpuBuffer.UsageFlags.Vertex, "SpellVfx_UnifiedVertices" );
		_gpuOctagonInstances = new GpuBuffer<GpuOctagonInstance>( MaxGpuOctagonInstancesTotal, GpuBuffer.UsageFlags.Structured, "SpellVfx_OctagonInstances" );
		_gpuOctagonIndirectArgs = new GpuBuffer<GpuBuffer.IndirectDrawArguments>( MaxGpuOctagonIndirectTotal,
			GpuBuffer.UsageFlags.Structured | GpuBuffer.UsageFlags.IndirectDrawArguments, "SpellVfx_OctagonIndirectArgs" );
		for ( int i = 0; i < _octagonBucketAttrs.Length; i++ )
		{
			_octagonBucketAttrs[i] = new RenderAttributes();
			_octagonBucketAttrs[i].Set( "OctagonInstances", _gpuOctagonInstances );
		}
	}

	private void DisposeGpuGeometry()
	{
		_gpuUnifiedVertices?.Dispose();
		_gpuOctagonInstances?.Dispose();
		_gpuOctagonIndirectArgs?.Dispose();
		_gpuUnifiedVertices = null;
		_gpuOctagonInstances = null;
		_gpuOctagonIndirectArgs = null;
		_unifiedVertexStaging = null;
		_octagonStaging = null;
		_gpuUnifiedVertexCursor = 0;
		_gpuUnifiedVertexDrops = 0;
		_nextUnifiedVertexDropWarnTime = 0f;
		_gpuOctagonCursor = 0;
		_activeCameraSlot = 0;
		_activeDrawCmd = null;
		_overrideCamera = false;
	}

	private void GetDrawCamera( out Vector3 pos, out Rotation rot, out Vector3 fwd )
	{
		if ( _overrideCamera )
		{
			pos = _overrideCamPos;
			rot = _overrideCamRot;
			fwd = _overrideCamFwd;
			return;
		}
		pos = Graphics.CameraPosition;
		rot = Graphics.CameraRotation;
		fwd = rot.Forward;
	}

	private void SubmitVertices( Vertex[] vertices, int count, Material material )
	{
		if ( count <= 0 || material is null )
			return;

		if ( _activeDrawCmd is null || _gpuUnifiedVertices is null || _unifiedVertexStaging is null )
		{
			Graphics.Draw( vertices.AsSpan( 0, count ), count, material, null, Graphics.PrimitiveType.Triangles );
			return;
		}

		int cameraBudget = GetUnifiedVertexCapacityForCamera( _activeCameraSlot );
		if ( _gpuUnifiedVertexCursor + count > cameraBudget )
		{
			_gpuUnifiedVertexDrops++;
			if ( Time.Now >= _nextUnifiedVertexDropWarnTime )
			{
				Log.Warning( $"[SpellVfx] Unified procedural vertex budget exceeded for camera slot {_activeCameraSlot} ({_gpuUnifiedVertexCursor}+{count} > {cameraBudget}, drops={_gpuUnifiedVertexDrops})." );
				_nextUnifiedVertexDropWarnTime = Time.Now + 1f;
			}
			return;
		}

		if ( _gpuUnifiedVertexCursor + count > _unifiedVertexStaging.Length )
		{
			int newSize = Math.Min( cameraBudget, Math.Max( _unifiedVertexStaging.Length * 2, _gpuUnifiedVertexCursor + count ) );
			Array.Resize( ref _unifiedVertexStaging, newSize );
		}

		int localStart = _gpuUnifiedVertexCursor;
		vertices.AsSpan( 0, count ).CopyTo( _unifiedVertexStaging.AsSpan( localStart, count ) );
		_gpuUnifiedVertexCursor += count;
		int gpuStart = GetUnifiedVertexBaseForCamera( _activeCameraSlot ) + localStart;
		_activeDrawCmd.Draw( _gpuUnifiedVertices, material, gpuStart, count, null, Graphics.PrimitiveType.Triangles );
	}

	private Material GetGpuOctagonMaterial( SpritePoolMode mode ) => mode switch
	{
		SpritePoolMode.Smoke => Manifest.FireSmokeGpuMaterial,
		SpritePoolMode.Flame => Manifest.FireFlameGpuMaterial,
		SpritePoolMode.ZoneFlame => Manifest.FireZoneFlameGpuMaterial,
		SpritePoolMode.Core => Manifest.FireCoreGpuMaterial,
		_ => null
	};

	private static int GetOctagonBucketIndex( SpritePoolMode mode ) => mode switch
	{
		SpritePoolMode.Smoke => 0,
		SpritePoolMode.Flame => 1,
		SpritePoolMode.ZoneFlame => 2,
		SpritePoolMode.Core => 3,
		_ => 0
	};

	/// <summary>
	/// Records the exact original translucency stack inside a single CommandList per camera,
	/// partitioning GPU octagon buffers per camera slot so multi-camera views never overwrite each other.
	/// Flushes all procedural vertex slices in a single SetData call per camera.
	/// </summary>
	private void RecordUnifiedTranslucentPass( ref SparkCameraEntry entry, int cameraSlot )
	{
		if ( _gpuUnifiedVertices is null )
			InitializeGpuGeometry();

		int safeSlot = Math.Clamp( cameraSlot, 0, MaxSparkDrawCameras - 1 );
		CommandList cmd = entry.CommandList;
		CameraComponent camera = entry.Camera;
		_activeDrawCmd = cmd;
		_activeCameraSlot = safeSlot;
		_overrideCamera = true;
		_overrideCamPos = camera.WorldPosition;
		_overrideCamRot = camera.WorldRotation;
		_overrideCamFwd = _overrideCamRot.Forward;
		_gpuOctagonCursor = 0;
		_gpuUnifiedVertexCursor = 0;
		Array.Clear( _octagonIndirectStaging );

		try
		{
			DrawOctagonAtlasPool( _smokeParticlePool, _smokeVertices, _smokeMaterial, SpritePoolMode.Smoke );
			DrawFireAuraHalos();
			DrawFireTrailRibbons();
			DrawFireTrailFlames();
			DrawOctagonAtlasPool( _flameParticlePool, _flameVertices, _flameMaterial, SpritePoolMode.Flame );
			DrawOctagonAtlasPool( _flameParticlePool, _flameVertices, _zoneFlameMaterial, SpritePoolMode.ZoneFlame );
			DrawOctagonAtlasPool( _coreParticlePool, _coreVertices, _coreMaterial, SpritePoolMode.Core );

			// Ensure all 4 GPU octagon PSOs are warmed up behind the loading screen even when pools are empty.
			if ( _warmupFramesRemaining > 0 )
			{
				Vector3 sample = _overrideCamPos + _overrideCamFwd * 120f;
				EnsureWarmupOctagonBucket( SpritePoolMode.Smoke, sample );
				EnsureWarmupOctagonBucket( SpritePoolMode.Flame, sample );
				EnsureWarmupOctagonBucket( SpritePoolMode.ZoneFlame, sample );
				EnsureWarmupOctagonBucket( SpritePoolMode.Core, sample );
			}

			int instanceBase = safeSlot * MaxGpuOctagonInstancesPerCamera;
			int argsBase = safeSlot * OctagonBucketCount;
			if ( _gpuOctagonCursor > 0 && _gpuOctagonInstances is not null )
			{
				_gpuOctagonInstances.SetData( _octagonStaging.AsSpan( 0, _gpuOctagonCursor ), instanceBase );
			}
			if ( _gpuOctagonIndirectArgs is not null )
			{
				_gpuOctagonIndirectArgs.SetData( _octagonIndirectStaging.AsSpan( 0, OctagonBucketCount ), argsBase );
			}

			// Draw GPU Compute Sparks in their exact original layer position (after Core, before Lightning/Water).
			cmd.DrawInstancedIndirect( _sparkGpuMaterial, _gpuSparkIndirectArgs, 0, entry.Attributes, Graphics.PrimitiveType.Triangles );

			DrawElementalVfx();

			// Single batched upload for all procedural geometry recorded for this camera.
			int gpuVertexBase = GetUnifiedVertexBaseForCamera( safeSlot );
			if ( _gpuUnifiedVertexCursor > 0 && _gpuUnifiedVertices is not null && _unifiedVertexStaging is not null )
			{
				_gpuUnifiedVertices.SetData( _unifiedVertexStaging.AsSpan( 0, _gpuUnifiedVertexCursor ), gpuVertexBase );
			}
		}
		finally
		{
			_activeDrawCmd = null;
			_overrideCamera = false;
		}
	}

	private void EnsureWarmupOctagonBucket( SpritePoolMode mode, Vector3 samplePos )
	{
		int bucket = GetOctagonBucketIndex( mode );
		if ( _octagonIndirectStaging[bucket].InstanceCount > 0 || _gpuOctagonCursor >= MaxGpuOctagonInstancesPerCamera )
			return;
		int start = _gpuOctagonCursor;
		_octagonStaging[_gpuOctagonCursor++] = new GpuOctagonInstance
		{
			CenterAndAlpha = new Vector4( samplePos.x, samplePos.y, samplePos.z, 0.01f ),
			RightAndFrame = new Vector4( 1f, 0f, 0f, 0f ),
			UpAndUnused = new Vector4( 0f, 0f, 1f, 0f ),
			ParticleData = new Vector4( 0.01f, 0f, 0.05f, 120f )
		};
		RecordOctagonBucketDraw( mode, start, 1 );
	}

	private void RecordOctagonBucketDraw( SpritePoolMode mode, int startInstance, int instanceCount )
	{
		Material gpuMat = GetGpuOctagonMaterial( mode );
		int bucket = GetOctagonBucketIndex( mode );
		if ( gpuMat is null || _activeDrawCmd is null || _gpuOctagonIndirectArgs is null || instanceCount <= 0 )
		{
			_octagonIndirectStaging[bucket] = default;
			return;
		}

		int instanceBase = _activeCameraSlot * MaxGpuOctagonInstancesPerCamera;
		int argsIndex = _activeCameraSlot * OctagonBucketCount + bucket;
		_octagonIndirectStaging[bucket] = new GpuBuffer.IndirectDrawArguments
		{
			VertexCount = OctagonVerticesPerParticle,
			InstanceCount = (uint)instanceCount,
			FirstVertex = 0,
			FirstInstance = 0
		};
		_octagonBucketAttrs[argsIndex].Set( "InstanceOffset", instanceBase + startInstance );
		_activeDrawCmd.DrawInstancedIndirect( gpuMat, _gpuOctagonIndirectArgs, (uint)argsIndex, _octagonBucketAttrs[argsIndex], Graphics.PrimitiveType.Triangles );
	}
}
