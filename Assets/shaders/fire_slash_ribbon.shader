// fire_slash_ribbon: a standalone module, the whole shader for Borealis.Vulkan (docs/reference/borealis-standalone-modules.md).
// HEADER: Description = "Unlit Niagara fire slash ribbon";

#include "sbox/pass.slangh"

Mode( Forward );

#define CUSTOM_MATERIAL_INPUTS
#include "common/shared.hlsl"

struct VertexInput
{
	float3 Position : POSITION < Semantic( PosXyz ); >;
	float3 UvAndFade : TEXCOORD0 < Semantic( LowPrecisionUv ); >;
};

struct PixelInput
{
	float3 UvAndFade : TEXCOORD0;
	float4 Position : SV_Position;
};

#if ( PROGRAM == VFX_PROGRAM_VS )
[shader( "vertex" )] PixelInput MainVs( VertexInput input )
{
	PixelInput output;
	output.Position = Position3WsToPs( input.Position );
	output.UvAndFade = input.UvAndFade;
	return output;
}

#endif // VS

#if ( PROGRAM == VFX_PROGRAM_PS )
#include "fire_palette.hlsl"

BoolAttribute( translucent, true );
BoolAttribute( DoNotCastShadows, true );
RenderState( CullMode, NONE );
RenderState( DepthEnable, true );
RenderState( DepthFunc, GREATER_EQUAL );
RenderState( DepthWriteEnable, false );
RenderState( BlendEnable, true );
RenderState( SrcBlend, SRC_ALPHA );
RenderState( DstBlend, INV_SRC_ALPHA );

CreateInputTexture2D( TextureBody, Srgb, 8, "", "_body", "Textures,10/10", Default( 0 ) );
CreateInputTexture2D( TextureCore, Srgb, 8, "", "_core", "Textures,10/20", Default( 0 ) );
CreateInputTexture2D( TextureNoise, Srgb, 8, "", "_noise", "Textures,10/30", Default( 1 ) );
CreateInputTexture2D( TextureDistortion, Srgb, 8, "", "_distort", "Textures,10/40", Default( 0 ) );
CreateInputTexture2D( TextureCurveNoise, Srgb, 8, "", "_curve_noise", "Textures,10/50", Default( 0 ) );
CreateInputTexture2D( TextureColorCurve, Linear, 16, "", "_curve", "Textures,10/60", Default( 0 ) );
Texture2D g_tBody < Channel( RGB, Box( TextureBody ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;
Texture2D g_tCore < Channel( RGB, Box( TextureCore ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;
Texture2D g_tNoise < Channel( RGB, Box( TextureNoise ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;
Texture2D g_tDistortion < Channel( RGB, Box( TextureDistortion ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;
Texture2D g_tCurveNoise < Channel( R, Box( TextureCurveNoise ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;
Texture2D g_tColorCurve < Channel( RGB, Box( TextureColorCurve ), Linear ); OutputFormat( RGBA16161616F ); SrgbRead( false ); >;
TextureAttribute( RepresentativeTexture, g_tBody );
Texture2D g_tSlashFrame < Attribute( "SlashFrame" ); SrgbRead( false ); >;
SamplerState g_sWrap < Filter( BILINEAR ); AddressU( WRAP ); AddressV( WRAP ); >;
SamplerState g_sClamp < Filter( BILINEAR ); AddressU( CLAMP ); AddressV( CLAMP ); >;

float g_flRibbonIntensity < Attribute( "RibbonIntensity" ); Default( 218 ); >;
float g_flRibbonTime < Attribute( "RibbonTime" ); Default( -1 ); >;
float g_flRibbonAlpha < Attribute( "RibbonAlpha" ); Default( -1 ); >;
float g_flRibbonFadeBound < Attribute( "RibbonFadeBound" ); Default( 0 ); >;
float g_flRibbonRefraction < Attribute( "RibbonRefraction" ); Default( 1 ); >;
float g_flRibbonFrameBound < Attribute( "RibbonFrameBound" ); Default( 0 ); >;
float g_flCoreIntensity < Default( 1333 ); UiGroup( "Emission,20/10" ); >;
float g_flBodyGain < Default( 12 ); Range( 0, 40 ); UiGroup( "Emission,20/20" ); >;
float g_flEmissionScale < Default( 0.02 ); Range( 0, 1 ); UiGroup( "Emission,20/30" ); >;
float g_flBasicOnly < Default( 0 ); Range( 0, 1 ); UiGroup( "Emission,20/40" ); >;
float g_flMultiplyTexture < Default( 1 ); Range( 0, 1 ); UiGroup( "Emission,20/50" ); >;
float g_flUseTextureEmissive < Default( 0 ); Range( 0, 1 ); UiGroup( "Emission,20/60" ); >;
float g_flUseColorCurve < Default( 0 ); Range( 0, 1 ); UiGroup( "Emission,20/70" ); >;
float2 g_vNoiseScale < Default2( 2, 2 ); UiGroup( "Emission,20/80" ); >;
float g_flNoisePower < Default( 8 ); Range( 0, 16 ); UiGroup( "Emission,20/90" ); >;
float g_flOpacityGain < Default( 12 ); Range( 0, 40 ); UiGroup( "Opacity,30/10" ); >;
float g_flDefaultAlpha < Default( 6 ); Range( 0, 6 ); UiGroup( "Opacity,30/20" ); >;
float g_flDistortion < Default( 0.441333 ); Range( 0, 1 ); UiGroup( "Distortion,40/10" ); >;
float2 g_vDistortionTiling < Default2( 4, 2 ); UiGroup( "Distortion,40/20" ); >;
float2 g_vDistortionSpeed < Default2( 5.825813, 1 ); UiGroup( "Distortion,40/30" ); >;
float2 g_vDistortionOffset < Default2( 0, 0 ); UiGroup( "Distortion,40/40" ); >;
float g_flRefraction < Default( 22.003159 ); Range( 0, 40 ); UiGroup( "Distortion,40/50" ); >;

float3 RibbonRadiance( float2 uv, float body, float core )
{
	float3 noise = g_tNoise.Sample( g_sWrap, uv * g_vNoiseScale ).rgb;
	float3 baseEmission = body * body * (g_flRibbonIntensity * g_flBodyGain);
	if ( g_flMultiplyTexture > 0.5 )
		baseEmission *= noise;
	if ( g_flBasicOnly > 0.5 )
		return baseEmission;
	if ( g_flUseTextureEmissive > 0.5 )
		return g_flCoreIntensity * pow( noise, g_flNoisePower );
	if ( g_flUseColorCurve > 0.5 )
	{
		float curveNoise = 1 - g_tCurveNoise.Sample( g_sWrap, uv * 2 ).r;
		float curveTime = saturate( core + curveNoise * curveNoise * 0.759809 );
		uint width, height;
		g_tColorCurve.GetDimensions( width, height );
		return g_tColorCurve.SampleLevel( g_sClamp, float2( curveTime, 0.5 / height ), 0 ).rgb;
	}

	return g_flCoreIntensity * (core * core) + baseEmission;
}

[shader( "pixel" )] float4 MainPs( PixelInput input ) : SV_Target0
{
	float time = g_flRibbonTime >= 0 ? g_flRibbonTime : g_flTime;
	float2 ribbonUv = input.UvAndFade.xy;
	float2 noiseUv = ribbonUv * g_vDistortionTiling + g_vDistortionOffset + time * g_vDistortionSpeed;
	float distortion = g_tDistortion.Sample( g_sWrap, noiseUv ).r;
	float2 uv = ribbonUv + distortion * g_flDistortion;
	float body = g_tBody.Sample( g_sClamp, uv ).r;
	float core = g_tCore.Sample( g_sWrap, uv ).r;
	float bodyRoot = sqrt( body );
	float alpha = g_flRibbonAlpha >= 0 ? g_flRibbonAlpha : g_flDefaultAlpha;
	float fade = g_flRibbonFadeBound > 0.5 ? input.UvAndFade.z : 1;
	float opacity = saturate( bodyRoot * g_flOpacityGain * alpha ) * saturate( fade );

	float emission = VfxEmissionStrength( RibbonRadiance( ribbonUv, body, core ) ) * opacity;
	// The blend stage applies opacity, so bound the contribution after that blend.
	// Tint from the painted ribbon body so the asymmetric streak keeps its shape as it fades.
	float3 radiance = FireRadiance( emission * g_flEmissionScale, bodyRoot ) / max( 0.0001, opacity );
	// Approximate the source material's index-of-refraction input with screen displacement.
	if ( g_flRibbonFrameBound > 0.5 )
	{
		float amount = g_flRefraction * g_flRibbonRefraction * bodyRoot * 0.15;
		float2 screenOffset = float2( distortion - 0.5, 0.5 - distortion ) * amount;
		float2 screenUv = (input.Position.xy + screenOffset) * g_vInvViewportSize.xy;
		radiance += g_tSlashFrame.SampleLevel( g_sClamp, screenUv, 0 ).rgb;
	}
	return float4( radiance, opacity );
}

#endif // PS
