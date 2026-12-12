namespace Shura;

internal static partial class TechniqueDefinitions
{
	/// <summary>La fenêtre et ses messages sont dans les méthodes de déviation de ce fichier. Le projectile réfléchi garde son propre profil visuel.</summary>
	[SkipHotload]
	internal static readonly TechniqueDefinition Deflect = new(
		Name: "Déviation de projectile",
		Effect: "Renvoie un tir dans la direction du regard",
		Trigger: "Au contact pendant la fenêtre",
		Cooldown: 5f,
		Execute: CastDeflect );

	private static bool CastDeflect( TechniqueCast cast ) =>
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
