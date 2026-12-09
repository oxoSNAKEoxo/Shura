namespace Shura;

internal static partial class TechniqueDefinitions
{
	private const CombatStatus Removes = CombatStatus.Slow | CombatStatus.Root | CombatStatus.Prison;

	[SkipHotload]
	internal static readonly TechniqueDefinition Dissipation = new(
		Name: "Dissipation",
		Effect: "Retire ralentissement et immobilisation",
		Trigger: "À la commande",
		Cooldown: 3f,
		Execute: CastDissipation );

	private static bool CastDissipation( TechniqueCast cast )
	{
		if ( !cast.Effects.Cleanse( Removes ) )
			cast.Caster.ShowFeedback( "Aucune entrave à dissiper" );
		return true;
	}
}
