using System;

namespace Shura;

public abstract class WaterSpriteEmitter : NiagaraTimedEmitter
{
	protected enum SpriteLayer { Drop, Splash, Flare, Spark }
	protected abstract SpriteLayer Layer { get; }

	/// <summary>Matériau qui dessine le sprite de chaque particule.</summary>
	[Property] public Material SpriteMaterial { get; set; }
	/// <summary>Couleur HDR de référence utilisée par le matériau. La palette de l’élément fournit les teintes finales.</summary>
	[Property] public Vector3 SourceColor { get; set; } = new( 1.40539f, 2.86434f, 7.54327f );
	/// <summary>Multiplie la luminosité émise. 1 conserve la luminosité de référence.</summary>
	[Property] public float Brightness { get; set; } = 1f;
	/// <summary>Multiplie l’opacité sur toute la courbe de vie. 0 rend les particules transparentes.</summary>
	[Property] public float AlphaScale { get; set; } = 1f;
	/// <summary>Durée de vie de référence, en secondes. Minimum Lifetime Scale règle sa variation d’une particule à l’autre.</summary>
	[Property] public float Lifetime { get; set; } = 1f;
	/// <summary>Borne du tirage du multiplicateur de durée de vie. 0,5 donne des durées comprises entre la moitié et la totalité.</summary>
	[Property] public float MinimumLifetimeScale { get; set; } = 1f;
	/// <summary>Première borne de largeur et de hauteur au tirage de la taille des sprites, en cm.</summary>
	[Property] public Vector2 SizeMinCm { get; set; } = new( 25, 35 );
	/// <summary>Seconde borne de largeur et de hauteur au tirage de la taille des sprites, en cm.</summary>
	[Property] public Vector2 SizeMaxCm { get; set; } = new( 44, 45 );
	/// <summary>Nombre de particules émises par seconde, en plus du burst initial. 0 coupe le débit continu.</summary>
	[Property] public float SpawnRate { get; set; }
	/// <summary>Distance parcourue entre deux naissances, en cm. 0 coupe les naissances liées au déplacement.</summary>
	[Property] public float SpawnSpacingCm { get; set; }
	/// <summary>Nombre de particules émises d’un coup, à l’activation ou à chaque répétition du burst.</summary>
	[Property] public int BurstCount { get; set; }
	/// <summary>Temps entre deux bursts, en secondes. 0 garde le burst initial.</summary>
	[Property] public float BurstInterval { get; set; }
	/// <summary>Deux bornes du tirage de la vitesse initiale dans le cône, en cm/s.</summary>
	[Property] public Vector2 SpeedRangeCm { get; set; }
	/// <summary>Ouverture totale du cône de départ, en degrés. 0 concentre le jet, 360 ouvre toutes les directions.</summary>
	[Property] public float ConeAngle { get; set; } = 360f;
	/// <summary>Axe central du cône de départ, dans le repère importé. La dispersion plane utilise l’axe avant de l’effet.</summary>
	[Property] public Vector3 ConeAxis { get; set; } = Vector3.Up;
	/// <summary>Accélération verticale de base, en cm/s². Une valeur négative fait tomber les particules.</summary>
	[Property] public float GravityCm { get; set; }
	/// <summary>Variation aléatoire ajoutée à Gravity Cm au départ, en cm/s².</summary>
	[Property] public float GravityVariationCm { get; set; }
	/// <summary>Deux bornes du tirage du freinage. Une valeur haute ralentit plus vite les particules.</summary>
	[Property] public Vector2 DragRange { get; set; }
	/// <summary>Règle la finesse des variations du champ de turbulence.</summary>
	[Property] public float CurlFrequency { get; set; }
	/// <summary>Force appliquée par le champ de turbulence. 0 coupe cette déviation.</summary>
	[Property] public float CurlStrength { get; set; }
	/// <summary>Décalage du point de naissance, en cm, dans le repère local de la source importée.</summary>
	[Property] public Vector3 OffsetCm { get; set; }
	/// <summary>X règle le rayon du cylindre de naissance et Y sa hauteur, en cm. Un rayon à 0 désactive le cylindre.</summary>
	[Property] public Vector2 CylinderCm { get; set; }
	/// <summary>Largeur sur chaque axe de la boîte de naissance, en cm. Une seule dimension non nulle donne une ligne.</summary>
	[Property, Group( "Emission" )] public Vector3 SpawnBoxSizeCm { get; set; }
	/// <summary>Deux bornes du tirage de la rotation initiale du sprite, en degrés. L’alignement sur la vitesse peut prendre le dessus.</summary>
	[Property, Group( "Appearance" )] public Vector2 StartRotationDegrees { get; set; } = new( 0f, 360f );
	/// <summary>Décale le sprite vers la caméra, en cm. Utile pour éviter qu’un sprite soit masqué par son support.</summary>
	[Property] public float CameraOffsetCm { get; set; }
	/// <summary>Activé, les particules déjà émises suivent leur porteur. Désactivé, elles restent dans le monde.</summary>
	[Property] public bool LocalSpace { get; set; }
	/// <summary>Utilise la courbe de taille de la frappe pour les sprites d’éclaboussure.</summary>
	[Property] public bool SlashSplash { get; set; }
	/// <summary>Oriente les sprites d’éclaboussure selon leur trajectoire. Désactivé, ils conservent leur rotation tirée au départ.</summary>
	[Property] public bool AlignSplashToVelocity { get; set; } = true;
	/// <summary>Distribue les vitesses de départ dans le plan local XY, autour de l’axe avant.</summary>
	[Property] public bool PlanarSpread { get; set; }
	/// <summary>Ajoute une variation de vitesse par axe dans le repère importé, en cm/s.</summary>
	[Property] public Vector3 VelocityVariationCm { get; set; }

	/// <summary>Vitesse de défilement du champ de turbulence sur chaque axe.</summary>
	[Property, Group( "Motion" )] public Vector3 CurlScroll { get; set; } = Vector3.Forward;

	/// <summary>Largeur relative des étincelles. L’axe horizontal représente la progression de 0 à 1.</summary>
	[Property, Group( "Curves" ), ShowIf( nameof( IsSpark ), true )] public Curve SparkWidthOverLife { get; set; } = ImportedSparkWidth.Value;
	/// <summary>Longueur relative des étincelles. L’axe horizontal représente la progression de 0 à 1.</summary>
	[Property, Group( "Curves" ), ShowIf( nameof( IsSpark ), true )] public Curve SparkLengthOverLife { get; set; } = ImportedSparkLength.Value;
	/// <summary>Opacité relative du sprite sur sa durée de vie, avant Alpha Scale. L’axe horizontal est l’âge de 0 à 1.</summary>
	[Property, Group( "Curves" )]
	public Curve OpacityOverLife
	{
		get => _opacityOverLife ?? (Layer == SpriteLayer.Drop ? ImportedDropOpacity.Value : ImportedSpriteOpacity.Value);
		set => _opacityOverLife = value;
	}

	/// <summary>Échelle relative du sprite sur sa durée de vie. L’axe horizontal est l’âge de 0 à 1.</summary>
	[Property, Group( "Curves" ), ShowIf( nameof( HasUniformSizeCurve ), true )]
	public Curve SizeOverLife
	{
		get => _sizeOverLife ?? (Layer switch
		{
			SpriteLayer.Drop => ImportedDropSize.Value,
			SpriteLayer.Splash => ImportedSplashSize.Value,
			_ => ImportedFlareSize.Value
		});
		set => _sizeOverLife = value;
	}
	/// <summary>Échelle relative des éclaboussures de frappe au fil de leur vie. L’axe horizontal est l’âge de 0 à 1.</summary>
	[Property, Group( "Curves" ), ShowIf( nameof( UsesSlashSizeCurve ), true )]
	public Curve SlashSizeOverLife { get; set; } = ImportedSlashSize.Value;

	private Curve? _opacityOverLife;
	private Curve? _sizeOverLife;
	public bool IsSpark => Layer == SpriteLayer.Spark;
	public bool UsesSlashSizeCurve => Layer == SpriteLayer.Splash && SlashSplash;
	public bool HasUniformSizeCurve => !IsSpark && !UsesSlashSizeCurve;
	public override bool UsesEndOfLifeCurve => true;

	protected override float TailDuration => Math.Max( StepDuration, Lifetime );
	protected override float ConfiguredEmissionDuration => _emissionModules.Length > 0 && EmissionDuration <= 0f
		? _emissionModules.Max( module => module.EndTime )
		: EmissionDuration;
	protected override bool IsContinuous => Continuous ||
		(EmissionDuration <= 0f && _emissionModules.Any( module => module.IsIndefinite ));
	private const string SizeKey = "water-size";
	private const string AgeKey = "water-age";
	private const string OriginKey = "water-origin";
	private const string DragKey = "water-drag";
	private const string LifetimeKey = "water-lifetime";
	private const string GravityKey = "water-gravity";
	private const string FragmentSeedKey = "water-fragment-seed";
	private FireParticleBatch _batch;
	private bool _fragmentSplash;
	private Random _fragmentRandom;
	private Transform _pose;
	private Vector3 _noiseSeed;
	private VfxEmissionModule[] _emissionModules = [];
	private int _emitted;
	private int _cycles;
	private float _distanceRemainder;

	protected override bool CreateRenderer()
	{
		if ( SpriteMaterial is null || Lifetime <= 0f )
			return false;

		_emissionModules = VfxEmissionModule.Resolve( GameObject );
		var child = new GameObject( GameObject, false, "Water sprite simulation" );
		var effect = child.Components.Create<ParticleEffect>();
		var burstsInTail = BurstInterval > 0 ? Math.Ceiling( Lifetime / BurstInterval ) + 1 : 1;
		var capacity = _emissionModules.Length > 0
			? _emissionModules.Sum( module => module.EstimateMaxParticles( TailDuration, StepDuration ) )
			: SpawnSpacingCm > 0f ? 512 : Math.Ceiling( SpawnRate * Lifetime ) + BurstCount * burstsInTail + 2;
		effect.MaxParticles = (int)Math.Clamp( capacity, 1, 8192 );
		effect.Lifetime = new ParticleFloat( Lifetime, Lifetime );
		effect.ApplyShape = false;
		effect.ApplyColor = false;
		effect.ApplyAlpha = false;
		effect.Paused = true;
		effect.OnStep = ( particle, _ ) => UpdateParticle( particle );
		child.Enabled = true;
		var aligned = Layer is SpriteLayer.Drop or SpriteLayer.Spark || (Layer == SpriteLayer.Splash && AlignSplashToVelocity);
		_fragmentSplash = Layer == SpriteLayer.Splash && SpriteMaterial.GetFeature( "F_SPLASH_BREAKUP" ) > 0;
		_batch = new FireParticleBatch( effect, SpriteMaterial, aligned, false, CameraOffsetCm * InchesPerCentimeter,
			niagaraPivot: Layer == SpriteLayer.Drop ? new Vector2( 0.5f, 1f ) : null )
		{
			SpriteColor = SourceColor,
			RefractScene = Layer is SpriteLayer.Drop or SpriteLayer.Splash,
			MinimumScreenWidth = Layer == SpriteLayer.Drop ? 3f : 0f,
			SpriteUvPadding = _fragmentSplash ? 0.15f : 0f
		};
		return true;
	}

	protected override void ReleaseRenderer()
	{
		_batch?.Delete();
		_batch = null;
	}

	protected override void ResetEmitter( Transform pose )
	{
		_batch.ResetPreview();
		SetPose( pose );
		_noiseSeed = new Vector3( 0.65f, 0.125f, 0.37f ) * Sample( 0, 4096 );
		if ( _fragmentSplash )
			_fragmentRandom = new Random( BitConverter.SingleToInt32Bits( _noiseSeed.x ) );
		_cycles = 1;
		_emitted = 0;
		_distanceRemainder = 0f;
		if ( _emissionModules.Length > 0 )
		{
			foreach ( var module in _emissionModules )
				module.ResetEmission();
			AdvanceModules( pose, pose, 0f, 0f );
		}
		else
			Burst( pose );
	}

	protected override void AdvanceEmitter( Transform previous, Transform current, float previousTime )
	{
		SetPose( current );
		_batch.AdvancePreview( 1, StepDuration );
		var until = Math.Min( Elapsed, EmissionEnd );
		if ( _emissionModules.Length > 0 )
		{
			AdvanceModules( previous, current, Math.Min( previousTime, until ), until );
			return;
		}
		while ( BurstCount > 0 && BurstInterval > 0 && _cycles * BurstInterval <= until && _cycles * BurstInterval < EmissionEnd )
			Burst( BirthPose( previous, current, _cycles++ * BurstInterval, previousTime ) );

		var count = (int)(until * SpawnRate);
		while ( _emitted < count )
			Emit( BirthPose( previous, current, ++_emitted / SpawnRate, previousTime ) );

		if ( SpawnSpacingCm > 0f && until > previousTime )
			EmitAlongMotion( previous, current, (until - previousTime) / StepDuration );
	}

	private void AdvanceModules( Transform previous, Transform current, float previousTime, float currentTime )
	{
		foreach ( var module in _emissionModules )
		{
			module.Advance( previousTime, currentTime,
				time => Emit( BirthPose( previous, current, time, previousTime ) ) );
			module.AdvanceMotion( previous, current, previousTime, currentTime,
				( pose, _ ) => Emit( pose ) );
		}
	}

	private void EmitAlongMotion( Transform previous, Transform current, float fraction )
	{
		var distance = (current.Position - previous.Position).Length / InchesPerCentimeter;
		if ( distance <= 0f || distance > 5000f )
		{
			if ( distance > 5000f )
				_distanceRemainder = 0f;
			return;
		}

		var spacing = Math.Max( 0.1f, SpawnSpacingCm );
		var available = distance * Math.Clamp( fraction, 0f, 1f );
		var total = _distanceRemainder + available;
		var births = (int)(total / spacing);
		var first = spacing - _distanceRemainder;
		var capacity = _batch.Effect.MaxParticles - _batch.Effect.ParticleCount;
		for ( var i = 0; i < Math.Min( births, capacity ); i++ )
			Emit( global::Transform.Lerp( previous, current, (first + i * spacing) / distance, true ) );
		_distanceRemainder = total - births * spacing;
	}

	private void SetPose( Transform pose )
	{
		_pose = pose;
		_batch.LocalSimulationPose = LocalSpace ? pose : null;
		_batch.UpdateBoundsOrigin();
	}

	private void Burst( Transform pose )
	{
		for ( var i = 0; i < BurstCount; i++ )
			Emit( pose );
	}

	private void Emit( Transform pose )
	{
		if ( _batch.Effect.ParticleCount >= _batch.Effect.MaxParticles )
			return;

		var offset = OffsetCm;
		if ( CylinderCm.x > 0 )
		{
			var angle = Sample( 0, MathF.Tau );
			var radius = CylinderCm.x * MathF.Sqrt( RandomStream.NextSingle() );
			offset += new Vector3( radius * MathF.Cos( angle ), radius * MathF.Sin( angle ),
				Sample( -0.5f, 0.5f ) * CylinderCm.y );
		}

		var localOffset = FromUnreal( offset ) + VfxSpawnVolume.SampleBox( RandomStream, SpawnBoxSizeCm ) * InchesPerCentimeter;
		var particle = _batch.Effect.Emit( LocalSpace ? localOffset : pose.PointToWorld( localOffset ), 0f );
		var variation = new Vector3( RandomStream.NextSingle(), RandomStream.NextSingle(), RandomStream.NextSingle() ) * VelocityVariationCm;
		var velocity = DirectionInCone() * Sample( SpeedRangeCm.x, SpeedRangeCm.y ) * InchesPerCentimeter + FromUnreal( variation );
		particle.Velocity = LocalSpace ? velocity : pose.Rotation * velocity;
		particle.Angles = new Angles( 0f, 0f, Sample( StartRotationDegrees.x, StartRotationDegrees.y ) );
		var size = new Vector2( Sample( SizeMinCm.x, SizeMaxCm.x ), Sample( SizeMinCm.y, SizeMaxCm.y ) );
		if ( Layer == SpriteLayer.Spark )
			size.y = size.x;
		particle.Set( SizeKey, size * InchesPerCentimeter );
		particle.Set( LifetimeKey, Math.Max( StepDuration, Lifetime * Sample( MinimumLifetimeScale, 1f ) ) );
		particle.Set( AgeKey, 0f );
		particle.Set( OriginKey, LocalSpace ? Vector3.Zero : pose.Position );
		particle.Set( DragKey, Sample( DragRange.x, DragRange.y ) );
		particle.Set( GravityKey, GravityCm + Sample( 0f, GravityVariationCm ) );
		if ( _fragmentSplash )
			particle.Set( FragmentSeedKey, _fragmentRandom.NextSingle() );
		UpdateParticle( particle );
	}

	private Vector3 DirectionInCone()
	{
		if ( PlanarSpread )
		{
			var halfAngle = Math.Clamp( ConeAngle, 0f, 360f ) * MathF.PI / 360f;
			var angle = Sample( -halfAngle, halfAngle );
			return Vector3.Forward * MathF.Cos( angle ) + Vector3.Left * MathF.Sin( angle );
		}
		var z = Sample( MathF.Cos( Math.Clamp( ConeAngle, 0f, 360f ) * MathF.PI / 360f ), 1f );
		var azimuth = Sample( 0f, MathF.Tau );
		var radius = MathF.Sqrt( Math.Max( 0f, 1f - z * z ) );
		var axis = FromUnreal( ConeAxis ).Normal;
		var right = Vector3.Cross( MathF.Abs( axis.z ) < 0.99f ? Vector3.Up : Vector3.Forward, axis ).Normal;
		var forward = Vector3.Cross( axis, right );
		return axis * z + (right * MathF.Cos( azimuth ) + forward * MathF.Sin( azimuth )) * radius;
	}

	private void UpdateParticle( Particle p )
	{
		var seconds = p.Age;
		var lifetime = p.Get<float>( LifetimeKey );
		p.DeathTime = p.BornTime + lifetime;
		var age = Math.Clamp( seconds / lifetime, 0f, 1f );
		var delta = seconds - p.Get<float>( AgeKey );
		p.Set( AgeKey, seconds );

		var size = p.Get<Vector2>( SizeKey );
		var alpha = OpacityOverLife.Evaluate( age ) * AlphaScale;
		var sizeCurve = UsesSlashSizeCurve ? SlashSizeOverLife : SizeOverLife;
		size *= IsSpark ? new Vector2( SparkWidthOverLife.Evaluate( age ), SparkLengthOverLife.Evaluate( age ) ) :
			new Vector2( sizeCurve.Evaluate( age ) );

		if ( delta > 0f )
		{
			var gravity = (LocalSpace ? _pose.Rotation.Inverse * Vector3.Up : Vector3.Up) * p.Get<float>( GravityKey );
			if ( CurlStrength != 0 )
			{
				var relative = p.Position - p.Get<Vector3>( OriginKey );
				var fieldPosition = new Vector3( relative.x, -relative.y, relative.z ) / InchesPerCentimeter;
				var curl = FireImpactCurlField.Sample( fieldPosition, _noiseSeed, CurlFrequency, CurlScroll, Elapsed );
				gravity += new Vector3( curl.x, -curl.y, curl.z ) * CurlStrength;
			}
			p.Velocity = (p.Velocity + gravity * (delta * InchesPerCentimeter)) / (1f + p.Get<float>( DragKey ) * delta);
		}

		p.Size = new Vector3( size.x, size.y, 0f );
		p.Alpha = alpha;
		p.Set( FireParticleBatch.LifetimeFadeKey, EndOfLifeCurve.Evaluate( age ) );
		p.Set( FireParticleBatch.SpriteChannelsKey, _fragmentSplash
			? new Vector3( p.Get<float>( FragmentSeedKey ), Brightness, age )
			: new Vector3( 1f, Brightness, 0f ) );
	}
	private static readonly Lazy<Curve> ImportedDropOpacity = new( () => VfxCurves.FromSamples( WaterCurves.DropAlpha ) );
	private static readonly Lazy<Curve> ImportedSpriteOpacity = new( () => VfxCurves.FromSamples( WaterCurves.Alpha ) );
	private static readonly Lazy<Curve> ImportedDropSize = new( () => VfxCurves.FromSamples( WaterCurves.DropSize ) );
	private static readonly Lazy<Curve> ImportedSplashSize = new( () => VfxCurves.FromSamples( WaterCurves.SplashSize ) );
	private static readonly Lazy<Curve> ImportedSlashSize = new( () => VfxCurves.FromSamples( WaterCurves.SlashSplashSize ) );
	private static readonly Lazy<Curve> ImportedFlareSize = new( () => VfxCurves.FromSamples( WaterCurves.FlareSize ) );
	private static readonly Lazy<Curve> ImportedSparkWidth = new( () => VfxCurves.FromSamples( WaterCurves.SparkSize, 2, 0 ) );
	private static readonly Lazy<Curve> ImportedSparkLength = new( () => VfxCurves.FromSamples( WaterCurves.SparkSize, 2, 1 ) );

}

[Title( "Water Drop Emitter" ), Category( "Shura / VFX / Water" )]
public sealed class WaterDropEmitter : WaterSpriteEmitter
{
	protected override SpriteLayer Layer => SpriteLayer.Drop;
}

[Title( "Water Splash Emitter" ), Category( "Shura / VFX / Water" )]
public sealed class WaterSplashEmitter : WaterSpriteEmitter
{
	protected override SpriteLayer Layer => SpriteLayer.Splash;
}

[Title( "Water Flare Emitter" ), Category( "Shura / VFX / Water" )]
public sealed class WaterFlareEmitter : WaterSpriteEmitter
{
	protected override SpriteLayer Layer => SpriteLayer.Flare;
}

[Title( "Water Spark Emitter" ), Category( "Shura / VFX / Water" )]
public sealed class WaterSparkEmitter : WaterSpriteEmitter
{
	protected override SpriteLayer Layer => SpriteLayer.Spark;
}
