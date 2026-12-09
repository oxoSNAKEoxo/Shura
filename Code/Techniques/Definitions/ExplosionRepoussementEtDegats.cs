namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload]
	private static readonly FieldProfile ExplosionRepoussementEtDegatsField = new( Kind: FieldKind.Explosion, Lifetime: 0.4f, Radius: 125f, Damage: 28 )
	{
		Push = Knockback.Standard,
		Appearance = new( Tint: new Color( 1f, 0.71f, 0.18f ), TriggeredTint: new Color( 1f, 0.31f, 0.5f ) )
	};

	[SkipHotload]
	internal static readonly TechniqueDefinition ExplosionRepoussementEtDegats = new(
		Name: "Explosion de repoussement et dégâts",
		Effect: "Poussée et 28 dégâts dans la sphère",
		Trigger: "À la commande",
		Cooldown: 2f,
		Execute: CastExplosionRepoussementEtDegats );

	private static bool CastExplosionRepoussementEtDegats( TechniqueCast cast )
	{
		var burst = cast.Aim( range: 700f );
		TechniqueField.Spawn( cast.Scene, cast.Source, burst.EndPosition, ExplosionRepoussementEtDegatsField );
		return true;
	}
}
