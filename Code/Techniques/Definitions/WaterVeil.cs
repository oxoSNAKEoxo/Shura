namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload] internal static readonly ElementalDefenseProfile WaterVeilDefense = new( TechniqueId.WaterVeil, SpellElement.Water, 4f, 45, 1f );

	[SkipHotload]
	internal static readonly TechniqueDefinition WaterVeil = new(
		"Voile d’eau", "Pellicule qui absorbe les coups jusqu’à épuisement", "Autour du lanceur", 7f,
		cast => cast.Actions?.StartElementalDefense( WaterVeilDefense ) == true )
	{
		VisualPrefab = "vfx/water/spells/water-veil.prefab",
		Audio =
		[
			new( Sound: "audio/techniques/water/cast.sound",
				StartOn: TechniqueAudioEvent.Launch,
				StopOn: TechniqueAudioEvent.End,
				FollowUntil: TechniqueAudioEvent.End,
				FadeOut: 0.15f,
				Volume: 0.7f,
				Pitch: 0.95f ),
			new( Sound: "audio/techniques/water/impact.sound",
				StartOn: TechniqueAudioEvent.Impact,
				MaxDuration: 0.75f,
				FadeOut: 0.15f,
				Volume: 0.75f,
				Pitch: 1.25f ),
			new( Sound: "audio/techniques/water/impact.sound",
				StartOn: TechniqueAudioEvent.End,
				MaxDuration: 1.0f,
				FadeOut: 0.2f,
				Volume: 0.8f,
				Pitch: 0.9f )
		]
	};
}
