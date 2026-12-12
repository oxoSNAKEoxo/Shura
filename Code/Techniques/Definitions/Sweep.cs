namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload]
	internal static readonly MeleeProfile SweepSwing = new( Windup: 0.28f, Reach: 95f, HalfAngle: 75f, Damage: 28 )
	{
		Appearance = MeleeAppearance.Standard
	};

	[SkipHotload]
	internal static readonly TechniqueDefinition Sweep = new(
		Name: "Balayage",
		Effect: "Dégâts dans un secteur large",
		Trigger: "Après préparation",
		Cooldown: 1.25f,
		Execute: CastSweep );

	private static bool CastSweep( TechniqueCast cast )
	{
		MeleeSwing.StartSwing( cast.Controller, cast.Facing, SweepSwing );
		return true;
	}
}
