using System;
using System.Diagnostics;
using Sandbox;

namespace SpellVfx;

public enum SpellStressCategory
{
	All,
	Projectile,
	Hit,
	Zone,
	Aura,
	Dash,
	Trail,
	Tether
}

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
	public SpellStressCategory SelectedCategory;
	public bool AudioEnabled;
	public int ActivePersistentSpells;
	public int TotalCastsDispatched;
}

/// <summary>
/// Crowd stress-test bench implementing Charter §8:
/// - Spawns 50–80 animated avatars across 3m–22m (exercising NearFull &amp; MidReduced tiers).
/// - Exercises all 21 created spells (Fire, Lightning, Water × Projectile, Hit, Zone, Aura, Dash, Trail, Tether) with VFX and audio.
/// - Zero allocations in OnUpdate; tracks exact 1% low frame ms via fixed ring buffer + scratch sort buffer.
/// </summary>
[Title( "Spell VFX Stress Test Harness" ), Category( "Spell VFX" )]
public sealed class SpellVfxStressTestHarness : Component
{
	private const int FrameHistorySize = 240;
	private const int SortIntervalFrames = 15;
	private const float InchesPerMeter = SpellVfxScalabilityOptions.InchesPerMeter;

	private const int ElemCount = 3; // 0=Fire, 1=Lightning, 2=Water
	private const int CatCount = 7;  // 0=Projectile, 1=Hit, 2=Zone, 3=Aura, 4=Dash, 5=Trail, 6=Tether
	private const int MaxPersistentHandles = 32;

	private const int AuraStartIdx = 0;
	private const int AuraMaxCount = 9;
	private const int TrailStartIdx = 9;
	private const int TrailMaxCount = 6;
	private const int TetherStartIdx = 15;
	private const int TetherPairCount = 6;
	private const int DashStartIdx = 27;

	private static readonly string[,] SpellPaths = new string[ElemCount, CatCount]
	{
		{
			"spell_vfx/spells/fireball.svfx",
			"spell_vfx/spells/fire-hit.svfx",
			"spell_vfx/spells/fire-zone.svfx",
			"spell_vfx/spells/fire-aura.svfx",
			"spell_vfx/spells/fire-dash.svfx",
			"spell_vfx/spells/fire-trail.svfx",
			"spell_vfx/spells/fire-tether.svfx"
		},
		{
			"spell_vfx/spells/lightning-projectile.svfx",
			"spell_vfx/spells/lightning-hit.svfx",
			"spell_vfx/spells/lightning-zone.svfx",
			"spell_vfx/spells/lightning-aura.svfx",
			"spell_vfx/spells/lightning-dash.svfx",
			"spell_vfx/spells/lightning-trail.svfx",
			"spell_vfx/spells/lightning-tether.svfx"
		},
		{
			"spell_vfx/spells/water-projectile.svfx",
			"spell_vfx/spells/water-hit.svfx",
			"spell_vfx/spells/water-zone.svfx",
			"spell_vfx/spells/water-aura.svfx",
			"spell_vfx/spells/water-dash.svfx",
			"spell_vfx/spells/water-trail.svfx",
			"spell_vfx/spells/water-tether.svfx"
		}
	};

	private static readonly SpellElementId[] ActiveElementIds =
	{
		SpellElementId.Fire,
		SpellElementId.Lightning,
		SpellElementId.Water
	};

	[Property, Group( "Crowd" ), Range( 50, 80 )]
	public int AvatarCount { get; set; } = 64;

	[Property, Group( "Crowd" )]
	public Model AvatarModel { get; set; }

	[Property, Group( "Crowd" )]
	public float CrowdRadiusMeters { get; set; } = 14f;

	[Property, Group( "Stress Loop" ), Range( 1, 80 )]
	public int LoopingSpellCopies { get; set; } = 50;

	[Property, Group( "Stress Loop" )]
	public float CastCycleSeconds { get; set; } = 1.0f;

	[Property, Group( "Stress Loop" )]
	public bool EnableStressLoop { get; set; } = true;

	[Property, Group( "Stress Loop" )]
	public bool CycleAllElements { get; set; } = true;

	[Property, Group( "Stress Loop" )]
	public SpellElementId SelectedElement { get; set; } = SpellElementId.Fire;

	[Property, Group( "Stress Loop" )]
	public SpellStressCategory SelectedCategory { get; set; } = SpellStressCategory.All;

	[Property, Group( "Stress Loop" )]
	public bool AudioEnabled { get; set; } = true;

	[Property, Group( "Stress Loop" )]
	public bool TriggerWarmupOnStart { get; set; } = true;

	[Property, Group( "Camera" )]
	public bool EnableCameraOrbit { get; set; } = true;

	[Property, Group( "References" )]
	public ClientVfxSystem VfxSystem { get; set; }

	public SpellVfxStressStats Stats => _stats;

	private struct AvatarSlot
	{
		public GameObject Object;
		public GameObject WeaponPivot;
		public SkinnedModelRenderer Renderer;
		public Vector3 BasePosition;
		public float Phase;
		public float OrbitRadius;
		public float OrbitSpeed;
		public bool IsDashing;
		public bool DashIsFire;
		public float DashElapsed;
		public float DashDuration;
		public Vector3 DashStart;
		public Vector3 DashDir;
	}

	private readonly float[] _frameTimesMs = new float[FrameHistorySize];
	private readonly float[] _sortedFrameTimesMs = new float[FrameHistorySize];
	private readonly SpellVfxDefinition[,] _spells = new SpellVfxDefinition[ElemCount, CatCount];
	private readonly SpellVfxHandle[] _persistentHandles = new SpellVfxHandle[MaxPersistentHandles];
	private int _persistentHandleCount;
	private int _activePersistentCount;

	private GameObject _crowdRoot;
	private AvatarSlot[] _avatars;
	private Vector3[] _castAnchors;
	private float _castAccumulator;
	private int _castCursor;
	private int _totalCastsDispatched;
	private int _dashCursor;
	private int _frameWriteIndex;
	private int _frameSampleCount;
	private int _framesSinceSort;
	private bool _warmupRequested;
	private bool _persistentDirty;
	private SpellVfxStressStats _stats;

	// Camera orbit state
	private float _camYawDeg = 180f;
	private float _camDistance = 605f;
	private float _camHeight = 230f;

	protected override void OnEnabled()
	{
		if ( Application.IsHeadless ) return;

		ResolveVfxSystem();
		PreloadSpells();
		BuildCrowd();
		BuildCastAnchors();
		ResetStats();
		if ( VfxSystem.IsValid() )
		{
			VfxSystem.SetAudioSuppressed( !AudioEnabled );
		}
		_warmupRequested = TriggerWarmupOnStart;
		_persistentDirty = true;
		ResetCamera();
	}

	protected override void OnDisabled()
	{
		if ( Application.IsHeadless ) return;

		ClearPersistentSpells();
		VfxSystem?.StopAllVfxAudio();
		DestroyCrowd();
	}

	protected override void OnUpdate()
	{
		if ( Application.IsHeadless ) return;

		ResolveVfxSystem();

		float dt = Time.Delta;
		float frameMs = dt * 1000f;
		RecordFrameTime( frameMs );

		if ( EnableCameraOrbit )
		{
			UpdateCameraOrbit( dt );
		}

		if ( _warmupRequested && VfxSystem.IsValid() && Scene?.Camera is not null )
		{
			VfxSystem.BeginPsoWarmup( 3 );
			_warmupRequested = false;
		}

		if ( _persistentDirty && VfxSystem.IsValid() )
		{
			RebuildPersistentSpells();
			_persistentDirty = false;
		}

		UpdateCrowdMotion( Time.Now, dt );

		float dispatchMs = 0f;
		bool dispatchTransient = SelectedCategory is SpellStressCategory.All
			or SpellStressCategory.Projectile
			or SpellStressCategory.Hit
			or SpellStressCategory.Zone
			or SpellStressCategory.Dash;

		if ( EnableStressLoop && dispatchTransient && VfxSystem.IsValid() && _castAnchors is not null && _castAnchors.Length > 0 )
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
				DispatchOneTransientCast();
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
		_stats.SelectedCategory = SelectedCategory;
		_stats.AudioEnabled = AudioEnabled;
		_stats.ActivePersistentSpells = _activePersistentCount;
		_stats.TotalCastsDispatched = _totalCastsDispatched;
	}

	private void DispatchOneTransientCast()
	{
		int anchorIdx = _castCursor % _castAnchors.Length;
		Vector3 pos = _castAnchors[anchorIdx];
		int elemIdx = CycleAllElements ? (_castCursor % ElemCount) : ElementToIndex( SelectedElement );
		SpellElementId element = ActiveElementIds[elemIdx];

		int catIdx;
		if ( SelectedCategory == SpellStressCategory.All )
		{
			int mod = _castCursor % 10;
			catIdx = mod switch
			{
				< 4 => 0, // 40% Projectile
				< 7 => 1, // 30% Hit
				7 => 2,   // 10% Zone
				_ => 4    // 20% Dash
			};
		}
		else
		{
			catIdx = SelectedCategory switch
			{
				SpellStressCategory.Projectile => 0,
				SpellStressCategory.Hit => 1,
				SpellStressCategory.Zone => 2,
				SpellStressCategory.Dash => 4,
				_ => 0
			};
		}

		float angle = _castCursor * 0.618034f * MathF.Tau;
		Vector3 dir = new Vector3( MathF.Cos( angle ), MathF.Sin( angle ), 0f );
		SpellVfxDefinition def = _spells[elemIdx, catIdx];

		switch ( catIdx )
		{
			case 0: // Projectile
			case 1: // Hit
				if ( def is not null )
					VfxSystem.BeginSpell( def, pos, dir, heavyImpact: catIdx == 0 && (_castCursor % 6) == 0 );
				break;

			case 2: // Zone
				if ( def is not null )
					VfxSystem.BeginSpell( def, new Vector3( pos.x, pos.y, 0f ), dir );
				break;

			case 4: // Dash
				if ( def is null || _avatars is null || _avatars.Length <= DashStartIdx ) break;
				StartAvatarDash( elemIdx, def, dir );
				break;
		}

		_castCursor++;
		_totalCastsDispatched++;
	}

	private void StartAvatarDash( int elemIdx, SpellVfxDefinition def, Vector3 dir )
	{
		int range = _avatars.Length - DashStartIdx;
		for ( int attempt = 0; attempt < range; attempt++ )
		{
			int idx = DashStartIdx + ((_dashCursor + attempt) % range);
			ref AvatarSlot slot = ref _avatars[idx];
			if ( slot.IsDashing || !slot.Object.IsValid() ) continue;

			slot.IsDashing = true;
			slot.DashIsFire = elemIdx == 0;
			slot.DashElapsed = 0f;
			slot.DashDuration = 0.36f;
			slot.DashStart = slot.Object.WorldPosition;
			slot.DashDir = dir;

			VfxSystem.BeginSpell( def, slot.Object.WorldPosition, dir, source: slot.Object, localAnchorA: Vector3.Up * 36f );

			_dashCursor = (idx - DashStartIdx + 1) % range;
			return;
		}
	}

	public void ToggleLoop()
	{
		if ( Application.IsHeadless ) return;
		EnableStressLoop = !EnableStressLoop;
	}

	public void ToggleAudio()
	{
		if ( Application.IsHeadless ) return;
		AudioEnabled = !AudioEnabled;
		if ( VfxSystem.IsValid() )
		{
			VfxSystem.SetAudioSuppressed( !AudioEnabled );
			if ( !AudioEnabled ) VfxSystem.StopAllVfxAudio();
		}
	}

	public void SelectElement( SpellElementId element )
	{
		if ( Application.IsHeadless ) return;
		if ( element is not (SpellElementId.Fire or SpellElementId.Lightning or SpellElementId.Water) )
			element = SpellElementId.Fire;
		CycleAllElements = false;
		SelectedElement = element;
		_persistentDirty = true;
	}

	public void EnableCycleAll()
	{
		if ( Application.IsHeadless ) return;
		CycleAllElements = true;
		_persistentDirty = true;
	}

	public void SelectCategory( SpellStressCategory category )
	{
		if ( Application.IsHeadless ) return;
		SelectedCategory = category;
		_persistentDirty = true;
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
		_totalCastsDispatched = 0;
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

	private static int ElementToIndex( SpellElementId element ) => element switch
	{
		SpellElementId.Fire => 0,
		SpellElementId.Lightning => 1,
		SpellElementId.Water => 2,
		_ => 0
	};

	private void PreloadSpells()
	{
		for ( int e = 0; e < ElemCount; e++ )
		{
			for ( int c = 0; c < CatCount; c++ )
			{
				_spells[e, c] = ResourceLibrary.Get<SpellVfxDefinition>( SpellPaths[e, c] );
			}
		}
	}

	private void ClearPersistentSpells()
	{
		if ( VfxSystem.IsValid() )
		{
			for ( int i = 0; i < _persistentHandleCount; i++ )
			{
				VfxSystem.EndSpell( in _persistentHandles[i] );
			}

			if ( _avatars is not null )
			{
				for ( int i = 0; i < _avatars.Length; i++ )
				{
					ref AvatarSlot slot = ref _avatars[i];
					if ( slot.Object.IsValid() && slot.IsDashing && slot.DashIsFire )
						VfxSystem.EndFireDash( slot.Object );
					slot.IsDashing = false;
				}
			}
		}

		_persistentHandleCount = 0;
		_activePersistentCount = 0;
	}

	private void RebuildPersistentSpells()
	{
		ClearPersistentSpells();
		if ( !VfxSystem.IsValid() || _avatars is null ) return;

		int activeElemCount = CycleAllElements ? ElemCount : 1;
		int singleElemIdx = ElementToIndex( SelectedElement );

		// Auras (indices 0..8)
		if ( SelectedCategory is SpellStressCategory.All or SpellStressCategory.Aura )
		{
			int count = Math.Min( AuraMaxCount, _avatars.Length - AuraStartIdx );
			for ( int i = 0; i < count; i++ )
			{
				int elemIdx = CycleAllElements ? (i % activeElemCount) : singleElemIdx;
				SpellVfxDefinition def = _spells[elemIdx, 3];
				GameObject go = _avatars[AuraStartIdx + i].Object;
				if ( def is null || !go.IsValid() ) continue;

				SpellVfxHandle handle = VfxSystem.BeginSpell( def, go.WorldPosition, Vector3.Forward, source: go,
					localAnchorA: new Vector3( 0, 0, 6 ), localAnchorB: new Vector3( 0, 0, 64 ), radius: 16f, humanoidHalo: true );
				RecordPersistentHandle( in handle );
			}
		}

		// Trails (indices 9..14)
		if ( SelectedCategory is SpellStressCategory.All or SpellStressCategory.Trail )
		{
			int count = Math.Min( TrailMaxCount, _avatars.Length - TrailStartIdx );
			for ( int i = 0; i < count; i++ )
			{
				int elemIdx = CycleAllElements ? (i % activeElemCount) : singleElemIdx;
				SpellVfxDefinition def = _spells[elemIdx, 5];
				GameObject pivot = _avatars[TrailStartIdx + i].WeaponPivot;
				if ( def is null || !pivot.IsValid() ) continue;

				SpellVfxHandle handle = VfxSystem.BeginSpell( def, pivot.WorldPosition, Vector3.Forward, source: pivot,
					localAnchorA: Vector3.Zero, localAnchorB: Vector3.Up * 44f );
				RecordPersistentHandle( in handle );
			}
		}

		// Tethers (indices 15..26, 6 pairs)
		if ( SelectedCategory is SpellStressCategory.All or SpellStressCategory.Tether )
		{
			for ( int p = 0; p < TetherPairCount; p++ )
			{
				int a = TetherStartIdx + p * 2;
				int b = a + 1;
				if ( b >= _avatars.Length ) break;
				int elemIdx = CycleAllElements ? (p % activeElemCount) : singleElemIdx;
				SpellVfxDefinition def = _spells[elemIdx, 6];
				GameObject src = _avatars[a].Object;
				GameObject dst = _avatars[b].Object;
				if ( def is null || !src.IsValid() || !dst.IsValid() ) continue;

				SpellVfxHandle handle = VfxSystem.BeginSpell( def, src.WorldPosition, Vector3.Forward,
					source: src, target: dst, localAnchorA: Vector3.Up * 44f, localAnchorB: Vector3.Up * 44f );
				RecordPersistentHandle( in handle );
			}
		}
	}

	private void RecordPersistentHandle( in SpellVfxHandle handle )
	{
		if ( !handle.IsValid ) return;
		if ( _persistentHandleCount < _persistentHandles.Length )
			_persistentHandles[_persistentHandleCount++] = handle;
		_activePersistentCount++;
	}

	private void ResetCamera()
	{
		_camYawDeg = 180f;
		_camDistance = 605f;
		_camHeight = 230f;
		ApplyCameraTransform();
	}

	private void UpdateCameraOrbit( float dt )
	{
		if ( Input.Down( "Left" ) || Input.Down( "left" ) )
			_camYawDeg -= 65f * dt;
		if ( Input.Down( "Right" ) || Input.Down( "right" ) )
			_camYawDeg += 65f * dt;
		if ( Input.Down( "Forward" ) || Input.Down( "forward" ) )
			_camDistance -= 360f * dt;
		if ( Input.Down( "Backward" ) || Input.Down( "backward" ) )
			_camDistance += 360f * dt;

		float wheel = Input.MouseWheel.y;
		if ( MathF.Abs( wheel ) > 0.001f )
			_camDistance -= wheel * 65f;

		if ( Input.Pressed( "Reload" ) || Input.Pressed( "reload" ) )
			ResetCamera();

		_camDistance = Math.Clamp( _camDistance, 180f, 1600f );
		ApplyCameraTransform();
	}

	private void ApplyCameraTransform()
	{
		CameraComponent cam = Scene?.Camera;
		if ( !cam.IsValid() ) return;

		float rad = _camYawDeg * (MathF.PI / 180f);
		Vector3 target = new Vector3( 0f, 0f, 50f );
		Vector3 pos = new Vector3( MathF.Cos( rad ) * _camDistance, MathF.Sin( rad ) * _camDistance, _camHeight );
		cam.WorldPosition = pos;
		cam.WorldRotation = Rotation.LookAt( target - pos, Vector3.Up );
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

			var weaponPivot = new GameObject( go, true, "WeaponPivot" );
			weaponPivot.LocalPosition = new Vector3( 14f, -12f, 46f );
			weaponPivot.LocalRotation = Rotation.Identity;

			_avatars[i] = new AvatarSlot
			{
				Object = go,
				WeaponPivot = weaponPivot,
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

	private void UpdateCrowdMotion( float now, float dt )
	{
		if ( _avatars is null )
			return;

		for ( int i = 0; i < _avatars.Length; i++ )
		{
			ref AvatarSlot slot = ref _avatars[i];
			if ( !slot.Object.IsValid() )
				continue;

			if ( slot.IsDashing )
			{
				slot.DashElapsed += dt;
				float t = Math.Clamp( slot.DashElapsed / MathF.Max( 0.01f, slot.DashDuration ), 0f, 1f );
				float dist = MathF.Sin( t * MathF.PI * 0.5f ) * 140f;
				slot.Object.WorldPosition = slot.DashStart + slot.DashDir * dist;
				slot.Object.WorldRotation = Rotation.LookAt( slot.DashDir, Vector3.Up );

				if ( slot.DashElapsed >= slot.DashDuration )
				{
					if ( slot.DashIsFire && VfxSystem.IsValid() )
						VfxSystem.EndFireDash( slot.Object );
					slot.IsDashing = false;
				}
			}
			else
			{
				float phase = now * slot.OrbitSpeed + slot.Phase;
				float dx = MathF.Cos( phase ) * slot.OrbitRadius;
				float dy = MathF.Sin( phase ) * slot.OrbitRadius;
				slot.Object.WorldPosition = new Vector3( slot.BasePosition.x + dx, slot.BasePosition.y + dy, slot.BasePosition.z );
				slot.Object.WorldRotation = Rotation.FromYaw( MathF.Atan2( MathF.Cos( phase ), -MathF.Sin( phase ) ) * (180f / MathF.PI) );
			}

			// Smooth figure-8 slash swing so weapon trails draw realistic curved arcs.
			if ( slot.WeaponPivot.IsValid() && i >= TrailStartIdx && i < TrailStartIdx + TrailMaxCount )
			{
				float s = now * 3.8f + slot.Phase;
				float pitch = 50f + MathF.Sin( s ) * 65f;
				float yaw = MathF.Cos( s * 2f ) * 55f;
				float roll = MathF.Sin( s * 0.5f ) * 45f;
				slot.WeaponPivot.LocalRotation = Rotation.From( pitch, yaw, roll );
			}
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
