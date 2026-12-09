namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload]
	internal static readonly ObjectProfile RecallAnchor = new( Kind: TechniqueObjectKind.Anchor, Lifetime: 8f )
	{
		Model = new( Path: "models/dev/sphere.vmdl", Offset: Vector3.Up * 7f, Scale: new Vector3( 0.24f ), Tint: new Color( 0.48f, 0.95f, 0.78f ) )
	};

	[SkipHotload]
	internal static readonly TechniqueDefinition RetourABalise = new(
		Name: "Retour à une balise",
		Effect: "Revient au repère visible",
		Trigger: "Poser, puis réactiver",
		Cooldown: 6f,
		Execute: CastRetourABalise, Recast: TechniqueRecast.Mark );

	private static bool CastRetourABalise( TechniqueCast cast ) =>
		cast.Actions?.UseMark( cast.Point, range: 650f ) == true;
}

public sealed partial class TechniqueActions
{
	private TechniqueObject _mark;

	internal bool UseMark( Vector3 point, float range )
	{
		if ( _mark.IsValid() )
		{
			if ( !CanOccupy( _mark.WorldPosition ) )
				return false;
			MoveInstantly( _mark.WorldPosition );
			_mark.GameObject.Destroy();
			_mark = null;
			Recast &= ~TechniqueRecast.Mark;
			Report( "Retour", CombatFeedbackKind.Boost );
			return true;
		}
		if ( !GroundAt( point, range, out var position ) )
			return false;
		_mark = TechniqueObject.Spawn( GameObject, position, TechniqueDefinitions.RecallAnchor );
		Recast |= TechniqueRecast.Mark;
		return true;
	}
}
