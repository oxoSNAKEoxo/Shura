namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload]
	internal static readonly MeleeProfile BalayageBasSwing = new( Windup: 0.26f, Reach: 82f, HalfAngle: 67f, Damage: 14 )
	{
		OriginHeight = 13f,
		TargetHeightTolerance = 20f,
		HitsMultipleTargets = true,
		RootDuration = 0.55f
	};

	[SkipHotload]
	internal static readonly TechniqueDefinition BalayageBas = new(
		Name: "Balayage bas",
		Effect: "Dégâts et chancelle au ras du sol",
		Trigger: "Après préparation",
		Cooldown: 2f,
		Execute: CastBalayageBas );

	private static bool CastBalayageBas( TechniqueCast cast )
	{
		MeleeSwing.StartSwing( cast.Controller, cast.AimFacing, BalayageBasSwing );
		return true;
	}
}
