namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload]
	internal static readonly MeleeProfile LightningSweepProfile = new( Windup: 0.34f, Reach: 240f / 2.54f, HalfAngle: 75f, Damage: 23 )
	{
		HitsMultipleTargets = true,
		PlayFrontalGesture = true,
		FlashDuration = 0.34f,
		LightningVisualTechnique = TechniqueId.LightningSweep
	};

	[SkipHotload]
	internal static readonly TechniqueDefinition LightningSweep = new(
		"Balayage foudroyant", "Frappe électrique à 150° et 2,4 m de portée", "Après une brève charge du bras", 4f,
		cast =>
		{
			MeleeSwing.StartSwing( cast.Controller, cast.AimFacing, LightningSweepProfile );
			return true;
		} )
	{
		VisualPrefab = "vfx/lightning/spells/lightning-sweep.prefab"
	};
}
