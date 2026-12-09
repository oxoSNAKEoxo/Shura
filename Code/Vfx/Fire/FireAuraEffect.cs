using System;

namespace Shura;

[Title( "Fire Aura Effect" ), Category( "Shura / VFX" )]
public partial class FireAuraEffect : VfxReviewEffect
{
	/// <summary>Matériau qui dessine les sprites de flammes.</summary>
	[Property, ShowIf( nameof( HasFlame ), true )] public Material FlameMaterial { get; set; }
	/// <summary>Matériau qui dessine les sprites de braises.</summary>
	[Property, ShowIf( nameof( HasEmbers ), true )] public Material EmberMaterial { get; set; }
	/// <summary>Règle la luminosité émise par les particules. La palette fournit les teintes.</summary>
	[Property] public float EmissionIntensity { get; set; } = 218f;
	/// <summary>Durée pendant laquelle l’anneau émet, en secondes. Les particules existantes finissent ensuite leur vie.</summary>
	[Property] public float EmissionDuration { get; set; } = 0.5f;
	/// <summary>Rayon de référence de l’anneau, en cm. La courbe de l’aura le fait évoluer pendant l’émission.</summary>
	[Property] public float Radius { get; set; } = 155f;
	/// <summary>Décale la naissance de la couche sur les axes locaux de l’émetteur, en cm.</summary>
	[Property, Group( "Emission" )] public Vector3 SpawnOffsetCm { get; set; }
	/// <summary>Diamètre de la section de l’anneau, en cm. 0 concentre les naissances sur un cercle.</summary>
	[Property, Group( "Emission" )] public float RingThicknessCm { get; set; } = 10f;
	/// <summary>Ajoute une vitesse initiale commune sur les axes locaux de l’émetteur, en cm/s.</summary>
	[Property, Group( "Motion" )] public Vector3 InitialVelocityCm { get; set; }
	/// <summary>Nombre de flammes émises par seconde. 0 coupe cette émission.</summary>
	[Property, ShowIf( nameof( HasFlame ), true )] public float FlameRate { get; set; } = 407.58945f;
	/// <summary>Nombre de braises émises par seconde. 0 coupe cette émission.</summary>
	[Property, ShowIf( nameof( HasEmbers ), true )] public float EmberRate { get; set; } = 1026.8749f;
	/// <summary>Deux bornes du tirage de la durée de vie des flammes, en secondes.</summary>
	[Property, ShowIf( nameof( HasFlame ), true )] public Vector2 FlameLifetime { get; set; } = new( 0.16969705f, 0.34558973f );
	/// <summary>Règle une borne de la durée de vie des braises. Le tirage se fait entre 60 % de cette valeur et environ 0,31 s.</summary>
	[Property, ShowIf( nameof( HasEmbers ), true )] public float EmberLifetime { get; set; } = 1f;
	/// <summary>Première borne de largeur et de hauteur au tirage de la taille des flammes, en cm.</summary>
	[Property, ShowIf( nameof( HasFlame ), true )] public Vector2 FlameSizeMin { get; set; } = new( 36.709564f, 40.909195f );
	/// <summary>Seconde borne de largeur et de hauteur au tirage de la taille des flammes, en cm.</summary>
	[Property, ShowIf( nameof( HasFlame ), true )] public Vector2 FlameSizeMax { get; set; } = new( 56.796207f, 81.31144f );
	/// <summary>Dimensions de référence des braises, en cm. X sert aussi à calculer la borne basse du tirage.</summary>
	[Property, ShowIf( nameof( HasEmbers ), true )] public Vector2 EmberSize { get; set; } = new( 3.803399f, 15.783455f );
	/// <summary>Règle la finesse des variations du champ de turbulence des braises.</summary>
	[Property, ShowIf( nameof( HasEmbers ), true )] public float NoiseFrequency { get; set; } = 14.263348f;
	/// <summary>Règle la force du mouvement irrégulier des braises. Leur mouvement autour de l’anneau continue à 0.</summary>
	[Property, ShowIf( nameof( HasEmbers ), true )] public float NoiseStrength { get; set; } = 1900.2395f;

	public bool HasFlame => IncludesEmitter( FlameEmitter );
	public bool HasEmbers => IncludesEmitter( LightEmberEmitter ) || IncludesEmitter( DarkEmberEmitter );

	private const float InchesPerCentimeter = 1f / 2.54f;
	private const int StepsPerPreviewFrame = 2;
	private const int StepsPerSecond = PreviewFramesPerSecond * StepsPerPreviewFrame;
	private const float StepDuration = 1f / StepsPerSecond;
	/// <summary>Seconde borne du tirage de durée de vie des braises, en secondes.</summary>
	[Property, Group( "Motion" ), ShowIf( nameof( HasEmbers ), true )] public float EmberLifetimeMaximumSeconds { get; set; } = 0.309091f;
	/// <summary>Facteur appliqué à Ember Lifetime pour obtenir la première borne du tirage.</summary>
	[Property, Group( "Motion" ), ShowIf( nameof( HasEmbers ), true )] public float EmberLifetimeMinimumScale { get; set; } = 0.6f;
	/// <summary>Facteur appliqué à la largeur des braises pour obtenir la borne basse du tirage de taille.</summary>
	[Property, Group( "Appearance" ), ShowIf( nameof( HasEmbers ), true )] public float EmberMinimumSizeScale { get; set; } = 0.55f;
	/// <summary>Gain d’opacité appliqué à la courbe des flammes.</summary>
	[Property, Group( "Appearance" ), ShowIf( nameof( HasFlame ), true )] public float FlameOpacity { get; set; } = 9f;
	/// <summary>Opacité de référence des braises sombres, avant le fondu de fin de vie.</summary>
	[Property, Group( "Appearance" ), ShowIf( nameof( HasEmbers ), true )] public float DarkEmberOpacity { get; set; } = 25f;
	/// <summary>Opacité de référence des braises lumineuses, avant le fondu de fin de vie.</summary>
	[Property, Group( "Appearance" ), ShowIf( nameof( HasEmbers ), true )] public float EmberOpacity { get; set; } = 15f;
	/// <summary>Deux bornes du tirage de la force qui fait tourner les braises autour de l’anneau.</summary>
	[Property, Group( "Motion" ), ShowIf( nameof( HasEmbers ), true )] public Vector2 VortexStrengthRange { get; set; } = new( 112.277f, 1559.44f );
	/// <summary>Accélération qui attire les braises vers le centre, en cm/s².</summary>
	[Property, Group( "Motion" ), ShowIf( nameof( HasEmbers ), true )] public float InwardAccelerationCm { get; set; } = 600.372f;

	/// <summary>Rayon relatif de l’anneau au cours de l’émission. L’axe horizontal représente la progression de 0 à 1.</summary>
	[Property, Group( "Curves" )] public Curve RadiusOverEmission { get; set; } = ImportedRadiusOverEmission.Value;
	/// <summary>Échelle de taille des flammes au fil de leur vie. L’axe horizontal représente la progression de 0 à 1.</summary>
	[Property, Group( "Curves" ), ShowIf( nameof( HasFlame ), true )] public Curve FlameSizeOverLife { get; set; } = ImportedFlameSizeOverLife.Value;
	/// <summary>Opacité des flammes au fil de leur vie, avant Flame Opacity. L’axe horizontal représente la progression de 0 à 1.</summary>
	[Property, Group( "Curves" ), ShowIf( nameof( HasFlame ), true )] public Curve FlameOpacityOverLife { get; set; } = ImportedFlameOpacityOverLife.Value;
	public override bool UsesEndOfLifeCurve => true;

	private const string InitialSizeKey = "fire-aura-initial-size";
	private const string LifetimeKey = "fire-aura-lifetime";
	private const string VortexStrengthKey = "fire-aura-vortex-strength";
	private const string PreviousAgeKey = "fire-aura-previous-age";

	private AuraLayer[] _layers = [];
	private int _seed;
	private float _startTime;
	private int _step;
	private float _frameRemainder;

	private const string FlameEmitter = "Fire001_stv";
	private const string LightEmberEmitter = "ember_Black_stv";
	private const string DarkEmberEmitter = "ember_Black001_stv";
	private float MaxFlameLifetime => MathF.Max( FlameLifetime.x, FlameLifetime.y );
	private float MaxEmberLifetime => MathF.Max( EmberLifetimeMinimumScale * EmberLifetime, EmberLifetimeMaximumSeconds );
	private float Duration => MathF.Max( 0f, EmissionDuration ) + MathF.Max( 0.01f,
		MathF.Max( HasFlame ? MaxFlameLifetime : 0f, HasEmbers ? MaxEmberLifetime : 0f ) ) + 0.1f;

	internal override bool IsPreviewReady => ManualPreview && _layers.Length > 0;
	internal override int PreviewFrame => _step / StepsPerPreviewFrame;
	internal override int PreviewEndFrame => Math.Max( 1, (int)MathF.Ceiling( Duration * PreviewFramesPerSecond ) );

	protected override void OnEnabled()
	{
		var fire = HasFlame;
		var embers = IncludesEmitter( LightEmberEmitter );
		var dark = IncludesEmitter( DarkEmberEmitter );
		if ( !(fire || embers || dark) || (fire && FlameMaterial is null) || ((embers || dark) && EmberMaterial is null) )
		{
			Log.Warning( "Fire Aura Effect needs its flame and ember materials." );
			Enabled = false;
			return;
		}

		var layers = new List<AuraLayer>( 3 );
		if ( dark )
			layers.Add( CreateLayer( "Dark Embers", EmberMaterial, 0f, EmberRate, AuraLayerKind.DarkEmbers ) );
		if ( embers )
			layers.Add( CreateLayer( "Embers", EmberMaterial, EmissionIntensity, EmberRate, AuraLayerKind.Embers ) );
		if ( fire )
			layers.Add( CreateLayer( "Fire", FlameMaterial, EmissionIntensity, FlameRate, AuraLayerKind.Fire ) );
		_layers = layers.ToArray();
		RestartPreview();
	}

	protected override void OnDisabled()
	{
		foreach ( var layer in _layers )
			layer.Batch.Delete();

		_layers = [];
	}

	protected override void OnUpdate()
	{
		foreach ( var layer in _layers )
			layer.Batch.UpdateBoundsOrigin();

		if ( ManualPreview || _layers.Length == 0 )
			return;

		_frameRemainder += Time.Delta * StepsPerSecond;
		var steps = (int)_frameRemainder;
		_frameRemainder -= steps;
		AdvanceTo( Math.Min( _step + steps, PreviewEndFrame * StepsPerPreviewFrame ) );
		if ( _step * StepDuration >= Duration )
			GameObject.Destroy();
	}

	internal override void RestartPreview()
	{
		_seed = Game.Random.Next();
		_startTime = Time.Now;
		ResetSimulation();
	}

	internal override void BeginNextPreviewCycle() => RestartPreview();

	internal override void SeekPreview( int frame )
	{
		if ( !IsPreviewReady )
			return;

		var target = Math.Clamp( frame, 0, PreviewEndFrame ) * StepsPerPreviewFrame;
		if ( target < _step )
			ResetSimulation();

		AdvanceTo( target );
	}

	private AuraLayer CreateLayer( string name, Material material, float intensity, float rate, AuraLayerKind kind )
	{
		var root = new GameObject( GameObject, false, name );
		var effect = root.Components.Create<ParticleEffect>();
		var fire = kind == AuraLayerKind.Fire;
		effect.MaxParticles = Math.Clamp( (int)MathF.Ceiling( MathF.Max( 0f, rate ) * Duration ) + 1, 1, 8192 );
		var maxLifetime = fire ? MaxFlameLifetime : MaxEmberLifetime;
		maxLifetime = MathF.Max( 0.01f, maxLifetime );
		effect.Lifetime = new ParticleFloat( maxLifetime, maxLifetime );
		effect.ApplyShape = false;
		effect.ApplyColor = false;
		effect.ApplyAlpha = false;
		effect.LocalSpace = fire ? 1f : 0f;
		effect.Paused = true;
		root.Enabled = true;
		var batch = new FireParticleBatch( effect, material, !fire, fire, 0f )
		{
			EmissionIntensity = intensity,
			Dark = kind == AuraLayerKind.DarkEmbers
		};
		var layer = new AuraLayer( batch, MathF.Max( 0f, rate ), kind );
		effect.OnStep = ( particle, _ ) => UpdateParticle( layer, particle );
		return layer;
	}

	private void ResetSimulation()
	{
		_step = 0;
		_frameRemainder = 0f;
		var random = new Random( _seed );
		// Reserve the same random stream for each emitter when reviewed in isolation.
		Span<int> seeds = stackalloc int[] { random.Next(), random.Next(), random.Next() };
		foreach ( var layer in _layers )
		{
			layer.Batch.ResetPreview();
			layer.Random = new Random( seeds[(int)layer.Kind] );
			layer.Emitted = 0;
			layer.CurlOffset = new Vector3( 0.65f, 0.125f, 0.37f ) * (4096f * layer.Random.NextSingle());
		}
	}

	private void AdvanceTo( int target )
	{
		while ( _step < target )
		{
			_step++;
			foreach ( var layer in _layers )
			{
				layer.Batch.AdvancePreview( 1, StepDuration );
				var elapsed = MathF.Min( _step * StepDuration, EmissionDuration );
				var expected = (int)(elapsed * layer.Rate);
				while ( layer.Emitted < expected )
				{
					layer.Emitted++;
					if ( layer.Batch.Effect.ParticleCount < layer.Batch.Effect.MaxParticles )
						Emit( layer, layer.Emitted / layer.Rate );
				}
			}
		}
	}

	private void Emit( AuraLayer layer, float birthTime )
	{
		var random = layer.Random;
		var age = Math.Clamp( birthTime / EmissionDuration, 0f, 1f );
		var radius = Radius * RadiusOverEmission.Evaluate( age );
		var u = random.NextSingle() * MathF.Tau;
		var v = random.NextSingle() * MathF.Tau;
		var tube = MathF.Max( 0f, RingThicknessCm ) * 0.5f * MathF.Sqrt( random.NextSingle() );
		var ring = radius + tube * MathF.Cos( v );
		var offset = new Vector3( ring * MathF.Cos( u ), -ring * MathF.Sin( u ), tube * MathF.Sin( v ) );
		var effect = layer.Batch.Effect;
		var particle = effect.Emit( effect.WorldTransform.PointToWorld( (offset + SpawnOffsetCm) * InchesPerCentimeter ), 0f );

		var fire = layer.Kind == AuraLayerKind.Fire;
		var lifetime = fire ? FlameLifetime : new Vector2( EmberLifetimeMinimumScale * EmberLifetime, EmberLifetimeMaximumSeconds );
		var minSize = fire ? FlameSizeMin : Vector2.One * (EmberSize.x * EmberMinimumSizeScale);
		var maxSize = fire ? FlameSizeMax : EmberSize;
		var size = minSize + (maxSize - minSize) * new Vector2( random.NextSingle(), random.NextSingle() );
		particle.Velocity = effect.WorldRotation * (InitialVelocityCm * InchesPerCentimeter);
		particle.Set( InitialSizeKey, size * InchesPerCentimeter );
		particle.Set( LifetimeKey, MathF.Max( 0.01f, lifetime.x + (lifetime.y - lifetime.x) * random.NextSingle() ) );
		particle.Set( PreviousAgeKey, 0f );
		if ( fire )
			particle.Set( FireParticleBatch.NoiseScaleKey, 0.5f + 0.7f * random.NextSingle() );
		else
		{
			particle.Angles = new Angles( 0f, 0f, 360f * random.NextSingle() );
			particle.Set( VortexStrengthKey, VortexStrengthRange.x + (VortexStrengthRange.y - VortexStrengthRange.x) * random.NextSingle() );
		}

		UpdateParticle( layer, particle );
	}

	private void UpdateParticle( AuraLayer layer, Particle particle )
	{
		var lifetime = particle.Get<float>( LifetimeKey );
		// Keep the seeded visual lifetime independent of s&box's emitter lifetime.
		if ( particle.Age >= lifetime )
		{
			particle.Alpha = 0f;
			particle.Velocity = Vector3.Zero;
			return;
		}

		var age = Math.Clamp( particle.Age / lifetime, 0f, 1f );
		particle.Set( FireParticleBatch.LifetimeFadeKey, EndOfLifeCurve.Evaluate( age ) );
		var size = particle.Get<Vector2>( InitialSizeKey );
		if ( layer.Kind == AuraLayerKind.Fire )
		{
			size *= FlameSizeOverLife.Evaluate( age );
			particle.Alpha = FlameOpacityOverLife.Evaluate( age ) * FlameOpacity;
		}
		else
		{
			particle.Alpha = layer.Kind == AuraLayerKind.DarkEmbers ? DarkEmberOpacity : EmberOpacity;
			var delta = particle.Age - particle.Get<float>( PreviousAgeKey );
			particle.Set( PreviousAgeKey, particle.Age );
			if ( delta > 0f )
				UpdateEmberVelocity( layer, particle, delta );
		}

		particle.Size = new Vector3( size.x, size.y, 0f );
	}

	private void UpdateEmberVelocity( AuraLayer layer, Particle particle, float delta )
	{
		var effect = layer.Batch.Effect;
		var scale = effect.WorldScale;
		scale = new Vector3( MathF.Max( 0.0001f, scale.x ), MathF.Max( 0.0001f, scale.y ), MathF.Max( 0.0001f, scale.z ) );
		var position = particle.Position / scale / InchesPerCentimeter;
		position.y = -position.y;
		var scroll = new Vector3( 0.594406f, 1f, 1f );
		var curl = FireImpactCurlField.Sample( position, layer.CurlOffset, NoiseFrequency, scroll, _startTime + _step * StepDuration );
		curl.y = -curl.y;
		var center = effect.WorldTransform.PointToWorld( SpawnOffsetCm * InchesPerCentimeter );
		var towardOrigin = (center - particle.Position).Normal;
		var inward = new Vector3( towardOrigin.x, towardOrigin.y, 0f );
		var tangent = Vector3.Cross( Vector3.Up, towardOrigin );
		var force = curl * NoiseStrength + tangent * particle.Get<float>( VortexStrengthKey ) + inward * InwardAccelerationCm;
		particle.Velocity += force * (InchesPerCentimeter * delta);
	}

	private enum AuraLayerKind { DarkEmbers, Embers, Fire }

	private sealed class AuraLayer
	{
		internal AuraLayer( FireParticleBatch batch, float rate, AuraLayerKind kind )
		{
			Batch = batch;
			Rate = rate;
			Kind = kind;
		}

		internal FireParticleBatch Batch { get; }
		internal float Rate { get; }
		internal AuraLayerKind Kind { get; }
		internal Random Random { get; set; }
		internal int Emitted { get; set; }
		internal Vector3 CurlOffset { get; set; }
	}
	private static readonly Lazy<Curve> ImportedRadiusOverEmission = new( () => VfxCurves.FromSamples( RadiusLut ) );
	private static readonly Lazy<Curve> ImportedFlameSizeOverLife = new( () => VfxCurves.FromSamples( FireParticleCurves.FlameScaleLut ) );
	private static readonly Lazy<Curve> ImportedFlameOpacityOverLife = new( () => VfxCurves.FromSamples( FireParticleCurves.FlameBellOpacityLut ) );

}
