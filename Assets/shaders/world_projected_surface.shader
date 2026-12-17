// world_projected_surface: a standalone module, the whole shader for Borealis.Vulkan (docs/reference/borealis-standalone-modules.md).
// HEADER: Description = "World-projected opaque surface";

#include "sbox/pass.slangh"

Mode( Forward );
Mode( Depth, S_MODE_DEPTH );
#include "sbox/common_features.slangh"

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
#include "sbox/utils/normal.slangh"
#include "surface_detail.hlsl"
#include "ground_wetness.hlsl"

CreateInputTexture2D( TextureColor, Srgb, 8, "", "_color", "Surface,10/10", Default3( 1.0, 1.0, 1.0 ) );
CreateInputTexture2D( TextureNormal, Linear, 8, "NormalizeNormals", "_normal", "Surface,10/20", Default3( 0.5, 0.5, 1.0 ) );
CreateInputTexture2D( TextureRoughness, Linear, 8, "", "_rough", "Surface,10/30", Default( 0.5 ) );
CreateInputTexture2D( TextureAmbientOcclusion, Linear, 8, "", "_ao", "Surface,10/40", Default( 1.0 ) );

CreateInputTexture2D( TextureHeight, Linear, 8, "", "_height", "Surface,10/50", Default( 1.0 ) );

Texture2D g_tColor < Channel( RGB, Box( TextureColor ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;
Texture2D g_tNormal < Channel( RGB, Box( TextureNormal ), Linear ); OutputFormat( BC7 ); SrgbRead( false ); >;
Texture2D g_tSurface < Channel( R, Box( TextureRoughness ), Linear ); Channel( G, Box( TextureAmbientOcclusion ), Linear ); Channel( B, Box( TextureHeight ), Linear ); OutputFormat( BC7 ); SrgbRead( false ); >;
TextureAttribute( RepresentativeTexture, g_tColor );
TextureAttribute( LightSim_DiffuseAlbedoTexture, g_tColor );
BoolAttribute( ShadowFastPath, true );

SamplerState g_sSurface < Filter( ANISOTROPIC ); MaxAniso( 8 ); AddressU( WRAP ); AddressV( WRAP ); >;
float g_flRepeatMeters < Default( 1.0 ); Range( 0.1, 20.0 ); UiGroup( "Projection" ); >;

float g_flParallaxDepthCentimeters < Default( 0.0 ); Range( 0.0, 8.0 ); UiGroup( "Projection" ); >;

float g_flColorScaleFactor < Default( 1.0 ); Range( 0.0, 2.0 ); UiGroup( "Surface Factors,30/10" ); >;
float g_flNormalMapScaleFactor < Default( 1.0 ); Range( 0.0, 1.0 ); UiGroup( "Surface Factors,30/20" ); >;
float g_flRoughnessScaleFactor < Default( 1.0 ); Range( 0.0, 2.0 ); UiGroup( "Surface Factors,30/30" ); >;
float g_flAmbientOcclusionScaleFactor < Default( 1.0 ); Range( 0.0, 2.0 ); UiGroup( "Surface Factors,30/40" ); >;
float g_flHeightScaleFactor < Default( 1.0 ); Range( 0.0, 2.0 ); UiGroup( "Surface Factors,30/50" ); >;

bool g_bWetGroundPatches < Default( 0 ); UiGroup( "Wetness,60/50" ); >;

float g_flRotationChance < Default( 0.0 ); Range( 0.0, 1.0 ); UiGroup( "Tile Rotation,40/10" ); >;
float g_flRotationStepDegrees < Default( 90.0 ); Range( 0.0, 180.0 ); UiGroup( "Tile Rotation,40/20" ); >;
float g_flRotationEdgeBlend < Default( 0.04 ); Range( 0.0, 0.25 ); UiGroup( "Tile Rotation,40/30" ); >;

float g_flMacroVariationStrength < Default( 0.0 ); Range( 0.0, 1.0 ); UiGroup( "Macro Variation,50/10" ); >;
float g_flMacroVariationSizeMeters < Default( 3.0 ); Range( 0.5, 20.0 ); UiGroup( "Macro Variation,50/20" ); >;

struct ProjectionSample
{
	float3 Color;
	float3 Response;
	float2 Detail;
	float2 UV;
};

ProjectionSample SampleProjection( float2 uv, float2 du, float2 dv, float3 view, float depthInRepeats, float weight )
{
	if ( depthInRepeats > 0.0 )
		uv = TraceSurfaceParallax( g_tSurface, g_sSurface, uv, du, dv, view, depthInRepeats * smoothstep( 0.01, 0.05, weight ) );

	ProjectionSample result;
	result.Color = g_tColor.SampleGrad( g_sSurface, uv, du, dv ).rgb;
	result.Response = g_tSurface.SampleGrad( g_sSurface, uv, du, dv ).rgb;
	float3 normal = DecodeNormal( g_tNormal.SampleGrad( g_sSurface, uv, du, dv ).rgb );
	result.Detail = float2( normal.x, -normal.y );
	result.UV = uv;
	return result;
}

ProjectionSample SampleRotatedTile( float2 tile, float2 uv, float2 du, float2 dv, float3 view, float depthInRepeats, float weight )
{
	float2 rotation = SurfaceTileRotation( tile, g_flRotationChance, g_flRotationStepDegrees );
	if ( all( rotation == float2( 1.0, 0.0 ) ) )
		return SampleProjection( uv, du, dv, view, depthInRepeats, weight );

	float2 center = tile + 0.5;
	float2 rotatedUV = RotateSurfaceUV( uv - center, rotation ) + 0.5;
	ProjectionSample result = SampleProjection( rotatedUV, RotateSurfaceUV( du, rotation ), RotateSurfaceUV( dv, rotation ),
		float3( RotateSurfaceUV( view.xy, rotation ), view.z ), depthInRepeats, weight );
	// The bump direction must be expressed in the original projection basis.
	result.Detail = RotateSurfaceUV( result.Detail, float2( rotation.x, -rotation.y ) );
	return result;
}

ProjectionSample BlendProjection( ProjectionSample a, ProjectionSample b, float t )
{
	a.Color = lerp( a.Color, b.Color, t );
	a.Response = lerp( a.Response, b.Response, t );
	a.Detail = lerp( a.Detail, b.Detail, t );
	return a;
}

ProjectionSample SampleTiledProjection( float2 uv, float2 du, float2 dv, float3 view, float depthInRepeats, float weight )
{
	if ( weight <= 0.0 )
		return (ProjectionSample)0;
	if ( g_flRotationChance <= 0.0 )
		return SampleProjection( uv, du, dv, view, depthInRepeats, weight );

	float2 tile = floor( uv );
	ProjectionSample sample = SampleRotatedTile( tile, uv, du, dv, view, depthInRepeats, weight );
	if ( g_flRotationEdgeBlend <= 0.0 )
		return sample;

	// Both sides of a tile boundary converge to the same blend.
	float2 fromCenter = frac( uv ) - 0.5;
	float2 blend = SurfaceTileEdgeWeight( fromCenter, g_flRotationEdgeBlend );
	float2 nextX = float2( sign( fromCenter.x ), 0.0 );
	float2 nextY = float2( 0.0, sign( fromCenter.y ) );
	if ( blend.x > 0.0 )
		sample = BlendProjection( sample, SampleRotatedTile( tile + nextX, uv, du, dv, view, depthInRepeats, weight ), blend.x );
	if ( blend.y > 0.0 )
	{
		ProjectionSample neighbor = SampleRotatedTile( tile + nextY, uv, du, dv, view, depthInRepeats, weight );
		if ( blend.x > 0.0 )
			neighbor = BlendProjection( neighbor, SampleRotatedTile( tile + nextX + nextY, uv, du, dv, view, depthInRepeats, weight ), blend.x );
		sample = BlendProjection( sample, neighbor, blend.y );
	}
	return sample;
}

[shader( "pixel" )] float4 MainPs( PixelInput input ) : SV_Target0
{
	Material surface = Material::Init( input );
	float3 normal = normalize( surface.GeometricNormal );
	float3 weights = abs( normal );
	weights *= weights;
	weights *= weights;
	weights /= dot( weights, float3( 1.0, 1.0, 1.0 ) );

	// Sample along world axes so a repeat covers the same distance on every object.
	float repeatMeters = max( g_flRepeatMeters, 0.1 );
	float3 worldMeters = surface.WorldPosition / 39.3700787;
	float3 position = worldMeters / repeatMeters;
	float3 du = ddx( position );
	float3 dv = ddy( position );
	float3 view = float3( 0.0, 0.0, 1.0 );
	float depthInRepeats = g_flParallaxDepthCentimeters * g_flHeightScaleFactor / ( 100.0 * repeatMeters );
	if ( depthInRepeats > 0.0 )
		view = CalculatePositionToCameraDirWs( surface.WorldPosition );

	ProjectionSample sampleX = SampleTiledProjection( position.yz, du.yz, dv.yz, view.yzx, depthInRepeats, weights.x );
	ProjectionSample sampleY = SampleTiledProjection( position.xz, du.xz, dv.xz, view.xzy, depthInRepeats, weights.y );
	ProjectionSample sampleZ = SampleTiledProjection( position.xy, du.xy, dv.xy, view.xyz, depthInRepeats, weights.z );

	surface.Albedo = input.vVertexColor.rgb * g_flColorScaleFactor * ( sampleX.Color * weights.x + sampleY.Color * weights.y + sampleZ.Color * weights.z );
	float3 response = sampleX.Response * weights.x + sampleY.Response * weights.y + sampleZ.Response * weights.z;
	// Match Complex: an exponent above one lowers roughness between zero and one.
	surface.Roughness = g_flRoughnessScaleFactor > 0.0 ? pow( saturate( response.r ), g_flRoughnessScaleFactor ) : 1.0;
	surface.AmbientOcclusion = saturate( lerp( 1.0, response.g, g_flAmbientOcclusionScaleFactor ) );
	surface.Metalness = 0.0;

	if ( g_flMacroVariationStrength > 0.0 )
	{
		// World-space variation spans multiple repeats and leaves the paving pattern aligned.
		float variation = SurfaceMacroNoise( worldMeters, g_flMacroVariationSizeMeters ) * g_flMacroVariationStrength;
		surface.Albedo *= 1.0 + variation * float3( 0.45, 0.40, 0.34 );
		surface.Roughness = saturate( surface.Roughness + variation * 0.13 );
	}

	// Place the detail from each projection into its corresponding world axes.
	float3 detail =
		float3( 0.0, sampleX.Detail.x, sampleX.Detail.y ) * weights.x +
		float3( sampleY.Detail.x, 0.0, sampleY.Detail.y ) * weights.y +
		float3( sampleZ.Detail.x, sampleZ.Detail.y, 0.0 ) * weights.z;
	detail -= normal * dot( normal, detail );
	surface.Normal = normalize( normal + detail * g_flNormalMapScaleFactor );
	if ( g_bWetGroundPatches )
		ApplyGroundWetness( surface.Albedo, surface.Roughness, surface.Normal, normal, surface.WorldPosition, normal.z, saturate( response.b ) );
	else
		ApplySurfaceWetness( surface.Albedo, surface.Roughness, surface.Normal, normal, SurfaceWetnessAmount() );
	surface.TextureCoords = sampleZ.UV;

	return ShadingModelStandard::Shade( input, surface );
}

#endif // PS
