namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload] internal static readonly ElementalZoneProfile LightningWallZone = new( TechniqueId.LightningWall, SpellElement.Lightning, WallSize, 5f, Damage: 16 );

	[SkipHotload]
	internal static readonly TechniqueDefinition LightningWall = new(
		"Mur de foudre", "Réseau d’arcs qui décharge au franchissement", "Sur le sol visé", 8f,
		cast => CastElementalWall( cast, LightningWallZone ) )
	{
		VisualPrefab = "vfx/lightning/spells/lightning-wall.prefab"
	};
}
