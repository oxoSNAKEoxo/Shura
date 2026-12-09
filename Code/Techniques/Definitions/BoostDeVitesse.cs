namespace Shura;

internal static partial class TechniqueDefinitions
{
	internal const float SpeedMultiplier = 1.3f;

	[SkipHotload]
	private static readonly StatusApplication BoostDeVitesseStatus = new( Status: CombatStatus.Speed, Duration: 2.8f ) { Multiplier = SpeedMultiplier };

	[SkipHotload]
	internal static readonly TechniqueDefinition BoostDeVitesse = new(
		Name: "Boost de vitesse",
		Effect: "Course accélérée pendant 2,8 s",
		Trigger: "À la commande",
		Cooldown: 4f,
		Execute: CastBoostDeVitesse );

	private static bool CastBoostDeVitesse( TechniqueCast cast ) =>
		cast.Grant( BoostDeVitesseStatus );
}
