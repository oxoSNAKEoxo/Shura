using System;

namespace Shura;

[Title( "Lightning Sword Mesh Emitter" ), Category( "Shura / VFX / Lightning" )]
public sealed class LightningSwordMeshEmitter : LightningEmitter
{
	/// <summary>Modèle utilisé pour dessiner l’éclair autour de la lame.</summary>
	[Property] public Model SwordModel { get; set; }
	/// <summary>Échelle de référence du maillage sur ses trois axes.</summary>
	[Property] public Vector3 SwordSize { get; set; } = new( 0.6f, 0.6f, 1.68673f );
	/// <summary>Deux bornes du tirage de la durée de vie de chaque maillage, en secondes.</summary>
	[Property] public Vector2 LifetimeRange { get; set; } = new( 1.0558f, 1.124848f );
	/// <summary>Couleur HDR de référence envoyée au matériau. La palette de foudre fournit les teintes finales.</summary>
	[Property] public Vector3 EmissionColor { get; set; } = new( 25f, 5f, 0.3f );
	/// <summary>Amplitude de la déformation du maillage par le bruit, en cm.</summary>
	[Property] public float NoiseStrength { get; set; } = 45.96011f;
	/// <summary>Décale la naissance de la couche sur les axes locaux de l’émetteur, en cm.</summary>
	[Property, Group( "Emission" )] public Vector3 SpawnOffsetCm { get; set; }
	/// <summary>Temps entre deux apparitions du maillage, en secondes. 0 garde uniquement la première.</summary>
	[Property, Group( "Emission" )] public float BurstInterval { get; set; } = 1f;
	/// <summary>Multiplie la luminosité émise. 1 conserve la luminosité de référence.</summary>
	[Property, Group( "Appearance" )] public float Brightness { get; set; } = 1f;

	/// <summary>Borne basse du tirage d’échelle par axe par rapport à Sword Size.</summary>
	[Property, Group( "Appearance" )] public float MinimumSizeScale { get; set; } = 0.7f;
	/// <summary>Borne basse du tirage d’amplitude de déformation par rapport à Noise Strength.</summary>
	[Property, Group( "Appearance" )] public float MinimumNoiseScale { get; set; } = 0.5f;

	/// <summary>Échelle relative du maillage électrique au fil de sa vie. L’axe horizontal représente la progression de 0 à 1.</summary>
	[Property, Group( "Curves" )] public Curve SizeOverLife { get; set; } = ImportedSizeOverLife.Value;
	/// <summary>Intensité électrique avant le clignotement et Brightness. L’axe horizontal représente la progression de 0 à 1.</summary>
	[Property, Group( "Curves" )] public Curve EmissionOverLife { get; set; } = ImportedEmissionOverLife.Value;

	// Compiled GPU tables from Sword_0 in NS_Sword_Lightning.T3D.
	private static readonly float[] MeshScaleCurve =
	[
		0.000000f, 0.072889f, 0.196544f, 0.364708f, 0.571120f, 0.809524f, 1.073658f, 1.357266f,
		1.654087f, 1.957864f, 2.262336f, 2.561246f, 2.848334f, 3.117342f, 3.362011f, 3.576082f,
		3.753295f, 3.887393f, 3.972116f, 4.002558f, 4.014236f, 4.025260f, 4.035645f, 4.045403f,
		4.054550f, 4.063098f, 4.071062f, 4.078455f, 4.085292f, 4.091586f, 4.097352f, 4.102602f,
		4.107351f, 4.111612f, 4.115401f, 4.118730f, 4.121614f, 4.124065f, 4.126099f, 4.127728f,
		4.128968f, 4.129832f, 4.130332f, 4.130485f, 4.130303f, 4.129800f, 4.128991f, 4.127888f,
		4.126506f, 4.124859f, 4.122961f, 4.120825f, 4.118465f, 4.115896f, 4.113131f, 4.110184f,
		4.107069f, 4.103799f, 4.100389f, 4.096853f, 4.093204f, 4.089457f, 4.085624f, 4.081720f,
		4.077759f, 4.073756f, 4.069723f, 4.065674f, 4.061623f, 4.057585f, 4.053573f, 4.049601f,
		4.045683f, 4.041832f, 4.038064f, 4.034390f, 4.030827f, 4.027386f, 4.024082f, 4.020929f,
		4.017942f, 4.015133f, 4.012516f, 4.010107f, 4.007917f, 4.005962f, 4.004255f, 4.002810f,
		4.001641f, 4.000762f, 4.000185f, 3.999927f, 4.000000f,
	];

	private static readonly float[] EmissionCurve =
	[
		1555.000000f, 1554.041626f, 1551.212158f, 1546.580444f, 1540.215088f, 1532.185059f, 1522.558838f, 1511.405273f,
		1498.793091f, 1484.790894f, 1469.467651f, 1452.891968f, 1435.132568f, 1416.258179f, 1396.337524f, 1375.439453f,
		1353.632446f, 1330.985596f, 1307.567261f, 1283.446289f, 1258.691650f, 1233.371704f, 1207.555420f, 1181.311523f,
		1154.708740f, 1127.815674f, 1100.701050f, 1073.433838f, 1046.082520f, 1018.716003f, 991.402893f, 964.211975f,
		937.212097f, 910.471863f, 884.059875f, 858.045166f, 832.496277f, 807.481750f, 783.070740f, 759.331604f,
		736.333313f, 714.144592f, 692.834045f, 672.470459f, 653.122620f, 634.859070f, 617.748840f, 601.860474f,
		587.262756f, 574.024292f, 562.214050f, 551.900452f, 543.152466f, 536.038757f, 530.628174f, 526.989014f,
		525.190674f, 520.905579f, 513.535522f, 506.165436f, 498.795349f, 491.425232f, 484.055206f, 476.685089f,
		469.315063f, 461.944946f, 454.574860f, 447.204803f, 439.834717f, 432.464661f, 425.094574f, 417.724487f,
		410.354431f, 402.984253f, 395.614227f, 388.244141f, 380.874023f, 373.503998f, 366.133911f, 358.763855f,
		351.393738f, 344.023651f, 336.653625f, 329.283508f, 321.913452f, 314.543365f, 307.173279f, 299.803223f,
		292.433044f, 285.063049f, 277.692932f, 270.322876f, 262.952789f, 255.582672f, 248.212646f, 240.842560f,
		233.472504f, 226.102417f, 218.732300f, 211.362274f, 203.992157f, 196.622131f, 189.252014f, 181.881927f,
		174.511871f, 167.141724f, 159.771698f, 152.401581f, 145.031555f, 137.661438f, 130.291351f, 122.921295f,
		115.551208f, 108.181152f, 100.811066f, 93.440948f, 86.070923f, 78.700836f, 71.330780f, 63.960693f,
		56.590515f, 49.220490f, 41.850372f, 34.480347f, 27.110229f, 19.740204f, 12.370117f, 5.000000f,
	];

	private readonly List<MeshParticle> _particles = [];
	private readonly List<ModelRenderer> _renderers = [];
	private int _bursts;
	protected override float TailDuration => Math.Max( 0.01f, Math.Max( LifetimeRange.x, LifetimeRange.y ) );
	protected override bool CreateRenderer() => SwordModel is not null;

	protected override void ReleaseRenderer()
	{
		foreach ( var renderer in _renderers )
			renderer.GameObject.Destroy();
		_renderers.Clear();
		_particles.Clear();
	}

	protected override void ResetEmitter( Transform pose )
	{
		foreach ( var renderer in _renderers )
			renderer.Enabled = false;
		_particles.Clear();
		_bursts = 1;
		Spawn( 0f );
	}

	protected override void AdvanceEmitter( Transform previous, Transform current, float previousTime )
	{
		// Niagara's emitter inherits the one-second System State period.
		var interval = Math.Max( StepDuration, BurstInterval );
		while ( BurstInterval > 0f && _bursts * interval <= Math.Min( Elapsed, EmissionEnd ) )
			Spawn( _bursts++ * interval );
		for ( var i = _particles.Count - 1; i >= 0; i-- )
		{
			var particle = _particles[i];
			var age = Elapsed - particle.Birth;
			if ( age >= particle.Lifetime )
			{
				particle.Mesh.Enabled = false;
				_particles.RemoveAt( i );
			}
			else if ( age > 0f )
				Apply( particle, age );
		}
	}

	private void Spawn( float birth )
	{
		var model = _renderers.FirstOrDefault( renderer => !_particles.Any( particle => particle.Mesh == renderer ) );
		if ( model is null )
		{
			model = new GameObject( GameObject, true, "Sword mesh particle" ).Components.Create<ModelRenderer>( false );
			model.Model = SwordModel;
			_renderers.Add( model );
		}
		model.GameObject.LocalPosition = SpawnOffsetCm * InchesPerCentimeter;
		var lifetime = Math.Max( StepDuration, Sample( LifetimeRange.x, LifetimeRange.y ) );
		var scale = SwordSize * new Vector3( Sample( MinimumSizeScale, 1f ), Sample( MinimumSizeScale, 1f ), Sample( MinimumSizeScale, 1f ) );
		var displacement = Sample( NoiseStrength * MinimumNoiseScale, NoiseStrength ) * InchesPerCentimeter;
		var flicker = SampleFlicker();
		_particles.Add( new MeshParticle( model, birth, lifetime, scale, displacement, flicker.x, flicker.y ) );
	}

	private void Apply( MeshParticle particle, float age )
	{
		var normalizedAge = age / particle.Lifetime;
		var mesh = particle.Mesh;
		mesh.GameObject.LocalScale = particle.Scale * SizeOverLife.Evaluate( normalizedAge );
		mesh.Enabled = true;
		var emission = EmissionOverLife.Evaluate( normalizedAge );
		var flicker = Math.Max( 0f, MathF.Sin( MathF.Tau * age / particle.Period ) * particle.Amplitude );
		var attributes = mesh.SceneObject.Attributes;
		attributes.Set( "OrbTime", Elapsed );
		attributes.Set( "OrbColor", EmissionColor * (emission * flicker * Math.Max( 0f, Brightness )) );
		attributes.Set( "OrbDisplacement", particle.Displacement );
	}

	private readonly record struct MeshParticle( ModelRenderer Mesh, float Birth, float Lifetime, Vector3 Scale,
		float Displacement, float Period, float Amplitude );
	private static readonly Lazy<Curve> ImportedSizeOverLife = new( () => VfxCurves.FromSamples( MeshScaleCurve ) );
	private static readonly Lazy<Curve> ImportedEmissionOverLife = new( () => VfxCurves.FromSamples( EmissionCurve, start: 0.1f ) );

}
