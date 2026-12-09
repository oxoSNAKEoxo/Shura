#ifndef SHURA_FIRE_PALETTE_HLSL
#define SHURA_FIRE_PALETTE_HLSL

#include "vfx_palette.hlsl"

// Inspector colors are in sRGB. Shaders emit in linear HDR.
// Keep the peak channel near 1 to adjust hue independently of emission strength.
// The editor generates this block from fire-palette.vfxpal.
// BEGIN PALETTE VALUES
#define FIRE_LOW_COLOR float3( 1, 0.23333, 0 )
#define FIRE_CORE_COLOR float3( 1, 0.95659, 0.73953 )
#define FIRE_CORE_START 0.35
#define FIRE_CORE_END 0.9987438
// END PALETTE VALUES

float3 FireRadiance( float energy, float signal )
{
	return VfxPaletteTint( signal, FIRE_CORE_START, FIRE_CORE_END, FIRE_LOW_COLOR, FIRE_CORE_COLOR )
		* VfxVisibleIntensity( energy );
}

#endif
