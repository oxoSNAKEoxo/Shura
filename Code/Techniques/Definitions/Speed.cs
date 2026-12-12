namespace Shura;

internal static partial class TechniqueDefinitions
{
	private const float SpeedMultiplier = 1.3f;

	[SkipHotload]
	private static readonly StatusApplication SpeedStatus = new( Status: CombatStatus.Speed, Duration: 2.8f ) { Multiplier = SpeedMultiplier, Feedback = "Vitesse +" };

	/// <summary>Le profil règle l’accélération, sa durée et le libellé affiché par <see cref="CombatFeedback"/>.</summary>
	[SkipHotload]
	internal static readonly TechniqueDefinition Speed = new(
		Name: "Boost de vitesse",
		Effect: "Course accélérée pendant 2,8 s",
		Trigger: "À la commande",
		Cooldown: 4f,
		Execute: CastSpeed );

	private static bool CastSpeed( TechniqueCast cast ) =>
		cast.Grant( SpeedStatus );
}
