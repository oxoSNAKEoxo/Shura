namespace Shura;

internal static partial class TechniqueDefinitions
{
	internal const float EmberStrikeDuration = 4f;
	internal const int EmberStrikeBonusDamage = 12;

	[SkipHotload]
	internal static readonly TechniqueDefinition EmberStrike = new(
		"Frappe de braise", $"Le prochain coup de mêlée inflige {EmberStrikeBonusDamage} dégâts supplémentaires à sa première cible",
		$"À l’impact, dans les {EmberStrikeDuration:0} s suivant l’activation", 6f, CastEmberStrike )
	{
		VisualPrefab = "vfx/fire/spells/ember-strike.prefab"
	};

	private static bool CastEmberStrike( TechniqueCast cast )
	{
		var effects = cast.Controller.Components.Get<CombatStatusEffects>();
		if ( !effects.IsValid() )
			return false;

		effects.Grant( new StatusApplication( CombatStatus.EmberStrike, EmberStrikeDuration ), report: false );
		return true;
	}

	internal static void ShowEmberStrikeImpact( Scene scene, Vector3 position, Vector3 normal, bool preview = false ) =>
		ElementalSpellImpact.Emit( scene, SpellElement.Fire, SpellImpactKind.Contact, position, normal, preview, TechniqueId.EmberStrike );
}
