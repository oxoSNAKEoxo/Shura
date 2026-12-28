// master_spell_vfx_spark — Borealis Fixed Zero-Permutation Additive Spark Shader (Charter §2 Exception)
//
// Role :
//   Fixed zero-permutation additive shader (1 Vulkan PSO) reproducing ImpactSpark
//   (dual scrolling noise + dissolve + core-to-rim linear HDR gradient + soft HDR knee)
//   from a SINGLE 512x512 BC7 grayscale-packed texture.
//
// Texture layout (t_spell_spark_packed_rgba.png, BC7, SrgbRead=false) :
//   R : cloud_blur (duplicated from G to minimize independent RGB channels in BC7)
//   G : cloud_blur (tileable noise -> WRAP sampler)
//   B : cloud_dissolve (tileable dissolve noise -> WRAP sampler)
//   A : spark_mask (critical silhouette in separate BC7 alpha plane -> CLAMP sampler)
//
// Passes :
//   Forward only (translucent=true, DoNotCastShadows=true, CullMode=NONE,
//   DepthFunc=GREATER_EQUAL Reverse-Z, DepthWriteEnable=false, SrcBlend=ONE, DstBlend=INV_SRC_ALPHA).
//   Zero [Feature], zero StaticCombo, zero [Attribute] / Scene.RenderAttributes.Set, zero GrabPass.
//
// Vertex attributes read (zero C# allocations in OnUpdate / Draw) :
//   POSITION  : world-space corner position
//   TEXCOORD0 : (u, v, particleAlpha, noiseSeed)
//   TEXCOORD1 : (lifetimeFade, particleAge, apparentSizeFraction, viewDepth)
//
// Invariants :
//   - Keep two distinct samplers (CLAMP on .a, WRAP on .g / .b).
//   - Protect pow() with max( x, 1e-4 ) to prevent NaN black squares in HDR Bloom.
//   - Interpolate palette endpoints in perceptual sRGB space then convert to linear (matches Shura VfxPaletteTint).
//   - Keep CameraFadeNear and ApparentSizeFade (equivalents of ParticleSpriteRenderer).
//   - New element = new .vmat, never a StaticCombo.

#include "sbox/pass.slangh"

Mode( Forward );

#define CUSTOM_MATERIAL_INPUTS
#include "sbox/shared.slangh"

struct VertexInput
{
	float3 Position : POSITION < Semantic( PosXyz ); >;
	float4 UvAndSeed : TEXCOORD0 < Semantic( LowPrecisionUv ); >;
	float4 ParticleData : TEXCOORD1 < Semantic( LowPrecisionUv1 ); >;
};

struct PixelInput
{
	float4 UvAndSeed : TEXCOORD0;
	float4 ParticleData : TEXCOORD1;
	float4 Position : SV_Position;
};

#if ( PROGRAM == VFX_PROGRAM_VS )
[shader( "vertex" )] PixelInput MainVs( VertexInput input )
{
	PixelInput output;
	output.Position = Position3WsToPs( input.Position );
	output.UvAndSeed = input.UvAndSeed;
	output.ParticleData = input.ParticleData;
	return output;
}
#endif // VS

#if ( PROGRAM == VFX_PROGRAM_PS )
#include "spell_vfx_spark_ps.slangh"
#endif // PS
