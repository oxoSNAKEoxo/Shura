namespace Shura;

internal static partial class TechniqueDefinitions
{
	private const float FireImpactScale = 2f;

	private const string FireballAudioFolder = "audio/techniques/fireball/";

	[SkipHotload]
	internal static readonly ProjectileVisuals BouleDeFeuVisuals = new(
		DiameterCm: 90f,
		Palette: "vfx/fire/fire-palette.vfxpal",
		HeadMaterial: "vfx/fire/materials/mi-weapon-basic-fire.vmat",
		BeginFlight: ( visuals, pose ) => visuals.BeginFireballFlight( pose ),
		Impact: ( visuals, pose, radius ) => visuals.ShowFireballImpact( pose, radius, FireImpactScale ),
		UseProjectileImpactPose: true );

	[SkipHotload]
	internal static readonly ProjectileProfile BouleDeFeuProjectile = new( Launch: new(
		ChargeDuration: 1f,
		Speed: 875f,
		Range: 11000f,
		Damage: 27 ) )
	{
		Muzzle = ProjectileMuzzle.Chest,
		ChargeAtMuzzle = true,
		TraceSurface = true,
		DispersedByWind = false,
		Explosion = new( Kind: FieldKind.Explosion, Lifetime: 0.4f, Radius: 122f )
		{
			Appearance = new FieldAppearance { ShowMarker = false }
		},
		Visuals = BouleDeFeuVisuals
	};

	[SkipHotload]
	internal static readonly TechniqueDefinition BouleDeFeu = new(
		Name: "Boule de feu",
		Effect: "Explosion sphérique",
		Trigger: "Au premier contact, après préparation",
		Cooldown: 4f,
		Projectile: BouleDeFeuProjectile )
	{
		Audio =
		[
			new( Sound: FireballAudioFolder + "cast.sound",
				StartOn: TechniqueAudioEvent.Preparation,
				StopOn: TechniqueAudioEvent.Cancelled,
				FollowUntil: TechniqueAudioEvent.Launch ),
			new( Sound: FireballAudioFolder + "flight.sound",
				StartOn: TechniqueAudioEvent.Launch,
				StopOn: TechniqueAudioEvent.Impact | TechniqueAudioEvent.End,
				FollowUntil: TechniqueAudioEvent.End ),
			new( Sound: FireballAudioFolder + "impact.sound",
				StartOn: TechniqueAudioEvent.Impact )
		]
	};
}

internal sealed partial class ProjectileVfx
{
	internal void BeginFireballFlight( Transform pose )
	{
		var model = Model.Load( "vfx/fire/cascade-shot/models/sm_ky_sphereharf03.vmdl" );
		var scale = _visuals.Diameter / (model.Bounds.Size.x * 8f);
		_travel = Spawn( "vfx/fire/cascade-fireball-shura.prefab", pose.WithScale( scale ) );
		_travelLight = Light( pose, true );
	}

	internal void ShowFireballImpact( Transform pose, float radius, float scale )
	{
		var position = pose.Position;
		Spawn( "vfx/fire/ky-hit-fire-shura.prefab", new Transform( position ).WithScale( scale ) );
		CreateStroke( "Bord de l’explosion", 2f, debugOnly: true ).VectorPoints = Enumerable.Range( 0, 65 )
			.Select( i => position + Rotation.FromYaw( i * 360f / 64f ).Forward * radius ).ToList();
		Light( new Transform( position ), false, scale );
	}
}
