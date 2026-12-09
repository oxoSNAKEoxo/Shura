namespace Shura;

internal static partial class TechniqueDefinitions
{
	internal const int ShieldAbsorption = 35;

	[SkipHotload]
	private static readonly StatusApplication ProtectionAbsorbanteStatus = new( Status: CombatStatus.Shield, Duration: 4f ) { ShieldPoints = ShieldAbsorption };

	[SkipHotload]
	internal static readonly TechniqueDefinition ProtectionAbsorbante = new(
		Name: "Protection absorbante",
		Effect: $"Absorbe jusqu’à {ShieldAbsorption} dégâts",
		Trigger: "À la commande, pendant 4 s",
		Cooldown: 5f,
		Execute: CastProtectionAbsorbante );

	private static bool CastProtectionAbsorbante( TechniqueCast cast ) =>
		cast.Grant( ProtectionAbsorbanteStatus );
}
