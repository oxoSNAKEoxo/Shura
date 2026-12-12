using System;

namespace Shura;

internal static class VfxReviewCatalog
{
	private const float DefenseContactTime = 0.26f;

	internal static VfxReviewSpell[] For( VfxReviewElement element )
	{
		var folder = element?.ElementFolder;
		var preset = TechniqueCatalog.BuildPresets.FirstOrDefault( candidate =>
			string.Equals( candidate.Folder, folder, StringComparison.OrdinalIgnoreCase ) );
		if ( preset is null )
			return [];
		return preset.Techniques
			.Select( id => new VfxReviewSpell( id, TechniqueCatalog.Get( id ).Name,
				Stages( id ) ) )
			.Where( spell => spell.Stages.Length > 0 )
			.Select( spell => TechniqueCatalog.Get( spell.Id ).Projectile is { Visuals: not null } projectile
				? spell with { Stages = [.. spell.Stages, ProjectileSequence( projectile ) with { LayerPhase = SpellVfxPhase.Flight }] }
				: spell )
			.Concat( element.ProjectileVariants.Where( variant => variant is not null ).Select( variant =>
				new VfxReviewSpell( TechniqueId.WaterJet, VfxReviewElement.EffectName( variant ),
					[ProjectileSequence( TechniqueDefinitions.WaterJetProjectile ) with { LayerPhase = SpellVfxPhase.Flight }], variant ) ) )
			.ToArray();
	}

	internal static VfxReviewStage[] Stages( TechniqueId id ) => id switch
	{
		TechniqueId.Fireball => Projectile( id, "Explosion", 1.25f ),
		TechniqueId.EmberStrike =>
		[
			Still( "Impact de braise", 0.81f, VfxReviewView.Contact, preview =>
			{
				var target = preview.Actor();
				TechniqueDefinitions.ShowEmberStrikeImpact( preview.Scene,
					target.WorldPosition + new Vector3( -9f, -13f, 42f ), Vector3.Backward, preview: true );
			} ) with { LayerPhase = SpellVfxPhase.Contact }
		],
		TechniqueId.ExplosiveSeal =>
		[
			new( "Armement", TechniqueDefinitions.ExplosiveSealField.Delay, VfxReviewView.Ground, preview =>
			{
				var seal = ExplosiveSealVfx.Preview( preview.Scene, preview.Floor, detonation: false );
				return time => seal.PreviewArmingProgress = Math.Clamp( time / TechniqueDefinitions.ExplosiveSealField.Delay, 0f, 1f );
			} ),
			Still( "Sceau armé", 1.2f, VfxReviewView.Ground, preview =>
				ExplosiveSealVfx.Preview( preview.Scene, preview.Floor, detonation: false ).PreviewArmingProgress = 1f ),
			Still( "Détonation", 1.25f, VfxReviewView.Impact, preview =>
				ExplosiveSealVfx.Preview( preview.Scene, preview.Floor, detonation: true ) ) with { LayerPhase = SpellVfxPhase.Contact }
		],
		TechniqueId.DragonBreath =>
		[
			Still( "Souffle", 1.65f, VfxReviewView.Line, preview =>
			{
				var actor = preview.Actor( Vector3.Backward * 108f );
				if ( preview.ObstacleDistance > 0f )
				{
					var obstacle = preview.Scene.CreateObject();
					obstacle.Name = "Obstacle du souffle";
					obstacle.WorldPosition = DragonBreath.Mouth( actor ) + Vector3.Forward * preview.ObstacleDistance;
					var size = new Vector3( 12, 72, 76 );
					var model = obstacle.Components.Create<ModelRenderer>();
					model.Model = Model.Load( "models/dev/box.vmdl" );
					obstacle.WorldScale = size / model.Model.Bounds.Size;
					obstacle.Components.Create<BoxCollider>().Scale = model.Model.Bounds.Size;
				}
				DragonBreath.Preview( preview.Scene, actor, Rotation.Identity );
			} )
		],
		TechniqueId.FireWall => Wall( id, TechniqueDefinitions.FireWallZone, "Rideau de flammes" ),
		TechniqueId.LightningBolt =>
		[
			Still( "Trait", 0.58f, VfxReviewView.Line, preview =>
			{
				var actor = preview.Actor( Vector3.Backward * 106f );
				var target = preview.Actor( Vector3.Forward * preview.TargetDistance );
				LightningStrikeVfx.Show( preview.Scene, actor.WorldPosition + Vector3.Up * 52f,
					target.WorldPosition + Vector3.Up * 49f, preview: true );
			} ) with
			{
				ReadDuration = preview => MathF.Max( 0.58f, (SpellVfx.Part( TechniqueId.LightningBolt, SpellVfxPhase.Main, preview.Scene )?.StrokeDuration ?? 0.31f) + 0.27f )
			},
			Contact( id, "Éclair de contact", SpellElement.Lightning )
		],
		TechniqueId.LightningGuard =>
		[
			Defense( "Étincelles aux bras", TechniqueDefinitions.LightningGuardDefense ),
			Defense( "Décharge au blocage", TechniqueDefinitions.LightningGuardDefense, 18 ) with { LayerPhase = SpellVfxPhase.Contact }
		],
		TechniqueId.LightningThrust =>
		[
			Still( "Charge du bras", 0.65f, VfxReviewView.Actor, preview => Thrust( preview, traveling: false ) ) with { LayerPhase = SpellVfxPhase.Charge },
			new( "Traînée de ruée", 0.65f, VfxReviewView.Line, preview =>
			{
				var actor = Thrust( preview, traveling: true );
				return time =>
				{
					var offset = Vector3.Forward * (Math.Clamp( time / 0.42f, 0f, 1f ) * 260f - 115f);
					actor.WorldPosition = preview.Floor + offset + Vector3.Up * 2f;
					preview.Track( offset + Vector3.Backward * 40f );
				};
			} ) { LayerPhase = SpellVfxPhase.Flight },
			Contact( id, "Salve au contact", SpellElement.Lightning )
		],
		TechniqueId.LightningSweep =>
		[
			Still( "Charge du bras", TechniqueDefinitions.LightningSweepProfile.Windup + 0.18f, VfxReviewView.Actor, preview =>
				MeleeSwing.Preview( preview.Actor(), Rotation.Identity, TechniqueDefinitions.LightningSweepProfile, striking: false ) ) with { LayerPhase = SpellVfxPhase.Charge },
			Still( "Croissant", 0.49f, VfxReviewView.Line, preview =>
				MeleeSwing.Preview( preview.Actor( Vector3.Backward * 35f ), Rotation.Identity, TechniqueDefinitions.LightningSweepProfile, striking: true ) ),
			Contact( id, "Étincelle de touche", SpellElement.Lightning )
		],
		TechniqueId.LightningWall => Wall( id, TechniqueDefinitions.LightningWallZone, "Réseau d’arcs" ),
		TechniqueId.WaterJet => Projectile( id, "Impact", 0.9f ),
		TechniqueId.WaterVeil =>
		[
			Defense( "Montée du voile", TechniqueDefinitions.WaterVeilDefense ),
			Defense( "Ondulations au contact", TechniqueDefinitions.WaterVeilDefense, 12 ) with { LayerPhase = SpellVfxPhase.Contact },
			Defense( "Rupture du voile", TechniqueDefinitions.WaterVeilDefense, TechniqueDefinitions.WaterVeilDefense.Capacity ) with { LayerPhase = SpellVfxPhase.Release },
			new( "Deux contacts et rupture", 1.65f, VfxReviewView.Actor, preview =>
			{
				var actor = preview.Actor();
				var profile = TechniqueDefinitions.WaterVeilDefense;
				var defense = ElementalDefense.Start( actor, profile, preview: true );
				var count = 0;
				return time =>
				{
					if ( !defense.IsValid() || count >= 3 || time < 0.26f + count * 0.29f )
						return;
					var origin = actor.WorldPosition + new Vector3( 95, count % 2 == 0 ? -42 : 42, 48 );
					defense.Absorb( count == 2 ? profile.Capacity : 8, origin );
					count++;
				};
			} )
		],
		TechniqueId.WaterPrison =>
		[
			Bubble( "Fermeture", 0.36f, held: false ),
			Bubble( "Maintien", 1.55f, held: true ),
			Still( "Libération", 0.85f, VfxReviewView.Contact, preview =>
			{
				preview.Actor();
				ElementalSpellImpact.Emit( preview.Scene, SpellElement.Water, SpellImpactKind.Burst,
					preview.Floor + Vector3.Up * 4f, Vector3.Up, preview: true, spell: id );
			} ) with { LayerPhase = SpellVfxPhase.Release }
		],
		TechniqueId.WaterSurge =>
		[
			new( "Front de vague", 0.85f, VfxReviewView.Line, preview =>
			{
				var profile = TechniqueDefinitions.WaterSurgeZone;
				var wave = ElementalZone.Preview( preview.Scene, preview.Floor, Rotation.Identity, profile, breaking: false );
				return time =>
				{
					var offset = Vector3.Forward * ((time - 0.34f) * profile.Speed);
					wave.WorldPosition = preview.Floor + offset;
					preview.Track( offset * 0.8f );
				};
			} ),
			Still( "Retombée", 0.54f, VfxReviewView.Wall, preview =>
				ElementalZone.Preview( preview.Scene, preview.Floor, Rotation.Identity, TechniqueDefinitions.WaterSurgeZone, breaking: true ) ),
			Contact( id, "Éclaboussure de touche", SpellElement.Water )
		],
		TechniqueId.WaterWall => Wall( id, TechniqueDefinitions.WaterWallZone, "Nappe descendante" ),
		_ => []
	};

	private static VfxReviewStage Still( string name, float duration, VfxReviewView view, Action<VfxReviewPreview> setup ) =>
		new( name, duration, view, preview =>
		{
			setup( preview );
			return null;
		} );

	internal static bool HasStandaloneEffect( GameObject root ) =>
		root.Components.Get<VfxReviewEffect>( FindMode.EverythingInSelf ).IsValid();

	internal static VfxReviewStage[] Standalone( GameObject root, Guid selected )
	{
		if ( !HasStandaloneEffect( root ) )
			return [];
		return [new( "Effet", 3f, VfxReviewView.Impact, preview =>
		{
			var clone = root.Clone( new Transform( preview.Floor ), preview.Scene, false );
			var effect = clone.Components.Get<VfxReviewEffect>( FindMode.EverythingInSelf );
			int? childIndex = null;
			if ( selected != Guid.Empty && effect is VfxCompositeEffect && root.Components.Get<VfxCompositeEffect>( FindMode.EverythingInSelf ) is { } source )
			{
				var children = source.ChildEffects.ToArray();
				var index = Array.FindIndex( children, child => child.GameObject.Id == selected );
				if ( index >= 0 )
					childIndex = index;
			}
			effect.ConfigurePlayback( true, childIndex );
			clone.Enabled = true;
			return time => effect.SeekPreview( (int)Math.Round( time * VfxReviewEffect.PreviewFramesPerSecond ) );
		} )];
	}

	private static VfxReviewStage[] Projectile( TechniqueId id, string impactName, float impactDuration )
	{
		var profile = TechniqueCatalog.Get( id ).Projectile;
		ProjectileVfx Create( VfxReviewPreview preview ) => new( preview.Scene, profile.Visuals, profile.Explosion?.Radius ?? 0f );
		return
		[
			new( "Charge", profile.Launch.ChargeDuration + 0.16f, VfxReviewView.Actor, preview =>
			{
				var actor = preview.Actor();
				var visuals = Create( preview );
				return time =>
				{
					var position = CombatProjectile.MuzzleOrigin( actor, profile, Vector3.Forward, profile.TraceRadius );
					visuals.Update( CombatProjectile.CastPhase.Charging, new Transform( position ),
						Math.Clamp( time / profile.Launch.ChargeDuration, 0f, 1f ), Vector3.Up );
				};
			} ) { LayerPhase = SpellVfxPhase.Charge },
			new( "Vol et traînée", 0.53f, VfxReviewView.Line, preview =>
			{
				var visuals = Create( preview );
				return time =>
				{
					var offset = Vector3.Forward * ((time - 0.22f) * profile.Launch.Speed);
					preview.Track( offset + Vector3.Backward * 30f );
					visuals.Update( CombatProjectile.CastPhase.Flying, new Transform( preview.Floor + offset + Vector3.Up * 47f ), 1f, Vector3.Up );
				};
			} ) { LayerPhase = SpellVfxPhase.Flight },
			new( impactName, impactDuration, VfxReviewView.Impact, preview =>
			{
				var visuals = Create( preview );
				var pose = new Transform( preview.Floor + Vector3.Up * 19f );
				return _ => visuals.Update( CombatProjectile.CastPhase.WorldImpact, pose, 1f, Vector3.Up );
			} ) { LayerPhase = SpellVfxPhase.Contact }
		];
	}

	internal static VfxReviewStage ProjectileSequence( ProjectileProfile profile )
	{
		var charge = MathF.Max( 0.01f, profile.Launch.ChargeDuration );
		const float flight = 0.55f;
		return new( "Charge, vol et impact", charge + flight + 1.4f, VfxReviewView.Line, preview =>
		{
			var player = preview.Actor();
			var origin = CombatProjectile.MuzzleOrigin( player, profile, Vector3.Forward, profile.TraceRadius );
			var visuals = new ProjectileVfx( preview.Scene, profile.Visuals, profile.Explosion?.Radius ?? 0f );
			return time =>
			{
				var flightAge = Math.Clamp( time - charge, 0f, flight );
				var speed = profile.Launch.Speed;
				var offset = new Vector3( flightAge * speed, flightAge * flightAge * speed * 0.6f, 0 );
				var direction = new Vector3( 1, 1.2f * flightAge, 0 );
				var phase = time < charge ? CombatProjectile.CastPhase.Charging
					: time < charge + flight ? CombatProjectile.CastPhase.Flying : CombatProjectile.CastPhase.WorldImpact;
				preview.Track( offset );
				visuals.Update( phase, new Transform( origin + offset, Rotation.LookAt( direction ) ),
					Math.Clamp( time / charge, 0f, 1f ), Vector3.Backward );
			};
		} );
	}

	private static VfxReviewStage Defense( string name, ElementalDefenseProfile profile, int damage = 0 ) =>
		new( name, damage == 0 ? 1.4f : 0.98f, VfxReviewView.Actor, preview =>
		{
			var actor = preview.Actor();
			var defense = ElementalDefense.Start( actor, profile, preview: true );
			var struck = false;
			return time =>
			{
				if ( damage == 0 || time < DefenseContactTime || struck )
					return;
				struck = true;
				defense.Absorb( damage, actor.WorldPosition + new Vector3( 95f, -23f, 48f ) );
			};
		} );

	private static VfxReviewStage[] Wall( TechniqueId id, ElementalZoneProfile profile, string title ) =>
	[
		Still( title, 2.45f, VfxReviewView.Wall, preview =>
			ElementalZone.Preview( preview.Scene, preview.Floor, Rotation.Identity, profile, breaking: false ) ),
		Contact( id, "Franchissement", profile.Element,
			profile.Element is SpellElement.Fire or SpellElement.Lightning ? SpellImpactKind.WallContact : SpellImpactKind.Contact )
	];

	private static VfxReviewStage Contact( TechniqueId spell, string name, SpellElement element, SpellImpactKind kind = SpellImpactKind.Contact ) =>
		Still( name, 0.81f, VfxReviewView.Contact, preview =>
		{
			preview.Actor();
			var height = element == SpellElement.Water ? 8f : 35f;
			ElementalSpellImpact.Emit( preview.Scene, element, kind, preview.Floor + new Vector3( -9f, -13f, height ),
				element == SpellElement.Lightning ? Vector3.Backward : Vector3.Up, preview: true, spell: spell );
		} ) with { LayerPhase = SpellVfxPhase.Contact };

	private static PlayerController Thrust( VfxReviewPreview preview, bool traveling )
	{
		var actor = preview.Actor();
		var obj = ElementalSpellVfx.Local( preview.Scene, "Percée foudroyante" );
		obj.WorldPosition = actor.WorldPosition + TechniqueDefinitions.LightningThrustMarker.FollowOffset;
		var thrust = obj.Components.Create<LightningThrustVfx>();
		thrust.Actor = actor.GameObject;
		thrust.Direction = Vector3.Forward;
		thrust.Traveling = traveling;
		obj.Enabled = true;
		return actor;
	}

	private static VfxReviewStage Bubble( string name, float duration, bool held ) =>
		Still( name, duration, VfxReviewView.Actor, preview =>
		{
			var actor = preview.Actor();
			var profile = TechniqueDefinitions.WaterObject;
			var bubble = ElementalSpellVfx.Local( preview.Scene, "Bulle d’eau" );
			bubble.WorldPosition = actor.WorldPosition + profile.FollowOffset;
			var effect = TechniqueDefinitions.CreateWaterPrisonVisual( bubble, profile.Radius );
			if ( held )
				effect.RiseDuration = 0.01f;
			bubble.Enabled = true;
		} );
}
