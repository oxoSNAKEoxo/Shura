namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload]
	internal static readonly SimpleProjectileVisuals QuickThrowVisuals = new(
		Model: "models/dev/sphere.vmdl", TrailDuration: 0.16f,
		ChargeTint: new Color( 1f, 0.62f, 0.12f ), FlightTint: new Color( 0.16f, 0.9f, 1f ) );

	[SkipHotload]
	internal static readonly ProjectileProfile LancerRapideProjectile = new( Launch: new(
		ChargeDuration: 0f,
		Speed: 1550f,
		Range: 800f,
		Damage: 8 ) )
	{
		SimpleVisuals = QuickThrowVisuals
	};

	[SkipHotload]
	internal static readonly TechniqueDefinition LancerRapide = new(
		Name: "Lancer rapide",
		Effect: "Petit projectile de dégâts",
		Trigger: "Sans préparation",
		Cooldown: 1f,
		Projectile: LancerRapideProjectile );
}
