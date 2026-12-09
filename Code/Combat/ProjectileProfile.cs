namespace Shura;

internal enum ProjectileMuzzle { Eyes, Hand, Chest }

internal sealed record ProjectileLaunch( float ChargeDuration, float Speed, float Range, int Damage, float SlowDuration = 0f );

internal sealed record ProjectileProfile( ProjectileLaunch Launch )
{
	internal float? CollisionRadius { get; init; }
	internal float ImpactLifetime { get; init; } = 0.45f;
	internal ProjectileMuzzle Muzzle { get; init; } = ProjectileMuzzle.Eyes;
	internal float ChestDistance { get; init; } = 48f;
	internal float EyeDrop { get; init; } = 12f;
	internal string HandBone { get; init; } = "hand_R";
	internal float HandClearance { get; init; } = 2f;
	internal float ChargeForwardOffset { get; init; } = 52f;
	internal float ChargeUpOffset { get; init; } = 21f;
	internal bool ChargeAtMuzzle { get; init; }
	internal bool CollidesWithPlayers { get; init; } = true;
	internal bool CollidesWithDecoys { get; init; } = true;
	internal bool Deflectable { get; init; } = true;
	internal bool DispersedByWind { get; init; } = true;
	internal bool UseSurfaceContact { get; init; }
	internal bool TraceSurface { get; init; }
	internal bool? DealsContactDamage { get; init; }
	internal bool DetonateAtRange { get; init; }
	internal float? SlowMultiplier { get; init; }
	internal float DeflectionClearance { get; init; } = 2f;
	internal FieldProfile Explosion { get; init; }
	internal bool UseLaunchDamageForExplosion { get; init; } = true;
	internal ProjectileVisuals Visuals { get; init; }
	internal SimpleProjectileVisuals SimpleVisuals { get; init; } = SimpleProjectileVisuals.Standard;

	internal float TraceRadius => CollisionRadius ?? (Visuals is { } visuals ? visuals.Diameter * 0.5f : 5f);
}
