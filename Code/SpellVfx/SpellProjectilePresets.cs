using Sandbox;

namespace SpellVfx;

public readonly struct SpellProjectilePreset
{
	public readonly float SpeedUnits;
	public readonly float LifetimeSeconds;
	public readonly Vector3 StartScale;
	public readonly Vector3 EndScale;
	public readonly int SparkBurstOnCast;
	public readonly int SparkBurstOnImpact;
	public readonly float TrailSparkInterval;
	public readonly Color HeavyImpactLightColor;
	public readonly float HeavyImpactLightRadius;
	public readonly float HeavyImpactLightIntensity;
	public readonly float HeavyImpactLightDuration;
	public readonly int HeavyImpactDebrisCount;
	public readonly Vector3 HeavyImpactDecalSize;
	public readonly Color HeavyImpactDecalColor;

	public SpellProjectilePreset(
		float speedUnits,
		float lifetimeSeconds,
		Vector3 startScale,
		Vector3 endScale,
		int sparkBurstOnCast,
		int sparkBurstOnImpact,
		float trailSparkInterval,
		Color heavyImpactLightColor,
		float heavyImpactLightRadius,
		float heavyImpactLightIntensity,
		float heavyImpactLightDuration,
		int heavyImpactDebrisCount,
		Vector3 heavyImpactDecalSize,
		Color heavyImpactDecalColor )
	{
		SpeedUnits = speedUnits;
		LifetimeSeconds = lifetimeSeconds;
		StartScale = startScale;
		EndScale = endScale;
		SparkBurstOnCast = sparkBurstOnCast;
		SparkBurstOnImpact = sparkBurstOnImpact;
		TrailSparkInterval = trailSparkInterval;
		HeavyImpactLightColor = heavyImpactLightColor;
		HeavyImpactLightRadius = heavyImpactLightRadius;
		HeavyImpactLightIntensity = heavyImpactLightIntensity;
		HeavyImpactLightDuration = heavyImpactLightDuration;
		HeavyImpactDebrisCount = heavyImpactDebrisCount;
		HeavyImpactDecalSize = heavyImpactDecalSize;
		HeavyImpactDecalColor = heavyImpactDecalColor;
	}
}

public static class SpellProjectilePresets
{
	private static readonly SpellProjectilePreset[] Presets =
	{
		// Arcane (Mana brut): crisp silver-grey dart, dry impact, no elemental status.
		new(
			speedUnits: 1100f,
			lifetimeSeconds: 0.55f,
			startScale: new Vector3( 1.35f, 0.45f, 0.45f ),
			endScale: new Vector3( 1.55f, 0.30f, 0.30f ),
			sparkBurstOnCast: 5,
			sparkBurstOnImpact: 4,
			trailSparkInterval: 0.08f,
			heavyImpactLightColor: new Color( 0.85f, 0.90f, 1.0f ),
			heavyImpactLightRadius: 160f,
			heavyImpactLightIntensity: 2.2f,
			heavyImpactLightDuration: 0.25f,
			heavyImpactDebrisCount: 6,
			heavyImpactDecalSize: new Vector3( 42f, 42f, 24f ),
			heavyImpactDecalColor: new Color( 0.72f, 0.76f, 0.82f, 0.9f )
		),
		// Fire: ember bolt with warm orange-white HDR edge & soot decal on heavy impact.
		new(
			speedUnits: 850f,
			lifetimeSeconds: 0.70f,
			startScale: new Vector3( 1.15f, 0.72f, 0.72f ),
			endScale: new Vector3( 1.25f, 0.52f, 0.52f ),
			sparkBurstOnCast: 7,
			sparkBurstOnImpact: 6,
			trailSparkInterval: 0.06f,
			heavyImpactLightColor: new Color( 1.0f, 0.30f, 0.05f ),
			heavyImpactLightRadius: 210f,
			heavyImpactLightIntensity: 3.4f,
			heavyImpactLightDuration: 0.40f,
			heavyImpactDebrisCount: 8,
			heavyImpactDecalSize: new Vector3( 52f, 52f, 24f ),
			heavyImpactDecalColor: new Color( 0.12f, 0.08f, 0.06f, 0.95f )
		),
		// Water: dense pressurized jet/droplet, zero refraction, matte foam edge & wet dark decal.
		new(
			speedUnits: 920f,
			lifetimeSeconds: 0.65f,
			startScale: new Vector3( 1.30f, 0.62f, 0.62f ),
			endScale: new Vector3( 1.45f, 0.46f, 0.46f ),
			sparkBurstOnCast: 4,
			sparkBurstOnImpact: 3,
			trailSparkInterval: 0.09f,
			heavyImpactLightColor: new Color( 0.55f, 0.72f, 0.85f ),
			heavyImpactLightRadius: 150f,
			heavyImpactLightIntensity: 1.4f,
			heavyImpactLightDuration: 0.25f,
			heavyImpactDebrisCount: 5,
			heavyImpactDecalSize: new Vector3( 58f, 58f, 24f ),
			heavyImpactDecalColor: new Color( 0.08f, 0.14f, 0.20f, 0.90f )
		),
		// Lightning: ultra-fast sharp lance with very brief HDR spark burst.
		new(
			speedUnits: 1600f,
			lifetimeSeconds: 0.35f,
			startScale: new Vector3( 1.80f, 0.34f, 0.34f ),
			endScale: new Vector3( 2.10f, 0.22f, 0.22f ),
			sparkBurstOnCast: 8,
			sparkBurstOnImpact: 6,
			trailSparkInterval: 0.05f,
			heavyImpactLightColor: new Color( 0.88f, 0.95f, 1.0f ),
			heavyImpactLightRadius: 200f,
			heavyImpactLightIntensity: 4.0f,
			heavyImpactLightDuration: 0.18f,
			heavyImpactDebrisCount: 7,
			heavyImpactDecalSize: new Vector3( 44f, 44f, 24f ),
			heavyImpactDecalColor: new Color( 0.10f, 0.10f, 0.12f, 0.95f )
		),
		// Corruption: viscous dark bolt driven by CorruptionLevel veins.
		new(
			speedUnits: 620f,
			lifetimeSeconds: 0.85f,
			startScale: new Vector3( 1.05f, 0.85f, 0.85f ),
			endScale: new Vector3( 1.20f, 0.60f, 0.60f ),
			sparkBurstOnCast: 4,
			sparkBurstOnImpact: 4,
			trailSparkInterval: 0.11f,
			heavyImpactLightColor: new Color( 0.70f, 0.18f, 0.88f ),
			heavyImpactLightRadius: 175f,
			heavyImpactLightIntensity: 2.0f,
			heavyImpactLightDuration: 0.45f,
			heavyImpactDebrisCount: 6,
			heavyImpactDecalSize: new Vector3( 54f, 54f, 24f ),
			heavyImpactDecalColor: new Color( 0.14f, 0.06f, 0.18f, 0.95f )
		)
	};

	public static SpellProjectilePreset Get( SpellElementId element )
	{
		int index = (int)element;
		if ( (uint)index >= (uint)Presets.Length )
			return Presets[0];

		return Presets[index];
	}
}
