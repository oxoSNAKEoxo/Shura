namespace Shura;

internal static partial class TechniqueDefinitions
{
	private const float ResistanceDamageScale = 0.65f;

	[SkipHotload]
	private static readonly StatusApplication ResistanceStatus = new( Status: CombatStatus.Resistance, Duration: 4f ) { Multiplier = ResistanceDamageScale, Feedback = "Résistance" };

	/// <summary>Le profil règle la durée, la réduction des dégâts et le libellé affiché.</summary>
	[SkipHotload]
	internal static readonly TechniqueDefinition Resistance = new(
		Name: "Renforcement",
		Effect: "Réduction des dégâts reçus",
		Trigger: "À la commande, pendant 4 s",
		Cooldown: 5f,
		Execute: CastResistance );

	private static bool CastResistance( TechniqueCast cast ) =>
		cast.Grant( ResistanceStatus );
}
