namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload]
	private static readonly StatusApplication ParadeStatus = new( Status: CombatStatus.Parry, Duration: 0.55f );

	[SkipHotload]
	internal static readonly TechniqueDefinition Parade = new(
		Name: "Parade",
		Effect: "Annule les dégâts du premier coup reçu",
		Trigger: "À la commande, fenêtre de 0,55 s",
		Cooldown: 2f,
		Execute: CastParade );

	private static bool CastParade( TechniqueCast cast ) =>
		cast.Grant( ParadeStatus );
}
