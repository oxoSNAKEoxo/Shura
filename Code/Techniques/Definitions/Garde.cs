namespace Shura;

internal static partial class TechniqueDefinitions
{
	internal const float GuardDamageScale = 0.45f;

	internal const float GuardFacingDot = 0.5f;

	[SkipHotload]
	private static readonly StatusApplication GardeStatus = new( Status: CombatStatus.Guard, Duration: 1.25f ) { Multiplier = GuardDamageScale, GuardFacingDot = TechniqueDefinitions.GuardFacingDot };

	[SkipHotload]
	internal static readonly TechniqueDefinition Garde = new(
		Name: "Garde",
		Effect: "Réduction des dégâts de face",
		Trigger: "À la commande, pendant 1,25 s",
		Cooldown: 2.5f,
		Execute: CastGarde );

	private static bool CastGarde( TechniqueCast cast ) =>
		cast.Grant( GardeStatus );
}
