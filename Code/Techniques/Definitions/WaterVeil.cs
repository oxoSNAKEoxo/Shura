namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload] internal static readonly ElementalDefenseProfile WaterVeilDefense = new( TechniqueId.WaterVeil, SpellElement.Water, 4f, 45, 1f );

	[SkipHotload]
	internal static readonly TechniqueDefinition WaterVeil = new(
		"Voile d’eau", "Pellicule qui absorbe les coups jusqu’à épuisement", "Autour du lanceur", 7f,
		cast => cast.Actions?.StartElementalDefense( WaterVeilDefense ) == true )
	{
		VisualPrefab = "vfx/water/spells/water-veil.prefab"
	};
}
