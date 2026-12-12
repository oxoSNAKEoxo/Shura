namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload]
	internal static readonly ObjectProfile PuppetObject = new( Kind: TechniqueObjectKind.Puppet, Lifetime: 8f )
	{
		AttachVisuals = ( instance, _, _ ) => instance.CreatePuppetVisual()
	};

	[SkipHotload]
	internal static readonly TechniqueDefinition Puppet = new(
		Name: "Marionnette de combat",
		Effect: "Frappe depuis la marionnette",
		Trigger: "Poser, puis réactiver",
		Cooldown: 5f,
		Execute: CastPuppet, Recast: TechniqueRecast.Puppet );

	private static bool CastPuppet( TechniqueCast cast ) =>
		cast.Actions?.UsePuppet( cast.Point, range: 620f ) == true;
}

public sealed partial class TechniqueActions
{
	private TechniqueObject _puppet;

	internal bool UsePuppet( Vector3 point, float range )
	{
		if ( _puppet.IsValid() )
		{
			var start = _puppet.WorldPosition + Vector3.Up * 39f;
			var aim = (point - start).Normal;
			var trace = Scene.Trace.Sphere( 14f, start, start + aim * 122f ).IgnoreGameObjectHierarchy( GameObject ).Run();
			trace.GameObject?.Components.GetInAncestorsOrSelf<CombatHealth>()?.TakeDamage( amount: 22, GameObject, start );
			TechniqueField.SpawnMarker( Scene, GameObject, start, trace.EndPosition, 0.3f );
			_puppet.GameObject.Destroy();
			_puppet = null;
			Recast &= ~TechniqueRecast.Puppet;
			return true;
		}
		if ( !GroundAt( point, range, out var position ) )
			return false;
		_puppet = TechniqueObject.Spawn( GameObject, position, TechniqueDefinitions.PuppetObject );
		Recast |= TechniqueRecast.Puppet;
		return true;
	}
}

public sealed partial class TechniqueObject
{
	internal void CreatePuppetVisual()
	{
		AddModel( "models/dev/box.vmdl", Vector3.Up * 25f, new Vector3( 0.48f, 0.38f, 0.9f ), new Color( 0.62f, 0.44f, 0.33f ) );
		AddModel( "models/dev/sphere.vmdl", Vector3.Up * 57f, new Vector3( 0.33f ), new Color( 0.75f, 0.55f, 0.37f ) );
	}
}
