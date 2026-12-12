namespace Shura;

internal static partial class TechniqueDefinitions
{
	private const CombatStatus Removes = CombatStatus.Slow | CombatStatus.Root | CombatStatus.Prison | CombatStatus.Stun;

	/// <summary>Removes donne les états retirés. CastDissipation fournit les messages de réussite et d’échec.</summary>
	[SkipHotload]
	internal static readonly TechniqueDefinition Cleanse = new(
		Name: "Dissipation",
		Effect: "Retire ralentissement et immobilisation",
		Trigger: "À la commande",
		Cooldown: 3f,
		Execute: CastCleanse );

	private static bool CastCleanse( TechniqueCast cast )
	{
		if ( !cast.Effects.Cleanse( Removes, feedback: "Dissipation" ) )
			cast.Caster.ShowFeedback( "Aucune entrave à dissiper" );
		return true;
	}
}
