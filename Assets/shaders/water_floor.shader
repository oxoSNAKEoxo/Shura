// water_floor: a standalone module, the whole shader for Borealis.Vulkan (docs/reference/borealis-standalone-modules.md).
// HEADER: Description = "Niagara Water aura floor mesh";

#include "sbox/pass.slangh"

Mode( Forward );

#define CUSTOM_MATERIAL_INPUTS
#include "sbox/shared.slangh"

float g_flFloorTime < Attribute( "FloorTime" ); Default( 0 ); >;
SamplerState g_sWrap < Filter( TRILINEAR ); AddressU( WRAP ); AddressV( WRAP ); >;

struct VertexInput
{
	#include "sbox/common_vertex_input.slangh"
};

struct PixelInput
{
	#include "sbox/common_pixel_input.slangh"
};

#if ( PROGRAM == VFX_PROGRAM_VS )
#include "sbox/vertex.slangh"

CreateInputTexture2D( TextureVertexNoise, Srgb, 8, "", "_vertex_noise", "Textures,10/30", Default( 0 ) );
Texture2D g_tVertexNoise < Channel( R, Box( TextureVertexNoise ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;
float g_flFloorDisplacement < Default( 12.992126 ); UiGroup( "Water,20/10" ); >;

[shader( "vertex" )] PixelInput MainVs( VertexInput input )
{
	PixelInput output = ProcessVertex( input );
	float noise = g_tVertexNoise.SampleLevel( g_sWrap, output.vTextureCoords.xy + float2( 0, g_flFloorTime * 0.5 ), 0 ).r;
	output.vPositionWs += output.vNormalWs * (noise * g_flFloorDisplacement);
	output.vPositionPs = Position3WsToPs( output.vPositionWs );
	return FinalizeVertex( output );
}

#endif // VS

#if ( PROGRAM == VFX_PROGRAM_PS )
#include "sbox/pixel.slangh"
#include "water_palette.hlsl"

BoolAttribute( translucent, true );
BoolAttribute( DoNotCastShadows, true );
BoolAttribute( bWantsFBCopyTexture, true );
RenderState( CullMode, NONE );
RenderState( DepthEnable, true );
RenderState( DepthFunc, GREATER_EQUAL );
RenderState( DepthWriteEnable, false );
RenderState( BlendEnable, true );
RenderState( SrcBlend, SRC_ALPHA );
RenderState( DstBlend, INV_SRC_ALPHA );

CreateInputTexture2D( TextureWater, Srgb, 8, "", "_water", "Textures,10/10", Default( 1 ) );
CreateInputTexture2D( TextureDissolve, Srgb, 8, "", "_dissolve", "Textures,10/20", Default( 1 ) );
Texture2D g_tWater < Channel( RGB, Box( TextureWater ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;
Texture2D g_tDissolve < Channel( R, Box( TextureDissolve ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;
Texture2D g_tScene < Attribute( "FrameBufferCopyTexture" ); SrgbRead( false ); >;
TextureAttribute( RepresentativeTexture, g_tWater );
SamplerState g_sClamp < Filter( BILINEAR ); AddressU( CLAMP ); AddressV( CLAMP ); >;

float3 g_vFloorColor < Attribute( "FloorColor" ); Default3( 1.40539, 2.92021, 7.54327 ); >;
float g_flFloorOpacity < Attribute( "FloorOpacity" ); Default( 1 ); >;
float g_flFloorDissolve < Attribute( "FloorDissolve" ); Default( 0.25 ); >;

[shader( "pixel" )] float4 MainPs( PixelInput input ) : SV_Target0
{
	float2 uv = input.vTextureCoords.xy;
	float3 water = g_tWater.Sample( g_sWrap, uv + float2( 0, g_flFloorTime * 1.092021 ) ).rgb;
	float dissolve = g_tDissolve.Sample( g_sWrap, uv + float2( 0, g_flFloorTime * 0.5 ) ).r;
	float mask = saturate( uv.y * (dissolve + g_flFloorDissolve) );
	float2 pixel = input.vPositionSs.xy + (water.rg - 0.5) * ((1 - uv.y) * 8);
	float3 scene = g_tScene.SampleLevel( g_sClamp, pixel * g_vInvViewportSize.xy, 0 ).rgb;
	float opacity = mask * saturate( g_flFloorOpacity );
	float paletteSignal = sqrt( VfxEmissionStrength( water ) );
	return float4( scene + WaterRadiance( water * g_vFloorColor, paletteSignal, opacity ), opacity );
}

#endif // PS
