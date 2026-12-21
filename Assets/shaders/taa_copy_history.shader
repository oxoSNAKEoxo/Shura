// BeforePostProcess history write. Final mode saves the resolved HDR colour.
// Diagnostics save ColorBuffer so the displayed overlay stays out of history.
// History alpha is 1 for sky and one quarter of raw Reverse-Z depth for geometry.
// Resolve normalizes saved depth in the same viewport range as Motion::Get.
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

[numthreads( 8, 8, 1 )]
[shader( "compute" )]
void MainCs( uint3 id : SV_DispatchThreadID )
{
	int2 px = int2( id.xy );
	if ( px.x >= int( ViewportSize.x ) || px.y >= int( ViewportSize.y ) )
		return;

	float3 color = CopyResolvedColor > 0.5
		? TaaResolvedFrame.Load( int3( px, 0 ) ).rgb
		: ColorBuffer.Load( int3( px, 0 ) ).rgb;
	float depth = DepthChain.Load( int3( px, 0 ) ).r;
	HistoryOut[px] = float4( color, depth > 0.0 ? 0.25 * depth : 1.0 );
}
