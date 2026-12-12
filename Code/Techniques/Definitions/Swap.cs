namespace Shura;

internal static partial class TechniqueDefinitions
{
	/// <summary>Les méthodes de permutation de ce fichier définissent l’échange de positions et son retour affiché.</summary>
	[SkipHotload]
	internal static readonly TechniqueDefinition Swap = new(
		Name: "Permutation",
		Effect: "Échange de place avec une balise ou un leurre",
		Trigger: "Sur une cible visée",
		Cooldown: 5f,
		Execute: CastSwap );

	private static bool CastSwap( TechniqueCast cast ) =>
		cast.Actions?.TrySwap( cast.Origin, cast.Direction, range: 650f ) == true;
}

public sealed partial class TechniqueActions
{
	internal bool TrySwap( Vector3 origin, Vector3 direction, float range )
	{
		var end = origin + direction * range;
		var wall = Caster.TraceTerrain( origin, end );
		var visibleDistance = Vector3.Dot( wall.EndPosition - origin, direction );
		var target = Scene.GetAllComponents<TechniqueObject>().Where( candidate =>
			candidate.Kind is TechniqueObjectKind.Anchor or TechniqueObjectKind.Decoy &&
			Vector3.Dot( AimPointForSwap( candidate ) - origin, direction ) > 34f &&
			Vector3.Dot( AimPointForSwap( candidate ) - origin, direction ) <= visibleDistance &&
			origin.DistanceSquared( candidate.WorldPosition ) <= range * range &&
			TechniqueObject.DistanceToSegment( origin, wall.EndPosition, AimPointForSwap( candidate ) ) < 24f )
			.OrderBy( candidate => TechniqueObject.DistanceToSegment( origin, wall.EndPosition, AimPointForSwap( candidate ) ) )
			.ThenBy( candidate => origin.DistanceSquared( candidate.WorldPosition ) ).FirstOrDefault();
		if ( !target.IsValid() || !CanOccupy( target.WorldPosition ) )
			return false;

		var from = WorldPosition;
		var to = target.WorldPosition;
		target.WorldPosition = from;
		target.Transform.ClearInterpolation();
		MoveInstantly( to );
		Report( "Permutation", CombatFeedbackKind.Boost );
		return true;
	}

	private static Vector3 AimPointForSwap( TechniqueObject target ) =>
		target.WorldPosition + Vector3.Up * (target.Kind == TechniqueObjectKind.Anchor ? 8f : 35f);
}
