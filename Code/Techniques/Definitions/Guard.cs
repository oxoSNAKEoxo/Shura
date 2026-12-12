namespace Shura;

internal static partial class TechniqueDefinitions
{
	private const float GuardDamageScale = 0.45f;

	private const float GuardFacingDot = 0.5f;

	[SkipHotload]
	private static readonly StatusApplication GuardStatus = new( Status: CombatStatus.Guard, Duration: 1.25f ) { Multiplier = GuardDamageScale, Feedback = "Garde", GuardFacingDot = GuardFacingDot };

	/// <summary>Le profil règle la durée, la réduction des dégâts, l’angle frontal et le libellé affiché.</summary>
	[SkipHotload]
	internal static readonly TechniqueDefinition Guard = new(
		Name: "Garde",
		Effect: "Réduction des dégâts de face",
		Trigger: "À la commande, pendant 1,25 s",
		Cooldown: 2.5f,
		Execute: CastGuard );

	private static bool CastGuard( TechniqueCast cast ) =>
		cast.Grant( GuardStatus );
}
