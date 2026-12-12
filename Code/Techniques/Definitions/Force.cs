namespace Shura;

internal static partial class TechniqueDefinitions
{

	[SkipHotload]
	private static readonly FieldProfile ForceLink = new( FieldKind.Marker, Lifetime: 0.26f )
	{
		Appearance = new( Tint: new Color( 0.55f, 0.92f, 1f ) ) { Width = 2f }
	};

	private static readonly Knockback ForcedMovement = new( Horizontal: 390f, Lift: 85f );

	[SkipHotload]
	internal static readonly TechniqueDefinition Force = new(
		Name: "Déplacement forcé",
		Effect: "Poussée · maintenir Alt pour attirer",
		Trigger: "À la commande",
		Cooldown: 2f,
		Execute: CastForce );

	private static bool CastForce( TechniqueCast cast )
	{
		var trace = cast.Aim( range: 550f );
		var target = TechniqueCast.FindPlayer( trace );
		if ( !target.IsValid() || target.Components.Get<CombatHealth>()?.IsKnockedOut != false )
			return false;

		target.Components.Get<CombatStatusEffects>().ApplyDisplacement( target.WorldPosition - cast.Position, cast.Alternate, ForcedMovement );
		cast.DrawLink( cast.Origin, trace.EndPosition, ForceLink );
		return true;
	}
}
