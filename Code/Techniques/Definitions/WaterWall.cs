namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload] internal static readonly ElementalZoneProfile WaterWallZone = new( TechniqueId.WaterWall, SpellElement.Water, WallSize, 5f, RehitSeconds: 0.6f )
	{
		Status = new( CombatStatus.Slow, 1.15f ) { Multiplier = 0.48f }
	};

	[SkipHotload]
	internal static readonly TechniqueDefinition WaterWall = new(
		"Water Wall", "Falling sheet of water that slows on crossing", "On targeted ground", 8f,
		cast => CastElementalWall( cast, WaterWallZone ) )
	{
		VisualPrefab = "vfx/water/spells/water-wall.prefab",
		Audio =
		[
			new( Sound: "audio/techniques/water/cast.sound",
				StartOn: TechniqueAudioEvent.Launch,
				StopOn: TechniqueAudioEvent.End,
				FadeOut: 0.25f,
				Volume: 0.8f,
				Pitch: 0.78f ),
			new( Sound: "audio/techniques/water/impact.sound",
				StartOn: TechniqueAudioEvent.Impact,
				MaxDuration: 0.8f,
				FadeOut: 0.18f,
				Volume: 0.75f,
				Pitch: 1.2f )
		]
	};
}
