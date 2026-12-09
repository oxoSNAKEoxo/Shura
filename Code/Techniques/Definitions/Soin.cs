namespace Shura;

internal static partial class TechniqueDefinitions
{
	private const int HealingAmount = 25;

	[SkipHotload]
	internal static readonly TechniqueDefinition Soin = new(
		Name: "Soin",
		Effect: $"Récupère {HealingAmount} PV",
		Trigger: "À la commande",
		Cooldown: 4f,
		Execute: CastSoin );

	private static bool CastSoin( TechniqueCast cast )
	{
		var restored = cast.Health.Heal( HealingAmount );
		if ( restored > 0 )
			cast.Caster.Components.Get<CombatFeedback>()?.Report( $"+{restored} PV", CombatFeedbackKind.Heal );
		else
			cast.Caster.ShowFeedback( "Vie pleine" );
		return true;
	}
}
