// BeforePostProcess, after taa_copy_history. Reads the unsharpened
// TaaResolvedFrame capture and writes only to the scene framebuffer.
// The five-tap CAS-style filter limits strength and HDR overshoot.
// The contrast response follows the five-tap CAS neighbourhood described by GPUOpen.
#include "sbox/pass.slangh"

Mode( Forward );

#include "sbox/shared.slangh"

struct VertexInput
{
	float3 Position : POSITION < Semantic( PosXyz ); >;
};

struct PixelInput
{
	float4 Position : SV_Position;
};

#if ( PROGRAM == VFX_PROGRAM_VS )
	[shader( "vertex" )] PixelInput MainVs( VertexInput input )
	{
		PixelInput output;
		output.Position = float4( input.Position.xy, 0.0, 1.0 );
		return output;
	}
#endif

#if ( PROGRAM == VFX_PROGRAM_PS )
	RenderState( CullMode, NONE );
	RenderState( DepthEnable, false );
	RenderState( DepthWriteEnable, false );

	Texture2D<float4> ResolvedFrame < Attribute( "TaaResolvedFrame" ); >;
	float CasStrength < Attribute( "CasStrength" ); Default( 0.35 ); >;

	float3 ReadNeighbor( int2 pixel, int2 maxPixel )
	{
		return ResolvedFrame.Load( int3( clamp( pixel, int2( 0, 0 ), maxPixel ), 0 ) ).rgb;
	}

	[shader( "pixel" )] float4 MainPs( PixelInput input ) : SV_Target0
	{
		uint width, height;
		ResolvedFrame.GetDimensions( width, height );
		int2 maxPixel = int2( width, height ) - 1;
		int2 pixel = int2( input.Position.xy );
		float4 center = ResolvedFrame.Load( int3( pixel, 0 ) );
		float3 north = ReadNeighbor( pixel + int2( 0, -1 ), maxPixel );
		float3 south = ReadNeighbor( pixel + int2( 0,  1 ), maxPixel );
		float3 west  = ReadNeighbor( pixel + int2( -1, 0 ), maxPixel );
		float3 east  = ReadNeighbor( pixel + int2(  1, 0 ), maxPixel );

		float3 low = min( center.rgb, min( min( north, south ), min( east, west ) ) );
		float3 high = max( center.rgb, max( max( north, south ), max( east, west ) ) );
		const float3 luma = float3( 0.2126, 0.7152, 0.0722 );
		float highLuma = max( dot( high, luma ), 0.0 );
		float lowLuma = max( dot( low, luma ), 0.0 );
		// In the normalized HDR range, headroom above the local peak is 1/(1+peak).
		float headroom = sqrt( saturate( min( lowLuma, 1.0 ) / max( highLuma, 1e-5 ) ) );
		float strength = clamp( CasStrength, 0.0, 0.5 );
		float weight = -headroom * strength / ( 8.0 - 3.0 * strength );
		float3 sharpened = ( center.rgb + weight * ( north + south + east + west ) ) / ( 1.0 + 4.0 * weight );

		return float4( clamp( sharpened, low, high ), center.a );
	}
#endif
