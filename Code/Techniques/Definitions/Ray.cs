namespace Shura;

internal static partial class TechniqueDefinitions
{

	[SkipHotload]
	private static readonly FieldProfile InstantShotLink = new( FieldKind.Marker, Lifetime: 0.26f )
	{
		Appearance = new( Tint: new Color( 0.55f, 0.92f, 1f ) ) { Width = 2f }
	};

	[SkipHotload]
	internal static readonly TechniqueDefinition Ray = new(
		Name: "Tir instantané",
		Effect: "Dégâts à la première cible sur le rayon",
		Trigger: "À la commande",
		Cooldown: 1f,
		Execute: CastRay );

	private static bool CastRay( TechniqueCast cast )
	{
		var trace = cast.Aim( range: 1500f );
		var decoy = TechniqueObject.FindDecoy( cast.Scene, cast.Source, cast.Origin, trace.EndPosition, 0f );
		if ( decoy.IsValid() )
		{
			var contact = decoy.WorldPosition + Vector3.Up * 36f;
			decoy.Dissolve();
			cast.DrawLink( cast.Origin, contact, InstantShotLink );
			return true;
		}

		TechniqueCast.FindPlayer( trace )?.Components.Get<CombatHealth>()?.TakeDamage( amount: 18, cast.Source, cast.Origin );
		cast.DrawLink( cast.Origin, trace.EndPosition, InstantShotLink );
		return true;
	}
}
