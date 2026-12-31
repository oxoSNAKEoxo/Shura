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
		Name: "Dragon Breath",
		Effect: "A cone of flames dealing repeated damage at close range",
		Trigger: "Breathes fire in the direction of your aim",
		Cooldown: 5f,
		Execute: cast => cast.Actions?.StartDragonBreath( cast ) == true )
	{
		VisualPrefab = "vfx/fire/spells/dragon-breath.prefab",
		Audio =
		[
			new( Sound: "audio/techniques/fireball/cast.sound",
				StartOn: TechniqueAudioEvent.Launch,
				StopOn: TechniqueAudioEvent.End,
				FollowUntil: TechniqueAudioEvent.End,
				Volume: 0.7f,
				Pitch: 1.15f ),
			new( Sound: "audio/techniques/fireball/flight.sound",
				StartOn: TechniqueAudioEvent.Launch,
				StopOn: TechniqueAudioEvent.End,
				FollowUntil: TechniqueAudioEvent.End,
				FadeOut: 0.18f,
				Volume: 0.75f,
				Pitch: 1.08f )
		]
	};
}

public sealed partial class TechniqueActions
{
	internal bool StartDragonBreath( TechniqueCast cast )
	{
		_dragonBreath = DragonBreath.Start( cast );
		UpdateBusy();
		return true;
	}
}
