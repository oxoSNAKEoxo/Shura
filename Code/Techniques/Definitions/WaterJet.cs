namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload]
	internal static readonly ProjectileVisuals WaterJetVisuals = new(
		Technique: TechniqueId.WaterJet,
		DiameterCm: 60f,
		Palette: "vfx/water/water-palette.vfxpal",
		HeadMaterial: "vfx/water/materials/water-projectile.vmat",
		BeginFlight: ( visuals, pose ) => visuals.BeginWaterFlight( pose ),
		Impact: ( visuals, pose, _ ) => visuals.ShowWaterImpact( pose ) );

	[SkipHotload]
	internal static readonly ProjectileProfile WaterJetProjectile = new( Launch: new(
		ChargeDuration: 0.3f,
		Speed: 850f,
		Range: 950f,
		Damage: 20 ) )
	{
		Muzzle = ProjectileMuzzle.Hand,
		ChargeAtMuzzle = true,
		TraceSurface = true,
		UseSurfaceContact = true,
		Visuals = WaterJetVisuals
	};

	[SkipHotload]
	internal static readonly TechniqueDefinition WaterJet = new(
		Name: "Water Jet",
		Effect: "Water mass launched in a straight line",
		Trigger: "After preparation",
		Cooldown: 2.5f,
		Projectile: WaterJetProjectile )
	{
		VisualPrefab = "vfx/water/spells/water-jet.prefab",
		Audio =
		[
			new( Sound: "audio/techniques/water/cast.sound",
				StartOn: TechniqueAudioEvent.Preparation,
				StopOn: TechniqueAudioEvent.Cancelled | TechniqueAudioEvent.Launch,
				FollowUntil: TechniqueAudioEvent.Launch,
				FadeOut: 0.06f,
				Volume: 0.7f,
				Pitch: 1.15f ),
			new( Sound: "audio/techniques/water/cast.sound",
				StartOn: TechniqueAudioEvent.Launch,
				StopOn: TechniqueAudioEvent.Impact | TechniqueAudioEvent.End,
				FollowUntil: TechniqueAudioEvent.End,
				FadeOut: 0.1f,
				Volume: 0.85f,
				Pitch: 0.95f ),
			new( Sound: "audio/techniques/water/impact.sound",
				StartOn: TechniqueAudioEvent.Impact,
				MaxDuration: 1.2f,
				FadeOut: 0.2f,
				Volume: 0.9f,
				Pitch: 1.1f )
		]
	};
}
