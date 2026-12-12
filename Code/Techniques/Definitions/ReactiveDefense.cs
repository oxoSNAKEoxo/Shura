using System;

namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload]
	internal static readonly ObjectProfile ShieldPlate = new( Kind: TechniqueObjectKind.Plate, Lifetime: 0.42f )
	{
		AttachVisuals = ( instance, _, _ ) => instance.CreatePlateVisual()
	};

	[SkipHotload]
	internal static readonly TechniqueDefinition ReactiveDefense = new(
		Name: "Défense réactive",
		Effect: "Réduit le prochain coup et affiche une plaque",
		Trigger: "À l’impact pendant la fenêtre",
		Cooldown: 5f,
		Execute: CastReactiveDefense );

	private static bool CastReactiveDefense( TechniqueCast cast ) =>
		cast.Actions?.ArmReactiveDefense() == true;
}

public sealed partial class TechniqueActions
{
	private TimeUntil _reactiveUntil;

	internal bool ArmReactiveDefense()
	{
		_reactiveUntil = 1.2f;
		Report( "Défense armée", CombatFeedbackKind.Defense );
		return true;
	}

	internal int ReduceReactiveDamage( int amount, Vector3 origin )
	{
		if ( _reactiveUntil <= 0f )
			return amount;
		_reactiveUntil = 0f;
		var direction = (origin - WorldPosition).WithZ( 0f ).Normal;
		if ( direction.LengthSquared <= 0.1f )
			direction = Rotation.FromYaw( Controller.EyeAngles.yaw ).Forward;
		TechniqueObject.Spawn( GameObject, WorldPosition + Vector3.Up * 44f + direction * 25f, TechniqueDefinitions.ShieldPlate, end: direction );
		Report( "Défense réactive", CombatFeedbackKind.Defense );
		return Math.Max( 1, (int)MathF.Ceiling( amount * 0.5f ) );
	}
}

public sealed partial class TechniqueObject
{
	internal void CreatePlateVisual()
	{
		GameObject.WorldRotation = Rotation.LookAt( End, Vector3.Up );
		AddModel( "models/dev/box.vmdl", Vector3.Zero, new Vector3( 0.11f, 0.92f, 1.02f ), new Color( 1f, 0.73f, 0.34f ) );
	}
}
