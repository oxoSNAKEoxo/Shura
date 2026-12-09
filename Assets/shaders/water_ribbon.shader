// water_ribbon: a standalone module, the whole shader for Borealis.Vulkan (docs/reference/borealis-standalone-modules.md).
// HEADER: Description = "Niagara M_SlashTrail_Master water material";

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
#include "water_palette.hlsl"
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
CreateInputTexture2D( TextureDistortion, Srgb, 8, "", "_distort", "Textures,10/30", Default( 0 ) );
Texture2D g_tBody < Channel( R, Box( TextureBody ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;
Texture2D g_tCore < Channel( R, Box( TextureCore ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;
Texture2D g_tDistortion < Channel( R, Box( TextureDistortion ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;
Texture2D g_tSlashFrame < Attribute( "SlashFrame" ); SrgbRead( false ); >;
TextureAttribute( RepresentativeTexture, g_tBody );
SamplerState g_sWrap < Filter( BILINEAR ); AddressU( WRAP ); AddressV( WRAP ); >;
SamplerState g_sClamp < Filter( BILINEAR ); AddressU( CLAMP ); AddressV( CLAMP ); >;

float g_flRibbonTime < Attribute( "RibbonTime" ); Default( 0 ); >;
float3 g_vWaterColor < Default3( 1.40539, 2.86434, 7.54327 ); >;
float3 g_vCoreColor < Default3( 676.034302, 1651.860229, 4444 ); >;
float g_flBasicGain < Default( 0.642667 ); >;
float g_flDistortion < Default( 0.441333 ); >;
float g_flRefraction < Default( 22.003159 ); >;
float g_flEmissionScale < Default( 0.02 ); Range( 0, 1 ); UiGroup( "Emission,20/10" ); >;

[shader( "pixel" )] float4 MainPs( PixelInput input ) : SV_Target0
{
	float2 uv = input.UvAndFade.xy;
	float noise = g_tDistortion.Sample( g_sWrap, uv * float2( 4, 2 ) + g_flRibbonTime * float2( 5.825813, 1 ) ).r;
	float2 displaced = uv + noise * g_flDistortion;
	float body = g_tBody.Sample( g_sClamp, displaced ).r;
	float core = g_tCore.Sample( g_sWrap, displaced ).r;
	float opacityRoot = sqrt( body );
	float opacity = saturate( opacityRoot * 15 ) * saturate( input.UvAndFade.z );
	float3 light = g_vWaterColor * (body * body * g_flBasicGain) + g_vCoreColor * (core * core);
	float2 pixel = input.Position.xy + float2( noise - 0.5, 0.5 - noise ) * (opacityRoot * g_flRefraction * 0.15);
	float3 scene = g_tSlashFrame.SampleLevel( g_sClamp, pixel * g_vInvViewportSize.xy, 0 ).rgb;
	return float4( scene + WaterRadiance( light * g_flEmissionScale, opacityRoot, opacity ), opacity );
}

#endif // PS
