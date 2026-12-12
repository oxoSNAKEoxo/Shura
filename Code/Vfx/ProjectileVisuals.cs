using System;

namespace Shura;

internal sealed record ProjectileVisuals(
	TechniqueId Technique,
	float DiameterCm,
	string Palette,
	string HeadMaterial,
	Action<ProjectileVfx, Transform> BeginFlight,
	Action<ProjectileVfx, Transform, float> Impact,
	Action<ProjectileVfx, Transform> BeginCharge = null,
	Action<ProjectileVfx, Transform, float> UpdateCharge = null,
	Func<ProjectileVfx, Transform, Transform> UpdateFlight = null,
	bool UseProjectileImpactPose = false )
{
	internal float Diameter => DiameterCm * (1f / 2.54f);
	internal float ImpactStrokeFade { get; init; } = 0.26f;
}

internal sealed record SimpleProjectileVisuals( string Model, float TrailDuration, Color ChargeTint, Color FlightTint )
{
	[SkipHotload]
	internal static readonly SimpleProjectileVisuals Standard = new(
		"models/dev/sphere.vmdl", 0.16f, new Color( 1f, 0.62f, 0.12f ), new Color( 0.16f, 0.9f, 1f ) );

	internal float ChargeScale { get; init; } = 0.28f;
	internal float ImpactScale { get; init; } = 0.45f;
	internal float TrailPointDistance { get; init; } = 5f;
	internal int TrailMaxPoints { get; init; } = 32;
	internal float TrailWidth { get; init; } = 7f;
	internal bool OverrideSlowTint { get; init; }
	internal Color SlowTint { get; init; } = new( 0.72f, 0.4f, 1f );
	internal Color ReflectedTint { get; init; } = new( 0.57f, 1f, 0.36f );
	internal Color PlayerImpactTint { get; init; } = new( 1f, 0.12f, 0.36f );
	internal Color ParriedTint { get; init; } = new( 0.4f, 0.9f, 1f );
	internal Color WorldImpactTint { get; init; } = new( 1f, 0.9f, 0.6f );
}
