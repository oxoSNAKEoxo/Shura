namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload]
	internal static readonly ObjectProfile GroundBindFront = new( Kind: TechniqueObjectKind.GroundBind, Lifetime: 0.75f, Radius: 22f )
	{
		Line = new( Tint: new Color( 0.6f, 0.28f, 0.88f ) ),
		ContactHeight = 18f,
		ContactPadding = 3f,
		StatusDuration = 1.1f
	};

	[SkipHotload]
	internal static readonly TechniqueDefinition EntraveAuSol = new(
		Name: "Entrave au sol",
		Effect: "Immobilise le premier joueur au sol",
		Trigger: "Au contact du trait",
		Cooldown: 4f,
		Execute: CastEntraveAuSol );

	private static bool CastEntraveAuSol( TechniqueCast cast )
	{
		var forward = cast.FlatForward;
		TechniqueObject.Spawn( cast.Source, cast.Position + forward * 24f + Vector3.Up * 6f, GroundBindFront, end: forward, velocity: forward * 520f );
		return true;
	}
}

public sealed partial class TechniqueObject
{
	private void TickGroundBind()
	{
		var player = Targets( Radius, _profile.ContactHeight ).FirstOrDefault( candidate =>
			candidate.GameObject != Source && candidate.WorldPosition.z < WorldPosition.z + _profile.ContactHeight + _profile.ContactPadding );
		if ( !player.IsValid() )
			return;
		player.Components.Get<CombatStatusEffects>().Grant( CombatStatus.Root, _profile.StatusDuration );
		GameObject.Destroy();
	}

	private List<Vector3> GroundBindOutline( Vector3 center ) => [center - End * 38f, center + End * 16f];
}
