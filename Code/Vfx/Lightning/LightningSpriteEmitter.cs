using System;

namespace Shura;

public abstract class LightningSpriteEmitter : LightningEmitter
{
	protected enum SpriteLayer { Bolt, Flare, Spark, AuraBolt, AuraSpark }
	protected abstract SpriteLayer Layer { get; }

	/// <summary>Matériau qui dessine le sprite de chaque particule.</summary>
	[Property] public Material SpriteMaterial { get; set; }
	/// <summary>Couleur HDR de référence utilisée par le matériau. La palette de l’élément fournit les teintes finales.</summary>
	[Property] public Vector3 SourceColor { get; set; } = new( 25f, 5f, 0.3f );
	/// <summary>Multiplie la luminosité émise. 1 conserve la luminosité de référence.</summary>
	[Property] public float Brightness { get; set; } = 1f;
	/// <summary>Multiplie l’opacité des particules. 0 les rend transparentes.</summary>
	[Property] public float Alpha { get; set; } = 1f;
	/// <summary>Deux bornes du tirage de la durée de vie des sprites, en secondes.</summary>
	[Property] public Vector2 Lifetime { get; set; } = new( 0.294f, 0.735f );
	/// <summary>Première borne de largeur et de hauteur au tirage de la taille des sprites, en cm.</summary>
	[Property] public Vector2 SizeMinCm { get; set; } = new( 60f, 60f );
	/// <summary>Seconde borne de largeur et de hauteur au tirage de la taille des sprites, en cm.</summary>
	[Property] public Vector2 SizeMaxCm { get; set; } = new( 100f, 100f );
	/// <summary>Conserve le tirage carré des références Niagara. Désactiver pour utiliser séparément les deux axes.</summary>
	[Property, Group( "Appearance" ), ShowIf( nameof( SupportsUniformSize ), true )] public bool UniformSize { get; set; } = true;
	/// <summary>Nombre de particules émises d’un coup, à l’activation ou à chaque répétition du burst.</summary>
	[Property] public int BurstCount { get; set; }
	/// <summary>Temps entre deux bursts, en secondes. 0 garde le burst initial.</summary>
	[Property] public float BurstInterval { get; set; }
	/// <summary>Nombre de particules émises par seconde, en plus du burst initial. 0 coupe le débit continu.</summary>
	[Property] public float SpawnRate { get; set; }
	/// <summary>Rayon du volume de naissance, en cm. La couche utilise une sphère ou un cylindre selon Cylinder Height Cm.</summary>
	[Property] public float RadiusCm { get; set; }
	/// <summary>Hauteur du cylindre de naissance, en cm. À 0, le rayon définit une sphère.</summary>
	[Property] public float CylinderHeightCm { get; set; }
	/// <summary>Décalage du point de naissance, en cm, dans le repère local de la source importée.</summary>
	[Property] public Vector3 OffsetCm { get; set; }
	/// <summary>Largeur sur chaque axe de la boîte de naissance, en cm. Une seule dimension non nulle donne une ligne.</summary>
	[Property, Group( "Emission" )] public Vector3 SpawnBoxSizeCm { get; set; }
	/// <summary>Vitesse aléatoire de départ, en cm/s. Le tirage couvre cette valeur et sa borne haute réglée par Speed Maximum Scale.</summary>
	[Property] public float SpeedCm { get; set; }
	/// <summary>Ajoute une vitesse initiale commune sur les axes locaux de l’émetteur, en cm/s.</summary>
	[Property, Group( "Motion" )] public Vector3 InitialVelocityCm { get; set; }
	/// <summary>Décale le sprite vers la caméra, en cm. Utile pour éviter qu’un sprite soit masqué par son support.</summary>
	[Property] public float CameraOffsetCm { get; set; }
	/// <summary>Activé, les particules déjà émises suivent leur porteur. Désactivé, elles restent dans le monde.</summary>
	[Property] public bool LocalSpace { get; set; }
	/// <summary>Applique au sprite Bolt le profil de luminosité de la frappe pendant sa durée de vie.</summary>
	[Property, ShowIf( nameof( IsBolt ), true )] public bool UseSlashEmissionCurve { get; set; }

	public bool IsBolt => Layer == SpriteLayer.Bolt;
	public bool SupportsUniformSize => Layer is SpriteLayer.Bolt or SpriteLayer.AuraBolt or SpriteLayer.Spark;

	/// <summary>Borne haute de variation de vitesse par rapport à Speed Cm, avant la dérive commune.</summary>
	[Property, Group( "Motion" )] public float SpeedMaximumScale { get; set; } = 1.5f;
	/// <summary>Deux bornes du tirage de la rotation initiale, en degrés.</summary>
	[Property, Group( "Appearance" )] public Vector2 RotationRangeDegrees { get; set; } = new( 0f, 360f );
	/// <summary>Deux bornes du tirage du freinage des étincelles.</summary>
	[Property, Group( "Motion" ), ShowIf( nameof( IsSpark ), true )] public Vector2 SparkDragRange { get; set; } = new( 8f, 9f );
	/// <summary>Accélération vers le sol des étincelles d’impact, en cm/s².</summary>
	[Property, Group( "Motion" ), ShowIf( nameof( IsSpark ), true )] public float SparkGravityCm { get; set; } = 980f;
	/// <summary>Freinage des étincelles de l’aura.</summary>
	[Property, Group( "Motion" ), ShowIf( nameof( IsAuraSpark ), true )] public float AuraDrag { get; set; } = 7.26874f;
	/// <summary>Accélération vers le centre des étincelles de l’aura, en cm/s².</summary>
	[Property, Group( "Motion" ), ShowIf( nameof( IsAuraSpark ), true )] public float AuraInwardAccelerationCm { get; set; } = 291.069458f;
	/// <summary>Bornes du tirage de la force qui fait tourner les étincelles de l’aura autour du centre.</summary>
	[Property, Group( "Motion" ), ShowIf( nameof( IsAuraSpark ), true )] public Vector2 AuraVortexRange { get; set; } = new( 112.277115f, 1559.439941f );
	/// <summary>Force de turbulence des étincelles, en cm/s².</summary>
	[Property, Group( "Motion" ), ShowIf( nameof( UsesTurbulence ), true )] public float TurbulenceStrength
	{
		get => _turbulenceStrength ?? (IsAuraSpark ? 2750.640137f : 2555f);
		set => _turbulenceStrength = value;
	}
	/// <summary>Fréquence spatiale du champ de turbulence.</summary>
	[Property, Group( "Motion" ), ShowIf( nameof( UsesTurbulence ), true )] public float TurbulenceFrequency
	{
		get => _turbulenceFrequency ?? (IsAuraSpark ? 7.741128f : 22f);
		set => _turbulenceFrequency = value;
	}
	/// <summary>Vitesse de défilement du champ de turbulence sur chaque axe.</summary>
	[Property, Group( "Motion" ), ShowIf( nameof( UsesTurbulence ), true )] public Vector3 TurbulenceScroll
	{
		get => _turbulenceScroll ?? (IsAuraSpark ? new( 0.594406f, 1f, 1f ) : Vector3.Forward);
		set => _turbulenceScroll = value;
	}

	private float? _turbulenceStrength;
	private float? _turbulenceFrequency;
	private Vector3? _turbulenceScroll;

	/// <summary>Opacité relative au fil de la vie du sprite. L’axe horizontal représente la progression de 0 à 1.</summary>
	[Property, Group( "Curves" )] public Curve OpacityOverLife
	{
		get => _opacityOverLife ?? (Layer switch { SpriteLayer.Bolt => ImportedBoltOpacity.Value, SpriteLayer.Flare => ImportedFlareOpacity.Value, SpriteLayer.AuraBolt => ImportedAuraBoltOpacity.Value, _ => VfxCurves.One });
		set => _opacityOverLife = value;
	}
	private Curve? _opacityOverLife;
	/// <summary>Échelle relative au fil de la vie du sprite. L’axe horizontal représente la progression de 0 à 1.</summary>
	[Property, Group( "Curves" ), ShowIf( nameof( HasUniformSizeCurve ), true )] public Curve SizeOverLife
	{
		get => _sizeOverLife ?? (Layer switch { SpriteLayer.Flare => ImportedFlareSize.Value, SpriteLayer.AuraBolt => ImportedAuraBoltSize.Value, _ => VfxCurves.One });
		set => _sizeOverLife = value;
	}
	private Curve? _sizeOverLife;
	/// <summary>Largeur relative des étincelles au fil de leur vie. L’axe horizontal représente la progression de 0 à 1.</summary>
	[Property, Group( "Curves" ), ShowIf( nameof( UsesTurbulence ), true )] public Curve SparkWidthOverLife
	{
		get => _sparkWidthOverLife ?? (IsAuraSpark ? ImportedAuraSparkWidth.Value : ImportedSparkWidth.Value);
		set => _sparkWidthOverLife = value;
	}
	private Curve? _sparkWidthOverLife;
	/// <summary>Longueur relative des étincelles au fil de leur vie. L’axe horizontal représente la progression de 0 à 1.</summary>
	[Property, Group( "Curves" ), ShowIf( nameof( UsesTurbulence ), true )] public Curve SparkLengthOverLife
	{
		get => _sparkLengthOverLife ?? (IsAuraSpark ? ImportedAuraSparkLength.Value : ImportedSparkLength.Value);
		set => _sparkLengthOverLife = value;
	}
	private Curve? _sparkLengthOverLife;
	/// <summary>Intensité de l’arc au fil de sa vie, avant Brightness et le clignotement. L’axe horizontal représente la progression de 0 à 1.</summary>
	[Property, Group( "Curves" ), ShowIf( nameof( UsesStandardBoltEmission ), true )]
	public Curve EmissionOverLife { get; set; } = ImportedBoltEmission.Value;
	/// <summary>Intensité de l’arc de frappe au fil de sa vie, avant Brightness et le clignotement.</summary>
	[Property, Group( "Curves" ), ShowIf( nameof( UsesSlashBoltEmission ), true )]
	public Curve SlashEmissionOverLife { get; set; } = ImportedSlashEmission.Value;

	public bool UsesStandardBoltEmission => IsBolt && !UseSlashEmissionCurve;
	public bool UsesSlashBoltEmission => IsBolt && UseSlashEmissionCurve;

	public override bool UsesEndOfLifeCurve => true;
	public bool HasUniformSizeCurve => !UsesTurbulence;

	public override bool UsesFlicker => IsBolt;
	public bool IsSpark => Layer == SpriteLayer.Spark;
	public bool IsAuraSpark => Layer == SpriteLayer.AuraSpark;
	public bool UsesTurbulence => IsSpark || IsAuraSpark;

	protected override float TailDuration => Math.Max( 0.01f, Math.Max( Lifetime.x, Lifetime.y ) );
	protected override float ConfiguredEmissionDuration => _emissionModules.Length > 0 && EmissionDuration <= 0f
		? _emissionModules.Max( module => module.EndTime )
		: EmissionDuration;
	protected override bool IsContinuous => Continuous ||
		(EmissionDuration <= 0f && _emissionModules.Any( module => module.IsIndefinite ));

	private const string LifetimeKey = "lightning-life";
	private const string SizeKey = "lightning-size";
	private const string FlickerKey = "lightning-flicker";
	private const string BirthOriginKey = "lightning-origin";
	private const string PreviousAgeKey = "lightning-age";
	private const string VortexStrengthKey = "lightning-vortex";
	private FireParticleBatch _batch;
	private Transform _pose;
	private Vector3 _curlOffset;
	private VfxEmissionModule[] _emissionModules = [];
	private int _emitted;
	private int _bursts;

	protected override bool CreateRenderer()
	{
		if ( SpriteMaterial is null )
			return false;

		_emissionModules = VfxEmissionModule.Resolve( GameObject );
		var gameObject = new GameObject( GameObject, false, "Sprite simulation" );
		var effect = gameObject.Components.Create<ParticleEffect>();
		var particles = _emissionModules.Length > 0
			? _emissionModules.Sum( module => module.EstimateMaxParticles( TailDuration, StepDuration ) )
			: Math.Max( 0, BurstCount ) + Math.Ceiling( Math.Max( 0, SpawnRate ) * (TailDuration + StepDuration * 2f) );
		if ( _emissionModules.Length == 0 && BurstInterval > 0 )
			particles += BurstCount * Math.Ceiling( TailDuration / BurstInterval );
		effect.MaxParticles = (int)Math.Clamp( particles, 1, 8192 );
		effect.Lifetime = new ParticleFloat( TailDuration, TailDuration );
		effect.ApplyShape = false;
		effect.ApplyColor = false;
		effect.ApplyAlpha = false;
		effect.Paused = true;
		effect.OnStep = ( particle, _ ) => UpdateParticle( particle );
		gameObject.Enabled = true;
		var alignToVelocity = Layer is SpriteLayer.Spark or SpriteLayer.AuraBolt or SpriteLayer.AuraSpark;
		_batch = new FireParticleBatch( effect, SpriteMaterial, alignToVelocity, false, CameraOffsetCm * InchesPerCentimeter )
		{
			SpriteColor = SourceColor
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
		_curlOffset = new Vector3( 0.65f, 0.125f, 0.37f ) * Sample( 0f, 4096f );
		_emitted = 0;
		_bursts = 1;
		if ( _emissionModules.Length > 0 )
		{
			foreach ( var module in _emissionModules )
				module.ResetEmission();
			AdvanceModules( pose, pose, 0f, 0f );
		}
		else
			EmitBurst( pose );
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
		if ( BurstInterval > 0f && BurstCount > 0 )
		{
			while ( _bursts * BurstInterval <= until )
			{
				var time = _bursts++ * BurstInterval;
				EmitBurst( BirthPose( previous, current, time, previousTime ) );
			}
		}
		if ( SpawnRate > 0f )
		{
			var expected = (int)(until * SpawnRate);
			while ( _emitted < expected )
				Emit( BirthPose( previous, current, ++_emitted / SpawnRate, previousTime ) );
		}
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

	private void SetPose( Transform pose )
	{
		_pose = pose;
		_batch.LocalSimulationPose = LocalSpace ? pose : null;
		_batch.UpdateBoundsOrigin();
	}

	private void EmitBurst( Transform pose )
	{
		for ( var i = 0; i < Math.Min( BurstCount, _batch.Effect.MaxParticles ); i++ )
			Emit( pose );
	}

	private void Emit( Transform pose )
	{
		if ( _batch.Effect.ParticleCount >= _batch.Effect.MaxParticles )
			return;

		var offset = OffsetCm;
		if ( CylinderHeightCm > 0f )
		{
			var radius = RadiusCm * MathF.Sqrt( RandomStream.NextSingle() );
			var angle = Sample( 0f, MathF.Tau );
			offset += new Vector3( MathF.Cos( angle ) * radius, MathF.Sin( angle ) * radius,
				Sample( -0.5f, 0.5f ) * CylinderHeightCm );
		}
		else if ( RadiusCm > 0f )
		{
			offset += Direction() * (RadiusCm * MathF.Cbrt( RandomStream.NextSingle() ));
		}

		var localOffset = FromUnreal( offset ) + VfxSpawnVolume.SampleBox( RandomStream, SpawnBoxSizeCm ) * InchesPerCentimeter;
		var position = LocalSpace ? localOffset : pose.PointToWorld( localOffset );
		var origin = LocalSpace ? Vector3.Zero : pose.Position;
		var particle = _batch.Effect.Emit( position, 0f );
		particle.Angles = new Angles( 0f, 0f, Sample( RotationRangeDegrees.x, RotationRangeDegrees.y ) );
		var drift = InitialVelocityCm * InchesPerCentimeter;
		particle.Velocity = LocalSpace ? drift : pose.Rotation * drift;
		if ( SpeedCm > 0 )
			particle.Velocity += Direction() * (Sample( SpeedCm, SpeedCm * SpeedMaximumScale ) * InchesPerCentimeter);

		var size = new Vector2( Sample( SizeMinCm.x, SizeMaxCm.x ), Sample( SizeMinCm.y, SizeMaxCm.y ) );
		if ( SupportsUniformSize && UniformSize )
			size.y = size.x;
		particle.Set( SizeKey, size * InchesPerCentimeter );
		particle.Set( LifetimeKey, Math.Max( 0.01f, Sample( Lifetime.x, Lifetime.y ) ) );
		particle.Set( PreviousAgeKey, 0f );
		particle.Set( BirthOriginKey, origin );
		var flicker = SampleFlicker();
		particle.Set( FlickerKey, new Vector3( flicker.x, flicker.y, Sample( SparkDragRange.x, SparkDragRange.y ) ) );
		if ( Layer == SpriteLayer.AuraSpark )
			particle.Set( VortexStrengthKey, Sample( AuraVortexRange.x, AuraVortexRange.y ) );
		UpdateParticle( particle );
	}

	private void UpdateParticle( Particle particle )
	{
		var lifetime = particle.Get<float>( LifetimeKey );
		particle.DeathTime = particle.BornTime + lifetime;
		var age = Math.Clamp( particle.Age / lifetime, 0f, 1f );
		var previousAge = particle.Get<float>( PreviousAgeKey );
		particle.Set( PreviousAgeKey, particle.Age );
		particle.Set( FireParticleBatch.LifetimeFadeKey, EndOfLifeCurve.Evaluate( age ) );
		var size = particle.Get<Vector2>( SizeKey );
		size *= UsesTurbulence ? new Vector2( SparkWidthOverLife.Evaluate( age ), SparkLengthOverLife.Evaluate( age ) ) :
			new Vector2( SizeOverLife.Evaluate( age ) );
		var alpha = Alpha * (IsBolt ? 1f : OpacityOverLife.Evaluate( age ));
		var materialOpacity = 1f;
		var light = Brightness;
		var frame = 0;

		switch ( Layer )
		{
			case SpriteLayer.Bolt:
				materialOpacity = OpacityOverLife.Evaluate( age );
				var flicker = particle.Get<Vector3>( FlickerKey );
				var emission = UseSlashEmissionCurve ? SlashEmissionOverLife : EmissionOverLife;
				light *= emission.Evaluate( age ) * Math.Max( 0f, MathF.Sin( particle.Age * MathF.Tau / flicker.x ) * flicker.y );
				frame = Math.Min( 3, (int)(age * 4f) );
				break;
			case SpriteLayer.Spark:
				AdvanceForces( particle, particle.Age - previousAge, false );
				break;
			case SpriteLayer.AuraBolt:
				frame = Math.Min( 3, (int)(age * 4f) );
				break;
			case SpriteLayer.AuraSpark:
				AdvanceForces( particle, particle.Age - previousAge, true );
				break;
		}

		particle.Size = new Vector3( size.x, size.y, 0f );
		particle.Alpha = alpha;
		particle.Set( FireParticleBatch.SpriteChannelsKey, new Vector3( materialOpacity, light, frame ) );
	}

	private void AdvanceForces( Particle particle, float delta, bool vortex )
	{
		if ( delta <= 0f )
			return;

		var origin = particle.Get<Vector3>( BirthOriginKey );
		var relative = LocalSpace ? particle.Position : particle.Position - origin;
		var position = new Vector3( relative.x, -relative.y, relative.z ) / InchesPerCentimeter;
		var curl = FireImpactCurlField.Sample( position, _curlOffset, TurbulenceFrequency, TurbulenceScroll, Elapsed );
		curl.y = -curl.y;
		var acceleration = curl * TurbulenceStrength;
		var drag = particle.Get<Vector3>( FlickerKey ).z;
		if ( vortex )
		{
			var inward = (_pose.Position - particle.Position).WithZ( 0f ).Normal;
			acceleration += inward * AuraInwardAccelerationCm + Vector3.Cross( Vector3.Up, inward ) * particle.Get<float>( VortexStrengthKey );
			drag = AuraDrag;
		}
		else
		{
			acceleration += (LocalSpace ? _pose.Rotation.Inverse * Vector3.Down : Vector3.Down) * SparkGravityCm;
		}
		particle.Velocity = (particle.Velocity + acceleration * (delta * InchesPerCentimeter)) / (1f + drag * delta);
	}

	private Vector3 Direction()
	{
		var z = Sample( -1f, 1f );
		var angle = Sample( 0f, MathF.Tau );
		var radius = MathF.Sqrt( Math.Max( 0f, 1f - z * z ) );
		return new Vector3( MathF.Cos( angle ) * radius, MathF.Sin( angle ) * radius, z );
	}
	private static readonly Lazy<Curve> ImportedBoltOpacity = new( () => VfxCurves.FromSamples( LightningCurves.BoltOpacity ) );
	private static readonly Lazy<Curve> ImportedFlareOpacity = new( () => VfxCurves.FromSamples( LightningCurves.FlareOpacity ) );
	private static readonly Lazy<Curve> ImportedAuraBoltOpacity = new( () => VfxCurves.FromSamples( LightningCurves.AuraBoltAlpha ) );
	private static readonly Lazy<Curve> ImportedFlareSize = new( () => VfxCurves.FromSamples( LightningCurves.FlareSize ) );
	private static readonly Lazy<Curve> ImportedAuraBoltSize = new( () => VfxCurves.FromSamples( LightningCurves.AuraBoltSize ) );
	private static readonly Lazy<Curve> ImportedSparkWidth = new( () => VfxCurves.FromSamples( LightningCurves.SparkSize, 2, 0 ) );
	private static readonly Lazy<Curve> ImportedSparkLength = new( () => VfxCurves.FromSamples( LightningCurves.SparkSize, 2, 1 ) );
	private static readonly Lazy<Curve> ImportedAuraSparkWidth = new( () => VfxCurves.FromSamples( LightningCurves.AuraSparkSize, 2, 0 ) );
	private static readonly Lazy<Curve> ImportedAuraSparkLength = new( () => VfxCurves.FromSamples( LightningCurves.AuraSparkSize, 2, 1 ) );
	private static readonly Lazy<Curve> ImportedBoltEmission = new( () => VfxCurves.FromSamples( LightningCurves.BoltEmission, start: 0.1f ) );
	private static readonly Lazy<Curve> ImportedSlashEmission = new( () => VfxCurves.FromSamples( LightningCurves.SlashBoltEmission, start: 0.1f ) );

}

[Title( "Lightning Bolt Emitter" ), Category( "Shura / VFX / Lightning" )]
public sealed class LightningBoltEmitter : LightningSpriteEmitter
{
	protected override SpriteLayer Layer => SpriteLayer.Bolt;
}

[Title( "Lightning Flare Emitter" ), Category( "Shura / VFX / Lightning" )]
public sealed class LightningFlareEmitter : LightningSpriteEmitter
{
	protected override SpriteLayer Layer => SpriteLayer.Flare;
}

[Title( "Lightning Spark Emitter" ), Category( "Shura / VFX / Lightning" )]
public sealed class LightningSparkEmitter : LightningSpriteEmitter
{
	protected override SpriteLayer Layer => SpriteLayer.Spark;
}

[Title( "Lightning Aura Bolt Emitter" ), Category( "Shura / VFX / Lightning" )]
public sealed class LightningAuraBoltEmitter : LightningSpriteEmitter
{
	protected override SpriteLayer Layer => SpriteLayer.AuraBolt;
}

[Title( "Lightning Aura Spark Emitter" ), Category( "Shura / VFX / Lightning" )]
public sealed class LightningAuraSparkEmitter : LightningSpriteEmitter
{
	protected override SpriteLayer Layer => SpriteLayer.AuraSpark;
}
