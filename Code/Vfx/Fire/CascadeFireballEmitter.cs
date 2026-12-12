using System;
using System.Buffers;

namespace Shura;

[Title( "Cascade Fireball Emitter" ), Category( "Shura / VFX / Cascade" )]
public sealed class CascadeFireballEmitter : VfxReviewEffect
{
	public enum LayerKind { Aura, Trail, DustLine, Smoke, FireDust }

	/// <summary>Choisit la couche de la boule de feu et ses courbes de simulation. Le matériau et le modèle doivent lui correspondre.</summary>
	[Property] public LayerKind Layer { get; set; }
	/// <summary>Matériau utilisé pour rendre les sprites ou la coque de cette couche.</summary>
	[Property] public Material ParticleMaterial { get; set; }
	/// <summary>Modèle utilisé par les couches maillées Aura et Trail.</summary>
	[Property] public Model ParticleModel { get; set; }
	/// <summary>Multiplie l’opacité de la fumée et des coques Aura et Trail.</summary>
	[Property] public float Alpha { get; set; } = 1f;
	/// <summary>Distance parcourue entre deux naissances de particules, en cm. 0 coupe l’émission liée au déplacement.</summary>
	[Property] public float DistancePerParticleCm { get; set; }
	/// <summary>Décalage le long de la trajectoire, en cm. Une valeur positive recule la naissance des particules.</summary>
	[Property, Title( "Spawn Rear Offset (cm)" ), ShowIf( nameof( HasSpriteSpawnOffset ), true )]
	public float SpawnRearOffsetCm { get; set; }
	/// <summary>Activé, la fumée déjà émise reste derrière le projectile. Désactivé, elle suit son repère.</summary>
	[Property] public bool SmokeInWorldSpace { get; set; }
	/// <summary>Règle la luminosité du matériau partagé des flammes ou des étincelles. Les valeurs élevées sont atténuées par le shader.</summary>
	[Property, ShowIf( nameof( UsesFireEmission ), true )]
	public float FireEmissionIntensity { get; set; } = 136.888626f;

	/// <summary>Multiplie le débit par seconde et par distance parcourue. 1 garde le débit d’origine, 0 coupe l’émission.</summary>
	[Property, Group( "Emission" ), ShowIf( nameof( HasSpriteSpawnOffset ), true )] public float SpawnRateScale { get; set; } = 1f;
	/// <summary>Durée d’émission en secondes. À 0, l’émetteur reste actif jusqu’à l’arrêt par son porteur.</summary>
	[Property, Group( "Emission" )] public float EmissionDuration { get; set; }
	/// <summary>Décale la naissance de la couche sur les axes locaux de l’émetteur, en cm.</summary>
	[Property, Group( "Emission" )] public Vector3 SpawnOffsetCm { get; set; }
	/// <summary>Multiplie la dispersion de naissance d’origine. 1 la conserve, 0 concentre les naissances.</summary>
	[Property, Group( "Emission" ), ShowIf( nameof( HasSpriteSpawnOffset ), true )] public float SpawnSpreadScale { get; set; } = 1f;
	/// <summary>Ajoute une dispersion dans une sphère de ce diamètre, en cm. 0 garde la répartition existante.</summary>
	[Property, Group( "Emission" ), ShowIf( nameof( HasSpriteSpawnOffset ), true )] public float ExtraSpawnDiameterCm { get; set; }
	/// <summary>Multiplie la vitesse initiale. 1 conserve la vitesse d’origine, 0 annule l’élan initial.</summary>
	[Property, Group( "Motion" ), ShowIf( nameof( HasSpriteSpawnOffset ), true )] public float SpeedScale { get; set; } = 1f;
	/// <summary>Multiplie la durée de vie de chaque particule, fondu compris. 1 conserve la durée d’origine.</summary>
	[Property, Group( "Motion" ), ShowIf( nameof( HasSpriteSpawnOffset ), true )] public float LifetimeScale { get; set; } = 1f;
	/// <summary>Multiplie la largeur et la hauteur des sprites, ou les trois dimensions des coques maillées.</summary>
	[Property, Group( "Appearance" )] public Vector3 SizeScale { get; set; } = Vector3.One;

	/// <summary>Débit de référence par seconde, avant Spawn Rate Scale. Se combine avec les naissances par distance.</summary>
	[Property, Group( "Emission" ), ShowIf( nameof( HasSpriteSpawnOffset ), true )] public float SpawnRate
	{
		get => _spawnRate ?? (Layer switch { LayerKind.Smoke => 30f, LayerKind.FireDust => 15f, _ => 0f });
		set => _spawnRate = value;
	}
	/// <summary>Bornes du tirage de durée de vie, en secondes, avant Lifetime Scale.</summary>
	[Property, Group( "Motion" ), ShowIf( nameof( HasSpriteSpawnOffset ), true )] public Vector2 LifetimeRangeSeconds
	{
		get => _lifetimeRangeSeconds ?? (Layer switch { LayerKind.Smoke => new( 0.5f, 0.8f ), LayerKind.FireDust => new( 0.15f, 0.4f ), _ => new( 0.08f, 0.25f ) });
		set => _lifetimeRangeSeconds = value;
	}
	/// <summary>Dimensions minimales des sprites, en cm, avant Size Scale.</summary>
	[Property, Group( "Appearance" ), ShowIf( nameof( HasSpriteSpawnOffset ), true )] public Vector2 SizeMinCm
	{
		get => _sizeMinCm ?? (Layer switch { LayerKind.Smoke => new( 130 ), LayerKind.FireDust => new( 120 ), _ => new( 1, 20 ) });
		set => _sizeMinCm = value;
	}
	/// <summary>Dimensions maximales des sprites, en cm, avant Size Scale.</summary>
	[Property, Group( "Appearance" ), ShowIf( nameof( HasSpriteSpawnOffset ), true )] public Vector2 SizeMaxCm
	{
		get => _sizeMaxCm ?? (Layer switch { LayerKind.Smoke => new( 220 ), LayerKind.FireDust => new( 230 ), _ => new( 5, 150 ) });
		set => _sizeMaxCm = value;
	}
	/// <summary>Centre de naissance de référence en cm. Spawn Offset Cm et Spawn Rear Offset Cm s’y ajoutent.</summary>
	[Property, Group( "Emission" ), ShowIf( nameof( HasSpriteSpawnOffset ), true )] public Vector3 SpawnCenterOffsetCm
	{
		get => _spawnCenterOffsetCm ?? (Layer switch { LayerKind.Smoke => new( 20, 0, 0 ), LayerKind.DustLine => new( 100, 0, 0 ), _ => Vector3.Zero });
		set => _spawnCenterOffsetCm = value;
	}
	/// <summary>Rayon extérieur de naissance, en cm, avant Spawn Spread Scale.</summary>
	[Property, Group( "Emission" ), ShowIf( nameof( HasSpriteSpawnOffset ), true )] public float SpawnRadiusCm
	{
		get => _spawnRadiusCm ?? (Layer switch { LayerKind.Smoke => 10f, LayerKind.DustLine => 60f, _ => 50f });
		set => _spawnRadiusCm = value;
	}
	/// <summary>Deux bornes de vitesse le long de l’axe avant, en cm/s, avant Speed Scale. Une valeur négative repousse vers l’arrière.</summary>
	[Property, Group( "Motion" ), ShowIf( nameof( HasSpriteSpawnOffset ), true )] public Vector2 ForwardSpeedRangeCm
	{
		get => _forwardSpeedRangeCm ?? (Layer switch { LayerKind.Smoke => new( -170, -80 ), LayerKind.FireDust => new( -450, -150 ), _ => new( -600, -150 ) });
		set => _forwardSpeedRangeCm = value;
	}
	/// <summary>Borne haute du facteur appliqué au décalage radial de naissance pour ajouter une vitesse vers l’extérieur.</summary>
	[Property, Group( "Motion" ), ShowIf( nameof( HasRadialVelocity ), true )] public float RadialSpeedFactor
	{
		get => _radialSpeedFactor ?? (Layer == LayerKind.FireDust ? 1f : 0.1f);
		set => _radialSpeedFactor = value;
	}
	/// <summary>Dimensions relatives du maillage avant Size Scale et l’échelle de l’instance.</summary>
	[Property, Group( "Appearance" ), ShowIf( nameof( HasMesh ), true )] public Vector3 MeshBaseScale
	{
		get => _meshBaseScale ?? (Layer == LayerKind.Aura ? new( 8, 8, 11 ) : new( 7, 7, 11 ));
		set => _meshBaseScale = value;
	}
	/// <summary>Rayon intérieur de naissance des flammes, en cm.</summary>
	[Property, Group( "Emission" ), ShowIf( nameof( IsFireDust ), true )] public float MinimumFireDustSpawnRadiusCm { get; set; } = 30f;
	/// <summary>Variation aléatoire du point de naissance des flammes sur leur axe avant, en cm.</summary>
	[Property, Group( "Emission" ), ShowIf( nameof( IsFireDust ), true )] public Vector2 FireDustAxialSpawnRangeCm { get; set; } = new( -50, 0 );

	private float? _spawnRate;
	private Vector2? _lifetimeRangeSeconds;
	private Vector2? _sizeMinCm;
	private Vector2? _sizeMaxCm;
	private Vector3? _spawnCenterOffsetCm;
	private float? _spawnRadiusCm;
	private Vector2? _forwardSpeedRangeCm;
	private float? _radialSpeedFactor;
	private Vector3? _meshBaseScale;

	private const float InchesPerCentimeter = 1f / 2.54f;
	private const float StepTime = 1f / (PreviewFramesPerSecond * 2);
	private const float PreviewFlightTime = 1.25f;
	private const float PreviewDistance = 122f;
	private const int MaxParticles = 256;
	private static readonly Vector3 SourceFireColor = new( 800f, 127.385857f, 0f );
	internal static readonly BBox DefaultRenderBounds = new( -Vector3.One * 512f, Vector3.One * 512f );
	// Cascade Init Mesh Rotation is (roll, pitch, yaw) in turns. Reflect Y for the s&box basis.
	// Mesh +Z maps to emitter -X, leaving the hemisphere's closed tip toward flight (+X).
	private static readonly Rotation MeshRotation = Rotation.From( new Angles( 0f, -90f, 90f ) );

	private readonly List<Particle> _particles = [];
	private SceneCustomObject _renderer;
	private SceneModel _mesh;
	private volatile MeshFrame _meshFrame;
	private Random _random;
	private volatile SpriteFrame _drawFrame;
	private Transform _pose;
	private Transform _previousInputPose;
	private float _remainder;
	private float _stopTime;
	private float _distanceCredit;
	private float _previewMaterialStart;
	private int _emittedByTime;
	private int _step;
	private int _seed;
	private bool _ready;
	private bool _usesSmokeFlipbook;
	private bool _usesSharedFireMaterial;

	/// <summary>Opacité relative du sprite au cours de sa vie. L’axe horizontal représente la progression de 0 à 1.</summary>
	[Property, Group( "Curves" ), ShowIf( nameof( HasSpriteSpawnOffset ), true )] public Curve OpacityOverLife
	{
		get => _opacityOverLife ?? (Layer switch { LayerKind.Smoke => ImportedSmokeOpacity.Value, LayerKind.FireDust => ImportedFireOpacity.Value, _ => ImportedLineOpacity.Value });
		set => _opacityOverLife = value;
	}
	private Curve? _opacityOverLife;
	/// <summary>Échelle relative du sprite de flamme ou de fumée au cours de sa vie. L’axe horizontal représente la progression de 0 à 1.</summary>
	[Property, Group( "Curves" ), ShowIf( nameof( HasUniformSizeCurve ), true )] public Curve SizeOverLife
	{
		get => _sizeOverLife ?? (Layer == LayerKind.Smoke ? ImportedSmokeSize.Value : ImportedFireSize.Value);
		set => _sizeOverLife = value;
	}
	private Curve? _sizeOverLife;
	/// <summary>Largeur relative de l’étincelle au cours de sa vie. L’axe horizontal représente la progression de 0 à 1.</summary>
	[Property, Group( "Curves" ), ShowIf( nameof( IsDustLine ), true )] public Curve SparkWidthOverLife { get; set; } = ImportedSparkWidthOverLife.Value;
	/// <summary>Longueur relative de l’étincelle au cours de sa vie. L’axe horizontal représente la progression de 0 à 1.</summary>
	[Property, Group( "Curves" ), ShowIf( nameof( IsDustLine ), true )] public Curve SparkLengthOverLife { get; set; } = ImportedSparkLengthOverLife.Value;
	/// <summary>Énergie relative du canal rouge du profil importé. L’axe horizontal représente la progression de 0 à 1.</summary>
	[Property, Group( "Curves" ), ShowIf( nameof( IsDustLine ), true )] public Curve SparkRedOverLife { get; set; } = ImportedSparkRedOverLife.Value;
	/// <summary>Énergie relative du canal vert du profil importé. L’axe horizontal représente la progression de 0 à 1.</summary>
	[Property, Group( "Curves" ), ShowIf( nameof( IsDustLine ), true )] public Curve SparkGreenOverLife { get; set; } = ImportedSparkGreenOverLife.Value;
	/// <summary>Énergie relative du canal bleu du profil importé. L’axe horizontal représente la progression de 0 à 1.</summary>
	[Property, Group( "Curves" ), ShowIf( nameof( IsDustLine ), true )] public Curve SparkBlueOverLife { get; set; } = ImportedSparkBlueOverLife.Value;

	public bool IsDustLine => Layer == LayerKind.DustLine;
	public bool HasUniformSizeCurve => Layer is LayerKind.FireDust or LayerKind.Smoke;
	public bool HasMesh => Layer is LayerKind.Aura or LayerKind.Trail;
	public bool IsFireDust => Layer == LayerKind.FireDust;
	public bool HasRadialVelocity => Layer is LayerKind.FireDust or LayerKind.DustLine;
	public bool HasSpriteSpawnOffset => Layer is LayerKind.Smoke or LayerKind.FireDust or LayerKind.DustLine;
	private float Elapsed => _step * StepTime;
	private float ParticleLifetimeScale => Math.Clamp( LifetimeScale, 0.01f, 20f );
	public bool UsesFireEmission => ParticleMaterial is not null && (Layer switch
	{
		LayerKind.FireDust => ParticleMaterial.GetFeature( "F_FLIPBOOK" ) > 0,
		LayerKind.DustLine => ParticleMaterial.GetFeature( "F_ELECTRIC" ) > 0,
		_ => false
	});
	private float Tail => HasMesh ? 0f : Math.Max( 0.01f, Math.Max( LifetimeRangeSeconds.x, LifetimeRangeSeconds.y ) );
	private float RuntimeEmissionDuration => EmissionDuration > 0f ? EmissionDuration : float.PositiveInfinity;
	private float PreviewEmissionDuration => Math.Min( PreviewFlightTime, RuntimeEmissionDuration );

	internal override bool IsPreviewReady => ManualPreview && _ready;
	internal override int PreviewFrame => _step / 2;
	internal override int PreviewEndFrame => (int)MathF.Ceiling( (PreviewEmissionDuration + Tail * ParticleLifetimeScale) * PreviewFramesPerSecond );

	protected override void OnEnabled()
	{
		if ( HasMesh )
		{
			if ( ParticleModel is null || ParticleMaterial is null )
			{
				Enabled = false;
				return;
			}
			_mesh = new SceneModel( Scene.SceneWorld, ParticleModel, WorldTransform );
			_mesh.SetMaterialOverride( ParticleMaterial );
			// The mesh is submitted explicitly in the same pass as the sprites.
			_mesh.RenderingEnabled = false;
		}
		else if ( ParticleMaterial is null )
		{
			Enabled = false;
			return;
		}
		var group = GameObject.Parent?.Components.Get<CascadeFireballRenderGroup>( FindMode.EverythingInSelf );
		if ( !group.IsValid() )
			_renderer = CreateTranslucentRenderer( Scene, WorldPosition, DrawLayer );
		_usesSmokeFlipbook = Layer == LayerKind.Smoke && ParticleMaterial.GetFeature( "F_SMOKE_FLIPBOOK" ) > 0;
		_usesSharedFireMaterial = UsesFireEmission;
		_ready = true;
		RestartPreview();
	}

	protected override void OnDisabled()
	{
		_ready = false;
		_drawFrame = null;
		_meshFrame = null;
		_renderer?.Delete();
		_renderer = null;
		_mesh?.Delete();
		_mesh = null;
		_particles.Clear();
	}

	protected override void OnUpdate()
	{
		if ( ManualPreview || !_ready )
			return;

		var delta = Time.Delta;
		if ( delta <= 0f )
			return;

		var carried = _remainder;
		var target = WorldTransform;
		_remainder += delta;
		var count = (int)(_remainder / StepTime);
		for ( var i = 1; i <= count; i++ )
		{
			var fraction = Math.Clamp( (i * StepTime - carried) / delta, 0f, 1f );
			Advance( global::Transform.Lerp( _previousInputPose, target, fraction, true ) );
		}
		_remainder -= count * StepTime;
		if ( Elapsed >= _stopTime && _particles.Count == 0 )
		{
			GameObject.Destroy();
			return;
		}
		_previousInputPose = target;
		PublishFrame();
	}

	public override void StopEmission()
	{
		_stopTime = Math.Min( _stopTime, Elapsed );
		_meshFrame = null;
	}

	internal override void RestartPreview()
	{
		_seed = NextPlaybackSeed();
		_previewMaterialStart = Time.Now;
		ResetTimeline();
	}

	internal override void BeginNextPreviewCycle() => RestartPreview();

	internal override void SeekPreview( int frame )
	{
		if ( !IsPreviewReady )
			return;
		var target = Math.Clamp( frame, 0, PreviewEndFrame ) * 2;
		if ( target < _step )
			ResetTimeline();
		while ( _step < target )
			Advance( PreviewPose( Elapsed + StepTime ) );
		PublishFrame();
	}

	private void ResetTimeline()
	{
		_particles.Clear();
		_step = 0;
		_remainder = 0;
		_emittedByTime = 0;
		_distanceCredit = 0;
		_stopTime = ManualPreview ? PreviewEmissionDuration : RuntimeEmissionDuration;
		_random = new Random( _seed );
		_pose = ManualPreview ? PreviewPose( 0 ) : WorldTransform;
		_previousInputPose = _pose;
		PublishFrame();
	}

	private Transform PreviewPose( float time )
	{
		var anchor = WorldTransform;
		var rotation = anchor.Rotation * Rotation.FromYaw( 90f );
		var fraction = Math.Clamp( time / PreviewFlightTime, 0f, 1f ) - 0.5f;
		return new Transform( anchor.Position + rotation.Forward * (fraction * PreviewDistance), rotation, anchor.Scale );
	}

	private void Advance( Transform target )
	{
		var stepStart = Elapsed;
		_step++;
		_particles.RemoveAll( p => Elapsed - p.Birth >= p.Lifetime );

		if ( !HasMesh && stepStart < _stopTime )
		{
			var until = Math.Min( Elapsed, _stopTime );
			var fraction = (until - stepStart) / StepTime;
			var spawnPose = global::Transform.Lerp( _pose, target, fraction, true );
			EmitByTime( stepStart, until, target );
			EmitByDistance( stepStart, until, spawnPose );
		}
		_pose = target;
	}

	private void EmitByTime( float stepStart, float until, Transform target )
	{
		var rate = Math.Clamp( SpawnRate, 0f, MaxParticles / StepTime ) * Math.Clamp( SpawnRateScale, 0f, 20f );
		var expected = (int)(rate * until);
		while ( _emittedByTime < expected )
		{
			var birth = ++_emittedByTime / rate;
			var pose = global::Transform.Lerp( _pose, target, Math.Clamp( (birth - stepStart) / StepTime, 0f, 1f ), true );
			EmitSprite( birth, pose );
		}
	}

	private void EmitByDistance( float stepStart, float until, Transform target )
	{
		var density = Math.Clamp( SpawnRateScale, 0f, 20f );
		if ( DistancePerParticleCm <= 0f || density <= 0f )
			return;

		var traveled = _pose.Position.Distance( target.Position ) / (DistancePerParticleCm * InchesPerCentimeter) * density;
		var total = _distanceCredit + traveled;
		var count = MathF.Floor( total );
		var distanceBirths = (int)Math.Min( count, MaxParticles );
		for ( var i = 1; i <= distanceBirths; i++ )
		{
			var fraction = (i - _distanceCredit) / traveled;
			EmitSprite( stepStart + fraction * (until - stepStart), global::Transform.Lerp( _pose, target, fraction, true ) );
		}
		_distanceCredit = total - count;
	}

	private void EmitSprite( float birth, Transform pose )
	{
		if ( _particles.Count >= MaxParticles )
			return;
		var dynamic = new Vector4( Sample( 1, 3 ), Sample( 0, 1 ), Sample( 0, 1 ), Sample( 1, 1.5f ) );
		var spawnOffset = SpawnCenterOffsetCm + SpawnOffsetCm - Vector3.Forward * SpawnRearOffsetCm
			+ VfxSpawnVolume.SampleSphere( _random, ExtraSpawnDiameterCm );
		var spread = Math.Max( 0f, SpawnSpreadScale );
		var speed = Math.Max( 0f, SpeedScale );
		var sizeScale = new Vector2( Math.Max( 0f, SizeScale.x ), Math.Max( 0f, SizeScale.y ) );
		if ( Layer == LayerKind.Smoke )
		{
			var size = Vector2.Lerp( SizeMinCm, SizeMaxCm, _random.NextSingle() ) * InchesPerCentimeter;
			var position = (SphereOffset( SpawnRadiusCm ) * spread + spawnOffset) * InchesPerCentimeter;
			var velocity = Vector3.Forward * (Sample( ForwardSpeedRangeCm.x, ForwardSpeedRangeCm.y ) * InchesPerCentimeter * speed);
			if ( SmokeInWorldSpace )
			{
				position = pose.PointToWorld( position );
				velocity = pose.Rotation * (velocity * pose.Scale);
			}
			_particles.Add( new Particle( position, velocity, birth, SampleLifetime(),
				size * sizeScale, Sample( 0, 360 ), Sample( 3, 8 ),
				new Vector4( Sample( -0.7f, 0.7f ), Sample( -0.6f, 0.6f ), Sample( 0.4f, 1 ), Sample( 0.4f, 2 ) ) ) );
			return;
		}

		if ( Layer == LayerKind.FireDust )
		{
			var offset = SphereOffset( Sample( MinimumFireDustSpawnRadiusCm, SpawnRadiusCm ), surfaceOnly: true );
			var position = pose.PointToWorld( ((offset + Vector3.Forward * Sample( FireDustAxialSpawnRangeCm.x, FireDustAxialSpawnRangeCm.y )) * spread + spawnOffset) * InchesPerCentimeter );
			var localVelocity = offset * Sample( 0, RadialSpeedFactor ) + Vector3.Forward * Sample( ForwardSpeedRangeCm.x, ForwardSpeedRangeCm.y );
			var velocity = pose.Rotation * (localVelocity * pose.Scale);
			_particles.Add( new Particle( position, velocity * (InchesPerCentimeter * speed), birth, SampleLifetime(),
				new Vector2( Sample( SizeMinCm.x, SizeMaxCm.x ), Sample( SizeMinCm.y, SizeMaxCm.y ) ) * InchesPerCentimeter * sizeScale, Sample( -36, 36 ), 1f, dynamic ) );
			return;
		}

		var lineOffset = SphereOffset( SpawnRadiusCm );
		var linePosition = pose.PointToWorld( (lineOffset * spread + spawnOffset) * InchesPerCentimeter );
		var localLineVelocity = lineOffset * Sample( 0, RadialSpeedFactor ) + Vector3.Forward * Sample( ForwardSpeedRangeCm.x, ForwardSpeedRangeCm.y );
		var lineVelocity = pose.Rotation * (localLineVelocity * pose.Scale);
		_particles.Add( new Particle( linePosition, lineVelocity * (InchesPerCentimeter * speed), birth, SampleLifetime(),
			new Vector2( Sample( SizeMinCm.x, SizeMaxCm.x ), Sample( SizeMinCm.y, SizeMaxCm.y ) ) * InchesPerCentimeter * sizeScale, 0, 0.1f, dynamic ) );
	}

	private void PublishFrame()
	{
		// The source materials use world Time nodes. A paused or rewound preview keeps its starting phase.
		var materialTime = ManualPreview ? _previewMaterialStart + Elapsed : Time.Now;
		if ( _mesh is not null )
		{
			if ( Elapsed < _stopTime )
			{
				var scale = MeshBaseScale;
				var transform = new Transform( _pose.PointToWorld( SpawnOffsetCm * InchesPerCentimeter ), _pose.Rotation * MeshRotation, _pose.Scale * scale * SizeScale );
				_mesh.Transform = transform;
				_mesh.Attributes.Set( "CascadeTime", materialTime );
				_mesh.Attributes.Set( "CascadeAlpha", Alpha );
				_meshFrame = new MeshFrame( transform );
			}
			else
				_meshFrame = null;
		}
		if ( !HasMesh )
			_drawFrame = new SpriteFrame( _particles.ToArray(), _pose, Elapsed, materialTime );
		if ( _renderer is not null )
		{
			_renderer.Position = _pose.Position;
			_renderer.LocalBounds = IncludeLayerBounds( DefaultRenderBounds, _pose.Position );
		}
	}

	internal BBox IncludeLayerBounds( BBox bounds, Vector3 origin )
	{
		if ( _meshFrame is { } mesh )
			return IncludeBounds( bounds, mesh.Pose.Position - origin, MeshExtent( ParticleModel, mesh.Pose ) );
		if ( _drawFrame is not { } frame )
			return bounds;

		foreach ( var particle in frame.Particles )
		{
			var position = particle.Position + particle.Velocity * (frame.Time - particle.Birth);
			if ( Layer == LayerKind.Smoke && !SmokeInWorldSpace )
				position = frame.Pose.PointToWorld( position );
			// Cover the shader-facing quad, its size curve and the stretched spark's offset.
			bounds = IncludeBounds( bounds, position - origin, particle.Size.Length * 4f );
		}
		return bounds;
	}

	internal static float MeshExtent( Model model, Transform pose )
	{
		var bounds = model.Bounds;
		var extent = Vector3.Max( -bounds.Mins, bounds.Maxs );
		return (extent * pose.Scale).Length;
	}

	internal static BBox IncludeBounds( BBox bounds, Vector3 center, float radius )
	{
		var extent = Vector3.One * radius;
		return new BBox( Vector3.Min( bounds.Mins, center - extent ), Vector3.Max( bounds.Maxs, center + extent ) );
	}

	internal static SceneCustomObject CreateTranslucentRenderer( Scene scene, Vector3 origin, Action draw )
	{
		var renderer = new SceneCustomObject( scene.SceneWorld );
		renderer.Position = origin;
		renderer.LocalBounds = DefaultRenderBounds;
		renderer.Flags.IsOpaque = false;
		renderer.Flags.IsTranslucent = true;
		renderer.Flags.CastShadows = false;
		renderer.RenderOverride = _ => draw();
		return renderer;
	}

	internal void DrawLayer()
	{
		var mesh = _mesh;
		var meshFrame = _meshFrame;
		if ( mesh.IsValid() && meshFrame is not null )
			DrawParticleModel( mesh, meshFrame.Pose, ParticleMaterial );
		else
			DrawSprites();
	}

	internal static void DrawParticleModel( SceneModel mesh, Transform pose, Material material )
	{
		// Borealis' model draw forwards the particle's render attributes.
		var materials = mesh.Model.Materials;
		if ( materials.Length == 1 && materials[0] == material )
			Graphics.DrawModel( mesh.Model, pose, mesh.Attributes );
		else
			Graphics.Render( mesh, pose, null, material );
	}

	private void DrawSprites()
	{
		var frame = _drawFrame;
		if ( frame is null || frame.Particles.Length == 0 )
			return;
		var vertices = ArrayPool<Vertex>.Shared.Rent( frame.Particles.Length * 6 );
		var attributes = VfxRenderAttributePool.Rent();
		try
		{
			var count = 0;
			foreach ( var p in frame.Particles )
				WriteQuad( frame, p, vertices, ref count );
			if ( count > 0 )
			{
				attributes.Set( "CascadeTime", frame.MaterialTime );
				if ( _usesSharedFireMaterial )
				{
					attributes.Set( "ParticleIntensity", FireEmissionIntensity );
					attributes.Set( "ParticleTime", frame.MaterialTime );
					attributes.Set( "ParticleFadeBound", 1f );
				}
				Graphics.Draw( vertices.AsSpan( 0, count ), count, ParticleMaterial, attributes, Graphics.PrimitiveType.Triangles );
			}
		}
		finally
		{
			VfxRenderAttributePool.Return( attributes );
			ArrayPool<Vertex>.Shared.Return( vertices );
		}
	}

	private void WriteQuad( SpriteFrame frame, Particle p, Vertex[] vertices, ref int count )
	{
		var seconds = frame.Time - p.Birth;
		var age = Math.Clamp( seconds / p.Lifetime, 0f, 1f );
		var position = p.Position + p.Velocity * seconds;
		var size = p.Size;
		var alpha = p.Alpha;
		var color = SourceFireColor;
		if ( Layer == LayerKind.Smoke )
		{
			if ( !SmokeInWorldSpace )
				position = frame.Pose.PointToWorld( position );
			size *= SizeOverLife.Evaluate( age );
			color = Vector3.Zero;
			alpha *= OpacityOverLife.Evaluate( age ) * Alpha;
		}
		else if ( Layer == LayerKind.FireDust )
		{
			size *= SizeOverLife.Evaluate( age );
			color *= Vector3.Lerp( Vector3.One, new Vector3( 0.09f, 0.089297f, 0.078726f ), age );
			alpha *= OpacityOverLife.Evaluate( age );
		}
		else
		{
			var speedScale = Vector2.Min( new Vector2( Math.Max( 1f, p.Velocity.Length / InchesPerCentimeter ) ), new Vector2( 0.5f, 2f ) );
			size *= new Vector2( SparkWidthOverLife.Evaluate( age ), SparkLengthOverLife.Evaluate( age ) ) * speedScale;
			color = new Vector3( 1.267f, 2f, 1.577f ) * new Vector3( SparkRedOverLife.Evaluate( age ), SparkGreenOverLife.Evaluate( age ), SparkBlueOverLife.Evaluate( age ) );
			alpha *= OpacityOverLife.Evaluate( age );
		}
		if ( alpha <= 0f || size.x <= 0f || size.y <= 0f )
			return;

		var view = Graphics.CameraRotation;
		var rotation = Rotation.FromAxis( -view.Forward, p.Roll );
		var up = rotation * view.Up;
		var right = rotation * view.Right;
		if ( Layer == LayerKind.DustLine )
		{
			if ( p.Velocity.LengthSquared > 0.001f )
			{
				// PSA_Velocity uses the travel direction for the full length, including depth.
				up = p.Velocity.Normal;
				var cameraDirection = (Graphics.CameraPosition - position).Normal;
				var side = Vector3.Cross( up, cameraDirection );
				right = side.LengthSquared > 0.001f ? side.Normal : view.Right;
			}
			position += up * (size.y * 0.5f);
		}

		var energy = Math.Max( color.x, Math.Max( color.y, color.z ) );
		var gain = Math.Max( 1f, energy );
		var tint = new Color32( (byte)(color.x / gain * 255f), (byte)(color.y / gain * 255f),
			(byte)(color.z / gain * 255f), 255 );
		right *= size.x * 0.5f;
		up *= size.y * 0.5f;
		var dynamics = _usesSmokeFlipbook ? new Vector4( age, 0f, 0f, 0f ) : p.Dynamics;
		if ( _usesSharedFireMaterial )
		{
			var isSpark = Layer == LayerKind.DustLine;
			// Spark squares its alpha, so pass the square root to retain the shape of the Cascade fade.
			if ( isSpark )
				alpha = MathF.Sqrt( alpha / p.Alpha );
			dynamics = new Vector4( 0f, energy / (isSpark ? 4f : SourceFireColor.x), 0f, seconds );
			// The shared vertex layout uses this slot for the flipbook phase and spark noise offset.
			gain = isSpark ? p.Dynamics.y : 0.5f + 0.7f * p.Dynamics.y;
		}
		Vertex Corner( Vector3 offset, float u, float v ) => new( position + offset )
		{
			Color = tint, TexCoord0 = new Vector4( u, v, alpha, gain ), TexCoord1 = dynamics
		};
		var topLeft = Corner( up - right, 0, 0 );
		var topRight = Corner( up + right, 1, 0 );
		var bottomLeft = Corner( -up - right, 0, 1 );
		vertices[count++] = topLeft;
		vertices[count++] = topRight;
		vertices[count++] = bottomLeft;
		vertices[count++] = bottomLeft;
		vertices[count++] = topRight;
		vertices[count++] = Corner( -up + right, 1, 1 );
	}

	private float SampleLifetime() => Math.Max( 0.01f, Sample( LifetimeRangeSeconds.x, LifetimeRangeSeconds.y ) ) * ParticleLifetimeScale;

	private float Sample( float first, float last ) => first + (last - first) * _random.NextSingle();

	private Vector3 SphereOffset( float radius, bool surfaceOnly = false )
	{
		// Cascade clips the sampled box vector to the radius, and normalizes it for Surface Only.
		var sample = new Vector3( Sample( -1, 1 ), Sample( -1, 1 ), Sample( -1, 1 ) );
		return (surfaceOnly ? sample.Normal : sample / Math.Max( 1f, sample.Length )) * radius;
	}

	private readonly record struct Particle( Vector3 Position, Vector3 Velocity, float Birth, float Lifetime,
		Vector2 Size, float Roll, float Alpha, Vector4 Dynamics );
	private sealed record MeshFrame( Transform Pose );
	private sealed record SpriteFrame( Particle[] Particles, Transform Pose, float Time, float MaterialTime );
	private static readonly Lazy<Curve> ImportedSmokeOpacity = new( () => VfxCurves.FromSamples( CascadeFireballCurves.SmokeAlpha ) );
	private static readonly Lazy<Curve> ImportedFireOpacity = new( () => VfxCurves.FromSamples( CascadeFireballCurves.FireAlpha ) );
	private static readonly Lazy<Curve> ImportedLineOpacity = new( () => VfxCurves.FromSamples( CascadeFireballCurves.LineAlpha ) );
	private static readonly Lazy<Curve> ImportedSmokeSize = new( () => VfxCurves.Linear( new( 0f, 0.3f ), new( 0.3f, 1f ), new( 1f, 1f ) ) );
	private static readonly Lazy<Curve> ImportedFireSize = new( () => VfxCurves.Linear( new( 0f, 1f ), new( 0.2f, 1f ), new( 1f, 0.3f ) ) );
	private static readonly Lazy<Curve> ImportedSparkWidthOverLife = new( () => VfxCurves.FromSamples( CascadeFireballCurves.LineSize, 3, 0 ) );
	private static readonly Lazy<Curve> ImportedSparkLengthOverLife = new( () => VfxCurves.FromSamples( CascadeFireballCurves.LineSize, 3, 1 ) );
	private static readonly Lazy<Curve> ImportedSparkRedOverLife = new( () => VfxCurves.FromSamples( CascadeFireballCurves.LineColor, 3, 0 ) );
	private static readonly Lazy<Curve> ImportedSparkGreenOverLife = new( () => VfxCurves.FromSamples( CascadeFireballCurves.LineColor, 3, 1 ) );
	private static readonly Lazy<Curve> ImportedSparkBlueOverLife = new( () => VfxCurves.FromSamples( CascadeFireballCurves.LineColor, 3, 2 ) );

}
