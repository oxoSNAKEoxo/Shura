using System;

namespace Shura;

[Title( "Advanced Fire Hit Emitter" ), Category( "Shura / VFX / Niagara" )]
public sealed class AdvancedFireHitEmitter : VfxReviewEffect
{
	public enum LayerKind { Smoke, FireDust, Shockwave, Core, Flare, SquareDust }

	/// <summary>Choisit la couche d’impact et ses courbes de simulation. Le matériau et le modèle doivent correspondre à cette couche.</summary>
	[Property] public LayerKind Layer { get; set; }
	/// <summary>Matériau utilisé pour rendre la couche, sur ses sprites ou ses maillages.</summary>
	[Property] public Material ParticleMaterial { get; set; }
	/// <summary>Modèle utilisé par les couches Flare et Shockwave.</summary>
	[Property] public Model ParticleModel { get; set; }
	/// <summary>Règle la luminosité du matériau partagé des flammes ou des étincelles. Les valeurs élevées sont atténuées par le shader.</summary>
	[Property, ShowIf( nameof( UsesFireEmission ), true )] public float FireEmissionIntensity { get; set; } = 218f;

	/// <summary>Multiplie globalement la quantité du burst et de la rampe. 1 conserve leurs quantités de référence et 0 coupe la couche.</summary>
	[Property, Group( "Emission" )] public float CountScale { get; set; } = 1f;
	/// <summary>Multiplie uniquement le nombre de particules lancées d’un coup. 0 désactive le burst initial.</summary>
	[Property, Group( "Emission" )] public float BurstCountScale { get; set; } = 1f;
	/// <summary>Multiplie uniquement le nombre de particules réparties dans la fenêtre d’émission. 0 désactive cette émission.</summary>
	[Property, Group( "Emission" ), ShowIf( nameof( HasEmissionWindow ), true )]
	public float RampCountScale { get; set; } = 1f;
	/// <summary>Ancien décalage, lu pour retrouver le délai réel des prefabs existants.</summary>
	[Property, Hide] public float DelaySeconds { get; set; }
	/// <summary>Délai réel en secondes entre le déclenchement de l’effet et la première émission. 0 lance le burst immédiatement.</summary>
	[Property, Group( "Emission" ), Title( "Start Delay (s)" )]
	public float StartDelaySeconds
	{
		get => _startDelaySeconds ?? Math.Max( 0f, (Layer == LayerKind.Smoke ? 0.1f : 0f) + DelaySeconds );
		set => _startDelaySeconds = Math.Max( 0f, value );
	}
	/// <summary>Ajoute une attente entre le départ de la couche et le début de la rampe, en secondes. Le burst garde son départ.</summary>
	[Property, Group( "Emission" ), Title( "Ramp Delay (s)" ), ShowIf( nameof( HasEmissionWindow ), true )]
	public float RampDelaySeconds { get; set; }
	/// <summary>Étale la rampe sur cette durée, en secondes. Valeurs d’origine : 0,4 pour Fire Dust, 0,3 pour Smoke. À 0, seul le burst est émis. La quantité est réglée par Ramp Count Scale.</summary>
	[Property, Group( "Emission" ), Title( "Emission Duration (s)" ), ShowIf( nameof( HasEmissionWindow ), true )]
	public float EmissionDuration
	{
		get => _emissionDuration ?? (Layer == LayerKind.Smoke ? 0.3f : 0.4f);
		set => _emissionDuration = value;
	}
	/// <summary>Point où le débit commence à baisser, en pourcentage de la fenêtre. À 0 %, il baisse dès le départ. À 100 %, il reste constant jusqu’à la fin. La quantité de particules reste fixe.</summary>
	[Property, Group( "Emission" ), Range( 0f, 100f ), Title( "Ramp Falloff Start (%)" ), ShowIf( nameof( UsesStandardRamp ), true )]
	public float RampFalloffStart
	{
		get => _rampFalloffStart ?? (Layer == LayerKind.Smoke ? 66.66667f : 50f);
		set => _rampFalloffStart = value;
	}
	/// <summary>Utilise un profil de débit éditable pour répartir les naissances pendant Emission Duration.</summary>
	[Property, Group( "Emission" ), ShowIf( nameof( HasEmissionWindow ), true )]
	public bool UseCustomRampCurve { get; set; }
	/// <summary>Débit relatif au cours de la fenêtre d’émission. Les hauteurs relatives répartissent les naissances. Ramp Count Scale règle leur nombre total.</summary>
	[Property, Group( "Curves" ), ShowIf( nameof( UsesCustomRamp ), true )]
	public Curve RampRateOverEmission
	{
		get => _rampRateOverEmission ?? (Layer == LayerKind.Smoke ? ImportedSmokeRate : ImportedDustRate);
		set => _rampRateOverEmission = value;
	}
	/// <summary>Décale la naissance de la couche sur les axes locaux de l’émetteur, en cm.</summary>
	[Property, Group( "Emission" )] public Vector3 SpawnOffsetCm { get; set; }
	/// <summary>Multiplie la dispersion de naissance d’origine. 1 la conserve, 0 concentre les naissances.</summary>
	[Property, Group( "Emission" )] public float SpawnSpreadScale { get; set; } = 1f;
	/// <summary>Ajoute une dispersion dans une sphère de ce diamètre, en cm. 0 garde la répartition existante.</summary>
	[Property, Group( "Emission" )] public float ExtraSpawnDiameterCm { get; set; }
	/// <summary>Multiplie la vitesse initiale. 1 conserve la vitesse d’origine, 0 annule l’élan initial.</summary>
	[Property, Group( "Motion" ), ShowIf( nameof( IsMovingSprite ), true )] public float SpeedScale { get; set; } = 1f;
	/// <summary>Multiplie l’accélération de la couche. 0 la coupe, une valeur négative en inverse le sens.</summary>
	[Property, Group( "Motion" ), ShowIf( nameof( IsMovingSprite ), true )] public float AccelerationScale { get; set; } = 1f;
	/// <summary>Multiplie la durée de vie de chaque particule, fondu compris. 1 conserve la durée d’origine.</summary>
	[Property, Group( "Motion" )] public float LifetimeScale { get; set; } = 1f;
	/// <summary>Distance en cm depuis le point de naissance où le sprite commence à s’effacer. La distance est mesurée dans la scène.</summary>
	[Property, Group( "Appearance" ), Title( "Distance Fade Start (cm)" ), ShowIf( nameof( IsMovingSprite ), true )]
	public float DistanceFadeStartCm { get; set; }
	/// <summary>Distance en cm depuis le point de naissance où le sprite devient invisible. À 0, le fondu par distance est désactivé. La durée de vie reste réglée séparément.</summary>
	[Property, Group( "Appearance" ), Title( "Distance Fade End (cm)" ), ShowIf( nameof( IsMovingSprite ), true )]
	public float DistanceFadeEndCm { get; set; }
	/// <summary>Multiplie les dimensions de la couche par axe, y compris pendant ses courbes de croissance.</summary>
	[Property, Group( "Appearance" )] public Vector3 SizeScale { get; set; } = Vector3.One;

	/// <summary>Nombre de particules du burst avant les deux multiplicateurs de quantité.</summary>
	[Property, Group( "Emission" ), Range( 0, 128 )] public int BaseBurstCount
	{
		get => _baseBurstCount ?? (Layer switch { LayerKind.Smoke => 20, LayerKind.FireDust or LayerKind.SquareDust => 35, LayerKind.Shockwave => 4, LayerKind.Core => 1, _ => 15 });
		set => _baseBurstCount = value;
	}
	/// <summary>Nombre de naissances dans la rampe avant ses multiplicateurs de quantité.</summary>
	[Property, Group( "Emission" ), Range( 0, 128 ), ShowIf( nameof( HasEmissionWindow ), true )] public int BaseRampCount
	{
		get => _baseRampCount ?? (Layer == LayerKind.Smoke ? 20 : 30);
		set => _baseRampCount = value;
	}
	/// <summary>Bornes du tirage de durée de vie, en secondes, avant Lifetime Scale.</summary>
	[Property, Group( "Motion" )] public Vector2 LifetimeRangeSeconds
	{
		get => _lifetimeRangeSeconds ?? (Layer switch { LayerKind.Smoke => new( 0.5f, 1f ), LayerKind.Shockwave => new( 0.15f, 0.22f ), LayerKind.Core => new( 0.45f, 0.5f ), LayerKind.SquareDust => new( 0.1f, 0.6f ), _ => new( 0.3f, 0.6f ) });
		set => _lifetimeRangeSeconds = value;
	}
	/// <summary>Dimensions de naissance minimales, en cm pour un sprite et en échelle pour un maillage.</summary>
	[Property, Group( "Appearance" )] public Vector3 SizeMinCm
	{
		get => _sizeMinCm ?? (Layer switch { LayerKind.Smoke => new( 130 ), LayerKind.FireDust => new( 120, 120, 1 ), LayerKind.Core => new( 350 ), LayerKind.SquareDust => new( 10 ), LayerKind.Flare => new( 16 ), _ => new( 18, 18, 10 ) });
		set => _sizeMinCm = value;
	}
	/// <summary>Dimensions de naissance maximales, avant Size Scale.</summary>
	[Property, Group( "Appearance" )] public Vector3 SizeMaxCm
	{
		get => _sizeMaxCm ?? (Layer switch { LayerKind.Smoke => new( 220 ), LayerKind.FireDust => new( 230, 230, 1 ), LayerKind.Core => new( 370 ), LayerKind.SquareDust => new( 30 ), LayerKind.Flare => new( 20 ), _ => new( 25 ) });
		set => _sizeMaxCm = value;
	}
	/// <summary>Rayons minimal et maximal du tirage de la position de naissance, en cm.</summary>
	[Property, Group( "Emission" ), ShowIf( nameof( IsMovingSprite ), true )] public Vector2 SpawnRadiusRangeCm
	{
		get => _spawnRadiusRangeCm ?? (Layer switch { LayerKind.Smoke => new( 10, 90 ), LayerKind.FireDust => new( 30, 80 ), LayerKind.SquareDust => new( 45, 120 ), _ => Vector2.Zero });
		set => _spawnRadiusRangeCm = value;
	}
	/// <summary>Facteur tiré pour convertir le décalage radial de naissance en vitesse radiale initiale.</summary>
	[Property, Group( "Motion" ), ShowIf( nameof( IsMovingSprite ), true )] public Vector2 RadialVelocityFactorRange
	{
		get => _radialVelocityFactorRange ?? (Layer switch { LayerKind.Smoke => new( 0, 1.5f ), LayerKind.FireDust => new( 0, 4 ), LayerKind.SquareDust => new( 2, 5 ), _ => Vector2.Zero });
		set => _radialVelocityFactorRange = value;
	}
	/// <summary>Accélération de référence dans le monde, en cm/s², avant Acceleration Scale.</summary>
	[Property, Group( "Motion" ), ShowIf( nameof( IsMovingSprite ), true )] public Vector3 AccelerationCm
	{
		get => _accelerationCm ?? (Layer == LayerKind.SquareDust ? Vector3.Down * 1500f : Vector3.Up * 150f);
		set => _accelerationCm = value;
	}
	/// <summary>Décalage latéral aléatoire ajouté aux flammes à leur naissance, en cm.</summary>
	[Property, Group( "Emission" ), ShowIf( nameof( IsFireDust ), true )] public Vector2 FireDustSideOffsetRangeCm { get; set; } = new( 0f, 50f );
	/// <summary>Borne basse de la vitesse aléatoire supplémentaire des étincelles, en cm/s.</summary>
	[Property, Group( "Motion" ), ShowIf( nameof( IsSquareDust ), true )] public Vector3 ExtraVelocityMinCm { get; set; } = new( -200, -200, 100 );
	/// <summary>Borne haute de la vitesse aléatoire supplémentaire des étincelles, en cm/s.</summary>
	[Property, Group( "Motion" ), ShowIf( nameof( IsSquareDust ), true )] public Vector3 ExtraVelocityMaxCm { get; set; } = new( 200, 200, 600 );
	/// <summary>Rayon de naissance des maillages d’onde de choc, en cm.</summary>
	[Property, Group( "Emission" ), ShowIf( nameof( IsShockwave ), true )] public float ShockwaveSpawnRadiusCm { get; set; } = 10f;

	/// <summary>Échelle relative au fil de sa vie. Pour Flare, cette courbe règle la longueur. L’axe horizontal représente la progression de 0 à 1.</summary>
	[Property, Group( "Curves" )] public Curve SizeOverLife
	{
		get => _sizeOverLife ?? (Layer switch { LayerKind.Smoke => ImportedSmokeSize.Value, LayerKind.FireDust => ImportedDustSize.Value, LayerKind.Core or LayerKind.Flare => ImportedCoreSize.Value, LayerKind.Shockwave => ImportedShockSize.Value, _ => VfxCurves.One });
		set => _sizeOverLife = value;
	}
	private Curve? _sizeOverLife;
	/// <summary>Opacité relative au fil de sa vie. L’axe horizontal représente la progression de 0 à 1.</summary>
	[Property, Group( "Curves" )] public Curve OpacityOverLife
	{
		get => _opacityOverLife ?? (Layer switch { LayerKind.Smoke => ImportedSmokeOpacity.Value, LayerKind.FireDust => ImportedDustOpacity.Value, LayerKind.Core => ImportedCoreOpacity.Value, LayerKind.Shockwave => ImportedLinearFall.Value, _ => ImportedFlashOpacity.Value });
		set => _opacityOverLife = value;
	}
	private Curve? _opacityOverLife;
	/// <summary>Largeur transversale du flash au cours de sa vie. L’axe horizontal représente la progression de 0 à 1.</summary>
	[Property, Group( "Curves" ), ShowIf( nameof( IsFlare ), true )] public Curve FlareWidthOverLife { get; set; } = VfxCurves.One;
	/// <summary>Intensité des étincelles indépendamment de leur opacité et de leur clignotement. L’axe horizontal représente la progression de 0 à 1.</summary>
	[Property, Group( "Curves" ), ShowIf( nameof( UsesSparkEnergy ), true )] public Curve SparkEnergyOverLife { get; set; } = ImportedSparkEnergyOverLife.Value;
	/// <summary>Indice d’image utilisé pour animer la texture du noyau ou du flash. L’axe horizontal représente la progression de 0 à 1.</summary>
	[Property, Group( "Curves" ), ShowIf( nameof( UsesAtlasFrame ), true )] public Curve AtlasFrameOverLife { get; set; } = ImportedAtlasFrameOverLife.Value;
	/// <summary>Opacité entre Distance Fade Start et Distance Fade End. Ici l’axe horizontal représente la distance, de 0 à 1. L’axe horizontal représente la progression de 0 à 1.</summary>
	[Property, Group( "Curves" ), ShowIf( nameof( IsMovingSprite ), true )] public Curve DistanceOpacityCurve { get; set; } = VfxCurves.SmoothOut;
	/// <summary>Évolution du niveau de teinte de la fumée ou du mélange entre les teintes importées. L’axe horizontal représente la progression de 0 à 1.</summary>
	[Property, Group( "Curves" ), ShowIf( nameof( HasColorEvolution ), true )] public Curve ColorOverLife
	{
		get => _colorOverLife ?? (Layer == LayerKind.Smoke ? ImportedLinearFall.Value : ImportedColorMix.Value);
		set => _colorOverLife = value;
	}
	private Curve? _colorOverLife;

	public bool IsFlare => Layer == LayerKind.Flare;
	public bool UsesSparkEnergy => IsSquareDust && UsesFireEmission;
	public bool UsesAtlasFrame => Layer is LayerKind.Core or LayerKind.Flare;
	public bool HasColorEvolution => Layer is LayerKind.Smoke or LayerKind.FireDust or LayerKind.Shockwave;
	public bool IsFireDust => Layer == LayerKind.FireDust;
	public bool IsSquareDust => Layer == LayerKind.SquareDust;
	public bool IsShockwave => Layer == LayerKind.Shockwave;
	public bool IsMovingSprite => Layer is LayerKind.Smoke or LayerKind.FireDust or LayerKind.SquareDust;
	public bool HasEmissionWindow => Layer is LayerKind.Smoke or LayerKind.FireDust;
	public bool UsesStandardRamp => HasEmissionWindow && !UseCustomRampCurve;
	public bool UsesCustomRamp => HasEmissionWindow && UseCustomRampCurve;
	public bool UsesFireEmission => ParticleMaterial is not null && (Layer switch
	{
		LayerKind.FireDust => ParticleMaterial.GetFeature( "F_FLIPBOOK" ) > 0,
		LayerKind.SquareDust => ParticleMaterial.GetFeature( "F_ELECTRIC" ) > 0,
		_ => false
	});
	private float Density => Math.Clamp( CountScale, 0f, 20f );
	private float ParticleLifetimeScale => Math.Clamp( LifetimeScale, 0.01f, 20f );
	private float? _startDelaySeconds;
	private int? _baseBurstCount;
	private int? _baseRampCount;
	private Vector2? _lifetimeRangeSeconds;
	private Vector3? _sizeMinCm;
	private Vector3? _sizeMaxCm;
	private Vector2? _spawnRadiusRangeCm;
	private Vector2? _radialVelocityFactorRange;
	private Vector3? _accelerationCm;
	private float? _emissionDuration;
	private float? _rampFalloffStart;
	private Curve? _rampRateOverEmission;

	private const float InchesPerCentimeter = 1f / 2.54f;
	private static readonly Vector3 FireColor = new( 40f, 6.369293f, 0f );
	private static readonly Vector3 SmokeColor = new( 0.90333f, 0.975f, 0.88021f );
	private static readonly Curve ImportedSmokeRate = VfxCurves.Linear( new( 0f, 1f ), new( 2f / 3f, 1f ), new( 1f, 0f ) );
	private static readonly Curve ImportedDustRate = VfxCurves.Linear( new( 0f, 1f ), new( 0.5f, 1f ), new( 1f, 0f ) );
	private readonly List<Particle> _live = [];
	private SceneCustomObject _renderer;
	private SceneModel[] _meshes = [];
	private volatile DrawFrame _drawFrame;
	private float[] _births = [];
	private int _nextBirth;
	private Random _random;
	private float _elapsed;
	private float _phaseStart;
	private Transform _pose;
	private bool _stopped;
	private bool _usesSmokeFlipbook;
	private bool _usesSharedFireMaterial;

	private bool UsesMeshes => Layer is LayerKind.Flare or LayerKind.Shockwave;
	private int BurstCount => (int)MathF.Round( Math.Clamp( BaseBurstCount, 0, 128 ) * Math.Clamp( Density * BurstCountScale, 0f, 20f ) );
	private float MaximumLifetime => Math.Max( 0.01f, Math.Max( LifetimeRangeSeconds.x, LifetimeRangeSeconds.y ) );

	internal override bool IsPreviewReady => ManualPreview && _births.Length > 0;
	internal override int PreviewFrame => (int)MathF.Round( _elapsed * PreviewFramesPerSecond );
	internal override int PreviewEndFrame => (int)MathF.Ceiling( (_births.LastOrDefault() + MaximumLifetime * ParticleLifetimeScale) * PreviewFramesPerSecond );

	protected override void OnEnabled()
	{
		if ( ParticleMaterial is null || (UsesMeshes && ParticleModel is null) )
		{
			Enabled = false;
			return;
		}

		_usesSmokeFlipbook = Layer == LayerKind.Smoke && ParticleMaterial.GetFeature( "F_SMOKE_FLIPBOOK" ) > 0;
		_usesSharedFireMaterial = UsesFireEmission;

		if ( UsesMeshes )
		{
			_meshes = new SceneModel[BurstCount];
			for ( var i = 0; i < _meshes.Length; i++ )
			{
				var mesh = new SceneModel( Scene.SceneWorld, ParticleModel, WorldTransform );
				mesh.RenderingEnabled = false;
				mesh.SetMaterialOverride( ParticleMaterial );
				_meshes[i] = mesh;
			}
		}
		var group = GameObject.Parent?.Components.Get<AdvancedFireHitRenderGroup>( FindMode.EverythingInSelf );
		if ( !group.IsValid() )
			_renderer = CascadeFireballEmitter.CreateTranslucentRenderer( Scene, WorldPosition, DrawLayer );

		_births = BuildBirthTimeline();
		RestartPreview();
	}

	private float[] BuildBirthTimeline()
	{
		var delay = StartDelaySeconds;
		var burstCount = BurstCount;
		var duration = EmissionDuration;
		var rampDensity = Math.Clamp( Density * RampCountScale, 0f, 20f );
		if ( !HasEmissionWindow || !float.IsFinite( duration ) || duration <= 0f || rampDensity <= 0f )
			return Enumerable.Repeat( delay, burstCount ).ToArray();

		var total = Math.Clamp( BaseRampCount, 0, 128 ) * rampDensity;
		if ( total <= 0f )
			return Enumerable.Repeat( delay, burstCount ).ToArray();
		var count = (int)MathF.Round( total );
		var rampStart = delay + Math.Max( 0f, RampDelaySeconds );
		if ( UsesCustomRamp )
		{
			var times = VfxCurves.SampleBirthTimes( RampRateOverEmission, count );
			return Enumerable.Repeat( delay, burstCount ).Concat( times.Select( time => rampStart + time * duration ) ).ToArray();
		}

		var falloffStart = Math.Clamp( RampFalloffStart * 0.01f, 0f, 1f );
		var peak = total / ((1f + falloffStart) * 0.5f);
		var plateauCount = peak * falloffStart;
		var falloffWidth = 1f - falloffStart;
		var births = new float[burstCount + count];
		Array.Fill( births, delay, 0, burstCount );
		// Invert the cumulative rate and keep its integral independent of the falloff and duration.
		for ( var i = 1; i <= count; i++ )
		{
			var mass = Math.Min( i, total );
			var normalizedTime = mass <= plateauCount ? mass / peak :
				1f - MathF.Sqrt( Math.Max( 0f, falloffWidth * falloffWidth - 2f * falloffWidth * (mass - plateauCount) / peak ) );
			births[burstCount + i - 1] = rampStart + normalizedTime * duration;
		}
		return births;
	}

	protected override void OnDisabled()
	{
		_drawFrame = null;
		_births = [];
		_live.Clear();
		_renderer?.Delete();
		_renderer = null;
		foreach ( var mesh in _meshes )
			mesh.Delete();
		_meshes = [];
	}

	protected override void OnUpdate()
	{
		if ( ManualPreview )
			return;
		AdvanceTo( _elapsed + Time.Delta, WorldTransform );
		if ( _nextBirth == _births.Length && _live.Count == 0 )
			GameObject.Destroy();
	}

	public override void StopEmission()
	{
		_stopped = true;
		_nextBirth = _births.Length;
	}

	internal override void RestartPreview()
	{
		_phaseStart = Time.Now;
		_stopped = false;
		ResetTimeline();
	}

	internal override void BeginNextPreviewCycle() => RestartPreview();

	private void ResetTimeline()
	{
		_nextBirth = _stopped ? _births.Length : 0;
		_elapsed = 0;
		_pose = WorldTransform;
		_random = new Random( 7503 + (int)Layer * 1999 );
		_live.Clear();
		AdvanceTo( 0, _pose );
	}

	internal override void SeekPreview( int frame )
	{
		var target = Math.Clamp( frame, 0, PreviewEndFrame ) / (float)PreviewFramesPerSecond;
		if ( target < _elapsed )
			ResetTimeline();
		AdvanceTo( target, WorldTransform );
	}

	private void AdvanceTo( float target, Transform pose )
	{
		while ( _nextBirth < _births.Length && _births[_nextBirth] <= target )
		{
			var birth = _births[_nextBirth++];
			var fraction = target > _elapsed ? Math.Clamp( (birth - _elapsed) / (target - _elapsed), 0, 1 ) : 1f;
			_live.Add( Spawn( birth, global::Transform.Lerp( _pose, pose, fraction, true ) ) );
		}
		_elapsed = target;
		_pose = pose;
		_live.RemoveAll( p => target - p.Birth >= p.Lifetime );
		PublishFrame();
	}

	private Particle Spawn( float birth, Transform pose )
	{
		var lifetime = LifetimeRangeSeconds;
		var life = Math.Max( 0.01f, Sample( lifetime.x, lifetime.y ) );
		var minSize = SizeMinCm;
		var maxSize = SizeMaxCm;
		var size = Layer switch
		{
			LayerKind.FireDust => new Vector3( Sample( minSize.x, maxSize.x ), Sample( minSize.y, maxSize.y ), minSize.z ),
			LayerKind.Shockwave => new Vector3( Sample( minSize.x, maxSize.x ), Sample( minSize.y, maxSize.y ), Sample( minSize.z, maxSize.z ) ),
			_ => Vector3.Lerp( minSize, maxSize, _random.NextSingle() )
		};
		var offset = Vector3.Zero;
		var velocity = Vector3.Zero;
		var acceleration = Vector3.Zero;
		var spin = 0f;
		var alpha = 1f;
		var roll = Sample( 0, 360 );
		var dynamics = Vector4.Zero;

		switch ( Layer )
		{
			case LayerKind.Smoke:
				offset = Sphere() * Sample( SpawnRadiusRangeCm.x, SpawnRadiusRangeCm.y );
				velocity = offset * Sample( RadialVelocityFactorRange.x, RadialVelocityFactorRange.y );
				acceleration = AccelerationCm;
				alpha = Sample( 0.5f, 1.3f );
				dynamics = new Vector4( Sample( -0.7f, 0.7f ), Sample( -0.6f, 0.6f ), Sample( 0.4f, 1 ), Sample( 0.4f, 2 ) );
				break;
			case LayerKind.FireDust:
				offset = Sphere() * Sample( SpawnRadiusRangeCm.x, SpawnRadiusRangeCm.y );
				velocity = offset * Sample( RadialVelocityFactorRange.x, RadialVelocityFactorRange.y );
				offset += Vector3.Left * Sample( FireDustSideOffsetRangeCm.x, FireDustSideOffsetRangeCm.y );
				acceleration = AccelerationCm;
				roll = Sample( -36, 36 );
				dynamics = new Vector4( Sample( 1, 3 ), Sample( 0, 1 ), Sample( 0, 1 ), Sample( 1, 1.5f ) );
				break;
			case LayerKind.SquareDust:
				offset = Sphere() * Sample( SpawnRadiusRangeCm.x, SpawnRadiusRangeCm.y );
				velocity = offset * Sample( RadialVelocityFactorRange.x, RadialVelocityFactorRange.y )
					+ new Vector3( Sample( ExtraVelocityMinCm.x, ExtraVelocityMaxCm.x ), Sample( ExtraVelocityMinCm.y, ExtraVelocityMaxCm.y ),
						Sample( ExtraVelocityMinCm.z, ExtraVelocityMaxCm.z ) );
				acceleration = AccelerationCm;
				spin = Sample( 0, 360 );
				dynamics = new Vector4( Sample( 1, 10 ), Sample( 5, 100 ), Sample( 15, 25 ), 0 );
				break;
			case LayerKind.Shockwave:
				offset = Sphere() * (ShockwaveSpawnRadiusCm * MathF.Cbrt( _random.NextSingle() ));
				break;
		}

		var rotation = UsesMeshes
			? Rotation.From( new Angles( Sample( -360, 0 ), Sample( -360, 0 ), Sample( 0, 360 ) ) )
			: Rotation.Identity;
		life *= ParticleLifetimeScale;
		size *= SizeScale;
		offset = SpawnOffsetCm + offset * Math.Max( 0f, SpawnSpreadScale );
		offset += VfxSpawnVolume.SampleSphere( _random, ExtraSpawnDiameterCm );
		if ( UsesMeshes )
			return new Particle( birth, life, offset * InchesPerCentimeter, velocity, acceleration, size, rotation, roll, spin, alpha, dynamics );

		return new Particle( birth, life, pose.PointToWorld( offset * InchesPerCentimeter ),
			pose.Rotation * (pose.Scale * velocity * (InchesPerCentimeter * Math.Max( 0f, SpeedScale ))),
			acceleration * (InchesPerCentimeter * AccelerationScale),
			size * (pose.Scale.x * InchesPerCentimeter), rotation, roll, spin, alpha, dynamics );
	}

	private void PublishFrame()
	{
		var time = ManualPreview ? _phaseStart + _elapsed : Time.Now;
		var sprites = UsesMeshes ? null : new Sprite[_live.Count];
		var meshes = UsesMeshes ? new MeshDraw[_live.Count] : null;
		var fadeEnd = IsMovingSprite ? Math.Max( 0f, DistanceFadeEndCm ) * InchesPerCentimeter : 0f;
		var fadeStart = Math.Clamp( DistanceFadeStartCm * InchesPerCentimeter, 0f, fadeEnd );
		for ( var i = 0; i < _live.Count; i++ )
		{
			var p = _live[i];
			var seconds = _elapsed - p.Birth;
			var age = Math.Clamp( seconds / p.Lifetime, 0, 1 );
			var (scale, color, alpha) = SampleVisuals( age );
			var dynamics = UsesAtlasFrame ? new Vector4( AtlasFrameOverLife.Evaluate( age ), 1, 1, 1 ) : p.Dynamics;
			alpha *= p.Alpha;
			if ( UsesMeshes )
			{
				var transform = new Transform( _pose.PointToWorld( p.Position ), _pose.Rotation * p.Rotation, _pose.Scale * p.Size * scale );
				var mesh = _meshes[i];
				mesh.Transform = transform;
				mesh.Attributes.Set( "HitTint", new Vector4( color.x, color.y, color.z, alpha ) );
				mesh.Attributes.Set( "HitFrame", dynamics.x );
				mesh.Attributes.Set( "HitTime", time );
				meshes[i] = new MeshDraw( mesh, transform );
			}
			else
			{
				var position = p.Position + p.Velocity * seconds + p.Acceleration * (0.5f * seconds * seconds);
				var distanceFade = fadeEnd > 0f ? DistanceFade( p, seconds, position - p.Position, fadeStart, fadeEnd ) : 1f;
				if ( distanceFade <= 0f )
					continue;

				var phase = Math.Max( 1f, Math.Max( color.x, Math.Max( color.y, color.z ) ) );
				if ( _usesSmokeFlipbook )
					dynamics = new Vector4( age, 0, 0, 0 );
				if ( _usesSharedFireMaterial )
				{
					var fade = color.x / FireColor.x;
					if ( Layer == LayerKind.SquareDust )
					{
						// Spark squares alpha. Preserve the source pulse and finish at zero coverage.
						alpha = MathF.Sqrt( alpha );
						phase = (p.Dynamics.x - 1f) / 9f;
						fade = (0.5f + 0.5f * MathF.Sin( seconds * p.Dynamics.x * MathF.Tau ))
							* SparkEnergyOverLife.Evaluate( age );
					}
					else
					{
						phase = 0.5f + 0.7f * p.Dynamics.y;
					}
					dynamics = new Vector4( 0, fade * distanceFade, 0, seconds );
				}
				else
					alpha *= distanceFade;
				sprites[i] = new Sprite( position, p.Size * scale, color, alpha, p.Roll + p.Spin * seconds, phase, dynamics );
			}
		}
		_drawFrame = new DrawFrame( sprites, meshes, time );
		if ( _renderer is not null )
		{
			_renderer.Position = _pose.Position;
			_renderer.LocalBounds = IncludeLayerBounds( CascadeFireballEmitter.DefaultRenderBounds, _pose.Position );
		}
	}

	private static Vector3 DisplacementAt( Particle particle, float seconds ) =>
		particle.Velocity * seconds + particle.Acceleration * (0.5f * seconds * seconds);

	private float DistanceFade( Particle particle, float seconds, Vector3 displacement, float start, float end )
	{
		var distanceSquared = displacement.LengthSquared;
		var opposingMotion = 3f * Vector3.Dot( particle.Velocity, particle.Acceleration );
		if ( opposingMotion < 0f )
		{
			// A ballistic particle keeps the fade it reached before turning back, even when seeking.
			var accelerationSquared = particle.Acceleration.LengthSquared;
			var discriminant = opposingMotion * opposingMotion - 8f * accelerationSquared * particle.Velocity.LengthSquared;
			if ( discriminant > 0f )
			{
				var turnTime = 4f * particle.Velocity.LengthSquared / (-opposingMotion + MathF.Sqrt( discriminant ));
				if ( turnTime < seconds )
					distanceSquared = Math.Max( distanceSquared, DisplacementAt( particle, turnTime ).LengthSquared );
			}
		}

		if ( distanceSquared >= end * end )
			return 0f;
		if ( distanceSquared <= start * start )
			return 1f;
		var t = (MathF.Sqrt( distanceSquared ) - start) / (end - start);
		return Math.Clamp( DistanceOpacityCurve.Evaluate( t ), 0f, 1f );
	}

	internal BBox IncludeLayerBounds( BBox bounds, Vector3 origin )
	{
		if ( _drawFrame is not { } frame )
			return bounds;
		if ( frame.Sprites is { } sprites )
			foreach ( var sprite in sprites )
				if ( sprite.Alpha > 0f )
					bounds = CascadeFireballEmitter.IncludeBounds( bounds, sprite.Position - origin, sprite.Size.Length * 0.5f );
		if ( frame.Meshes is { } meshes )
			foreach ( var mesh in meshes )
				bounds = CascadeFireballEmitter.IncludeBounds( bounds, mesh.Pose.Position - origin, CascadeFireballEmitter.MeshExtent( ParticleModel, mesh.Pose ) );
		return bounds;
	}

	private (Vector3 Scale, Vector3 Color, float Alpha) SampleVisuals( float age )
	{
		var size = SizeOverLife.Evaluate( age );
		var scale = Vector3.One * size;
		if ( IsFlare )
		{
			var width = FlareWidthOverLife.Evaluate( age );
			scale = new Vector3( size, width, width );
		}

		var dimTint = new Vector3( 0.09f, 0.089297f, 0.078726f );
		var color = Layer switch
		{
			LayerKind.Smoke => SmokeColor * ColorOverLife.Evaluate( age ),
			LayerKind.FireDust => FireColor * Vector3.Lerp( Vector3.One, dimTint, ColorOverLife.Evaluate( age ) ),
			LayerKind.SquareDust => FireColor * 3f,
			LayerKind.Core => FireColor * 1.3f,
			LayerKind.Flare => FireColor * 2f,
			_ => new Vector3( 150, 41.298042f, 1.999524f ) *
				Vector3.Lerp( Vector3.One * 1.5f, dimTint, ColorOverLife.Evaluate( age ) )
		};
		return (scale, color, Math.Max( 0f, OpacityOverLife.Evaluate( age ) ));
	}

	internal void DrawLayer()
	{
		var frame = _drawFrame;
		if ( frame is null )
			return;
		if ( frame.Meshes is { } meshes )
		{
			foreach ( var mesh in meshes )
				CascadeFireballEmitter.DrawParticleModel( mesh.Model, mesh.Pose, ParticleMaterial );
			return;
		}
		if ( frame.Sprites is not { Length: > 0 } sprites )
			return;

		var vertices = System.Buffers.ArrayPool<Vertex>.Shared.Rent( sprites.Length * 6 );
		var attributes = VfxRenderAttributePool.Rent();
		try
		{
			var index = 0;
			foreach ( var sprite in sprites )
			{
				if ( sprite.Alpha <= 0 )
					continue;
				var view = Graphics.CameraRotation;
				var rotation = Rotation.FromAxis( -view.Forward, sprite.Roll );
				var x = rotation * view.Right * (sprite.Size.x * 0.5f);
				var y = rotation * view.Up * (sprite.Size.y * 0.5f);
				var c = sprite.Color;
				var gain = Math.Max( 1f, Math.Max( c.x, Math.Max( c.y, c.z ) ) );
				var tint = new Color32( (byte)(c.x / gain * 255), (byte)(c.y / gain * 255), (byte)(c.z / gain * 255), 255 );
				Vertex Corner( Vector3 offset, float u, float v ) => new( sprite.Position + offset )
				{
					Color = tint, TexCoord0 = new Vector4( u, v, sprite.Alpha, sprite.UvParameter ), TexCoord1 = sprite.Dynamics
				};
				var a = Corner( y - x, 0, 0 );
				var b = Corner( y + x, 1, 0 );
				var c0 = Corner( -y - x, 0, 1 );
				vertices[index++] = a;
				vertices[index++] = b;
				vertices[index++] = c0;
				vertices[index++] = c0;
				vertices[index++] = b;
				vertices[index++] = Corner( x - y, 1, 1 );
			}
			if ( index == 0 )
				return;
			attributes.Set( "CascadeTime", frame.Time );
			attributes.Set( "HitTime", frame.Time );
			if ( Layer == LayerKind.Core && ParticleMaterial.GetTexture( "g_tAtlas" ) is { } atlas )
			{
				// Borealis needs the atlas and palette mask bound on this immediate draw.
				attributes.Set( "HitUsesDrawTextures", true );
				attributes.Set( "HitAtlas", atlas );
				if ( ParticleMaterial.GetTexture( "g_tShuraPattern" ) is { } pattern )
					attributes.Set( "HitShuraPattern", pattern );
			}
			if ( _usesSharedFireMaterial )
			{
				attributes.Set( "ParticleIntensity", FireEmissionIntensity );
				attributes.Set( "ParticleTime", frame.Time );
				attributes.Set( "ParticleFadeBound", 1f );
			}
			Graphics.Draw( vertices.AsSpan( 0, index ), index, ParticleMaterial, attributes, Graphics.PrimitiveType.Triangles );
		}
		finally
		{
			VfxRenderAttributePool.Return( attributes );
			System.Buffers.ArrayPool<Vertex>.Shared.Return( vertices );
		}
	}

	private float Sample( float low, float high ) => low + _random.NextSingle() * (high - low);
	private Vector3 Sphere()
	{
		var z = Sample( -1, 1 );
		var angle = Sample( 0, MathF.Tau );
		var radial = MathF.Sqrt( 1 - z * z );
		return new Vector3( radial * MathF.Cos( angle ), radial * MathF.Sin( angle ), z );
	}

	private sealed record Particle( float Birth, float Lifetime, Vector3 Position, Vector3 Velocity, Vector3 Acceleration,
		Vector3 Size, Rotation Rotation, float Roll, float Spin, float Alpha, Vector4 Dynamics );
	private sealed record DrawFrame( Sprite[] Sprites, MeshDraw[] Meshes, float Time );
	private readonly record struct Sprite( Vector3 Position, Vector3 Size, Vector3 Color, float Alpha, float Roll, float UvParameter, Vector4 Dynamics );
	private readonly record struct MeshDraw( SceneModel Model, Transform Pose );
	private static readonly Lazy<Curve> ImportedSmokeSize = new( () => VfxCurves.Linear( new( 0f, 0.3f ), new( 0.3f, 1f ), new( 1f, 1f ) ) );
	private static readonly Lazy<Curve> ImportedDustSize = new( () => VfxCurves.Linear( new( 0f, 1f ), new( 0.2f, 1f ), new( 1f, 0.3f ) ) );
	private static readonly Lazy<Curve> ImportedCoreSize = new( () => VfxCurves.Linear( new( 0f, 1f ), new( 1f, 1.3f ) ) );
	private static readonly Lazy<Curve> ImportedShockSize = new( () => VfxCurves.Linear( new( 0f, 0.2f ), new( 0.2f, 1f ), new( 1f, 1.3f ) ) );
	private static readonly Lazy<Curve> ImportedSmokeOpacity = new( () => VfxCurves.Linear( new( 0f, 0f ), new( 0.2f, 1f ), new( 0.7f, 1f ), new( 1f, 0f ) ) );
	private static readonly Lazy<Curve> ImportedDustOpacity = new( () => VfxCurves.Linear( new( 0f, 0.65f ), new( 0.2f, 1f ), new( 0.3f, 1f ), new( 1f, 0f ) ) );
	private static readonly Lazy<Curve> ImportedCoreOpacity = new( () => VfxCurves.Linear( new( 0f, 1f ), new( 0.1f, 1f ), new( 1f, 0.2f ) ) );
	private static readonly Lazy<Curve> ImportedFlashOpacity = new( () => VfxCurves.Linear( new( 0f, 1f ), new( 0.1f, 1f ), new( 1f, 0.1f ) ) );
	private static readonly Lazy<Curve> ImportedLinearFall = new( () => VfxCurves.Linear( new( 0f, 1f ), new( 1f, 0f ) ) );
	private static readonly Lazy<Curve> ImportedColorMix = new( () => VfxCurves.Linear( new( 0f, 0f ), new( 1f, 0.5f ) ) );
	private static readonly Lazy<Curve> ImportedSparkEnergyOverLife = new( () => VfxCurves.Linear( new( 0f, 1f ), new( 0.85f, 1f ), new( 1f, 0f ) ) );
	private static readonly Lazy<Curve> ImportedAtlasFrameOverLife = new( () => VfxCurves.Linear( new( 0f, 0f ), new( 1f, 31f ) ) );

}
