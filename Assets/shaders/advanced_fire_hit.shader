// advanced_fire_hit: a standalone module, the whole shader for Borealis.Vulkan (docs/reference/borealis-standalone-modules.md).
// HEADER: Description = "Advanced Magic FX 12 Niagara fire impact";

#include "sbox/pass.slangh"

Mode( Forward );
Feature( F_HIT_SURFACE, 0..3( 0 = "Atlas Sprite", 1 = "Square Dust", 2 = "Atlas Mesh", 3 = "Shockwave" ), "Rendering" );
Feature( F_SHURA_FIRE, 0..1, "Rendering" );

#define CUSTOM_MATERIAL_INPUTS
#include "sbox/shared.slangh"
StaticCombo( S_HIT_SURFACE, F_HIT_SURFACE, Sys( ALL ) );
StaticCombo( S_SHURA_FIRE, F_SHURA_FIRE, Sys( ALL ) );

struct VertexInput
{
	#if S_HIT_SURFACE >= 2
		#include "sbox/common_vertex_input.slangh"
	#else
		float3 Position : POSITION < Semantic( PosXyz ); >;
		float4 UvAlphaGain : TEXCOORD0 < Semantic( LowPrecisionUv ); >;
		float4 Dynamics : TEXCOORD1 < Semantic( LowPrecisionUv1 ); >;
		float4 Color : COLOR0 < Semantic( Color ); >;
	#endif
};

struct PixelInput
{
	#if S_HIT_SURFACE >= 2
		#include "sbox/common_pixel_input.slangh"
	#else
		float4 UvAlphaGain : TEXCOORD0;
		float4 Dynamics : TEXCOORD1;
		float3 Color : COLOR0;
		float4 Position : SV_Position;
	#endif
};

#if ( PROGRAM == VFX_PROGRAM_VS )
#if S_HIT_SURFACE >= 2
	#include "sbox/vertex.slangh"
#endif

[shader( "vertex" )] PixelInput MainVs( VertexInput input )
{
	#if S_HIT_SURFACE >= 2
		return FinalizeVertex( ProcessVertex( input ) );
	#else
		PixelInput output;
		output.Position = Position3WsToPs( input.Position );
		output.UvAlphaGain = input.UvAlphaGain;
		output.Dynamics = input.Dynamics;
		output.Color = input.Color.rgb;
		return output;
	#endif
}

#endif // VS

#if ( PROGRAM == VFX_PROGRAM_PS )
#include "sbox/classes/depth.slangh"
#include "fire_palette.hlsl"

BoolAttribute( translucent, true );
BoolAttribute( DoNotCastShadows, true );
RenderState( CullMode, NONE );
RenderState( DepthEnable, true );
RenderState( DepthFunc, GREATER_EQUAL );
RenderState( DepthWriteEnable, false );
RenderState( BlendEnable, true );
RenderState( SrcBlend, SRC_ALPHA );
RenderState( DstBlend, INV_SRC_ALPHA );

CreateInputTexture2D( TextureAtlas, Linear, 8, "", "_atlas", "Textures,10/10", Default( 0 ) );
CreateInputTexture2D( TextureBase, Linear, 8, "", "_base", "Textures,10/20", Default( 0 ) );
CreateInputTexture2D( TextureNoise, Srgb, 8, "", "_noise", "Textures,10/30", Default( 0 ) );
CreateInputTexture2D( TextureDissolve, Srgb, 8, "", "_dissolve", "Textures,10/40", Default( 0 ) );
CreateInputTexture2D( TextureHighlight, Srgb, 8, "", "_highlight", "Textures,10/50", Default( 0 ) );
Texture2D g_tAtlas < Channel( RGB, Box( TextureAtlas ), Linear ); OutputFormat( BC7 ); SrgbRead( false ); >;
Texture2D g_tBase < Channel( R, Box( TextureBase ), Linear ); OutputFormat( BC7 ); SrgbRead( false ); >;
Texture2D g_tNoise < Channel( R, Box( TextureNoise ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;
Texture2D g_tDissolve < Channel( R, Box( TextureDissolve ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;
Texture2D g_tHighlight < Channel( RGB, Box( TextureHighlight ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;
#if S_SHURA_FIRE
	CreateInputTexture2D( TextureShuraPattern, Srgb, 8, "", "_shura", "Textures,10/60", Default( 1 ) );
	Texture2D g_tShuraPattern < Channel( RGB, Box( TextureShuraPattern ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;
	float g_flShuraEmission < Default( 1 ); Range( 0, 10 ); UiGroup( "Emission,20/10" ); >;
#endif
SamplerState g_sWrap < Filter( TRILINEAR ); AddressU( WRAP ); AddressV( WRAP ); >;
SamplerState g_sClamp < Filter( TRILINEAR ); AddressU( CLAMP ); AddressV( CLAMP ); >;

bool g_bHitUsesDrawTextures < Attribute( "HitUsesDrawTextures" ); Default( 0 ); >;
Texture2D g_tDrawAtlas < Attribute( "HitAtlas" ); SrgbRead( false ); >;
Texture2D g_tDrawShuraPattern < Attribute( "HitShuraPattern" ); SrgbRead( true ); >;
float g_flHitTime < Attribute( "HitTime" ); Default( 0 ); >;
float g_flHitFrame < Attribute( "HitFrame" ); Default( 0 ); >;
float4 g_vHitTint < Attribute( "HitTint" ); Default4( 40, 6.369293, 0, 1 ); >;

float DepthFade( float4 screenPosition )
{
	float depth = Depth::GetNormalized( screenPosition.xy );
	if ( depth <= 0 )
		return 1;
	float here = Depth::Linearize( Depth::Normalize( screenPosition.z ) );
	return saturate( (Depth::Linearize( depth ) - here) * 0.0254 );
}

float AtlasMask( float2 uv, float cursor )
{
	// The source function switches channels at 16 and 32. The core/flare curves reach 31.
	float frame = floor( max( 0, cursor ) );
	float tile = fmod( frame, 16 );
	float2 cell = float2( fmod( tile, 4 ), floor( tile / 4 ) );
	uint width, height;
	if ( g_bHitUsesDrawTextures )
		g_tDrawAtlas.GetDimensions( width, height );
	else
		g_tAtlas.GetDimensions( width, height );
	float2 halfTexel = 0.5 / float2( width, height );
	float2 localUv = clamp( uv * 0.25, halfTexel, 0.25 - halfTexel );
	float2 atlasUv = cell * 0.25 + localUv;
	float2 dx = ddx( uv ) * 0.25;
	float2 dy = ddy( uv ) * 0.25;
	float3 sheet = g_bHitUsesDrawTextures
		? g_tDrawAtlas.SampleGrad( g_sClamp, atlasUv, dx, dy ).rgb
		: g_tAtlas.SampleGrad( g_sClamp, atlasUv, dx, dy ).rgb;
	return cursor > 32 ? sheet.b : (cursor > 16 ? sheet.g : sheet.r);
}

[shader( "pixel" )] float4 MainPs( PixelInput input ) : SV_Target0
{
	#if S_HIT_SURFACE >= 2
		float2 uv = input.vTextureCoords.xy;
		float4 tint = g_vHitTint;
		float cursor = g_flHitFrame;
		float4 screenPosition = input.vPositionSs;
	#else
		float2 uv = input.UvAlphaGain.xy;
		float4 tint = float4( input.Color * input.UvAlphaGain.w, input.UvAlphaGain.z );
		float cursor = input.Dynamics.x;
		float4 screenPosition = input.Position;
	#endif

	#if S_HIT_SURFACE == 1
		float2 offset = abs( uv - 0.5 );
		float diamond = pow( saturate( 1 - 2 * (offset.x + offset.y) ), input.Dynamics.z );
		float mask = 1 - saturate( length( offset ) * 2 );
		float flash = (0.5 + 0.5 * sin( g_flHitTime * input.Dynamics.x * 6.283185307 )) * input.Dynamics.y;
		float opacity = tint.a * diamond * mask * flash;
	#elif S_HIT_SURFACE == 3
		float t = g_flHitTime;
		float noise = g_tNoise.Sample( g_sWrap, uv * float2( 2, 1 ) + float2( 0, t ) ).r;
		#if S_SHURA_FIRE
		float2 patternUv = uv * float2( 4, 2 ) + float2( 0, t ) + noise * 0.1;
		float mask = VfxEmissionStrength( g_tShuraPattern.Sample( g_sWrap, patternUv ).rgb );
		float signal = pow( mask, 0.664 );
		tint.rgb = FireRadiance( VfxEmissionStrength( tint.rgb ) * signal * g_flShuraEmission, signal );
		#else
		float baseMask = g_tBase.Sample( g_sWrap, uv * float2( 1, 2 ) + float2( 0, t ) + noise ).r;
		float red = g_tHighlight.Sample( g_sWrap, uv + t * float2( -0.2, 0.2 ) ).r;
		float blue = g_tHighlight.Sample( g_sWrap, uv + t * float2( 0.2, 0.3 ) ).b;
		float highlight = (red + blue) * red * blue * 50 * 50 * 120;
		tint.rgb = (tint.rgb * pow( baseMask, 0.8 ) + float3( 3, 0.230706, 0 ) * highlight * pow( baseMask, 0.8 )) * baseMask;
		#endif
		float dissolve = sqrt( g_tDissolve.Sample( g_sWrap, uv * float2( 4, 3 ) + t * float2( 0.2, 1.5 ) ).r ) * 0.2;
		float reveal = saturate( (uv.y - 0.3 + dissolve) * 20 );
		float opacity = tint.a * saturate( pow( uv.y, 4 ) * 10 ) * reveal;
	#else
		#if S_SHURA_FIRE
			float pattern = g_bHitUsesDrawTextures
			? g_tDrawShuraPattern.Sample( g_sClamp, uv ).r
			: g_tShuraPattern.Sample( g_sClamp, uv ).r;
			// The source atlas defines the animated footprint of the flare and core.
			float opacity = pow( saturate( tint.a * AtlasMask( uv, cursor ) ), 3 );
			pattern = lerp( 0.5, 1, pattern );
		float signal = pow( pattern, 0.55 );
			tint.rgb = FireRadiance( VfxEmissionStrength( tint.rgb ) * signal * g_flShuraEmission, signal );
		#else
		float opacity = pow( saturate( tint.a * AtlasMask( uv, cursor ) ), 3 );
		#endif
	#endif
	return float4( tint.rgb, saturate( opacity * DepthFade( screenPosition ) ) );
}

#endif // PS
