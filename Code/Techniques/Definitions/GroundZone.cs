namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload]
	private static readonly FieldProfile GroundZoneField = new( Kind: FieldKind.Delayed, Lifetime: 1.1f, Radius: 130f, Height: 98f, Damage: 30 )
	{
		Delay = 0.65f,
		Appearance = new( Tint: new Color( 1f, 0.71f, 0.18f ), TriggeredTint: new Color( 1f, 0.31f, 0.5f ) )
	};

	[SkipHotload]
	internal static readonly TechniqueDefinition GroundZone = new(
		Name: "Zone posée",
		Effect: "Dégâts dans un cylindre au sol",
		Trigger: "0,65 s après le placement",
		Cooldown: 2f,
		Execute: CastGroundZone );

	private static bool CastGroundZone( TechniqueCast cast )
	{
		if ( !cast.TryGround( range: 720f, out var position ) )
			return false;

		TechniqueField.Spawn( cast.Scene, cast.Source, position, GroundZoneField );
		return true;
	}
}
