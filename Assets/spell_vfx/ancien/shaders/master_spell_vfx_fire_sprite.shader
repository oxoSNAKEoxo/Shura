// master_spell_vfx_fire_sprite — Borealis Shared Zero-Permutation Fire Flipbook Shader
//
// Rôle :
//   Shader additif fixe sans permutation (1 PSO Vulkan unique) partagé par TOUTES les
//   particules flipbook nécessitant le dégradé par pixel cœur blanc-jaune -> bord rouge-orangé
//   identique à Étincelles (Flammes / FireDust, Braises / ExplosionCore, et futurs éléments via .vmat).
//
// Passes concernées :
//   Forward uniquement (translucent=true, DoNotCastShadows=true, CullMode=NONE,
//   DepthFunc=GREATER_EQUAL Reverse-Z, DepthWriteEnable=false, SrcBlend=ONE, DstBlend=INV_SRC_ALPHA).
//   Zéro [Feature], zéro StaticCombo, zéro [Attribute] / Scene.RenderAttributes.Set, zéro réfraction.
//
// Attributs vertex lus (zéro allocation C# dans OnUpdate / Draw) :
//   POSITION  : position monde du sommet
//   TEXCOORD0 : (u, v, particleAlpha, frameCursor [0..15])
//   TEXCOORD1 : (intensityScale, heatBias [0..1], apparentSizeFraction, viewDepth)
//
// Invariants à ne pas casser :
//   - Half-texel clamp sur chaque cellule 4x4 pour éviter tout bleeding entre frames.
//   - Protéger pow() par max( x, 1e-4 ) pour éviter tout NaN / carré noir dans Bloom HDR.
//   - Conserver CameraFadeNear et ApparentSizeFade (équivalents de ParticleSpriteRenderer).
//   - Ajouter un nouvel élément ou type de particule = créer un nouveau .vmat, jamais de StaticCombo.

#include "sbox/pass.slangh"

Mode( Forward );

#define CUSTOM_MATERIAL_INPUTS
#include "sbox/shared.slangh"

struct VertexInput
{
	float3 Position : POSITION < Semantic( PosXyz ); >;
	float4 UvAlphaFrame : TEXCOORD0 < Semantic( LowPrecisionUv ); >;
	float4 ParticleData : TEXCOORD1 < Semantic( LowPrecisionUv1 ); >;
};

struct PixelInput
{
	float4 UvAlphaFrame : TEXCOORD0;
	float4 ParticleData : TEXCOORD1;
	float4 Position : SV_Position;
};

#if ( PROGRAM == VFX_PROGRAM_VS )
[shader( "vertex" )] PixelInput MainVs( VertexInput input )
{
	PixelInput output;
	output.Position = Position3WsToPs( input.Position );
	output.UvAlphaFrame = input.UvAlphaFrame;
	output.ParticleData = input.ParticleData;
	return output;
}
#endif // VS

#if ( PROGRAM == VFX_PROGRAM_PS )

BoolAttribute( translucent, true );
BoolAttribute( DoNotCastShadows, true );
RenderState( CullMode, NONE );
RenderState( DepthEnable, true );
RenderState( DepthFunc, GREATER_EQUAL );
RenderState( DepthWriteEnable, false );
RenderState( BlendEnable, true );
RenderState( SrcBlend, ONE );
RenderState( DstBlend, INV_SRC_ALPHA );

CreateInputTexture2D( TextureAtlas, Linear, 8, "", "_atlas", "Textures,10/10", Default( 1 ) );
Texture2D g_tAtlas < Channel( RGBA, Box( TextureAtlas ), Linear ); OutputFormat( BC7 ); SrgbRead( false ); >;
SamplerState g_sAtlasClamp < Filter( BILINEAR ); AddressU( CLAMP ); AddressV( CLAMP ); >;

float2 g_vGrid < Default2( 4, 4 ); UiGroup( "Flipbook,10/10" ); >;
float g_flEmissionIntensity < Default( 6.5 ); Range( 0, 100 ); UiGroup( "Emission,20/10" ); >;
float g_flMaskPower < Default( 0.75 ); Range( 0.25, 2.5 ); UiGroup( "Emission,20/20" ); >;
float g_flHdrKnee < Default( 1.0 ); Range( 0.1, 8.0 ); UiGroup( "Emission,20/30" ); >;
float g_flHdrShoulder < Default( 5.0 ); Range( 0.1, 16.0 ); UiGroup( "Emission,20/40" ); >;

// Exact Shura linear fire_palette.hlsl endpoints (zero sRGB mismatch)
float3 g_vLowColor < Default3( 1.0, 0.0445, 0.0 ); UiType( Color ); UiGroup( "Palette,30/10" ); >;
float3 g_vCoreColor < Default3( 1.0, 0.905, 0.506 ); UiType( Color ); UiGroup( "Palette,30/20" ); >;
float g_flCoreStart < Default( 0.30 ); Range( 0, 1 ); UiGroup( "Palette,30/30" ); >;
float g_flCoreEnd < Default( 0.92 ); Range( 0, 1 ); UiGroup( "Palette,30/40" ); >;
float g_flRadialBias < Default( 0.45 ); Range( 0, 1 ); UiGroup( "Palette,30/50" ); >;

// Camera guardrails matching ParticleSpriteRenderer (Charter §1)
float g_flCameraFadeNear < Default( 28.0 ); Range( 0, 256 ); UiGroup( "Camera Fade,40/10" ); >;
float g_flApparentSizeFadeMin < Default( 0.38 ); Range( 0.01, 2.0 ); UiGroup( "Camera Fade,40/20" ); >;
float g_flApparentSizeFadeMax < Default( 0.65 ); Range( 0.02, 4.0 ); UiGroup( "Camera Fade,40/30" ); >;

float4 SampleAtlasCell( float2 uv, float frameIndex, float2 grid, float2 halfTexel )
{
	float2 cell = float2( fmod( frameIndex, grid.x ), floor( frameIndex / grid.x ) );
	float2 cellUv = clamp( uv / grid, halfTexel, 1.0 / grid - halfTexel );
	return g_tAtlas.SampleGrad( g_sAtlasClamp, cell / grid + cellUv, ddx( uv ) / grid, ddy( uv ) / grid );
}

float SoftKneeHdr( float energy, float knee, float shoulder )
{
	float excess = max( 0.0, energy - knee );
	return clamp( energy, 0.0, knee ) + shoulder * excess / ( shoulder + excess );
}

[shader( "pixel" )] float4 MainPs( PixelInput input ) : SV_Target0
{
	float2 uv = input.UvAlphaFrame.xy;
	float particleAlpha = saturate( input.UvAlphaFrame.z );
	float cursor = max( 0.0, input.UvAlphaFrame.w );

	float intensityScale = input.ParticleData.x;
	float heatBias = saturate( input.ParticleData.y );
	float apparentFraction = input.ParticleData.z;
	float viewDepth = input.ParticleData.w;

	float2 grid = max( round( g_vGrid ), 1.0 );
	float totalFrames = grid.x * grid.y;
	float frame0 = floor( fmod( cursor, totalFrames ) );
	float frame1 = fmod( frame0 + 1.0, totalFrames );

	uint width, height;
	g_tAtlas.GetDimensions( width, height );
	float2 halfTexel = 0.5 / max( float2( width, height ), 1.0 );

	float4 s0 = SampleAtlasCell( uv, frame0, grid, halfTexel );
	float4 s1 = SampleAtlasCell( uv, frame1, grid, halfTexel );
	float4 tex = lerp( s0, s1, frac( cursor ) );

	float cameraFade = g_flCameraFadeNear > 0.001
		? smoothstep( g_flCameraFadeNear * 0.25, g_flCameraFadeNear, viewDepth )
		: 1.0;
	float apparentFade = 1.0 - smoothstep(
		g_flApparentSizeFadeMin,
		max( g_flApparentSizeFadeMax, g_flApparentSizeFadeMin + 0.001 ),
		apparentFraction );

	float coverage = saturate( tex.a ) * particleAlpha * cameraFade * apparentFade;
	float lum = saturate( tex.g );

	// Core-to-rim gradient: bright center -> yellow-white (CoreColor), cooler edges -> orange-red (LowColor).
	float2 centered = uv * 2.0 - 1.0;
	float radialCore = saturate( 1.0 - dot( centered, centered ) );
	float paletteSignal = saturate( lerp( lum, radialCore * ( 0.45 + 0.55 * lum ), g_flRadialBias ) * ( 0.55 + 0.65 * heatBias ) );
	float blend = saturate( ( paletteSignal - g_flCoreStart ) / max( 1e-4, g_flCoreEnd - g_flCoreStart ) );
	float3 tint = lerp( g_vLowColor, g_vCoreColor, blend );

	float emission = pow( max( lum, 1e-4 ), g_flMaskPower ) * coverage;
	float3 radiance = tint * SoftKneeHdr( g_flEmissionIntensity * intensityScale * emission, g_flHdrKnee, g_flHdrShoulder );

	return float4( radiance, 0.0 );
}

#endif // PS
