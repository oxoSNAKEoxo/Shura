#ifndef SHURA_SURFACE_DETAIL_H
#define SHURA_SURFACE_DETAIL_H

#include "sbox/procedural.slangh"

float2 RotateSurfaceUV( float2 uv, float2 rotation )
{
	return float2( uv.x * rotation.x - uv.y * rotation.y, uv.x * rotation.y + uv.y * rotation.x );
}

float2 SurfaceTileRotation( float2 tile, float chance, float stepDegrees )
{
	float2 random = FuzzyNoise2D( tile + float2( 13.0, 31.0 ) );
	if ( random.x >= chance )
		return float2( 1.0, 0.0 );

	float angleDegrees = 360.0 * random.y;
	if ( stepDegrees > 0.0 )
	{
		stepDegrees = max( stepDegrees, 0.01 );
		float steps = ceil( 360.0 / stepDegrees ) - 1.0;
		angleDegrees = ( 1.0 + floor( random.y * steps ) ) * stepDegrees;
	}

	float2 rotation;
	sincos( radians( angleDegrees ), rotation.y, rotation.x );
	return rotation;
}

float2 SurfaceTileEdgeWeight( float2 fromCenter, float edgeBlend )
{
	return 0.5 * smoothstep( 0.5 - edgeBlend, 0.5, abs( fromCenter ) );
}

float2 TraceSurfaceParallax( Texture2D heightTexture, SamplerState samplerState,
	float2 uv, float2 du, float2 dv, float3 view, float depthInRepeats )
{
	float facing = saturate( abs( view.z ) );
	float footprint = max( length( du ), length( dv ) );
	float strength = depthInRepeats * smoothstep( 0.05, 0.2, facing )
		* ( 1.0 - smoothstep( 0.008, 0.03, footprint ) );
	if ( strength <= 0.0 )
		return uv;

	int steps = (int)lerp( 20.0, 8.0, facing );
	float stepDepth = rcp( (float)steps );
	float2 stepUv = view.xy * ( strength * stepDepth / max( facing, 0.1 ) );
	float2 hitUv = uv;
	float gap = 1.0 - heightTexture.SampleGrad( samplerState, hitUv, du, dv ).b;
	float previousGap = gap;
	float layerDepth = 0.0;

	[loop]
	for ( int step = 0; step < steps && gap > 0.0; step++ )
	{
		previousGap = gap;
		hitUv -= stepUv;
		layerDepth += stepDepth;
		gap = 1.0 - heightTexture.SampleGrad( samplerState, hitUv, du, dv ).b - layerDepth;
	}

	float backtrack = saturate( -gap / max( previousGap - gap, 0.00001 ) );
	return hitUv + stepUv * backtrack;
}

float SurfaceMacroNoise( float3 worldMeters, float sizeMeters )
{
	float2 domain = ( worldMeters.xy + worldMeters.z * float2( 0.37, 0.61 ) ) / max( sizeMeters, 0.5 );
	return 0.75 * Simplex2D( domain + float2( 3.2, 7.4 ) )
		+ 0.25 * Simplex2D( domain * 2.07 + float2( 17.1, 11.9 ) );
}

float g_flSceneSurfaceWetness < Attribute( "ShuraSurfaceWetness" ); Default( 0.0 ); >;
float g_flWetnessResponse < Default( 1.0 ); Range( 0.0, 1.0 ); UiGroup( "Wetness,60/10" ); >;
float g_flWetRoughness < Default( 0.12 ); Range( 0.02, 1.0 ); UiGroup( "Wetness,60/20" ); >;
float g_flWetDarkening < Default( 0.20 ); Range( 0.0, 1.0 ); UiGroup( "Wetness,60/30" ); >;
float g_flWetNormalSmoothing < Default( 0.35 ); Range( 0.0, 1.0 ); UiGroup( "Wetness,60/40" ); >;

float SurfaceWetnessAmount()
{
	return saturate( g_flSceneSurfaceWetness * g_flWetnessResponse );
}

float GroundWetnessAt( float3 worldPosition, float upwardFacing )
{
	float amount = SurfaceWetnessAmount();
	if ( amount <= 0.0 )
		return 0.0;

	float variation = SurfaceMacroNoise( worldPosition / 39.3700787, 1.8 );
	float coverage = smoothstep( -0.75, 0.3, variation );
	return amount * coverage * lerp( 0.35, 1.0, saturate( upwardFacing ) );
}

void ApplySurfaceWetnessParams( inout float3 albedo, inout float roughness, inout float3 normal, float3 baseNormal, float wetness, float wetRoughness, float wetDarkening, float wetNormalSmoothing )
{
	if ( wetness <= 0.0 )
		return;

	albedo *= 1.0 - wetDarkening * wetness;
	// A continuous water film develops after the surface starts to darken.
	float waterFilm = smoothstep( 0.20, 0.68, wetness );
	roughness = lerp( roughness, min( roughness, wetRoughness ), waterFilm );
	normal = normalize( lerp( normal, baseNormal, wetness * wetNormalSmoothing ) );
}

void ApplySurfaceWetness( inout float3 albedo, inout float roughness, inout float3 normal, float3 baseNormal, float wetness )
{
	ApplySurfaceWetnessParams( albedo, roughness, normal, baseNormal, wetness, g_flWetRoughness, g_flWetDarkening, g_flWetNormalSmoothing );
}


#endif
