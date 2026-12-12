namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload]
	internal static readonly ObjectProfile DecoyObject = new( Kind: TechniqueObjectKind.Decoy, Lifetime: 2.6f )
	{
		AttachVisuals = ( instance, _, _ ) => instance.CreateDecoyVisual()
	};

	[SkipHotload]
	internal static readonly TechniqueDefinition Decoy = new(
		Name: "Leurre illusoire",
		Effect: "Un double avance et absorbe un impact",
		Trigger: "À la commande",
		Cooldown: 4f,
		Execute: CastDecoy );

	private static bool CastDecoy( TechniqueCast cast )
	{
		var forward = cast.FlatForward;
		TechniqueObject.Spawn( cast.Source, cast.Position + forward * 42f + Vector3.Up * 2f, DecoyObject, velocity: forward * 210f );
		return true;
	}
}

public sealed partial class TechniqueObject
{
	internal void CreateDecoyVisual()
	{
		if ( _velocity.LengthSquared > 1f )
			WorldRotation = Rotation.LookAt( _velocity, Vector3.Up );
		var original = Source.Components.Get<PlayerController>()?.Renderer;
		var model = Components.Create<SkinnedModelRenderer>();
		model.Model = original?.Model ?? Model.Load( "models/citizen_human/human.vmdl" );
		if ( original.IsValid() )
			model.BodyGroups = original.BodyGroups;
		else
		{
			model.BodyGroups = 0;
			foreach ( var group in new[] { "Head", "Chest", "Legs", "Hands", "Feet" } )
				model.SetBodyGroup( group, 0 );
		}
		model.Tint = Color.White;
		if ( _velocity.LengthSquared > 1f )
		{
#pragma warning disable CS0618
			model.Set( "move_x", _velocity.Length );
			model.Set( "move_groundspeed", _velocity.Length );
#pragma warning restore CS0618
		}
	}

	private void MoveDecoy()
	{
		if ( _velocity.LengthSquared < 1f )
			return;
		var destination = WorldPosition + _velocity * Time.Delta;
		var height = Vector3.Up * 30f;
		var hit = Scene.Trace.Sphere( 12f, WorldPosition + height, destination + height )
			.IgnoreGameObjectHierarchy( Source ).Run();
		if ( hit.Hit || hit.StartedSolid )
		{
			_velocity = Vector3.Zero;
			return;
		}
		var ground = Scene.Trace.Ray( destination + Vector3.Up * 20f, destination - Vector3.Up * 38f )
			.IgnoreGameObjectHierarchy( Source ).Run();
		if ( !ground.Hit || ground.Normal.z < 0.6f )
			_velocity = Vector3.Zero;
		else
			WorldPosition = ground.EndPosition + Vector3.Up;
	}

	internal static TechniqueObject FindDecoy( Scene scene, GameObject source, Vector3 start, Vector3 end, float width ) =>
		scene.GetAllComponents<TechniqueObject>()
			.Where( decoy => decoy.Kind == TechniqueObjectKind.Decoy && decoy.Source != source &&
				DistanceToSegment( start, end, decoy.WorldPosition + Vector3.Up * 36f ) < 30f + width )
			.OrderBy( decoy => start.DistanceSquared( decoy.WorldPosition ) ).FirstOrDefault();

	internal void Dissolve()
	{
		if ( Source.IsValid() )
			TechniqueField.SpawnMarker( Scene, Source, WorldPosition + Vector3.Up * 12f, WorldPosition + Vector3.Up * 64f, 0.24f );
		GameObject.Destroy();
	}
}
