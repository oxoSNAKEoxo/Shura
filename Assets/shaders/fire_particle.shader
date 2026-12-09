// fire_particle: a standalone module, the whole shader for Borealis.Vulkan (docs/reference/borealis-standalone-modules.md).
// HEADER: Description = "Unlit fire particles with animated mask distortion";

#include "sbox/pass.slangh"

Mode( Forward );
Feature( F_ELECTRIC, 0..1, "Rendering" );
Feature( F_SPARK_DISSOLVE, 0..1, "Rendering" );
Feature( F_EMBER, 0..1, "Rendering" );
Feature( F_FLIPBOOK, 0..1, "Rendering" );

#define CUSTOM_MATERIAL_INPUTS
#include "common/shared.hlsl"
StaticCombo( S_ELECTRIC, F_ELECTRIC, Sys( ALL ) );
StaticCombo( S_SPARK_DISSOLVE, F_SPARK_DISSOLVE, Sys( ALL ) );
StaticCombo( S_EMBER, F_EMBER, Sys( ALL ) );
StaticCombo( S_FLIPBOOK, F_FLIPBOOK, Sys( ALL ) );

struct VertexInput
{
	float3 Position : POSITION < Semantic( PosXyz ); >;
	float4 UvAndParticle : TEXCOORD0 < Semantic( LowPrecisionUv ); >;
	float4 ParticleData : TEXCOORD1 < Semantic( LowPrecisionUv1 ); >;
};

struct PixelInput
{
	float4 UvAndParticle : TEXCOORD0;
	float4 ParticleData : TEXCOORD1;
	float4 Position : SV_Position;
};

#if ( PROGRAM == VFX_PROGRAM_VS )
[shader( "vertex" )] PixelInput MainVs( VertexInput input )
{
	PixelInput output;
	output.Position = Position3WsToPs( input.Position );
	output.UvAndParticle = input.UvAndParticle;
	output.ParticleData = input.ParticleData;
	return output;
}

#endif // VS

#if ( PROGRAM == VFX_PROGRAM_PS )
#include "fire_palette.hlsl"

BoolAttribute( translucent, true );
BoolAttribute( DoNotCastShadows, true );
RenderState( CullMode, NONE );
RenderState( DepthEnable, true );
RenderState( DepthFunc, GREATER_EQUAL );

RenderState( DepthWriteEnable, false );
RenderState( BlendEnable, true );
RenderState( SrcBlend, ONE );
RenderState( DstBlend, INV_SRC_ALPHA );

CreateInputTexture2D( TextureMask, Srgb, 8, "", "_mask", "Textures,10/10", Default( 1 ) );
CreateInputTexture2D( TextureNoise, Srgb, 8, "", "_noise", "Textures,10/20", Default( 1 ) );
CreateInputTexture2D( TextureDissolve, Srgb, 8, "", "_dissolve", "Textures,10/30", Default( 1 ) );
CreateInputTexture2D( TextureFlipbook, Srgb, 8, "", "_flipbook", "Flipbook,20/10", Default( 1 ) );
Texture2D g_tMask < Channel( RGB, Box( TextureMask ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;
Texture2D g_tNoise < Channel( RGB, Box( TextureNoise ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;
Texture2D g_tDissolve < Channel( RGB, Box( TextureDissolve ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;
Texture2D g_tFlipbook < Channel( RGBA, Box( TextureFlipbook ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;
SamplerState g_sParticleWrap < Filter( BILINEAR ); AddressU( WRAP ); AddressV( WRAP ); >;
SamplerState g_sParticleClamp < Filter( BILINEAR ); AddressU( CLAMP ); AddressV( CLAMP ); >;

float g_flParticleIntensity < Attribute( "ParticleIntensity" ); Default( 218 ); >;
float g_flParticleTime < Attribute( "ParticleTime" ); Default( -1 ); >;
float g_flParticleFadeBound < Attribute( "ParticleFadeBound" ); Default( 0 ); >;
float g_flParticleOcclusion < Attribute( "ParticleOcclusion" ); Default( 0 ); >;
float g_flDistortion < Default( 0.1 ); Range( 0, 1 ); UiGroup( "Material,10/10" ); >;
float g_flScroll < Default( 0.920214 ); Range( 0, 5 ); UiGroup( "Material,10/20" ); >;
float g_flOpacityGain < Default( 1 ); Range( 0, 200 ); UiGroup( "Material,10/30" ); >;
float g_flEmissionScale < Default( 1 ); Range( 0, 2 ); UiGroup( "Material,10/40" ); >;
float g_flEmissionMaskPower < Default( 0.55 ); Range( 0.25, 1 ); UiGroup( "Material,10/50" ); >;
float g_flWrapMask < Default( 0 ); Range( 0, 1 ); UiGroup( "Material,10/60" ); >;
float g_flStandaloneAlpha < Default( 0 ); Range( 0, 1 ); UiGroup( "Material,10/70" ); >;
float g_flPaletteMaskPower < Default( 0.5 ); Range( 0.125, 1 ); UiGroup( "Palette,30/10" ); >;
float g_flPaletteEdgeFalloff < Default( 0 ); Range( 0, 1 ); UiGroup( "Palette,30/20" ); >;
float2 g_vFlipbookGrid < Default2( 8, 8 ); UiGroup( "Flipbook,20/20" ); >;
float g_flFlipbookRate < Default( 30 ); Range( 1, 120 ); UiGroup( "Flipbook,20/30" ); >;

#if S_FLIPBOOK
	float4 SampleFlipbook( float2 uv, float frame, float2 grid, float2 halfTexel )
	{
		float2 cell = float2( fmod( frame, grid.x ), floor( frame / grid.x ) );
		float2 cellUv = clamp( uv / grid, halfTexel, 1 / grid - halfTexel );
		return g_tFlipbook.SampleGrad( g_sParticleClamp, cell / grid + cellUv, ddx( uv ) / grid, ddy( uv ) / grid );
	}
#endif

[shader( "pixel" )] float4 MainPs( PixelInput input ) : SV_Target0
{
	float2 uv = input.UvAndParticle.xy;
	float particleAlpha = input.UvAndParticle.z;
	float noiseScale = input.UvAndParticle.w;
	float particleTime = g_flParticleTime >= 0 ? g_flParticleTime : g_flTime;
	bool fromEmitter = g_flParticleFadeBound > 0.5;
	if ( g_flStandaloneAlpha > 0 && !fromEmitter )
	{
		particleAlpha = g_flStandaloneAlpha;
		noiseScale = 1;
	}
	float emissionMask;
	float opacity;
	float paletteSignal;
	#if S_ELECTRIC
		float noise = g_tNoise.Sample( g_sParticleWrap, uv * 2 + particleTime * g_flScroll ).r;
		float mask = g_tMask.Sample( g_sParticleClamp, uv + noise * g_flDistortion ).r;
		emissionMask = mask;
		opacity = mask * g_flOpacityGain * particleAlpha * particleAlpha * ( 1 + noise );

		#if S_SPARK_DISSOLVE
			float dissolve = g_tDissolve.Sample( g_sParticleWrap, uv + noiseScale ).r;
			opacity *= 1 + dissolve;
		#endif
	#elif S_FLIPBOOK
		float2 grid = max( round( g_vFlipbookGrid ), 1 );
		float frames = grid.x * grid.y;
		// Impact and Aura already seed an independent noise scale in [0.5, 1.2] for each flame.
		float phase = fromEmitter ? saturate( (noiseScale - 0.5) / 0.7 ) * frames : 0;
		float seconds = fromEmitter ? input.ParticleData.w : particleTime;
		float cursor = fmod( seconds * g_flFlipbookRate + phase, frames );
		float frame = floor( cursor );
		uint width, height;
		g_tFlipbook.GetDimensions( width, height );
		float2 halfTexel = 0.5 / float2( width, height );
		float4 sprite = lerp( SampleFlipbook( uv, frame, grid, halfTexel ),
			SampleFlipbook( uv, fmod( frame + 1, frames ), grid, halfTexel ), frac( cursor ) );
		emissionMask = dot( sprite.rgb, float3( 0.2126, 0.7152, 0.0722 ) );
		opacity = sprite.a * saturate( g_flOpacityGain * particleAlpha );
		// The flipbook already carries its painted silhouette in alpha.
		paletteSignal = sprite.a;
	#else
		float2 noiseUv = uv * noiseScale + float2( 0, particleTime * g_flScroll );
		float2 noise = g_tNoise.Sample( g_sParticleWrap, noiseUv ).gr;
		float distortion = input.ParticleData.x > 0 ? input.ParticleData.x : g_flDistortion;
		float2 maskUv = uv + noise * distortion;
		float fire = g_flWrapMask > 0.5
			? g_tMask.Sample( g_sParticleWrap, maskUv ).r
			: g_tMask.Sample( g_sParticleClamp, maskUv ).r;
		emissionMask = fire * noise.y;
		opacity = emissionMask * particleAlpha * g_flOpacityGain;
		// Follow the distorted silhouette, before the emission noise and particle fade.
		float edgeFalloff = lerp( 1, VfxSpriteCoreSignal( uv ), g_flPaletteEdgeFalloff );
		paletteSignal = pow( fire, g_flPaletteMaskPower ) * edgeFalloff;
	#endif

	float fade = fromEmitter ? input.ParticleData.y : 1;
	float coverage = saturate( opacity ) * saturate( fade );
	float emission = pow( emissionMask, g_flEmissionMaskPower ) * coverage;
	#if S_ELECTRIC && S_SPARK_DISSOLVE
		paletteSignal = VfxFilteredSpriteCoreSignal( uv, FIRE_CORE_START, FIRE_CORE_END );
	#elif S_ELECTRIC
		paletteSignal = emission;
	#endif
	float3 radiance = FireRadiance( g_flParticleIntensity * g_flEmissionScale * emission, paletteSignal );
	#if S_EMBER
		return float4( radiance, 0 );
	#endif
	// Emissive particles add light. The dark embers use the same coverage to darken the background.
	return float4( radiance, coverage * g_flParticleOcclusion );
}

#endif // PS
