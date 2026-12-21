// BeforePostProcess HDR resolve. Reads ColorBuffer, HistoryTexture, the view depth
// chain and Motion::Get. Motion and the optional jitter correction use pixels.
// The history is sampled in UVs after a single conversion using its dimensions.
// The sky has no geometry depth. Skip history there until angular reprojection
// can be validated against sky and geometry coverage.
#include "sbox/pass.slangh"

Mode( Forward );

#include "sbox/shared.slangh"

struct VertexInput
{
	float3 vPositionOs : POSITION < Semantic( PosXyz ); >;
	float2 vTexCoord   : TEXCOORD0 < Semantic( LowPrecisionUv ); >;
};

struct PixelInput
{
	float2 vTexCoord : TEXCOORD0;
	#if ( PROGRAM == VFX_PROGRAM_VS )
		float4 vPositionPs : SV_Position;
	#else
		float4 vPositionSs : SV_Position;
	#endif
};

#if ( PROGRAM == VFX_PROGRAM_VS )

	[shader( "vertex" )] PixelInput MainVs( VertexInput input )
	{
		PixelInput o;
		o.vPositionPs = float4( input.vPositionOs.xy, 0.0, 1.0 );
		o.vTexCoord = input.vTexCoord;
		return o;
	}

#endif

#if ( PROGRAM == VFX_PROGRAM_PS )

	#include "sbox/classes/motion.slangh"

	RenderState( CullMode, NONE );
	RenderState( DepthEnable, false );
	RenderState( DepthWriteEnable, false );

	Texture2D<float4> g_tColorBuffer    < Attribute( "ColorBuffer" ); >;
	Texture2D<float4> g_tHistoryTexture < Attribute( "HistoryTexture" ); >;

	SamplerState g_sLinearClamp < Filter( BILINEAR ); AddressU( CLAMP ); AddressV( CLAMP ); >;

	// .xy = ViewportSize, .zw = JitterDeltaPx
	float4 g_vViewportAndJitter < Attribute( "ViewportAndJitter" ); Default4( 1920.0, 1080.0, 0.0, 0.0 ); >;
	float  g_flBlendAlpha       < Attribute( "BlendAlpha" ); Default( 0.08 ); >;
	float  g_flVarianceGamma    < Attribute( "VarianceGamma" ); Default( 1.15 ); >;
	float  g_flDebugMode        < Attribute( "DebugMode" ); Default( 0.0 ); >;

	float Luma( float3 c )
	{
		return dot( max( c, 0.0 ), float3( 0.2126, 0.7152, 0.0722 ) );
	}

	float3 RGBToYCoCg( float3 rgb )
	{
		return float3(
			 0.25 * rgb.r + 0.50 * rgb.g + 0.25 * rgb.b,
			 0.50 * rgb.r                - 0.50 * rgb.b,
			-0.25 * rgb.r + 0.50 * rgb.g - 0.25 * rgb.b
		);
	}

	float3 YCoCgToRGB( float3 ycocg )
	{
		return float3(
			ycocg.x + ycocg.y - ycocg.z,
			ycocg.x           + ycocg.z,
			ycocg.x - ycocg.y - ycocg.z
		);
	}

	float3 ClipAABB( float3 aabbMin, float3 aabbMax, float3 history )
	{
		float3 center  = 0.5 * ( aabbMax + aabbMin );
		float3 extents = 0.5 * ( aabbMax - aabbMin ) + 1e-6;
		float3 offset  = history - center;
		float3 ts      = abs( offset / extents );
		float  maxUnit = max( ts.x, max( ts.y, ts.z ) );

		return ( maxUnit > 1.0 ) ? ( center + offset / maxUnit ) : history;
	}

	float3 SampleHistoryCatmullRom( float2 uv, float2 texSize, float2 invTexSize )
	{
		float2 samplePos = uv * texSize;
		float2 texPos1   = floor( samplePos - 0.5 ) + 0.5;
		float2 f         = samplePos - texPos1;

		float2 w0 = f * ( -0.5 + f * ( 1.0 - 0.5 * f ) );
		float2 w1 = 1.0 + f * f * ( -2.5 + 1.5 * f );
		float2 w2 = f * ( 0.5 + f * ( 2.0 - 1.5 * f ) );
		float2 w3 = f * f * ( -0.5 + 0.5 * f );

		float2 w12      = w1 + w2;
		float2 offset12 = w2 / max( w12, 1e-6 );

		float2 texPos0  = ( texPos1 - 1.0 ) * invTexSize;
		float2 texPos3  = ( texPos1 + 2.0 ) * invTexSize;
		float2 texPos12 = ( texPos1 + offset12 ) * invTexSize;

		float t0 = w12.x * w0.y;
		float t1 = w0.x  * w12.y;
		float t2 = w12.x * w12.y;
		float t3 = w3.x  * w12.y;
		float t4 = w12.x * w3.y;

		float3 result = 0.0;
		result += g_tHistoryTexture.SampleLevel( g_sLinearClamp, float2( texPos12.x, texPos0.y  ), 0 ).rgb * t0;
		result += g_tHistoryTexture.SampleLevel( g_sLinearClamp, float2( texPos0.x,  texPos12.y ), 0 ).rgb * t1;
		result += g_tHistoryTexture.SampleLevel( g_sLinearClamp, float2( texPos12.x, texPos12.y ), 0 ).rgb * t2;
		result += g_tHistoryTexture.SampleLevel( g_sLinearClamp, float2( texPos3.x,  texPos12.y ), 0 ).rgb * t3;
		result += g_tHistoryTexture.SampleLevel( g_sLinearClamp, float2( texPos12.x, texPos3.y  ), 0 ).rgb * t4;

		return max( 0.0, result / ( t0 + t1 + t2 + t3 + t4 ) );
	}

	[shader( "pixel" )] float4 MainPs( PixelInput input ) : SV_Target0
	{
		float2 viewportSize  = max( g_vViewportAndJitter.xy, float2( 1.0, 1.0 ) );
		float2 jitterDeltaPx = g_vViewportAndJitter.zw;
		int2   pixelCoord    = int2( input.vPositionSs.xy );
		int2   vpMax         = int2( viewportSize ) - 1;
		int    debugMode     = int( round( g_flDebugMode ) );

		float2 invSize = 1.0 / viewportSize;
		float2 pixelCenter = float2( pixelCoord ) + 0.5;
		float centerDepth = Depth::GetNormalized( pixelCenter );
		float3 currentRGB = max( g_tColorBuffer.Load( int3( pixelCoord, 0 ) ).rgb, 0.0 );
		if ( debugMode == 3 )
			return float4( centerDepth.xxx, 1.0 );

		if ( centerDepth <= 0.0 )
		{
			if ( debugMode == 5 )
				return float4( 0.0, 0.0, 1.0, 1.0 );
			if ( debugMode == 1 || debugMode == 2 )
				return float4( 0.0, 0.0, 0.0, 1.0 );
			return float4( currentRGB, 1.0 );
		}

		if ( g_flBlendAlpha >= 0.999 && debugMode != 1 && debugMode != 5 )
			return float4( currentRGB, 1.0 );

		// 1. Voisinage 3x3 : moments YCoCg + dilatation de profondeur (Reverse-Z : max = plus proche)
		float3 m1 = 0.0;
		float3 m2 = 0.0;
		float  closestDepth = centerDepth;
		int2   closestCoord = pixelCoord;

		[unroll]
		for ( int y = -1; y <= 1; y++ )
		{
			[unroll]
			for ( int x = -1; x <= 1; x++ )
			{
				int2 sc = clamp( pixelCoord + int2( x, y ), int2( 0, 0 ), vpMax );
				float3 c = ( x == 0 && y == 0 ) ? currentRGB : max( g_tColorBuffer.Load( int3( sc, 0 ) ).rgb, 0.0 );

				float3 ycocg = RGBToYCoCg( c );
				m1 += ycocg;
				m2 += ycocg * ycocg;

				float d = ( x == 0 && y == 0 ) ? centerDepth : Depth::GetNormalized( float2( sc ) + 0.5 );
				if ( d > closestDepth )
				{
					closestDepth = d;
					closestCoord = sc;
				}
			}
		}

		// Use the nearest surface's displacement to reproject the centre sample.
		float2 closestPos   = float2( closestCoord ) + 0.5;
		float2 velocityPx = closestPos - Motion::Get( closestPos ).xy - jitterDeltaPx;
		float2 historyPixel = pixelCenter - velocityPx;
		bool outsideHistory = !all( isfinite( historyPixel ) )
			|| any( historyPixel < 0.5 ) || any( historyPixel > viewportSize - 0.5 );

		if ( debugMode == 1 )
			return float4( all( isfinite( velocityPx ) ) ? saturate( abs( velocityPx ) / 8.0 ) : float2( 1.0, 1.0 ), 0.0, 1.0 );
		if ( debugMode == 5 )
		{
			if ( g_flBlendAlpha >= 0.999 ) return float4( 1.0, 0.5, 0.0, 1.0 );
			if ( outsideHistory ) return float4( 1.0, 0.0, 0.0, 1.0 );
			return float4( 0.0, 1.0, 0.0, 1.0 );
		}
		if ( outsideHistory )
			return float4( currentRGB, 1.0 );

		// 3. Historique Catmull-Rom 5-taps
		float3 historyRGB = SampleHistoryCatmullRom( historyPixel * invSize, viewportSize, invSize );

		// 4. Variance Clipping YCoCg
		float3 mu      = m1 / 9.0;
		float3 sigma   = sqrt( max( 0.0, ( m2 / 9.0 ) - ( mu * mu ) ) );
		float3 aabbMin = mu - g_flVarianceGamma * sigma;
		float3 aabbMax = mu + g_flVarianceGamma * sigma;

		float3 historyYCoCg = RGBToYCoCg( historyRGB );
		float3 clippedYCoCg = ClipAABB( aabbMin, aabbMax, historyYCoCg );
		float3 clippedRGB   = max( 0.0, YCoCgToRGB( clippedYCoCg ) );

		// Debug 2: colour clipping magnitude.
		if ( debugMode == 2 )
		{
			float clipAmt = saturate( length( clippedYCoCg - historyYCoCg ) * 4.0 );
			return float4( clipAmt, 1.0 - clipAmt, 0.0, 1.0 );
		}

		// 5. Mélange pondéré par luminance (Karis) pour stopper le scintillement HDR
		float wCurrent = g_flBlendAlpha / ( 1.0 + Luma( currentRGB ) );
		float wHistory = ( 1.0 - g_flBlendAlpha ) / ( 1.0 + Luma( clippedRGB ) );

		float3 resolvedRGB = ( currentRGB * wCurrent + clippedRGB * wHistory )
		                   / max( wCurrent + wHistory, 1e-6 );

		return float4( resolvedRGB, 1.0 );
	}

#endif
