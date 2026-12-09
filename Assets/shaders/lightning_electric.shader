// lightning_electric: a standalone module, the whole shader for Borealis.Vulkan (docs/reference/borealis-standalone-modules.md).
// HEADER: Description = "Niagara M_Electric sprites with SubUV and smooth mask coverage";

#include "sbox/pass.slangh"

Mode( Forward );
Feature( F_WATER_PALETTE, 0..1, "Emission" );

#define CUSTOM_MATERIAL_INPUTS
#include "common/shared.hlsl"
StaticCombo( S_WATER_PALETTE, F_WATER_PALETTE, Sys( ALL ) );

struct VertexInput
{
	float3 Position : POSITION < Semantic( PosXyz ); >;
	float4 UvAndAlpha : TEXCOORD0 < Semantic( LowPrecisionUv ); >;
	float4 Particle : TEXCOORD1 < Semantic( LowPrecisionUv1 ); >;
};

struct PixelInput
{
	float4 UvAndAlpha : TEXCOORD0;
	float4 Particle : TEXCOORD1;
	float4 Position : SV_Position;
};

#if ( PROGRAM == VFX_PROGRAM_VS )
[shader( "vertex" )] PixelInput MainVs( VertexInput input )
{
	PixelInput output;
	output.Position = Position3WsToPs( input.Position );
	output.UvAndAlpha = input.UvAndAlpha;
	output.Particle = input.Particle;
	return output;
}

#endif // VS

#if ( PROGRAM == VFX_PROGRAM_PS )
#include "vfx_palette.hlsl"
#if S_WATER_PALETTE
	#include "water_palette.hlsl"
#else
	#include "lightning_palette.hlsl"
#endif
BoolAttribute( translucent, true );
BoolAttribute( DoNotCastShadows, true );
RenderState( CullMode, NONE );
RenderState( DepthEnable, true );
RenderState( DepthFunc, GREATER_EQUAL );
RenderState( DepthWriteEnable, false );
RenderState( BlendEnable, true );
#if S_WATER_PALETTE
	RenderState( SrcBlend, SRC_ALPHA );
	RenderState( DstBlend, INV_SRC_ALPHA );
#else
	RenderState( SrcBlend, ONE );
	RenderState( DstBlend, ONE );
#endif

CreateInputTexture2D( TextureMask, Srgb, 8, "", "_mask", "Textures,10/10", Default( 0 ) );
CreateInputTexture2D( TextureNoise, Srgb, 8, "", "_noise", "Textures,10/20", Default( 0 ) );
Texture2D g_tMask < Channel( R, Box( TextureMask ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;
Texture2D g_tNoise < Channel( R, Box( TextureNoise ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;
TextureAttribute( RepresentativeTexture, g_tMask );
SamplerState g_sWrap < Filter( BILINEAR ); AddressU( WRAP ); AddressV( WRAP ); >;
SamplerState g_sClamp < Filter( BILINEAR ); AddressU( CLAMP ); AddressV( CLAMP ); >;

float3 g_vSpriteColor < Attribute( "SpriteColor" ); Default3( 25, 5, 0.3 ); >;
float g_flParticleTime < Attribute( "ParticleTime" ); Default( 0 ); >;
float g_flAtlas < Default( 0 ); >;
float g_flMasked < Default( 1 ); >;
float g_flDistortion < Default( 0.14 ); >;
float g_flDarkMul < Default( 1 ); >;
float g_flEmissionScale < Default( 1 ); Range( 0, 1 ); UiGroup( "Emission,20/10" ); >;
float g_flPaletteCenterline < Default( 0 ); Range( 0, 1 ); UiGroup( "Palette,30/10" ); >;
float g_flPaletteFromSpriteCenter < Default( 0 ); Range( 0, 1 ); UiGroup( "Palette,30/20" ); >;

[shader( "pixel" )] float4 MainPs( PixelInput input ) : SV_Target0
{
	float2 uv = input.UvAndAlpha.xy;
	if ( g_flAtlas > 0.5 )
	{
		float frame = round( input.Particle.w );
		uv = (uv + float2( fmod( frame, 2 ), floor( frame * 0.5 ) )) * 0.5;
	}

	float noise = g_tNoise.Sample( g_sWrap, uv * 2 + g_flParticleTime * 1.920214 ).r;
	float mask = g_tMask.Sample( g_sClamp, uv + noise * g_flDistortion ).r;
	float alpha = input.UvAndAlpha.z;
	float opacity = mask * g_flDarkMul * alpha * alpha * (noise + input.Particle.x);
	float coverage = g_flMasked > 0.5
		? smoothstep( 0.20, 0.46, opacity )
		: saturate( opacity );
	coverage *= saturate( input.Particle.y );
	float3 light = g_vSpriteColor * mask * input.Particle.z * g_flEmissionScale;
	float paletteSignal = sqrt( mask );
	#if S_WATER_PALETTE
		if ( g_flPaletteFromSpriteCenter > 0.5 )
			paletteSignal = VfxFilteredSpriteCoreSignal( uv, WATER_CORE_START, WATER_CORE_END );
		return float4( WaterRadiance( light, paletteSignal, coverage ), coverage );
	#else
		if ( g_flAtlas > 0.5 )
		{
			// Broaden the hue ramp in the atlas strokes, then vary it along them
			// with the existing cloud pattern. Coverage and emission keep their masks.
			float cloud = smoothstep( 0.055, 0.32, noise );
			paletteSignal = sqrt( paletteSignal ) * lerp( 0.88, 1, cloud );
		}
		else if ( g_flPaletteCenterline > 0.5 )
		{
			// The elongated flare is often subpixel across U. Read the painted
			// profile along its length so coverage filtering cannot flatten its hue.
			float centerline = g_tMask.SampleLevel( g_sClamp, float2( 0.5, uv.y ), 0 ).r;
			paletteSignal = sqrt( sqrt( centerline ) );
		}
		else if ( g_flPaletteFromSpriteCenter > 0.5 )
			paletteSignal = VfxFilteredSpriteCoreSignal( uv, LIGHTNING_CORE_START, LIGHTNING_CORE_END );
		return float4( LightningRadiance( VfxEmissionStrength( light ) * coverage, paletteSignal ), 0 );
	#endif
}

#endif // PS
