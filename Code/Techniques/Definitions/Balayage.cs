namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload]
	internal static readonly MeleeProfile BalayageSwing = new( Windup: 0.28f, Reach: 95f, HalfAngle: 75f, Damage: 28 );

	[SkipHotload]
	internal static readonly TechniqueDefinition Balayage = new(
		Name: "Balayage",
		Effect: "Dégâts dans un secteur large",
		Trigger: "Après préparation",
		Cooldown: 1.25f,
		Execute: CastBalayage );

	private static bool CastBalayage( TechniqueCast cast )
	{
		MeleeSwing.StartSwing( cast.Controller, cast.Facing, BalayageSwing );
		return true;
	}
}
