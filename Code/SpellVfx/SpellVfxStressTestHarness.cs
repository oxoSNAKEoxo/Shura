using System;
using System.Diagnostics;
using Sandbox;

namespace SpellVfx;

public struct SpellVfxStressStats
{
	public float LastFrameMs;
	public float AvgFrameMs;
	public float OnePercentLowMs;
	public float MaxSpikeMs;
	public float DispatchCpuMs;
	public int AvatarCount;
	public int LoopingSpellCopies;
	public bool EnableStressLoop;
	public bool CycleAllElements;
	public SpellElementId SelectedElement;
}

/// <summary>
/// Crowd stress-test bench implementing Charter §8:
/// - Spawns 50–80 animated avatars across 3m–22m (exercising NearFull & MidReduced tiers).
/// - Continuously loops 50 spell copies per cycle with zero allocations in OnUpdate.
/// - Tracks exact 1% low frame ms via fixed ring buffer + scratch sort buffer.
/// </summary>
[Title( "Spell VFX Stress Test Harness" ), Category( "Spell VFX" )]
public sealed class SpellVfxStressTestHarness : Component
{
	private const int FrameHistorySize = 240;
	private const int SortIntervalFrames = 15;
	private const float InchesPerMeter = SpellVfxScalabilityOptions.InchesPerMeter;

	[Property, Group( "Crowd" ), Range( 50, 80 )]
	public int AvatarCount { get; set; } = 64;

	[Property, Group( "Crowd" )]
	public Model AvatarModel { get; set; }

	[Property, Group( "Crowd" )]
	public float CrowdRadiusMeters { get; set; } = 14f;

	[Property, Group( "Stress Loop" ), Range( 1, 80 )]
	public int LoopingSpellCopies { get; set; } = 50;

	[Property, Group( "Stress Loop" )]
	public float CastCycleSeconds { get; set; } = 0.5f;

	[Property, Group( "Stress Loop" )]
	public bool EnableStressLoop { get; set; } = true;

	[Property, Group( "Stress Loop" )]
	public bool CycleAllElements { get; set; } = true;

	[Property, Group( "Stress Loop" )]
	public SpellElementId SelectedElement { get; set; } = SpellElementId.Fire;

	[Property, Group( "Stress Loop" )]
	public bool TriggerWarmupOnStart { get; set; } = true;

	[Property, Group( "References" )]
	public ClientVfxSystem VfxSystem { get; set; }

	public SpellVfxStressStats Stats => _stats;

	private struct AvatarSlot
	{
		public GameObject Object;
		public SkinnedModelRenderer Renderer;
		public Vector3 BasePosition;
		public float Phase;
		public float OrbitRadius;
		public float OrbitSpeed;
	}

	private readonly float[] _frameTimesMs = new float[FrameHistorySize];
	private readonly float[] _sortedFrameTimesMs = new float[FrameHistorySize];

	private GameObject _crowdRoot;
	private AvatarSlot[] _avatars;
	private Vector3[] _castAnchors;
	private float _castAccumulator;
	private int _castCursor;
	private int _frameWriteIndex;
	private int _frameSampleCount;
	private int _framesSinceSort;
	private bool _warmupRequested;
	private SpellVfxStressStats _stats;

	protected override void OnEnabled()
	{
		if ( Application.IsHeadless ) return;

		ResolveVfxSystem();
		BuildCrowd();
		BuildCastAnchors();
		ResetStats();
		_warmupRequested = TriggerWarmupOnStart;
	}

	protected override void OnDisabled()
	{
		if ( Application.IsHeadless ) return;

		DestroyCrowd();
	}

	protected override void OnUpdate()
	{
		if ( Application.IsHeadless ) return;

		ResolveVfxSystem();

		float dt = Time.Delta;
		float frameMs = dt * 1000f;
		RecordFrameTime( frameMs );

		if ( _warmupRequested && VfxSystem.IsValid() && Scene?.Camera is not null )
		{
			VfxSystem.BeginPsoWarmup( 3 );
			_warmupRequested = false;
		}

		UpdateCrowdMotion( Time.Now );

		float dispatchMs = 0f;
		if ( EnableStressLoop && VfxSystem.IsValid() && _castAnchors is not null && _castAnchors.Length > 0 )
		{
			long startTicks = Stopwatch.GetTimestamp();
			float safeCycle = Math.Max( 0.05f, CastCycleSeconds );
			float castsPerSecond = LoopingSpellCopies / safeCycle;
			_castAccumulator += dt * castsPerSecond;

			int castsThisFrame = (int)_castAccumulator;
			if ( castsThisFrame > LoopingSpellCopies )
				castsThisFrame = LoopingSpellCopies;
			_castAccumulator -= castsThisFrame;

			for ( int i = 0; i < castsThisFrame; i++ )
			{
				int anchorIdx = _castCursor % _castAnchors.Length;
				Vector3 pos = _castAnchors[anchorIdx];
				SpellElementId element = CycleAllElements
					? (SpellElementId)(_castCursor % SpellVfxManifest.ElementCount)
					: SelectedElement;
				float angle = _castCursor * 0.618034f * MathF.Tau;
				Vector3 dir = new Vector3( MathF.Cos( angle ), MathF.Sin( angle ), 0f );

				bool heavy = (_castCursor % 10) == 0;
				VfxSystem.SpawnProjectile( element, pos, dir, heavyImpact: heavy );
				_castCursor++;
			}

			long elapsedTicks = Stopwatch.GetTimestamp() - startTicks;
			dispatchMs = (float)(elapsedTicks * 1000.0 / Stopwatch.Frequency);
		}

		_stats.LastFrameMs = frameMs;
		_stats.DispatchCpuMs = dispatchMs;
		_stats.AvatarCount = _avatars?.Length ?? 0;
		_stats.LoopingSpellCopies = LoopingSpellCopies;
		_stats.EnableStressLoop = EnableStressLoop;
		_stats.CycleAllElements = CycleAllElements;
		_stats.SelectedElement = SelectedElement;
	}

	public void ToggleLoop()
	{
		if ( Application.IsHeadless ) return;

		EnableStressLoop = !EnableStressLoop;
	}

	public void SelectElement( SpellElementId element )
	{
		if ( Application.IsHeadless ) return;

		CycleAllElements = false;
		SelectedElement = element;
	}

	public void EnableCycleAll()
	{
		if ( Application.IsHeadless ) return;

		CycleAllElements = true;
	}

	public void ResetStats()
	{
		if ( Application.IsHeadless ) return;

		for ( int i = 0; i < FrameHistorySize; i++ )
		{
			_frameTimesMs[i] = 0f;
			_sortedFrameTimesMs[i] = 0f;
		}

		_frameWriteIndex = 0;
		_frameSampleCount = 0;
		_framesSinceSort = 0;
		_stats.AvgFrameMs = 0f;
		_stats.OnePercentLowMs = 0f;
		_stats.MaxSpikeMs = 0f;
		_stats.DispatchCpuMs = 0f;
	}

	public void TriggerReWarmup()
	{
		if ( Application.IsHeadless ) return;

		if ( VfxSystem.IsValid() )
		{
			VfxSystem.TriggerAntiAliasingReWarmup();
		}
	}

	private void ResolveVfxSystem()
	{
		if ( VfxSystem.IsValid() )
			return;

		VfxSystem = Components.Get<ClientVfxSystem>();
		if ( VfxSystem.IsValid() || Scene is null )
			return;

		foreach ( var candidate in Scene.GetAllComponents<ClientVfxSystem>() )
		{
			if ( candidate.IsValid() )
			{
				VfxSystem = candidate;
				break;
			}
		}
	}

	private void BuildCrowd()
	{
		DestroyCrowd();

		int count = Math.Clamp( AvatarCount, 50, 80 );
		_avatars = new AvatarSlot[count];
		_crowdRoot = new GameObject( GameObject, false, "SpellVfxStressCrowd" );
		_crowdRoot.Enabled = true;

		Model model = AvatarModel ?? Model.Load( "models/citizen/citizen.vmdl" ) ?? Model.Cube;
		float minRadius = 3f * InchesPerMeter;
		float maxRadius = Math.Max( minRadius + 100f, CrowdRadiusMeters * InchesPerMeter );

		// Golden-angle spiral distributes 50-80 avatars evenly across NearFull (0-15m) and MidReduced (15-30m).
		const float goldenAngle = 2.39996323f;
		for ( int i = 0; i < count; i++ )
		{
			float frac = (i + 0.5f) / count;
			float radius = minRadius + MathF.Sqrt( frac ) * (maxRadius - minRadius);
			float angle = i * goldenAngle;
			Vector3 pos = new Vector3( MathF.Cos( angle ) * radius, MathF.Sin( angle ) * radius, 0f );

			var go = new GameObject( _crowdRoot, true, $"StressAvatar_{i}" );
			go.WorldPosition = pos;
			go.WorldRotation = Rotation.FromYaw( (angle + MathF.PI) * (180f / MathF.PI) );

			var renderer = go.Components.Create<SkinnedModelRenderer>();
			renderer.Model = model;
			renderer.Enabled = true;

			_avatars[i] = new AvatarSlot
			{
				Object = go,
				Renderer = renderer,
				BasePosition = pos,
				Phase = i * 0.73f,
				OrbitRadius = 24f + (i % 5) * 10f,
				OrbitSpeed = 0.8f + (i % 4) * 0.25f
			};
		}
	}

	private void BuildCastAnchors()
	{
		int count = Math.Clamp( LoopingSpellCopies, 1, 80 );
		_castAnchors = new Vector3[count];

		float maxRadius = Math.Max( 200f, CrowdRadiusMeters * InchesPerMeter * 0.9f );
		const float goldenAngle = 2.39996323f;
		for ( int i = 0; i < count; i++ )
		{
			float frac = (i + 0.5f) / count;
			float radius = MathF.Sqrt( frac ) * maxRadius;
			float angle = i * goldenAngle;
			float height = 42f + (i % 3) * 18f;
			_castAnchors[i] = new Vector3( MathF.Cos( angle ) * radius, MathF.Sin( angle ) * radius, height );
		}

		_castCursor = 0;
		_castAccumulator = 0f;
	}

	private void UpdateCrowdMotion( float now )
	{
		if ( _avatars is null )
			return;

		for ( int i = 0; i < _avatars.Length; i++ )
		{
			ref AvatarSlot slot = ref _avatars[i];
			if ( !slot.Object.IsValid() )
				continue;

			float phase = now * slot.OrbitSpeed + slot.Phase;
			float dx = MathF.Cos( phase ) * slot.OrbitRadius;
			float dy = MathF.Sin( phase ) * slot.OrbitRadius;
			slot.Object.WorldPosition = new Vector3( slot.BasePosition.x + dx, slot.BasePosition.y + dy, slot.BasePosition.z );
			slot.Object.WorldRotation = Rotation.FromYaw( MathF.Atan2( MathF.Cos( phase ), -MathF.Sin( phase ) ) * (180f / MathF.PI) );
		}
	}

	private void RecordFrameTime( float frameMs )
	{
		_frameTimesMs[_frameWriteIndex] = frameMs;
		_frameWriteIndex = (_frameWriteIndex + 1) % FrameHistorySize;
		if ( _frameSampleCount < FrameHistorySize )
			_frameSampleCount++;

		if ( frameMs > _stats.MaxSpikeMs )
			_stats.MaxSpikeMs = frameMs;

		_framesSinceSort++;
		if ( _framesSinceSort >= SortIntervalFrames )
		{
			_framesSinceSort = 0;
			ComputeFramePercentiles();
		}
	}

	private void ComputeFramePercentiles()
	{
		if ( _frameSampleCount <= 0 )
			return;

		float sum = 0f;
		for ( int i = 0; i < _frameSampleCount; i++ )
		{
			float v = _frameTimesMs[i];
			_sortedFrameTimesMs[i] = v;
			sum += v;
		}

		Array.Sort( _sortedFrameTimesMs, 0, _frameSampleCount );
		int p99Index = Math.Clamp( (int)MathF.Floor( (_frameSampleCount - 1) * 0.99f ), 0, _frameSampleCount - 1 );
		_stats.AvgFrameMs = sum / _frameSampleCount;
		_stats.OnePercentLowMs = _sortedFrameTimesMs[p99Index];
	}

	private void DestroyCrowd()
	{
		if ( _crowdRoot.IsValid() )
		{
			_crowdRoot.Destroy();
		}

		_crowdRoot = null;
		_avatars = null;
	}
}
