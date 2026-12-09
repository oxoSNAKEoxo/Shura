#ifndef SHURA_LIGHTNING_PALETTE_HLSL
#define SHURA_LIGHTNING_PALETTE_HLSL

#include "vfx_palette.hlsl"

// Inspector colors are in sRGB. Shaders emit in linear HDR.
// The editor generates this block from lightning-palette.vfxpal.
// BEGIN PALETTE VALUES
#define LIGHTNING_LOW_COLOR float3( 1, 0.99318, 0.79535 )
#define LIGHTNING_CORE_COLOR float3( 0.86047, 0.93953, 1 )
#define LIGHTNING_CORE_START 0.7
#define LIGHTNING_CORE_END 0.9
// END PALETTE VALUES

float3 LightningTint( float signal )
{
	return VfxPaletteTint( signal, LIGHTNING_CORE_START, LIGHTNING_CORE_END, LIGHTNING_LOW_COLOR, LIGHTNING_CORE_COLOR );
}

float3 LightningRadiance( float energy, float signal )
{
	return LightningTint( signal ) * VfxVisibleIntensity( energy );
}

#endif
