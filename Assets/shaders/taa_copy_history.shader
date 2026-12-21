// BeforePostProcess history write. Final mode saves the resolved HDR colour.
// Diagnostics reconstruct ColorBuffer on the fixed grid before saving it.
// History alpha records whether the original pixel had background depth.
import sbox.compute.v1;

[Attribute( "TaaResolvedFrame" )]
Texture2D<float4> TaaResolvedFrame;

[Attribute( "ColorBuffer" )]
Texture2D<float4> ColorBuffer;

[Attribute( "DepthChainDownsample" )]
Texture2D<float2> DepthChain;

[Attribute( "CopyResolvedColor" )]
float CopyResolvedColor = 1.0;

[Attribute( "HistoryOut" )]
RWTexture2D<float4> HistoryOut;

[Attribute( "ViewportSize" )]
float2 ViewportSize = float2( 1920.0, 1080.0 );

[Attribute( "CurrentJitterPx" )]
float2 CurrentJitterPx = float2( 0.0, 0.0 );

float3 LoadSource( int2 pixel, int2 maxPixel )
{
	return ColorBuffer.Load( int3( clamp( pixel, int2( 0, 0 ), maxPixel ), 0 ) ).rgb;
}

float3 ReadCurrentColor( int2 pixel )
{
	int2 maxPixel = int2( ViewportSize ) - 1;
	float2 samplePixel = float2( pixel ) + CurrentJitterPx;
	int2 basePixel = int2( floor( samplePixel ) );
	float2 f = frac( samplePixel );
	float3 top = lerp( LoadSource( basePixel, maxPixel ), LoadSource( basePixel + int2( 1, 0 ), maxPixel ), f.x );
	float3 bottom = lerp( LoadSource( basePixel + int2( 0, 1 ), maxPixel ), LoadSource( basePixel + 1, maxPixel ), f.x );
	return max( lerp( top, bottom, f.y ), 0.0 );
}

[numthreads( 8, 8, 1 )]
[shader( "compute" )]
void MainCs( uint3 id : SV_DispatchThreadID )
{
	int2 px = int2( id.xy );
	if ( px.x >= int( ViewportSize.x ) || px.y >= int( ViewportSize.y ) )
		return;

	float3 color = CopyResolvedColor > 0.5
		? TaaResolvedFrame.Load( int3( px, 0 ) ).rgb
		: ReadCurrentColor( px );
	float sky = DepthChain.Load( int3( px, 0 ) ).r <= 0.0 ? 1.0 : 0.0;
	HistoryOut[px] = float4( color, sky );
}
