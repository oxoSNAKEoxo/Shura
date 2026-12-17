// lightning_elec_orb: a standalone module, the whole shader for Borealis.Vulkan (docs/reference/borealis-standalone-modules.md).
// HEADER: Description = "Niagara electric orb mesh with animated emission and vertex noise";

#include "sbox/pass.slangh"

Mode( Forward );
#include "sbox/common_features.slangh"

#include "sbox/shared.slangh"

float g_flOrbTime < Attribute( "OrbTime" ); Default( -1 ); >;
float g_flOrbRandom < Attribute( "OrbRandom" ); Default( 0 ); >;

float OrbTime()
{
	return g_flOrbTime >= 0 ? g_flOrbTime : g_flTime;
}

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

CreateInputTexture2D( TextureVertexNoise, Srgb, 8, "", "_vertex_noise", "Vertex Noise,20/10", Default( 1 ) );
Texture2D g_tVertexNoise < Channel( R, Box( TextureVertexNoise ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;
float2 g_vVertexNoiseScale < Default2( 1, 1 ); UiGroup( "Vertex Noise,20/20" ); >;
float2 g_vVertexNoiseSpeed < Default2( 0, 1.920214 ); UiGroup( "Vertex Noise,20/30" ); >;
float g_flVertexNoiseExponent < Default( 1 ); UiGroup( "Vertex Noise,20/40" ); >;
float g_flOrbDisplacement < Attribute( "OrbDisplacement" ); Default( 0 ); >;

[shader( "vertex" )] PixelInput MainVs( VertexInput input )
{
	PixelInput output = ProcessVertex( input );
	float2 noiseUv = output.vTextureCoords.xy * g_vVertexNoiseScale + OrbTime() * g_vVertexNoiseSpeed + g_flOrbRandom;
	float noise = g_tVertexNoise.SampleLevel( g_sWrap, noiseUv, 0 ).r;
	output.vPositionWs += output.vNormalWs * (pow( noise, g_flVertexNoiseExponent ) * g_flOrbDisplacement);
	output.vPositionPs = Position3WsToPs( output.vPositionWs );
	return FinalizeVertex( output );
}

#endif // VS

#if ( PROGRAM == VFX_PROGRAM_PS )
#include "sbox/pixel.slangh"
#include "lightning_palette.hlsl"

BoolAttribute( translucent, true );
BoolAttribute( DoNotCastShadows, true );
RenderState( DepthEnable, true );
RenderState( DepthFunc, GREATER_EQUAL );
RenderState( DepthWriteEnable, false );
RenderState( BlendEnable, true );
RenderState( SrcBlend, ONE );
RenderState( DstBlend, ONE );

CreateInputTexture2D( TextureClouds, Srgb, 8, "", "_clouds", "Emission,10/10", Default( 1 ) );
Texture2D g_tClouds < Channel( R, Box( TextureClouds ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;
TextureAttribute( RepresentativeTexture, g_tClouds );
float3 g_vOrbColor < Attribute( "OrbColor" ); Default3( 1, 1, 1 ); >;
float g_flEmissionCeiling < Default( 16 ); Range( 1, 128 ); UiGroup( "Emission,10/20" ); >;

[shader( "pixel" )] float4 MainPs( PixelInput input ) : SV_Target0
{
	float time = OrbTime();
	float2 uv = input.vTextureCoords.xy + g_flOrbRandom;
	float2 firstUv = input.vTextureCoords.xy * float2( 1, 0.920214 ) + g_flOrbRandom + time * float2( -0.2, 0.920214 );
	float2 secondUv = uv + time * float2( 0.6, -0.2 );
	float clouds = g_tClouds.Sample( g_sWrap, firstUv ).r + g_tClouds.Sample( g_sWrap, secondUv ).r;

	float3 worldPosition = input.vPositionWithOffsetWs + g_vHighPrecisionLightingOffsetWs.xyz;
	float facing = saturate( dot( normalize( input.vNormalWs ), CalculatePositionToCameraDirWs( worldPosition ) ) );
	float fresnel = lerp( 0.04, 1, pow( 1 - facing, 5 ) );
	float energy = VfxEmissionStrength( g_vOrbColor ) * clouds * (fresnel * fresnel);
	float paletteSignal = fresnel * sqrt( saturate( clouds * 0.5 ) );
	// Roll off the HDR pulses that bloom across the weapon without raising the unlit phase.
	float knee = 0.5 * g_flEmissionCeiling;
	return float4( LightningTint( paletteSignal ) * VfxVisibleIntensity( energy, knee, knee ), 0 );
}

#endif // PS
