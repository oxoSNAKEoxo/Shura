namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload]
	private static readonly FieldProfile OndeField = new( Kind: FieldKind.Wave, Lifetime: 0.82f, Radius: 290f, Height: 105f, Damage: 24 )
	{
		Period = 0.65f,
		Appearance = new( Tint: new Color( 1f, 0.71f, 0.18f ) )
	};

	[SkipHotload]
	internal static readonly TechniqueDefinition Onde = new(
		Name: "Onde",
		Effect: "Dégâts autour du lanceur",
		Trigger: "Au passage de l’anneau",
		Cooldown: 2f,
		Execute: CastOnde );

	private static bool CastOnde( TechniqueCast cast )
	{
		TechniqueField.Spawn( cast.Scene, cast.Source, cast.Position, OndeField );
		return true;
	}
}
