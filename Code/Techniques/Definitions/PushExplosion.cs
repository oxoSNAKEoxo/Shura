namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload]
	private static readonly FieldProfile PushExplosionField = new( Kind: FieldKind.Explosion, Lifetime: 0.4f, Radius: 125f )
	{
		Push = Knockback.Standard,
		Appearance = new( Tint: new Color( 1f, 0.71f, 0.18f ), TriggeredTint: new Color( 1f, 0.8f, 0.43f ) )
	};

	[SkipHotload]
	internal static readonly TechniqueDefinition PushExplosion = new(
		Name: "Explosion de repoussement",
		Effect: "Poussée depuis le centre de la sphère",
		Trigger: "À la commande",
		Cooldown: 2f,
		Execute: CastPushExplosion );

	private static bool CastPushExplosion( TechniqueCast cast )
	{
		var burst = cast.Aim( range: 700f );
		TechniqueField.Spawn( cast.Scene, cast.Source, burst.EndPosition, PushExplosionField );
		return true;
	}
}
