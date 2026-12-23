namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload]
	internal static readonly MeleeProfile LightningSweepProfile = new( Windup: 0.34f, Reach: 240f / 2.54f, HalfAngle: 75f, Damage: 23 )
	{
		HitsMultipleTargets = true,
		PlayFrontalGesture = true,
		FlashDuration = 0.34f,
		LightningVisualTechnique = TechniqueId.LightningSweep
	};

	[SkipHotload]
	internal static readonly TechniqueDefinition LightningSweep = new(
		"Balayage foudroyant", "Frappe électrique à 150° et 2,4 m de portée", "Après une brève charge du bras", 4f,
		cast =>
		{
			MeleeSwing.StartSwing( cast.Controller, cast.AimFacing, LightningSweepProfile );
			return true;
		} )
	{
		VisualPrefab = "vfx/lightning/spells/lightning-sweep.prefab",
		Audio =
		[
			new( Sound: "audio/techniques/lightning/cast.sound",
				StartOn: TechniqueAudioEvent.Preparation,
				StopOn: TechniqueAudioEvent.Launch | TechniqueAudioEvent.Cancelled | TechniqueAudioEvent.End,
				FollowUntil: TechniqueAudioEvent.Launch,
				FadeOut: 0.06f,
				Volume: 0.6f,
				Pitch: 1.3f ),
			new( Sound: "audio/techniques/lightning/impact.sound",
				StartOn: TechniqueAudioEvent.Launch,
				Volume: 0.8f,
				Pitch: 1.25f ),
			new( Sound: "audio/techniques/lightning/impact.sound",
				StartOn: TechniqueAudioEvent.Impact,
				Volume: 0.9f,
				Pitch: 1f )
		]
	};
}
