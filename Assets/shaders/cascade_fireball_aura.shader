// cascade_fireball_aura: a standalone module, the whole shader for Borealis.Vulkan (docs/reference/borealis-standalone-modules.md).
// HEADER: Description = "Translucent fireball meshes with Cascade or Shura fire emission";

#include "sbox/pass.slangh"

Mode( Forward );
#include "sbox/common_features.slangh"
Feature( F_SHURA_FIRE, 0..1, "Rendering" );

#include "sbox/shared.slangh"
StaticCombo( S_SHURA_FIRE, F_SHURA_FIRE, Sys( ALL ) );

struct VertexInput
{
	#include "sbox/common_vertex_input.slangh"
};

struct PixelInput
{
	#include "sbox/common_pixel_input.slangh"
	#if ( PROGRAM == VFX_PROGRAM_PS )
		bool FrontFace : SV_IsFrontFace;
	#endif
};

#if ( PROGRAM == VFX_PROGRAM_VS )
#include "sbox/vertex.slangh"
[shader( "vertex" )] PixelInput MainVs( VertexInput input )
{
	return FinalizeVertex( ProcessVertex( input ) );
}

#endif // VS

#if ( PROGRAM == VFX_PROGRAM_PS )
#include "sbox/pixel.slangh"
#include "sbox/classes/depth.slangh"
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

CreateInputTexture2D( TextureBase, Linear, 8, "", "_base", "Textures,10/10", Default( 0 ) );
CreateInputTexture2D( TextureUvNoise, Srgb, 8, "", "_uv_noise", "Textures,10/20", Default( 0 ) );
CreateInputTexture2D( TextureDissolve, Srgb, 8, "", "_dissolve", "Textures,10/30", Default( 0 ) );
CreateInputTexture2D( TextureHighlight, Srgb, 8, "", "_highlight", "Textures,10/40", Default( 0 ) );
CreateInputTexture2D( TextureFirePattern, Srgb, 8, "", "_fire_pattern", "Textures,10/50", Default( 0 ) );
CreateInputTexture2D( TextureFireNoise, Srgb, 8, "", "_fire_noise", "Textures,10/60", Default( 0 ) );
Texture2D g_tBase < Channel( RGB, Box( TextureBase ), Linear ); OutputFormat( BC7 ); SrgbRead( false ); >;
Texture2D g_tNoise < Channel( RGB, Box( TextureUvNoise ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;
Texture2D g_tDissolve < Channel( RGB, Box( TextureDissolve ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;
Texture2D g_tHighlight < Channel( RGB, Box( TextureHighlight ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;
Texture2D g_tFirePattern < Channel( RGB, Box( TextureFirePattern ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;
Texture2D g_tFireNoise < Channel( R, Box( TextureFireNoise ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;
SamplerState g_sWrap < Filter( TRILINEAR ); AddressU( WRAP ); AddressV( WRAP ); >;

float g_flCascadeTime < Attribute( "CascadeTime" ); Default( 0 ); >;
float g_flCascadeAlpha < Attribute( "CascadeAlpha" ); Default( 1 ); >;
float g_flDissolvePosition < Default( -1.576769 ); >;
float3 g_vDustColor < Default3( 90.000008, 54.248959, 47.050064 ); >;
float3 g_vHighlightColor < Default3( 5, 0.745428, 0 ); >;
float g_flShuraEmission < Default( 14 ); Range( 0, 100 ); UiGroup( "Emission,20/10" ); >;
float g_flFirePatternZoom < Default( 1 ); Range( 0.25, 4 ); UiGroup( "Textures,10/70" ); >;

[shader( "pixel" )] float4 MainPs( PixelInput input ) : SV_Target0
{
	float2 uv = input.vTextureCoords.xy;
	float time = g_flCascadeTime;
	float noise = g_tNoise.Sample( g_sWrap, uv * float2( 2, 1 ) + float2( 0, time ) ).r;
	float baseMask = g_tBase.Sample( g_sWrap, uv * float2( 1, 2 ) + float2( 0, time * 2.5 ) + noise ).r;
	float coverage = baseMask * baseMask;
	#if S_SHURA_FIRE
		float2 patternUv = (uv - 0.5) / max( 0.25, g_flFirePatternZoom ) + 0.5;
		float distortion = g_tFireNoise.Sample( g_sWrap, uv * 2 + time * float2( 0.17, 0.41 ) ).r * 0.05;
		float3 body = g_tFirePattern.Sample( g_sWrap, patternUv * float2( 1, 2 ) + float2( 0, time * 0.85 ) + distortion ).rgb;
		float3 detail = g_tFirePattern.Sample( g_sWrap, patternUv * float2( 2, 3 ) + time * float2( 0.12, 1.35 ) - distortion ).rgb;
		float energy = lerp( VfxEmissionStrength( body ), VfxEmissionStrength( detail ), 0.35 );
		float signal = pow( energy, 0.664 );
		float3 color = FireRadiance( signal * g_flShuraEmission, signal );
	#else
		float dust = g_tBase.Sample( g_sWrap, uv * float2( 5, 3 ) + float2( 0, time * 4 ) ).g;
		// MF_ky_AddHilight adds and multiplies panned R and B masks before applying its gain.
		float red = g_tHighlight.Sample( g_sWrap, uv + time * float2( -0.5, 0.5 ) ).r;
		float blue = g_tHighlight.Sample( g_sWrap, uv + time * float2( 0.5, 0.75 ) ).b;
		float highlight = (red + blue) * red * blue * 50 * 50 * 120;
		float3 color = (float3( 800, 127.385857, 0 ) * pow( baseMask, 0.8 ) +
			g_vDustColor * dust + g_vHighlightColor * highlight * pow( baseMask, 1.5 )) * coverage;
	#endif

	float3 worldPosition = input.vPositionWithOffsetWs + g_vHighPrecisionLightingOffsetWs.xyz;
	// Unreal's default Fresnel uses PixelNormalWS, including the two-sided normal flip.
	float3 normal = normalize( input.vNormalWs ) * (input.FrontFace ? 1 : -1);
	float facing = saturate( dot( normal, CalculatePositionToCameraDirWs( worldPosition ) ) );
	float fresnel = lerp( 0.04, 1, pow( 1 - facing, 0.7 ) );
	float rimCorrection = saturate( 5 * pow( 1 - fresnel, 2.5 ) );
	float dissolve = sqrt( g_tDissolve.Sample( g_sWrap, uv * float2( 4, 3 ) + time * float2( 0.2, 1.5 ) ).r ) * 0.2;
	float top = saturate( pow( uv.y, 6 ) * 5 );
	float reveal = saturate( (uv.y + 1 + g_flDissolvePosition + dissolve) * 20 );
	float opacity = lerp( coverage, 1, rimCorrection ) * top * reveal * g_flCascadeAlpha;

	float sceneDepth = Depth::GetNormalized( input.vPositionSs.xy );
	if ( sceneDepth > 0 )
		opacity *= saturate( (Depth::Linearize( sceneDepth ) - Depth::Linearize( Depth::Normalize( input.vPositionSs.z ) )) * 0.0254 );
	return float4( color, saturate( opacity ) );
}

#endif // PS
