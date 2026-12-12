namespace Shura;

internal static partial class TechniqueDefinitions
{
	internal const float DragonBreathRange = 245f;
	internal const float DragonBreathHalfAngle = 19f;
	internal const float DragonBreathDuration = 1.15f;
	internal const float DragonBreathFrontTravelSeconds = 0.32f;
	internal const int DragonBreathPulseDamage = 7;
	internal const float DragonBreathPulseInterval = 0.2f;
	internal const float DragonBreathFlameRate = 56f;

	[SkipHotload]
	internal static readonly TechniqueDefinition DragonBreath = new(
		Name: "Souffle du dragon",
		Effect: "Un cône de flammes inflige des dégâts répétés à courte portée",
		Trigger: "Crache du feu dans la direction du regard",
		Cooldown: 5f,
		Execute: cast => cast.Actions?.StartDragonBreath( cast ) == true )
	{
		VisualPrefab = "vfx/fire/spells/dragon-breath.prefab"
	};
}

public sealed partial class TechniqueActions
{
	internal bool StartDragonBreath( TechniqueCast cast )
	{
		_dragonBreath = DragonBreath.Start( cast );
		return true;
	}
}
