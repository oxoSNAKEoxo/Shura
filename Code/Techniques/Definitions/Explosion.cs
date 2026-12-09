namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload]
	private static readonly FieldProfile ExplosionField = new( Kind: FieldKind.Explosion, Lifetime: 0.4f, Radius: 125f, Damage: 28 )
	{
		Appearance = new( Tint: new Color( 1f, 0.71f, 0.18f ), TriggeredTint: new Color( 1f, 0.31f, 0.5f ) )
	};

	[SkipHotload]
	internal static readonly TechniqueDefinition Explosion = new(
		Name: "Explosion",
		Effect: "28 dégâts dans une sphère",
		Trigger: "À la commande",
		Cooldown: 2f,
		Execute: CastExplosion );

	private static bool CastExplosion( TechniqueCast cast )
	{
		var burst = cast.Aim( range: 700f );
		TechniqueField.Spawn( cast.Scene, cast.Source, burst.EndPosition, ExplosionField );
		return true;
	}
}
