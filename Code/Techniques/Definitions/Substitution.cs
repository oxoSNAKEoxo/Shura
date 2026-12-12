namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload]
	internal static readonly ObjectProfile SubstitutionDecoy = new( Kind: TechniqueObjectKind.Decoy, Lifetime: 1.25f )
	{
		AttachVisuals = ( instance, _, _ ) => instance.CreateDecoyVisual()
	};

	[SkipHotload]
	internal static readonly TechniqueDefinition Substitution = new(
		Name: "Substitution",
		Effect: "Évite un coup et laisse un double",
		Trigger: "Au premier dégât pendant la fenêtre",
		Cooldown: 5f,
		Execute: CastSubstitution );

	private static bool CastSubstitution( TechniqueCast cast ) =>
		cast.Actions?.ArmSubstitution() == true;
}

public sealed partial class TechniqueActions
{
	private TimeUntil _substituteUntil;

	internal bool ArmSubstitution()
	{
		_substituteUntil = 0.65f;
		Report( "Substitution prête", CombatFeedbackKind.Defense );
		return true;
	}

	internal bool TrySubstitute( Vector3 impactOrigin )
	{
		if ( _substituteUntil <= 0f )
			return false;
		var incoming = (impactOrigin - WorldPosition).WithZ( 0f ).Normal;
		if ( incoming.LengthSquared < 0.1f )
			incoming = Rotation.FromYaw( Controller.EyeAngles.yaw ).Forward;
		var side = Vector3.Cross( incoming, Vector3.Up );
		foreach ( var direction in new[] { side, -side, -incoming } )
		{
			var start = WorldPosition + Vector3.Up * 2f;
			var destination = start + direction * 98f;
			var trace = Controller.TraceBody( start, destination );
			if ( trace.Hit || trace.StartedSolid || !CanOccupy( destination ) )
				continue;
			_substituteUntil = 0f;
			TechniqueObject.Spawn( GameObject, WorldPosition, TechniqueDefinitions.SubstitutionDecoy );
			MoveInstantly( destination );
			Report( "Substitution", CombatFeedbackKind.Defense );
			return true;
		}
		return false;
	}
}
