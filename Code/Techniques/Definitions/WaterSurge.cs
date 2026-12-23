namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload] internal static readonly ElementalZoneProfile WaterSurgeZone = new( TechniqueId.WaterSurge, SpellElement.Water, new Vector3( 48f, 300f, 80f ), 0.85f, Damage: 12 )
	{
		Speed = 315f,
		Push = new Knockback( 370f, 55f )
	};

	[SkipHotload]
	internal static readonly TechniqueDefinition WaterSurge = new(
		"Tidal Surge", "Low wave that advances and knocks targets back", "In front of the caster", 5f,
		cast =>
		{
			var start = cast.Position + cast.FlatForward * 36f;
			var obstacle = cast.Caster.TraceTerrain( cast.Position + Vector3.Up * 12f, start + Vector3.Up * 12f );
			var floor = cast.Caster.TraceTerrain( start + Vector3.Up * 26f, start - Vector3.Up * 34f );
			if ( obstacle.Hit || obstacle.StartedSolid || !floor.Hit || floor.Normal.z < GroundTargeting.Standard.MinimumNormalZ )
				return false;

			ElementalZone.Place( cast.Caster, floor.EndPosition, cast.AimFacing, WaterSurgeZone );
			return true;
		} )
	{
		VisualPrefab = "vfx/water/spells/water-surge.prefab",
		Audio =
		[
			new( Sound: "audio/techniques/water/cast.sound",
				StartOn: TechniqueAudioEvent.Launch,
				StopOn: TechniqueAudioEvent.End,
				FollowUntil: TechniqueAudioEvent.End,
				FadeOut: 0.15f,
				Volume: 0.95f,
				Pitch: 0.8f ),
			new( Sound: "audio/techniques/water/impact.sound",
				StartOn: TechniqueAudioEvent.Impact,
				MaxDuration: 0.9f,
				FadeOut: 0.18f,
				Volume: 0.85f,
				Pitch: 1.15f )
		]
	};
}
