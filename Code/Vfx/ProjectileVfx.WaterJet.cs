namespace Shura;

internal sealed partial class ProjectileVfx
{
	internal void BeginWaterFlight( Transform pose )
	{
		CreateHead( pose );
		if ( _part?.UsesLayers == true )
		{
			BeginTravelLayers( pose );
			return;
		}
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
			_part?.Apply( drop );
		} );
	}

	internal void ShowWaterImpact( Transform surfacePose )
	{
		_part.PlayBurst<WaterSplashEmitter>( _scene, "vfx/water/emitters/masters/water-splash.prefab",
			surfacePose.WithScale( _part?.VisualScale ?? 1f ), splash =>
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
			_part?.Apply( splash );
		} );
	}
}
