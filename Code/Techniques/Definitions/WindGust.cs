namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload]
	internal static readonly ObjectProfile WindFront = new( Kind: TechniqueObjectKind.Wind, Lifetime: 0.34f, Radius: 83f )
	{
		Line = ObjectLine.Standard,
		WindFacingDot = -0.15f
	};

	[SkipHotload]
	internal static readonly TechniqueDefinition WindGust = new(
		Name: "Rafale de vent",
		Effect: "Dissipe les petits tirs de face",
		Trigger: "Au passage du front",
		Cooldown: 4f,
		Execute: CastWindGust );

	private static bool CastWindGust( TechniqueCast cast )
	{
		var forward = cast.FlatForward;
		TechniqueObject.Spawn( cast.Source, cast.Position + Vector3.Up * 46f + forward * 35f, WindFront, end: cast.AimFacing.Left, velocity: forward * 650f );
		return true;
	}
}

public sealed partial class TechniqueObject
{
	internal static bool Disperses( Scene scene, Vector3 start, Vector3 end, Vector3 direction ) =>
		scene.GetAllComponents<TechniqueObject>().Any( wave => wave.Kind == TechniqueObjectKind.Wind &&
			Vector3.Dot( direction, wave.End.Cross( Vector3.Up ) ) < wave._profile.WindFacingDot &&
			DistanceToSegment( start, end, wave.WorldPosition ) < wave.Radius );

	private List<Vector3> WindOutline( Vector3 center ) => [center + End * 68f, center - End * 68f];
}
