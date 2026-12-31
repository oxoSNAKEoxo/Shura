using System;
using System.Collections.Generic;
using System.Globalization;
using Sandbox;

namespace SpellVfx;

public enum StudioViewMode
{
	Full = 0,
	Flight = 1,
	Explosion = 2,
	Meshes = 3
}

public enum StudioLightingMode
{
	Dark = 0,
	Dusk = 1,
	Day = 2
}

/// <summary>
/// Data-driven VFX inspection studio reading SpellVfxDefinition (.svfx) files automatically.
/// - Lists every layer composing the active view (Full / Flight / Explosion / Meshes).
/// - Supports muting (On/Off) or soloing (Solo) any individual layer directly from the HUD,
///   even if it has no hardcoded studio mode.
/// - Interactive orbit camera (A/D orbit, W/S or wheel zoom, Reset Cam).
/// - Time controls (Pause, 0.1x / 0.25x / 0.5x / 1x slow-mo, Space trigger).
/// - Lighting backdrop toggle (Dark / Dusk / Day).
/// </summary>
[Title( "Spell VFX Fire Pilot Showcase" ), Category( "Spell VFX" )]
public sealed class SpellVfxFirePilotShowcase : Component
{
	public const int TimelineFps = 60;
	private const float StepDt = 1f / TimelineFps;
	private const string DefaultSpellPath = ClientVfxSystem.FireballDefinitionPath;
	private const float InchesPerCm = 1f / 2.54f;
	private const float DashAnticipation = 0.10f;
	private const string PreviewIdleSequence = "AvatarMenu_Idle_01";
	private const string PreviewSprintSequence = "Sprint_N_m";
	private const float TetherPreviewDuration = 7f;

	[Property] public ClientVfxSystem VfxSystem { get; set; }
	[Property] public SpellVfxDefinition SpellAsset { get; set; }
	[Property] public SpellElementId PilotElement { get; set; } = SpellElementId.Fire;
	[Property] public string InitialSpellPath { get; set; } = DefaultSpellPath;
	[Property] public StudioViewMode InitialMode { get; set; } = StudioViewMode.Full;
	[Property] public StudioLightingMode InitialLighting { get; set; } = StudioLightingMode.Dark;
	[Property] public GameObject AuraAvatar { get; set; }
	[Property] public GameObject AuraWeapon { get; set; }
	[Property] public GameObject TetherAnchor { get; set; }

	public StudioViewMode CurrentMode { get; private set; }
	public StudioLightingMode CurrentLighting { get; private set; }
	public SpellVfxDefinition CurrentSpell { get; private set; }
	public string CurrentSpellPath => CurrentSpell is not null && _spellPaths.TryGetValue( CurrentSpell, out string p ) ? p : CurrentSpell?.ResourcePath;
	public IReadOnlyList<SpellVfxDefinition> AvailableSpells => _availableSpells;
	public IReadOnlyList<SpellVfxLayerDef> VisibleLayers => _visibleLayers;
	public string IsolatedLayerId { get; private set; }
	public bool IsPaused { get; private set; }
	public float PlaybackSpeed { get; private set; } = 1.0f;
	public int CurrentFrame { get; private set; }
	public int EndFrame { get; private set; } = 168;
	public float CurrentTimeSeconds => CurrentFrame * StepDt;
	public float DurationSeconds => EndFrame * StepDt;
	public float OrbitDistance => _orbitDistance;
	public float LastFrameMs { get; private set; }
	public int PulseCount { get; private set; }
	public int StateVersion { get; private set; }

	private Vector3 _focusCenter = new( 0f, 0f, 52f );
	private const float DefaultYaw = -90f;
	private const float DefaultPitch = 10f;
	private const float ZonePitch = 26f;
	private const float DefaultDistance = 240f;
	private const string FireZoneSpellPath = "spell_vfx/spells/fire-zone.svfx";

	private readonly List<SpellVfxDefinition> _availableSpells = new();
	private readonly Dictionary<SpellVfxDefinition, string> _spellPaths = new();
	private readonly List<SpellVfxLayerDef> _visibleLayers = new();
	private readonly HashSet<string> _mutedLayerIds = new( StringComparer.OrdinalIgnoreCase );
	private readonly Dictionary<string, float> _flightTimeAccumulators = new( StringComparer.OrdinalIgnoreCase );
	private readonly Dictionary<string, float> _flightDistanceCreditsCm = new( StringComparer.OrdinalIgnoreCase );

	private GameObject _showcaseRoot;
	private GameObject _meshDisplayGroup;
	private GameObject _headDisplayObject;
	private GameObject _trailDisplayObject;
	private DirectionalLight _sun;
	private SkyBox2D _skybox;
	private CameraComponent _camera;

	private float _yaw = DefaultYaw;
	private float _pitch = DefaultPitch;
	private float _orbitDistance = DefaultDistance;
	private float _frameRemainder;
	private int _timelineSeed = 20261225;
	private float _pendingExplosionTimer = -1f;
	private Transform _avatarStart;
	private Transform _weaponStart;
	private SkinnedModelRenderer _auraAvatarRenderer;
	private SkinnedModelRenderer _tetherAnchorRenderer;
	private bool _auraPreviewRegistered;
	private bool _dashPreviewRegistered;
	private bool _trailPreviewRegistered;
	private bool _tetherPreviewRegistered;
	private bool _pilotAudioSuppressed;
	private bool IsElementalPreview => CurrentSpell?.Element is SpellElementId.Lightning or SpellElementId.Water or SpellElementId.Arcane or SpellElementId.Corruption;

	protected override void OnEnabled()
	{
		if ( Application.IsHeadless ) return;

		ResolveSceneReferences();
		if ( AuraAvatar.IsValid() )
		{
			_avatarStart = AuraAvatar.WorldTransform;
			_auraAvatarRenderer = AuraAvatar.Components.Get<SkinnedModelRenderer>();
			if ( _auraAvatarRenderer.IsValid() )
			{
				_auraAvatarRenderer.UseAnimGraph = false;
				_auraAvatarRenderer.Sequence.Name = PreviewIdleSequence;
				_auraAvatarRenderer.Sequence.PlaybackRate = 0f;
			}
		}
		if ( AuraWeapon.IsValid() ) _weaponStart = AuraWeapon.WorldTransform;
		if ( TetherAnchor.IsValid() )
		{
			_tetherAnchorRenderer = TetherAnchor.Components.Get<SkinnedModelRenderer>( FindMode.EverythingInSelf );
			if ( _tetherAnchorRenderer.IsValid() )
			{
				_tetherAnchorRenderer.UseAnimGraph = false;
				_tetherAnchorRenderer.Sequence.Name = PreviewIdleSequence;
				_tetherAnchorRenderer.Sequence.PlaybackRate = 0f;
			}
		}
		SpellVfxMeshLibrary.EnsureInitialized();
		RefreshAvailableSpells();
		SelectSpellInternal( SpellAsset ?? FindDefaultSpell() );

		CurrentMode = InitialMode;
		if ( IsElementalPreview && CurrentMode == StudioViewMode.Meshes ) CurrentMode = StudioViewMode.Full;
		IsolatedLayerId = null;
		RebuildVisibleLayers();

		SetLightingMode( InitialLighting );
		ResetCamera();
		BuildStaticDisplay();
		ApplyModeVisibility();

		if ( CurrentSpell is null )
		{
			Log.Warning( $"[SpellVfxStudio] Aucun SpellVfxDefinition trouve ({DefaultSpellPath})." );
		}
		else
		{
			Log.Info( $"[SpellVfxStudio] Loaded spell='{CurrentSpell.DisplayName}' layers={CurrentSpell.Layers?.Count ?? 0} mode={CurrentMode}" );
		}

		if ( VfxSystem.IsValid() )
		{
			VfxSystem.SetManualSimulation( true );
		}

		PulseCount = 0;
		Restart( newSeed: false );
	}

	protected override void OnDisabled()
	{
		if ( Application.IsHeadless ) return;

		if ( VfxSystem.IsValid() )
		{
			VfxSystem.StopAllVfxAudio();
			VfxSystem.SetAudioPaused( false );
			VfxSystem.SetManualSimulation( false );
		}

		if ( _showcaseRoot.IsValid() )
		{
			_showcaseRoot.Destroy();
		}
		_showcaseRoot = null;
		_meshDisplayGroup = null;
		_headDisplayObject = null;
		_trailDisplayObject = null;
	}

	protected override void OnUpdate()
	{
		if ( Application.IsHeadless ) return;

		LastFrameMs = Time.Delta > 0f ? Time.Delta * 1000f : LastFrameMs;

		ResolveSceneReferences();
		if ( CurrentSpell is null )
		{
			RefreshAvailableSpells();
			SpellVfxDefinition found = SpellAsset ?? FindDefaultSpell();
			if ( found is not null )
			{
				SelectSpellInternal( found );
				ResetCamera();
				RebuildVisibleLayers();
				ApplyModeVisibility();
				Restart( newSeed: false );
			}
		}

		if ( VfxSystem.IsValid() && !VfxSystem.ManualSimulation )
		{
			VfxSystem.SetManualSimulation( true );
			Restart( newSeed: false );
		}

		HandleInput();
		UpdateCameraTransform();

		if ( !VfxSystem.IsValid() || IsPaused )
			return;

		_frameRemainder += Time.Delta * PlaybackSpeed * TimelineFps;
		int steps = Math.Min( (int)_frameRemainder, 8 );
		if ( steps <= 0 )
			return;

		_frameRemainder -= steps;
		for ( int i = 0; i < steps; i++ )
		{
			if ( CurrentFrame >= EndFrame )
			{
				if ( CurrentSpell?.IsAura == true || CurrentSpell?.IsTether == true )
				{
					// Loop the subjects' motion without clearing a persistent aura.
					CurrentFrame = 0;
					AdvanceOneFrame();
					continue;
				}
				ResetToFrameZero();
			}
			else
			{
				AdvanceOneFrame();
			}
		}
	}

	public void Restart( bool newSeed = true )
	{
		if ( newSeed ) _timelineSeed++;
		EndFrame = ComputeEndFrame();
		if ( VfxSystem.IsValid() ) VfxSystem.SetAudioPaused( false );
		ResetToFrameZero();
		IsPaused = false;
		StateVersion++;
	}

	public void SeekFrame( int targetFrame, bool pauseOnSeek = true )
	{
		if ( Application.IsHeadless || !VfxSystem.IsValid() )
			return;

		int clamped = Math.Clamp( targetFrame, 0, Math.Max( 1, EndFrame ) );
		if ( pauseOnSeek )
		{
			IsPaused = true;
			VfxSystem.SetAudioPaused( true );
		}
		StateVersion++;

		if ( clamped == CurrentFrame )
			return;

		VfxSystem.StopAllVfxAudio();
		RunWithoutAudio( () =>
		{
			if ( clamped < CurrentFrame )
			{
				ResetToFrameZero();
			}

			while ( CurrentFrame < clamped )
			{
				AdvanceOneFrame();
			}
		} );
	}

	private void RunWithoutAudio( Action action )
	{
		if ( !VfxSystem.IsValid() )
		{
			action();
			return;
		}

		bool wasSuppressed = _pilotAudioSuppressed;
		_pilotAudioSuppressed = true;
		VfxSystem.SetAudioSuppressed( true );
		try
		{
			action();
		}
		finally
		{
			_pilotAudioSuppressed = wasSuppressed;
			if ( VfxSystem.IsValid() ) VfxSystem.SetAudioSuppressed( wasSuppressed );
		}
	}

	public void StepFrame( int deltaFrames )
	{
		SeekFrame( CurrentFrame + deltaFrames, pauseOnSeek: true );
	}

	private void ResetToFrameZero()
	{
		CurrentFrame = 0;
		_frameRemainder = 0f;
		_pendingExplosionTimer = -1f;
		ResetFlightAccumulators();
		UpdateAuraPreviewPose( 0f );
		_auraPreviewRegistered = false;
		UpdateDashPreviewPose( 0f );
		_dashPreviewRegistered = false;
		UpdateTrailPreviewPose( 0f );
		_trailPreviewRegistered = false;
		UpdateTetherPreviewPose( 0f );
		_tetherPreviewRegistered = false;

		if ( !VfxSystem.IsValid() ) return;

		VfxSystem.StopAllVfxAudio();
		VfxSystem.ResetSimulation( _timelineSeed );
		if ( CurrentSpell?.IsAura != true && CurrentSpell?.IsDash != true && CurrentSpell?.IsTrail != true
			&& CurrentSpell?.IsTether != true ) TriggerAction();
	}

	private void AdvanceOneFrame()
	{
		if ( !VfxSystem.IsValid() ) return;

		UpdateAuraPreviewPose( (CurrentFrame + 1) * StepDt );
		if ( CurrentSpell?.IsDash == true )
		{
			if ( !_dashPreviewRegistered && (CurrentFrame + 1) * StepDt > DashAnticipation ) TriggerAction();
			UpdateDashPreviewPose( (CurrentFrame + 1) * StepDt );
		}
		if ( CurrentSpell?.IsTrail == true )
		{
			if ( !_trailPreviewRegistered ) TriggerAction();
			UpdateTrailPreviewPose( (CurrentFrame + 1) * StepDt );
		}
		if ( CurrentSpell?.IsTether == true )
		{
			UpdateTetherPreviewPose( (CurrentFrame + 1) * StepDt );
			if ( !_tetherPreviewRegistered ) TriggerAction();
		}
		if ( CurrentSpell?.IsAura == true && !_auraPreviewRegistered )
		{
			// Start at the first simulation step, once both scene targets can be registered.
			TriggerAction();
		}
		if ( _pendingExplosionTimer >= 0f )
		{
			_pendingExplosionTimer -= StepDt;
			if ( _pendingExplosionTimer <= 0f )
			{
				_pendingExplosionTimer = -1f;
				if ( CurrentSpell is not null && CurrentSpell.Layers is { Count: > 0 } )
				{
					VfxSystem.TriggerExplosionFromDefinition( CurrentSpell, _focusCenter, IsLayerActiveInStudio );
				}
				else
				{
					VfxSystem.TriggerFireballExplosion( _focusCenter, emitLightAndDecal: true );
				}
			}
		}

		SpellVfxLayerDef isolated = GetIsolatedLayer();
		if ( isolated is not null )
		{
			if ( isolated.Kind is SpellVfxLayerKind.FlightFlames or SpellVfxLayerKind.FlightSmoke )
			{
				EmitContinuousFlightLayer( isolated, StepDt );
			}
		}
		else if ( CurrentMode == StudioViewMode.Flight )
		{
			EmitFlightLoopLayers( StepDt );
		}

		VfxSystem.StepSimulation( StepDt );
		CurrentFrame++;
	}

	private int ComputeEndFrame()
	{
		if ( CurrentSpell?.IsAura == true ) return TimelineFps * 8;
		if ( CurrentSpell?.IsContactImpact == true ) return TimelineFps * 3 / 2;
		if ( CurrentSpell?.IsDash == true )
			return (int)MathF.Ceiling( (DashAnticipation + CurrentSpell.DashDurationSeconds + 1.15f) * TimelineFps );
		if ( CurrentSpell?.IsTrail == true )
			return ReferenceSlash.Value.Length > 1
				? (int)MathF.Ceiling( (ReferenceSlash.Value[^1].Time + 0.88f) * TimelineFps ) : 288;
		if ( CurrentSpell?.IsTether == true ) return (int)(TimelineFps * TetherPreviewDuration);
		if ( IsElementalPreview && CurrentMode == StudioViewMode.Flight ) return ComputeFullModeEndFrame();

		SpellVfxLayerDef isolated = GetIsolatedLayer();
		if ( isolated is not null )
		{
			if ( isolated.Kind is SpellVfxLayerKind.ProjectileHeadMesh or SpellVfxLayerKind.ProjectileTrailMesh or
				SpellVfxLayerKind.FlightFlames or SpellVfxLayerKind.FlightSmoke )
				return 120;

			return Math.Clamp( (int)MathF.Ceiling( ComputeLayerCycleInterval( isolated ) * TimelineFps ), 60, 510 );
		}

		if ( CurrentSpell?.IsGroundZone == true )
		{
			return (int)MathF.Ceiling( ComputeZoneDurationSeconds() * TimelineFps );
		}

		return CurrentMode switch
		{
			StudioViewMode.Full => ComputeFullModeEndFrame(),
			StudioViewMode.Explosion => (int)MathF.Ceiling( ComputeExplosionDurationSeconds() * TimelineFps ),
			StudioViewMode.Flight => 120,
			StudioViewMode.Meshes => 120,
			_ => 168
		};
	}

	private float ComputeZoneDurationSeconds()
	{
		float maxEnd = 0f;
		if ( CurrentSpell?.Layers is { Count: > 0 } layers )
		{
			for ( int i = 0; i < layers.Count; i++ )
			{
				SpellVfxLayerDef layer = layers[i];
				if ( layer is null || layer.Phase != SpellVfxPhase.Zone || !layer.Enabled )
					continue;
				float end = MathF.Max( 0f, layer.DelaySeconds ) + MathF.Max( 0f, layer.EmissionDuration ) + MathF.Max( 0f, layer.LifetimeMax );
				if ( end > maxEnd )
					maxEnd = end;
			}
		}

		return maxEnd > 0.1f ? Math.Clamp( maxEnd + 0.25f, 2.0f, 8.5f ) : 6.0f;
	}

	private float ComputeExplosionDurationSeconds()
	{
		float maxEnd = 0f;
		if ( CurrentSpell?.Layers is { Count: > 0 } layers )
		{
			for ( int i = 0; i < layers.Count; i++ )
			{
				SpellVfxLayerDef layer = layers[i];
				if ( layer is null || layer.Phase != SpellVfxPhase.Explosion || !layer.Enabled )
					continue;
				float end = MathF.Max( 0f, layer.DelaySeconds ) + MathF.Max( 0f, layer.EmissionDuration ) + MathF.Max( 0f, layer.LifetimeMax );
				if ( end > maxEnd )
					maxEnd = end;
			}
		}

		return maxEnd > 0.1f ? Math.Clamp( maxEnd + 0.20f, 1.5f, 5.5f ) : 4.6f;
	}

	private int ComputeFullModeEndFrame()
	{
		SpellElementId element = CurrentSpell?.Element ?? SpellElementId.Fire;
		float speed = CurrentSpell is not null && CurrentSpell.ProjectileSpeedUnits > 1f
			? CurrentSpell.ProjectileSpeedUnits
			: SpellProjectilePresets.Get( element ).SpeedUnits;
		float distance = CurrentSpell is not null && CurrentSpell.FlightDistanceUnits > 1f
			? CurrentSpell.FlightDistanceUnits
			: 280f;
		float flightDuration = speed > 1f ? distance / speed : 0.45f;
		return (int)MathF.Ceiling( (flightDuration + ComputeExplosionDurationSeconds()) * TimelineFps );
	}

	public void SelectSpell( SpellVfxDefinition spell )
	{
		if ( spell is null ) return;
		SelectSpellInternal( spell );
		if ( IsElementalPreview && CurrentMode == StudioViewMode.Meshes ) CurrentMode = StudioViewMode.Full;
		IsolatedLayerId = null;
		_mutedLayerIds.Clear();
		ResetCamera();
		RebuildVisibleLayers();
		ApplyModeVisibility();
		Restart( newSeed: false );
	}

	public void SetMode( StudioViewMode mode )
	{
		CurrentMode = mode;
		IsolatedLayerId = null;
		if ( CurrentSpell?.Element is SpellElementId.Arcane or SpellElementId.Corruption ) ResetCamera();
		RebuildVisibleLayers();
		ApplyModeVisibility();
		Restart( newSeed: false );
	}

	public void SetIsolatedLayer( string layerId )
	{
		if ( string.IsNullOrEmpty( layerId ) || string.Equals( IsolatedLayerId, layerId, StringComparison.OrdinalIgnoreCase ) )
		{
			IsolatedLayerId = null;
		}
		else
		{
			IsolatedLayerId = layerId;
		}

		ApplyModeVisibility();
		Restart( newSeed: false );
	}

	public bool IsLayerMuted( string layerId ) =>
		!string.IsNullOrEmpty( layerId ) && _mutedLayerIds.Contains( layerId );

	public bool IsLayerActiveInStudio( string layerId )
	{
		if ( string.IsNullOrEmpty( layerId ) ) return false;
		if ( !string.IsNullOrEmpty( IsolatedLayerId ) )
			return string.Equals( IsolatedLayerId, layerId, StringComparison.OrdinalIgnoreCase );
		return !_mutedLayerIds.Contains( layerId );
	}

	public void ToggleLayerMute( string layerId )
	{
		if ( string.IsNullOrEmpty( layerId ) ) return;

		if ( !_mutedLayerIds.Add( layerId ) )
		{
			_mutedLayerIds.Remove( layerId );
		}

		if ( !string.IsNullOrEmpty( IsolatedLayerId ) && string.Equals( IsolatedLayerId, layerId, StringComparison.OrdinalIgnoreCase ) )
		{
			IsolatedLayerId = null;
		}

		ApplyModeVisibility();
		int keepFrame = CurrentFrame;
		RunWithoutAudio( () =>
		{
			ResetToFrameZero();
			while ( CurrentFrame < keepFrame )
			{
				AdvanceOneFrame();
			}
		} );
		StateVersion++;
	}

	public SpellVfxLayerDef GetIsolatedLayer() =>
		string.IsNullOrEmpty( IsolatedLayerId ) ? null : CurrentSpell?.FindLayer( IsolatedLayerId );

	public void SetLightingMode( StudioLightingMode mode )
	{
		CurrentLighting = mode;
		ResolveSceneReferences();

		Color bg;
		float sunIntensity;
		Color sunColor;
		Color skyTint;

		switch ( mode )
		{
			case StudioLightingMode.Dark:
				bg = new Color( 0.03f, 0.035f, 0.045f, 1f );
				sunIntensity = 0.22f;
				sunColor = new Color( 0.72f, 0.80f, 0.96f, 1f );
				skyTint = new Color( 0.08f, 0.09f, 0.12f, 1f );
				break;
			case StudioLightingMode.Dusk:
				bg = new Color( 0.14f, 0.11f, 0.13f, 1f );
				sunIntensity = 0.65f;
				sunColor = new Color( 1.0f, 0.78f, 0.62f, 1f );
				skyTint = new Color( 0.36f, 0.28f, 0.32f, 1f );
				break;
			default:
				bg = new Color( 0.42f, 0.48f, 0.56f, 1f );
				sunIntensity = 1.8f;
				sunColor = new Color( 0.96f, 0.97f, 1.0f, 1f );
				skyTint = Color.White;
				break;
		}

		if ( _camera.IsValid() ) _camera.BackgroundColor = bg;
		if ( _sun.IsValid() )
		{
			_sun.Intensity = sunIntensity;
			_sun.LightColor = sunColor;
		}
		if ( _skybox.IsValid() ) _skybox.Tint = skyTint;
		StateVersion++;
	}

	public void SetPlaybackSpeed( float speed )
	{
		PlaybackSpeed = Math.Clamp( speed, 0.05f, 2.0f );
		IsPaused = false;
		if ( VfxSystem.IsValid() ) VfxSystem.SetAudioPaused( false );
		StateVersion++;
	}

	public void TogglePause()
	{
		IsPaused = !IsPaused;
		if ( VfxSystem.IsValid() ) VfxSystem.SetAudioPaused( IsPaused );
		StateVersion++;
	}

	public void ResetCamera()
	{
		bool isZone = CurrentSpell?.IsGroundZone == true;
		bool isAura = CurrentSpell?.IsAura == true;
		bool isContact = CurrentSpell?.IsContactImpact == true;
		bool isDash = CurrentSpell?.IsDash == true;
		bool isTrail = CurrentSpell?.IsTrail == true;
		bool isTether = CurrentSpell?.IsTether == true;
		_focusCenter = new Vector3( 0f, 0f, isZone ? 18f : isTrail ? 48f : isAura || isDash ? 36f : 52f );
		_yaw = isAura ? 180f : isDash ? -144f : isTrail ? -125f : DefaultYaw;
		if ( isContact && CurrentSpell.Element == SpellElementId.Arcane ) _yaw = -135f;
		if ( isContact && CurrentSpell.Element == SpellElementId.Corruption ) _yaw = -148f;
		_pitch = isZone ? ZonePitch : isTrail ? 16f : isAura || isDash ? 7f : DefaultPitch;
		_orbitDistance = isAura ? 192f : isContact ? 145f : isTrail ? 220f : isDash ? Math.Max( 230f, CurrentSpell.DashDistanceUnits * 1.12f ) : DefaultDistance;
		if ( isTrail && ReferenceSlash.Value.Length > 1 )
			_orbitDistance = 310f;
		bool isWater = CurrentSpell?.Element == SpellElementId.Water;
		if ( IsElementalPreview && !isZone && !isAura && !isContact && !isDash && !isTrail && !isTether )
		{
			_focusCenter = new Vector3( -CurrentSpell.FlightDistanceUnits * 0.5f, 0f, 52f );
			_orbitDistance = Math.Max( 240f, CurrentSpell.FlightDistanceUnits * 0.9f ) + (isWater ? 40f : 0f);
		}
		if ( isZone && isWater )
		{
			_focusCenter = new Vector3( 0f, 0f, 12f );
			_pitch = 32f;
			_orbitDistance = Math.Max( 260f, CurrentSpell.ZoneRadiusUnits * 3.25f );
		}
		if ( CurrentSpell?.Element is SpellElementId.Arcane or SpellElementId.Corruption )
		{
			if ( isZone )
			{
				_pitch = 26f;
				_orbitDistance = Math.Max( 220f, CurrentSpell.ZoneRadiusUnits * 3.1f );
			}
			else if ( CurrentMode == StudioViewMode.Explosion && !isAura && !isContact && !isDash && !isTrail && !isTether )
			{
				_focusCenter = Vector3.Up * 52f;
				_yaw = -138f;
				_orbitDistance = 178f;
			}
		}
		if ( isTether )
		{
			_focusCenter = new Vector3( 0f, 4f, 36f );
			_yaw = -157f;
			_pitch = 10f;
			_orbitDistance = 270f;
		}
		UpdateCameraTransform();
	}

	public void TriggerAction()
	{
		if ( Application.IsHeadless || !VfxSystem.IsValid() )
			return;

		PulseCount++;
		if ( IsElementalPreview )
		{
			TriggerElementalPreview();
			return;
		}
		if ( CurrentSpell?.IsTether == true )
		{
			_tetherPreviewRegistered = true;
			VfxSystem.AttachFireTether( TetherAnchor, Vector3.Up * 49f, AuraAvatar, Vector3.Up * 46f,
				CurrentSpell, IsLayerActiveInStudio );
			return;
		}
		if ( CurrentSpell?.IsDash == true )
		{
			_dashPreviewRegistered = true;
			VfxSystem.BeginFireDash( AuraAvatar, CurrentSpell, new Vector3( 0f, 0f, 40f ), IsLayerActiveInStudio );
			return;
		}
		if ( CurrentSpell?.IsTrail == true )
		{
			_trailPreviewRegistered = true;
			VfxSystem.BeginFireTrail( AuraWeapon, CurrentSpell, new Vector3( -4f, 18.5f, -24f ), new Vector3( -11f, -19f, 24f ),
				fallbackRadius: 4f, isLayerEnabled: IsLayerActiveInStudio );
			return;
		}
		if ( CurrentSpell?.IsAura == true )
		{
			_auraPreviewRegistered = true;
			VfxSystem.AttachFireAura( AuraAvatar, CurrentSpell, new Vector3( 0f, 0f, 12f ), new Vector3( 0f, 0f, 64f ),
				14f, isLayerEnabled: IsLayerActiveInStudio, humanoidHalo: true );
			RunWithoutAudio( () =>
				VfxSystem.AttachFireAura( AuraWeapon, CurrentSpell, new Vector3( -4f, 18.5f, -24f ), new Vector3( -11f, -19f, 24f ),
					3.2f, density: 0.65f, isLayerEnabled: IsLayerActiveInStudio, bladeHalo: true ) );
			return;
		}

		SpellVfxLayerDef isolated = GetIsolatedLayer();
		if ( isolated is not null )
		{
			if ( isolated.Kind is SpellVfxLayerKind.ProjectileHeadMesh or SpellVfxLayerKind.ProjectileTrailMesh or
				SpellVfxLayerKind.FlightFlames or SpellVfxLayerKind.FlightSmoke )
				return;

			float scale = CurrentSpell is not null ? CurrentSpell.ImpactScale : 1.0f;
			Vector3 origin = isolated.Phase == SpellVfxPhase.Zone ? Vector3.Zero : _focusCenter;
			float zoneRadius = isolated.Phase == SpellVfxPhase.Zone && CurrentSpell is not null ? CurrentSpell.ZoneRadiusUnits : 0f;
			VfxSystem.TriggerSingleLayer( isolated, origin, Vector3.Forward, scale, zoneRadius );
			return;
		}

		if ( CurrentSpell?.IsGroundZone == true )
		{
			VfxSystem.TriggerGroundZoneFromDefinition( CurrentSpell, Vector3.Zero, IsLayerActiveInStudio );
			return;
		}

		if ( CurrentSpell?.IsContactImpact == true )
		{
			VfxSystem.TriggerContactImpactFromDefinition( CurrentSpell, _focusCenter, IsLayerActiveInStudio );
			return;
		}

		switch ( CurrentMode )
		{
			case StudioViewMode.Full:
			{
				SpellElementId element = CurrentSpell?.Element ?? SpellElementId.Fire;
				float speed = CurrentSpell is not null && CurrentSpell.ProjectileSpeedUnits > 1f
					? CurrentSpell.ProjectileSpeedUnits
					: SpellProjectilePresets.Get( element ).SpeedUnits;
				float distance = CurrentSpell is not null && CurrentSpell.FlightDistanceUnits > 1f
					? CurrentSpell.FlightDistanceUnits
					: 280f;
				Vector3 startPos = _focusCenter - Vector3.Forward * distance;
				float flightDuration = speed > 1f ? distance / speed : 0.45f;
				// heavyImpact: false so explosion is triggered via TriggerExplosionFromDefinition respecting muted layers.
				VfxSystem.SpawnProjectile( element, startPos, Vector3.Forward, heavyImpact: false, lifetimeOverride: flightDuration );
				_pendingExplosionTimer = flightDuration;
				break;
			}
			case StudioViewMode.Explosion:
				if ( CurrentSpell is not null )
				{
					VfxSystem.TriggerExplosionFromDefinition( CurrentSpell, _focusCenter, IsLayerActiveInStudio );
				}
				else
				{
					VfxSystem.TriggerFireballExplosion( _focusCenter, emitLightAndDecal: true );
				}
				break;
			case StudioViewMode.Flight:
			case StudioViewMode.Meshes:
				break;
		}
	}

	private void TriggerElementalPreview()
	{
		if ( CurrentSpell.IsAura )
		{
			_auraPreviewRegistered = true;
			VfxSystem.BeginElementalVfx( CurrentSpell, Vector3.Zero, Vector3.Forward, AuraAvatar, layerFilter: IsElementalLayerActive );
			RunWithoutAudio( () =>
				VfxSystem.BeginElementalVfx( CurrentSpell, Vector3.Zero, Vector3.Forward, AuraWeapon, layerFilter: IsElementalLayerActive ) );
			return;
		}
		if ( CurrentSpell.IsDash )
		{
			_dashPreviewRegistered = true;
			VfxSystem.BeginElementalVfx( CurrentSpell, Vector3.Zero, Vector3.Forward, AuraAvatar, layerFilter: IsElementalLayerActive );
			return;
		}
		if ( CurrentSpell.IsTrail )
		{
			_trailPreviewRegistered = true;
			VfxSystem.BeginElementalVfx( CurrentSpell, Vector3.Zero, Vector3.Forward, AuraWeapon, layerFilter: IsElementalLayerActive );
			return;
		}
		if ( CurrentSpell.IsTether )
		{
			_tetherPreviewRegistered = true;
			VfxSystem.BeginElementalVfx( CurrentSpell, Vector3.Zero, Vector3.Forward, TetherAnchor, AuraAvatar, IsElementalLayerActive );
			return;
		}

		Vector3 origin = CurrentSpell.IsGroundZone ? Vector3.Zero : _focusCenter;
		if ( !CurrentSpell.IsGroundZone && !CurrentSpell.IsContactImpact )
		{
			// Center the full flight on the camera. Explosion-only starts at the same endpoint.
			Vector3 impact = CurrentSpell.Element is SpellElementId.Arcane or SpellElementId.Corruption
				? Vector3.Up * 52f
				: _focusCenter + Vector3.Forward * (CurrentSpell.FlightDistanceUnits * 0.5f);
			SpellVfxLayerDef isolated = GetIsolatedLayer();
			bool explosionOnly = CurrentMode == StudioViewMode.Explosion || isolated?.Phase == SpellVfxPhase.Explosion;
			origin = explosionOnly ? impact : impact - Vector3.Forward * CurrentSpell.FlightDistanceUnits;
		}
		VfxSystem.BeginElementalVfx( CurrentSpell, origin, Vector3.Forward, layerFilter: IsElementalLayerActive );
	}

	private bool IsElementalLayerActive( string layerId )
	{
		if ( !IsLayerActiveInStudio( layerId ) ) return false;
		SpellVfxLayerDef layer = CurrentSpell?.FindLayer( layerId );
		if ( layer is null ) return false;
		if ( CurrentSpell.IsAura || CurrentSpell.IsDash || CurrentSpell.IsTrail || CurrentSpell.IsTether ||
			CurrentSpell.IsContactImpact || CurrentSpell.IsGroundZone ) return true;
		return CurrentMode switch
		{
			StudioViewMode.Flight => layer.Phase == SpellVfxPhase.Flight,
			StudioViewMode.Explosion => layer.Phase == SpellVfxPhase.Explosion,
			StudioViewMode.Meshes => layer.Phase == SpellVfxPhase.Flight,
			_ => true
		};
	}

	private void EmitFlightLoopLayers( float dt )
	{
		if ( CurrentSpell?.Layers is null ) return;

		for ( int i = 0; i < CurrentSpell.Layers.Count; i++ )
		{
			SpellVfxLayerDef layer = CurrentSpell.Layers[i];
			if ( layer is null || layer.Phase != SpellVfxPhase.Flight || !layer.Enabled || !IsLayerActiveInStudio( layer.Id ) )
				continue;

			if ( layer.Kind is SpellVfxLayerKind.FlightFlames or SpellVfxLayerKind.FlightSmoke )
			{
				EmitContinuousFlightLayer( layer, dt );
			}
		}
	}

	private void EmitContinuousFlightLayer( SpellVfxLayerDef layer, float dt )
	{
		if ( layer is null || !VfxSystem.IsValid() ) return;

		int toEmit = 0;
		if ( layer.EmissionRate > 0f )
		{
			float acc = _flightTimeAccumulators.TryGetValue( layer.Id, out float prev ) ? prev : 0f;
			acc += layer.EmissionRate * dt;
			int n = (int)acc;
			if ( n > 0 )
			{
				acc -= n;
				toEmit += n;
			}
			_flightTimeAccumulators[layer.Id] = acc;
		}

		if ( layer.DistancePerParticleCm > 0f )
		{
			float speedUnits = CurrentSpell is not null && CurrentSpell.ProjectileSpeedUnits > 0f
				? CurrentSpell.ProjectileSpeedUnits
				: 850f;
			float credit = _flightDistanceCreditsCm.TryGetValue( layer.Id, out float prevDist ) ? prevDist : 0f;
			credit += speedUnits * dt / InchesPerCm;
			while ( credit >= layer.DistancePerParticleCm )
			{
				credit -= layer.DistancePerParticleCm;
				toEmit++;
			}
			_flightDistanceCreditsCm[layer.Id] = credit;
		}

		if ( toEmit <= 0 ) return;

		if ( layer.Kind == SpellVfxLayerKind.FlightFlames )
		{
			VfxSystem.EmitFlightFlames( _focusCenter, Vector3.Forward, toEmit );
		}
		else if ( layer.Kind == SpellVfxLayerKind.FlightSmoke )
		{
			VfxSystem.EmitFlightSmoke( _focusCenter, Vector3.Forward, toEmit );
		}
	}

	private void ResetFlightAccumulators()
	{
		_flightTimeAccumulators.Clear();
		_flightDistanceCreditsCm.Clear();
	}

	private static float ComputeLayerCycleInterval( SpellVfxLayerDef layer )
	{
		if ( layer is null ) return 2.0f;
		float active = layer.DelaySeconds + layer.EmissionDuration + MathF.Max( layer.LifetimeMax, 0.5f );
		return Math.Clamp( active + 0.35f, 1.4f, 8.5f );
	}

	private void RefreshAvailableSpells()
	{
		_availableSpells.Clear();
		_spellPaths.Clear();
		TryAddSpellByPath( DefaultSpellPath );
		TryAddSpellByPath( FireZoneSpellPath );
		TryAddSpellByPath( ClientVfxSystem.FireAuraDefinitionPath );
		TryAddSpellByPath( ClientVfxSystem.FireHitDefinitionPath );
		TryAddSpellByPath( ClientVfxSystem.FireDashDefinitionPath );
		TryAddSpellByPath( ClientVfxSystem.FireTrailDefinitionPath );
		TryAddSpellByPath( ClientVfxSystem.FireTetherDefinitionPath );
		foreach ( string element in new[] { "lightning", "water", "arcane", "corruption" } )
		{
			foreach ( string primitive in new[] { "projectile", "hit", "zone", "aura", "dash", "trail", "tether" } )
				TryAddSpellByPath( $"spell_vfx/spells/{element}-{primitive}.svfx" );
		}

		foreach ( SpellVfxDefinition def in ResourceLibrary.GetAll<SpellVfxDefinition>() )
		{
			if ( def is not null && def.Element == PilotElement && !_availableSpells.Contains( def ) )
			{
				string path = def.ResourcePath;
				if ( !string.IsNullOrEmpty( path ) )
				{
					def.EnsureLoadedFromJson( path );
					_spellPaths[def] = path;
				}
				_availableSpells.Add( def );
			}
		}
	}

	private void TryAddSpellByPath( string path )
	{
		SpellVfxDefinition def = SpellVfxDefinition.LoadFromPath( path );

		if ( def is not null && def.Element == PilotElement && !_availableSpells.Contains( def ) )
		{
			_spellPaths[def] = path;
			_availableSpells.Add( def );
		}
	}

	private SpellVfxDefinition FindDefaultSpell()
	{
		foreach ( SpellVfxDefinition spell in _availableSpells )
		{
			if ( _spellPaths.TryGetValue( spell, out string path ) && string.Equals( path, InitialSpellPath, StringComparison.OrdinalIgnoreCase ) )
				return spell;
		}
		return _availableSpells.Count > 0 ? _availableSpells[0] : null;
	}

	private void SelectSpellInternal( SpellVfxDefinition spell )
	{
		if ( spell is not null )
		{
			string path = _spellPaths.TryGetValue( spell, out string mapped ) && !string.IsNullOrEmpty( mapped )
				? mapped
				: (string.IsNullOrEmpty( spell.ResourcePath ) ? DefaultSpellPath : spell.ResourcePath);
			spell.EnsureLoadedFromJson( path );
		}
		CurrentSpell = spell;
		if ( spell is not null && !_availableSpells.Contains( spell ) )
		{
			_availableSpells.Add( spell );
		}
	}

	private void RebuildVisibleLayers()
	{
		_visibleLayers.Clear();
		if ( CurrentSpell?.Layers is null ) return;

		for ( int i = 0; i < CurrentSpell.Layers.Count; i++ )
		{
			SpellVfxLayerDef layer = CurrentSpell.Layers[i];
			if ( layer is null ) continue;

			bool include = CurrentSpell.IsAura ? layer.Phase == SpellVfxPhase.Aura
				: CurrentSpell.IsDash ? layer.Phase == SpellVfxPhase.Dash
				: CurrentSpell.IsTrail ? layer.Phase == SpellVfxPhase.Trail
				: CurrentSpell.IsTether ? layer.Phase == SpellVfxPhase.Tether
				: CurrentSpell.IsContactImpact ? layer.Phase == SpellVfxPhase.Contact
				: CurrentSpell.IsGroundZone
				? layer.Phase == SpellVfxPhase.Zone
				: CurrentMode switch
				{
					StudioViewMode.Full => true,
					StudioViewMode.Flight => layer.Phase == SpellVfxPhase.Flight,
					StudioViewMode.Explosion => layer.Phase == SpellVfxPhase.Explosion,
					StudioViewMode.Meshes => layer.Kind is SpellVfxLayerKind.ProjectileHeadMesh or SpellVfxLayerKind.ProjectileTrailMesh,
					_ => true
				};

			if ( include )
			{
				_visibleLayers.Add( layer );
			}
		}
	}

	private void HandleInput()
	{
		float dt = Time.Delta > 0f ? Time.Delta : 0.016f;
		if ( Input.Down( "Left" ) ) _yaw += 75f * dt;
		if ( Input.Down( "Right" ) ) _yaw -= 75f * dt;
		if ( Input.Down( "Forward" ) ) _orbitDistance = Math.Clamp( _orbitDistance - 160f * dt, 45f, 480f );
		if ( Input.Down( "Backward" ) ) _orbitDistance = Math.Clamp( _orbitDistance + 160f * dt, 45f, 480f );

		float wheel = Input.MouseWheel.y;
		if ( MathF.Abs( wheel ) > 0.01f )
		{
			_orbitDistance = Math.Clamp( _orbitDistance - wheel * 16f, 45f, 480f );
		}

		if ( Input.Pressed( "Jump" ) )
		{
			Restart( newSeed: true );
		}
	}

	private void UpdateCameraTransform()
	{
		if ( !_camera.IsValid() ) return;

		float yawRad = _yaw * (MathF.PI / 180f);
		float pitchRad = _pitch * (MathF.PI / 180f);
		float cosP = MathF.Cos( pitchRad );
		Vector3 offset = new(
			MathF.Cos( yawRad ) * cosP * _orbitDistance,
			MathF.Sin( yawRad ) * cosP * _orbitDistance,
			MathF.Sin( pitchRad ) * _orbitDistance );

		_camera.WorldPosition = _focusCenter + offset;
		Vector3 lookDir = (_focusCenter - _camera.WorldPosition).Normal;
		_camera.WorldRotation = Rotation.LookAt( lookDir, Vector3.Up );
	}

	private void ApplyModeVisibility()
	{
		bool isAura = CurrentSpell?.IsAura == true;
		bool isDash = CurrentSpell?.IsDash == true;
		bool isTrail = CurrentSpell?.IsTrail == true;
		bool isTether = CurrentSpell?.IsTether == true;
		if ( AuraAvatar.IsValid() ) AuraAvatar.Enabled = isAura || isDash || isTether;
		if ( AuraWeapon.IsValid() ) AuraWeapon.Enabled = isAura || isTrail;
		if ( TetherAnchor.IsValid() ) TetherAnchor.Enabled = isTether;
		if ( !_meshDisplayGroup.IsValid() ) return;

		if ( isAura || isDash || isTrail || isTether || IsElementalPreview )
		{
			_meshDisplayGroup.Enabled = false;
			return;
		}

		SpellVfxLayerDef isolated = GetIsolatedLayer();
		if ( isolated is not null )
		{
			bool showHead = isolated.Kind == SpellVfxLayerKind.ProjectileHeadMesh;
			bool showTrail = isolated.Kind == SpellVfxLayerKind.ProjectileTrailMesh;
			_meshDisplayGroup.Enabled = showHead || showTrail;
			if ( _headDisplayObject.IsValid() ) _headDisplayObject.Enabled = showHead;
			if ( _trailDisplayObject.IsValid() ) _trailDisplayObject.Enabled = showTrail;
			return;
		}

		bool showMeshes = CurrentSpell?.IsGroundZone != true && CurrentSpell?.IsContactImpact != true
			&& CurrentMode is StudioViewMode.Flight or StudioViewMode.Meshes;
		_meshDisplayGroup.Enabled = showMeshes;
		if ( _headDisplayObject.IsValid() ) _headDisplayObject.Enabled = showMeshes && IsLayerKindActive( SpellVfxLayerKind.ProjectileHeadMesh );
		if ( _trailDisplayObject.IsValid() ) _trailDisplayObject.Enabled = showMeshes && IsLayerKindActive( SpellVfxLayerKind.ProjectileTrailMesh );
	}

	private void UpdateAuraPreviewPose( float time )
	{
		if ( CurrentSpell?.IsAura != true ) return;
		float phase = time * (MathF.Tau / 8f);
		if ( AuraAvatar.IsValid() )
		{
			AuraAvatar.WorldPosition = _avatarStart.Position + Vector3.Left * (MathF.Sin( phase * 2f ) * 15f);
			AuraAvatar.WorldRotation = _avatarStart.Rotation * Rotation.FromYaw( MathF.Sin( phase ) * 28f );
			if ( _auraAvatarRenderer.IsValid() && _auraAvatarRenderer.Model is not null && _auraAvatarRenderer.SceneModel is not null )
			{
				if ( _auraAvatarRenderer.Sequence.Name != PreviewIdleSequence )
					_auraAvatarRenderer.Sequence.Name = PreviewIdleSequence;
				_auraAvatarRenderer.Sequence.Time = time % MathF.Max( 0.01f, _auraAvatarRenderer.Sequence.Duration );
			}
		}
		if ( AuraWeapon.IsValid() )
		{
			float weaponPhase = phase;
			if ( CurrentSpell.Element == SpellElementId.Arcane )
				weaponPhase = MathF.Tau * SmoothStep01( (time - 0.85f) / 6.30f );
			AuraWeapon.WorldPosition = _weaponStart.Position + Vector3.Up * (MathF.Sin( weaponPhase * 2f ) * 8f)
				+ Vector3.Right * (MathF.Sin( weaponPhase * 2f ) * 6f);
			AuraWeapon.WorldRotation = _weaponStart.Rotation * Rotation.From( new Angles( 0f,
				MathF.Sin( weaponPhase ) * 32f, MathF.Sin( weaponPhase * 2f ) * 16f ) );
		}
	}

	private void UpdateTetherPreviewPose( float time )
	{
		if ( CurrentSpell?.IsTether != true || !AuraAvatar.IsValid() || !TetherAnchor.IsValid() ) return;
		float phase = time * (MathF.Tau / TetherPreviewDuration);
		AuraAvatar.WorldPosition = TetherAnchor.WorldPosition + new Vector3(
			42f * MathF.Sin( phase ), 124f + 52f * MathF.Cos( phase ), 0f );
		Vector3 direction = new( 42f * MathF.Cos( phase ), -52f * MathF.Sin( phase ), 0f );
		AuraAvatar.WorldRotation = Rotation.LookAt( direction.Normal );
		if ( _auraAvatarRenderer.IsValid() )
		{
			const string walk = "WalkFast_N";
			if ( _auraAvatarRenderer.Sequence.Name != walk ) _auraAvatarRenderer.Sequence.Name = walk;
			float walkDuration = MathF.Max( 0.01f, _auraAvatarRenderer.Sequence.Duration );
			_auraAvatarRenderer.Sequence.Time = (time * walkDuration) % walkDuration;
		}
		if ( _tetherAnchorRenderer.IsValid() )
			_tetherAnchorRenderer.Sequence.Time = time % MathF.Max( 0.01f, _tetherAnchorRenderer.Sequence.Duration );
	}

	private void UpdateDashPreviewPose( float time )
	{
		if ( CurrentSpell?.IsDash != true || !AuraAvatar.IsValid() ) return;
		float duration = Math.Clamp( CurrentSpell.DashDurationSeconds, 0.04f, 1f );
		float elapsed = time - DashAnticipation;
		float progress = Math.Clamp( elapsed / duration, 0f, 1f );
		float travel = progress * progress * (3f - 2f * progress);
		float lean = MathF.Sin( progress * MathF.PI );
		AuraAvatar.WorldPosition = new Vector3( (travel - 0.5f) * CurrentSpell.DashDistanceUnits, 0f, _avatarStart.Position.z );
		AuraAvatar.WorldRotation = Rotation.FromPitch( lean * 10f );
		if ( !_auraAvatarRenderer.IsValid() ) return;

		bool moving = elapsed > 0f && elapsed < duration + 0.08f;
		string sequence = moving ? PreviewSprintSequence : PreviewIdleSequence;
		if ( _auraAvatarRenderer.Sequence.Name != sequence ) _auraAvatarRenderer.Sequence.Name = sequence;
		_auraAvatarRenderer.Sequence.Time = (moving ? elapsed * 1.45f : time) % MathF.Max( 0.01f, _auraAvatarRenderer.Sequence.Duration );
	}

	private void UpdateTrailPreviewPose( float time )
	{
		if ( CurrentSpell?.IsTrail != true || !AuraWeapon.IsValid() ) return;
		if ( ReferenceSlash.Value.Length > 1 )
		{
			ApplyReferenceSlash( time, CurrentSpell.Element );
			return;
		}

		// Three distinct sword movements separated by stationary holds:
		// 1) 0.15-0.85s: wide horizontal slash
		// 2) 0.85-1.35s: hold still (trail dissipates cleanly)
		// 3) 1.35-2.00s: fast diagonal upward slash (tests Hermite smoothing)
		// 4) 2.00-2.45s: hold still
		// 5) 2.45-4.05s: continuous figure-8 / 360 flourish spin
		// 6) 4.05-4.80s: hold still before loop
		Vector3 pivot = new( 0f, 0f, 48f );
		float yaw;
		float pitch;
		float roll;
		Vector3 offset;

		float arc115 = 115f * (MathF.PI / 180f);
		Vector3 slash1EndOffset = new( MathF.Cos( arc115 ) * 42f - 14f, MathF.Sin( arc115 ) * 56f, 0f );
		Vector3 slash2EndOffset = new( -18f, -52f, 42f );

		if ( time < 0.15f )
		{
			yaw = -115f;
			pitch = 8f;
			roll = -30f;
			offset = new Vector3( MathF.Cos( -arc115 ) * 42f - 14f, MathF.Sin( -arc115 ) * 56f, 0f );
		}
		else if ( time < 0.85f )
		{
			float s = SmoothStep01( (time - 0.15f) / 0.70f );
			yaw = -115f + 230f * s;
			pitch = 8f - 22f * MathF.Sin( s * MathF.PI );
			roll = -30f + 65f * s;
			float arc = yaw * (MathF.PI / 180f);
			offset = new Vector3( MathF.Cos( arc ) * 42f - 14f, MathF.Sin( arc ) * 56f, MathF.Sin( s * MathF.PI ) * 14f );
		}
		else if ( time < 1.35f )
		{
			yaw = 115f;
			pitch = 8f;
			roll = 35f;
			offset = slash1EndOffset;
		}
		else if ( time < 2.00f )
		{
			float s = SmoothStep01( (time - 1.35f) / 0.65f );
			yaw = 115f - 225f * s;
			pitch = 8f + 74f * s - 34f * MathF.Sin( s * MathF.PI );
			roll = 35f - 100f * s;
			Vector3 slash2Start = new( -6f, 52f, -16f );
			offset = Vector3.Lerp( slash2Start, slash2EndOffset, s ) + Vector3.Up * (MathF.Sin( s * MathF.PI ) * 18f);
		}
		else if ( time < 2.45f )
		{
			yaw = -110f;
			pitch = 82f;
			roll = -65f;
			offset = slash2EndOffset;
		}
		else if ( time < 4.05f )
		{
			float s = (time - 2.45f) / 1.60f;
			float ease = SmoothStep01( Math.Clamp( s * 4f, 0f, 1f ) ) * SmoothStep01( Math.Clamp( (1f - s) * 4f, 0f, 1f ) );
			float a = s * MathF.Tau;
			yaw = -110f + 540f * s;
			pitch = 82f * (1f - ease) + 46f * MathF.Sin( a * 2f ) * ease;
			roll = -65f * (1f - ease) + 65f * MathF.Cos( a ) * ease;
			Vector3 fig8 = new( MathF.Sin( a ) * 44f, MathF.Sin( a * 2f ) * 56f, MathF.Cos( a ) * 28f );
			offset = Vector3.Lerp( slash2EndOffset, fig8, ease );
		}
		else
		{
			yaw = 430f;
			pitch = 82f;
			roll = -65f;
			offset = slash2EndOffset;
		}

		Rotation rot = _weaponStart.Rotation * Rotation.From( new Angles( pitch, yaw, roll ) );
		Vector3 localBase = new( -4f, 18.5f, -24f );
		// Rotate around the hilt (localBase) so the blade sweeps clean, non-twisting slash arcs.
		Vector3 handWorldPos = pivot + offset;
		AuraWeapon.WorldRotation = rot;
		AuraWeapon.WorldPosition = handWorldPos - rot * localBase;
	}

	private readonly record struct SlashPose( float Time, Transform Pose );
	private static readonly Lazy<SlashPose[]> ReferenceSlash = new( LoadReferenceSlash );

	private static SlashPose[] LoadReferenceSlash()
	{
		const string path = "resources/spell_vfx/kwang-slash.csv";
		if ( !FileSystem.Mounted.FileExists( path ) ) return Array.Empty<SlashPose>();
		var rows = FileSystem.Mounted.ReadAllText( path ).Split( '\n', StringSplitOptions.RemoveEmptyEntries );
		var samples = new List<SlashPose>( rows.Length );
		Vector3 minimum = new( float.PositiveInfinity );
		Vector3 maximum = new( float.NegativeInfinity );
		for ( int i = 1; i < rows.Length; i++ )
		{
			var fields = rows[i].Split( ',' );
			if ( fields.Length != 8 ) continue;
			var values = Array.ConvertAll( fields, f => float.Parse( f, CultureInfo.InvariantCulture ) );
			Vector3 position = new Vector3( values[1], -values[2], values[3] ) * InchesPerCm;
			Rotation rotation = new( -values[4], values[5], -values[6], values[7] );
			samples.Add( new( values[0], new Transform( position, rotation ) ) );
			minimum = Vector3.Min( minimum, position );
			maximum = Vector3.Max( maximum, position );
		}
		Vector3 center = (minimum + maximum) * 0.5f;
		for ( int i = 0; i < samples.Count; i++ )
		{
			var sample = samples[i];
			samples[i] = sample with { Pose = new Transform( sample.Pose.Position - center, sample.Pose.Rotation ) };
		}
		return samples.ToArray();
	}

	private void ApplyReferenceSlash( float time, SpellElementId element )
	{
		SlashPose[] samples = ReferenceSlash.Value;
		float age = Math.Clamp( time, 0f, samples[^1].Time );
		int index = Math.Min( (int)(age * TimelineFps), samples.Length - 2 );
		SlashPose a = samples[index];
		SlashPose b = samples[index + 1];
		float t = Math.Clamp( (age - a.Time) / (b.Time - a.Time), 0f, 1f );
		Transform pose = global::Transform.Lerp( a.Pose, b.Pose, t, true );
		Vector3 localBase = new( -4f, 18.5f, -24f );
		Vector3 localTip = new( -11f, -19f, 24f );
		Rotation bladeAxis = Rotation.LookAt( Vector3.Up, Vector3.Forward )
			* Rotation.LookAt( (localTip - localBase).Normal, Vector3.Forward ).Inverse;
		Rotation weaponRotation = pose.Rotation * bladeAxis;
		Vector3 offset = element == SpellElementId.Lightning ? pose.Rotation.Up * (75f * 0.7f * InchesPerCm) : Vector3.Zero;
		AuraWeapon.WorldRotation = weaponRotation;
		AuraWeapon.WorldPosition = Vector3.Up * 54f + pose.Position + offset - weaponRotation * ((localBase + localTip) * 0.5f);
	}

	private static float SmoothStep01( float t )
	{
		t = Math.Clamp( t, 0f, 1f );
		return t * t * (3f - 2f * t);
	}

	private bool IsLayerKindActive( SpellVfxLayerKind kind )
	{
		if ( CurrentSpell?.Layers is null ) return true;
		for ( int i = 0; i < CurrentSpell.Layers.Count; i++ )
		{
			SpellVfxLayerDef layer = CurrentSpell.Layers[i];
			if ( layer is not null && layer.Kind == kind )
				return layer.Enabled && IsLayerActiveInStudio( layer.Id );
		}
		return true;
	}

	private void ResolveSceneReferences()
	{
		if ( Scene is null ) return;

		if ( !VfxSystem.IsValid() )
		{
			VfxSystem = Components.Get<ClientVfxSystem>();
			if ( !VfxSystem.IsValid() )
			{
				foreach ( var c in Scene.GetAllComponents<ClientVfxSystem>() )
				{
					if ( c.IsValid() ) { VfxSystem = c; break; }
				}
			}
		}

		if ( !_camera.IsValid() ) _camera = Scene.Camera;

		if ( !_sun.IsValid() )
		{
			foreach ( var s in Scene.GetAllComponents<DirectionalLight>() )
			{
				if ( s.IsValid() ) { _sun = s; break; }
			}
		}

		if ( !_skybox.IsValid() )
		{
			foreach ( var sky in Scene.GetAllComponents<SkyBox2D>() )
			{
				if ( sky.IsValid() ) { _skybox = sky; break; }
			}
		}
	}

	private void BuildStaticDisplay()
	{
		if ( _showcaseRoot.IsValid() ) _showcaseRoot.Destroy();

		_showcaseRoot = new GameObject( GameObject, false, "FirePilotDisplay" );
		_showcaseRoot.Enabled = true;

		Material headMat = VfxSystem.IsValid()
			? VfxSystem.Manifest.GetElementMaterial( SpellElementId.Fire )
			: Material.Load( SpellVfxManifest.FireMaterialPath );
		Material trailMat = VfxSystem.IsValid()
			? VfxSystem.Manifest.FireTrailMaterial ?? headMat
			: Material.Load( SpellVfxManifest.FireTrailMaterialPath ) ?? headMat;

		_meshDisplayGroup = new GameObject( _showcaseRoot, false, "FireballStaticMeshes" );
		_meshDisplayGroup.WorldPosition = _focusCenter;
		_meshDisplayGroup.Enabled = false;

		_headDisplayObject = CreateMeshPart( _meshDisplayGroup, "FireballHead", SpellVfxMeshLibrary.FireballHeadLod0, headMat, _focusCenter, Rotation.Identity, Vector3.One );
		_trailDisplayObject = CreateMeshPart( _meshDisplayGroup, "FireballTrail", SpellVfxMeshLibrary.FireballTrailLod0, trailMat, _focusCenter, Rotation.Identity, Vector3.One );
	}

	private static GameObject CreateMeshPart( GameObject parent, string name, Model model, Material material, Vector3 pos, Rotation rot, Vector3 scale )
	{
		if ( model is null || material is null ) return null;

		var go = new GameObject( parent, true, name );
		go.WorldPosition = pos;
		go.WorldRotation = rot;
		go.LocalScale = scale;

		var renderer = go.Components.Create<ModelRenderer>();
		renderer.Model = model;
		renderer.MaterialOverride = material;
		renderer.RenderType = ModelRenderer.ShadowRenderType.Off;
		renderer.Enabled = true;
		return go;
	}
}
