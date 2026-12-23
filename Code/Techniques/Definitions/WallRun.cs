using System;

namespace Shura;

internal static partial class TechniqueDefinitions
{
	/// <summary>StartWallRun règle la montée et le bond. Le retour affiché passe par <see cref="CombatFeedback"/>.</summary>
	[SkipHotload]
	internal static readonly TechniqueDefinition WallRun = new(
		Name: "Course sur paroi",
		Effect: "Monte sur une paroi, puis bondit",
		Trigger: "Au contact d’une paroi visée",
		Cooldown: 3f,
		Execute: CastWallRun );

	private static bool CastWallRun( TechniqueCast cast ) =>
		cast.Actions?.StartWallRun( cast.FlatForward, range: 112f ) == true;
}

public sealed partial class TechniqueActions
{
	internal bool StartWallRun( Vector3 forward, float range )
	{
		var start = WorldPosition + Vector3.Up * 42f;
		var wall = Caster.TraceTerrain( start, start + forward * range );
		if ( !wall.Hit || wall.GameObject?.Tags.Has( MapBoundaries.BoundaryTag ) == true ||
			MathF.Abs( wall.Normal.z ) > 0.25f || Effects.SpeedScale <= 0f )
			return false;
		var basePoint = (wall.EndPosition + wall.Normal * (Controller.BodyRadius + 4f)).WithZ( WorldPosition.z + 2f );
		var approach = Controller.TraceBody( WorldPosition + Vector3.Up * 2f, basePoint );
		if ( approach.Hit || approach.StartedSolid )
			return false;
		var end = basePoint + Vector3.Up * 138f;
		Movement.TravelForTechnique( basePoint, end, 360f, wall.Normal * 205f + Vector3.Up * 235f );
		Report( "Course sur paroi", CombatFeedbackKind.Boost );
		return true;
	}
}
