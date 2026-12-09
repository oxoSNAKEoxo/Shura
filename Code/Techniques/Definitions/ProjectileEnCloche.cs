namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload]
	private static readonly LobProfile Lob = new(
		Range: 900f, Gravity: 920f, ExtraHeight: 190f, CollisionRadius: 6f,
		Impact: new FieldProfile( Kind: FieldKind.Explosion, Lifetime: 0.35f, Radius: 115f, Damage: 26 ) );

	[SkipHotload]
	internal static readonly TechniqueDefinition ProjectileEnCloche = new(
		Name: "Projectile en cloche",
		Effect: "Dégâts dans une sphère",
		Trigger: "À l’impact du projectile",
		Cooldown: 2f,
		Execute: CastProjectileEnCloche );

	private static bool CastProjectileEnCloche( TechniqueCast cast )
	{
		if ( !cast.TryGround( Lob.Range, out var position, requireLineOfSight: false ) )
			return false;

		LobbedProjectile.Launch( cast.Source, cast.Origin, position, Lob );
		return true;
	}
}
