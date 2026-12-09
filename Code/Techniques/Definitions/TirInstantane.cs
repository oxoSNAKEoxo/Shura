namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload]
	internal static readonly TechniqueDefinition TirInstantane = new(
		Name: "Tir instantané",
		Effect: "Dégâts à la première cible sur le rayon",
		Trigger: "À la commande",
		Cooldown: 1f,
		Execute: CastTirInstantane );

	private static bool CastTirInstantane( TechniqueCast cast )
	{
		var trace = cast.Aim( range: 1500f );
		var decoy = TechniqueObject.FindDecoy( cast.Scene, cast.Source, cast.Origin, trace.EndPosition, 0f );
		if ( decoy.IsValid() )
		{
			var contact = decoy.WorldPosition + Vector3.Up * 36f;
			decoy.Dissolve();
			cast.DrawLink( cast.Origin, contact );
			return true;
		}

		TechniqueCast.FindPlayer( trace )?.Components.Get<CombatHealth>()?.TakeDamage( amount: 18, cast.Source, cast.Origin );
		cast.DrawLink( cast.Origin, trace.EndPosition );
		return true;
	}
}
