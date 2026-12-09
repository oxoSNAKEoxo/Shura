namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload]
	internal static readonly TechniqueDefinition DeviationDeProjectile = new(
		Name: "Déviation de projectile",
		Effect: "Renvoie un tir dans la direction du regard",
		Trigger: "Au contact pendant la fenêtre",
		Cooldown: 5f,
		Execute: CastDeviationDeProjectile );

	private static bool CastDeviationDeProjectile( TechniqueCast cast ) =>
		cast.Actions?.ArmDeflection() == true;
}

public sealed partial class TechniqueActions
{
	private TimeUntil _deflectUntil;

	internal bool ArmDeflection()
	{
		_deflectUntil = 0.65f;
		Report( "Déviation prête", CombatFeedbackKind.Defense );
		return true;
	}

	internal bool TryDeflect()
	{
		if ( Health.IsKnockedOut || _deflectUntil <= 0f )
			return false;
		_deflectUntil = 0f;
		Report( "Dévié", CombatFeedbackKind.Defense );
		return true;
	}
}
