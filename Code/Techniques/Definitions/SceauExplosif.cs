namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload]
	internal static readonly SimpleProjectileVisuals SealVisuals = new(
		Model: "models/dev/sphere.vmdl", TrailDuration: 0.16f,
		ChargeTint: new Color( 1f, 0.88f, 0.51f ), FlightTint: new Color( 1f, 0.88f, 0.51f ) )
	{
		OverrideSlowTint = true,
		ImpactScale = 0f
	};

	[SkipHotload]
	internal static readonly ProjectileProfile SceauExplosifProjectile = new( Launch: new(
		ChargeDuration: 0.15f,
		Speed: 1020f,
		Range: 900f,
		Damage: 24 ) )
	{
		CollidesWithPlayers = false,
		CollidesWithDecoys = false,
		TraceSurface = true,
		UseSurfaceContact = true,
		ImpactLifetime = 0f,
		Explosion = new( Kind: FieldKind.Explosion, Lifetime: 1.18f, Radius: 108f )
		{
			Delay = 0.85f,
			Appearance = new FieldAppearance
			{
				ShowMarker = false,
				AttachVisuals = ( field, facing ) =>
				{
					field.WorldRotation = facing;
					field.Components.Create<ExplosiveSealVfx>();
				}
			}
		},
		SimpleVisuals = SealVisuals
	};

	[SkipHotload]
	internal static readonly TechniqueDefinition SceauExplosif = new(
		Name: "Sceau explosif",
		Effect: "Sceau fixé au décor, explosion de 2,7 m de rayon",
		Trigger: "Après impact et court délai",
		Cooldown: 4f,
		Projectile: SceauExplosifProjectile );
}
