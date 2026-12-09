namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload]
	private static readonly FieldProfile ObstacleTemporaireField = new( Kind: FieldKind.Wall, Lifetime: 3.5f )
	{
		Appearance = new( Tint: new Color( 0.65f, 0.73f, 0.84f ) )
	};

	[SkipHotload]
	internal static readonly TechniqueDefinition ObstacleTemporaire = new(
		Name: "Obstacle temporaire",
		Effect: "Crée un couvert au sol",
		Trigger: "Au placement",
		Cooldown: 4f,
		Execute: CastObstacleTemporaire );

	private static bool CastObstacleTemporaire( TechniqueCast cast )
	{
		if ( !cast.TryGround( range: 600f, out var position ) )
			return false;

		var center = position + Vector3.Up * 59f;
		var check = cast.Scene.Trace.Box( new Vector3( 21f, 130f, 112f ), center, center ).Rotated( cast.Facing ).Run();
		if ( check.StartedSolid || check.Hit )
			return false;

		TechniqueField.Spawn( cast.Scene, cast.Source, center, ObstacleTemporaireField, facing: cast.Facing );
		return true;
	}
}

public sealed partial class TechniqueField
{
	private void CreateWall( Rotation facing )
	{
		GameObject.WorldRotation = facing;
		GameObject.WorldScale = new Vector3( 0.42f, 2.6f, 2.3f );
		var renderer = GameObject.Components.Create<ModelRenderer>();
		renderer.Model = Model.Load( "models/dev/box.vmdl" );
		renderer.Tint = Tint;
		var collider = GameObject.Components.Create<BoxCollider>();
		collider.Scale = new Vector3( 50f );
		collider.Static = true;
	}
}
