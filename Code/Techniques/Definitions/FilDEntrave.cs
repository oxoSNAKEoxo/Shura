namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload]
	internal static readonly ObjectProfile WireObject = new( Kind: TechniqueObjectKind.Wire, Lifetime: 10f )
	{
		Line = new( Tint: new Color( 1f, 0.66f, 0.24f ), Width: 2.5f ),
		ContactPadding = 4f,
		StatusDuration = 1.7f
	};

	[SkipHotload]
	internal static readonly ObjectProfile WireAnchor = new( Kind: TechniqueObjectKind.Anchor, Lifetime: 6f )
	{
		Model = new( Path: "models/dev/sphere.vmdl", Offset: Vector3.Up * 7f, Scale: new Vector3( 0.24f ), Tint: new Color( 0.48f, 0.95f, 0.78f ) )
	};

	[SkipHotload]
	internal static readonly TechniqueDefinition FilDEntrave = new(
		Name: "Fil d’entrave",
		Effect: "Ralentit le premier joueur qui traverse le fil",
		Trigger: "Placer deux extrémités",
		Cooldown: 5f,
		Execute: CastFilDEntrave, Recast: TechniqueRecast.Wire );

	private static bool CastFilDEntrave( TechniqueCast cast ) =>
		cast.Actions?.PlaceWire( cast.Point, range: 550f ) == true;
}

public sealed partial class TechniqueActions
{
	private TechniqueObject _wireAnchor;

	internal bool PlaceWire( Vector3 point, float range )
	{
		if ( !GroundAt( point, range, out var position ) )
			return false;
		if ( !_wireAnchor.IsValid() )
		{
			_wireAnchor = TechniqueObject.Spawn( GameObject, position, TechniqueDefinitions.WireAnchor );
			Recast |= TechniqueRecast.Wire;
			return true;
		}
		var start = _wireAnchor.WorldPosition + Vector3.Up * 10f;
		var end = position + Vector3.Up * 10f;
		var distance = start.DistanceSquared( end );
		if ( distance < 36f * 36f || distance > 290f * 290f || Caster.TraceTerrain( start, end ).Hit )
			return false;
		TechniqueObject.Spawn( GameObject, start, TechniqueDefinitions.WireObject, end: end );
		_wireAnchor.GameObject.Destroy();
		_wireAnchor = null;
		Recast &= ~TechniqueRecast.Wire;
		return true;
	}
}

public sealed partial class TechniqueObject
{
	private void TickWire()
	{
		var player = Scene.GetAllComponents<PlayerController>().FirstOrDefault( candidate =>
			candidate.Components.Get<CombatHealth>()?.IsKnockedOut == false &&
			DistanceToSegment( WorldPosition, End, candidate.WorldPosition + Vector3.Up * 8f ) <= candidate.BodyRadius + _profile.ContactPadding );
		if ( !player.IsValid() )
			return;
		player.Components.Get<CombatStatusEffects>().Grant( CombatStatus.Slow, _profile.StatusDuration );
		GameObject.Destroy();
	}
}
