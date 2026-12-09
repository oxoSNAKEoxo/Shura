#ifndef SHURA_VFX_PALETTE_HLSL
#define SHURA_VFX_PALETTE_HLSL

float VfxEmissionStrength( float3 source )
{
	return max( source.r, max( source.g, source.b ) );
}

float VfxPaletteBlend( float signal, float start, float end )
{
	return start == end
		? step( start, saturate( signal ) )
		: saturate( (signal - start) / max( 1e-8, end - start ) );
}

float3 VfxPaletteTint( float signal, float start, float end, float3 lowColor, float3 coreColor )
{
	return SrgbGammaToLinear( lerp( lowColor, coreColor, VfxPaletteBlend( signal, start, end ) ) );
}

float VfxVisibleIntensity( float energy, float knee = 1.0, float shoulder = 5.0 )
{
	// Preserve the low range and roll off peaks before tone mapping clips their hue.
	float excess = max( 0, energy - knee );
	return clamp( energy, 0, knee ) + shoulder * excess / (shoulder + excess);
}

float VfxSpriteCoreSignal( float2 uv )
{
	float2 offset = uv * 2 - 1;
	return saturate( 1 - dot( offset, offset ) );
}

float VfxFilteredSpriteCoreSignal( float2 uv, float start, float end )
{
	if ( start == end )
		return VfxSpriteCoreSignal( uv );

	// Average the spatial blend over the pixel, including when a streak is subpixel thin.
	float2 dx = ddx( uv ) * 0.25;
	float2 dy = ddy( uv ) * 0.25;
	float blend = VfxPaletteBlend( VfxSpriteCoreSignal( uv - dx - dy ), start, end )
		+ VfxPaletteBlend( VfxSpriteCoreSignal( uv + dx - dy ), start, end )
		+ VfxPaletteBlend( VfxSpriteCoreSignal( uv - dx + dy ), start, end )
		+ VfxPaletteBlend( VfxSpriteCoreSignal( uv + dx + dy ), start, end );
	return lerp( start, end, blend * 0.25 );
}

#endif
