// water_sprite: a standalone module, the whole shader for Borealis.Vulkan (docs/reference/borealis-standalone-modules.md).
// HEADER: Description = "Water droplet and splash sprites with smooth coverage";

#include "sbox/pass.slangh"

Mode( Forward );
Feature( F_SPLASH_BREAKUP, 0..1, "Water" );

#define CUSTOM_MATERIAL_INPUTS
#include "common/shared.hlsl"
StaticCombo( S_SPLASH_BREAKUP, F_SPLASH_BREAKUP, Sys( ALL ) );

struct VertexInput
{
	float3 Position : POSITION < Semantic( PosXyz ); >;
	float4 UvAlpha : TEXCOORD0 < Semantic( LowPrecisionUv ); >;
	float4 Particle : TEXCOORD1 < Semantic( LowPrecisionUv1 ); >;
};

struct PixelInput
{
	float4 UvAlpha : TEXCOORD0;
	float4 Particle : TEXCOORD1;
	float4 Position : SV_Position;
};

#if ( PROGRAM == VFX_PROGRAM_VS )
[shader( "vertex" )] PixelInput MainVs( VertexInput input )
{
	PixelInput output;
	output.Position = Position3WsToPs( input.Position );
	output.UvAlpha = input.UvAlpha;
	output.Particle = input.Particle;
	return output;
}

#endif // VS

#if ( PROGRAM == VFX_PROGRAM_PS )
#include "common/classes/Depth.hlsl"
#include "water_palette.hlsl"

BoolAttribute( translucent, true );
BoolAttribute( DoNotCastShadows, true );
RenderState( CullMode, NONE );
RenderState( DepthEnable, true );
RenderState( DepthFunc, GREATER_EQUAL );
RenderState( DepthWriteEnable, false );
RenderState( BlendEnable, true );
RenderState( SrcBlend, SRC_ALPHA );
RenderState( DstBlend, INV_SRC_ALPHA );

CreateInputTexture2D( TextureMask, Srgb, 8, "", "_mask", "Textures,10/10", Default( 0 ) );
CreateInputTexture2D( TextureNormal, Linear, 8, "NormalizeNormals", "_normal", "Textures,10/20", Default3( 0.5, 0.5, 1 ) );
Texture2D g_tMask < Channel( R, Box( TextureMask ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;
Texture2D g_tNormal < Channel( RGB, Box( TextureNormal ), Linear ); OutputFormat( BC7 ); SrgbRead( false ); >;
Texture2D g_tScene < Attribute( "SpriteScene" ); SrgbRead( false ); >;
TextureAttribute( RepresentativeTexture, g_tMask );
SamplerState g_sClamp < Filter( BILINEAR ); AddressU( CLAMP ); AddressV( CLAMP ); >;

float3 g_vSpriteColor < Attribute( "SpriteColor" ); Default3( 1.40539, 2.86434, 7.54327 ); >;
float g_flEmissionScale < Default( 1 ); Range( 0, 2 ); UiGroup( "Water,20/10" ); >;
float g_flRefractionPixels < Default( 6 ); Range( 0, 24 ); UiGroup( "Water,20/20" ); >;
float g_flPaletteMaskPeak < Default( 1 ); Range( 0.05, 1 ); UiGroup( "Palette,30/10" ); >;

#if S_SPLASH_BREAKUP
	float g_flFragmentTravel < Default( 0.12 ); Range( 0, 0.14 ); UiGroup( "Breakup,30/10" ); >;

	float3 FragmentHash( float2 cell, float seed )
	{
		float3 h = frac( float3( cell.x, cell.y, cell.x + cell.y ) * float3( 0.1031, 0.1030, 0.0973 )
			+ seed * float3( 0.157, 0.379, 0.731 ) );
		h += dot( h, h.yxz + 33.33 );
		return frac( (h.xxy + h.yxx) * h.zyx );
	}

	float2 SeparateSplash( float2 uv, float seed, float age, float pixelWidth, out float opacity )
	{
		const float cellCount = 5;
		float progress = smoothstep( lerp( 0.07, 0.24, seed ), 0.72, age );
		opacity = 1;
		if ( progress <= 0 || g_flFragmentTravel <= 0 )
			return uv;

		// Bend the seams so large pieces do not look like geometric tiles.
		float2 warped = uv * cellCount + 0.15 * sin( uv.yx * 28 + seed * 11 );
		float2 tile = floor( uv * cellCount );
		float nearest = 100;
		float second = 100;
		float2 travel = 0;
		float fragmentSeed = 0;
		[unroll] for ( int y = -1; y <= 1; ++y )
		{
			[unroll] for ( int x = -1; x <= 1; ++x )
			{
				float2 cell = tile + float2( x, y );
				float3 random = FragmentHash( cell, seed );
				float2 origin = cell + lerp( 0.18, 0.82, random.xy );
				float2 outward = origin / cellCount - 0.5;
				outward *= rsqrt( max( dot( outward, outward ), 0.04 ) );
				float2 drift = (outward * lerp( 0.35, 0.83, random.z ) + (random.xy - 0.5) * 0.2) * (progress * g_flFragmentTravel);
				float2 delta = warped - (origin + drift * cellCount);
				float distance = dot( delta, delta );
				if ( distance < nearest )
				{
					second = nearest;
					nearest = distance;
					travel = drift;
					fragmentSeed = random.z;
				}
				else
				{
					second = min( second, distance );
				}
			}
		}

		float gap = progress * 0.28;
		float difference = second - nearest;
		float seam = smoothstep( gap, gap + max( 0.05, pixelWidth * cellCount ), difference );
		float fragmentFade = 1 - smoothstep( lerp( 0.55, 0.81, fragmentSeed ), 1, age );
		opacity = lerp( 1, seam, progress ) * fragmentFade;
		return uv - travel;
	}
#endif

float2 RefractedPixel( float4 position, float2 uv, float2 tangentNormal, float strength )
{
	// Invert the UV derivatives to project the sprite's tangent normal into screen space.
	float2 dx = ddx( uv );
	float2 dy = ddy( uv );
	float determinant = dx.x * dy.y - dx.y * dy.x;
	float2 alongU = float2( dy.y, -dx.y ) * sign( determinant );
	float2 alongV = float2( -dy.x, dx.x ) * sign( determinant );
	alongU *= rsqrt( max( dot( alongU, alongU ), 1e-12 ) );
	alongV *= rsqrt( max( dot( alongV, alongV ), 1e-12 ) );
	float2 offset = (alongU * tangentNormal.x - alongV * tangentNormal.y) * strength;
	float2 target = position.xy + offset;
	float2 targetUv = target * g_vInvViewportSize.xy;
	if ( any( targetUv <= 0 ) || any( targetUv >= 1 ) )
		return position.xy;

	float targetDepth = Depth::GetNormalized( target );
	float spriteDepth = Depth::Linearize( Depth::Normalize( position.z ) );
	return targetDepth > 0 && Depth::Linearize( targetDepth ) < spriteDepth ? position.xy : target;
}

[shader( "pixel" )] float4 MainPs( PixelInput input ) : SV_Target0
{
	float2 uv = input.UvAlpha.xy;
	float2 sampleUv = uv;
	float fragmentOpacity = 1;
	#if S_SPLASH_BREAKUP
		float pixelWidth = max( length( ddx( uv ) ), length( ddy( uv ) ) );
		sampleUv = SeparateSplash( uv, input.Particle.x, input.Particle.w, pixelWidth, fragmentOpacity );
		float2 toEdge = min( sampleUv, 1 - sampleUv );
		fragmentOpacity *= smoothstep( -0.003, 0.002, min( toEdge.x, toEdge.y ) );
	#endif
	float mask = g_tMask.SampleGrad( g_sClamp, sampleUv, ddx( uv ), ddy( uv ) ).r;
	float alpha = saturate( mask * input.UvAlpha.z );
	float coverage = alpha * saturate( input.Particle.y ) * fragmentOpacity;
	float2 normal = g_tNormal.SampleGrad( g_sClamp, sampleUv, ddx( uv ), ddy( uv ) ).rg * 2 - 1;
	float2 pixel = RefractedPixel( input.Position, uv, normal, alpha * g_flRefractionPixels );
	float3 scene = g_tScene.SampleLevel( g_sClamp, pixel * g_vInvViewportSize.xy, 0 ).rgb;
	float3 light = mask * g_vSpriteColor * (input.Particle.z * g_flEmissionScale);
	float paletteSignal = sqrt( saturate( mask / g_flPaletteMaskPeak ) );
	return float4( scene + WaterRadiance( light, paletteSignal, coverage ), coverage );
}

#endif // PS
