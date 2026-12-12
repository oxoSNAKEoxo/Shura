namespace Shura;

internal static partial class TechniqueDefinitions
{
	private const int HealingAmount = 25;

	/// <summary>HealingAmount règle le soin, et CastSoin compose le retour affiché.</summary>
	[SkipHotload]
	internal static readonly TechniqueDefinition Heal = new(
		Name: "Soin",
		Effect: $"Récupère {HealingAmount} PV",
		Trigger: "À la commande",
		Cooldown: 4f,
		Execute: CastHeal );

	private static bool CastHeal( TechniqueCast cast )
	{
		var restored = cast.Health.Heal( HealingAmount );
		if ( restored > 0 )
			cast.Caster.Components.Get<CombatFeedback>()?.Report( $"+{restored} PV", CombatFeedbackKind.Heal );
		else
			cast.Caster.ShowFeedback( "Vie pleine" );
		return true;
	}
}
