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

BoolAttribute( translucent, true );
BoolAttribute( DoNotCastShadows, true );
RenderState( CullMode, NONE );
RenderState( DepthEnable, true );
RenderState( DepthFunc, GREATER_EQUAL );
RenderState( DepthWriteEnable, false );
RenderState( BlendEnable, true );
RenderState( SrcBlend, ONE );
RenderState( DstBlend, INV_SRC_ALPHA );

CreateInputTexture2D( TextureSparkPacked, Linear, 8, "", "_packed", "Textures,10/10", Default( 1 ) );
Texture2D g_tSparkPacked < Channel( RGBA, Box( TextureSparkPacked ), Linear ); OutputFormat( BC7 ); SrgbRead( false ); >;

// Two distinct samplers on the SAME packed texture:
// - CLAMP keeps spark_mask (.a) crisp with zero edge wrapping.
// - WRAP scrolls cloud_blur (.g) and cloud_dissolve (.b) seamlessly.
SamplerState g_sSparkClamp < Filter( BILINEAR ); AddressU( CLAMP ); AddressV( CLAMP ); >;
SamplerState g_sSparkWrap < Filter( BILINEAR ); AddressU( WRAP ); AddressV( WRAP ); >;

float g_flDistortion < Default( 0.0 ); Range( 0, 1 ); UiGroup( "Spark,10/10" ); >;
float g_flScroll < Default( 1.920214 ); Range( 0, 8 ); UiGroup( "Spark,10/20" ); >;
float g_flOpacityGain < Default( 1.0 ); Range( 0, 200 ); UiGroup( "Spark,10/30" ); >;
float g_flEmissionIntensity < Default( 152.6 ); Range( 0, 1000 ); UiGroup( "Spark,10/40" ); >;
float g_flEmissionMaskPower < Default( 0.55 ); Range( 0.25, 2.0 ); UiGroup( "Spark,10/50" ); >;
float g_flHdrKnee < Default( 1.0 ); Range( 0.1, 8.0 ); UiGroup( "Spark,10/60" ); >;
float g_flHdrShoulder < Default( 5.0 ); Range( 0.1, 16.0 ); UiGroup( "Spark,10/70" ); >;

float3 g_vLowColor < Default3( 1.0, 0.0445, 0.0 ); UiType( Color ); UiGroup( "Palette,20/10" ); >;
float3 g_vCoreColor < Default3( 1.0, 0.905, 0.506 ); UiType( Color ); UiGroup( "Palette,20/20" ); >;
float g_flCoreStart < Default( 0.35 ); Range( 0, 1 ); UiGroup( "Palette,20/30" ); >;
float g_flCoreEnd < Default( 0.998744 ); Range( 0, 1 ); UiGroup( "Palette,20/40" ); >;

// Camera guardrails matching ParticleSpriteRenderer (Charter §1)
float g_flCameraFadeNear < Default( 20.0 ); Range( 0, 256 ); UiGroup( "Camera Fade,30/10" ); >;
float g_flApparentSizeFadeMin < Default( 0.45 ); Range( 0.01, 2.0 ); UiGroup( "Camera Fade,30/20" ); >;
float g_flApparentSizeFadeMax < Default( 0.75 ); Range( 0.02, 4.0 ); UiGroup( "Camera Fade,30/30" ); >;

float SparkSpriteCoreSignal( float2 uv )
{
	float2 offset = uv * 2.0 - 1.0;
	return saturate( 1.0 - dot( offset, offset ) );
}

float SparkPaletteBlend( float signal, float startVal, float endVal )
{
	return saturate( ( signal - startVal ) / max( 1e-6, endVal - startVal ) );
}

float SparkFilteredCoreSignal( float2 uv, float startVal, float endVal )
{
	// Average spatial blend over the pixel footprint so subpixel streaks keep smooth color transitions.
	float2 dx = ddx( uv ) * 0.25;
	float2 dy = ddy( uv ) * 0.25;
	float blend = SparkPaletteBlend( SparkSpriteCoreSignal( uv - dx - dy ), startVal, endVal )
		+ SparkPaletteBlend( SparkSpriteCoreSignal( uv + dx - dy ), startVal, endVal )
		+ SparkPaletteBlend( SparkSpriteCoreSignal( uv - dx + dy ), startVal, endVal )
		+ SparkPaletteBlend( SparkSpriteCoreSignal( uv + dx + dy ), startVal, endVal );
	return lerp( startVal, endVal, blend * 0.25 );
}

float SparkVisibleIntensity( float energy, float knee, float shoulder )
{
	float excess = max( 0.0, energy - knee );
	return clamp( energy, 0.0, knee ) + shoulder * excess / ( shoulder + excess );
}

[shader( "pixel" )] float4 MainPs( PixelInput input ) : SV_Target0
{
	float2 uv = input.UvAndSeed.xy;
	float particleAlpha = input.UvAndSeed.z;
	float noiseSeed = input.UvAndSeed.w;

	float lifetimeFade = saturate( input.ParticleData.x );
	float particleAge = input.ParticleData.y;
	float apparentFraction = input.ParticleData.z;
	float viewDepth = input.ParticleData.w;

	// Per-particle UV seed offset so simultaneous sparks never show identical scrolling/dissolve noise.
	float2 seedOffset = float2( noiseSeed * 1.73, noiseSeed * 2.91 );
	float2 noiseUv = uv * 2.0 + seedOffset + ( g_flTime * 0.35 + particleAge ) * g_flScroll;
	float blurNoise = g_tSparkPacked.Sample( g_sSparkWrap, noiseUv ).g;
	float dissolveNoise = g_tSparkPacked.Sample( g_sSparkWrap, uv + seedOffset.yx ).b;

	// spark_mask stored in Alpha plane (BC7/BC3 separate plane) sampled with CLAMP for razor-sharp borders.
	float2 maskUv = uv + blurNoise * g_flDistortion;
	float mask = g_tSparkPacked.Sample( g_sSparkClamp, maskUv ).a;

	float opacity = mask * g_flOpacityGain * particleAlpha * particleAlpha * ( 1.0 + blurNoise );
	opacity *= ( 1.0 + dissolveNoise );

	// CameraFadeNear & ApparentSizeFade guardrails (replaces ParticleSpriteRenderer built-ins).
	float cameraFade = g_flCameraFadeNear > 0.001
		? smoothstep( g_flCameraFadeNear * 0.25, g_flCameraFadeNear, viewDepth )
		: 1.0;
	float apparentFade = 1.0 - smoothstep(
		g_flApparentSizeFadeMin,
		max( g_flApparentSizeFadeMax, g_flApparentSizeFadeMin + 0.001 ),
		apparentFraction );

	float coverage = saturate( opacity ) * lifetimeFade * cameraFade * apparentFade;

	// Protect pow() against 0 / negative values to prevent NaN black squares in HDR Bloom.
	float emission = pow( max( mask, 1e-4 ), g_flEmissionMaskPower ) * coverage;

	float paletteSignal = SparkFilteredCoreSignal( uv, g_flCoreStart, g_flCoreEnd );
	float colorBlend = SparkPaletteBlend( paletteSignal, g_flCoreStart, g_flCoreEnd );
	float3 lowSrgb = pow( max( g_vLowColor, 1e-4 ), 1.0 / 2.2 );
	float3 coreSrgb = pow( max( g_vCoreColor, 1e-4 ), 1.0 / 2.2 );
	float3 tint = pow( max( lerp( lowSrgb, coreSrgb, colorBlend ), 1e-4 ), 2.2 );
	float3 radiance = tint * SparkVisibleIntensity( g_flEmissionIntensity * emission, g_flHdrKnee, g_flHdrShoulder );

	// Pure additive output (alpha = 0, SrcBlend=ONE, DstBlend=INV_SRC_ALPHA).
	return float4( radiance, 0.0 );
}

#endif // PS
