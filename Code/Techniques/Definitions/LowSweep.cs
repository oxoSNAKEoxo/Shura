namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload]
	internal static readonly MeleeProfile LowSweepSwing = new( Windup: 0.26f, Reach: 82f, HalfAngle: 67f, Damage: 14 )
	{
		Appearance = MeleeAppearance.Standard,
		OriginHeight = 13f,
		TargetHeightTolerance = 20f,
		HitsMultipleTargets = true,
		RootDuration = 0.55f
	};

	[SkipHotload]
	internal static readonly TechniqueDefinition LowSweep = new(
		Name: "Balayage bas",
		Effect: "Dégâts et chancelle au ras du sol",
		Trigger: "Après préparation",
		Cooldown: 2f,
		Execute: CastLowSweep );

	private static bool CastLowSweep( TechniqueCast cast )
	{
		MeleeSwing.StartSwing( cast.Controller, cast.AimFacing, LowSweepSwing );
		return true;
	}
}
