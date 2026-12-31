namespace Shura;

internal static partial class TechniqueDefinitions
{
	private const float FireImpactScale = 2f;
	private const float FireballFlightMeshScale = 8f;
	private const string FireballFlightReferenceModel = "vfx/fire/cascade-shot/models/sm_ky_sphereharf03.vmdl";

	private const string FireballAudioFolder = "audio/techniques/fireball/";

	[SkipHotload]
	internal static readonly ProjectileVisuals FireballVisuals = new(
		Technique: TechniqueId.Fireball,
		DiameterCm: 90f,
		Palette: "vfx/fire/fire-palette.vfxpal",
		HeadMaterial: "vfx/fire/materials/mi-weapon-basic-fire.vmat",
		BeginFlight: ( visuals, pose ) => visuals.BeginFireballFlight( pose, FireballFlightReferenceModel, FireballFlightMeshScale ),
		Impact: ( visuals, pose, radius ) => visuals.ShowFireballImpact( pose, radius, FireImpactScale ),
		UseProjectileImpactPose: true );

	[SkipHotload]
	internal static readonly ProjectileProfile FireballProjectile = new( Launch: new(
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
			AffectsCaster = false,
			Appearance = new FieldAppearance { ShowMarker = false }
		},
		Visuals = FireballVisuals
	};

	[SkipHotload]
	internal static readonly TechniqueDefinition Fireball = new(
		Name: "Fireball",
		Effect: "Spherical explosion",
		Trigger: "On first contact, after preparation",
		Cooldown: 4f,
		Projectile: FireballProjectile )
	{
		VisualPrefab = "vfx/fire/spells/fireball.prefab",
		Audio =
		[
			new( Sound: FireballAudioFolder + "cast.sound",
				StartOn: TechniqueAudioEvent.Preparation,
				StopOn: TechniqueAudioEvent.Cancelled,
				FollowUntil: TechniqueAudioEvent.Launch,
				Volume: 0.85f ),
			new( Sound: FireballAudioFolder + "flight.sound",
				StartOn: TechniqueAudioEvent.Launch,
				StopOn: TechniqueAudioEvent.Impact | TechniqueAudioEvent.End,
				FollowUntil: TechniqueAudioEvent.End,
				Volume: 0.75f ),
			new( Sound: FireballAudioFolder + "impact.sound",
				StartOn: TechniqueAudioEvent.Impact,
				Volume: 0.95f )
		]
	};
}
