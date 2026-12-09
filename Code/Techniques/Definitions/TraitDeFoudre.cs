using System;

namespace Shura;

internal static partial class TechniqueDefinitions
{
	[SkipHotload]
	internal static readonly ProjectileVisuals TraitDeFoudreVisuals = new(
		DiameterCm: 25f,
		Palette: "vfx/lightning/lightning-palette.vfxpal",
		HeadMaterial: null,
		BeginFlight: ( visuals, pose ) => visuals.BeginLightningFlight( pose ),
		Impact: ( visuals, pose, _ ) => visuals.ShowLightningImpact( pose ),
		BeginCharge: ( visuals, _ ) => visuals.BeginLightningCharge(),
		UpdateCharge: ( visuals, pose, charge ) => visuals.UpdateChargeArc( pose, charge ),
		UpdateFlight: ( visuals, pose ) => visuals.UpdateLightningFlight( pose ) );

	[SkipHotload]
	internal static readonly ProjectileProfile TraitDeFoudreProjectile = new( Launch: new(
		ChargeDuration: 0.18f,
		Speed: 1500f,
		Range: 1300f,
		Damage: 20 ) )
	{
		Muzzle = ProjectileMuzzle.Hand,
		ChargeAtMuzzle = true,
		TraceSurface = true,
		UseSurfaceContact = true,
		Visuals = TraitDeFoudreVisuals
	};

	[SkipHotload]
	internal static readonly TechniqueDefinition TraitDeFoudre = new(
		Name: "Trait de foudre",
		Effect: "Projectile électrique rapide",
		Trigger: "Après une brève charge",
		Cooldown: 2f,
		Projectile: TraitDeFoudreProjectile );
}

internal sealed partial class ProjectileVfx
{
	internal void BeginLightningFlight( Transform pose )
	{
		var tip = CreateStroke( "Pointe du trait", 2.2f );
		tip.Width = new Curve( new Curve.Frame( 0f, 0.5f ), new Curve.Frame( 0.55f, 2.2f ),
			new Curve.Frame( 1f, 0.25f ) );
		_travel = Spawn<LightningRibbonEmitter>( "vfx/lightning/emitters/masters/slash-ribbon.prefab", pose, ribbon =>
		{
			ribbon.EndpointCm = Vector3.Zero;
			ribbon.WidthCm = 13f;
			ribbon.Lifetime = 0.13f;
			ribbon.SpawnRate = 100f;
			ribbon.Continuous = true;
		} );
	}

	internal void ShowLightningImpact( Transform surfacePose )
	{
		for ( var i = 0; i < 5; i++ )
		{
			var direction = surfacePose.Rotation * Rotation.FromYaw( i * 72f + i % 2 * 11f ).Forward;
			var side = Vector3.Cross( surfacePose.Rotation.Up, direction );
			var start = surfacePose.Position;
			var bend = start + direction * (13f + i) + side * 4f;
			CreateStroke( "Arc de contact", 1.3f ).VectorPoints =
				[start, bend, start + direction * (29f + i * 2f) - side * 5f, start + direction * (45f + i * 3f)];
			CreateStroke( "Branche de contact", 0.55f ).VectorPoints =
				[bend, bend + direction * 9f + side * 8f, bend + direction * 15f + side * 13f];
		}
		Spawn<LightningSparkEmitter>( "vfx/lightning/emitters/masters/spark.prefab", surfacePose, spark => spark.BurstCount = 16 );
		Light( surfacePose, false );
	}

	internal void BeginLightningCharge() => CreateStroke( "Charge électrique", 0.9f );

	internal void UpdateChargeArc( Transform pose, float charge )
	{
		var points = new List<Vector3>( 10 );
		var radius = 12f - charge * 9f;
		for ( var i = 0; i < 10; i++ )
		{
			var angle = 0.7f * i + _age * 10f;
			var jitter = i % 2 == 0 ? 1f : 0.72f;
			points.Add( pose.Position + (pose.Rotation.Left * MathF.Cos( angle ) + pose.Rotation.Up * MathF.Sin( angle )) * (radius * jitter) );
		}
		_strokes[0].VectorPoints = points;
	}

	internal Transform UpdateLightningFlight( Transform pose )
	{
		var radius = _visuals.Diameter * 0.5f;
		var forward = pose.Rotation.Forward;
		var across = pose.Rotation.Left * MathF.Cos( _age * 21f ) + pose.Rotation.Up * MathF.Sin( _age * 21f );
		_strokes[0].VectorPoints = [pose.Position - forward * radius, pose.Position - forward * 2f + across * 2.5f,
			pose.Position + forward * radius];
		var offset = pose.Rotation.Left * (MathF.Sin( _age * 155f ) * 2.1f)
			+ pose.Rotation.Up * (MathF.Sin( _age * 103f ) * 1.4f);
		return pose.WithPosition( pose.Position + offset );
	}
}
