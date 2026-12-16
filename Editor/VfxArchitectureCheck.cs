using System;
using Editor.Mcp;

namespace Shura.EditorTools;

public static class VfxArchitectureCheck
{
	public sealed record Result( string Name, bool Passed, string Details );
	public sealed record Report( IReadOnlyList<Result> Results )
	{
		public int Passed => Results.Count( result => result.Passed );
		public int Failed => Results.Count - Passed;
	}

	private sealed record ParticleState( string Owner, int Index, Vector3 Position, Vector3 Velocity, Vector3 Size, float Alpha );
	private sealed record Snapshot( ParticleState[] Particles, string[] Materials, string[] ActiveEffects );

	private static readonly List<Scene> Scenes = [];

	/// <summary>Compare les presets lancés directement et par le lecteur contextuel, sans produire de rendu.</summary>
	[McpTool.ReadOnly( "vfx_architecture_check" )]
	public static Report Run()
	{
		if ( SceneEditorSession.Active?.IsPlaying == true )
			throw new InvalidOperationException( "Arrêter la lecture avant le contrôle d'architecture VFX." );

		var results = new List<Result>();
		Run( results, "Impact Lightning conservé", () => Compare( "vfx/lightning/lightning-impact.prefab",
			"vfx/lightning/presets/impact-contact.prefab", VfxEvents.Contact, VfxAttachmentMode.ContactPoint ) );
		Run( results, "Traînée continue conservée", () => Compare( "vfx/lightning/lightning-slash-trail-loop.prefab",
			"vfx/lightning/presets/trail-continuous.prefab", VfxEvents.Flight, VfxAttachmentMode.Caster ) );
		Run( results, "Traînée courte conservée", () => Compare( "vfx/lightning/lightning-slash-trail.prefab",
			"vfx/lightning/presets/trail-sweep.prefab", VfxEvents.Flight, VfxAttachmentMode.Origin ) );
		Run( results, "Impact Feu conservé", () => Compare( "vfx/fire/fire-impact.prefab",
			"vfx/fire/presets/impact-contact.prefab", VfxEvents.Contact, VfxAttachmentMode.ContactPoint ) );
		Run( results, "Impact Eau conservé", () => Compare( "vfx/water/water-impact.prefab",
			"vfx/water/presets/impact-contact.prefab", VfxEvents.Contact, VfxAttachmentMode.ContactPoint ) );
		Run( results, "Variant du Trait conservé", () => Compare( "vfx/lightning/presets/impact-bolt.prefab",
			"vfx/lightning/spells/masters/bolt-contact.prefab", VfxEvents.Contact, VfxAttachmentMode.ContactPoint ) );
		Run( results, "Variant de Percée conservé", () => Compare( "vfx/lightning/presets/trail-thrust.prefab",
			"vfx/lightning/spells/masters/thrust-flight.prefab", VfxEvents.Flight, VfxAttachmentMode.Origin ) );
		Run( results, "Salves modulaires conservées", () => Compare( "vfx/lightning/presets/impact-bolt.prefab",
			"vfx/lightning/spells/masters/bolt-contact.prefab", VfxEvents.Contact, VfxAttachmentMode.ContactPoint ) );
		Run( results, "Débits modulaires conservés", () => Compare( "vfx/lightning/presets/trail-thrust.prefab",
			"vfx/lightning/spells/masters/thrust-flight.prefab", VfxEvents.Flight, VfxAttachmentMode.Origin ) );
		Run( results, "Contact du Trait en jeu", CheckBoltContactIntegration );
		Run( results, "Traînée de Percée en jeu", CheckThrustIntegration );
		Run( results, "Suivi d'attache et fin de traînée", CheckAttachmentAndStop );
		Run( results, "Événement répété", CheckRetrigger );
		Run( results, "Événement, attache et modulation personnalisés", CheckCustomEventAndBinding );
		Run( results, "Aperçu et retour arrière", CheckPreviewRewind );
		Run( results, "Annulation avant le délai", CheckDelayedCancellation );
		Run( results, "Distance Eau conservée", () => ComparePreviewMotion( "vfx/water/water-slash-trail.prefab",
			"vfx/water/presets/water-trail-distance.prefab" ) );
		Run( results, "Distance et téléportation Lightning", CheckLightningDistance );
		return new Report( results );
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
			foreach ( var scene in Scenes )
				scene.Destroy();
			Scenes.Clear();
		}
	}

	private static Scene TemporaryScene()
	{
		var scene = new Scene();
		Scenes.Add( scene );
		return scene;
	}

	private static void Tick( Scene scene, int frames = 12 )
	{
		for ( var frame = 0; frame < frames; frame++ )
			scene.GameTick( 1d / 60d );
	}

	private static (bool, string) Compare( string sourcePath, string definitionPath, string eventId, VfxAttachmentMode attachment )
	{
		var source = PrefabFile.Load( sourcePath ) ?? throw new InvalidOperationException( $"Preset introuvable : {sourcePath}" );
		var definition = PrefabFile.Load( definitionPath ) ?? throw new InvalidOperationException( $"Composition introuvable : {definitionPath}" );
		return Compare( source, definition, eventId, attachment );
	}

	private static (bool, string) Compare( PrefabFile source, PrefabFile definition, string eventId, VfxAttachmentMode attachment )
	{
		var pose = new Transform( new Vector3( 25f, -15f, 8f ), Rotation.FromYaw( 32f ) );
		var direct = TemporaryScene();
		using ( var scope = direct.Push() )
		{
			VfxReviewEffect.SeedPreview( direct );
			VfxReviewEffect.Spawn( source, pose, null, preview: false );
			Tick( direct );
		}
		var expected = Capture( direct );

		var modular = TemporaryScene();
		using ( var scope = modular.Push() )
		{
			VfxReviewEffect.SeedPreview( modular );
			var player = VfxReviewEffect.Spawn<VfxEffectPlayer>( definition, Transform.Zero, null );
			var context = new VfxPlaybackContext
			{
				Scene = modular,
				Origin = pose.Position,
				Direction = pose.Rotation.Forward,
				ContactPoint = pose.Position,
				ContactNormal = pose.Rotation.Up
			};
			if ( attachment == VfxAttachmentMode.Caster )
			{
				var caster = modular.CreateObject( false );
				caster.NetworkMode = NetworkMode.Never;
				caster.WorldTransform = pose;
				caster.Enabled = true;
				context = context with { Caster = caster };
			}
			player.Dispatch( eventId, context );
			Tick( modular );
		}
		var actual = Capture( modular );
		return CompareSnapshots( expected, actual );
	}

	private static Snapshot Capture( Scene scene )
	{
		var particles = new List<ParticleState>();
		foreach ( var effect in scene.GetAllComponents<ParticleEffect>() )
		{
			var owner = effect.GameObject.Parent?.Name ?? effect.GameObject.Name;
			var index = 0;
			foreach ( var particle in effect.Particles )
				particles.Add( new ParticleState( owner, index++, particle.Position, particle.Velocity, particle.Size, particle.Alpha ) );
		}
		particles.Sort( ( first, second ) =>
		{
			var owner = string.Compare( first.Owner, second.Owner, StringComparison.Ordinal );
			return owner != 0 ? owner : first.Index.CompareTo( second.Index );
		} );

		var materials = new List<string>();
		foreach ( var obj in scene.GetAllObjects( true ) )
		{
			foreach ( var component in obj.Components.GetAll( FindMode.EverythingInSelf ) )
			{
				foreach ( var property in component.GetType().GetProperties( System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance ) )
				{
					if ( property.GetIndexParameters().Length != 0 || !typeof( Material ).IsAssignableFrom( property.PropertyType ) )
						continue;
					if ( property.GetValue( component ) is Material material )
						materials.Add( $"{component.GetType().Name}:{property.Name}:{material.ResourcePath}" );
				}
			}
		}
		materials.Sort( StringComparer.Ordinal );
		var activeEffects = scene.GetAllComponents<VfxReviewEffect>()
			.Where( effect => effect is not VfxEffectPlayer && effect.Enabled && effect.GameObject.Enabled )
			.Select( effect => effect.GetType().Name )
			.OrderBy( name => name, StringComparer.Ordinal ).ToArray();
		return new Snapshot( particles.ToArray(), materials.ToArray(), activeEffects );
	}

	private static (bool Passed, string Details) CompareSnapshots( Snapshot expected, Snapshot actual )
	{
		var position = 0f;
		var velocity = 0f;
		var size = 0f;
		var alpha = 0f;
		var count = Math.Min( expected.Particles.Length, actual.Particles.Length );
		for ( var index = 0; index < count; index++ )
		{
			var first = expected.Particles[index];
			var second = actual.Particles[index];
			position = MathF.Max( position, (first.Position - second.Position).Length );
			velocity = MathF.Max( velocity, (first.Velocity - second.Velocity).Length );
			size = MathF.Max( size, (first.Size - second.Size).Length );
			alpha = MathF.Max( alpha, MathF.Abs( first.Alpha - second.Alpha ) );
		}
		var countsMatch = expected.Particles.Length == actual.Particles.Length;
		var materialsMatch = expected.Materials.SequenceEqual( actual.Materials );
		var effectsMatch = expected.ActiveEffects.SequenceEqual( actual.ActiveEffects );
		var passed = countsMatch && materialsMatch && effectsMatch && position < 0.02f && velocity < 0.05f && size < 0.001f && alpha < 0.001f;
		return (passed, $"Particules {expected.Particles.Length}/{actual.Particles.Length}, matériaux identiques {materialsMatch}, renderers identiques {effectsMatch}, Δposition {position:0.####}, Δvitesse {velocity:0.####}, Δtaille {size:0.####}, Δalpha {alpha:0.####}");
	}

	private static (bool, string) CheckBoltContactIntegration()
	{
		var scene = TemporaryScene();
		using var scope = scene.Push();
		VfxReviewEffect.SeedPreview( scene );
		ElementalSpellImpact.Emit( scene, SpellElement.Lightning, SpellImpactKind.Contact,
			new Vector3( 12f, -8f, 36f ), Vector3.Backward, preview: true, spell: TechniqueId.LightningBolt );
		Tick( scene, 2 );
		var impact = scene.GetAllComponents<ElementalSpellImpact>().Single();
		var players = scene.GetAllComponents<VfxEffectPlayer>().Count();
		var composites = scene.GetAllComponents<VfxCompositeEffect>().Count();
		var particles = scene.GetAllComponents<ParticleEffect>().Sum( effect => effect.ParticleCount );
		var spawned = players == 1 && composites == 1 && particles == 32;
		Tick( scene, 45 );
		var cleaned = !impact.IsValid() && scene.GetAllComponents<VfxEffectPlayer>().Count() == 0;
		return (spawned && cleaned, $"Lecteurs {players}, compositions {composites}, particules {particles} (32 attendues), nettoyage {cleaned}");
	}

	private static (bool, string) CheckThrustIntegration()
	{
		var scene = TemporaryScene();
		using var scope = scene.Push();
		VfxReviewEffect.SeedPreview( scene );
		var actor = scene.CreateObject( false );
		actor.Name = "Porteur de Percée";
		actor.NetworkMode = NetworkMode.Never;
		actor.Enabled = true;
		var obj = scene.CreateObject( false );
		obj.NetworkMode = NetworkMode.Never;
		var thrust = obj.Components.Create<LightningThrustVfx>();
		thrust.Actor = actor;
		thrust.Direction = Vector3.Forward;
		thrust.Traveling = true;
		obj.Enabled = true;
		Tick( scene, 3 );
		var player = scene.GetAllComponents<VfxEffectPlayer>().Single();
		var composition = scene.GetAllComponents<VfxCompositeEffect>().Single();
		actor.WorldPosition = new Vector3( 90f, 35f, 12f );
		Tick( scene, 3 );
		var expected = actor.WorldPosition + Vector3.Up * 5f;
		var follows = (composition.WorldPosition - expected).Length < 0.001f;
		obj.Enabled = false;
		Tick( scene, 45 );
		var cleaned = !player.IsValid() && scene.GetAllComponents<ParticleEffect>().Sum( effect => effect.ParticleCount ) == 0;
		return (follows && cleaned, $"Lecteur contextuel actif, suit la pose {follows}, nettoyage après arrêt {cleaned}");
	}

	private static (bool, string) CheckAttachmentAndStop()
	{
		var scene = TemporaryScene();
		using var scope = scene.Push();
		VfxReviewEffect.SeedPreview( scene );
		var caster = scene.CreateObject( false );
		caster.NetworkMode = NetworkMode.Never;
		caster.Enabled = true;
		var player = VfxReviewEffect.Spawn<VfxEffectPlayer>( PrefabFile.Load( "vfx/lightning/presets/trail-continuous.prefab" ), Transform.Zero, null );
		player.Dispatch( VfxEvents.Flight, new VfxPlaybackContext { Scene = scene, Caster = caster } );
		Tick( scene, 3 );
		caster.WorldPosition = new Vector3( 120f, -45f, 30f );
		caster.WorldRotation = Rotation.FromYaw( 70f );
		Tick( scene, 3 );
		var composition = scene.GetAllComponents<VfxCompositeEffect>().Single();
		var follows = (composition.WorldPosition - caster.WorldPosition).Length < 0.001f;
		player.StopEmission();
		var survivors = scene.GetAllComponents<ParticleEffect>().Sum( effect => effect.ParticleCount ) > 0;
		Tick( scene, 45 );
		var cleaned = !player.IsValid() && scene.GetAllComponents<ParticleEffect>().Sum( effect => effect.ParticleCount ) == 0;
		return (follows && survivors && cleaned, $"Suit l'attache {follows}, survivantes à l'arrêt {survivors}, nettoyage final {cleaned}");
	}

	private static (bool, string) CheckRetrigger()
	{
		var scene = TemporaryScene();
		using var scope = scene.Push();
		VfxReviewEffect.SeedPreview( scene );
		var player = VfxReviewEffect.Spawn<VfxEffectPlayer>( PrefabFile.Load( "vfx/lightning/presets/impact-contact.prefab" ), Transform.Zero, null );
		var context = new VfxPlaybackContext { Scene = scene, ContactPoint = Vector3.Zero, Direction = Vector3.Forward };
		player.Dispatch( VfxEvents.Contact, context );
		player.Dispatch( VfxEvents.Contact, context );
		Tick( scene, 2 );
		var count = scene.GetAllComponents<VfxCompositeEffect>().Count();
		return (count == 2, $"{count} impacts actifs après deux événements Contact");
	}

	private static (bool, string) CheckCustomEventAndBinding()
	{
		var scene = TemporaryScene();
		using var scope = scene.Push();
		VfxReviewEffect.SeedPreview( scene );
		var root = new GameObject( false, "Événement personnalisé" );
		root.NetworkMode = NetworkMode.Never;
		var player = root.Components.Create<VfxEffectPlayer>();
		player.OneShot = false;
		var child = new GameObject( root, false, "Parade" );
		var layer = child.Components.Create<VfxEventLayer>();
		layer.EventId = "parry";
		layer.Effect = PrefabFile.Load( "vfx/lightning/presets/impact-bolt.prefab" );
		layer.Attachment = VfxAttachmentMode.NamedAttachment;
		layer.AttachmentName = "hand_R";
		layer.FollowAttachment = true;
		layer.Delay = 0.2f;
		layer.Duration = 0.2f;
		layer.ScaleSource = VfxScalarSource.Charge01;
		layer.Scale = 0.5f;
		child.Enabled = true;
		root.Enabled = true;

		var firstPose = new Transform( new Vector3( 40f, 10f, 25f ), Rotation.FromYaw( 20f ) );
		var context = new VfxPlaybackContext { Scene = scene, Charge01 = 0.6f }.WithAttachment( "hand_R", firstPose );
		player.Dispatch( "parry", context );
		Tick( scene, 6 );
		var delayed = scene.GetAllComponents<VfxCompositeEffect>().Count() == 0;
		Tick( scene, 6 );
		var composition = scene.GetAllComponents<VfxCompositeEffect>().Single();
		var scaled = (composition.WorldScale - Vector3.One * 0.3f).Length < 0.001f;
		var attached = (composition.WorldPosition - firstPose.Position).Length < 0.001f;
		var secondPosition = new Vector3( 85f, -20f, 40f );
		context.Attachments["hand_R"] = new Transform( secondPosition, firstPose.Rotation );
		Tick( scene, 2 );
		var follows = (composition.WorldPosition - secondPosition).Length < 0.001f;
		Tick( scene, 45 );
		var stopped = !composition.IsValid() && player.IsValid();
		player.StopEmission();
		Tick( scene, 2 );
		var cleaned = scene.GetAllComponents<ParticleEffect>().Sum( effect => effect.ParticleCount ) == 0;
		return (delayed && scaled && attached && follows && stopped && cleaned,
			$"Retard {delayed}, échelle {scaled}, attache {attached}, suivi {follows}, durée {stopped}, nettoyage {cleaned}");
	}

	private static (bool, string) CheckPreviewRewind()
	{
		var scene = TemporaryScene();
		using var scope = scene.Push();
		VfxReviewEffect.SeedPreview( scene );
		var player = VfxReviewEffect.Spawn<VfxEffectPlayer>( PrefabFile.Load( "vfx/lightning/presets/impact-contact.prefab" ),
			Transform.Zero, null, preview: true );
		player.SeekPreview( 12 );
		var first = Capture( scene );
		player.SeekPreview( 4 );
		player.SeekPreview( 12 );
		var second = Capture( scene );
		var comparison = CompareSnapshots( first, second );
		return (player.IsPreviewReady && first.Particles.Length > 0 && comparison.Passed,
			$"Prêt {player.IsPreviewReady}, {first.Particles.Length} particules, retour identique {comparison.Passed}; {comparison.Details}");
	}

	private static (bool, string) CheckDelayedCancellation()
	{
		var scene = TemporaryScene();
		using var scope = scene.Push();
		var root = new GameObject( false, "Annulation différée" );
		root.NetworkMode = NetworkMode.Never;
		root.Components.Create<VfxEffectPlayer>().OneShot = false;
		var child = new GameObject( root, false, "Impact retardé" );
		var layer = child.Components.Create<VfxEventLayer>();
		layer.EventId = "charge-started";
		layer.StopEventId = VfxEvents.Cancelled;
		layer.Effect = PrefabFile.Load( "vfx/lightning/presets/impact-bolt.prefab" );
		layer.Delay = 0.2f;
		child.Enabled = true;
		root.Enabled = true;
		var player = root.Components.Get<VfxEffectPlayer>();
		player.Dispatch( "charge-started", new VfxPlaybackContext { Scene = scene } );
		player.Dispatch( VfxEvents.Cancelled );
		Tick( scene, 30 );
		var count = scene.GetAllComponents<VfxCompositeEffect>().Count();
		return (count == 0, $"{count} composition après annulation avant le délai");
	}

	private static (bool, string) ComparePreviewMotion( string sourcePath, string definitionPath )
	{
		var direct = TemporaryScene();
		using ( var scope = direct.Push() )
		{
			VfxReviewEffect.SeedPreview( direct );
			var effect = VfxReviewEffect.Spawn( PrefabFile.Load( sourcePath ), Transform.Zero, null, preview: true );
			effect.SeekPreview( 24 );
		}
		var expected = Capture( direct );

		var modular = TemporaryScene();
		using ( var scope = modular.Push() )
		{
			VfxReviewEffect.SeedPreview( modular );
			var player = VfxReviewEffect.Spawn<VfxEffectPlayer>( PrefabFile.Load( definitionPath ), Transform.Zero, null, preview: true );
			player.SeekPreview( 24 );
		}
		var actual = Capture( modular );
		return CompareSnapshots( expected, actual );
	}

	private static (bool, string) CheckLightningDistance()
	{
		var scene = TemporaryScene();
		using var scope = scene.Push();
		VfxReviewEffect.SeedPreview( scene );
		var effect = VfxReviewEffect.Spawn( PrefabFile.Load( "vfx/lightning/presets/trail-thrust-distance.prefab" ),
			Transform.Zero, null, preview: false );
		Tick( scene, 2 );
		var initial = scene.GetAllComponents<ParticleEffect>().Sum( effect => effect.ParticleCount );
		Tick( scene, 5 );
		var stationary = scene.GetAllComponents<ParticleEffect>().Sum( effect => effect.ParticleCount );
		for ( var frame = 0; frame < 12; frame++ )
		{
			effect.WorldPosition += Vector3.Forward * 10f;
			scene.GameTick( 1d / 60d );
		}
		var moved = scene.GetAllComponents<ParticleEffect>().Sum( effect => effect.ParticleCount );
		Tick( scene, 1 );
		var stopped = scene.GetAllComponents<ParticleEffect>().Sum( effect => effect.ParticleCount );
		effect.WorldPosition += Vector3.Forward * 6000f;
		Tick( scene, 1 );
		var teleported = scene.GetAllComponents<ParticleEffect>().Sum( effect => effect.ParticleCount );
		effect.StopEmission();
		Tick( scene, 45 );
		var cleaned = !effect.IsValid() && scene.GetAllComponents<ParticleEffect>().Sum( effect => effect.ParticleCount ) == 0;
		var passed = initial == 2 && stationary == initial && moved > stationary + 10 && stopped == moved && teleported == stopped && cleaned;
		return (passed, $"Initial {initial}, arrêt {stationary}, déplacement {moved}, nouvel arrêt {stopped}, téléportation {teleported}, nettoyage {cleaned}");
	}
}
