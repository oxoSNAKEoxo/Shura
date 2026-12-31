using System;
using Sandbox;
using Sandbox.Rendering;

namespace SpellVfx;

/// <summary>
/// Isolated client-side spell VFX runtime implementing the Borealis 80/20 Charter:
/// - Zero VFX components on headless server (Application.IsHeadless guard first line everywhere).
/// - Fixed preallocated pools (64 ModelRenderer, fixed ParticleEffect pools, 16 PointLight, 32 Decal, 1 BeamEffect).
/// - Zero Spawn/Destroy in combat, zero allocations in OnUpdate, zero SceneDynamicObject.
/// - Zero GetBoneTransforms() (uses BoneWorldTransforms ReadOnlySpan only).
/// - Frustum + 15m/30m CPU culling before every Emit() / light / decal request.
/// - Tight 8-vertex octagonal particle geometry for flipbook sprites (eliminates corner fill-rate).
/// - PSO warmup directly on the main gameplay camera behind the opaque loading screen.
/// </summary>
[Title( "Client Spell VFX System" ), Category( "Spell VFX" )]
public sealed partial class ClientVfxSystem : Component
{
	public const string FireballDefinitionPath = "spell_vfx/spells/fireball.svfx";
	public const int MaxPooledMeshes = 64;
	public const int MaxOpaqueParticles = 250;
	// Look-dev temporary ceiling (Charter §8 target: 300). Tighten after visual sign-off.
	public const int MaxAdditiveParticles = 2048;
	// Look-dev temporary ceiling (Charter §8 target: 300). Tighten after visual sign-off.
	public const int MaxFlameParticles = 1024;
	// Look-dev temporary ceiling (Charter §8 target: 80). Tighten after visual sign-off.
	public const int MaxSmokeParticles = 512;
	public const int MaxPointLights = 16;
	public const int MaxDecals = 32;
	public const float MaxPointLightDuration = 0.5f;
	public const int MaxInstancedTransforms = 256;
	public const float LodSwitchDistanceUnits = 20f * SpellVfxScalabilityOptions.InchesPerMeter;

	private const float InchesPerCm = 1f / 2.54f;
	public const float FireZoneDecalVisibleRadiusRatio = 0.85f;
	private const float MidDistanceParticleScale = 0.4f;
	private const float DefaultBoundsRadius = 64f;
	private const float ShuraFireImpactScale = 1.0f;
	private const float ShuraFireballFlightScale = 0.6084f;
	private const int MaxExplosionSlots = 16;
	private const int OctagonVerticesPerParticle = 18; // 8 outer vertices -> 6 triangles (fan) = 18 verts

	private SpellVfxDefinition _fireballDefinition;

	private static readonly ProfilingSampler InstancedSampler = new( "SpellVfx.ClientVfxSystem.Instanced" );

	// Normalized octagon vertices in [-1, 1] x [-1, 1], trimming the 4 empty corners (c = sqrt(2)-1 ~ 0.4142).
	private static readonly Vector2[] OctagonOffsets =
	{
		new( -0.41421f,  1.0f ),
		new(  0.41421f,  1.0f ),
		new(  1.0f,      0.41421f ),
		new(  1.0f,     -0.41421f ),
		new(  0.41421f, -1.0f ),
		new( -0.41421f, -1.0f ),
		new( -1.0f,     -0.41421f ),
		new( -1.0f,      0.41421f ),
	};

	private static readonly Vector2[] OctagonUvs =
	{
		new( 0.29289f, 0.0f ),
		new( 0.70711f, 0.0f ),
		new( 1.0f,     0.29289f ),
		new( 1.0f,     0.70711f ),
		new( 0.70711f, 1.0f ),
		new( 0.29289f, 1.0f ),
		new( 0.0f,     0.70711f ),
		new( 0.0f,     0.29289f ),
	};

	[Property, Group( "Scalability" )]
	public int PersistentAvatarVfxCap { get; set; } = 16;

	[Property, Group( "Scalability" ), Range( 0.1f, 1.0f )]
	public float GlobalParticleDensity { get; set; } = 1.0f;

	[Property, Group( "Scalability" )]
	public float NearDistanceMeters { get; set; } = 15f;

	[Property, Group( "Scalability" )]
	public float MidDistanceMeters { get; set; } = 30f;

	[Property, Group( "Warmup" )]
	public Model WarmupMeshModel { get; set; }

	[Property, Group( "Warmup" )]
	public Material WarmupDecalMaterial { get; set; }

	[Property, Group( "Warmup" )]
	public bool AutoWarmupOnEnable { get; set; }

	public SpellVfxManifest Manifest { get; } = new();
	public SpellVfxScalabilityOptions Scalability => _scalability;
	public SpellVfxMetrics Metrics => _metrics;

	private struct ExplosionSlot
	{
		public SpellVfxLayerDef Layer;
		public float Scale;
		public bool Active;
		public Vector3 Position;
		public float Elapsed;
		public float FlameRate;
		public float FlameDuration;
		public float FlameAccumulator;
		public float FlameFalloffStart01;
		public float SmokeAccumulator;
		public float SmokeDelay;
		public int SmokeBurstCount;
		public float SmokeRate;
		public float SmokeDuration;
		public float SmokeFalloffStart01;
		public bool SmokeBurstDone;
		public bool EmitFlames;
		public bool EmitSmoke;
		public float EndTime;
	}

	private struct MeshSlot
	{
		public GameObject Object;
		public ModelRenderer Renderer;
		public bool Active;
		public float Age;
		public float Duration;
		public Vector3 BaseScale;
		public Vector3 EndScale;
		public Color BaseTint;
		public bool DriveErosionViaTintAlpha;
		public SkinnedModelRenderer AnchorRenderer;
		public int AnchorBoneIndex;
		public Transform LocalOffset;
		public Vector3 Velocity;
		public SpellElementId Element;
		public bool IsProjectile;
		public bool IsTrailMesh;
		public bool HeavyImpact;
		public float TrailSparkTimer;
		public float TrailSparkInterval;
		public float FlightFlameTimer;
		public float FlightSmokeTimer;
		public float DistanceCreditCm;
		public bool UsingLod1;
		public SoundHandle ProjectileAudio;
	}

	private struct LightSlot
	{
		public GameObject Object;
		public PointLight Light;
		public bool Active;
		public float Age;
		public float Duration;
		public float BaseIntensity;
		public Vector3 Position;
	}

	private struct DecalSlot
	{
		public GameObject Object;
		public Decal Decal;
		public DecalDefinition Definition;
		public List<DecalDefinition> DefinitionList;
		public bool UsesFireZoneDef;
		public float BaseEmissionEnergy;
		public bool Active;
		public float Age;
		public float Duration;
		public Color BaseTint;
		public float FadeIn;
		public float FadeOut;
	}

	public const int MaxZoneSlots = 16;

	private struct ZoneSlot
	{
		public SpellVfxLayerDef Layer;
		public int FoyerCursor;
		public bool Active;
		public Vector3 Position;
		public float Radius;
		public float Elapsed;
		public float EndTime;
		public float FalloffStart01;
		public float FlamePhase;
		public float FlameRate;
		public float FlameDuration;
		public float EmberAccumulator;
		public float EmberRate;
		public float EmberDuration;
		public float SparkAccumulator;
		public float SparkRate;
		public float SparkDuration;
		public float SmokeAccumulator;
		public float SmokeRate;
		public float SmokeDuration;
		public float SmokeDelay;
		public int SmokeBurstCount;
		public bool SmokeBurstDone;
		public bool EmitFlames;
		public bool EmitEmbers;
		public bool EmitSparks;
		public bool EmitSmoke;
	}

	private readonly MeshSlot[] _meshPool = new MeshSlot[MaxPooledMeshes];
	private readonly LightSlot[] _lightPool = new LightSlot[MaxPointLights];
	private readonly DecalSlot[] _decalPool = new DecalSlot[MaxDecals];
	private readonly ExplosionSlot[] _explosionPool = new ExplosionSlot[MaxExplosionSlots];
	private readonly ZoneSlot[] _zonePool = new ZoneSlot[MaxZoneSlots];
	private readonly Transform[] _instancedTransforms = new Transform[MaxInstancedTransforms];

	private GameObject _poolRoot;
	private ParticleEffect _opaqueParticlePool;
	private ParticleEffect _coreParticlePool;
	private ParticleEffect _sparkParticlePool;
	private ParticleEffect _flameParticlePool;
	private ParticleEffect _smokeParticlePool;
	private ParticleModelRenderer _opaqueModelRenderer;
	private SceneCustomObject _translucentRenderer;
	private Material _sparkMaterial;
	private Material _flameMaterial;
	private Material _zoneFlameMaterial;
	private Material _coreMaterial;
	private Material _smokeMaterial;
	private readonly Vertex[] _sparkVertices = new Vertex[MaxAdditiveParticles * 6];
	private readonly Vertex[] _flameVertices = new Vertex[MaxFlameParticles * OctagonVerticesPerParticle];
	private readonly Vertex[] _coreVertices = new Vertex[MaxAdditiveParticles * OctagonVerticesPerParticle];
	private readonly Vertex[] _smokeVertices = new Vertex[MaxSmokeParticles * OctagonVerticesPerParticle];
	private BeamEffect _beamPool;
	private CommandList _instancedCommandList;
	private CameraComponent _attachedCamera;
	private Model _instancedModel;
	private Material _instancedMaterial;
	private int _instancedCount;

	private int _decalCursor;
	private int _warmupFramesRemaining;
	private int _culledThisFrame;
	private bool _poolsInitialized;
	private Random _rng = new( 20261225 );
	private SpellVfxScalabilityOptions _scalability = SpellVfxScalabilityOptions.Default;
	private SpellVfxMetrics _metrics;
	public bool ManualSimulation { get; private set; }

	// Exact ImpactSpark LUTs from Shura FireImpactEffect.cs (zero alloc static arrays).
	private static readonly float[] SparkOpacityLut =
	{
		0.000000f, 0.159067f, 0.325462f, 0.494289f, 0.660655f, 0.819664f, 0.966419f, 1.096028f,
		1.203593f, 1.284221f, 1.333015f, 1.345081f, 1.316443f, 1.273719f, 1.231123f, 1.188689f,
		1.146452f, 1.104446f, 1.062704f, 1.021261f, 0.980150f, 0.939407f, 0.899065f, 0.859158f,
		0.819720f, 0.780785f, 0.742388f, 0.704563f, 0.667343f, 0.630763f, 0.594857f, 0.559658f,
		0.525202f, 0.491522f, 0.458653f, 0.426627f, 0.395481f, 0.365246f, 0.335959f, 0.307652f,
		0.280360f, 0.254117f, 0.228958f, 0.204915f, 0.182024f, 0.160318f, 0.139831f, 0.120599f,
		0.102654f, 0.086030f, 0.070763f, 0.056886f, 0.044432f, 0.033438f, 0.023935f, 0.015959f,
		0.009543f, 0.004722f, 0.001530f, 0.000000f,
	};

	private static readonly float[] SparkLengthLut =
	{
		23.000000f, 22.965387f, 22.864265f, 22.700697f, 22.478752f, 22.202501f, 21.876007f, 21.503342f,
		21.088570f, 20.635761f, 20.148983f, 19.632301f, 19.089788f, 18.525507f, 17.943527f, 17.347918f,
		16.742744f, 16.132074f, 15.519979f, 14.910522f, 14.307774f, 13.715802f, 13.138671f, 12.580455f,
		12.045217f, 11.537024f, 11.059946f, 10.618051f, 10.215405f, 9.856078f, 9.544135f, 9.283649f,
		9.075695f, 8.882163f, 8.690323f, 8.500188f, 8.311771f, 8.125086f, 7.940147f, 7.756968f,
		7.575560f, 7.395940f, 7.218118f, 7.042110f, 6.867930f, 6.695590f, 6.525104f, 6.356484f,
		6.189748f, 6.024904f, 5.861969f, 5.700955f, 5.541877f, 5.384748f, 5.229580f, 5.076389f,
		4.925187f, 4.775988f, 4.628806f, 4.483653f, 4.340543f, 4.199491f, 4.060510f, 3.923613f,
		3.788813f, 3.656124f, 3.525561f, 3.397136f, 3.270862f, 3.146754f, 3.024825f, 2.905088f,
		2.787557f, 2.672246f, 2.559168f, 2.448336f, 2.339765f, 2.233468f, 2.129457f, 2.027747f,
		1.928352f, 1.831284f, 1.736558f, 1.644187f, 1.554184f, 1.466563f, 1.381338f, 1.298522f,
		1.218128f, 1.140171f, 1.064663f, 0.991619f, 0.921052f, 0.852975f, 0.787401f, 0.724345f,
		0.663820f, 0.605840f, 0.550416f, 0.497566f, 0.447300f, 0.399632f, 0.354577f, 0.312148f,
		0.272358f, 0.235220f, 0.200749f, 0.168959f, 0.139861f, 0.113470f, 0.089800f, 0.068864f,
		0.050675f, 0.035247f, 0.022594f, 0.012731f, 0.005667f, 0.001419f, 0.000000f,
	};

	protected override void OnAwake()
	{
		if ( Application.IsHeadless ) return;
		SyncScalabilityFromProperties();
	}

	protected override void OnEnabled()
	{
		if ( Application.IsHeadless ) return;

		SyncScalabilityFromProperties();
		Manifest.Preload();
		PreloadElementalMaterials();
		_fireballDefinition = SpellVfxDefinition.LoadFromPath( FireballDefinitionPath );
		SpellVfxMeshLibrary.EnsureInitialized();
		InitializePools();
		EnsureInstancedCommandList();

		if ( AutoWarmupOnEnable )
		{
			BeginPsoWarmup( 3 );
		}
	}

	protected override void OnDisabled()
	{
		if ( Application.IsHeadless ) return;

		ResetSpellAudio();
		DetachInstancedCommandList();
		ClearFireAuras();
		Array.Clear( _fireDashes );
		ClearFireTrails();
		Array.Clear( _fireTethers );
		ClearElementalVfx();
		ClearAlteration();
		DestroyPools();
	}

	public void SetManualSimulation( bool enabled )
	{
		ManualSimulation = enabled;
		SetPoolPaused( _opaqueParticlePool, enabled );
		SetPoolPaused( _coreParticlePool, enabled );
		SetPoolPaused( _sparkParticlePool, enabled );
		SetPoolPaused( _flameParticlePool, enabled );
		SetPoolPaused( _smokeParticlePool, enabled );
	}

	public void ResetSimulation( int? rngSeed = null )
	{
		if ( Application.IsHeadless ) return;

		ResetSpellAudio();
		ClearFireAuras();
		Array.Clear( _fireDashes );
		ClearFireTrails();
		Array.Clear( _fireTethers );
		ClearElementalVfx();
		ClearAlteration();
		for ( int i = 0; i < MaxPooledMeshes; i++ )
		{
			if ( _meshPool[i].Active ) DeactivateMeshSlot( ref _meshPool[i] );
		}
		for ( int i = 0; i < MaxPointLights; i++ )
		{
			if ( _lightPool[i].Active ) DeactivateLightSlot( ref _lightPool[i] );
		}
		for ( int i = 0; i < MaxDecals; i++ )
		{
			if ( _decalPool[i].Active ) DeactivateDecalSlot( ref _decalPool[i] );
		}
		for ( int i = 0; i < MaxExplosionSlots; i++ )
		{
			_explosionPool[i] = default;
		}
		for ( int i = 0; i < MaxZoneSlots; i++ )
		{
			_zonePool[i] = default;
		}
		_decalCursor = 0;

		ClearPool( _opaqueParticlePool );
		ClearPool( _coreParticlePool );
		ClearPool( _sparkParticlePool );
		ClearPool( _flameParticlePool );
		ClearPool( _smokeParticlePool );
		ResetGpuSparks();

		if ( rngSeed.HasValue )
		{
			_rng = new Random( rngSeed.Value );
		}
	}

	public void StepSimulation( float dt )
	{
		if ( Application.IsHeadless || !_poolsInitialized || dt <= 0f )
			return;

		SimulateStep( dt );
		StepParticlePool( _opaqueParticlePool, dt );
		StepParticlePool( _coreParticlePool, dt );
		if ( !UseGpuParticles )
			StepParticlePool( _sparkParticlePool, dt );
		StepParticlePool( _flameParticlePool, dt );
		StepParticlePool( _smokeParticlePool, dt );
	}

	private static void SetPoolPaused( ParticleEffect pool, bool paused )
	{
		if ( pool.IsValid() ) pool.Paused = paused;
	}

	private static void ClearPool( ParticleEffect pool )
	{
		if ( pool.IsValid() ) pool.Clear();
	}

	private static void StepParticlePool( ParticleEffect pool, float dt )
	{
		if ( !pool.IsValid() ) return;
		pool.Paused = false;
		try { pool.Step( dt ); }
		finally { pool.Paused = true; }
	}

	protected override void OnUpdate()
	{
		if ( Application.IsHeadless ) return;

		SyncScalabilityFromProperties();
		EnsureInstancedCommandList();

		if ( !ManualSimulation )
		{
			SimulateStep( Time.Delta );
		}

		if ( _warmupFramesRemaining > 0 )
		{
			_warmupFramesRemaining--;
			if ( _warmupFramesRemaining == 0 )
			{
				FinishPsoWarmup();
			}
		}

		RecordInstancedDraws();
		UpdateGpuSparks();

		int activeMeshes = 0;
		int activeLights = 0;
		int activeDecals = 0;
		for ( int i = 0; i < MaxPooledMeshes; i++ ) if ( _meshPool[i].Active ) activeMeshes++;
		for ( int i = 0; i < MaxPointLights; i++ ) if ( _lightPool[i].Active ) activeLights++;
		for ( int i = 0; i < MaxDecals; i++ ) if ( _decalPool[i].Active ) activeDecals++;

		int sparkCount = UseGpuParticles
			? _gpuSparkLastReportedCount
			: (_sparkParticlePool.IsValid() ? _sparkParticlePool.ParticleCount : 0);
		int flameCount = _flameParticlePool.IsValid() ? _flameParticlePool.ParticleCount : 0;
		int coreCount = _coreParticlePool.IsValid() ? _coreParticlePool.ParticleCount : 0;
		int smokeCount = _smokeParticlePool.IsValid() ? _smokeParticlePool.ParticleCount : 0;

		_metrics.ActiveMeshes = activeMeshes;
		_metrics.ActiveLights = activeLights;
		_metrics.ActiveDecals = activeDecals;
		_metrics.OpaqueParticles = _opaqueParticlePool.IsValid() ? _opaqueParticlePool.ParticleCount : 0;
		_metrics.SparkParticles = sparkCount;
		_metrics.FlameParticles = flameCount;
		_metrics.CoreParticles = coreCount;
		_metrics.AdditiveParticles = sparkCount + flameCount + coreCount;
		_metrics.SmokeParticles = smokeCount;
		_metrics.InstancedTransformsSubmitted = _instancedCount;
		_metrics.LastFrameCulledEvents = _culledThisFrame;
		_metrics.WarmupFramesRemaining = _warmupFramesRemaining;
		_metrics.ActiveElementalSlots = CountActiveElementalSlots();
		_metrics.ElementalParticles = _elementalParticleCount;
		_metrics.ActiveAudioVoices = _spellAudioVoices.Count;
		_culledThisFrame = 0;
	}

	private void SimulateStep( float dt )
	{
		_fireVfxSimTime += dt;
		StepSpellAudio( dt );
		SimulateElementalVfx( dt );
		SimulateAlteration( dt );
		float lodSwitchSq = LodSwitchDistanceUnits * LodSwitchDistanceUnits;
		CameraComponent activeCamera = Scene?.Camera;
		SimulateFireAuras( dt );
		SimulateFireDashes( dt );
		SimulateFireTrails( dt );
		SimulateFireTethers( dt );
		Vector3 cameraPos = activeCamera.IsValid() ? activeCamera.WorldPosition : Vector3.Zero;
		bool hasCamera = activeCamera.IsValid();

		for ( int i = 0; i < MaxPooledMeshes; i++ )
		{
			ref MeshSlot slot = ref _meshPool[i];
			if ( !slot.Active )
				continue;

			slot.Age += dt;
			if ( slot.Age >= slot.Duration )
			{
				if ( slot.IsProjectile )
				{
					TriggerProjectileImpact( slot.Element, slot.Object.WorldPosition, slot.HeavyImpact );
				}
				DeactivateMeshSlot( ref slot );
				continue;
			}

			float speed = 0f;
			if ( slot.Velocity.LengthSquared > 0f )
			{
				Vector3 delta = slot.Velocity * dt;
				slot.Object.WorldPosition += delta;
				speed = slot.Velocity.Length;
			}

			float t = slot.Duration > 0f ? Math.Clamp( slot.Age / slot.Duration, 0f, 1f ) : 1f;
			if ( slot.AnchorRenderer.IsValid() &&
				SpellVfxBoneAnchor.TryGetBoneWorldTransform( slot.AnchorRenderer, slot.AnchorBoneIndex, out Transform boneTransform ) )
			{
				Transform world = boneTransform.ToWorld( slot.LocalOffset );
				slot.Object.WorldPosition = world.Position;
				slot.Object.WorldRotation = world.Rotation;
			}
			if ( IsSpellAudioActive( slot.ProjectileAudio ) )
				slot.ProjectileAudio.Position = slot.Object.WorldPosition;

			if ( hasCamera && (slot.IsProjectile || slot.IsTrailMesh) )
			{
				float distSq = (slot.Object.WorldPosition - cameraPos).LengthSquared;
				if ( !slot.UsingLod1 && distSq > lodSwitchSq && slot.Renderer.IsValid() )
				{
					slot.Renderer.Model = slot.Element == SpellElementId.Fire
						? (slot.IsTrailMesh ? SpellVfxMeshLibrary.FireballTrailLod1 : SpellVfxMeshLibrary.FireballHeadLod1)
						: SpellVfxMeshLibrary.ProjectileCoreLod1;
					slot.UsingLod1 = true;
				}
			}

			if ( slot.IsProjectile && hasCamera )
			{
				float distSq = (slot.Object.WorldPosition - cameraPos).LengthSquared;
				if ( slot.TrailSparkInterval > 0f && slot.Element != SpellElementId.Fire &&
					distSq <= _scalability.MidDistanceUnits * _scalability.MidDistanceUnits )
				{
					slot.TrailSparkTimer += dt;
					if ( slot.TrailSparkTimer >= slot.TrailSparkInterval )
					{
						slot.TrailSparkTimer -= slot.TrailSparkInterval;
						EmitImpactSparks( slot.Object.WorldPosition, Vector3.Up, 1, allowFarFlash: false );
					}
				}

				if ( slot.Element == SpellElementId.Fire )
				{
					Vector3 dir = speed > 0.001f ? slot.Velocity / speed : Vector3.Forward;

					// DustFire trail: 15/s time rate + 1 per 50 cm traveled (matches fireball-embers.prefab).
					slot.FlightFlameTimer += dt;
					int flamesToEmit = 0;
					while ( slot.FlightFlameTimer >= 1f / 15f )
					{
						slot.FlightFlameTimer -= 1f / 15f;
						flamesToEmit++;
					}
					if ( speed > 0.001f )
					{
						slot.DistanceCreditCm += speed * dt / InchesPerCm;
						while ( slot.DistanceCreditCm >= 50f )
						{
							slot.DistanceCreditCm -= 50f;
							flamesToEmit++;
						}
					}
					if ( flamesToEmit > 0 )
					{
						EmitFlightFlames( slot.Object.WorldPosition, dir, flamesToEmit );
					}

					// Smoke trail: 20/s in NearFull tier only (zero smoke beyond 15 m).
					if ( distSq <= _scalability.NearDistanceUnits * _scalability.NearDistanceUnits &&
						_smokeParticlePool.IsValid() && _smokeParticlePool.ParticleCount < MaxSmokeParticles - 8 )
					{
						slot.FlightSmokeTimer += dt;
						int smokeToEmit = 0;
						while ( slot.FlightSmokeTimer >= 1f / 20f )
						{
							slot.FlightSmokeTimer -= 1f / 20f;
							smokeToEmit++;
						}
						if ( smokeToEmit > 0 )
						{
							EmitFlightSmoke( slot.Object.WorldPosition, dir, smokeToEmit );
						}
					}
				}
			}

			if ( slot.Renderer.IsValid() )
			{
				slot.Object.LocalScale = Vector3.Lerp( slot.BaseScale, slot.EndScale, t );
				if ( slot.DriveErosionViaTintAlpha )
				{
					Color tint = slot.BaseTint;
					float erosionT = slot.IsProjectile ? Math.Clamp( (t - 0.7f) / 0.3f, 0f, 1f ) : t;
					tint.a = slot.BaseTint.a * (1f - erosionT);
					slot.Renderer.Tint = tint;
				}
			}

		}

		for ( int i = 0; i < MaxPointLights; i++ )
		{
			ref LightSlot slot = ref _lightPool[i];
			if ( !slot.Active )
				continue;

			slot.Age += dt;
			if ( slot.Age >= slot.Duration )
			{
				DeactivateLightSlot( ref slot );
				continue;
			}

			float t = slot.Duration > 0f ? Math.Clamp( slot.Age / slot.Duration, 0f, 1f ) : 1f;
			if ( slot.Light.IsValid() )
			{
				float fade = 1f - t;
				slot.Light.Intensity = slot.BaseIntensity * fade * fade;
			}

		}

		for ( int i = 0; i < MaxDecals; i++ )
		{
			ref DecalSlot slot = ref _decalPool[i];
			if ( !slot.Active )
				continue;

			slot.Age += dt;
			if ( slot.Age >= slot.Duration )
			{
				DeactivateDecalSlot( ref slot );
				continue;
			}

			if ( slot.Decal.IsValid() )
			{
				float fadeIn = slot.FadeIn > 0.001f ? Math.Clamp( slot.Age / slot.FadeIn, 0f, 1f ) : 1f;
				float remain = slot.Duration - slot.Age;
				float fadeOut = slot.FadeOut > 0.001f ? Math.Clamp( remain / slot.FadeOut, 0f, 1f ) : 1f;
				float fade = fadeIn * fadeOut;
				Color c = slot.BaseTint;
				c.a *= fade;
				slot.Decal.ColorTint = c;
				if ( slot.UsesFireZoneDef && slot.Definition is not null )
				{
					slot.Definition.EmissionEnergy = slot.BaseEmissionEnergy * fade;
				}
			}
		}

		for ( int i = 0; i < MaxZoneSlots; i++ )
		{
			ref ZoneSlot zone = ref _zonePool[i];
			if ( !zone.Active )
				continue;

			float previousElapsed = zone.Elapsed;
			zone.Elapsed += dt;
			float rampIn = Math.Clamp( zone.Elapsed / 0.25f, 0.35f, 1f );
			float fallStart = Math.Clamp( zone.FalloffStart01 > 0f ? zone.FalloffStart01 : 0.85f, 0f, 0.999f );

			if ( zone.EmitFlames && previousElapsed < zone.FlameDuration )
			{
				EmitZoneFlameStep( in zone, previousElapsed, fallStart );
			}

			if ( zone.EmitEmbers && zone.EmberDuration > 0f && zone.EmberRate > 0f && zone.Elapsed <= zone.EmberDuration )
			{
				float norm = Math.Clamp( zone.Elapsed / zone.EmberDuration, 0f, 1f );
				float tail = norm <= fallStart ? 1f : Math.Clamp( (1f - norm) / (1f - fallStart), 0f, 1f );
				zone.EmberAccumulator += zone.EmberRate * rampIn * tail * dt;
				int n = (int)zone.EmberAccumulator;
				if ( n > 0 )
				{
					zone.EmberAccumulator -= n;
					EmitGroundZoneEmbers( zone.Position, zone.Radius, n );
				}
			}

			if ( zone.EmitSparks && zone.SparkDuration > 0f && zone.SparkRate > 0f && zone.Elapsed <= zone.SparkDuration )
			{
				float norm = Math.Clamp( zone.Elapsed / zone.SparkDuration, 0f, 1f );
				float tail = norm <= fallStart ? 1f : Math.Clamp( (1f - norm) / (1f - fallStart), 0f, 1f );
				zone.SparkAccumulator += zone.SparkRate * rampIn * tail * dt;
				int n = (int)zone.SparkAccumulator;
				if ( n > 0 )
				{
					zone.SparkAccumulator -= n;
					EmitGroundZoneSparks( zone.Position, zone.Radius, n );
				}
			}

			if ( zone.EmitSmoke && zone.Elapsed >= zone.SmokeDelay && !zone.SmokeBurstDone )
			{
				zone.SmokeBurstDone = true;
				if ( zone.SmokeBurstCount > 0 )
				{
					EmitGroundZoneSmoke( zone.Position, zone.Radius, zone.SmokeBurstCount, zone.Layer, zone.FoyerCursor );
					zone.FoyerCursor = (zone.FoyerCursor + zone.SmokeBurstCount) % ZoneFlameFoyerCount;
				}
			}

			float smokeEnd = zone.SmokeDelay + zone.SmokeDuration;
			if ( zone.EmitSmoke && zone.SmokeDuration > 0f && zone.SmokeRate > 0f && zone.Elapsed >= zone.SmokeDelay && zone.Elapsed <= smokeEnd )
			{
				float norm = Math.Clamp( (zone.Elapsed - zone.SmokeDelay) / zone.SmokeDuration, 0f, 1f );
				float tail = norm <= fallStart ? 1f : Math.Clamp( (1f - norm) / (1f - fallStart), 0f, 1f );
				zone.SmokeAccumulator += zone.SmokeRate * rampIn * tail * dt;
				int n = (int)zone.SmokeAccumulator;
				if ( n > 0 )
				{
					zone.SmokeAccumulator -= n;
					EmitGroundZoneSmoke( zone.Position, zone.Radius, n, zone.Layer, zone.FoyerCursor );
					zone.FoyerCursor = (zone.FoyerCursor + n) % ZoneFlameFoyerCount;
				}
			}

			if ( zone.Elapsed >= zone.EndTime )
			{
				zone.Active = false;
			}
		}

		for ( int i = 0; i < MaxExplosionSlots; i++ )
		{
			ref ExplosionSlot exp = ref _explosionPool[i];
			if ( !exp.Active )
				continue;

			float previousElapsed = exp.Elapsed;
			exp.Elapsed += dt;

			// A short ramp keeps feeding the initial front while it expands.
			if ( exp.EmitFlames && exp.FlameDuration > 0f && exp.FlameRate > 0f && previousElapsed < exp.FlameDuration )
			{
				exp.FlameAccumulator += IntegrateEmissionRamp( previousElapsed, exp.Elapsed, exp.FlameDuration, exp.FlameFalloffStart01, exp.FlameRate );
				int emitFlames = (int)exp.FlameAccumulator;
				if ( emitFlames > 0 )
				{
					exp.FlameAccumulator -= emitFlames;
					EmitImpactFlames( exp.Position, emitFlames, exp.Layer, exp.Scale );
				}
			}

			// Let the flame front establish before releasing the smoke.
			if ( exp.EmitSmoke && exp.Elapsed >= exp.SmokeDelay && !exp.SmokeBurstDone )
			{
				exp.SmokeBurstDone = true;
				if ( exp.SmokeBurstCount > 0 )
				{
					EmitExplosionSmoke( exp.Position, exp.SmokeBurstCount, exp.Layer, exp.Scale );
				}
			}
			float smokeEnd = exp.SmokeDelay + exp.SmokeDuration;
			if ( exp.EmitSmoke && exp.SmokeDuration > 0f && exp.SmokeRate > 0f && exp.Elapsed >= exp.SmokeDelay && previousElapsed < smokeEnd )
			{
				exp.SmokeAccumulator += IntegrateEmissionRamp( previousElapsed - exp.SmokeDelay,
					exp.Elapsed - exp.SmokeDelay, exp.SmokeDuration, exp.SmokeFalloffStart01, exp.SmokeRate );
				int emitSmoke = (int)exp.SmokeAccumulator;
				if ( emitSmoke > 0 )
				{
					exp.SmokeAccumulator -= emitSmoke;
					EmitExplosionSmoke( exp.Position, emitSmoke, exp.Layer, exp.Scale );
				}
			}

			if ( exp.Elapsed >= exp.EndTime )
			{
				exp.Active = false;
			}
		}

		RecordGpuSparkSubstep( dt );
	}

	private static float IntegrateEmissionRamp( float from, float to, float duration, float falloffStart01, float rate )
	{
		// Integral of a constant rate followed by a linear falloff. Clip both ends to the emission window.
		float a = Math.Clamp( from, 0f, duration );
		float b = Math.Clamp( to, 0f, duration );
		float falloffStart = Math.Clamp( falloffStart01, 0f, 0.999f ) * duration;
		float tailA = MathF.Max( 0f, a - falloffStart );
		float tailB = MathF.Max( 0f, b - falloffStart );
		return rate * (b - a - (tailB * tailB - tailA * tailA) / (2f * (duration - falloffStart)));
	}

	[Rpc.Broadcast( NetFlags.Unreliable | NetFlags.DiscardOnDelay | NetFlags.HostOnly )]
	public void ReceiveSpellEventRpc( ushort spellVfxId, byte elementId, Vector3 position, Vector3 direction )
	{
		if ( Application.IsHeadless ) return;

		SpellElementId element = elementId < SpellVfxManifest.ElementCount
			? (SpellElementId)elementId
			: SpellElementId.Arcane;
		var evt = new SpellVfxEvent( spellVfxId, element, position, direction );
		DispatchSpellEvent( in evt );
	}

	public void DispatchSpellEvent( in SpellVfxEvent evt )
	{
		if ( Application.IsHeadless ) return;

		if ( evt.SpellVfxId == (ushort)SpellPrimitiveId.Projectile )
		{
			SpawnProjectile( evt.ElementId, evt.Position, evt.Direction, heavyImpact: false );
			return;
		}

		SpellVfxDistanceTier tier = EvaluateCulling( evt.Position, DefaultBoundsRadius, out _ );
		if ( tier == SpellVfxDistanceTier.Culled )
		{
			_culledThisFrame++;
			return;
		}

		Model model = WarmupMeshModel ?? SpellVfxMeshLibrary.ImpactBurstShell ?? Model.Cube;
		Material mat = Manifest.GetElementMaterial( evt.ElementId );
		if ( model is not null && mat is not null )
		{
			Rotation rot = evt.Direction.LengthSquared > 0.0001f
				? Rotation.LookAt( evt.Direction.Normal, Vector3.Up )
				: Rotation.Identity;
			AcquireMesh( model, mat, evt.Position, rot, Vector3.One * 0.5f, Vector3.One * 0.9f, 0.25f, Color.White, true );
		}

		EmitImpactSparks( evt.Position, Vector3.Up, 4, allowFarFlash: tier == SpellVfxDistanceTier.FarSilhouette );
	}

	public int SpawnProjectile( SpellElementId element, Vector3 position, Vector3 direction, bool heavyImpact = false, float? lifetimeOverride = null )
	{
		if ( Application.IsHeadless || !_poolsInitialized )
			return -1;

		SpellVfxDistanceTier tier = EvaluateCulling( position, DefaultBoundsRadius, out float distSq );
		if ( tier == SpellVfxDistanceTier.Culled )
		{
			_culledThisFrame++;
			return -1;
		}

		SpellVfxMeshLibrary.EnsureInitialized();
		SpellProjectilePreset preset = SpellProjectilePresets.Get( element );
		Material mat = Manifest.GetElementMaterial( element );
		if ( mat is null )
			return -1;

		bool isFire = element == SpellElementId.Fire;
		bool useLod1 = tier == SpellVfxDistanceTier.FarSilhouette || distSq > LodSwitchDistanceUnits * LodSwitchDistanceUnits;
		Model model = isFire
			? (useLod1 ? SpellVfxMeshLibrary.FireballHeadLod1 : SpellVfxMeshLibrary.FireballHeadLod0)
			: (useLod1 ? SpellVfxMeshLibrary.ProjectileCoreLod1 : SpellVfxMeshLibrary.ProjectileCoreLod0);

		Vector3 dir = direction.LengthSquared > 0.0001f ? direction.Normal : Vector3.Forward;
		Rotation rot = Rotation.LookAt( dir, Vector3.Up );
		Vector3 startScale = isFire ? Vector3.One : preset.StartScale;
		Vector3 endScale = isFire ? Vector3.One : preset.EndScale;
		float lifetime = lifetimeOverride.HasValue && lifetimeOverride.Value > 0.01f ? lifetimeOverride.Value : preset.LifetimeSeconds;

		int slotIndex = AcquireMesh( model, mat, position, rot, startScale, endScale, lifetime, Color.White, !isFire );
		if ( slotIndex < 0 )
		{
			if ( tier == SpellVfxDistanceTier.FarSilhouette )
				EmitImpactSparks( position, Vector3.Up, 1, allowFarFlash: true );
			return -1;
		}

		ref MeshSlot slot = ref _meshPool[slotIndex];
		slot.Velocity = dir * preset.SpeedUnits;
		slot.Element = element;
		slot.IsProjectile = true;
		slot.IsTrailMesh = false;
		slot.HeavyImpact = heavyImpact;
		slot.TrailSparkTimer = 0f;
		slot.TrailSparkInterval = (!isFire && tier == SpellVfxDistanceTier.NearFull) ? preset.TrailSparkInterval : 0f;
		slot.FlightFlameTimer = 0f;
		slot.FlightSmokeTimer = 0f;
		slot.DistanceCreditCm = 0f;
		slot.ProjectileAudio = PlaySpellAudio( element, "projectile", position );
		slot.UsingLod1 = useLod1;

		// Autonomous Fireball trailing sleeve mesh (0 extra lights during flight).
		if ( isFire && tier != SpellVfxDistanceTier.FarSilhouette )
		{
			Material trailMat = Manifest.FireTrailMaterial ?? mat;
			Model trailModel = useLod1 ? SpellVfxMeshLibrary.FireballTrailLod1 : SpellVfxMeshLibrary.FireballTrailLod0;
			int trailSlot = AcquireMesh( trailModel, trailMat, position, rot, Vector3.One, Vector3.One, lifetime, Color.White, false );
			if ( trailSlot >= 0 )
			{
				ref MeshSlot tSlot = ref _meshPool[trailSlot];
				tSlot.Velocity = dir * preset.SpeedUnits;
				tSlot.Element = element;
				tSlot.IsProjectile = false;
				tSlot.IsTrailMesh = true;
				tSlot.UsingLod1 = useLod1;
			}

			// Pre-emit leading flames & smoke immediately on frame 0 so fast projectiles never outrun their particles.
			EmitFlightFlames( position, dir, 3 );
			if ( tier == SpellVfxDistanceTier.NearFull )
			{
				EmitFlightSmoke( position, dir, 2 );
			}
		}

		if ( !isFire && (tier == SpellVfxDistanceTier.NearFull || tier == SpellVfxDistanceTier.MidReduced) )
		{
			EmitImpactSparks( position, Vector3.Up, Math.Min( 4, preset.SparkBurstOnCast ), allowFarFlash: false );
		}

		return slotIndex;
	}

	/// <summary>
	/// Simplified Fireball explosion preserving Shura's visual identity using only:
	/// - ExplosionCore (brief core flash + tight incandescent wisps)
	/// - ImpactSpark (55 ballistic sparks with Curl 3D turbulence, drag [2, 3])
	/// - DustFire (short radial burst with a decaying emission ramp)
	/// - Smoke (delayed expansion followed by thermal lift)
	/// - 1 shadowless PointLight (&lt;= 0.40 s) + 1 soot Decal (ring-buffer 32)
	/// </summary>
	public void TriggerFireballExplosion( Vector3 position, bool emitLightAndDecal = true )
	{
		if ( Application.IsHeadless || !_poolsInitialized )
			return;

		if ( _fireballDefinition?.Layers is { Count: > 0 } )
		{
			TriggerExplosionFromDefinition( _fireballDefinition, position, emitLight: emitLightAndDecal );
			return;
		}

		SpellVfxDistanceTier tier = EvaluateCulling( position, DefaultBoundsRadius, out _ );
		if ( tier == SpellVfxDistanceTier.Culled )
			return;

		PlaySpellAudio( SpellElementId.Fire, "explosion", position );
		EmitImpactSparks( position, Vector3.Up, 55, allowFarFlash: tier == SpellVfxDistanceTier.FarSilhouette, speedMultiplier: 1.0f, worldScale: ShuraFireImpactScale );

		if ( tier == SpellVfxDistanceTier.FarSilhouette )
			return;

		EmitExplosionCore( position, 32 );
		EmitImpactFlames( position, 48 );
		AcquireExplosionSlot( position, emitFlames: true, emitSmoke: tier == SpellVfxDistanceTier.NearFull );

		if ( emitLightAndDecal && tier == SpellVfxDistanceTier.NearFull )
		{
			SpellProjectilePreset preset = SpellProjectilePresets.Get( SpellElementId.Fire );
			AcquirePointLight( position, preset.HeavyImpactLightColor, 190f, 3.4f, 0.40f );
		}
	}

	/// <summary>
	/// Triggers an explosion directly from a data-driven SpellVfxDefinition (.svfx),
	/// allowing the studio HUD to mute or inspect any individual layer.
	/// </summary>
	public void TriggerExplosionFromDefinition( SpellVfxDefinition spell, Vector3 position, Func<string, bool> isLayerEnabled = null, bool emitLight = true )
	{
		if ( Application.IsHeadless || !_poolsInitialized || spell?.Layers is null )
			return;

		SpellVfxDistanceTier tier = EvaluateCulling( position, DefaultBoundsRadius, out _ );
		if ( tier == SpellVfxDistanceTier.Culled )
			return;

		float scale = MathF.Max( 0.1f, spell.ImpactScale );
		bool emitted = false;
		for ( int i = 0; i < spell.Layers.Count; i++ )
		{
			SpellVfxLayerDef layer = spell.Layers[i];
			if ( layer is null || layer.Phase != SpellVfxPhase.Explosion || !layer.Enabled )
				continue;

			if ( !emitLight && layer.Kind == SpellVfxLayerKind.PointLight )
				continue;

			if ( isLayerEnabled is not null && !isLayerEnabled( layer.Id ) )
				continue;

			TriggerSingleLayerInternal( layer, position, Vector3.Forward, scale, tier );
			emitted = true;
		}
		if ( emitted ) PlaySpellAudio( spell.Element, "explosion", position );
	}

	/// <summary>
	/// Triggers a single SpellVfxLayerDef in isolation (for studio Solo inspection).
	/// </summary>
	public void TriggerSingleLayer( SpellVfxLayerDef layer, Vector3 center, Vector3 forward, float impactScale = 1.0f, float zoneRadiusOverride = 0f )
	{
		if ( Application.IsHeadless || !_poolsInitialized || layer is null )
			return;

		SpellVfxDistanceTier tier = EvaluateCulling( center, DefaultBoundsRadius, out _ );
		if ( tier == SpellVfxDistanceTier.Culled )
			return;

		TriggerSingleLayerInternal( layer, center, forward, MathF.Max( 0.1f, impactScale ), tier, zoneRadiusOverride );
	}

	private void TriggerSingleLayerInternal( SpellVfxLayerDef layer, Vector3 position, Vector3 forward, float impactScale, SpellVfxDistanceTier tier, float zoneRadiusOverride = 0f )
	{
		switch ( layer.Kind )
		{
			case SpellVfxLayerKind.FireHitFlash:
			case SpellVfxLayerKind.FireHitFlames:
			case SpellVfxLayerKind.FireHitSparks:
				EmitFireHitLayer( layer, position, tier, impactScale );
				break;
			case SpellVfxLayerKind.ImpactSparks:
			{
				int count = layer.BurstCount > 0 ? layer.BurstCount : 55;
				EmitImpactSparks( position, Vector3.Up, count, allowFarFlash: tier == SpellVfxDistanceTier.FarSilhouette, speedMultiplier: 1.0f, worldScale: impactScale );
				break;
			}
			case SpellVfxLayerKind.CoreBurst:
			{
				if ( tier == SpellVfxDistanceTier.FarSilhouette ) return;
				EmitExplosionCoreBurst( position, layer.BurstCount > 0 ? layer.BurstCount : 32, layer, impactScale );
				break;
			}
			case SpellVfxLayerKind.ExplosionFlames:
			{
				if ( tier == SpellVfxDistanceTier.FarSilhouette ) return;
				if ( layer.BurstCount > 0 )
				{
					EmitImpactFlames( position, layer.BurstCount, layer, impactScale );
				}
				if ( layer.EmissionRate > 0f && layer.EmissionDuration > 0f )
				{
					AcquireExplosionSlot(
						position,
						emitFlames: true,
						emitSmoke: false,
						flameRate: layer.EmissionRate,
						flameDuration: layer.EmissionDuration,
						flameFalloffStart01: layer.RampFalloffStart01,
						layer: layer, scale: impactScale );
				}
				break;
			}
			case SpellVfxLayerKind.ExplosionSmoke:
			{
				if ( tier != SpellVfxDistanceTier.NearFull ) return;
				AcquireExplosionSlot(
					position,
					emitFlames: false,
					emitSmoke: true,
					smokeDelay: MathF.Max( 0f, layer.DelaySeconds ),
					smokeBurstCount: layer.BurstCount,
					smokeRate: layer.EmissionRate,
					smokeDuration: layer.EmissionDuration,
					smokeFalloffStart01: layer.RampFalloffStart01,
					layer: layer, scale: impactScale );
				break;
			}
			case SpellVfxLayerKind.PointLight:
			{
				if ( tier != SpellVfxDistanceTier.NearFull ) return;
				SpellProjectilePreset preset = SpellProjectilePresets.Get( SpellElementId.Fire );
				float radius = layer.LightRadius > 0f ? layer.LightRadius : 190f;
				float intensity = layer.LightIntensity > 0f ? layer.LightIntensity : 3.4f;
				float duration = layer.LifetimeMax > 0f ? layer.LifetimeMax : 0.40f;
				Vector3 lightPos = layer.Phase == SpellVfxPhase.Zone ? position + Vector3.Up * 24f : position;
				AcquirePointLight( lightPos, preset.HeavyImpactLightColor, radius, intensity, duration );
				break;
			}
			case SpellVfxLayerKind.FlightFlames:
				EmitFlightFlames( position, forward, 1 );
				break;
			case SpellVfxLayerKind.FlightSmoke:
				EmitFlightSmoke( position, forward, 1 );
				break;
			case SpellVfxLayerKind.ZoneDecal:
			{
				if ( tier != SpellVfxDistanceTier.NearFull ) return;
				float radius = zoneRadiusOverride > 1f ? zoneRadiusOverride : (layer.SpawnRadiusMax > 1f ? layer.SpawnRadiusMax : 105f);
				float decalDiameter = radius * 2f / FireZoneDecalVisibleRadiusRatio;
				float decalDepth = layer.DecalDepth > 1f ? layer.DecalDepth : 64f;
				float decalDur = layer.LifetimeMax > 0.1f ? layer.LifetimeMax : 5.8f;
				AcquireDecal( position + Vector3.Up * 8f, Rotation.LookAt( Vector3.Down, Vector3.Forward ), new Vector3( decalDiameter, decalDiameter, decalDepth ), Color.White, decalDur, useFireZoneDecal: true, fadeIn: 0.35f, fadeOut: 1.2f, emissionEnergy: 2.2f );
				break;
			}
			case SpellVfxLayerKind.ZoneFlames:
			{
				if ( tier == SpellVfxDistanceTier.FarSilhouette ) return;
				float radius = zoneRadiusOverride > 1f ? zoneRadiusOverride : (layer.SpawnRadiusMax > 1f ? layer.SpawnRadiusMax : 105f);
				float falloff = layer.RampFalloffStart01 > 0f ? layer.RampFalloffStart01 : 0.85f;
				if ( layer.BurstCount > 0 ) EmitGroundZoneFlames( position, radius, layer.BurstCount, layer );
				if ( layer.EmissionRate > 0f && layer.EmissionDuration > 0f )
					AcquireZoneSlot( position, radius, falloff, emitFlames: true, flameRate: layer.EmissionRate, flameDuration: layer.EmissionDuration, layer: layer );
				break;
			}
			case SpellVfxLayerKind.ZoneEmbers:
			{
				if ( tier == SpellVfxDistanceTier.FarSilhouette ) return;
				float radius = zoneRadiusOverride > 1f ? zoneRadiusOverride : (layer.SpawnRadiusMax > 1f ? layer.SpawnRadiusMax : 105f);
				float falloff = layer.RampFalloffStart01 > 0f ? layer.RampFalloffStart01 : 0.85f;
				if ( layer.BurstCount > 0 ) EmitGroundZoneEmbers( position, radius, layer.BurstCount );
				if ( layer.EmissionRate > 0f && layer.EmissionDuration > 0f )
					AcquireZoneSlot( position, radius, falloff, emitEmbers: true, emberRate: layer.EmissionRate, emberDuration: layer.EmissionDuration );
				break;
			}
			case SpellVfxLayerKind.ZoneSparks:
			{
				float radius = zoneRadiusOverride > 1f ? zoneRadiusOverride : (layer.SpawnRadiusMax > 1f ? layer.SpawnRadiusMax : 105f);
				float falloff = layer.RampFalloffStart01 > 0f ? layer.RampFalloffStart01 : 0.85f;
				if ( layer.BurstCount > 0 ) EmitGroundZoneSparks( position, radius, layer.BurstCount );
				if ( layer.EmissionRate > 0f && layer.EmissionDuration > 0f )
					AcquireZoneSlot( position, radius, falloff, emitSparks: true, sparkRate: layer.EmissionRate, sparkDuration: layer.EmissionDuration );
				break;
			}
			case SpellVfxLayerKind.ZoneSmoke:
			{
				if ( tier != SpellVfxDistanceTier.NearFull ) return;
				float radius = zoneRadiusOverride > 1f ? zoneRadiusOverride : (layer.SpawnRadiusMax > 1f ? layer.SpawnRadiusMax : 105f);
				float delay = MathF.Max( 0f, layer.DelaySeconds );
				float falloff = layer.RampFalloffStart01 > 0f ? layer.RampFalloffStart01 : 0.85f;
				if ( delay <= 0.001f && layer.BurstCount > 0 )
				{
					EmitGroundZoneSmoke( position, radius, layer.BurstCount, layer );
				}
				if ( (delay > 0.001f && layer.BurstCount > 0) || (layer.EmissionRate > 0f && layer.EmissionDuration > 0f) )
					AcquireZoneSlot( position, radius, falloff, emitSmoke: true, smokeDelay: delay, smokeBurstCount: delay > 0.001f ? layer.BurstCount : 0,
						smokeRate: layer.EmissionRate, smokeDuration: layer.EmissionDuration, layer: layer,
						foyerCursor: delay > 0.001f ? 0 : layer.BurstCount % ZoneFlameFoyerCount );
				break;
			}
		}
	}

	/// <summary>
	/// Triggers a data-driven ground zone spell (.svfx) reusing all fixed Fireball pools.
	/// Zero allocations, zero extra shaders/PSOs.
	/// </summary>
	public void TriggerGroundZoneFromDefinition( SpellVfxDefinition spell, Vector3 groundPosition, Func<string, bool> isLayerEnabled = null )
	{
		if ( Application.IsHeadless || !_poolsInitialized || spell?.Layers is null )
			return;

		SpellVfxDistanceTier tier = EvaluateCulling( groundPosition, DefaultBoundsRadius, out _ );
		if ( tier == SpellVfxDistanceTier.Culled )
			return;

		float scale = MathF.Max( 0.1f, spell.ImpactScale );
		float linkedRadius = spell.ZoneRadiusUnits > 1f ? spell.ZoneRadiusUnits : 105f;
		float audioDuration = 0f;
		bool emitted = false;
		for ( int i = 0; i < spell.Layers.Count; i++ )
		{
			SpellVfxLayerDef layer = spell.Layers[i];
			if ( layer is null || layer.Phase != SpellVfxPhase.Zone || !layer.Enabled )
				continue;

			if ( isLayerEnabled is not null && !isLayerEnabled( layer.Id ) )
				continue;

			TriggerSingleLayerInternal( layer, groundPosition, Vector3.Up, scale, tier, linkedRadius );
			audioDuration = MathF.Max( audioDuration, layer.EmissionDuration );
			emitted = true;
		}
		if ( emitted && spell.Element == SpellElementId.Fire ) BeginFireZoneAudio( groundPosition, audioDuration );
	}

	private void AcquireZoneSlot(
		Vector3 position,
		float radius,
		float falloffStart01 = 0.85f,
		bool emitFlames = false,
		float flameRate = 0f,
		float flameDuration = 0f,
		bool emitEmbers = false,
		float emberRate = 0f,
		float emberDuration = 0f,
		bool emitSparks = false,
		float sparkRate = 0f,
		float sparkDuration = 0f,
		bool emitSmoke = false,
		float smokeDelay = 0f,
		int smokeBurstCount = 0,
		float smokeRate = 0f,
		float smokeDuration = 0f,
		SpellVfxLayerDef layer = null,
		int foyerCursor = 0 )
	{
		for ( int i = 0; i < MaxZoneSlots; i++ )
		{
			ref ZoneSlot zone = ref _zonePool[i];
			if ( !zone.Active )
			{
				zone = default;
				zone.Active = true;
				zone.Layer = layer;
				zone.FoyerCursor = foyerCursor;
				zone.Position = position;
				zone.Radius = radius;
				zone.FalloffStart01 = falloffStart01;
				zone.EmitFlames = emitFlames;
				zone.FlameRate = flameRate;
				zone.FlameDuration = flameDuration;
				if ( emitFlames ) zone.FlamePhase = (float)_rng.NextDouble();
				zone.EmitEmbers = emitEmbers;
				zone.EmberRate = emberRate;
				zone.EmberDuration = emberDuration;
				zone.EmitSparks = emitSparks;
				zone.SparkRate = sparkRate;
				zone.SparkDuration = sparkDuration;
				zone.EmitSmoke = emitSmoke;
				zone.SmokeDelay = smokeDelay;
				zone.SmokeBurstCount = smokeBurstCount;
				zone.SmokeBurstDone = false;
				zone.SmokeRate = smokeRate;
				zone.SmokeDuration = smokeDuration;
				float end = MathF.Max( MathF.Max( flameDuration, emberDuration ), MathF.Max( sparkDuration, smokeDelay + smokeDuration ) );
				zone.EndTime = end + 0.1f;
				return;
			}
		}
	}

	private void TriggerProjectileImpact( SpellElementId element, Vector3 position, bool heavyImpact )
	{
		if ( element == SpellElementId.Fire && heavyImpact )
		{
			TriggerFireballExplosion( position, emitLightAndDecal: true );
			return;
		}

		SpellVfxDistanceTier tier = EvaluateCulling( position, DefaultBoundsRadius, out _ );
		if ( tier == SpellVfxDistanceTier.Culled )
			return;

		SpellProjectilePreset preset = SpellProjectilePresets.Get( element );
		int sparkCount = heavyImpact ? Math.Clamp( Math.Max( preset.SparkBurstOnImpact, 24 ), 12, 55 ) : Math.Clamp( preset.SparkBurstOnImpact, 6, 10 );
		EmitImpactSparks( position, Vector3.Up, sparkCount, allowFarFlash: tier == SpellVfxDistanceTier.FarSilhouette );

		if ( !heavyImpact || tier != SpellVfxDistanceTier.NearFull )
			return;

		AcquirePointLight( position, preset.HeavyImpactLightColor, preset.HeavyImpactLightRadius, preset.HeavyImpactLightIntensity, preset.HeavyImpactLightDuration );
		AcquireDecal( position, Rotation.LookAt( Vector3.Down, Vector3.Forward ), new Vector3( preset.HeavyImpactDecalSize.x, preset.HeavyImpactDecalSize.y, Math.Max( 120f, preset.HeavyImpactDecalSize.z ) ), preset.HeavyImpactDecalColor, 4.0f );
	}

	private void AcquireExplosionSlot(
		Vector3 position,
		bool emitFlames,
		bool emitSmoke,
		float flameRate = 150f,
		float flameDuration = 0.32f,
		float flameFalloffStart01 = 0.20f,
		float smokeDelay = 0.07f,
		int smokeBurstCount = 18,
		float smokeRate = 82f,
		float smokeDuration = 0.26f,
		float smokeFalloffStart01 = 0.35f,
		SpellVfxLayerDef layer = null,
		float scale = ShuraFireImpactScale )
	{
		for ( int i = 0; i < MaxExplosionSlots; i++ )
		{
			ref ExplosionSlot exp = ref _explosionPool[i];
			if ( !exp.Active )
			{
				exp.Active = true;
				exp.Layer = layer;
				exp.Scale = scale;
				exp.Position = position;
				exp.Elapsed = 0f;
				exp.FlameAccumulator = 0f;
				exp.FlameRate = flameRate;
				exp.FlameDuration = flameDuration;
				exp.FlameFalloffStart01 = flameFalloffStart01;
				exp.SmokeAccumulator = 0f;
				exp.SmokeDelay = smokeDelay;
				exp.SmokeBurstCount = smokeBurstCount;
				exp.SmokeRate = smokeRate;
				exp.SmokeDuration = smokeDuration;
				exp.SmokeFalloffStart01 = smokeFalloffStart01;
				exp.SmokeBurstDone = false;
				exp.EmitFlames = emitFlames;
				exp.EmitSmoke = emitSmoke;
				float endFlame = emitFlames ? flameDuration : 0f;
				float endSmoke = emitSmoke ? (smokeDelay + smokeDuration) : 0f;
				exp.EndTime = MathF.Max( endFlame, endSmoke ) + 0.05f;
				return;
			}
		}
	}

	public SpellVfxDistanceTier EvaluateCulling( Vector3 worldPos, float boundRadius, out float distanceSq )
	{
		distanceSq = float.MaxValue;
		if ( Application.IsHeadless ) return SpellVfxDistanceTier.Culled;

		CameraComponent camera = Scene?.Camera;
		if ( !camera.IsValid() ) return SpellVfxDistanceTier.Culled;

		distanceSq = (worldPos - camera.WorldPosition).LengthSquared;
		if ( ManualSimulation )
			return SpellVfxDistanceTier.NearFull;

		Frustum frustum = camera.GetFrustum();
		if ( !frustum.IsInside( in worldPos, boundRadius, partially: true ) )
			return SpellVfxDistanceTier.Culled;
		float nearSq = _scalability.NearDistanceUnits * _scalability.NearDistanceUnits;
		if ( distanceSq <= nearSq )
			return SpellVfxDistanceTier.NearFull;

		float midSq = _scalability.MidDistanceUnits * _scalability.MidDistanceUnits;
		if ( distanceSq <= midSq )
			return SpellVfxDistanceTier.MidReduced;

		return SpellVfxDistanceTier.FarSilhouette;
	}

	/// <summary>
	/// Impact sparks (Shura ImpactSpark / ky-hit-fire-shura override: drag [2, 3] s^-1).
	/// Rendered by master_spell_vfx_spark.shader in 1 pooled draw call. Zero allocations.
	/// </summary>
	public int EmitImpactSparks( Vector3 position, Vector3 normal, int requestedCount, bool allowFarFlash = false, float speedMultiplier = 1f, float worldScale = 1f )
	{
		if ( Application.IsHeadless || requestedCount <= 0 || !_sparkParticlePool.IsValid() )
			return 0;

		SpellVfxDistanceTier tier = EvaluateCulling( position, DefaultBoundsRadius, out _ );
		int count = ComputeCulledParticleCount( tier, requestedCount, allowSmoke: false, allowFarFlash: allowFarFlash, isSmoke: false );
		if ( count <= 0 )
			return 0;

		const float sparkSpeedCm = 1068.52063f;
		const float sparkSizeCm = 1.583845f;

		float scale = Math.Max( 0.1f, worldScale );
		Vector3 curlSeedOffset = new Vector3( 0.65f, 0.125f, 0.37f ) * ((float)_rng.NextDouble() * 4096f);
		float burstStartTime = Time.Now;

		int emitted = 0;
		for ( int i = 0; i < count; i++ )
		{
			Vector3 dir = SampleSphereDirection();
			float speedScale = 1.0f + (float)_rng.NextDouble() * 0.5f;
			float speed = sparkSpeedCm * speedScale * InchesPerCm * scale * speedMultiplier;
			float life = 0.50f + (float)_rng.NextDouble() * 0.50f;
			float drag01 = (float)_rng.NextDouble();
			float baseSize = sparkSizeCm * (0.55f + 0.45f * (float)_rng.NextDouble()) * InchesPerCm * scale;

			if ( UseGpuParticles )
			{
				float widthFactor = 1.0f;
				float lengthFactor = SparkLengthLut[0];
				EnqueueGpuSpark( new GpuSparkParticle
				{
					PositionAndAge = new Vector4( position.x, position.y, position.z, 0f ),
					VelocityAndLife = new Vector4( dir.x * speed, dir.y * speed, dir.z * speed, life ),
					OriginAndSeed = new Vector4( position.x, position.y, position.z, (float)_rng.NextDouble() ),
					CurlAndScale = new Vector4( curlSeedOffset.x, curlSeedOffset.y, curlSeedOffset.z, scale ),
					SizeAndAlpha = new Vector4( baseSize * widthFactor, baseSize * lengthFactor, 0f, 1f ),
					Params = new Vector4( 2.0f + drag01, baseSize, burstStartTime, 980f ),
					Extra = new Vector4( SparkModeImpact, 2555f, 0f, 0f )
				} );
				emitted++;
				continue;
			}

			if ( _sparkParticlePool.ParticleCount >= MaxAdditiveParticles )
				break;

			Particle p = _sparkParticlePool.Emit( position, i / (float)Math.Max( 1, count - 1 ) );
			if ( p is not null )
			{
				p.Velocity = dir * speed;
				// Zero-alloc per-particle state (Collision = false locked per Charter §4)
				p.StartPosition = position;
				p.HitPos = curlSeedOffset;
				p.HitNormal = new Vector3( scale, burstStartTime, 0f );
				p.HitTime = 0f; // prevAge
				p.Color = new Color( life, drag01, baseSize, 0f );
				ApplyImpactSparkStep( p, 0f );
			}
			emitted++;
		}

		return emitted;
	}

	/// <summary>
	/// Radiant flare-style burst of small incandescent particles (single pooled draw call,
	/// 8-vertex octagons via master_spell_vfx_fire_sprite.shader). Zero allocations.
	/// </summary>
	public int EmitExplosionCore( Vector3 center, int moteCount, bool includeFlash = false ) =>
		EmitExplosionCoreBurst( center, moteCount );

	public int EmitExplosionCoreBurst( Vector3 center, int requestedCount, SpellVfxLayerDef layer = null, float scale = ShuraFireImpactScale )
	{
		if ( Application.IsHeadless || !_coreParticlePool.IsValid() || requestedCount <= 0 )
			return 0;

		SpellVfxDistanceTier tier = EvaluateCulling( center, DefaultBoundsRadius, out _ );
		int count = ComputeCulledParticleCount( tier, requestedCount, allowSmoke: false, allowFarFlash: true, isSmoke: false );
		if ( count <= 0 )
			return 0;

		int emitted = 0;

		for ( int i = 0; i < count; i++ )
		{
			if ( _coreParticlePool.ParticleCount >= MaxAdditiveParticles )
				break;

			Vector3 dir = SampleSphereDirection();
			// Keep the hot flecks inside the initial flame body, with a much shorter flash.
			float rad = SampleRange( layer?.SpawnRadiusMin ?? 0f, layer?.SpawnRadiusMax ?? 10f ) * scale;
			Vector3 spawnPos = center + dir * rad;
			float speed = SampleRange( layer?.SpeedMax > 0f ? layer.SpeedMin : 115f, layer?.SpeedMax > 0f ? layer.SpeedMax : 235f ) * scale;
			Vector3 velocity = dir * speed;
			float life = SampleRange( layer?.LifetimeMax > 0f ? layer.LifetimeMin : 0.55f, layer?.LifetimeMax > 0f ? layer.LifetimeMax : 0.95f );
			float drag = SampleRange( layer?.DragMax > 0f ? layer.DragMin : 2.6f, layer?.DragMax > 0f ? layer.DragMax : 3.8f );
			// Compact ember cells 0..5 only (inspired by Shura fire-slash-trail-loop Ember1/2).
			float cellIndex = _rng.Next( 0, 6 );
			float baseSize = SampleRange( layer?.SizeMax > 0f ? layer.SizeMin : 0.32f, layer?.SizeMax > 0f ? layer.SizeMax : 0.72f ) * scale;
			float baseIntensity = 1.15f + (float)_rng.NextDouble() * 0.55f;

			Particle p = _coreParticlePool.Emit( spawnPos, (float)_rng.NextDouble() );
			if ( p is not null )
			{
				float twinkleFreq = 10f + (float)_rng.NextDouble() * 16f;
				float twinklePhase = (float)_rng.NextDouble() * MathF.Tau;

				p.Velocity = velocity;
				p.DeathTime = p.BornTime + life;
				p.Size = new Vector3( baseSize, baseSize, life );
				p.Angles = new Angles( 0f, 0f, (float)_rng.NextDouble() * 360f );
				// Zero-alloc per-particle state (Collision = false locked per Charter §4)
				p.StartPosition = center;
				p.HitPos = new Vector3( life, drag, cellIndex );
				p.HitNormal = new Vector3( twinkleFreq, twinklePhase, 120f ); // z = curlStrength (u/s^2)
				p.HitTime = 0f; // prevAge
				p.Color = new Color( baseSize, baseIntensity, 0f, 0f );
				p.Alpha = 0f;
			}
			emitted++;
		}

		return emitted;
	}

	/// <summary>
	/// Impact flames / DustFire (burst + ramp, per-particle DistanceFade 200-260 cm).
	/// Rendered with 8-vertex octagons via master_spell_vfx_fire_sprite.shader. Zero allocations.
	/// </summary>
	public int EmitImpactFlames( Vector3 center, int requestedCount, SpellVfxLayerDef layer = null, float scale = ShuraFireImpactScale )
	{
		if ( Application.IsHeadless || requestedCount <= 0 || !_flameParticlePool.IsValid() )
			return 0;

		SpellVfxDistanceTier tier = EvaluateCulling( center, DefaultBoundsRadius, out _ );
		int count = ComputeCulledParticleCount( tier, requestedCount, allowSmoke: false, allowFarFlash: false, isSmoke: false );
		if ( count <= 0 )
			return 0;

		float radiusMin = layer?.SpawnRadiusMax > 0f ? layer.SpawnRadiusMin : 4f;
		float radiusMax = layer?.SpawnRadiusMax > 0f ? layer.SpawnRadiusMax : 19f;
		float sizeMin = layer?.SizeMax > 0f ? layer.SizeMin : 24f;
		float sizeMax = layer?.SizeMax > 0f ? layer.SizeMax : 46f;
		float lifeMin = layer?.LifetimeMax > 0f ? layer.LifetimeMin : 0.25f;
		float lifeMax = layer?.LifetimeMax > 0f ? layer.LifetimeMax : 0.52f;
		float speedMin = layer?.SpeedMax > 0f ? layer.SpeedMin : 70f;
		float speedMax = layer?.SpeedMax > 0f ? layer.SpeedMax : 260f;
		float drag = layer?.DragMax > 0f ? layer.DragMax : 3.5f;
		float lift = (layer?.BuoyancyUp ?? 59f) * scale;
		float fadeStart = (layer?.DistanceFadeStartCm > 0f ? layer.DistanceFadeStartCm : 200f) * InchesPerCm * scale;
		float fadeEnd = (layer?.DistanceFadeEndCm > 0f ? layer.DistanceFadeEndCm : 260f) * InchesPerCm * scale;
		int emitted = 0;
		for ( int i = 0; i < count; i++ )
		{
			if ( _flameParticlePool.ParticleCount >= MaxFlameParticles )
				break;

			Vector3 dir = SampleSphereDirection();
			dir.z *= dir.z < 0f ? 0.52f : 0.90f;
			float front = (float)_rng.NextDouble();
			Vector3 spawnPos = center + dir * (Blend( radiusMin, radiusMax, front ) * scale);

			Particle p = _flameParticlePool.Emit( spawnPos, (float)_rng.NextDouble() );
			if ( p is not null )
			{
				// The faster tongues define the front. Broader, slower flames fill its wake.
				p.Velocity = dir * (Blend( speedMin, speedMax, front ) * scale);
				float life = Blend( lifeMin, lifeMax, (1f - front + (float)_rng.NextDouble()) * 0.5f );
				p.DeathTime = p.BornTime + life;
				float size = Blend( sizeMin, sizeMax, (1f - front + (float)_rng.NextDouble()) * 0.5f ) * scale;
				p.Size = new Vector3( size, size, life );
				p.Angles = new Angles( 0f, 0f, ((float)_rng.NextDouble() - 0.5f) * 72f );
				// Zero-alloc per-particle state (Collision = false locked per Charter §4)
				p.StartPosition = spawnPos;
				p.HitPos = new Vector3( life, 1f, (float)_rng.NextDouble() ); // x=life, y=isExplosion(1), z=phase01
				p.HitNormal = new Vector3( 0f, drag, lift ); // x = max distance reached
				p.HitTime = 0f; // prevAge
				p.Color = new Color( fadeStart, fadeEnd, 0f );
				p.Alpha = 0.78f;
			}
			emitted++;
		}

		return emitted;
	}

	/// <summary>
	/// Flight flames (DustFire trail matching CascadeFireballEmitter.cs). Zero allocations.
	/// </summary>
	public int EmitFlightFlames( Vector3 center, Vector3 forward, int requestedCount )
	{
		if ( Application.IsHeadless || requestedCount <= 0 || !_flameParticlePool.IsValid() )
			return 0;

		SpellVfxDistanceTier tier = EvaluateCulling( center, DefaultBoundsRadius, out _ );
		int count = ComputeCulledParticleCount( tier, requestedCount, allowSmoke: false, allowFarFlash: false, isSmoke: false );
		if ( count <= 0 )
			return 0;

		Vector3 fwd = forward.LengthSquared > 0.0001f ? forward.Normal : Vector3.Forward;
		int emitted = 0;

		for ( int i = 0; i < count; i++ )
		{
			if ( _flameParticlePool.ParticleCount >= MaxFlameParticles )
				break;

			Vector3 radialDir = SampleSphereDirection();
			float radialCm = 30f + (float)_rng.NextDouble() * 20f;
			float axialCm = 20f + (float)_rng.NextDouble() * 75f;
			Vector3 offset = (radialDir * radialCm + fwd * axialCm) * (InchesPerCm * ShuraFireballFlightScale);
			Vector3 spawnPos = center + offset;

			Particle p = _flameParticlePool.Emit( spawnPos, (float)_rng.NextDouble() );
			if ( p is not null )
			{
				float rearSpeed = (150f + (float)_rng.NextDouble() * 300f) * InchesPerCm * ShuraFireballFlightScale;
				float radialSpeed = (float)_rng.NextDouble() * radialCm * InchesPerCm * ShuraFireballFlightScale;
				p.Velocity = -fwd * rearSpeed + radialDir * radialSpeed;
				float life = 0.15f + (float)_rng.NextDouble() * 0.25f;
				p.DeathTime = p.BornTime + life;
				// Shura CascadeFireballEmitter does not multiply sprite size by pose.Scale; 0.75 compensates tight crop.
				float size = (120f + (float)_rng.NextDouble() * 110f) * InchesPerCm * 0.75f;
				p.Size = new Vector3( size, size, life );
				p.Angles = new Angles( 0f, 0f, ((float)_rng.NextDouble() - 0.5f) * 72f );
				// y = 0 => flight flame (no buoyancy, no DistanceFade, CascadeFireballCurves.FireAlpha)
				p.StartPosition = spawnPos;
				p.HitPos = new Vector3( life, 0f, (float)_rng.NextDouble() );
				p.HitNormal = Vector3.Zero;
				p.HitTime = 0f;
				p.Alpha = 0f;
			}
			emitted++;
		}

		return emitted;
	}

	/// <summary>
	/// Flight smoke trail (NearFull only). Zero allocations.
	/// </summary>
	public int EmitFlightSmoke( Vector3 center, Vector3 forward, int requestedCount )
	{
		if ( Application.IsHeadless || requestedCount <= 0 || !_smokeParticlePool.IsValid() )
			return 0;

		SpellVfxDistanceTier tier = EvaluateCulling( center, DefaultBoundsRadius, out _ );
		int count = ComputeCulledParticleCount( tier, requestedCount, allowSmoke: true, allowFarFlash: false, isSmoke: true );
		if ( count <= 0 )
			return 0;

		Vector3 fwd = forward.LengthSquared > 0.0001f ? forward.Normal : Vector3.Forward;
		int emitted = 0;

		for ( int i = 0; i < count; i++ )
		{
			if ( _smokeParticlePool.ParticleCount >= MaxSmokeParticles )
				break;

			Vector3 spawnPos = center + (fwd * 75f + SampleSphereDirection() * ((float)_rng.NextDouble() * 10f)) * (InchesPerCm * ShuraFireballFlightScale);
			Particle p = _smokeParticlePool.Emit( spawnPos, (float)_rng.NextDouble() );
			if ( p is not null )
			{
				float rearSpeed = (80f + (float)_rng.NextDouble() * 90f) * InchesPerCm * ShuraFireballFlightScale;
				float life = 0.50f + (float)_rng.NextDouble() * 0.30f;
				float maxSize = (130f + (float)_rng.NextDouble() * 90f) * InchesPerCm * 0.85f;
				float baseAlpha = 0.78f + (float)_rng.NextDouble() * 0.20f;

				p.Velocity = -fwd * rearSpeed;
				p.DeathTime = p.BornTime + life;
				p.Size = new Vector3( maxSize * 0.3f, maxSize * 0.3f, maxSize * 0.3f );
				p.Angles = new Angles( 0f, 0f, (float)_rng.NextDouble() * 360f );
				p.HitPos = new Vector3( life, maxSize, baseAlpha );
				p.HitNormal = new Vector3( (float)_rng.NextDouble(), 0f, 0f );
				p.HitTime = 0f; // 0 = flight smoke (no buoyancy)
				p.Color = new Color( 0.22f, 0.21f, 0.20f, 1f );
				p.Alpha = 0f;
			}
			emitted++;
		}

		return emitted;
	}

	/// <summary>
	/// Smoke follows the radial blast, then slows and lifts as it expands.
	/// Zero allocations.
	/// </summary>
	public int EmitExplosionSmoke( Vector3 center, int requestedCount, SpellVfxLayerDef layer = null, float scale = ShuraFireImpactScale )
	{
		if ( Application.IsHeadless || requestedCount <= 0 || !_smokeParticlePool.IsValid() )
			return 0;

		SpellVfxDistanceTier tier = EvaluateCulling( center, DefaultBoundsRadius, out _ );
		int count = ComputeCulledParticleCount( tier, requestedCount, allowSmoke: true, allowFarFlash: false, isSmoke: true );
		if ( count <= 0 )
			return 0;

		float radiusMin = layer?.SpawnRadiusMax > 0f ? layer.SpawnRadiusMin : 8f;
		float radiusMax = layer?.SpawnRadiusMax > 0f ? layer.SpawnRadiusMax : 42f;
		float sizeMin = layer?.SizeMax > 0f ? layer.SizeMin : 38f;
		float sizeMax = layer?.SizeMax > 0f ? layer.SizeMax : 68f;
		float lifeMin = layer?.LifetimeMax > 0f ? layer.LifetimeMin : 1.10f;
		float lifeMax = layer?.LifetimeMax > 0f ? layer.LifetimeMax : 2.45f;
		float speedMin = layer?.SpeedMax > 0f ? layer.SpeedMin : 55f;
		float speedMax = layer?.SpeedMax > 0f ? layer.SpeedMax : 230f;
		float launchDrag = layer?.DragMax > 0f ? layer.DragMin : 0.9f;
		float settleDrag = layer?.DragMax > 0f ? layer.DragMax : 3.2f;
		float lift = (layer?.BuoyancyUp ?? 55f) * scale;
		int emitted = 0;
		for ( int i = 0; i < count; i++ )
		{
			if ( _smokeParticlePool.ParticleCount >= MaxSmokeParticles )
				break;

			Vector3 dir = SampleSphereDirection();
			dir.z = dir.z * 0.58f + 0.24f;
			float front = (float)_rng.NextDouble();
			Vector3 spawnOffset = dir * (Blend( radiusMin, radiusMax, front ) * scale);

			Particle p = _smokeParticlePool.Emit( center + spawnOffset, (float)_rng.NextDouble() );
			if ( p is not null )
			{
				float life = Blend( lifeMin, lifeMax, (1f - front + (float)_rng.NextDouble()) * 0.5f );
				float maxSize = SampleRange( sizeMin, sizeMax ) * scale;
				float baseAlpha = SampleRange( 0.52f, 0.74f );
				p.Velocity = dir * (Blend( speedMin, speedMax, front ) * scale);
				p.DeathTime = p.BornTime + life;
				p.Size = Vector3.One * (maxSize * 0.46f);
				p.Angles = new Angles( 0f, 0f, (float)_rng.NextDouble() * 360f );
				p.HitPos = new Vector3( life, maxSize, baseAlpha );
				p.HitNormal = new Vector3( (float)_rng.NextDouble(), launchDrag, lift );
				p.HitTime = 1f; // explosion smoke
				p.LastHitTime = 0f;
				p.Color = new Color( settleDrag, 0f, 0f );
				p.Alpha = 0f;
			}
			emitted++;
		}

		return emitted;
	}

	private Vector2 SampleDiscOffset( float radius, float power = 0.50f )
	{
		float angle = (float)_rng.NextDouble() * MathF.Tau;
		float r = MathF.Pow( (float)_rng.NextDouble(), power ) * radius;
		return new Vector2( MathF.Cos( angle ) * r, MathF.Sin( angle ) * r );
	}

	private static float Blend( float min, float max, float fraction ) => min + (max - min) * fraction;

	private float SampleRange( float min, float max ) => Blend( min, max, (float)_rng.NextDouble() );

	private const int ZoneFoyerCount = 12;
	private const int ZoneFlameFoyerCount = ZoneFoyerCount + 1;
	private const float ZoneFlameColumnScale = 0.5f;
	private const float LowFoyerRate = 29f;
	private const float HighFoyerRate = 34f;
	private const float WallFlameRate = LowFoyerRate * 4 + HighFoyerRate * 9;

	private static Vector2 GetZoneFoyerOffset( float radius, int foyerIndex )
	{
		const float goldenAngle = 2.3999632f;
		float fR = MathF.Sqrt( (foyerIndex + 0.5f) / ZoneFoyerCount ) * radius * 0.85f;
		float fAng = foyerIndex * goldenAngle;
		return new Vector2( MathF.Cos( fAng ) * fR, MathF.Sin( fAng ) * fR );
	}

	private void EmitZoneFlameStep( in ZoneSlot zone, float previousElapsed, float falloffStart )
	{
		if ( !_flameParticlePool.IsValid() )
			return;

		SpellVfxDistanceTier tier = EvaluateCulling( zone.Position, zone.Radius + 32f, out _ );
		if ( tier is SpellVfxDistanceTier.Culled or SpellVfxDistanceTier.FarSilhouette )
			return;

		float rateScale = zone.FlameRate / WallFlameRate * _scalability.GlobalParticleDensity;
		if ( tier == SpellVfxDistanceTier.MidReduced ) rateScale *= MidDistanceParticleScale;
		float previous = IntegrateEmissionRamp( 0f, previousElapsed, zone.FlameDuration, falloffStart, rateScale );
		float current = IntegrateEmissionRamp( 0f, zone.Elapsed, zone.FlameDuration, falloffStart, rateScale );
		for ( int i = 0; i < ZoneFlameFoyerCount; i++ )
		{
			// Phase-shift each periodic source so a whole ring never flashes at once.
			float phase = zone.FlamePhase + i * (5f / ZoneFlameFoyerCount);
			phase -= MathF.Floor( phase );
			float rate = IsLowFlameFoyer( i ) ? LowFoyerRate : HighFoyerRate;
			int births = (int)(current * rate + phase) - (int)(previous * rate + phase);
			for ( int n = 0; n < births; n++ )
			{
				if ( !EmitZoneFoyerFlame( zone.Position, zone.Radius, i, zone.Layer ) )
					return;
			}
		}
	}

	private static bool IsLowFlameFoyer( int index ) => index % 3 == 1;

	public int EmitGroundZoneFlames( Vector3 center, float radius, int requestedCount, SpellVfxLayerDef layer = null, int foyerCursor = 0 )
	{
		if ( Application.IsHeadless || requestedCount <= 0 || !_flameParticlePool.IsValid() )
			return 0;
		SpellVfxDistanceTier tier = EvaluateCulling( center, radius + 32f, out _ );
		int count = ComputeCulledParticleCount( tier, requestedCount, allowSmoke: false, allowFarFlash: false, isSmoke: false );
		int emitted = 0;
		while ( emitted < count && EmitZoneFoyerFlame( center, radius, (foyerCursor + emitted) % ZoneFlameFoyerCount, layer ) )
			emitted++;
		return emitted;
	}

	private bool EmitZoneFoyerFlame( Vector3 center, float radius, int foyer, SpellVfxLayerDef layer )
	{
		if ( _flameParticlePool.ParticleCount >= MaxFlameParticles )
			return false;

		const float columnRadiusUnits = 24f * InchesPerCm * ZoneFlameColumnScale;
		float riseMin = layer?.SpeedMax > 0f ? layer.SpeedMin : 40.5f;
		float riseMax = layer?.SpeedMax > 0f ? layer.SpeedMax : 107.5f;
		float lifeMin = layer?.LifetimeMax > 0f ? layer.LifetimeMin : 0.25f;
		float lifeMax = layer?.LifetimeMax > 0f ? layer.LifetimeMax : 0.51f;
		float widthMin = layer?.SizeMax > 0f ? layer.SizeMin : 9f;
		float widthMax = layer?.SizeMax > 0f ? layer.SizeMax : 17.5f;

		bool low = IsLowFlameFoyer( foyer );
		Vector2 foyerCenter = GetZoneFlameFoyerOffset( radius, foyer );
		Vector3 radialOffset = SampleSphereDirection() * SampleRange( 0f, MathF.Min( columnRadiusUnits, radius * 0.12f ) );
		float z = 5f * ZoneFlameColumnScale + radialOffset.z + SampleRange( 0f, 32f * InchesPerCm * ZoneFlameColumnScale );
		Vector3 spawnPos = center + new Vector3( foyerCenter.x + radialOffset.x, foyerCenter.y + radialOffset.y, z );
		float riseLimit = low ? Blend( riseMin, riseMax, (320f - 205f) / (545f - 205f) ) : riseMax;
		float lifeLimit = low ? Blend( lifeMin, lifeMax, (0.39f - 0.25f) / (0.51f - 0.25f) ) : lifeMax;
		float life = SampleRange( lifeMin, lifeLimit );
		Particle p = _flameParticlePool.Emit( spawnPos, (float)_rng.NextDouble() );
		float width = SampleRange( widthMin, widthMax );
		float height = SampleRange( widthMin * (70f / 45f), widthMax * ((low ? 112f : 148f) / 88f) );
		p.Velocity = radialOffset * (float)_rng.NextDouble() + Vector3.Up * SampleRange( riseMin, riseLimit );
		p.DeathTime = p.BornTime + life;
		p.Size = new Vector3( width, height, life );
		p.Angles = new Angles( 0f, 0f, SampleRange( -36f, 36f ) );
		p.HitPos = new Vector3( life, 2f, (float)_rng.NextDouble() ); // y = 2 => zone flame
		p.HitTime = 0f;
		p.Alpha = 0f;
		return true;
	}

	private static Vector2 GetZoneFlameFoyerOffset( float radius, int foyer ) =>
		foyer == ZoneFoyerCount ? Vector2.Zero : GetZoneFoyerOffset( radius, foyer );

	/// <summary>
	/// Rising glowing embers for ground fire zones. Reuses VfxPool_Core.
	/// </summary>
	public int EmitGroundZoneEmbers( Vector3 center, float radius, int requestedCount )
	{
		if ( Application.IsHeadless || requestedCount <= 0 || !_coreParticlePool.IsValid() )
			return 0;

		SpellVfxDistanceTier tier = EvaluateCulling( center, radius + 32f, out _ );
		int count = ComputeCulledParticleCount( tier, requestedCount, allowSmoke: false, allowFarFlash: false, isSmoke: false );
		if ( count <= 0 )
			return 0;

		int emitted = 0;
		for ( int i = 0; i < count; i++ )
		{
			if ( _coreParticlePool.ParticleCount >= MaxAdditiveParticles )
				break;

			Vector2 disc = SampleDiscOffset( radius, 0.50f );
			Vector3 spawnPos = center + new Vector3( disc.x, disc.y, 2f + (float)_rng.NextDouble() * 6f );

			Particle p = _coreParticlePool.Emit( spawnPos, (float)_rng.NextDouble() );
			if ( p is not null )
			{
				float upSpeed = 45f + (float)_rng.NextDouble() * 50f;
				float driftX = ((float)_rng.NextDouble() - 0.5f) * 28f;
				float driftY = ((float)_rng.NextDouble() - 0.5f) * 28f;
				float life = 0.65f + (float)_rng.NextDouble() * 0.60f;
				float drag = 0.8f + (float)_rng.NextDouble() * 0.6f;
				// Compact ember cells 0..5 only (inspired by Shura fire-slash-trail-loop Ember1/2).
				float cellIndex = _rng.Next( 0, 6 );
				float baseSize = 0.28f + (float)_rng.NextDouble() * 0.37f;
				float baseIntensity = 1.10f + (float)_rng.NextDouble() * 0.55f;
				float twinkleFreq = 8f + (float)_rng.NextDouble() * 12f;
				float twinklePhase = (float)_rng.NextDouble() * MathF.Tau;

				p.Velocity = new Vector3( driftX, driftY, upSpeed );
				p.DeathTime = p.BornTime + life;
				p.Size = new Vector3( baseSize, baseSize, life );
				p.Angles = new Angles( 0f, 0f, (float)_rng.NextDouble() * 360f );
				p.StartPosition = center;
				p.HitPos = new Vector3( life, drag, cellIndex );
				p.HitNormal = new Vector3( twinkleFreq, twinklePhase, 140f ); // z = curlStrength (u/s^2)
				p.HitTime = 0f;
				p.Color = new Color( baseSize, baseIntensity, 0f, 0f );
				p.Alpha = 0f;
			}
			emitted++;
		}

		return emitted;
	}

	/// <summary>
	/// Upward sparks for ground fire zones. Reuses VfxPool_Sparks.
	/// </summary>
	public int EmitGroundZoneSparks( Vector3 center, float radius, int requestedCount )
	{
		if ( Application.IsHeadless || requestedCount <= 0 || !_sparkParticlePool.IsValid() )
			return 0;

		SpellVfxDistanceTier tier = EvaluateCulling( center, radius + 32f, out _ );
		int count = ComputeCulledParticleCount( tier, requestedCount, allowSmoke: false, allowFarFlash: false, isSmoke: false );
		if ( count <= 0 )
			return 0;

		const float scale = 0.55f;
		Vector3 curlSeedOffset = new Vector3( 0.65f, 0.125f, 0.37f ) * ((float)_rng.NextDouble() * 4096f);
		float burstStartTime = Time.Now;

		int emitted = 0;
		for ( int i = 0; i < count; i++ )
		{
			Vector2 disc = SampleDiscOffset( radius, 0.50f );
			Vector3 spawnPos = center + new Vector3( disc.x, disc.y, 4f + (float)_rng.NextDouble() * 6f );
			Vector3 dir = new Vector3( ((float)_rng.NextDouble() - 0.5f) * 0.65f, ((float)_rng.NextDouble() - 0.5f) * 0.65f, 1f ).Normal;
			float speed = 90f + (float)_rng.NextDouble() * 80f;
			float life = 0.45f + (float)_rng.NextDouble() * 0.40f;
			float drag01 = (float)_rng.NextDouble();
			float baseSize = 0.42f + (float)_rng.NextDouble() * 0.32f;

			if ( UseGpuParticles )
			{
				EnqueueGpuSpark( new GpuSparkParticle
				{
					PositionAndAge = new Vector4( spawnPos.x, spawnPos.y, spawnPos.z, 0f ),
					VelocityAndLife = new Vector4( dir.x * speed, dir.y * speed, dir.z * speed, life ),
					OriginAndSeed = new Vector4( spawnPos.x, spawnPos.y, spawnPos.z, (float)_rng.NextDouble() ),
					CurlAndScale = new Vector4( curlSeedOffset.x, curlSeedOffset.y, curlSeedOffset.z, scale ),
					SizeAndAlpha = new Vector4( baseSize, baseSize * SparkLengthLut[0] * 0.45f, 0f, 1f ),
					Params = new Vector4( 2.0f + drag01, baseSize, burstStartTime, 160f ),
					Extra = new Vector4( SparkModeZone, 180f, 0f, 0f )
				} );
				emitted++;
				continue;
			}

			if ( _sparkParticlePool.ParticleCount >= MaxAdditiveParticles )
				break;

			Particle p = _sparkParticlePool.Emit( spawnPos, (float)_rng.NextDouble() );
			if ( p is not null )
			{
				p.Velocity = dir * speed;
				p.StartPosition = spawnPos;
				p.HitPos = curlSeedOffset;
				p.HitNormal = new Vector3( scale, burstStartTime, 1f ); // z=1 => gentle ground zone spark mode
				p.HitTime = 0f;
				p.Color = new Color( life, drag01, baseSize, 0f );
				ApplyImpactSparkStep( p, 0f );
			}
			emitted++;
		}

		return emitted;
	}

	/// <summary>
	/// The wall reference has no smoke. Here the same anchors release wisps near the flame tips.
	/// </summary>
	public int EmitGroundZoneSmoke( Vector3 center, float radius, int requestedCount, SpellVfxLayerDef layer = null, int foyerCursor = 0 )
	{
		if ( Application.IsHeadless || requestedCount <= 0 || !_smokeParticlePool.IsValid() )
			return 0;

		SpellVfxDistanceTier tier = EvaluateCulling( center, radius + 32f, out _ );
		int count = ComputeCulledParticleCount( tier, requestedCount, allowSmoke: true, allowFarFlash: false, isSmoke: true );
		if ( count <= 0 )
			return 0;

		float lifeMin = layer?.LifetimeMax > 0f ? layer.LifetimeMin : 0.95f;
		float lifeMax = layer?.LifetimeMax > 0f ? layer.LifetimeMax : 1.60f;
		float sizeMin = layer?.SizeMax > 0f ? layer.SizeMin : 24f;
		float sizeMax = layer?.SizeMax > 0f ? layer.SizeMax : 48f;
		float riseMin = layer?.SpeedMax > 0f ? layer.SpeedMin : 52f;
		float riseMax = layer?.SpeedMax > 0f ? layer.SpeedMax : 84f;
		float drag = layer?.DragMax > 0f ? layer.DragMax : 0.85f;
		float lift = layer?.BuoyancyUp ?? 30f;
		int emitted = 0;
		for ( int i = 0; i < count; i++ )
		{
			if ( _smokeParticlePool.ParticleCount >= MaxSmokeParticles )
				break;

			int foyer = ((foyerCursor + i) * 5) % ZoneFlameFoyerCount;
			Vector2 foyerCenter = GetZoneFlameFoyerOffset( radius, foyer );
			bool low = IsLowFlameFoyer( foyer );
			Vector2 jitter = SampleDiscOffset( MathF.Min( 5f, radius * 0.10f ) );
			float tipHeight = low ? SampleRange( 21f, 32f ) : SampleRange( 31f, 46f );
			Vector3 spawnPos = center + new Vector3( foyerCenter.x + jitter.x, foyerCenter.y + jitter.y, tipHeight );
			Particle p = _smokeParticlePool.Emit( spawnPos, (float)_rng.NextDouble() );
			if ( p is not null )
			{
				float upSpeed = SampleRange( riseMin, riseMax );
				float life = SampleRange( lifeMin, lifeMax );
				float maxSize = SampleRange( sizeMin, sizeMax );
				float baseAlpha = SampleRange( 0.50f, 0.66f );

				p.Velocity = new Vector3( jitter.x * 2f, jitter.y * 2f, upSpeed );
				p.DeathTime = p.BornTime + life;
				p.Size = Vector3.One * (maxSize * 0.38f);
				p.Angles = new Angles( 0f, 0f, SampleRange( -22f, 22f ) );
				p.HitPos = new Vector3( life, maxSize, baseAlpha );
				p.HitNormal = new Vector3( (float)_rng.NextDouble(), drag, lift );
				p.HitTime = 2f; // ground zone smoke
				p.LastHitTime = 0f;
				p.Color = new Color( 0.30f, 0.28f, 0.26f, 1f );
				p.Alpha = 0f;
			}
			emitted++;
		}

		return emitted;
	}

	public int AcquireMesh(
		Model model,
		Material material,
		Vector3 position,
		Rotation rotation,
		Vector3 startScale,
		Vector3 endScale,
		float duration,
		Color tint,
		bool driveErosionViaTintAlpha = true,
		SkinnedModelRenderer anchorRenderer = null,
		int anchorBoneIndex = -1,
		Transform localOffset = default )
	{
		if ( Application.IsHeadless || !_poolsInitialized || model is null || material is null )
			return -1;

		int slotIndex = -1;
		for ( int i = 0; i < MaxPooledMeshes; i++ )
		{
			if ( !_meshPool[i].Active )
			{
				slotIndex = i;
				break;
			}
		}

		if ( slotIndex < 0 )
			return -1;

		ref MeshSlot slot = ref _meshPool[slotIndex];
		slot.Active = true;
		slot.Age = 0f;
		slot.Duration = Math.Max( 0.01f, duration );
		slot.BaseScale = startScale;
		slot.EndScale = endScale;
		slot.BaseTint = tint;
		slot.DriveErosionViaTintAlpha = driveErosionViaTintAlpha;
		slot.AnchorRenderer = anchorRenderer;
		slot.AnchorBoneIndex = anchorBoneIndex;
		slot.LocalOffset = localOffset;
		slot.Velocity = Vector3.Zero;
		slot.IsProjectile = false;
		slot.IsTrailMesh = false;
		slot.UsingLod1 = false;

		slot.Object.WorldPosition = position;
		slot.Object.WorldRotation = rotation;
		slot.Object.LocalScale = startScale;
		slot.Object.Enabled = true;

		slot.Renderer.Model = model;
		slot.Renderer.MaterialOverride = material;
		slot.Renderer.RenderType = ModelRenderer.ShadowRenderType.Off;
		slot.Renderer.Tint = tint;
		slot.Renderer.Enabled = true;

		return slotIndex;
	}

	public int AcquirePointLight( Vector3 position, Color color, float radius, float intensity, float duration )
	{
		if ( Application.IsHeadless || !_poolsInitialized )
			return -1;

		SpellVfxDistanceTier tier = EvaluateCulling( position, radius, out _ );
		if ( tier != SpellVfxDistanceTier.NearFull )
			return -1;

		float clampedDuration = Math.Clamp( duration, 0.01f, MaxPointLightDuration );
		int targetIndex = -1;
		for ( int i = 0; i < MaxPointLights; i++ )
		{
			if ( !_lightPool[i].Active )
			{
				targetIndex = i;
				break;
			}
		}

		// Evict the light farthest from the active camera immediately when all 16 are in use.
		if ( targetIndex < 0 )
		{
			CameraComponent camera = Scene?.Camera;
			Vector3 camPos = camera.IsValid() ? camera.WorldPosition : position;
			float farthestDistSq = -1f;
			for ( int i = 0; i < MaxPointLights; i++ )
			{
				float distSq = (_lightPool[i].Position - camPos).LengthSquared;
				if ( distSq > farthestDistSq )
				{
					farthestDistSq = distSq;
					targetIndex = i;
				}
			}
		}

		if ( targetIndex < 0 )
			return -1;

		ref LightSlot slot = ref _lightPool[targetIndex];
		slot.Active = true;
		slot.Age = 0f;
		slot.Duration = clampedDuration;
		slot.BaseIntensity = Math.Max( 0f, intensity );
		slot.Position = position;

		slot.Object.WorldPosition = position;
		slot.Object.Enabled = true;
		slot.Light.Shadows = false;
		slot.Light.LightColor = color;
		slot.Light.Radius = Math.Max( 1f, radius );
		slot.Light.Intensity = slot.BaseIntensity;
		slot.Light.Enabled = true;

		return targetIndex;
	}

	public int AcquireDecal( Vector3 position, Rotation rotation, Vector3 size, Color tint, float duration, bool useFireZoneDecal = false, float fadeIn = 0f, float fadeOut = 0.5f, float emissionEnergy = 3.2f )
	{
		if ( Application.IsHeadless || !_poolsInitialized )
			return -1;

		SpellVfxDistanceTier tier = EvaluateCulling( position, size.Length * 0.5f, out _ );
		if ( tier != SpellVfxDistanceTier.NearFull )
			return -1;

		int targetIndex = _decalCursor;
		_decalCursor = (_decalCursor + 1) % MaxDecals;

		ref DecalSlot slot = ref _decalPool[targetIndex];
		slot.Active = true;
		slot.Age = 0f;
		slot.Duration = Math.Max( 0.05f, duration );
		slot.BaseTint = tint;
		slot.FadeIn = MathF.Max( 0f, fadeIn );
		slot.FadeOut = MathF.Max( 0f, fadeOut );
		slot.UsesFireZoneDef = useFireZoneDecal && slot.Definition is not null;
		slot.BaseEmissionEnergy = emissionEnergy;

		slot.Object.WorldPosition = position;
		slot.Object.WorldRotation = rotation;
		slot.Object.Enabled = true;

		slot.Decal.Transient = false;
		slot.Decal.Scale = 1f;
		slot.Decal.Size = new Vector2( size.x, size.y );
		slot.Decal.Depth = Math.Max( 8f, size.z );
		Color initialTint = tint;
		if ( slot.FadeIn > 0.001f ) initialTint.a = 0f;
		slot.Decal.ColorTint = initialTint;
		if ( slot.UsesFireZoneDef )
		{
			slot.Decal.Decals = slot.DefinitionList;
			slot.Definition.EmissionEnergy = slot.FadeIn > 0.001f ? 0f : emissionEnergy;
		}
		slot.Decal.Enabled = true;

		return targetIndex;
	}

	public void SubmitInstancedBatch( Model model, Material material, ReadOnlySpan<Transform> transforms )
	{
		if ( Application.IsHeadless || model is null || material is null || transforms.Length == 0 )
			return;

		int count = Math.Min( transforms.Length, MaxInstancedTransforms );
		for ( int i = 0; i < count; i++ )
		{
			_instancedTransforms[i] = transforms[i];
		}

		_instancedModel = model;
		_instancedMaterial = material;
		_instancedCount = count;
	}

	/// <summary>
	/// Charter §2 PSO Warmup: renders 1 active instance of every fixed shader/material
	/// directly through the main gameplay camera behind the opaque Razor loading screen.
	/// </summary>
	public void BeginPsoWarmup( int frames = 3 )
	{
		if ( Application.IsHeadless || !_poolsInitialized )
			return;

		CameraComponent camera = Scene?.Camera;
		if ( !camera.IsValid() )
			return;

		Manifest.Preload();
		PreloadElementalMaterials();
		_warmupFramesRemaining = Math.Max( 1, frames );

		Vector3 anchor = camera.WorldPosition + camera.WorldRotation.Forward * 120f;
		SpellVfxMeshLibrary.EnsureInitialized();
		Model warmupModel = WarmupMeshModel ?? SpellVfxMeshLibrary.FireballHeadLod0 ?? Model.Cube;
		float warmupDuration = Math.Max( 0.1f, _warmupFramesRemaining * 0.05f + 0.1f );

		for ( int e = 0; e < SpellVfxManifest.ElementCount; e++ )
		{
			Material elementMat = Manifest.GetElementMaterial( (SpellElementId)e );
			if ( elementMat is not null && warmupModel is not null )
			{
				Vector3 offset = camera.WorldRotation.Right * ((e - 2) * 14f);
				AcquireMesh( warmupModel, elementMat, anchor + offset, Rotation.Identity, Vector3.One * 0.12f, Vector3.One * 0.12f, warmupDuration, Color.White, false );
			}
		}

		if ( Manifest.FireTrailMaterial is not null && SpellVfxMeshLibrary.FireballTrailLod0 is not null )
		{
			AcquireMesh( SpellVfxMeshLibrary.FireballTrailLod0, Manifest.FireTrailMaterial, anchor + camera.WorldRotation.Up * 12f, Rotation.Identity, Vector3.One * 0.12f, Vector3.One * 0.12f, warmupDuration, Color.White, false );
		}

		if ( _waterVolumeMaterial is not null && warmupModel is not null )
		{
			AcquireMesh( warmupModel, _waterVolumeMaterial, anchor - camera.WorldRotation.Up * 8f,
				Rotation.Identity, Vector3.One * 0.12f, Vector3.One * 0.12f, warmupDuration, Color.White, false );
		}

		if ( _waterPuddleModel is not null && _waterPuddleMaterial is not null )
		{
			Vector3 scale = Vector3.One * 2f;
			AcquireMesh( _waterPuddleModel, _waterPuddleMaterial, anchor - camera.WorldRotation.Up * 12f,
				Rotation.LookAt( camera.WorldRotation.Up, -camera.WorldRotation.Forward ), scale, scale, warmupDuration, Color.White, false );
		}

		if ( _waterAuraBodyModel is not null && _waterAuraMaterial is not null )
		{
			Vector3 scale = Vector3.One * 3f;
			AcquireMesh( _waterAuraBodyModel, _waterAuraMaterial, anchor - camera.WorldRotation.Up * 16f,
				Rotation.Identity, scale, scale, warmupDuration, Color.White, false );
		}

		if ( _arcaneBodyModel is not null && _arcanePearlMaterial is not null )
		{
			Vector3 scale = new( 5f, 5f, 14f );
			AcquireMesh( _arcaneBodyModel, _arcanePearlMaterial, anchor - camera.WorldRotation.Up * 22f,
				Rotation.Identity, scale, scale, warmupDuration, Color.White, false );
		}

		if ( _corruptionBodyModel is not null && _corruptionShellMaterial is not null )
		{
			Vector3 scale = new( 5f, 5f, 14f );
			AcquireMesh( _corruptionBodyModel, _corruptionShellMaterial, anchor - camera.WorldRotation.Up * 26f,
				Rotation.Identity, scale, scale, warmupDuration, Color.White, false );
		}

		if ( _lightningSwordModel is not null && _lightningSwordMaterial is not null )
		{
			Vector3 scale = Vector3.One * (4f / MathF.Max( 1f, _lightningSwordModel.Bounds.Size.Length ));
			AcquireMesh( _lightningSwordModel, _lightningSwordMaterial, anchor + camera.WorldRotation.Up * 12f,
				Rotation.Identity, scale, scale, warmupDuration, Color.White, false );
		}

		if ( _opaqueParticlePool.IsValid() ) _opaqueParticlePool.Emit( anchor, 0f );
		if ( _coreParticlePool.IsValid() ) EmitExplosionCore( anchor, 1, includeFlash: true );
		if ( _flameParticlePool.IsValid() )
		{
			EmitImpactFlames( anchor, 1 );
			EmitZoneFoyerFlame( anchor, 0f, ZoneFoyerCount, null );
		}
		if ( _sparkParticlePool.IsValid() ) EmitImpactSparks( anchor, Vector3.Up, 1, allowFarFlash: true );
		if ( _smokeParticlePool.IsValid() ) EmitFlightSmoke( anchor, Vector3.Forward, 1 );
		RequestGpuSparkWarmup( anchor, warmupDuration );

		if ( _beamPool.IsValid() )
		{
			_beamPool.GameObject.WorldPosition = anchor - camera.WorldRotation.Right * 8f;
			_beamPool.TargetPosition = anchor + camera.WorldRotation.Right * 8f;
			_beamPool.Looped = false;
			_beamPool.GameObject.Enabled = true;
			_beamPool.Enabled = true;
		}

		AcquireDecal( anchor - Vector3.Up * 8f, Rotation.LookAt( Vector3.Down, Vector3.Forward ), Vector3.One * 16f, Color.White, warmupDuration );
		AcquireDecal( anchor - Vector3.Up * 8f, Rotation.LookAt( Vector3.Down, Vector3.Forward ), Vector3.One * 16f, Color.White, warmupDuration, useFireZoneDecal: true );
	}

	public void TriggerAntiAliasingReWarmup()
	{
		if ( Application.IsHeadless ) return;
		BeginPsoWarmup( 1 );
	}

	private Vector3 SampleSphereDirection()
	{
		float z = (float)_rng.NextDouble() * 2f - 1f;
		float yaw = (float)_rng.NextDouble() * MathF.Tau;
		float r = MathF.Sqrt( MathF.Max( 0f, 1f - z * z ) );
		return new Vector3( MathF.Cos( yaw ) * r, MathF.Sin( yaw ) * r, z );
	}

	private int ComputeCulledParticleCount( SpellVfxDistanceTier tier, int requested, bool allowSmoke, bool allowFarFlash, bool isSmoke )
	{
		if ( tier == SpellVfxDistanceTier.Culled )
			return 0;

		if ( isSmoke && (!allowSmoke || tier != SpellVfxDistanceTier.NearFull) )
			return 0;

		float density = _scalability.GlobalParticleDensity;
		if ( tier == SpellVfxDistanceTier.NearFull )
			return Math.Max( 1, (int)MathF.Round( requested * density ) );

		if ( tier == SpellVfxDistanceTier.MidReduced )
			return Math.Max( 0, (int)MathF.Round( requested * MidDistanceParticleScale * density ) );

		return allowFarFlash ? 1 : 0;
	}

	private void SyncScalabilityFromProperties()
	{
		_scalability.PersistentAvatarVfxCap = PersistentAvatarVfxCap;
		_scalability.GlobalParticleDensity = GlobalParticleDensity;
		_scalability.NearDistanceUnits = NearDistanceMeters * SpellVfxScalabilityOptions.InchesPerMeter;
		_scalability.MidDistanceUnits = MidDistanceMeters * SpellVfxScalabilityOptions.InchesPerMeter;
		_scalability.Clamp();
	}

	private void InitializePools()
	{
		if ( _poolsInitialized )
			return;

		_poolRoot = new GameObject( GameObject, false, "SpellVfxPools" );
		_poolRoot.Enabled = true;

		for ( int i = 0; i < MaxPooledMeshes; i++ )
		{
			var go = new GameObject( _poolRoot, false, $"VfxMesh_{i}" );
			var renderer = go.Components.Create<ModelRenderer>();
			renderer.RenderType = ModelRenderer.ShadowRenderType.Off;
			renderer.Enabled = false;
			go.Enabled = false;
			_meshPool[i] = new MeshSlot { Object = go, Renderer = renderer };
		}

		// 1) Opaque 3D debris pool (kept for stress-test & future elements, 4 Charter locks enforced).
		(_opaqueParticlePool, _opaqueModelRenderer) = CreateLockedOpaqueModelPool(
			"VfxPool_Opaque", MaxOpaqueParticles, SpellVfxMeshLibrary.DebrisFlake );

		// 2) ExplosionCore pool (8-vertex octagons via shared master_spell_vfx_fire_sprite.shader).
		_coreParticlePool = CreateCustomSimPool( "VfxPool_Core", MaxAdditiveParticles, RangeFloat( 0.24f, 1.15f ), ApplyCoreStep );
		_coreMaterial = Manifest.FireCoreMaterial;

		// 3) ImpactSpark pool (fixed master_spell_vfx_spark.shader, 1 draw call, zero alloc).
		_sparkParticlePool = CreateCustomSimPool( "VfxPool_Sparks", MaxAdditiveParticles, RangeFloat( 0.50f, 1.00f ), ApplyImpactSparkStep );
		_sparkMaterial = Manifest.FireSparkMaterial;

		// 4) DustFire / Flame pool (8-vertex octagons via shared master_spell_vfx_fire_sprite.shader).
		_flameParticlePool = CreateCustomSimPool( "VfxPool_Flames", MaxFlameParticles, RangeFloat( 0.15f, 0.60f ), ApplyFlameStep );
		_flameMaterial = Manifest.FireFlameMaterial;
		_zoneFlameMaterial = Manifest.FireZoneFlameMaterial;

		// 5) Smoke pool (8-vertex octagons via shared master_spell_vfx_fire_sprite.shader, alpha-blend mode, zero extra PSO).
		_smokeParticlePool = CreateCustomSimPool( "VfxPool_Smoke", MaxSmokeParticles, RangeFloat( 0.50f, 4.20f ), ApplySmokeStep );
		_smokeMaterial = Manifest.FireSmokeMaterial;

		// Single unified renderer enforcing exact Shura draw order: Smoke -> DustFire -> Core -> ImpactSpark.
		_translucentRenderer = CreateCustomRenderer( _ => DrawTranslucentPools() );

		// 16 PointLights (Shadows = false locked).
		for ( int i = 0; i < MaxPointLights; i++ )
		{
			var go = new GameObject( _poolRoot, false, $"VfxLight_{i}" );
			var light = go.Components.Create<PointLight>();
			light.Shadows = false;
			light.Enabled = false;
			go.Enabled = false;
			_lightPool[i] = new LightSlot { Object = go, Light = light };
		}

		// 32 Decals in a fixed ring-buffer (shared across spells), each with a preallocated DecalDefinition (zero combat alloc).
		for ( int i = 0; i < MaxDecals; i++ )
		{
			var go = new GameObject( _poolRoot, false, $"VfxDecal_{i}" );
			var decal = go.Components.Create<Decal>();
			decal.Transient = false;
			decal.AttenuationAngle = 0.6f;
			decal.Scale = 1f;
			decal.Enabled = false;
			go.Enabled = false;

			DecalDefinition def = null;
			List<DecalDefinition> defList = null;
			if ( Manifest.FireZoneAshTexture is not null )
			{
				def = new DecalDefinition
				{
					Width = 1f,
					Height = 1f,
					ColorTexture = Manifest.FireZoneAshTexture,
					EmissiveTexture = Manifest.FireZoneEmbersTexture,
					EmissionEnergy = 3.2f,
					Tint = Color.White
				};
				defList = new List<DecalDefinition>( 1 ) { def };
			}

			_decalPool[i] = new DecalSlot
			{
				Object = go,
				Decal = decal,
				Definition = def,
				DefinitionList = defList
			};
		}

		var beamGo = new GameObject( _poolRoot, false, "VfxPool_Beam" );
		_beamPool = beamGo.Components.Create<BeamEffect>();
		_beamPool.Looped = false;
		_beamPool.MaxBeams = 16;
		_beamPool.Enabled = false;
		beamGo.Enabled = false;

		_decalCursor = 0;
		_poolsInitialized = true;
		SetManualSimulation( ManualSimulation );
	}

	private ParticleEffect CreateCustomSimPool( string name, int maxParticles, ParticleFloat lifetime, Action<Particle, float> onStep )
	{
		var go = new GameObject( _poolRoot, true, name );
		var effect = go.Components.Create<ParticleEffect>();
		effect.MaxParticles = maxParticles;
		effect.Lifetime = lifetime;
		effect.ApplyShape = false;
		effect.ApplyColor = false;
		effect.ApplyAlpha = false;
		effect.ApplyRotation = false;
		effect.Damping = 0f;
		effect.Force = false;
		effect.OnStep = onStep;
		effect.Collision = false;
		effect.FollowerPrefab = null;
		effect.CollisionPrefab = null;
		return effect;
	}

	private SceneCustomObject CreateCustomRenderer( Action<SceneObject> renderAction )
	{
		var obj = new SceneCustomObject( Scene.SceneWorld );
		obj.Position = WorldPosition;
		obj.LocalBounds = new BBox( -Vector3.One * 2048f, Vector3.One * 2048f );
		obj.Flags.IsOpaque = false;
		obj.Flags.IsTranslucent = true;
		obj.Flags.CastShadows = false;
		obj.RenderOverride = renderAction;
		return obj;
	}

	private (ParticleEffect, ParticleModelRenderer) CreateLockedOpaqueModelPool( string name, int maxParticles, Model flakeModel )
	{
		var go = new GameObject( _poolRoot, true, name );
		var effect = go.Components.Create<ParticleEffect>();
		effect.MaxParticles = maxParticles;
		effect.Lifetime = RangeFloat( 0.8f, 1.5f );
		effect.Damping = 3.5f;
		effect.Collision = false;
		effect.FollowerPrefab = null;
		effect.CollisionPrefab = null;

		var renderer = go.Components.Create<ParticleModelRenderer>();
		renderer.CastShadows = false;
		renderer.Choices = flakeModel is not null
			? new System.Collections.Generic.List<ParticleModelRenderer.ModelEntry> { flakeModel }
			: new System.Collections.Generic.List<ParticleModelRenderer.ModelEntry>();
		Material fireMat = Manifest.GetElementMaterial( SpellElementId.Fire );
		if ( fireMat is not null )
		{
			renderer.MaterialOverride = fireMat;
		}
		return (effect, renderer);
	}

	private static ParticleFloat RangeFloat( float min, float max ) => new()
	{
		Type = ParticleFloat.ValueType.Range,
		Evaluation = ParticleFloat.EvaluationType.Seed,
		ConstantA = min,
		ConstantB = max
	};

	private static float SampleLut( float[] lut, float t )
	{
		float scaled = Math.Clamp( t, 0f, 1f ) * (lut.Length - 1);
		int i0 = (int)scaled;
		int i1 = Math.Min( i0 + 1, lut.Length - 1 );
		return lut[i0] + (lut[i1] - lut[i0]) * (scaled - i0);
	}

	private static void ApplyImpactSparkStep( Particle p, float dt )
	{
		if ( p.Sequence == FireDashSequence )
		{
			ApplyMovingFireParticleStep( p, spark: true );
			return;
		}

		if ( p.Sequence == FireHitSequence )
		{
			ApplyFireHitSparkStep( p );
			return;
		}

		if ( IsAuraParticle( p ) )
		{
			ApplyAuraParticleStep( p, spark: true );
			return;
		}

		float life = MathF.Max( 0.01f, p.Color.r > 0.01f ? p.Color.r : 0.75f );
		if ( RetireExpiredParticle( p, life ) ) return;
		float drag01 = Math.Clamp( p.Color.g, 0f, 1f );
		float baseSize = p.Color.b > 0.05f ? p.Color.b : 0.48f;
		float prevAge = p.HitTime;

		p.DeathTime = p.BornTime + life;
		float age = Math.Clamp( p.Age / life, 0f, 1f );

		float step = p.Age - prevAge;
		p.HitTime = p.Age;

		bool isZoneSpark = p.HitNormal.z > 0.5f;
		if ( step > 0f )
		{
			// Shura ky-hit-fire-shura override: drag [2, 3] s^-1, per-burst origin/seed/scale.
			float drag = 2.0f + drag01 * 1.0f;
			float scale = p.HitNormal.x > 0.01f ? p.HitNormal.x : 1f;
			float burstStartTime = p.HitNormal.y;
			Vector3 burstOrigin = p.StartPosition;
			Vector3 curlOffset = p.HitPos;
			float unitScale = InchesPerCm * scale;

			Vector3 localPosCm = (p.Position - burstOrigin) / unitScale;
			localPosCm.y = -localPosCm.y;
			Vector3 curl = SpellVfxCurlField.Sample( localPosCm, curlOffset, 22f, Vector3.Forward, burstStartTime + p.Age );
			curl.y = -curl.y;
			Vector3 accel = isZoneSpark
				? (Vector3.Down * 160f + curl * 180f)
				: (Vector3.Down * 980f + curl * 2555f) * unitScale;
			p.Velocity = (p.Velocity + accel * step) / (1f + drag * step);

			if ( isZoneSpark && p.Position.z < 1f )
			{
				p.Position = new Vector3( p.Position.x, p.Position.y, 1f );
				if ( p.Velocity.z < 0f )
				{
					p.Velocity = new Vector3( p.Velocity.x, p.Velocity.y, -p.Velocity.z * 0.3f );
				}
			}
		}

		float widthFactor = 1.0f - 0.5f * age;
		float lengthFactor = SampleLut( SparkLengthLut, age ) * (isZoneSpark ? 0.45f : 1.0f);
		p.Size = new Vector3( baseSize * widthFactor, baseSize * lengthFactor, baseSize );
		p.Alpha = SampleLut( SparkOpacityLut, age ) * 3.2f;
	}

	private static void ApplyCoreStep( Particle p, float dt )
	{
		if ( IsFireWakeEmber( p ) )
		{
			ApplyMovingFireParticleStep( p, spark: false );
			return;
		}
		if ( p.Sequence == FireTrailSequence )
		{
			ApplyFireTrailParticleStep( p, isFlame: false );
			return;
		}

		if ( p.Sequence == FireHitSequence )
		{
			ApplyFireHitFlashStep( p );
			return;
		}

		if ( IsAuraParticle( p ) )
		{
			ApplyAuraParticleStep( p, spark: false );
			return;
		}

		// Zero-alloc per-particle state:
		// StartPosition = center, HitPos = (life, drag, cellIndex), HitNormal = (twinkleFreq, twinklePhase, curlStrength),
		// HitTime = prevAge, Color = (baseSize, baseIntensity, 0, 0).
		float life = MathF.Max( 0.01f, p.HitPos.x > 0.02f ? p.HitPos.x : 0.75f );
		if ( RetireExpiredParticle( p, life ) ) return;
		float drag = p.HitPos.y > 0f ? p.HitPos.y : 2.6f;
		float twinkleFreq = p.HitNormal.x > 0f ? p.HitNormal.x : 14f;
		float twinklePhase = p.HitNormal.y;
		float curlStrength = p.HitNormal.z > 1f ? p.HitNormal.z : 120f;
		float prevAge = p.HitTime;

		p.DeathTime = p.BornTime + life;
		float age = Math.Clamp( p.Age / life, 0f, 1f );
		float step = p.Age - prevAge;
		p.HitTime = p.Age;

		if ( step > 0f )
		{
			Vector3 localPosCm = (p.Position - p.StartPosition) / InchesPerCm;
			Vector3 curlOffset = new( p.HitNormal.y * 137f, p.HitNormal.x * 53f, p.HitPos.z * 91f );
			Vector3 curl = SpellVfxCurlField.Sample( localPosCm, curlOffset, 48.16f, Vector3.One, p.BornTime + p.Age );
			p.Velocity += (curl * curlStrength + Vector3.Up * 24f) * step;
			p.Velocity *= MathF.Exp( -drag * step );
		}

		float fadeIn = age < 0.05f ? (age / 0.05f) : 1f;
		float fadeOut = age < 0.65f ? 1f : Math.Clamp( (1f - age) / 0.35f, 0f, 1f );
		float twinkle = 0.78f + 0.22f * MathF.Sin( p.Age * twinkleFreq + twinklePhase );
		p.Alpha = Math.Clamp( fadeIn * fadeOut * twinkle, 0f, 1f );
	}

	private static void ApplyFlameStep( Particle p, float dt )
	{
		if ( p.Sequence == FireHitSequence )
		{
			ApplyFireHitFlameStep( p );
			return;
		}
		if ( p.Sequence == FireTrailSequence )
		{
			ApplyFireTrailParticleStep( p, isFlame: true );
			return;
		}

		// HitPos = (life, type, phase), HitNormal = (max distance, drag, lift), HitTime = previous age.
		float life = MathF.Max( 0.01f, p.HitPos.x > 0.02f ? p.HitPos.x : 0.45f );
		int flameType = (int)MathF.Round( p.HitPos.y ); // 0 = flight, 1 = explosion, 2 = ground zone
		bool isExplosion = flameType == 1;
		bool isZone = flameType == 2;
		float prevAge = p.HitTime;

		// The native pool evaluates its own randomized lifetime using Age. Zone flames use the
		// authored lifetime on their own clock so short native samples can't cut off their tails.
		float elapsed = isZone ? prevAge + p.Age : p.Age;
		if ( isZone ) p.Age = 0f;
		if ( RetireExpiredParticle( p, life, elapsed ) ) return;

		p.DeathTime = p.BornTime + life;
		float age = Math.Clamp( elapsed / life, 0f, 1f );
		float step = elapsed - prevAge;
		p.HitTime = elapsed;

		if ( isExplosion && step > 0f )
		{
			ApplyParticleDrag( p, step, p.HitNormal.y, p.HitNormal.z );
		}

		float fade;
		if ( isExplosion )
		{
			fade = age < 0.10f ? Blend( 0.78f, 1f, age / 0.10f ) : (1f - age) / 0.90f;

			// Exact ky-hit-fire-shura monotonic Euclidean DistanceFade (200..260 cm from birth position).
			float dist = (p.Position - p.StartPosition).Length;
			if ( dist > p.HitNormal.x )
				p.HitNormal = new Vector3( dist, p.HitNormal.y, p.HitNormal.z );
			float maxDist = p.HitNormal.x;
			float fadeStart = p.Color.r;
			float fadeEnd = MathF.Max( fadeStart + 0.01f, p.Color.g );
			if ( maxDist >= fadeEnd )
			{
				fade = 0f;
			}
			else if ( maxDist > fadeStart )
			{
				float u = (maxDist - fadeStart) / (fadeEnd - fadeStart);
				fade *= 1f - u * u * (3f - 2f * u);
			}
		}
		else if ( isZone )
		{
			// Piecewise approximation of the crest in fire-wall-column.prefab.
			if ( age < 0.20f ) fade = age * 0.5f;
			else if ( age < 0.30f ) fade = 0.10f + 9f * (age - 0.20f);
			else fade = Math.Clamp( (1.0f - age) / 0.70f, 0f, 1f );
		}
		else
		{
			// Faster flight flame fade-in so sprites appear right at the projectile nose at 850 u/s.
			if ( age < 0.08f ) fade = 0.55f * (age / 0.08f);
			else if ( age < 0.20f ) fade = 0.55f + 0.45f * ((age - 0.08f) / 0.12f);
			else fade = Math.Clamp( (1.0f - age) / 0.80f, 0f, 1f );
		}

		p.Alpha = fade;
	}

	private static void ApplySmokeStep( Particle p, float dt )
	{
		// HitPos = (life, max size, opacity), HitNormal = (phase, drag, lift), HitTime = type.
		// LastHitTime stores the simulated age for impact and zone smoke (collision is disabled).
		float life = MathF.Max( 0.1f, p.HitPos.x > 0.1f ? p.HitPos.x : 1.5f );
		float maxSize = p.HitPos.y > 1f ? p.HitPos.y : 48f;
		float baseAlpha = p.HitPos.z > 0.01f ? p.HitPos.z : 0.65f;
		int smokeType = (int)MathF.Round( p.HitTime ); // 0 = flight, 1 = explosion, 2 = ground zone
		bool isExplosion = smokeType == 1;
		bool isZone = smokeType == 2;
		float elapsed = p.Age;
		if ( isExplosion || isZone )
		{
			// Same lifetime handling as zone flames. The native Age increment supplies the integration step.
			float step = p.Age;
			elapsed = p.LastHitTime + step;
			p.LastHitTime = elapsed;
			p.Age = 0f;
			float drag = isExplosion
				? Blend( p.HitNormal.y, p.Color.r, Math.Clamp( (elapsed - 0.12f) / 0.28f, 0f, 1f ) )
				: p.HitNormal.y;
			ApplyParticleDrag( p, step, drag, p.HitNormal.z );
		}
		if ( RetireExpiredParticle( p, life, elapsed ) ) return;

		p.DeathTime = p.BornTime + life;
		float age = Math.Clamp( elapsed / life, 0f, 1f );

		// Flight smoke starts larger and fades in faster so it wraps the projectile head immediately.
		float sizeMul = isExplosion
			? Blend( 0.46f, 1f, MathF.Sqrt( MathF.Min( 1f, elapsed / 0.48f ) ) )
			: isZone
				? Blend( 0.38f, 1f, age )
				: Blend( 0.65f, 1f, MathF.Min( 1f, age / 0.25f ) );
		float curSize = maxSize * sizeMul;
		p.Size = new Vector3( curSize, curSize, curSize );

		float fadeIn = isExplosion ? 0.055f : isZone ? 0.18f : 0.06f;
		float dissipate = isExplosion ? 0.32f : isZone ? 0.42f : 0.65f;
		float fade = age < fadeIn ? age / fadeIn : MathF.Min( 1f, (1f - age) / (1f - dissipate) );
		p.Alpha = Math.Clamp( fade * baseAlpha, 0f, 0.98f );
	}

	private static void ApplyParticleDrag( Particle p, float dt, float drag, float lift )
	{
		float retention = MathF.Exp( -drag * dt );
		float liftStep = drag > 0.001f ? (1f - retention) / drag : dt;
		p.Velocity = p.Velocity * retention + Vector3.Up * (lift * liftStep);
	}

	private static bool RetireExpiredParticle( Particle p, float life ) => RetireExpiredParticle( p, life, p.Age );

	private static bool RetireExpiredParticle( Particle p, float life, float age )
	{
		// During timeline seeks, simulated Age advances even when the scene clock does not.
		if ( age < life ) return false;
		p.Alpha = 0f;
		p.Kill();
		return true;
	}

	private enum SpritePoolMode
	{
		Flame,
		ZoneFlame,
		Core,
		Smoke
	}

	/// <summary>
	/// Single translucent pass matching Shura AdvancedFireHitRenderGroup draw order:
	/// Smoke (background) -> DustFire -> Core -> ImpactSpark (foreground).
	/// </summary>
	private void DrawTranslucentPools()
	{
		if ( UseGpuParticles )
			return;
		DrawOctagonAtlasPool( _smokeParticlePool, _smokeVertices, _smokeMaterial, SpritePoolMode.Smoke );
		DrawFireAuraHalos();
		DrawFireTrailRibbons();
		DrawFireTrailFlames();
		DrawOctagonAtlasPool( _flameParticlePool, _flameVertices, _flameMaterial, SpritePoolMode.Flame );
		DrawOctagonAtlasPool( _flameParticlePool, _flameVertices, _zoneFlameMaterial, SpritePoolMode.ZoneFlame );
		DrawOctagonAtlasPool( _coreParticlePool, _coreVertices, _coreMaterial, SpritePoolMode.Core );
		DrawSparks();
		DrawElementalVfx();
	}

	/// <summary>
	/// Draws flipbook sprites as tight 8-vertex octagons (6 triangles = 18 vertices/particle)
	/// to eliminate empty corner fill-rate (Charter §1).
	/// </summary>
	private void DrawOctagonAtlasPool( ParticleEffect pool, Vertex[] buffer, Material material, SpritePoolMode mode )
	{
		if ( !pool.IsValid() || pool.ParticleCount == 0 || material is null )
			return;

		GetDrawCamera( out Vector3 cameraPos, out Rotation cameraRot, out Vector3 cameraFwd );
		bool useGpuOctagons = _activeDrawCmd is not null && _gpuOctagonInstances is not null && GetGpuOctagonMaterial( mode ) is not null;
		int octagonStart = _gpuOctagonCursor;
		int octagonCount = 0;
		int count = 0;
		int maxVerts = buffer.Length;
		bool isZoneFlame = mode == SpritePoolMode.ZoneFlame;
		bool isFlame = mode is SpritePoolMode.Flame or SpritePoolMode.ZoneFlame;

		foreach ( Particle p in pool.Particles )
		{
			bool isFireHit = p.Sequence == FireHitSequence;
			bool isFireTrail = p.Sequence == FireTrailSequence;
			if ( isFlame && isFireTrail )
				continue;
			if ( isFlame && isZoneFlame != (!isFireHit && p.HitPos.y >= 1.5f) )
				continue;
			if ( useGpuOctagons )
			{
				if ( _gpuOctagonCursor >= MaxGpuOctagonInstances || p.Alpha <= 0f || p.Size.x <= 0f || p.Size.y <= 0f )
					continue;
			}
			else if ( count + OctagonVerticesPerParticle > maxVerts || p.Alpha <= 0f || p.Size.x <= 0f || p.Size.y <= 0f )
				continue;

			Vector3 pos = p.Position;
			bool isAuraEmber = mode == SpritePoolMode.Core && IsAuraParticle( p );
			if ( isAuraEmber && !ResolveAuraParticlePose( p, out pos, out _ ) )
				continue;
			float viewDepth = Vector3.Dot( pos - cameraPos, cameraFwd );
			if ( viewDepth <= 0.1f )
				continue;

			Vector3 toCamera = (cameraPos - pos).Normal;
			// Keep flight smoke and flames in front of the projectile mesh (Mesh -> FlightSmoke -> FlightFlames).
			bool isFlightSmoke = mode == SpritePoolMode.Smoke && p.HitTime < 0.5f;
			bool isFlightFlame = mode == SpritePoolMode.Flame && !isFireHit && !isFireTrail && p.HitPos.y < 0.5f;
			float cameraBias = isFlightFlame ? 26f : (isFlightSmoke ? 24f : 0f);
			if ( cameraBias > 0f )
			{
				cameraBias = MathF.Min( cameraBias, MathF.Max( 0f, viewDepth - 8f ) );
				pos += toCamera * cameraBias;
				viewDepth = MathF.Max( 1f, viewDepth - cameraBias );
			}
			Vector3 right = Vector3.Cross( Vector3.Up, toCamera ).Normal;
			if ( right.LengthSquared < 0.001f )
				right = cameraRot.Right;
			Vector3 up = Vector3.Cross( toCamera, right ).Normal;

			bool alignWithVelocity = (isFireHit && isFlame) || IsFireWakeEmber( p );
			Vector3 projectedVelocity = alignWithVelocity ? p.Velocity - toCamera * Vector3.Dot( toCamera, p.Velocity ) : Vector3.Zero;
			if ( projectedVelocity.LengthSquared > 0.001f )
			{
				up = projectedVelocity.Normal;
				right = Vector3.Cross( up, toCamera ).Normal;
			}
			else if ( p.Angles.roll != 0f )
			{
				Rotation rollRot = Rotation.FromAxis( toCamera, p.Angles.roll );
				right = rollRot * right;
				up = rollRot * up;
			}

			float totalLife = MathF.Max( 0.01f, p.DeathTime - p.BornTime );
			float ageSeconds = isZoneFlame || isAuraEmber || isFireHit || isFireTrail || IsFireWakeEmber( p ) ? p.HitTime
				: mode == SpritePoolMode.Smoke && p.HitTime > 0.5f ? p.LastHitTime : p.Age;
			float age01 = Math.Clamp( ageSeconds / totalLife, 0f, 1f );

			float scaleMul;
			float intensityScale;
			float frameCursor;
			float heatBias;
			if ( isFireHit )
			{
				scaleMul = 1f;
				intensityScale = isFlame ? Blend( 0.94f, 0.48f, age01 ) : 1.4f;
				frameCursor = isFlame ? p.HitNormal.x * 16f + ageSeconds * 7.5f : 12f;
				heatBias = Blend( 0.92f, 0.20f, age01 );
			}
			else if ( isFlame )
			{
				scaleMul = age01 <= 0.20f ? 1f : Blend( 1f, 0.30f, (age01 - 0.20f) / 0.80f );
				if ( isZoneFlame )
				{
					// Native Fire Wall atlas cadence, independent of individual particle lifetime.
					intensityScale = 1.0f - 0.91f * age01;
					frameCursor = p.HitPos.z * 64f + ageSeconds * 30f;
					heatBias = Math.Clamp( 1.0f - age01 * 0.88f, 0f, 1f );
				}
				else
				{
					intensityScale = p.HitPos.y > 0.5f ? Blend( 1.02f, 0.32f, age01 ) : 1.15f - 0.55f * age01;
					frameCursor = p.HitPos.z * 16f + age01 * 14f;
					heatBias = 1.0f - age01 * 0.80f;
				}
			}
			else if ( mode == SpritePoolMode.Smoke )
			{
				// Size curve already applied in ApplySmokeStep; desync start frame smoothly.
				scaleMul = 1.0f;
				intensityScale = p.HitTime >= 1.5f ? (0.85f - 0.35f * age01) : (p.HitTime > 0.5f ? (1.0f - 0.45f * age01) : 0.72f);
				frameCursor = p.HitTime > 0.5f ? ageSeconds * (p.HitTime < 1.5f ? 8f : 11f) + p.HitNormal.x * 3f : p.HitNormal.x * 16f + age01 * 15f;
				heatBias = 0f;
			}
			else
			{
				scaleMul = 1.0f - 0.60f * age01 * age01;
				intensityScale = (p.Color.g > 0.01f ? p.Color.g : 1.0f) * (1.25f - 0.40f * age01);
				frameCursor = MathF.Floor( p.HitPos.z );
				heatBias = Math.Clamp( 0.85f - age01 * 0.75f, 0.10f, 0.85f );
			}

			right *= p.Size.x * 0.5f * scaleMul;
			up *= p.Size.y * 0.5f * scaleMul;

			float apparentFraction = MathF.Max( p.Size.x, p.Size.y ) * scaleMul / MathF.Max( 1f, viewDepth );
			Vector4 tc1 = new( intensityScale, heatBias, apparentFraction, viewDepth );

			if ( useGpuOctagons )
			{
				_octagonStaging[_gpuOctagonCursor++] = new GpuOctagonInstance
				{
					CenterAndAlpha = new Vector4( pos.x, pos.y, pos.z, p.Alpha ),
					RightAndFrame = new Vector4( right.x, right.y, right.z, frameCursor ),
					UpAndUnused = new Vector4( up.x, up.y, up.z, 0f ),
					ParticleData = tc1
				};
				octagonCount++;
				continue;
			}

			Vertex v0 = new( pos + right * OctagonOffsets[0].x + up * OctagonOffsets[0].y )
			{
				TexCoord0 = new Vector4( OctagonUvs[0].x, OctagonUvs[0].y, p.Alpha, frameCursor ),
				TexCoord1 = tc1
			};

			for ( int k = 1; k < 7; k++ )
			{
				Vector2 o1 = OctagonOffsets[k];
				Vector2 o2 = OctagonOffsets[k + 1];
				buffer[count++] = v0;
				buffer[count++] = new Vertex( pos + right * o1.x + up * o1.y )
				{
					TexCoord0 = new Vector4( OctagonUvs[k].x, OctagonUvs[k].y, p.Alpha, frameCursor ),
					TexCoord1 = tc1
				};
				buffer[count++] = new Vertex( pos + right * o2.x + up * o2.y )
				{
					TexCoord0 = new Vector4( OctagonUvs[k + 1].x, OctagonUvs[k + 1].y, p.Alpha, frameCursor ),
					TexCoord1 = tc1
				};
			}
		}

		if ( useGpuOctagons )
		{
			RecordOctagonBucketDraw( mode, octagonStart, octagonCount );
		}
		else if ( count > 0 )
		{
			SubmitVertices( buffer, count, material );
		}
	}

	private void DrawSparks()
	{
		if ( UseGpuParticles || !_sparkParticlePool.IsValid() || _sparkParticlePool.ParticleCount == 0 || _sparkMaterial is null )
			return;

		GetDrawCamera( out Vector3 cameraPos, out Rotation cameraRot, out Vector3 cameraFwd );
		int count = 0;
		int maxVerts = _sparkVertices.Length;

		foreach ( Particle p in _sparkParticlePool.Particles )
		{
			if ( count + 6 > maxVerts || p.Alpha <= 0f || p.Size.x <= 0f || p.Size.y <= 0f )
				continue;

			Vector3 pos = p.Position;
			Vector3 velocity = p.Velocity;
			bool isAuraSpark = IsAuraParticle( p );
			if ( isAuraSpark && !ResolveAuraParticlePose( p, out pos, out velocity ) )
				continue;
			float viewDepth = Vector3.Dot( pos - cameraPos, cameraFwd );
			if ( viewDepth <= 0.1f )
				continue;

			Vector3 toCamera = (cameraPos - pos).Normal;
			Vector3 right = Vector3.Cross( Vector3.Up, toCamera ).Normal;
			if ( right.LengthSquared < 0.001f )
				right = cameraRot.Right;
			Vector3 up = Vector3.Cross( toCamera, right ).Normal;

			Vector3 projectedVel = velocity - toCamera * Vector3.Dot( toCamera, velocity );
			if ( projectedVel.LengthSquared > 0.001f )
			{
				up = projectedVel.Normal;
				right = Vector3.Cross( up, toCamera ).Normal;
			}

			right *= p.Size.x * 0.5f;
			up *= p.Size.y * 0.5f;

			float totalLife = MathF.Max( 0.01f, p.DeathTime - p.BornTime );
			float ageSeconds = isAuraSpark || p.Sequence is FireHitSequence or FireDashSequence ? p.HitTime : p.Age;
			float age01 = Math.Clamp( ageSeconds / totalLife, 0f, 1f );
			float lifetimeFade = age01 < 0.85f ? 1f : Math.Clamp( (1f - age01) / 0.15f, 0f, 1f );
			float noiseSeed = (p.GetHashCode() & 0xFFFF) * (1f / 65535f);
			float apparentFraction = MathF.Max( p.Size.x, p.Size.y ) / MathF.Max( 1f, viewDepth );

			Vector4 tc1 = new( lifetimeFade, ageSeconds, apparentFraction, viewDepth );
			Vertex ul = new( pos - right + up ) { TexCoord0 = new Vector4( 0f, 0f, p.Alpha, noiseSeed ), TexCoord1 = tc1 };
			Vertex ur = new( pos + right + up ) { TexCoord0 = new Vector4( 1f, 0f, p.Alpha, noiseSeed ), TexCoord1 = tc1 };
			Vertex ll = new( pos - right - up ) { TexCoord0 = new Vector4( 0f, 1f, p.Alpha, noiseSeed ), TexCoord1 = tc1 };
			Vertex lr = new( pos + right - up ) { TexCoord0 = new Vector4( 1f, 1f, p.Alpha, noiseSeed ), TexCoord1 = tc1 };

			_sparkVertices[count++] = ul;
			_sparkVertices[count++] = ur;
			_sparkVertices[count++] = ll;
			_sparkVertices[count++] = ll;
			_sparkVertices[count++] = ur;
			_sparkVertices[count++] = lr;
		}

		if ( count > 0 )
		{
			SubmitVertices( _sparkVertices, count, _sparkMaterial );
		}
	}

	private void FinishPsoWarmup()
	{
		if ( _beamPool.IsValid() )
		{
			_beamPool.Enabled = false;
			_beamPool.GameObject.Enabled = false;
		}
	}

	private void EnsureInstancedCommandList()
	{
		CameraComponent camera = Scene?.Camera;
		if ( !camera.IsValid() )
			return;

		if ( _attachedCamera == camera && _instancedCommandList is not null )
			return;

		DetachInstancedCommandList();
		_instancedCommandList = new CommandList( "SpellVfxInstanced" );
		camera.AddCommandList( _instancedCommandList, Stage.AfterOpaque );
		_attachedCamera = camera;
	}

	private void DetachInstancedCommandList()
	{
		if ( _attachedCamera.IsValid() && _instancedCommandList is not null )
		{
			_attachedCamera.RemoveCommandList( _instancedCommandList );
		}

		_instancedCommandList = null;
		_attachedCamera = null;
	}

	private void RecordInstancedDraws()
	{
		if ( _instancedCommandList is null )
			return;

		_instancedCommandList.Reset();
		if ( _instancedCount <= 0 || _instancedModel is null || _instancedMaterial is null )
			return;

		using ( _instancedCommandList.ProfileScope( InstancedSampler ) )
		{
			_instancedCommandList.DrawModelInstanced( _instancedModel, _instancedTransforms.AsSpan( 0, _instancedCount ), _instancedCount, null );
		}

		_instancedCount = 0;
	}

	private void DeactivateMeshSlot( ref MeshSlot slot )
	{
		StopSpellAudio( ref slot.ProjectileAudio, 0.03f );
		slot.Active = false;
		slot.Age = 0f;
		slot.AnchorRenderer = null;
		slot.AnchorBoneIndex = -1;
		slot.Velocity = Vector3.Zero;
		slot.IsProjectile = false;
		slot.IsTrailMesh = false;
		slot.HeavyImpact = false;
		slot.TrailSparkTimer = 0f;
		slot.TrailSparkInterval = 0f;
		slot.FlightFlameTimer = 0f;
		slot.FlightSmokeTimer = 0f;
		slot.DistanceCreditCm = 0f;
		slot.UsingLod1 = false;
		if ( slot.Renderer.IsValid() ) slot.Renderer.Enabled = false;
		if ( slot.Object.IsValid() ) slot.Object.Enabled = false;
	}

	private void DeactivateLightSlot( ref LightSlot slot )
	{
		slot.Active = false;
		slot.Age = 0f;
		if ( slot.Light.IsValid() ) slot.Light.Enabled = false;
		if ( slot.Object.IsValid() ) slot.Object.Enabled = false;
	}

	private void DeactivateDecalSlot( ref DecalSlot slot )
	{
		slot.Active = false;
		slot.Age = 0f;
		slot.UsesFireZoneDef = false;
		if ( slot.Decal.IsValid() )
		{
			slot.Decal.Scale = 1f;
			slot.Decal.Enabled = false;
		}
		if ( slot.Object.IsValid() ) slot.Object.Enabled = false;
	}

	private void DestroyPools()
	{
		for ( int i = 0; i < MaxPooledMeshes; i++ ) _meshPool[i] = default;
		for ( int i = 0; i < MaxPointLights; i++ ) _lightPool[i] = default;
		for ( int i = 0; i < MaxDecals; i++ ) _decalPool[i] = default;
		for ( int i = 0; i < MaxExplosionSlots; i++ ) _explosionPool[i] = default;
		for ( int i = 0; i < MaxZoneSlots; i++ ) _zonePool[i] = default;

		DisposeGpuSparks();
		DisposeGpuGeometry();
		_translucentRenderer?.Delete();
		_translucentRenderer = null;
		_sparkMaterial = null;
		_flameMaterial = null;
		_zoneFlameMaterial = null;
		_coreMaterial = null;
		_smokeMaterial = null;
		_opaqueParticlePool = null;
		_coreParticlePool = null;
		_sparkParticlePool = null;
		_flameParticlePool = null;
		_smokeParticlePool = null;
		_opaqueModelRenderer = null;
		_beamPool = null;
		_instancedCount = 0;
		_decalCursor = 0;
		_warmupFramesRemaining = 0;

		if ( _poolRoot.IsValid() )
		{
			_poolRoot.Destroy();
		}

		_poolRoot = null;
		_poolsInitialized = false;
	}
}
