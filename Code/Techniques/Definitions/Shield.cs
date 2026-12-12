namespace Shura;

internal static partial class TechniqueDefinitions
{
	private const int ShieldAbsorption = 35;

	[SkipHotload]
	private static readonly StatusApplication ShieldStatus = new( Status: CombatStatus.Shield, Duration: 4f ) { ShieldPoints = ShieldAbsorption };

	/// <summary>Le profil fixe la durée et les points. <see cref="CombatStatusEffects"/> affiche la protection restante.</summary>
	[SkipHotload]
	internal static readonly TechniqueDefinition Shield = new(
		Name: "Protection absorbante",
		Effect: $"Absorbe jusqu’à {ShieldAbsorption} dégâts",
		Trigger: "À la commande, pendant 4 s",
		Cooldown: 5f,
		Execute: CastShield );

	private static bool CastShield( TechniqueCast cast ) =>
		cast.Grant( ShieldStatus );
}
