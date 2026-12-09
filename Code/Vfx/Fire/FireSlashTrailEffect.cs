using System;

namespace Shura;

[Title( "Weapon Fire" ), Category( "Shura / VFX" )]
public class FireSlashTrailEffect : VfxReviewEffect
{
	public enum WeaponEffect
	{
		SlashLoop,
		Slash,
		Sword
	}

	/// <summary>Choisit la simulation de frappe courte, de traînée continue ou de flammes d’épée.</summary>
	[Property] public WeaponEffect Variant { get; set; }
	/// <summary>Matériau appliqué à la bande du ruban.</summary>
	[Property, ShowIf( nameof( HasRibbon ), true )] public Material RibbonMaterial { get; set; }
	/// <summary>Matériau qui dessine les sprites de flammes.</summary>
	[Property, ShowIf( nameof( HasFlame ), true )] public Material FlameMaterial { get; set; }
	/// <summary>Matériau qui dessine les sprites de braises.</summary>
	[Property, ShowIf( nameof( HasEmbers ), true )] public Material EmberMaterial { get; set; }
	/// <summary>Règle la luminosité émise par les particules. La palette fournit les teintes.</summary>
	[Property] public float EmissionIntensity { get; set; } = 218f;
	/// <summary>Décale le point d’attache du ruban, en cm, dans le repère local de la source importée.</summary>
	[Property, ShowIf( nameof( HasRibbon ), true )] public Vector3 RibbonOffsetCm { get; set; }
	/// <summary>Décale le point de naissance des sprites de frappe, en cm, dans le repère local de la source importée.</summary>
	[Property, ShowIf( nameof( HasSlashSprites ), true )] public Vector3 ParticleOffsetCm { get; set; } = new( 0f, 0f, 50f );
	/// <summary>Largeur de référence du ruban, en cm.</summary>
	[Property, ShowIf( nameof( HasRibbon ), true )] public float RibbonWidthCm { get; set; } = 80f;
	/// <summary>Durée de vie d’un point du ruban, en secondes. Augmenter cette durée allonge la traînée à vitesse égale.</summary>
	[Property, ShowIf( nameof( HasRibbon ), true )] public float RibbonLifetime { get; set; } = 0.151282f;
	/// <summary>Nombre de points ajoutés au ruban par seconde. Une valeur élevée échantillonne plus finement le mouvement.</summary>
	[Property, ShowIf( nameof( HasRibbon ), true )] public float RibbonRate { get; set; } = 46.55456f;
	/// <summary>Nombre de flammes émises par seconde. 0 coupe cette émission.</summary>
	[Property, ShowIf( nameof( HasFlame ), true )] public float FlameRate { get; set; } = 182.15688f;
	/// <summary>Nombre de braises émises par seconde. 0 coupe cette émission.</summary>
	[Property, ShowIf( nameof( HasEmbers ), true )] public float EmberRate { get; set; } = 614.8954f;
	/// <summary>Deux bornes du tirage de la durée de vie des flammes, en secondes.</summary>
	[Property, ShowIf( nameof( HasFlame ), true )] public Vector2 FlameLifetime { get; set; } = new( 0.283717f, 0.138663f );
	/// <summary>Durée de vie de référence des braises, en secondes. La seconde couche de l’épée utilise sa propre plage.</summary>
	[Property, ShowIf( nameof( HasEmbers ), true )] public float EmberLifetime { get; set; } = 1f;
	/// <summary>Première borne de largeur et de hauteur au tirage de la taille des flammes, en cm.</summary>
	[Property, ShowIf( nameof( HasFlame ), true )] public Vector2 FlameSizeMinCm { get; set; } = new( 22.703896f, 35f );
	/// <summary>Seconde borne de largeur et de hauteur au tirage de la taille des flammes, en cm.</summary>
	[Property, ShowIf( nameof( HasFlame ), true )] public Vector2 FlameSizeMaxCm { get; set; } = new( 17.03206f, 25f );
	/// <summary>Dimensions de référence des sprites de braises, en cm.</summary>
	[Property, ShowIf( nameof( HasEmbers ), true )] public Vector2 EmberSizeCm { get; set; } = new( 1f, 1f );
	/// <summary>Règle la finesse des variations du champ de turbulence des couches concernées.</summary>
	[Property, ShowIf( nameof( UsesNoiseSettings ), true )] public float EmberNoiseFrequency { get; set; } = 48.164345f;
	/// <summary>Règle la force avec laquelle la turbulence écarte les particules de leur trajectoire.</summary>
	[Property, ShowIf( nameof( UsesNoiseSettings ), true )] public float EmberNoiseStrength { get; set; } = 618.3734f;
	/// <summary>Diamètre de la sphère de naissance, en cm. 0 concentre les naissances au point d’émission.</summary>
	[Property, ShowIf( nameof( HasSlashSprites ), true )] public float SpawnDiameterCm { get; set; }
	/// <summary>Diamètre du cylindre dans lequel naissent les flammes et les braises autour de la lame, en cm.</summary>
	[Property, ShowIf( nameof( HasSwordSprites ), true )] public float SwordDiameterCm { get; set; } = 12f;
	/// <summary>Déplace le cylindre de naissance le long des axes locaux de l’épée, en cm.</summary>
	[Property, ShowIf( nameof( HasSwordSprites ), true )] public Vector3 SwordOffsetCm { get; set; }
	/// <summary>Ajoute une vitesse initiale commune sur les axes locaux de l’émetteur, en cm/s.</summary>
	[Property, ShowIf( nameof( HasSprites ), true )] public Vector3 InitialVelocityCm { get; set; }
	/// <summary>Durée d’émission de la frappe courte, en secondes. Le ruban et les sprites s’éteignent ensuite selon leur durée de vie.</summary>
	[Property, ShowIf( nameof( IsShortSlash ), true )] public float EmissionDuration { get; set; } = 0.6f;
	/// <summary>Longueur du cylindre d’émission le long de la lame, en cm.</summary>
	[Property, ShowIf( nameof( HasSwordSprites ), true )] public float SwordLengthCm { get; set; } = 160f;
	/// <summary>Avance le rendu des sprites de l’épée vers la caméra, en cm, pour limiter les intersections visuelles.</summary>
	[Property, ShowIf( nameof( HasSwordSprites ), true )] public float SwordCameraOffsetCm { get; set; } = 30f;

	/// <summary>Facteur donnant la première borne du tirage de durée de vie des braises, sauf pour Ember2 de l’épée.</summary>
	[Property, Group( "Motion" ), ShowIf( nameof( HasEmbers ), true )] public float EmberLifetimeMinimumScale { get; set; } = 0.6f;
	/// <summary>Deux bornes de durée de vie des braises Ember2 de l’épée, en secondes.</summary>
	[Property, Group( "Motion" ), ShowIf( nameof( HasSwordEmber2 ), true )] public Vector2 SwordEmber2Lifetime { get; set; } = new( 0.7f, 2f );
	/// <summary>Facteur donnant la borne basse du tirage de taille des braises.</summary>
	[Property, Group( "Appearance" ), ShowIf( nameof( HasEmbers ), true )] public float EmberMinimumSizeScale { get; set; } = 0.55f;
	/// <summary>Gain d’opacité multipliant la courbe des flammes.</summary>
	[Property, Group( "Appearance" ), ShowIf( nameof( HasFlame ), true )] public float FlameOpacity { get; set; } = 15f;
	/// <summary>Deux bornes de freinage des braises de l’épée.</summary>
	[Property, Group( "Motion" ), ShowIf( nameof( HasSwordEmbers ), true )] public Vector2 SwordEmberDragRange { get; set; } = new( 2f, 3f );
	/// <summary>Force de turbulence des flammes. 0 désactive cette force.</summary>
	[Property, Group( "Motion" ), ShowIf( nameof( HasFlame ), true )] public float FlameTurbulenceStrength
	{
		get => _flameTurbulenceStrength ?? (IsSword ? 0f : IsShortSlash ? EmberNoiseStrength : 20.783f);
		set => _flameTurbulenceStrength = value;
	}
	/// <summary>Fréquence spatiale du champ de turbulence des flammes.</summary>
	[Property, Group( "Motion" ), ShowIf( nameof( HasFlame ), true )] public float FlameTurbulenceFrequency
	{
		get => _flameTurbulenceFrequency ?? (IsSword ? 0f : IsShortSlash ? EmberNoiseFrequency : 31.7638f);
		set => _flameTurbulenceFrequency = value;
	}
	/// <summary>Opacité de référence de l’émetteur Ember1 avant son fondu.</summary>
	[Property, Group( "Appearance" ), ShowIf( nameof( HasEmber1 ), true )] public float Ember1Opacity
	{
		get => _ember1Opacity ?? (IsSword ? 25f : 15f);
		set => _ember1Opacity = value;
	}
	/// <summary>Opacité de référence de l’émetteur Ember2 avant son fondu.</summary>
	[Property, Group( "Appearance" ), ShowIf( nameof( HasEmber2 ), true )] public float Ember2Opacity
	{
		get => _ember2Opacity ?? (IsSword ? 15f : 25f);
		set => _ember2Opacity = value;
	}

	private float? _flameTurbulenceStrength;
	private float? _flameTurbulenceFrequency;
	private float? _ember1Opacity;
	private float? _ember2Opacity;

	/// <summary>Échelle des flammes au fil de leur vie. L’axe horizontal représente la progression de 0 à 1.</summary>
	[Property, Group( "Curves" ), ShowIf( nameof( HasFlame ), true )] public Curve FlameSizeOverLife { get; set; } = ImportedFlameSizeOverLife.Value;
	/// <summary>Opacité des flammes au fil de leur vie, avant Flame Opacity. L’axe horizontal représente la progression de 0 à 1.</summary>
	[Property, Group( "Curves" ), ShowIf( nameof( HasFlame ), true )] public Curve FlameOpacityOverLife { get; set; } = ImportedFlameOpacityOverLife.Value;
	/// <summary>Opacité de chaque point du ruban au cours de sa vie. L’axe horizontal représente la progression de 0 à 1.</summary>
	[Property, Group( "Curves" ), ShowIf( nameof( HasRibbon ), true )] public Curve RibbonOpacityOverLife { get; set; } = VfxCurves.EndOfLife;
	public override bool UsesEndOfLifeCurve => HasSprites;

	public bool HasEmber1 => IncludesEmitter( "Ember1" );
	public bool HasEmber2 => IncludesEmitter( "Ember2" );
	public bool HasSwordEmber2 => IsSword && HasEmber2;
	public bool HasSwordEmbers => IsSword && HasEmbers;
	public bool HasRibbon => !IsSword && IncludesEmitter( "Trail" );
	public bool HasFlame => IncludesEmitter( "Fire" );
	public bool HasEmbers => HasEmber1 || HasEmber2;
	public bool HasSprites => HasFlame || HasEmbers;
	public bool IsShortSlash => Variant == WeaponEffect.Slash;
	public bool HasSlashSprites => !IsSword && (HasFlame || HasEmbers);
	public bool HasSwordSprites => IsSword && (HasFlame || HasEmbers);
	public bool UsesNoiseSettings => HasEmbers || (Variant == WeaponEffect.Slash && HasFlame);

	private const float InchesPerCentimeter = 1f / 2.54f;
	private const int StepsPerFrame = 2;
	private const int StepsPerSecond = PreviewFramesPerSecond * StepsPerFrame;
	private const float StepDuration = 1f / StepsPerSecond;
	private const string LifetimeKey = "fire-slash-lifetime";
	private const string SizeKey = "fire-slash-size";
	private const string AgeKey = "fire-slash-previous-age";
	private const string SpawnIndexKey = "fire-slash-spawn-index";

	private FireSlashRibbon _ribbon;
	private FireSlashPreviewMotion _previewMotion;
	private SpriteLayer[] _sprites = [];
	private Transform _previousPose;
	private int _seed;
	private int _step;
	private int _ribbonEmitted;
	private float _frameRemainder;
	private float _startTime;
	private float _stopTime;
	private bool _initialized;

	private bool IsSword => Variant == WeaponEffect.Sword;
	private float SystemDuration => IsShortSlash ? MathF.Max( 0f, EmissionDuration ) : float.PositiveInfinity;
	private float MaxParticleLifetime
	{
		get
		{
			var lifetime = _ribbon is not null ? RibbonLifetime : 0f;
			foreach ( var layer in _sprites )
				lifetime = MathF.Max( lifetime, MathF.Max( layer.Definition.Lifetime.x, layer.Definition.Lifetime.y ) );
			return lifetime;
		}
	}
	private float PreviewEmissionDuration => MathF.Min( _previewMotion?.Duration ?? float.PositiveInfinity, SystemDuration );
	private float Elapsed => _step * StepDuration;
	internal override bool IsPreviewReady => ManualPreview && _initialized && _previewMotion?.Duration > 0f;
	internal override int PreviewFrame => _step / StepsPerFrame;
	internal override int PreviewEndFrame => IsPreviewReady
		? (int)MathF.Ceiling( (PreviewEmissionDuration + MaxParticleLifetime) * PreviewFramesPerSecond )
		: 0;

	protected override void OnEnabled()
	{
		var trail = HasRibbon;
		var fire = HasFlame;
		var ember1 = IncludesEmitter( "Ember1" );
		var ember2 = IncludesEmitter( "Ember2" );
		if ( !(trail || fire || ember1 || ember2) || (trail && RibbonMaterial is null)
			|| (fire && FlameMaterial is null) || ((ember1 || ember2) && EmberMaterial is null) )
		{
			Log.Warning( "Weapon Fire is missing one of its renderer materials." );
			Enabled = false;
			return;
		}

		_ribbon = trail ? new FireSlashRibbon( Scene, RibbonMaterial, EmissionIntensity, RibbonOpacityOverLife ) : null;
		var previewPath = Variant switch
		{
			WeaponEffect.Slash => FireSlashPreviewMotion.KwangSlashPath,
			WeaponEffect.Sword => FireSlashPreviewMotion.KwangSwordPath,
			_ => FireSlashPreviewMotion.StaffSpinPath
		};
		_previewMotion = ManualPreview ? new FireSlashPreviewMotion( previewPath ) : null;
		var emberLifetime = new Vector2( EmberLifetime * EmberLifetimeMinimumScale, EmberLifetime );
		var emberSizeMin = EmberSizeCm * EmberMinimumSizeScale;
		var shortSlash = Variant == WeaponEffect.Slash;
		var flameScroll = shortSlash ? Vector3.One : Vector3.Forward;
		var layers = new List<SpriteLayer>( 3 );
		if ( fire )
		{
			layers.Add( CreateSprites( 0, "Fire", FlameMaterial, EmissionIntensity, FlameRate, FlameLifetime, FlameSizeMinCm, FlameSizeMaxCm,
				FlameTurbulenceFrequency, FlameTurbulenceStrength, IsSword ? Vector3.Forward : flameScroll, FlameOpacity, true ) );
		}
		if ( ember1 )
		{
			layers.Add( CreateSprites( 1, "Ember1", EmberMaterial, EmissionIntensity, EmberRate, emberLifetime,
				emberSizeMin, EmberSizeCm, EmberNoiseFrequency, EmberNoiseStrength, IsSword ? new( 1f, 0f, 1f ) : Vector3.One,
				Ember1Opacity ) );
		}
		if ( ember2 )
		{
			layers.Add( CreateSprites( 2, "Ember2", EmberMaterial, EmissionIntensity, EmberRate, IsSword ? SwordEmber2Lifetime : emberLifetime,
				emberSizeMin, EmberSizeCm, EmberNoiseFrequency, EmberNoiseStrength, IsSword ? new( 0f, 1f, 0f ) : new( 0f, -1f, 1f ),
				Ember2Opacity ) );
		}
		_sprites = layers.ToArray();
		_initialized = true;
		RestartPreview();
	}

	protected override void OnDisabled()
	{
		_ribbon?.Delete();
		_ribbon = null;
		_initialized = false;
		foreach ( var layer in _sprites )
			layer.Batch.Delete();

		_sprites = [];
	}

	/// <summary>Stops spawning points and sprites, then lets the existing trail expire.</summary>
	public override void StopEmission() => _stopTime = MathF.Min( Elapsed, _stopTime );

	protected override void OnUpdate()
	{
		if ( ManualPreview || !_initialized || Elapsed >= _stopTime + MaxParticleLifetime + StepDuration )
			return;

		var pose = WorldTransform;
		var passedFrames = Time.Delta * StepsPerSecond;
		var previousRemainder = _frameRemainder;
		_frameRemainder += passedFrames;
		var steps = (int)_frameRemainder;
		_frameRemainder -= steps;
		for ( var i = 1; i <= steps; i++ )
		{
			var blend = Math.Clamp( (i - previousRemainder) / passedFrames, 0f, 1f );
			Advance( global::Transform.Lerp( _previousPose, pose, blend, true ) );
		}

		_previousPose = pose;
	}

	internal override void RestartPreview()
	{
		_seed = Game.Random.Next();
		_startTime = Time.Now;
		ResetSimulation();
	}


	internal override void SeekPreview( int frame )
	{
		if ( !IsPreviewReady )
			return;

		var target = Math.Clamp( frame, 0, PreviewEndFrame ) * StepsPerFrame;
		if ( target < _step )
			ResetSimulation();

		while ( _step < target )
			Advance( PreviewPose( (_step + 1) * StepDuration ) );
	}

	private void ResetSimulation()
	{
		_step = 0;
		_ribbonEmitted = 0;
		_frameRemainder = 0f;
		_stopTime = ManualPreview ? PreviewEmissionDuration : SystemDuration;
		_previousPose = WorldTransform;
		_simulationPose = ManualPreview ? PreviewPose( 0f ) : WorldTransform;
		_ribbon?.Clear();
		var random = new Random( _seed );
		Span<int> seeds = stackalloc int[] { random.Next(), random.Next(), random.Next() };
		foreach ( var layer in _sprites )
		{
			layer.Batch.ResetPreview();
			if ( IsSword && layer.Definition.IsFire )
				layer.Batch.LocalSimulationPose = _simulationPose;
			layer.Emitted = 0;
			layer.Random = new Random( seeds[layer.SeedIndex] );
			layer.CurlOffset = new Vector3( 0.65f, 0.125f, 0.37f ) * (4096f * layer.Random.NextSingle());
		}
	}

	private Transform _simulationPose;

	private void Advance( Transform pose )
	{
		var previousTime = Elapsed;
		_step++;
		var emissionTime = MathF.Min( Elapsed, _stopTime );
		foreach ( var layer in _sprites )
		{
			if ( IsSword && layer.Definition.IsFire )
				layer.Batch.LocalSimulationPose = pose;

			layer.Batch.AdvancePreview( 1, StepDuration );
			layer.Batch.UpdateBoundsOrigin();
			var expected = (int)(emissionTime * layer.Definition.Rate);
			while ( layer.Emitted < expected )
			{
				var birth = ++layer.Emitted / layer.Definition.Rate;
				if ( layer.Batch.Effect.ParticleCount < layer.Batch.Effect.MaxParticles )
					EmitSprite( layer, InterpolateBirth( pose, previousTime, birth ) );
			}
		}

		if ( _ribbon is not null )
			AdvanceRibbon( pose, previousTime, emissionTime );

		_simulationPose = pose;
	}

	private void AdvanceRibbon( Transform pose, float previousTime, float emissionTime )
	{
		var expectedPoints = (int)(emissionTime * MathF.Max( 0f, RibbonRate ));
		while ( _ribbonEmitted < expectedPoints )
		{
			var birth = ++_ribbonEmitted / RibbonRate;
			var atBirth = InterpolateBirth( pose, previousTime, birth );
			var center = atBirth.Position + atBirth.Rotation * UnrealPosition( RibbonOffsetCm );
			var halfWidth = atBirth.Rotation * Vector3.Up * (RibbonWidthCm * InchesPerCentimeter * 0.5f);
			_ribbon.Add( center, halfWidth, birth );
		}

		_ribbon.Advance( Elapsed, RibbonLifetime );
	}

	private Transform InterpolateBirth( Transform pose, float previousTime, float birth ) =>
		global::Transform.Lerp( _simulationPose, pose, Math.Clamp( (birth - previousTime) / StepDuration, 0f, 1f ), true );

	private Transform PreviewPose( float time ) => _previewMotion?.GetPose( time, WorldTransform ) ?? WorldTransform;

	private SpriteLayer CreateSprites( int seedIndex, string name, Material material, float intensity, float rate, Vector2 lifetime,
		Vector2 sizeMin, Vector2 sizeMax, float frequency, float force, Vector3 scroll, float alpha, bool fire = false )
	{
		var root = new GameObject( GameObject, false, name );
		var effect = root.Components.Create<ParticleEffect>();
		rate = MathF.Max( 0f, rate );
		var maxLifetime = MathF.Max( 0.01f, MathF.Max( lifetime.x, lifetime.y ) );
		effect.MaxParticles = Math.Clamp( (int)MathF.Ceiling( rate * (maxLifetime + 2f * StepDuration) ) + 1, 1, 8192 );
		effect.Lifetime = new ParticleFloat( maxLifetime, maxLifetime );
		effect.ApplyShape = false;
		effect.ApplyColor = false;
		effect.ApplyAlpha = false;
		effect.Paused = true;
		root.Enabled = true;
		var pivot = new Vector2( 0.5f, fire ? 0.75f : 0.5f );
		var cameraOffset = IsSword ? SwordCameraOffsetCm * InchesPerCentimeter : 0f;
		var batch = new FireParticleBatch( effect, material, true, fire, cameraOffset, fire, pivot )
		{
			EmissionIntensity = intensity
		};
		var layer = new SpriteLayer( seedIndex, batch, new SpriteDefinition( rate, lifetime, sizeMin, sizeMax, frequency, force, scroll, alpha, fire ) );
		effect.OnStep = ( particle, _ ) => UpdateSprite( particle, layer );
		return layer;
	}

	private void EmitSprite( SpriteLayer layer, Transform pose )
	{
		var settings = layer.Definition;
		var random = layer.Random;
		var position = pose.Position + pose.Rotation * UnrealPosition( ParticleOffsetCm );
		if ( IsSword )
		{
			var radius = MathF.Max( 0f, SwordDiameterCm ) * 0.5f * MathF.Sqrt( random.NextSingle() );
			var angle = MathF.Tau * random.NextSingle();
			var height = SwordLengthCm * (random.NextSingle() - 0.5f);
			var local = UnrealPosition( new( radius * MathF.Cos( angle ), radius * MathF.Sin( angle ), height ) )
				+ SwordOffsetCm * InchesPerCentimeter;
			position = settings.IsFire ? local : pose.PointToWorld( local );
		}
		else
			position += pose.Rotation * (VfxSpawnVolume.SampleSphere( random, SpawnDiameterCm ) * InchesPerCentimeter);
		var particle = layer.Batch.Effect.Emit( position, 0f );
		var lifetime = settings.Lifetime.x + (settings.Lifetime.y - settings.Lifetime.x) * random.NextSingle();
		var size = settings.MinSize + (settings.MaxSize - settings.MinSize) * new Vector2( random.NextSingle(), random.NextSingle() );
		var velocity = InitialVelocityCm * InchesPerCentimeter;
		particle.Velocity = IsSword && settings.IsFire ? velocity : pose.Rotation * velocity;
		particle.Set( SizeKey, size * InchesPerCentimeter );
		particle.Set( LifetimeKey, MathF.Max( 0.01f, lifetime ) );
		particle.Set( AgeKey, 0f );
		particle.Set( SpawnIndexKey, layer.Emitted );
		UpdateSprite( particle, layer );
	}

	private void UpdateSprite( Particle particle, SpriteLayer layer )
	{
		var lifetime = particle.Get<float>( LifetimeKey );
		if ( particle.Age >= lifetime )
		{
			particle.Alpha = 0f;
			particle.Velocity = Vector3.Zero;
			return;
		}

		var settings = layer.Definition;
		var age = Math.Clamp( particle.Age / lifetime, 0f, 1f );
		particle.Set( FireParticleBatch.LifetimeFadeKey, EndOfLifeCurve.Evaluate( age ) );
		var size = particle.Get<Vector2>( SizeKey );
		particle.Alpha = settings.Alpha;
		if ( settings.IsFire )
		{
			size *= FlameSizeOverLife.Evaluate( age );
			particle.Alpha *= FlameOpacityOverLife.Evaluate( age );
			// Niagara writes the two random Dynamic Material Parameters in Particle Update.
			var sample = unchecked( (uint)_seed + 747796405u * (uint)particle.Get<int>( SpawnIndexKey ) + 2891336453u * (uint)_step );
			particle.Set( FireParticleBatch.NoiseScaleKey, 0.5f + 0.7f * UnitFloat( sample ) );
			particle.Set( FireParticleBatch.DistortionStrengthKey, 0.1f + 0.1f * UnitFloat( ~sample ) );
		}
		particle.Size = new Vector3( size.x, size.y, 0f );

		var delta = particle.Age - particle.Get<float>( AgeKey );
		particle.Set( AgeKey, particle.Age );
		if ( delta > 0f && settings.Force > 0f )
		{
			var positionCm = new Vector3( particle.Position.x, -particle.Position.y, particle.Position.z )
				/ InchesPerCentimeter / _simulationPose.Scale;
			var curl = FireImpactCurlField.Sample( positionCm, layer.CurlOffset, settings.Frequency, settings.Scroll, _startTime + Elapsed );
			curl.y = -curl.y;
			particle.Velocity += curl * (settings.Force * InchesPerCentimeter * delta);
			if ( IsSword )
			{
				var sample = unchecked( (uint)_seed + 3266489917u * (uint)particle.Get<int>( SpawnIndexKey )
					+ 668265263u * (uint)_step + (uint)settings.Alpha );
				var drag = SwordEmberDragRange.x + (SwordEmberDragRange.y - SwordEmberDragRange.x) * UnitFloat( sample );
				particle.Velocity /= 1f + drag * delta;
			}
		}
	}

	private static Vector3 UnrealPosition( Vector3 value ) =>
		new Vector3( value.x, -value.y, value.z ) * InchesPerCentimeter;

	private static float UnitFloat( uint value )
	{
		// Mix the spawn index and simulation step independently of the particle callback order.
		value = unchecked( (value ^ (value >> 16)) * 0x7feb352du );
		value = unchecked( (value ^ (value >> 15)) * 0x846ca68bu );
		value ^= value >> 16;
		return (value >> 8) * (1f / 16777216f);
	}

	private readonly record struct SpriteDefinition( float Rate, Vector2 Lifetime, Vector2 MinSize, Vector2 MaxSize,
		float Frequency, float Force, Vector3 Scroll, float Alpha, bool IsFire );

	private sealed class SpriteLayer
	{
		internal SpriteLayer( int seedIndex, FireParticleBatch batch, SpriteDefinition definition )
		{
			SeedIndex = seedIndex;
			Batch = batch;
			Definition = definition;
		}
		internal int SeedIndex { get; }
		internal FireParticleBatch Batch { get; }
		internal SpriteDefinition Definition { get; }
		internal Random Random { get; set; }
		internal int Emitted { get; set; }
		internal Vector3 CurlOffset { get; set; }
	}
	private static readonly Lazy<Curve> ImportedFlameSizeOverLife = new( () => VfxCurves.FromSamples( FireParticleCurves.FlameScaleLut ) );
	private static readonly Lazy<Curve> ImportedFlameOpacityOverLife = new( () => VfxCurves.FromSamples( FireParticleCurves.FlameBellOpacityLut ) );

}
