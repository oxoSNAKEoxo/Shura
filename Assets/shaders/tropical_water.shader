// tropical_water: a standalone module, the whole shader for Borealis.Vulkan (docs/reference/borealis-standalone-modules.md).
// HEADER: Description = "Translucent water with two animated normal layers";

#include "sbox/pass.slangh"

Mode( Forward );
#include "sbox/common_features.slangh"

#define S_SPECULAR 1
#define S_TRANSLUCENT 1
#define DEPTH_STATE_ALREADY_SET 1
#define BLEND_MODE_ALREADY_SET 1
#include "sbox/shared.slangh"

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

[shader( "vertex" )] PixelInput MainVs( VertexInput input )
{
	return FinalizeVertex( ProcessVertex( input ) );
}

#endif // VS

#if ( PROGRAM == VFX_PROGRAM_PS )
#include "sbox/pixel.slangh"
#include "water_palette.hlsl"
#include "sbox/classes/depth.slangh"
#include "sbox/utils/normal.slangh"

BoolAttribute( DoNotCastShadows, true );
BoolAttribute( bWantsFBCopyTexture, true );
RenderState( DepthEnable, true );
RenderState( DepthFunc, GREATER_EQUAL );
RenderState( DepthWriteEnable, false );
RenderState( BlendEnable, false );

CreateInputTexture2D( TextureNormal, Linear, 8, "NormalizeNormals", "_normal", "Water,10/10", Default3( 0.5, 0.5, 1 ) );
Texture2D g_tNormal < Channel( RGB, Box( TextureNormal ), Linear ); OutputFormat( BC7 ); SrgbRead( false ); >;
Texture2D g_tScene < Attribute( "FrameBufferCopyTexture" ); SrgbRead( false ); >;
SamplerState g_sWaves < Filter( TRILINEAR ); AddressU( WRAP ); AddressV( WRAP ); >;
SamplerState g_sScene < Filter( BILINEAR ); AddressU( CLAMP ); AddressV( CLAMP ); >;

float g_flNormalIntensity < Default( 1 ); Range( 0, 3 ); UiGroup( "Waves,20/10" ); >;
float g_flUVScale1 < Default( 1 ); UiGroup( "Waves,20/20" ); >;
float g_flUVScale2 < Default( 0.7 ); UiGroup( "Waves,20/30" ); >;
float2 g_vWaveSpeed1 < Default2( 0.05, 0 ); UiGroup( "Waves,20/40" ); >;
float2 g_vWaveSpeed2 < Default2( -0.05, 0 ); UiGroup( "Waves,20/50" ); >;

float g_flRoughness < Default( 0.1 ); Range( 0, 1 ); UiGroup( "Surface,30/30" ); >;
float g_flMetalness < Default( 0 ); Range( 0, 1 ); UiGroup( "Surface,30/40" ); >;
float g_flSurfaceOpacity < Default( 1 ); Range( 0, 1 ); UiGroup( "Surface,30/50" ); >;
float g_flEdgeEmission < Default( 0 ); Range( 0, 2 ); UiGroup( "Surface,30/60" ); >;
float g_flFresnelExponent < Default( 0.791905 ); Range( 0.01, 8 ); UiGroup( "Transparency,40/10" ); >;
float g_flFresnelFraction < Default( 0.019048 ); Range( 0, 1 ); UiGroup( "Transparency,40/20" ); >;
float g_flOpacityFadeCm < Default( 50 ); Range( 0.01, 300 ); UiGroup( "Transparency,40/30" ); >;
float g_flOpacityPower < Default( 1 ); Range( 0.01, 8 ); UiGroup( "Transparency,40/40" ); >;
float g_flRefractionFadeCm < Default( 50 ); Range( 0.01, 300 ); UiGroup( "Refraction,50/10" ); >;
float g_flRefractionIndex < Default( 1.33 ); Range( 1, 2 ); UiGroup( "Refraction,50/20" ); >;
float g_flWaterTime < Default( -1 ); Attribute( "WaterTime" ); >;

float3 WaterNormal( PixelInput input, float time )
{
	float2 uv = input.vTextureCoords.xy;
	float3 first = DecodeNormal( g_tNormal.Sample( g_sWaves, uv * g_flUVScale1 + time * g_vWaveSpeed1 ).rgb );
	float3 second = DecodeNormal( g_tNormal.Sample( g_sWaves, uv * g_flUVScale2 + time * g_vWaveSpeed2 ).rgb );
	// Reorient the detail normal on the first normal's tangent plane.
	float3 t = first + float3( 0, 0, 1 );
	float3 u = second * float3( -1, -1, 1 );
	float3 normalTs = normalize( (t * dot( t, u ) - u * t.z) * float3( g_flNormalIntensity.xx, 1 ) );
	return normalize( TransformNormal( normalTs, input.vNormalWs, input.vTangentUWs, input.vTangentVWs ) );
}

float2 RefractionUv( PixelInput input, float3 viewRay, float3 normal, float ior, float sceneDepth, float waterDepth )
{
	float2 originalUv = input.vPositionSs.xy * g_vInvViewportSize;
	if ( sceneDepth <= 0 || ior <= 1 || g_matViewToProjection[3].w != 0 )
		return originalUv;

	float3 backgroundPosition = Depth::GetWorldPosition( input.vPositionSs.xy ) - g_vCameraPositionWs;
	float distanceToBackground = length( backgroundPosition - input.vPositionWithOffsetWs.xyz );
	float3 ray = refract( viewRay, normal, 1 / ior );
	float3 samplePosition = input.vPositionWithOffsetWs.xyz + ray * distanceToBackground;
	float4 projected = Position4WsToPs( float4( samplePosition, 0 ) );
	if ( projected.w <= 0 )
		return originalUv;

	float2 uv = (projected.xy / projected.w) * float2( 0.5, -0.5 ) + 0.5;
	if ( any( uv <= 0 ) || any( uv >= 1 ) )
		return originalUv;

	float offsetDepth = Depth::GetNormalized( uv / g_vInvViewportSize );
	if ( offsetDepth > 0 && Depth::Linearize( offsetDepth ) < waterDepth )
		return originalUv;
	return uv;
}

[shader( "pixel" )] float4 MainPs( PixelInput input ) : SV_Target0
{
	float time = g_flWaterTime >= 0 ? g_flWaterTime : g_flTime;
	float3 normal = WaterNormal( input, time );
	float3 worldPosition = input.vPositionWithOffsetWs.xyz + g_vHighPrecisionLightingOffsetWs.xyz;
	float3 view = CalculatePositionToCameraDirWs( worldPosition );
	float fresnel = lerp( g_flFresnelFraction, 1, pow( 1 - saturate( dot( normal, view ) ), g_flFresnelExponent ) );

	float sceneDepth = Depth::GetNormalized( input.vPositionSs.xy );
	float waterDepth = Depth::Linearize( Depth::Normalize( input.vPositionSs.z ) );
	float depthCm = sceneDepth > 0 ? max( 0, Depth::Linearize( sceneDepth ) - waterDepth ) * 2.54 :
		max( g_flOpacityFadeCm, g_flRefractionFadeCm );
	float opacity = pow( fresnel * saturate( depthCm / g_flOpacityFadeCm ), g_flOpacityPower );
	float ior = lerp( 1, g_flRefractionIndex, saturate( depthCm / g_flRefractionFadeCm ) );

	Material water = Material::Init( input );
	water.Albedo = lerp( WATER_SURFACE_FACE_COLOR, WATER_SURFACE_EDGE_COLOR, fresnel );
	water.Normal = normal;
	water.Roughness = g_flRoughness;
	water.Metalness = g_flMetalness;
	water.Opacity = 1;
	float3 surface = ShadingModelStandard::Shade( input, water ).rgb;

	float2 refractionUv = RefractionUv( input, -view, normal, ior, sceneDepth, waterDepth );
	float3 transmission = g_tScene.SampleLevel( g_sScene, refractionUv * g_vFrameBufferCopyInvSizeAndUvScale.zw, 0 ).rgb;
	float3 color = lerp( transmission, surface, opacity * g_flSurfaceOpacity );
	if ( g_flEdgeEmission > 0 )
		color += WaterRadiance( g_flEdgeEmission.xxx, fresnel, 1 ) * fresnel * fresnel;
	return float4( color, 1 );
}

#endif // PS
