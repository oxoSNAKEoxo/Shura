// MasterSpellVfxAdditive — Borealis 80/20 Fixed Additive Mini-Shader (1 PSO Vulkan unique)
//
// Rôle :
//   Mini-shader additif unique sans permutation (autorisé par la Charte §2) pour les
//   finitions sur petite surface : cœurs incandescents internes, courts rubans de traînée
//   et éclats brefs. Interdit sur de gros halos ou sphères couvrant l'écran.
//
// Passes concernées :
//   générées par sbox.surface.v1 avec [Features( FeatureSet.None ), Blend( BlendMode.Additive ), TwoSided].
//   Zéro [Feature], zéro [Specialize], zéro [Attribute], zéro réfraction.

import sbox.surface.v1;

[Features( FeatureSet.None ), Blend( BlendMode.Additive ), TwoSided]
public struct MasterSpellVfxAdditive : ISurface
{
	[Group( "Noise Mask", 10 ), Srgb( false ), TextureAttribute( "RepresentativeTexture" )] Texture2D NoiseMask;
	[Group( "Noise Mask", 10 )] float4 PrimaryChannelWeights = float4( 0, 0, 1, 0 );
	[Group( "Noise Mask", 10 )] float4 SecondaryChannelWeights = float4( 1, 0, 0, 0 );
	[Group( "Noise Mask", 10 ), Range( 0, 1 )] float SecondaryBlend = 0.35;

	[Group( "UV Animation", 20 )] float2 PrimaryUvScale = float2( 1, 1.4 );
	[Group( "UV Animation", 20 )] float2 PrimaryScrollSpeed = float2( 0, -1.25 );
	[Group( "UV Animation", 20 )] float2 SecondaryUvScale = float2( 1.5, 1.8 );
	[Group( "UV Animation", 20 )] float2 SecondaryScrollSpeed = float2( 0.2, -1.9 );
	[Group( "UV Animation", 20 ), Range( 0, 0.3 )] float DistortionStrength = 0.08;

	[Group( "Color", 30 ), Color] float3 LowColor = float3( 1.0, 0.28, 0.03 );
	[Group( "Color", 30 ), Color] float3 CoreColor = float3( 1.0, 0.95, 0.75 );
	[Group( "Color", 30 ), Range( 0, 8 )] float EmissionStrength = 2.4;
	[Group( "Color", 30 ), Range( 0.5, 6 )] float FresnelFadePower = 1.6;
	[Group( "Color", 30 ), Range( 0.2, 6 )] float MaskExponent = 1.4;

	public void Evaluate( SurfaceInput i, inout SurfaceOutput o )
	{
		float2 distUv = i.Uv * 1.3 + float2( 0.15, -0.6 ) * i.Time;
		float dist = i.SampleGrad( NoiseMask, distUv, i.UvDdx * 1.3, i.UvDdy * 1.3 ).r * 2.0 - 1.0;
		float2 warp = float2( dist * 0.4, dist ) * DistortionStrength;

		float2 uv1 = i.Uv * PrimaryUvScale + PrimaryScrollSpeed * i.Time + warp;
		float2 uv2 = i.Uv * SecondaryUvScale + SecondaryScrollSpeed * i.Time - warp * 0.7;

		float4 n1 = i.SampleGrad( NoiseMask, uv1, i.UvDdx * PrimaryUvScale, i.UvDdy * PrimaryUvScale );
		float4 n2 = i.SampleGrad( NoiseMask, uv2, i.UvDdx * SecondaryUvScale, i.UvDdy * SecondaryUvScale );

		float pNorm = max( dot( PrimaryChannelWeights, 1.0 ), 0.001 );
		float sNorm = max( dot( SecondaryChannelWeights, 1.0 ), 0.001 );
		float m1 = saturate( dot( n1, PrimaryChannelWeights ) / pNorm );
		float m2 = saturate( dot( n2, SecondaryChannelWeights ) / sNorm );
		float energy = pow( lerp( m1, m2, SecondaryBlend ), MaskExponent );

		// Soft Fresnel + nose/tail fade so additive inner cores never show hard polygon edges.
		float facing = saturate( dot( o.Normal, i.View ) );
		float fresnelFade = pow( facing, FresnelFadePower );
		float lengthFade = smoothstep( 0.0, 0.18, i.Uv.y ) * smoothstep( 1.0, 0.65, i.Uv.y );
		float alpha = saturate( energy * fresnelFade * lengthFade * i.VertexTint.a );

		float3 color = lerp( LowColor, CoreColor, smoothstep( 0.25, 0.85, energy * facing ) );

		o.Albedo = 0;
		o.Emission = color * ( EmissionStrength * alpha ) * i.VertexTint.rgb;
		o.Opacity = alpha;
		o.Additive = true;
		o.Unlit = true;
		o.Fog = true;
	}
}
