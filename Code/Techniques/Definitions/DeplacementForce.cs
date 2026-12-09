namespace Shura;

internal static partial class TechniqueDefinitions
{
	private static readonly Knockback ForcedMovement = new( Horizontal: 390f, Lift: 85f );

	[SkipHotload]
	internal static readonly TechniqueDefinition DeplacementForce = new(
		Name: "Déplacement forcé",
		Effect: "Poussée · maintenir Alt pour attirer",
		Trigger: "À la commande",
		Cooldown: 2f,
		Execute: CastDeplacementForce );

	private static bool CastDeplacementForce( TechniqueCast cast )
	{
		var trace = cast.Aim( range: 550f );
		var target = TechniqueCast.FindPlayer( trace );
		if ( !target.IsValid() || target.Components.Get<CombatHealth>()?.IsKnockedOut != false )
			return false;

		target.Components.Get<CombatStatusEffects>().ApplyDisplacement( target.WorldPosition - cast.Position, cast.Alternate, ForcedMovement );
		cast.DrawLink( cast.Origin, trace.EndPosition );
		return true;
	}
}
