// BeforePostProcess HDR resolve. Reads ColorBuffer, HistoryTexture, the view depth
// chain and Motion::Get. Accumulates one current raster sample per pixel
// and reprojects into history stored on a fixed pixel grid.
// The history is sampled in UVs after a single conversion using its dimensions.
// History uses Catmull-Rom with five taps. Alpha marks background depth so sky
// samples can fall back to a masked filter at mixed silhouettes.
// Sky reprojects a ray with w=0. Geometry uses the engine's object motion.
// The local motion drives validity and blending. Depth-dilated motion only
// assists foreground reprojection near silhouettes.
// The variance box uses reversible HDR compression. Blend weights operate
// after decoding, with a separate cap for accepted history.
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
	float2 g_vCurrentJitterPx < Attribute( "CurrentJitterPx" ); Default2( 0.0, 0.0 ); >;
	float  g_flBlendAlpha       < Attribute( "BlendAlpha" ); Default( 0.08 ); >;
	float  g_flMovingBlendAlpha < Attribute( "MovingBlendAlpha" ); Default( 0.22 ); >;
	float  g_flForegroundDilation < Attribute( "ForegroundDilation" ); Default( 1.0 ); >;
	float  g_flAccumulateSky    < Attribute( "AccumulateSky" ); Default( 1.0 ); >;
	float  g_flVarianceGamma    < Attribute( "VarianceGamma" ); Default( 1.40 ); >;
	float  g_flCompressHdrClipping < Attribute( "CompressHdrClipping" ); Default( 1.0 ); >;
	float  g_flDebugMode        < Attribute( "DebugMode" ); Default( 0.0 ); >;

	float Luma( float3 c )
	{
		return dot( max( c, 0.0 ), float3( 0.2126, 0.7152, 0.0722 ) );
	}

	float MaxChannel( float3 color )
	{
		return max( color.r, max( color.g, color.b ) );
	}

	float3 EncodeClippingColor( float3 color )
	{
		return color / ( 1.0 + MaxChannel( color ) );
	}

	float3 DecodeClippingColor( float3 color )
	{
		return color / max( 1.0 - MaxChannel( color ), 1e-6 );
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

	float3 SampleHistoryCatmullRom( float2 samplePos, float2 invTexSize, out bool skyOnly )
	{
		float2 texPos1   = floor( samplePos - 0.5 ) + 0.5;
		float2 f         = samplePos - texPos1;
		if ( all( f == 0.0 ) )
		{
			// The cubic kernel reduces to the centre texel at an exact pixel centre.
			float4 texel = g_tHistoryTexture.Load( int3( int2( texPos1 ), 0 ) );
			skyOnly = texel.a >= 0.99999;
			return max( 0.0, texel.rgb );
		}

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

		float4 s0 = g_tHistoryTexture.SampleLevel( g_sLinearClamp, float2( texPos12.x, texPos0.y  ), 0 );
		float4 s1 = g_tHistoryTexture.SampleLevel( g_sLinearClamp, float2( texPos0.x,  texPos12.y ), 0 );
		float4 s2 = g_tHistoryTexture.SampleLevel( g_sLinearClamp, float2( texPos12.x, texPos12.y ), 0 );
		float4 s3 = g_tHistoryTexture.SampleLevel( g_sLinearClamp, float2( texPos3.x,  texPos12.y ), 0 );
		float4 s4 = g_tHistoryTexture.SampleLevel( g_sLinearClamp, float2( texPos12.x, texPos3.y  ), 0 );

		// Check coverage per tap before the signed cubic weights can cancel gaps.
		const float fullSky = 0.99999;
		skyOnly = s2.a >= fullSky
			&& ( t0 == 0.0 || s0.a >= fullSky )
			&& ( t1 == 0.0 || s1.a >= fullSky )
			&& ( t3 == 0.0 || s3.a >= fullSky )
			&& ( t4 == 0.0 || s4.a >= fullSky );

		float3 result = s0.rgb * t0 + s1.rgb * t1 + s2.rgb * t2 + s3.rgb * t3 + s4.rgb * t4;
		return max( 0.0, result / ( t0 + t1 + t2 + t3 + t4 ) );
	}

	float4 ReprojectSky( float2 pixelCenter, float2 invSize )
	{
		float2 ndc = pixelCenter * invSize * float2( 2.0, -2.0 ) + float2( -1.0, 1.0 );
		float4 nearPoint = mul( g_matProjectionToView, float4( ndc, 1.0, 1.0 ) );
		// The engine's previous projection includes the conversion to screen pixels.
		// A direction in view space drops translation, as in ReprojectFromLastFrameSs.
		return mul( g_matCurrFrameViewToPrevFrameProj, float4( nearPoint.xyz, 0.0 ) );
	}

	float4 SampleMaskedSkyHistory( float2 historyPixel, int2 maxPixel )
	{
		float2 texel = historyPixel - 0.5;
		int2 basePixel = int2( floor( texel ) );
		float2 f = frac( texel );
		float4 sum = 0.0;
		[unroll]
		for ( int y = 0; y < 2; y++ )
		{
			[unroll]
			for ( int x = 0; x < 2; x++ )
			{
				int2 p = clamp( basePixel + int2( x, y ), int2( 0, 0 ), maxPixel );
				float4 history = g_tHistoryTexture.Load( int3( p, 0 ) );
				float weight = ( x == 0 ? 1.0 - f.x : f.x ) * ( y == 0 ? 1.0 - f.y : f.y );
				sum += float4( history.rgb, 1.0 ) * weight * history.a;
			}
		}
		return sum;
	}

	bool IsInsideHistory( float2 pixel, float2 size )
	{
		return all( isfinite( pixel ) ) && all( pixel >= 0.5 ) && all( pixel <= size - 0.5 );
	}

	bool IsGeometryHistory( float2 pixel )
	{
		return g_flAccumulateSky < 0.5 || g_tHistoryTexture.Load( int3( int2( pixel ), 0 ) ).a < 0.5;
	}

	float2 SceneVelocity( float2 rasterCenter, float2 previousRasterPixel, float2 jitterDeltaPx )
	{
		float2 velocity = rasterCenter - previousRasterPixel - jitterDeltaPx;
		// Ignore stationary subpixel residue from GPU viewport conversion.
		return all( abs( velocity ) <= ( 1.0 / 32.0 ) ) ? float2( 0.0, 0.0 ) : velocity;
	}

	float CurrentFrameWeight( float3 current, float3 history, float speed )
	{
		// Cap the actual HDR blend, including older scenes with a 0.45 setting.
		const float maxCurrent = 0.25;
		float baseAlpha = clamp( g_flBlendAlpha, 0.0, maxCurrent );
		float motionAlpha = clamp( g_flMovingBlendAlpha, baseAlpha, maxCurrent );
		float response = smoothstep( 1.0, 20.0, speed );
		float currentAlpha = lerp( baseAlpha, motionAlpha, response );

		float wCurrent = currentAlpha / ( 1.0 + Luma( current ) );
		float wHistory = ( 1.0 - currentAlpha ) / ( 1.0 + Luma( history ) );
		float hdrAlpha = wCurrent / max( wCurrent + wHistory, 1e-6 );
		float effectiveAlpha = motionAlpha > baseAlpha
			? lerp( hdrAlpha, max( hdrAlpha, currentAlpha ), response )
			: hdrAlpha;
		return min( effectiveAlpha, maxCurrent );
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
		float2 rasterCenter = pixelCenter + g_vCurrentJitterPx;
		float centerDepth = Depth::GetNormalized( pixelCenter );
		bool sky = g_tDepthChain.Load( int3( pixelCoord, 0 ) ).r <= 0.0;
		float3 currentRGB = max( g_tColorBuffer.Load( int3( pixelCoord, 0 ) ).rgb, 0.0 );
		if ( debugMode == 3 )
			return float4( centerDepth.xxx, 1.0 );

		if ( sky && g_flAccumulateSky < 0.5 )
		{
			if ( debugMode == 5 )
				return float4( 0.0, 0.0, 1.0, 1.0 );
			if ( debugMode == 1 || debugMode == 2 )
				return float4( 0.0, 0.0, 0.0, 1.0 );
			return float4( currentRGB, 1.0 );
		}

		if ( g_flBlendAlpha >= 0.999 && debugMode != 1 && debugMode != 5 )
			return float4( currentRGB, 1.0 );

		// The colour statistics and depth search share taps and keep separate state.
		bool compressHdr = g_flCompressHdrClipping > 0.5;
		float3 m1 = 0.0;
		float3 m2 = 0.0;
		float maxEncodedChannel = 0.0;
		float sampleCount = 0.0;
		float  closestDepth = centerDepth;
		float  farthestDepth = centerDepth;
		int2   closestCoord = pixelCoord;

		[unroll]
		for ( int y = -1; y <= 1; y++ )
		{
			[unroll]
			for ( int x = -1; x <= 1; x++ )
			{
				int2 sc = clamp( pixelCoord + int2( x, y ), int2( 0, 0 ), vpMax );
				if ( sky && g_tDepthChain.Load( int3( sc, 0 ) ).r > 0.0 )
					continue;
				float3 c = ( x == 0 && y == 0 ) ? currentRGB : max( g_tColorBuffer.Load( int3( sc, 0 ) ).rgb, 0.0 );

				float3 clipColor = compressHdr ? EncodeClippingColor( c ) : c;
				float3 ycocg = RGBToYCoCg( clipColor );
				m1 += ycocg;
				m2 += ycocg * ycocg;
				maxEncodedChannel = max( maxEncodedChannel, MaxChannel( clipColor ) );
				sampleCount += 1.0;
				if ( sky )
					continue;

				float d = ( x == 0 && y == 0 ) ? centerDepth : Depth::GetNormalized( float2( sc ) + 0.5 );
				farthestDepth = min( farthestDepth, d );
				if ( d > closestDepth )
				{
					closestDepth = d;
					closestCoord = sc;
				}
			}
		}

		float2 previousRasterPixel;
		bool invalidProjection = false;
		if ( sky )
		{
			float4 previous = ReprojectSky( rasterCenter, invSize );
			invalidProjection = !all( isfinite( previous ) ) || previous.w <= 1e-6;
			previousRasterPixel = previous.xy / max( previous.w, 1e-6 );
		}
		else
		{
			previousRasterPixel = Motion::Get( rasterCenter ).xy;
		}

		float2 sceneVelocityPx = SceneVelocity( rasterCenter, previousRasterPixel, jitterDeltaPx );
		float2 localHistoryPixel = pixelCenter - sceneVelocityPx;
		if ( debugMode == 1 )
			return float4( !invalidProjection && all( isfinite( sceneVelocityPx ) ) ? saturate( abs( sceneVelocityPx ) / 8.0 ) : float2( 1.0, 1.0 ), 0.0, 1.0 );

		bool canReadHistory = g_flBlendAlpha < 0.999 && !invalidProjection
			&& IsInsideHistory( localHistoryPixel, viewportSize );
		float2 historyPixel = localHistoryPixel;
		float3 historyRGB = 0.0;
		if ( canReadHistory )
		{
			if ( !sky )
			{
				canReadHistory = IsGeometryHistory( localHistoryPixel );
				if ( canReadHistory && any( closestCoord != pixelCoord ) )
				{
					float invFrontDepth = rcp( max( closestDepth, 1e-5 ) );
					float edge = smoothstep( 0.025, 0.12, ( closestDepth - farthestDepth ) * invFrontDepth );
					float similarLayer = 1.0 - smoothstep( 0.015, 0.08, ( closestDepth - centerDepth ) * invFrontDepth );
					float dilation = g_flForegroundDilation * edge * similarLayer;
					if ( dilation > 0.0 )
					{
						float2 closestPos = float2( closestCoord ) + 0.5 + g_vCurrentJitterPx;
						float2 dilatedVelocity = SceneVelocity( closestPos, Motion::Get( closestPos ).xy, jitterDeltaPx );
						float2 dilatedPixel = pixelCenter - dilatedVelocity;
						float2 candidate = lerp( localHistoryPixel, dilatedPixel, dilation );
						if ( IsInsideHistory( candidate, viewportSize ) && IsGeometryHistory( candidate ) )
							historyPixel = candidate;
					}
				}
			}

			if ( canReadHistory )
			{
				bool skyOnly;
				historyRGB = SampleHistoryCatmullRom( historyPixel, invSize, skyOnly );
				if ( sky && !skyOnly )
				{
					float4 skyHistory = SampleMaskedSkyHistory( historyPixel, vpMax );
					canReadHistory = skyHistory.a >= 0.5;
					historyRGB = max( skyHistory.rgb / max( skyHistory.a, 0.5 ), 0.0 );
				}
			}
		}

		if ( debugMode == 5 )
		{
			if ( g_flBlendAlpha >= 0.999 ) return float4( 1.0, 0.5, 0.0, 1.0 );
			if ( !canReadHistory ) return float4( 1.0, 0.0, 0.0, 1.0 );
			if ( sky ) return float4( 0.0, 0.6, 1.0, 1.0 );
			return float4( 0.0, 1.0, 0.0, 1.0 );
		}
		if ( !canReadHistory )
			return float4( currentRGB, 1.0 );

		// 4. Variance Clipping YCoCg
		float3 mu      = m1 / sampleCount;
		float3 sigma   = sqrt( max( 0.0, ( m2 / sampleCount ) - ( mu * mu ) ) );
		float3 aabbMin = mu - g_flVarianceGamma * sigma;
		float3 aabbMax = mu + g_flVarianceGamma * sigma;

		float3 historyYCoCg = RGBToYCoCg( compressHdr ? EncodeClippingColor( historyRGB ) : historyRGB );
		float3 clippedYCoCg = ClipAABB( aabbMin, aabbMax, historyYCoCg );
		float3 clippedRGB = max( 0.0, YCoCgToRGB( clippedYCoCg ) );
		if ( compressHdr )
		{
			// A YCoCg box can leave the encoded RGB range. Keep a valid
			// compression denominator without letting it amplify an outlier.
			clippedRGB = DecodeClippingColor( min( clippedRGB, maxEncodedChannel ) );
		}

		// Debug 2: colour clipping magnitude.
		if ( debugMode == 2 )
		{
			float clipAmt = saturate( length( clippedYCoCg - historyYCoCg ) * 4.0 );
			return float4( clipAmt, 1.0 - clipAmt, 0.0, 1.0 );
		}

		float effectiveAlpha = CurrentFrameWeight( currentRGB, clippedRGB, sky ? 0.0 : length( sceneVelocityPx ) );
		float3 resolvedRGB = lerp( clippedRGB, currentRGB, effectiveAlpha );

		return float4( resolvedRGB, 1.0 );
	}

#endif
