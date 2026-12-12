namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload] internal static readonly ElementalZoneProfile FireWallZone = new( TechniqueId.FireWall, SpellElement.Fire, WallSize, 5f, Damage: 12, RehitSeconds: 0.8f );

	[SkipHotload]
	internal static readonly TechniqueDefinition FireWall = new(
		"Mur de feu", "Rideau de flammes qui brûle au passage", "Sur le sol visé", 8f,
		cast => CastElementalWall( cast, FireWallZone ) )
	{
		VisualPrefab = "vfx/fire/spells/fire-wall.prefab"
	};
}
