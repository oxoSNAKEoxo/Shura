#ifndef SHURA_GROUND_WETNESS_H
#define SHURA_GROUND_WETNESS_H

#include "surface_detail.hlsl"

float g_flGroundWetScale < Attribute( "ShuraGroundWetScale" ); Default( 3.2 ); >;
float g_flGroundWetIrregularity < Attribute( "ShuraGroundWetIrregularity" ); Default( 0.65 ); >;
float g_flGroundWetContrast < Attribute( "ShuraGroundWetContrast" ); Default( 0.55 ); >;
float g_flGroundWetCreviceBias < Attribute( "ShuraGroundWetCreviceBias" ); Default( 0.35 ); >;
float g_flGroundWetSeed < Attribute( "ShuraGroundWetSeed" ); Default( 0.0 ); >;
float g_flGroundWetDampCoverage < Attribute( "ShuraGroundWetDampCoverage" ); Default( 0.85 ); >;
float g_flGroundWetPuddleCoverage < Attribute( "ShuraGroundWetPuddleCoverage" ); Default( 0.28 ); >;

float2 GroundWetnessRotate( float2 p, float c, float s )
{
	return float2( p.x * c - p.y * s, p.x * s + p.y * c );
}

float SampleGroundWetnessField( float3 worldPosition )
{
	float2 worldMeters = ( worldPosition.xy + worldPosition.z * float2( 0.37, 0.61 ) ) / 39.3700787;
	float2 seedOffset = float2( g_flGroundWetSeed * 17.31, g_flGroundWetSeed * 29.17 );
	float2 p = worldMeters / max( g_flGroundWetScale, 0.5 ) + seedOffset;

	float2 warp = float2(
		Simplex2D( p * 0.55 + float2( 5.2, 1.3 ) ),
		Simplex2D( GroundWetnessRotate( p * 0.55, 0.80, 0.60 ) + float2( 9.7, 4.1 ) )
	);
	float2 warped = p + warp * ( g_flGroundWetIrregularity * 0.75 );

	float macro = Simplex2D( GroundWetnessRotate( p * 0.28, 0.92, -0.39 ) + float2( 2.1, 8.4 ) );
	float primary = Simplex2D( warped + float2( 3.2, 7.4 ) );
	float secondary = Simplex2D( GroundWetnessRotate( warped * 2.13, 0.54, 0.84 ) + float2( 17.1, 11.9 ) );
	float detail = Simplex2D( GroundWetnessRotate( warped * 4.71, -0.45, 0.89 ) + float2( 23.4, 6.8 ) );

	float combined = macro * 0.38 + primary * 0.34 + secondary * 0.19 + detail * 0.09;
	return saturate( combined * 0.55 + 0.5 );
}

void ApplyGroundWetnessFromField( inout float3 albedo, inout float roughness, inout float3 normal, float3 baseNormal, float field, float upwardFacing, float surfaceHeight )
{
	float amount = SurfaceWetnessAmount();
	if ( amount <= 0.0 )
		return;

	float facing = lerp( 0.35, 1.0, saturate( upwardFacing ) );
	float crevice = ( 0.5 - saturate( surfaceHeight ) ) * g_flGroundWetCreviceBias * 0.6;

	// Broad damp zone: leaves only rare dry patches when DampCoverage is high.
	float dampTarget = saturate( g_flGroundWetDampCoverage * saturate( amount * 1.35 ) );
	float dampThreshold = lerp( 0.92, 0.14, dampTarget );
	float damp = smoothstep( dampThreshold - 0.22, dampThreshold + 0.22, field + crevice * 0.5 ) * amount * facing;

	// Selective glossy puddles: sharper edges and pooling in crevices.
	float puddleTarget = saturate( g_flGroundWetPuddleCoverage * amount );
	float puddleThreshold = lerp( 0.94, 0.26, puddleTarget );
	float halfWidth = lerp( 0.22, 0.035, saturate( g_flGroundWetContrast ) );
	float puddle = smoothstep( puddleThreshold - halfWidth, puddleThreshold + halfWidth, field + crevice * 1.2 ) * saturate( amount * 1.25 ) * facing;
	damp = max( damp, puddle );

	albedo *= 1.0 - g_flWetDarkening * saturate( damp * 0.9 + puddle * 0.35 );

	// Damp stone gets a subtle satin drop; puddles get a mirror-like water film.
	float dampRoughness = lerp( roughness, roughness * 0.72, damp );
	roughness = lerp( dampRoughness, min( dampRoughness, g_flWetRoughness ), puddle );

	float normalFlat = saturate( damp * 0.15 * g_flWetNormalSmoothing + puddle * max( g_flWetNormalSmoothing, 0.72 ) );
	normal = normalize( lerp( normal, baseNormal, normalFlat ) );
}

void ApplyGroundWetness( inout float3 albedo, inout float roughness, inout float3 normal, float3 baseNormal, float3 worldPosition, float upwardFacing, float surfaceHeight )
{
	ApplyGroundWetnessFromField( albedo, roughness, normal, baseNormal, SampleGroundWetnessField( worldPosition ), upwardFacing, surfaceHeight );
}

#endif
