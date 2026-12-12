namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload]
	private static readonly StatusApplication ParryStatus = new( Status: CombatStatus.Parry, Duration: 0.55f )
	{
		Feedback = "Parade active"
	};

	/// <summary>Le profil règle la fenêtre et le libellé. <see cref="CombatStatusEffects"/> applique la parade au prochain coup.</summary>
	[SkipHotload]
	internal static readonly TechniqueDefinition Parry = new(
		Name: "Parade",
		Effect: "Annule les dégâts du premier coup reçu",
		Trigger: "À la commande, fenêtre de 0,55 s",
		Cooldown: 2f,
		Execute: CastParry );

	private static bool CastParry( TechniqueCast cast ) =>
		cast.Grant( ParryStatus );
}
