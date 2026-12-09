#ifndef SHURA_WATER_PALETTE_HLSL
#define SHURA_WATER_PALETTE_HLSL

#include "vfx_palette.hlsl"

// Inspector emission colors are in sRGB. The surface keeps its authored linear albedo.
// The editor generates this block from water-palette.vfxpal.
// BEGIN PALETTE VALUES
#define WATER_LOW_COLOR float3( 0.67907, 0.76368, 1 )
#define WATER_CORE_COLOR float3( 0.46572, 0.56675, 0.85581 )
#define WATER_CORE_START 0.1
#define WATER_CORE_END 0.75
#define WATER_SURFACE_FACE_COLOR float3( 0.00387, 0.00521, 0.00337 )
#define WATER_SURFACE_EDGE_COLOR float3( 0.04167, 0.04167, 0.04167 )
// END PALETTE VALUES

float3 WaterRadiance( float3 source, float signal, float opacity )
{
	float3 tint = VfxPaletteTint( signal, WATER_CORE_START, WATER_CORE_END, WATER_LOW_COLOR, WATER_CORE_COLOR );
	// Return straight-alpha radiance with the shoulder applied to the visible contribution.
	float energy = VfxEmissionStrength( source ) * opacity;
	return tint * (VfxVisibleIntensity( energy ) / max( 0.0001, opacity ));
}

#endif
