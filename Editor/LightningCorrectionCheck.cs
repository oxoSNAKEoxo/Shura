using System;
using System.Reflection;
using Editor.Mcp;

namespace Shura.EditorTools;

public static class LightningCorrectionCheck
{
	public sealed record Result( string Name, bool Passed, string Details );
	public sealed record Report( IReadOnlyList<Result> Results )
	{
		public int Passed => Results.Count( result => result.Passed );
		public int Failed => Results.Count - Passed;
	}

	/// <summary>Exerce les corrections préparatoires Lightning sans produire de rendu.</summary>
	[McpTool.ReadOnly( "lightning_correction_check" )]
	public static Report Run()
	{
		if ( SceneEditorSession.Active?.IsPlaying == true )
			throw new InvalidOperationException( "Arrêter la lecture de la scène avant le contrôle Lightning." );

		var results = new List<Result>();
		Run( results, "Ruban de Percée issu du prefab", CheckThrustRibbon );
		Run( results, "Trajectoires indépendantes du Trait", CheckBoltArcs );
		Run( results, "Référence Niagara uniforme", CheckUniformReference );
		Run( results, "Variante non carrée de la Garde", CheckNonUniformGuard );
		Run( results, "Dimensions du Mur", CheckWallDimensions );
		Run( results, "Extinction différée du Mur", CheckWallBreak );
		return new Report( results );
	}

	private static readonly List<Scene> TemporaryScenes = [];

	private static Scene TemporaryScene()
	{
		var scene = new Scene();
		TemporaryScenes.Add( scene );
		return scene;
	}

	private static void Run( List<Result> results, string name, Func<(bool Passed, string Details)> check )
	{
		try
		{
			var (passed, details) = check();
			results.Add( new Result( name, passed, details ) );
		}
		catch ( Exception exception )
		{
			results.Add( new Result( name, false, exception.Message ) );
		}
		finally
		{
			foreach ( var scene in TemporaryScenes )
				scene.Destroy();
			TemporaryScenes.Clear();
		}
	}

	private static void Tick( Scene scene, int frames = 2 )
	{
		for ( var frame = 0; frame < frames; frame++ )
			scene.GameTick( 1d / 60d );
	}

	private static (bool, string) CheckThrustRibbon()
	{
		var scene = TemporaryScene();
		using var scope = scene.Push();
		var actor = scene.CreateObject( false );
		actor.Name = "Porteur de test";
		actor.NetworkMode = NetworkMode.Never;
		actor.Enabled = true;
		var obj = scene.CreateObject( false );
		obj.NetworkMode = NetworkMode.Never;
		var thrust = obj.Components.Create<LightningThrustVfx>();
		thrust.Actor = actor;
		thrust.Direction = Vector3.Forward;
		thrust.Traveling = true;
		obj.Enabled = true;
		Tick( scene );
		var ribbon = scene.GetAllComponents<LightningRibbonEmitter>().Single();
		var moduleRate = VfxEmissionModule.Resolve( ribbon.GameObject ).OfType<VfxRateEmission>().FirstOrDefault()?.Rate;
		var effectiveRate = moduleRate ?? ribbon.SpawnRate;
		var passed = Near( ribbon.WidthCm, 56f ) && Near( ribbon.Lifetime, 0.24f ) &&
			Near( effectiveRate, 142f ) && Near( ribbon.EndpointCm, new Vector3( 0f, 0f, 36f ) ) && ribbon.Continuous;
		return (passed, $"Largeur {ribbon.WidthCm:0.###} cm, vie {ribbon.Lifetime:0.###} s, débit effectif {effectiveRate:0.###}, endpoint {ribbon.EndpointCm}, continu {ribbon.Continuous}");
	}

	private static (bool, string) CheckBoltArcs()
	{
		var document = SceneUtility.GetPrefabScene( PrefabFile.Load( "vfx/lightning/spells/lightning-bolt.prefab" ) );
		var filament = document.GetAllComponents<SpellStrokeLayer>().Single( layer => layer.GameObject.Name == "Filament" );
		var original = filament.ArcAmplitude;
		try
		{
			var baseline = BoltPaths( document );
			var different = !baseline.Halo.SequenceEqual( baseline.Filament );
			filament.ArcAmplitude = 0f;
			var zero = BoltPaths( document );
			var start = zero.Filament.First();
			var segment = zero.Filament.Last() - start;
			var straight = zero.Filament.All( point => Vector3.Cross( point - start, segment.Normal ).Length < 0.001f );
			var haloUnchanged = baseline.Halo.SequenceEqual( zero.Halo );
			return (different && straight && haloUnchanged,
				$"Trajectoires distinctes {different}, amplitude nulle rectiligne {straight}, halo inchangé {haloUnchanged}");
		}
		finally
		{
			filament.ArcAmplitude = original;
		}
	}

	private static (Vector3[] Halo, Vector3[] Filament) BoltPaths( GameObject document )
	{
		var scene = TemporaryScene();
		using var scope = scene.Push();
		SpellVfx.UseDocument( scene, TechniqueId.LightningBolt, document );
		LightningStrikeVfx.Show( scene, Vector3.Zero, Vector3.Forward * 300f, preview: true );
		Tick( scene );
		Vector3[] Points( string name ) => scene.GetAllComponents<LineRenderer>()
			.Single( line => line.GameObject.Name == name ).VectorPoints.ToArray();
		return (Points( "Halo du trait" ), Points( "Filament" ));
	}

	private static (bool, string) CheckUniformReference()
	{
		var scene = TemporaryScene();
		using var scope = scene.Push();
		var emitter = VfxReviewEffect.Spawn<LightningBoltEmitter>(
			PrefabFile.Load( "vfx/lightning/emitters/masters/bolt.prefab" ), Transform.Zero, null );
		Tick( scene );
		var particles = scene.GetAllComponents<ParticleEffect>().SelectMany( effect => effect.Particles ).ToArray();
		var uniform = particles.Length > 0 && particles.All( particle => Near( particle.Size.x, particle.Size.y ) );
		return (emitter.UniformSize && uniform, $"UniformSize {emitter.UniformSize}, {particles.Length} particules, axes égaux {uniform}");
	}

	private static (bool, string) CheckNonUniformGuard()
	{
		var scene = TemporaryScene();
		using var scope = scene.Push();
		var part = SpellVfx.Part( TechniqueId.LightningGuard, SpellVfxPhase.Main, scene );
		var emitter = part.SpawnLayer<LightningAuraBoltEmitter>( scene, null, Transform.Zero );
		Tick( scene );
		var particles = scene.GetAllComponents<ParticleEffect>().SelectMany( effect => effect.Particles ).ToArray();
		var nonUniform = particles.Any( particle => !Near( particle.Size.x, particle.Size.y ) );
		return (!emitter.UniformSize && nonUniform, $"UniformSize {emitter.UniformSize}, {particles.Length} particules, deux axes utilisés {nonUniform}");
	}

	private static (bool, string) CheckWallDimensions()
	{
		var document = SceneUtility.GetPrefabScene( PrefabFile.Load( "vfx/lightning/spells/lightning-wall.prefab" ) );
		var part = document.GetAllComponents<SpellVfxPart>().Single( item => item.Phase == SpellVfxPhase.Main );
		var originalScale = part.AssemblyScale;
		try
		{
			var baseline = WallLayout( document, Vector3.One );
			var defaultShape = Near( baseline.BoltBox, new Vector3( 14f, 410f, 178f ) ) &&
				Near( baseline.SparkBox, new Vector3( 18f, 433f, 8f ) ) && Near( baseline.BoltOffset, new Vector3( 0f, 0f, 110f ) );

			var profileScale = new Vector3( 1.25f, 0.75f, 1.5f );
			const float assemblyScale = 1.2f;
			part.AssemblyScale = assemblyScale;
			var scaled = WallLayout( document, profileScale );
			var expectedScale = profileScale * assemblyScale;
			var expectedBoltBox = ScaleAxes( new Vector3( 14f, 410f, 178f ), expectedScale );
			var expectedSparkBox = ScaleAxes( new Vector3( 18f, 433f, 8f ), expectedScale );
			var expectedOffset = new Vector3( 0f, 0f, 110f * expectedScale.z );
			var resized = Near( scaled.BoltBox, expectedBoltBox ) && Near( scaled.SparkBox, expectedSparkBox ) &&
				Near( scaled.BoltOffset, expectedOffset ) && Near( scaled.BoltSizeMin, new Vector2( 42f, 59f ) * assemblyScale );
			return (defaultShape && resized,
				$"Défaut cohérent {defaultShape}; boîte Bolt {scaled.BoltBox} (attendue {expectedBoltBox}), boîte Spark {scaled.SparkBox} (attendue {expectedSparkBox}), offset {scaled.BoltOffset}");
		}
		finally
		{
			part.AssemblyScale = originalScale;
		}
	}

	private static (Vector3 BoltBox, Vector3 SparkBox, Vector3 BoltOffset, Vector2 BoltSizeMin) WallLayout(
		GameObject document, Vector3 profileScale )
	{
		var scene = TemporaryScene();
		using var scope = scene.Push();
		SpellVfx.UseDocument( scene, TechniqueId.LightningWall, document );
		var profile = new ElementalZoneProfile( TechniqueId.LightningWall, SpellElement.Lightning,
			ScaleAxes( TechniqueDefinitions.LightningWallZone.SizeCm, profileScale ), 5f, Damage: 16 );
		ElementalZone.Preview( scene, Vector3.Zero, Rotation.Identity, profile, breaking: false );
		Tick( scene );
		var bolt = scene.GetAllComponents<LightningSpriteEmitter>().Single( emitter => emitter.GameObject.Name == "Décharges dans le rideau" );
		var spark = scene.GetAllComponents<LightningSpriteEmitter>().Single( emitter => emitter.GameObject.Name == "Étincelles au pied du mur" );
		return (bolt.SpawnBoxSizeCm, spark.SpawnBoxSizeCm, bolt.OffsetCm, bolt.SizeMinCm);
	}

	private static (bool, string) CheckWallBreak()
	{
		var scene = TemporaryScene();
		using var scope = scene.Push();
		var profile = TechniqueDefinitions.LightningWallZone;
		var zone = ElementalZone.Preview( scene, Vector3.Zero, Rotation.Identity, profile, breaking: false );
		Tick( scene );
		const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
		typeof( ElementalZone ).GetField( "_profile", flags )!.SetValue( zone, profile );
		typeof( ElementalZone ).GetMethod( "BeginBreak", flags )!.Invoke( zone, null );
		Tick( scene, 18 );
		var aliveDuringFade = zone.IsValid();
		var sawBreak = (bool)typeof( ElementalZone ).GetField( "_sawBreak", flags )!.GetValue( zone )!;
		Tick( scene, 26 );
		var destroyedAfterTail = !zone.IsValid();
		var passed = Networking.IsHost && aliveDuringFade && sawBreak && destroyedAfterTail;
		return (passed, $"Hôte {Networking.IsHost}, présent à 0,30 s {aliveDuringFade}, arrêt traité {sawBreak}, détruit à 0,73 s {destroyedAfterTail}");
	}

	private static Vector3 ScaleAxes( Vector3 value, Vector3 scale ) =>
		new( value.x * scale.x, value.y * scale.y, value.z * scale.z );

	private static bool Near( float first, float second ) => MathF.Abs( first - second ) < 0.001f;
	private static bool Near( Vector2 first, Vector2 second ) => Near( first.x, second.x ) && Near( first.y, second.y );
	private static bool Near( Vector3 first, Vector3 second ) => Near( first.x, second.x ) && Near( first.y, second.y ) && Near( first.z, second.z );
}
