namespace Shura;

internal static partial class TechniqueDefinitions
{
	internal const float ResistanceDamageScale = 0.65f;

	[SkipHotload]
	private static readonly StatusApplication RenforcementStatus = new( Status: CombatStatus.Resistance, Duration: 4f ) { Multiplier = ResistanceDamageScale };

	[SkipHotload]
	internal static readonly TechniqueDefinition Renforcement = new(
		Name: "Renforcement",
		Effect: "Réduction des dégâts reçus",
		Trigger: "À la commande, pendant 4 s",
		Cooldown: 5f,
		Execute: CastRenforcement );

	private static bool CastRenforcement( TechniqueCast cast ) =>
		cast.Grant( RenforcementStatus );
}
