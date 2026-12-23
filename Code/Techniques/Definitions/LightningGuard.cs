namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload] internal static readonly ElementalDefenseProfile LightningGuardDefense = new( TechniqueId.LightningGuard, SpellElement.Lightning, 2.8f, 50, 1f );

	[SkipHotload]
	internal static readonly TechniqueDefinition LightningGuard = new(
		"Garde d’étincelles", "Bloque le premier coup frontal et libère une décharge d’arcs", "Au premier coup reçu de face", 5f,
		cast => cast.Actions?.StartElementalDefense( LightningGuardDefense ) == true )
	{
		VisualPrefab = "vfx/lightning/spells/lightning-guard.prefab",
		Audio =
		[
			new( Sound: "audio/techniques/lightning/cast.sound",
				StartOn: TechniqueAudioEvent.Launch,
				StopOn: TechniqueAudioEvent.Impact | TechniqueAudioEvent.End,
				FollowUntil: TechniqueAudioEvent.End,
				FadeOut: 0.12f,
				Volume: 0.65f,
				Pitch: 1.1f ),
			new( Sound: "audio/techniques/lightning/impact.sound",
				StartOn: TechniqueAudioEvent.Impact,
				Volume: 0.95f,
				Pitch: 1.05f )
		]
	};
}
