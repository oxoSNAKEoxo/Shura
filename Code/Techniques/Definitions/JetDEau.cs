namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload]
	internal static readonly ProjectileVisuals JetDEauVisuals = new(
		DiameterCm: 60f,
		Palette: "vfx/water/water-palette.vfxpal",
		HeadMaterial: "vfx/water/materials/water-projectile.vmat",
		BeginFlight: ( visuals, pose ) => visuals.BeginWaterFlight( pose ),
		Impact: ( visuals, pose, _ ) => visuals.ShowWaterImpact( pose ) );

	[SkipHotload]
	internal static readonly ProjectileProfile JetDEauProjectile = new( Launch: new(
		ChargeDuration: 0.3f,
		Speed: 850f,
		Range: 950f,
		Damage: 20 ) )
	{
		Muzzle = ProjectileMuzzle.Hand,
		ChargeAtMuzzle = true,
		TraceSurface = true,
		UseSurfaceContact = true,
		Visuals = JetDEauVisuals
	};

	[SkipHotload]
	internal static readonly TechniqueDefinition JetDEau = new(
		Name: "Jet d’eau",
		Effect: "Masse d’eau projetée en ligne droite",
		Trigger: "Après préparation",
		Cooldown: 2.5f,
		Projectile: JetDEauProjectile );
}

internal sealed partial class ProjectileVfx
{
	internal void BeginWaterFlight( Transform pose )
	{
		CreateHead( pose );
		_travel = Spawn<WaterDropEmitter>( "vfx/water/emitters/masters/water-drop.prefab", pose, drop =>
		{
			drop.LocalSpace = false;
			drop.Continuous = true;
			drop.BurstCount = 0;
			drop.SpawnRate = 0f;
			drop.SpawnSpacingCm = 21f;
			drop.Lifetime = 0.2f;
			drop.SizeMinCm = new Vector2( 7f, 13f );
			drop.SizeMaxCm = new Vector2( 13f, 25f );
			drop.SpeedRangeCm = new Vector2( 65f, 125f );
			drop.ConeAxis = -Vector3.Forward;
			drop.ConeAngle = 26f;
			drop.OffsetCm = new Vector3( -20f, 0f, 0f );
		} );
	}

	internal void ShowWaterImpact( Transform surfacePose )
	{
		Spawn<WaterSplashEmitter>( "vfx/water/emitters/masters/water-splash.prefab", surfacePose, splash =>
		{
			splash.PlanarSpread = true;
			splash.ConeAngle = 155f;
			splash.LocalSpace = false;
			splash.CameraOffsetCm = 0f;
			splash.GravityCm = 0f;
			splash.Lifetime = 0.55f;
			splash.SpeedRangeCm = new Vector2( 200f, 450f );
			splash.SizeMinCm = new Vector2( 25f, 30f );
			splash.SizeMaxCm = new Vector2( 55f, 63f );
			splash.VelocityVariationCm = Vector3.Zero;
		} );
	}
}
