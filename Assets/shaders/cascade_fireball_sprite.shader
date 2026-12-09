// cascade_fireball_sprite: a standalone module, the whole shader for Borealis.Vulkan (docs/reference/borealis-standalone-modules.md).
// HEADER: Description = "Advanced Magic FX 12 Cascade fireball sprite materials";

#include "sbox/pass.slangh"

Mode( Forward );
Feature( F_SMOKE_FLIPBOOK, 0..1, "Rendering" );

#define CUSTOM_MATERIAL_INPUTS
#include "common/shared.hlsl"
StaticCombo( S_SMOKE_FLIPBOOK, F_SMOKE_FLIPBOOK, Sys( ALL ) );

struct VertexInput
{
	float3 Position : POSITION < Semantic( PosXyz ); >;
	float4 UvAlphaGain : TEXCOORD0 < Semantic( LowPrecisionUv ); >;
	float4 Dynamics : TEXCOORD1 < Semantic( LowPrecisionUv1 ); >;
	float4 Color : COLOR0 < Semantic( Color ); >;
};

struct PixelInput
{
	float4 UvAlphaGain : TEXCOORD0;
	float4 Dynamics : TEXCOORD1;
	float3 Color : COLOR0;
	float4 Position : SV_Position;
};

#if ( PROGRAM == VFX_PROGRAM_VS )
[shader( "vertex" )] PixelInput MainVs( VertexInput input )
{
	PixelInput output;
	output.Position = Position3WsToPs( input.Position );
	output.UvAlphaGain = input.UvAlphaGain;
	output.Dynamics = input.Dynamics;
	output.Color = input.Color.rgb;
	return output;
}

#endif // VS

#if ( PROGRAM == VFX_PROGRAM_PS )
#include "common/classes/Depth.hlsl"

BoolAttribute( translucent, true );
BoolAttribute( DoNotCastShadows, true );
RenderState( CullMode, NONE );
RenderState( DepthEnable, true );
RenderState( DepthFunc, GREATER_EQUAL );
RenderState( DepthWriteEnable, false );
RenderState( BlendEnable, true );
RenderState( SrcBlend, SRC_ALPHA );
RenderState( DstBlend, INV_SRC_ALPHA );

CreateInputTexture2D( TextureBase, Srgb, 8, "", "_base", "Textures,10/10", Default( 1 ) );
CreateInputTexture2D( TextureNoise, Srgb, 8, "", "_noise", "Textures,10/20", Default( 0 ) );
CreateInputTexture2D( TextureSmokeAtlas, Linear, 16, "", "_smoke", "Textures,10/30", Default( 0 ) );
Texture2D g_tBase < Channel( RGBA, Box( TextureBase ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;
Texture2D g_tNoise < Channel( RGB, Box( TextureNoise ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;
Texture2D g_tSmokeAtlas < Channel( RGB, Box( TextureSmokeAtlas ), Linear ); OutputFormat( RGBA16161616F ); SrgbRead( false ); >;
SamplerState g_sWrap < Filter( TRILINEAR ); AddressU( WRAP ); AddressV( WRAP ); >;
SamplerState g_sClamp < Filter( TRILINEAR ); AddressU( CLAMP ); AddressV( CLAMP ); >;

float g_flCascadeTime < Attribute( "CascadeTime" ); Default( 0 ); >;
float g_flMaterialMode < Default( 0 ); >;
float g_flSmokeDensity < Default( 4 ); Range( 0, 20 ); UiGroup( "Smoke,20/10" ); >;

float RadialGradient( float2 uv, float radius, float density )
{
	return 1 - pow( saturate( length( uv - 0.5 ) / radius ), density );
}

float IntersectionFade( float4 screenPosition, float distanceCm )
{
	float sceneDepth = Depth::GetNormalized( screenPosition.xy );
	if ( distanceCm <= 0 || sceneDepth <= 0 )
		return 1;
	float particleDepth = Depth::Normalize( screenPosition.z );
	return saturate( (Depth::Linearize( sceneDepth ) - Depth::Linearize( particleDepth )) * 2.54 / distanceCm );
}

#if S_SMOKE_FLIPBOOK
	float3 SampleSmokeFrame( float2 uv, float frame )
	{
		// T_SmokeRise1b has 64 tiles laid out in row order.
		float2 cell = float2( fmod( frame, 8 ), floor( frame / 8 ) );
		return g_tSmokeAtlas.SampleGrad( g_sClamp, (cell + uv) / 8, ddx( uv ) / 8, ddy( uv ) / 8 ).rgb;
	}
#endif

[shader( "pixel" )] float4 MainPs( PixelInput input ) : SV_Target0
{
	float4 dynamic = input.Dynamics;
	float2 uv = input.UvAlphaGain.xy;
	float3 color = input.Color * input.UvAlphaGain.w;
	float alpha = input.UvAlphaGain.z;
	float time = g_flCascadeTime;

	#if S_SMOKE_FLIPBOOK
		float cursor = saturate( dynamic.x ) * 63;
		float frame = floor( cursor );
		float3 smoke = lerp( SampleSmokeFrame( uv, frame ), SampleSmokeFrame( uv, min( frame + 1, 63 ) ), frac( cursor ) );
		float density = dot( smoke, float3( 0.2126, 0.7152, 0.0722 ) ) * g_flSmokeDensity;
		float opacity = (1 - exp( -alpha * density )) * IntersectionFade( input.Position, 50 );
		return float4( smoke, opacity );
	#else
	if ( g_flMaterialMode < 0.5 )
	{
		// MI_ky_primitive2c uses the radial branch of M_ky_primitive.
		float radial = RadialGradient( uv, 0.35, 5 );
		return float4( color * radial, saturate( alpha * radial ) );
	}

	if ( g_flMaterialMode < 1.5 )
	{
		float2 noiseUv = uv * dynamic.zw + time * dynamic.yx;
		float distortion = g_tNoise.Sample( g_sWrap, noiseUv ).g;
		float4 smoke = g_tBase.Sample( g_sWrap, uv + distortion );
		float opacity = alpha * sqrt( smoke.a ) * RadialGradient( uv, 0.45, 0.6 );
		return float4( color * smoke.rgb, saturate( opacity * IntersectionFade( input.Position, 50 ) ) );
	}

	float2 noiseScroll = time * dynamic.x * float2( 0, 0.35 );
	float noise = g_tNoise.Sample( g_sWrap, uv * float2( 0.5, 1 ) + noiseScroll ).r;
	float2 baseUv = uv * float2( 1, 0.5 ) + float2( 0, time * dynamic.w ) + sqrt( noise ) * 0.5;
	float2 subUv = uv * 0.5 + dynamic.yz + noiseScroll;
	float4 mask = g_tBase.Sample( g_sWrap, baseUv ) * g_tBase.Sample( g_sWrap, subUv );
	float radial = RadialGradient( uv, 0.4, 2 ) * 3;
	return float4( color * mask.rgb * radial,
		saturate( alpha * mask.a * radial * 2 * IntersectionFade( input.Position, 100 ) ) );
	#endif
}

#endif // PS
