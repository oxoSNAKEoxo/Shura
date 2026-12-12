namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload]
	private static readonly LobProfile LobProjectile = new(
		Range: 900f, Gravity: 920f, ExtraHeight: 190f, CollisionRadius: 6f,
		Impact: new FieldProfile( Kind: FieldKind.Explosion, Lifetime: 0.35f, Radius: 115f, Damage: 26 )
		{
			Appearance = new( Tint: new Color( 1f, 0.71f, 0.18f ), TriggeredTint: new Color( 1f, 0.31f, 0.5f ) )
		} )
	{
		Model = "models/dev/sphere.vmdl",
		ModelScale = 0.2f,
		Tint = new Color( 1f, 0.51f, 0.17f ),
		TrailDuration = 0.24f,
		TrailSpacing = 6f
	};

	[SkipHotload]
	internal static readonly TechniqueDefinition Lob = new(
		Name: "Projectile en cloche",
		Effect: "Dégâts dans une sphère",
		Trigger: "À l’impact du projectile",
		Cooldown: 2f,
		Execute: CastLob );

	private static bool CastLob( TechniqueCast cast )
	{
		if ( !cast.TryGround( LobProjectile.Range, out var position, requireLineOfSight: false ) )
			return false;

		LobbedProjectile.Launch( cast.Source, cast.Origin, position, LobProjectile );
		return true;
	}
}
