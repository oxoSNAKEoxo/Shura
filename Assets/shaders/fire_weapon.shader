// fire_weapon: a standalone module, the whole shader for Borealis.Vulkan (docs/reference/borealis-standalone-modules.md).
// HEADER: Description = "Unlit weapon surface with Fresnel and animated texture layers";

#include "sbox/pass.slangh"

Mode( Forward );
Mode( Depth );
#include "sbox/common_features.slangh"
Feature( F_USE_TEXTURE, 0..1, "Emission" );
Feature( F_ADD_TEXTURES, 0..1, "Emission" );
Feature( F_USE_FLICKER, 0..1, "Emission" );
Feature( F_USE_SOURCE_COLOR, 0..1, "Emission" );
Feature( F_LIGHTNING_PALETTE, 0..1, "Emission" );

#include "sbox/shared.slangh"

struct VertexInput
{
	#include "sbox/common_vertex_input.slangh"
};

struct PixelInput
{
	#include "sbox/common_pixel_input.slangh"
};

#if ( PROGRAM == VFX_PROGRAM_VS )
#include "sbox/vertex.slangh"

[shader( "vertex" )] PixelInput MainVs( VertexInput input )
{
	return FinalizeVertex( ProcessVertex( input ) );
}

#endif // VS

#if ( PROGRAM == VFX_PROGRAM_PS )
#include "sbox/pixel.slangh"
#include "fire_palette.hlsl"
#include "lightning_palette.hlsl"

// These choices only affect pixel math and use the same resource layout.
StaticCombo( S_USE_TEXTURE, F_USE_TEXTURE, Sys( ALL ), ShaderConstant() );
StaticCombo( S_ADD_TEXTURES, F_ADD_TEXTURES, Sys( ALL ), ShaderConstant() );
StaticCombo( S_USE_FLICKER, F_USE_FLICKER, Sys( ALL ), ShaderConstant() );
StaticCombo( S_USE_SOURCE_COLOR, F_USE_SOURCE_COLOR, Sys( ALL ), ShaderConstant() );
StaticCombo( S_LIGHTNING_PALETTE, F_LIGHTNING_PALETTE, Sys( ALL ), ShaderConstant() );

CreateInputTexture2D( TexturePattern, Srgb, 8, "", "_pattern", "Textures,10/10", Default( 1 ) );
CreateInputTexture2D( TextureUvNoise, Srgb, 8, "", "_noise", "Textures,10/20", Default( 0 ) );
Texture2D g_tPattern < Channel( RGB, Box( TexturePattern ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;
Texture2D g_tUvNoise < Channel( R, Box( TextureUvNoise ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;
TextureAttribute( RepresentativeTexture, g_tPattern );
SamplerState g_sWrap < Filter( TRILINEAR ); AddressU( WRAP ); AddressV( WRAP ); >;

float g_flEmissionIntensity < Default( 155 ); UiGroup( "Emission,20/10" ); >;
float3 g_vSourceColor < Default3( 1, 1, 1 ); UiGroup( "Emission,20/11" ); >;
float g_flEmissionScale < Default( 0.02 ); Range( 0, 1 ); UiGroup( "Emission,20/20" ); >;
float g_flFresnelExponent < Default( 5 ); Range( 0, 12 ); UiGroup( "Fresnel,30/10" ); >;
float g_flFresnelPower < Default( 2 ); Range( 0, 8 ); UiGroup( "Fresnel,30/20" ); >;
float g_flFlickerSpeed < Default( 4 ); Range( 0, 20 ); UiGroup( "Emission,20/30" ); >;
float2 g_vScale1 < Default2( 0.5, 0.5 ); UiGroup( "Pattern 1,40/10" ); >;
float2 g_vSpeed1 < Default2( 0.264, 0.296 ); UiGroup( "Pattern 1,40/20" ); >;
float g_flGain1 < Default( 5 ); Range( 0, 20 ); UiGroup( "Pattern 1,40/30" ); >;
float g_flPatternExponent < Default( 2 ); Range( 0.01, 8 ); UiGroup( "Pattern 1,40/40" ); >;
float2 g_vScale2 < Default2( 1, 1 ); UiGroup( "Pattern 2,50/10" ); >;
float2 g_vSpeed2 < Default2( -0.434667, 0.653333 ); UiGroup( "Pattern 2,50/20" ); >;
float g_flGain2 < Default( 5 ); Range( 0, 20 ); UiGroup( "Pattern 2,50/30" ); >;
float2 g_vNoiseSpeed < Default2( 1.936374, 1.352328 ); UiGroup( "UV Noise,60/10" ); >;
float g_flNoiseStrength < Default( 0.05 ); Range( 0, 1 ); UiGroup( "UV Noise,60/20" ); >;
float g_flWeaponTime < Attribute( "WeaponTime" ); Default( -1 ); >;

[shader( "pixel" )] float4 MainPs( PixelInput input ) : SV_Target0
{
	float time = g_flWeaponTime >= 0 ? g_flWeaponTime : g_flTime;
	float3 worldPosition = input.vPositionWithOffsetWs + g_vHighPrecisionLightingOffsetWs.xyz;
	float3 view = CalculatePositionToCameraDirWs( worldPosition );
	float facing = saturate( dot( normalize( input.vNormalWs ), view ) );
	float fresnel = lerp( 0.04, 1, pow( 1 - facing, g_flFresnelExponent ) );
	float fresnelWeight = pow( fresnel, g_flFresnelPower );
	float3 source = S_USE_SOURCE_COLOR != 0 ? g_vSourceColor : g_flEmissionIntensity.xxx;
	float3 radiance = source * fresnelWeight;
	float peak = VfxEmissionStrength( source );

	if ( S_USE_TEXTURE != 0 )
	{
		float2 uv = input.vTextureCoords.xy;
		float noise = g_tUvNoise.Sample( g_sWrap, uv * 2 + time * g_vNoiseSpeed ).r * g_flNoiseStrength;
		float3 sample1 = g_tPattern.Sample( g_sWrap, uv * g_vScale1 + time * g_vSpeed1 + noise ).rgb;
		float3 sample2 = g_tPattern.Sample( g_sWrap, uv * g_vScale2 + time * g_vSpeed2 + noise ).rgb;
		float3 layer1 = pow( sample1, g_flPatternExponent ) * g_flGain1;
		float3 layer2 = sample2 * g_flGain2;
		radiance *= S_ADD_TEXTURES != 0 ? layer1 + layer2 : layer1 * layer2;
		peak *= S_ADD_TEXTURES != 0 ? g_flGain1 + g_flGain2 : g_flGain1 * g_flGain2;
	}
	else if ( S_USE_FLICKER != 0 )
	{
		radiance *= abs( sin( time * g_flFlickerSpeed * 6.283185307 ) );
	}

	float emission = VfxEmissionStrength( radiance );
	float signal = emission / max( 0.0001, peak );
	if ( S_LIGHTNING_PALETTE != 0 )
		return float4( LightningRadiance( emission * g_flEmissionScale, sqrt( saturate( signal ) ) ), 1 );
	if ( S_USE_SOURCE_COLOR != 0 )
		return float4( radiance * g_flEmissionScale, 1 );
	return float4( FireRadiance( emission * g_flEmissionScale, signal ), 1 );
}

#endif // PS
