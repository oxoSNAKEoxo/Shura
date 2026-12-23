namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload] internal static readonly ElementalZoneProfile LightningWallZone = new( TechniqueId.LightningWall, SpellElement.Lightning, WallSize, 5f, Damage: 16 );

	[SkipHotload]
	internal static readonly TechniqueDefinition LightningWall = new(
		"Mur de foudre", "Réseau d’arcs qui décharge au franchissement", "Sur le sol visé", 8f,
		cast => CastElementalWall( cast, LightningWallZone ) )
	{
		VisualPrefab = "vfx/lightning/spells/lightning-wall.prefab",
		Audio =
		[
			new( Sound: "audio/techniques/lightning/cast.sound",
				StartOn: TechniqueAudioEvent.Launch,
				StopOn: TechniqueAudioEvent.End,
				FadeOut: 0.2f,
				Volume: 0.75f,
				Pitch: 0.85f ),
			new( Sound: "audio/techniques/lightning/impact.sound",
				StartOn: TechniqueAudioEvent.Impact,
				Volume: 0.85f,
				Pitch: 1.15f )
		]
	};
}
