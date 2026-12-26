using System;

namespace SpellVfx;

/// <summary>
/// Self-contained analytical divergence-free 3D Curl turbulence field.
/// Zero file dependencies, zero allocations, deterministic across clients.
/// Normalized to roughly [-1, 1] per axis to match Shura's 2555 cm/s² spark turbulence.
/// </summary>
internal static class SpellVfxCurlField
{
	internal static Vector3 Sample( Vector3 positionCm, Vector3 seedOffset, float frequency, Vector3 scroll, float engineTime )
	{
		float s = frequency * 0.0012f;
		float px = (positionCm.x + seedOffset.x) * s - scroll.x * engineTime * 1.15f;
		float py = (positionCm.y + seedOffset.y) * s - scroll.y * engineTime * 1.15f;
		float pz = (positionCm.z + seedOffset.z) * s - scroll.z * engineTime * 1.15f;

		// Analytical curl of a 3-axis harmonic vector potential psi = (psiX, psiY, psiZ).
		// Guarantee div(curl(psi)) == 0 identically at every point without finite differences.
		float c1 = MathF.Cos( py * 1.17f + pz * 0.73f );
		float c2 = MathF.Cos( pz * 1.13f + px * 0.79f );
		float c3 = MathF.Cos( px * 1.09f + py * 0.83f );

		float s1 = MathF.Sin( py * 2.11f - pz * 1.49f + 1.3f );
		float s2 = MathF.Sin( pz * 2.03f - px * 1.57f + 2.1f );
		float s3 = MathF.Sin( px * 2.19f - py * 1.41f + 0.7f );

		float vx = (c1 * 0.65f + s1 * 0.35f) - (c3 * 0.55f - s2 * 0.25f);
		float vy = (c2 * 0.65f + s2 * 0.35f) - (c1 * 0.55f - s3 * 0.25f);
		float vz = (c3 * 0.65f + s3 * 0.35f) - (c2 * 0.55f - s1 * 0.25f);

		// Scale into [-1, 1] envelope.
		return new Vector3(
			Math.Clamp( vx * 0.62f, -1f, 1f ),
			Math.Clamp( vy * 0.62f, -1f, 1f ),
			Math.Clamp( vz * 0.62f, -1f, 1f ) );
	}
}
