// master_spell_vfx_fire_sprite — Borealis Shared Zero-Permutation Fire Flipbook Shader (Charter §2 Exception)
//
// Role :
//   Fixed zero-permutation premultiplied-alpha flipbook shader (1 Vulkan PSO) shared by
//   DustFire flames (m_spell_fire_flame.vmat), ExplosionCore (m_spell_fire_core.vmat),
//   and Smoke plumes (m_spell_fire_smoke.vmat).
//   - Additive mode (g_flAlphaBlendAmount <= 0.5): returns float4(radiance, 0.0) with HDR
//     white-yellow core -> orange-red rim gradient.
//   - Alpha-blend mode (g_flAlphaBlendAmount > 0.5): returns float4(smokeColor * opacity, opacity)
//     using exponential optical density (matches Shura cascade_fireball_sprite.shader).
//   Zero GrabPass, zero permutations, soft depth intersection fade against scene geometry.
//
// Passes :
//   Forward only (translucent=true, DoNotCastShadows=true, CullMode=NONE,
//   DepthFunc=GREATER_EQUAL Reverse-Z, DepthWriteEnable=false, SrcBlend=ONE, DstBlend=INV_SRC_ALPHA).
//   Zero [Feature], zero StaticCombo, zero [Attribute] / Scene.RenderAttributes.Set.
//
// Vertex attributes read (zero C# allocations in OnUpdate / Draw) :
//   POSITION  : world-space corner position
//   TEXCOORD0 : (u, v, particleAlpha, frameCursor [0..15])
//   TEXCOORD1 : (intensityScale, heatBias [0..1], apparentSizeFraction, viewDepth)
//
// Invariants :
//   - Half-texel clamp inside every 4x4 atlas cell to eliminate inter-frame bleeding.
//   - Protect pow() with max( x, 1e-4 ) to prevent NaN black squares in HDR Bloom.
//   - Interpolate palette endpoints in perceptual sRGB space then convert to linear (matches Shura VfxPaletteTint).
//   - Keep CameraFadeNear and ApparentSizeFade (equivalents of ParticleSpriteRenderer).
//   - Soft depth fade uses sbox/classes/depth.slangh (Reverse-Z), zero GrabPass.
//   - New element or sprite profile = new .vmat, never a StaticCombo.

#include "sbox/pass.slangh"

Mode( Forward );

#define CUSTOM_MATERIAL_INPUTS
#include "sbox/shared.slangh"

struct VertexInput
{
	float3 Position : POSITION < Semantic( PosXyz ); >;
	float4 UvAlphaFrame : TEXCOORD0 < Semantic( LowPrecisionUv ); >;
	float4 ParticleData : TEXCOORD1 < Semantic( LowPrecisionUv1 ); >;
};

struct PixelInput
{
	float4 UvAlphaFrame : TEXCOORD0;
	float4 ParticleData : TEXCOORD1;
	float4 Position : SV_Position;
};

#if ( PROGRAM == VFX_PROGRAM_VS )
[shader( "vertex" )] PixelInput MainVs( VertexInput input )
{
	PixelInput output;
	output.Position = Position3WsToPs( input.Position );
	output.UvAlphaFrame = input.UvAlphaFrame;
	output.ParticleData = input.ParticleData;
	return output;
}
#endif // VS

#if ( PROGRAM == VFX_PROGRAM_PS )
#include "spell_vfx_fire_sprite_ps.slangh"
#endif // PS
