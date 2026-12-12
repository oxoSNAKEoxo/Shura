namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload] internal static readonly ElementalZoneProfile WaterWallZone = new( TechniqueId.WaterWall, SpellElement.Water, WallSize, 5f, RehitSeconds: 0.6f )
	{
		Status = new( CombatStatus.Slow, 1.15f ) { Multiplier = 0.48f }
	};

	[SkipHotload]
	internal static readonly TechniqueDefinition WaterWall = new(
		"Mur d’eau", "Nappe descendante qui ralentit à la traversée", "Sur le sol visé", 8f,
		cast => CastElementalWall( cast, WaterWallZone ) )
	{
		VisualPrefab = "vfx/water/spells/water-wall.prefab"
	};
}
