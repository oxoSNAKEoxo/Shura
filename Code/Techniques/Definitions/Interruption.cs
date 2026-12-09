namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload]
	internal static readonly TechniqueDefinition Interruption = new(
		Name: "Interruption",
		Effect: "Coupe une attaque en préparation",
		Trigger: "Si la cible prépare une attaque interruptible",
		Cooldown: 1.7f,
		Execute: CastInterruption );

	private static bool CastInterruption( TechniqueCast cast )
	{
		var trace = cast.Aim( range: 600f );
		var target = TechniqueCast.FindPlayer( trace );
		if ( !target.IsValid() || target.Components.Get<CombatHealth>()?.IsKnockedOut != false )
			return false;

		if ( target.Components.Get<TechniqueCaster>()?.InterruptPreparation() != true )
			cast.Caster.ShowFeedback( "Aucune action à interrompre" );
		cast.DrawLink( cast.Origin, trace.EndPosition );
		return true;
	}
}
