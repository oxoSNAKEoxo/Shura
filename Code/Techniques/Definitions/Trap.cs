namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload]
	private static readonly FieldProfile TrapField = new( Kind: FieldKind.Trap, Lifetime: 8f, Radius: 75f, Height: 75f, Damage: 26 )
	{
		Delay = 0.55f,
		Appearance = new( Tint: new Color( 1f, 0.55f, 0.15f ), TriggeredTint: new Color( 1f, 0.31f, 0.5f ) )
	};

	[SkipHotload]
	internal static readonly TechniqueDefinition Trap = new(
		Name: "Piège",
		Effect: "Dégâts autour du point placé",
		Trigger: "Après armement, si la zone est occupée",
		Cooldown: 5f,
		Execute: CastTrap );

	private static bool CastTrap( TechniqueCast cast )
	{
		if ( !cast.TryGround( range: 650f, out var position ) )
			return false;

		TechniqueField.Spawn( cast.Scene, cast.Source, position, TrapField );
		return true;
	}
}
