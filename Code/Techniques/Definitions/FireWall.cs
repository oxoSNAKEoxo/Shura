namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload] internal static readonly ElementalZoneProfile FireWallZone = new( TechniqueId.FireWall, SpellElement.Fire, WallSize, 5f, Damage: 12, RehitSeconds: 0.8f );

	[SkipHotload]
	internal static readonly TechniqueDefinition FireWall = new(
		"Fire Wall", "Curtain of flames that burns anyone crossing", "On targeted ground", 8f,
		cast => CastElementalWall( cast, FireWallZone ) )
	{
		VisualPrefab = "vfx/fire/spells/fire-wall.prefab",
		Audio =
		[
			new( Sound: "audio/techniques/fireball/cast.sound",
				StartOn: TechniqueAudioEvent.Launch,
				Volume: 0.7f,
				Pitch: 0.85f ),
			new( Sound: "audio/techniques/fireball/flight.sound",
				StartOn: TechniqueAudioEvent.Launch,
				StopOn: TechniqueAudioEvent.End,
				FadeOut: 0.25f,
				Volume: 0.65f,
				Pitch: 0.82f ),
			new( Sound: "audio/techniques/fireball/impact.sound",
				StartOn: TechniqueAudioEvent.Impact,
				Volume: 0.65f,
				Pitch: 1.3f )
		]
	};
}
