using System;

namespace Shura;

[Title( "Fire Impact Effect" ), Category( "Shura / VFX" )]
public class FireImpactEffect : VfxReviewEffect
{
	/// <summary>Matériau qui dessine les sprites de flammes.</summary>
	[Property, ShowIf( nameof( HasFlame ), true )] public Material FlameMaterial { get; set; }
	/// <summary>Matériau qui dessine le flash lumineux de l’impact.</summary>
	[Property, ShowIf( nameof( HasFlare ), true )] public Material FlareMaterial { get; set; }
	/// <summary>Matériau qui dessine les étincelles de l’impact.</summary>
	[Property, ShowIf( nameof( HasSpark ), true )] public Material SparkMaterial { get; set; }
	/// <summary>Règle la luminosité émise par les particules. La palette fournit les teintes.</summary>
	[Property] public float EmissionIntensity { get; set; } = 136.888626f;
	/// <summary>Multiplie l’émission du flash et des étincelles. La couche de flammes utilise directement Emission Intensity.</summary>
	[Property, ShowIf( nameof( HasBrightness ), true )] public float Brightness { get; set; } = 1114.6604f;
	/// <summary>Nombre de flammes lancées au déclenchement de l’impact.</summary>
	[Property, ShowIf( nameof( HasFlame ), true ), Range( 0, 64 )] public int FlameCount { get; set; } = 15;
	/// <summary>Durée de vie maximale des flammes, en secondes. Le tirage couvre 60 à 100 % de cette valeur.</summary>
	[Property, ShowIf( nameof( HasFlame ), true )] public float FlameLifetime { get; set; } = 0.435898f;
	/// <summary>Première borne de largeur et de hauteur au tirage de la taille des flammes, en cm.</summary>
	[Property, ShowIf( nameof( HasFlame ), true )] public Vector2 FlameSizeMin { get; set; } = new( 66f, 66f );
	/// <summary>Seconde borne de largeur et de hauteur au tirage de la taille des flammes, en cm.</summary>
	[Property, ShowIf( nameof( HasFlame ), true )] public Vector2 FlameSizeMax { get; set; } = new( 45f, 55f );
	/// <summary>Deux bornes du tirage de la vitesse initiale des flammes, en cm/s.</summary>
	[Property, ShowIf( nameof( HasFlame ), true )] public Vector2 FlameSpeedRange { get; set; } = new( 155f, 255f );
	/// <summary>Largeur et longueur de référence du flash, en cm, avant sa courbe de croissance.</summary>
	[Property, ShowIf( nameof( HasFlare ), true )] public Vector2 FlareSize { get; set; } = new( 11f, 666f );
	/// <summary>Durée de vie du flash, en secondes.</summary>
	[Property, ShowIf( nameof( HasFlare ), true )] public float FlareLifetime { get; set; } = 0.16f;
	/// <summary>Nombre d’étincelles lancées au déclenchement de l’impact.</summary>
	[Property, ShowIf( nameof( HasSpark ), true ), Range( 0, 128 )] public int SparkCount { get; set; } = 55;
	/// <summary>Durée de vie maximale des étincelles, en secondes. Le tirage couvre 50 à 100 % de cette valeur.</summary>
	[Property, ShowIf( nameof( HasSpark ), true )] public float SparkLifetime { get; set; } = 1f;
	/// <summary>Échelle de base d’une étincelle, en cm, avant son étirement et sa décroissance.</summary>
	[Property, ShowIf( nameof( HasSpark ), true )] public float SparkSize { get; set; } = 1.583845f;
	/// <summary>Vitesse de base des étincelles, en cm/s. Le tirage couvre 100 à 150 % de cette valeur.</summary>
	[Property, ShowIf( nameof( HasSpark ), true )] public float SparkSpeed { get; set; } = 1068.52063f;
	/// <summary>Multiplie les dimensions et les distances parcourues dans l’impact. 1 conserve l’échelle de référence.</summary>
	[Property, Range( 0.1f, 4f )] public float SizeMultiplier { get; set; } = 1f;
	/// <summary>Relance l’impact après la fin des particules. À laisser désactivé sur un impact ponctuel en jeu.</summary>
	[Property] public bool LoopPreview { get; set; }
	/// <summary>Décale la naissance de la couche sur les axes locaux de l’émetteur, en cm.</summary>
	[Property, Group( "Emission" )] public Vector3 SpawnOffsetCm { get; set; }
	/// <summary>Diamètre de la sphère de naissance, en cm. 0 concentre les naissances au point d’émission.</summary>
	[Property, Group( "Emission" ), ShowIf( nameof( HasMovingParticles ), true )] public float SpawnDiameterCm { get; set; }
	/// <summary>Ajoute une vitesse initiale commune sur les axes locaux de l’émetteur, en cm/s.</summary>
	[Property, Group( "Motion" ), ShowIf( nameof( HasMovingParticles ), true )] public Vector3 InitialVelocityCm { get; set; }
	/// <summary>Accélération verticale des étincelles, en cm/s². Une valeur positive les fait tomber.</summary>
	[Property, Group( "Motion" ), ShowIf( nameof( HasSpark ), true )] public float SparkGravityCm { get; set; } = 980f;
	/// <summary>Intensité de l’accélération irrégulière des étincelles, en cm/s². 0 retire cette turbulence.</summary>
	[Property, Group( "Motion" ), ShowIf( nameof( HasSpark ), true )] public float SparkTurbulenceCm { get; set; } = 2555f;
	/// <summary>Bornes du freinage des étincelles, en s⁻¹. Baisser les deux valeurs leur permet d’aller plus loin à vitesse de départ et durée de vie égales. 0 enlève le freinage.</summary>
	[Property, Group( "Motion" ), ShowIf( nameof( HasSpark ), true )]
	public Vector2 SparkDragRange { get; set; } = new( 8f, 9f );

	/// <summary>Borne basse du multiplicateur de durée de vie des flammes. 1 donne la même durée à toutes.</summary>
	[Property, Group( "Motion" ), ShowIf( nameof( HasFlame ), true )] public float FlameMinimumLifetimeScale { get; set; } = 0.6f;
	/// <summary>Borne basse du multiplicateur de durée de vie des étincelles.</summary>
	[Property, Group( "Motion" ), ShowIf( nameof( HasSpark ), true )] public float SparkMinimumLifetimeScale { get; set; } = 0.5f;
	/// <summary>Borne haute de variation de vitesse par rapport à Spark Speed.</summary>
	[Property, Group( "Motion" ), ShowIf( nameof( HasSpark ), true )] public float SparkMaximumSpeedScale { get; set; } = 1.5f;
	/// <summary>Distance dont le flash est avancé vers la caméra, en cm avant Size Multiplier.</summary>
	[Property, Group( "Appearance" ), ShowIf( nameof( HasFlare ), true )] public float FlareCameraOffsetCm { get; set; } = 80f;
	/// <summary>Gain d’opacité appliqué à la courbe de chaque flamme.</summary>
	[Property, Group( "Appearance" ), ShowIf( nameof( HasFlame ), true )] public float FlameOpacity { get; set; } = 15f;
	/// <summary>Gain d’opacité appliqué à la courbe du flash.</summary>
	[Property, Group( "Appearance" ), ShowIf( nameof( HasFlare ), true )] public float FlareOpacity { get; set; } = 5f;
	/// <summary>Gain d’opacité appliqué à la courbe des étincelles.</summary>
	[Property, Group( "Appearance" ), ShowIf( nameof( HasSpark ), true )] public float SparkOpacity { get; set; } = 5f;
	/// <summary>Intervalle demandé entre les répétitions. Chaque répétition attend aussi la fin de vie des particules.</summary>
	[Property, Group( "Emission" ), ShowIf( nameof( LoopPreview ), true )] public float LoopIntervalSeconds { get; set; } = 2.4f;

	/// <summary>Échelle de taille des flammes au fil de leur vie. L’axe horizontal représente la progression de 0 à 1.</summary>
	[Property, Group( "Curves" ), ShowIf( nameof( HasFlame ), true )] public Curve FlameSizeOverLife { get; set; } = ImportedFlameSizeOverLife.Value;
	/// <summary>Opacité des flammes au fil de leur vie, avant Flame Opacity. L’axe horizontal représente la progression de 0 à 1.</summary>
	[Property, Group( "Curves" ), ShowIf( nameof( HasFlame ), true )] public Curve FlameOpacityOverLife { get; set; } = ImportedFlameOpacityOverLife.Value;
	/// <summary>Échelle du flash au fil de sa vie. L’axe horizontal représente la progression de 0 à 1.</summary>
	[Property, Group( "Curves" ), ShowIf( nameof( HasFlare ), true )] public Curve FlareSizeOverLife { get; set; } = ImportedFlareSizeOverLife.Value;
	/// <summary>Opacité du flash au fil de sa vie, avant Flare Opacity. L’axe horizontal représente la progression de 0 à 1.</summary>
	[Property, Group( "Curves" ), ShowIf( nameof( HasFlare ), true )] public Curve FlareOpacityOverLife { get; set; } = ImportedFlareOpacityOverLife.Value;
	/// <summary>Largeur relative de chaque étincelle au fil de sa vie. L’axe horizontal représente la progression de 0 à 1.</summary>
	[Property, Group( "Curves" ), ShowIf( nameof( HasSpark ), true )] public Curve SparkWidthOverLife { get; set; } = ImportedSparkWidthOverLife.Value;
	/// <summary>Longueur relative de chaque étincelle au fil de sa vie. L’axe horizontal représente la progression de 0 à 1.</summary>
	[Property, Group( "Curves" ), ShowIf( nameof( HasSpark ), true )] public Curve SparkLengthOverLife { get; set; } = ImportedSparkLengthOverLife.Value;
	/// <summary>Opacité des étincelles au fil de leur vie, avant Spark Opacity. L’axe horizontal représente la progression de 0 à 1.</summary>
	[Property, Group( "Curves" ), ShowIf( nameof( HasSpark ), true )] public Curve SparkOpacityOverLife { get; set; } = ImportedSparkOpacityOverLife.Value;
	public override bool UsesEndOfLifeCurve => true;

	public bool HasMovingParticles => HasFlame || HasSpark;

	public bool HasFlame => IncludesEmitter( "Fire" );
	public bool HasFlare => IncludesEmitter( "Flare" );
	public bool HasSpark => IncludesEmitter( "Spark" );
	public bool HasBrightness => HasFlare || HasSpark;

	private const float InchesPerCentimeter = 1f / 2.54f;
	private const float PreviewStep = 1f / PreviewFramesPerSecond;
	private const string SpawnRandomKey = "fire-impact-spawn-random";
	private const string SparkPreviousAgeKey = "fire-spark-previous-age";

	// GPU curve tables in NS_Hit_Fire_Once.T3D. Niagara interpolates between samples.
	private static readonly float[] FlashOpacityLut =
	[
		0.000000f, 0.159067f, 0.325462f, 0.494289f, 0.660655f, 0.819664f, 0.966419f, 1.096028f,
		1.203593f, 1.284221f, 1.333015f, 1.345081f, 1.316443f, 1.273719f, 1.231123f, 1.188689f,
		1.146452f, 1.104446f, 1.062704f, 1.021261f, 0.980150f, 0.939407f, 0.899065f, 0.859158f,
		0.819720f, 0.780785f, 0.742388f, 0.704563f, 0.667343f, 0.630763f, 0.594857f, 0.559658f,
		0.525202f, 0.491522f, 0.458653f, 0.426627f, 0.395481f, 0.365246f, 0.335959f, 0.307652f,
		0.280360f, 0.254117f, 0.228958f, 0.204915f, 0.182024f, 0.160318f, 0.139831f, 0.120599f,
		0.102654f, 0.086030f, 0.070763f, 0.056886f, 0.044432f, 0.033438f, 0.023935f, 0.015959f,
		0.009543f, 0.004722f, 0.001530f, 0.000000f,
	];

	private static readonly float[] FlareScaleLut =
	[
		0.000000f, 0.045700f, 0.090861f, 0.135330f, 0.178954f, 0.221580f, 0.263054f, 0.303223f,
		0.341934f, 0.379033f, 0.414366f, 0.447782f, 0.479126f, 0.508245f, 0.534985f, 0.559194f,
		0.580719f, 0.599405f, 0.615099f, 0.627920f, 0.640087f, 0.652121f, 0.664014f, 0.675760f,
		0.687352f, 0.698784f, 0.710050f, 0.721142f, 0.732055f, 0.742781f, 0.753314f, 0.763648f,
		0.773776f, 0.783691f, 0.793387f, 0.802858f, 0.812097f, 0.821097f, 0.829851f, 0.838355f,
		0.846599f, 0.854579f, 0.862288f, 0.869718f, 0.876865f, 0.883720f, 0.890278f, 0.896531f,
		0.902474f, 0.908100f, 0.913402f, 0.918374f, 0.923009f, 0.927301f, 0.931243f, 0.934829f,
		0.938051f, 0.940904f, 0.943382f, 0.945476f, 0.947181f, 0.948491f, 0.949399f, 0.949898f,
		0.939560f, 0.904762f, 0.869963f, 0.835165f, 0.800366f, 0.765568f, 0.730769f, 0.695971f,
		0.661172f, 0.626374f, 0.591575f, 0.556777f, 0.521978f, 0.487179f, 0.452381f, 0.417582f,
		0.382784f, 0.347985f, 0.313187f, 0.278388f, 0.243590f, 0.208791f, 0.173993f, 0.139194f,
		0.104396f, 0.069597f, 0.034799f, 0.000000f,
	];

	private static readonly float[] FlameOpacityLut =
	[
		0.000000f, 0.001607f, 0.006300f, 0.013890f, 0.024187f, 0.037001f, 0.052141f, 0.069418f,
		0.088643f, 0.109624f, 0.132173f, 0.156099f, 0.181211f, 0.207322f, 0.234239f, 0.261774f,
		0.289736f, 0.317935f, 0.346182f, 0.374287f, 0.402059f, 0.429309f, 0.455846f, 0.481481f,
		0.506024f, 0.529285f, 0.551074f, 0.571201f, 0.589476f, 0.605708f, 0.619709f, 0.631288f,
		0.640255f, 0.646421f, 0.649594f, 0.649594f, 0.646421f, 0.640255f, 0.631288f, 0.619709f,
		0.605708f, 0.589475f, 0.571201f, 0.551074f, 0.529285f, 0.506024f, 0.481481f, 0.455846f,
		0.429309f, 0.402059f, 0.374287f, 0.346182f, 0.317935f, 0.289736f, 0.261774f, 0.234239f,
		0.207321f, 0.181211f, 0.156099f, 0.132173f, 0.109624f, 0.088643f, 0.069418f, 0.052141f,
		0.037000f, 0.024187f, 0.013890f, 0.006300f, 0.001607f, 0.000000f,
	];

	private static readonly float[] SparkLengthLut =
	[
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
	];

	private FireParticleBatch _flames;
	private FireParticleBatch _flare;
	private FireParticleBatch _sparks;
	private TimeSince _sinceBurst;
	private int _previewSeed;
	private float _curlStartTime;
	private Vector3 _curlSeedOffset;

	private float EffectDuration => EmitterId switch
	{
		"Fire" => FlameLifetime,
		"Flare" => FlareLifetime,
		"Spark" => SparkLifetime,
		_ => MathF.Max( FlameLifetime, MathF.Max( FlareLifetime, SparkLifetime ) )
	};
	private int _previewFrame;
	internal override bool IsPreviewReady => ManualPreview && ( _flames is not null || _flare is not null || _sparks is not null );
	internal override int PreviewFrame => _previewFrame;
	internal override int PreviewEndFrame => Math.Max( 1, (int)MathF.Ceiling( (EffectDuration + 0.1f) * PreviewFramesPerSecond ) );

	protected override void OnEnabled()
	{
		var fire = HasFlame;
		var flare = HasFlare;
		var spark = HasSpark;
		if ( !(fire || flare || spark) || (fire && FlameMaterial is null) || (flare && FlareMaterial is null) || (spark && SparkMaterial is null) )
		{
			Log.Warning( "Fire Impact Effect needs the flame, flare and spark materials." );
			Enabled = false;
			return;
		}

		if ( fire )
			_flames = CreateLayer( "Fire", FlameMaterial, FlameLifetime, FlameMinimumLifetimeScale, 64, UpdateFlame,
				alignToVelocity: true, varyNoiseScale: true );
		if ( flare )
			_flare = CreateLayer( "Flare", FlareMaterial, FlareLifetime, 1f, 1, UpdateFlare,
				cameraOffset: FlareCameraOffsetCm * UnitScale );
		if ( spark )
			_sparks = CreateLayer( "Spark", SparkMaterial, SparkLifetime, SparkMinimumLifetimeScale, 128, UpdateSpark, alignToVelocity: true );
		if ( ManualPreview )
			RestartPreview();
		else
			Burst();
	}

	protected override void OnDisabled()
	{
		_flames?.Delete();
		_flare?.Delete();
		_sparks?.Delete();
		_flames = _flare = _sparks = null;
	}

	protected override void OnUpdate()
	{
		_flames?.UpdateBoundsOrigin();
		_flare?.UpdateBoundsOrigin();
		_sparks?.UpdateBoundsOrigin();

		if ( ManualPreview )
			return;

		var elapsed = _sinceBurst.Relative;
		if ( LoopPreview )
		{
			if ( elapsed > MathF.Max( LoopIntervalSeconds, EffectDuration + 0.1f ) )
				Burst();
		}
		else if ( elapsed > EffectDuration + 0.1f )
		{
			GameObject.Destroy();
		}
	}

	private float UnitScale => SizeMultiplier * InchesPerCentimeter;

	private FireParticleBatch CreateLayer( string name, Material material, float maxLifetime, float minLifetimeFraction,
		int maxParticles, Action<Particle, float> update, bool alignToVelocity = false, bool varyNoiseScale = false,
		float cameraOffset = 0f )
	{
		var layer = new GameObject( GameObject, false, name );
		var effect = layer.Components.Create<ParticleEffect>();
		maxLifetime = MathF.Max( 0.01f, maxLifetime );
		effect.Lifetime = new ParticleFloat( maxLifetime * Math.Clamp( minLifetimeFraction, 0f, 1f ), maxLifetime );
		effect.MaxParticles = maxParticles;
		effect.ApplyShape = false;
		effect.ApplyColor = false;
		effect.ApplyAlpha = false;
		effect.LocalSpace = 1f;
		effect.OnStep = update;
		effect.Paused = ManualPreview;
		layer.Enabled = true;

		return new FireParticleBatch( effect, material, alignToVelocity, varyNoiseScale, cameraOffset );
	}

	internal override void SeekPreview( int frame )
	{
		if ( !IsPreviewReady )
			return;

		frame = Math.Clamp( frame, 0, PreviewEndFrame );
		if ( frame < PreviewFrame )
			Burst();

		var steps = frame - PreviewFrame;
		_flames?.AdvancePreview( steps, PreviewStep );
		_flare?.AdvancePreview( steps, PreviewStep );
		_sparks?.AdvancePreview( steps, PreviewStep );
		_previewFrame = frame;
	}

	internal override void RestartPreview()
	{
		if ( !IsPreviewReady )
			return;

		_previewSeed = Game.Random.Next();
		_curlStartTime = Time.Now;
		Burst();
	}

	internal override void BeginNextPreviewCycle() => RestartPreview();

	private void Burst()
	{
		_sinceBurst = 0f;
		if ( ManualPreview )
		{
			_previewFrame = 0;
			_flames?.ResetPreview();
			_flare?.ResetPreview();
			_sparks?.ResetPreview();
		}

		var burstRandom = new Random( ManualPreview ? _previewSeed : Game.Random.Next() );
		var fireRandom = new Random( burstRandom.Next() );
		var flareRandom = new Random( burstRandom.Next() );
		var sparkRandom = new Random( burstRandom.Next() );
		_curlSeedOffset = new Vector3( 0.65f, 0.125f, 0.37f ) * RandomRange( sparkRandom, 0f, 4096f );
		if ( !ManualPreview )
			_curlStartTime = Time.Now;

		if ( _flames is not null )
			EmitFlames( fireRandom );
		if ( _flare is not null )
			EmitFlare( flareRandom );
		if ( _sparks is not null )
			EmitSparks( sparkRandom );
	}

	private void EmitFlames( Random fireRandom )
	{
		_flames.EmissionIntensity = EmissionIntensity;
		var count = Math.Clamp( FlameCount, 0, _flames.Effect.MaxParticles );
		for ( int i = 0; i < count; i++ )
		{
			var flame = _flames.Effect.Emit( SpawnPosition( fireRandom, SpawnDiameterCm ), BurstFraction( i, count ) );
			flame.Velocity = (RandomUnitVector( fireRandom ) * RandomRange( fireRandom, FlameSpeedRange.x, FlameSpeedRange.y )
				+ WorldRotation * InitialVelocityCm) * UnitScale;
			PrepareParticle( flame, fireRandom, FlameLifetime, FlameMinimumLifetimeScale );
			flame.Set( FireParticleBatch.NoiseScaleKey, RandomRange( fireRandom, 0.5f, 1.2f ) );
			UpdateFlame( flame, 0f );
		}
	}

	private void EmitFlare( Random flareRandom )
	{
		_flare.EmissionIntensity = EmissionIntensity * Brightness;
		var flare = _flare.Effect.Emit( SpawnPosition( flareRandom, 0f ), 0f );
		flare.Angles = new Angles( 0f, 0f, RandomRange( flareRandom, 0f, 360f ) );
		PrepareParticle( flare, flareRandom, FlareLifetime, 1f );
		UpdateFlare( flare, 0f );
	}

	private void EmitSparks( Random sparkRandom )
	{
		_sparks.EmissionIntensity = EmissionIntensity * Brightness;
		var count = Math.Clamp( SparkCount, 0, _sparks.Effect.MaxParticles );
		for ( int i = 0; i < count; i++ )
		{
			var spark = _sparks.Effect.Emit( SpawnPosition( sparkRandom, SpawnDiameterCm ), BurstFraction( i, count ) );
			spark.Velocity = (RandomUnitVector( sparkRandom ) * SparkSpeed * RandomRange( sparkRandom, 1f, SparkMaximumSpeedScale )
				+ WorldRotation * InitialVelocityCm) * UnitScale;
			PrepareParticle( spark, sparkRandom, SparkLifetime, SparkMinimumLifetimeScale );
			spark.Set( SparkPreviousAgeKey, 0f );
			UpdateSpark( spark, 0f );
		}
	}

	private Vector3 SpawnPosition( Random random, float diameter )
	{
		var offset = SpawnOffsetCm + VfxSpawnVolume.SampleSphere( random, diameter );
		return WorldTransform.PointToWorld( offset * UnitScale );
	}

	private static float BurstFraction( int index, int count ) => index / (float)Math.Max( 1, count - 1 );
	private static float RandomRange( Random random, float first, float second ) => first + (second - first) * random.NextSingle();

	private static Vector3 RandomUnitVector( Random random )
	{
		var z = RandomRange( random, -1f, 1f );
		var yaw = RandomRange( random, 0f, 2f * MathF.PI );
		var radius = MathF.Sqrt( MathF.Max( 0f, 1f - z * z ) );
		return new Vector3( MathF.Cos( yaw ) * radius, MathF.Sin( yaw ) * radius, z );
	}

	private static void PrepareParticle( Particle particle, Random random, float lifetime, float minFraction )
	{
		var maxLifetime = MathF.Max( 0.01f, lifetime );
		particle.Set( SpawnRandomKey, new Vector4( RandomRange( random, maxLifetime * minFraction, maxLifetime ),
			random.NextSingle(), random.NextSingle(), random.NextSingle() ) );
	}

	private float NormalizedAge( Particle particle, float lifetime )
	{
		lifetime = MathF.Max( 0.01f, lifetime );
		// Commit the seeded lifetime in OnStep, where s&box writes back particle state.
		particle.DeathTime = particle.BornTime + lifetime;
		var age = Math.Clamp( particle.Age / lifetime, 0f, 1f );
		particle.Set( FireParticleBatch.LifetimeFadeKey, EndOfLifeCurve.Evaluate( age ) );
		return age;
	}

	private void UpdateFlame( Particle particle, float delta )
	{
		var data = particle.Get<Vector4>( SpawnRandomKey );
		var age = NormalizedAge( particle, data.x );
		var scale = FlameSizeOverLife.Evaluate( age ) * UnitScale;
		var size = FlameSizeMin + (FlameSizeMax - FlameSizeMin) * new Vector2( data.y, data.z );
		particle.Size = new Vector3( size.x * scale, size.y * scale, 0f );
		particle.Alpha = FlameOpacityOverLife.Evaluate( age ) * FlameOpacity;
	}

	private void UpdateFlare( Particle particle, float delta )
	{
		var age = NormalizedAge( particle, particle.Get<Vector4>( SpawnRandomKey ).x );
		var scale = FlareSizeOverLife.Evaluate( age ) * UnitScale;
		particle.Size = new Vector3( FlareSize.x * scale, FlareSize.y * scale, 0f );
		particle.Alpha = FlareOpacityOverLife.Evaluate( age ) * FlareOpacity;
	}

	private void UpdateSpark( Particle particle, float delta )
	{
		var data = particle.Get<Vector4>( SpawnRandomKey );
		var age = NormalizedAge( particle, data.x );
		// OnStep advances Age before integrating Position, including on the first frame.
		var step = particle.Age - particle.Get<float>( SparkPreviousAgeKey );
		particle.Set( SparkPreviousAgeKey, particle.Age );
		if ( step > 0f )
		{
			var drag = SparkDragRange.x + (SparkDragRange.y - SparkDragRange.x) * data.z;
			UpdateSparkVelocity( particle, step, Math.Max( 0f, drag ) );
		}

		var size = SparkSize * (0.55f + 0.45f * data.w) * UnitScale;
		particle.Size = new Vector3( size * SparkWidthOverLife.Evaluate( age ), size * SparkLengthOverLife.Evaluate( age ), 0f );
		particle.Alpha = SparkOpacityOverLife.Evaluate( age ) * SparkOpacity;
	}

	private void UpdateSparkVelocity( Particle particle, float delta, float drag )
	{
		var transform = _sparks.Effect.WorldTransform;
		var localPosition = transform.PointToLocal( particle.Position ) / UnitScale;
		localPosition.y = -localPosition.y;
		var curl = FireImpactCurlField.Sample( localPosition, _curlSeedOffset, _curlStartTime + particle.Age );
		curl.y = -curl.y;
		var acceleration = (Vector3.Down * SparkGravityCm + transform.Rotation * curl * SparkTurbulenceCm) * UnitScale;
		particle.Velocity = (particle.Velocity + acceleration * delta) / (1f + drag * delta);
	}
	private static readonly Lazy<Curve> ImportedFlameSizeOverLife = new( () => VfxCurves.FromSamples( FireParticleCurves.FlameScaleLut ) );
	private static readonly Lazy<Curve> ImportedFlameOpacityOverLife = new( () => VfxCurves.FromSamples( FlameOpacityLut ) );
	private static readonly Lazy<Curve> ImportedFlareSizeOverLife = new( () => VfxCurves.FromSamples( FlareScaleLut ) );
	private static readonly Lazy<Curve> ImportedFlareOpacityOverLife = new( () => VfxCurves.FromSamples( FlashOpacityLut ) );
	private static readonly Lazy<Curve> ImportedSparkWidthOverLife = new( () => VfxCurves.Linear( new( 0f, 1f ), new( 1f, 0.5f ) ) );
	private static readonly Lazy<Curve> ImportedSparkLengthOverLife = new( () => VfxCurves.FromSamples( SparkLengthLut ) );
	private static readonly Lazy<Curve> ImportedSparkOpacityOverLife = new( () => VfxCurves.FromSamples( FlashOpacityLut ) );

}
