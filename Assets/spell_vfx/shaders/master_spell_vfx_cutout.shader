// SpellVfxCutoutSurface — Borealis 80/20 Spell VFX Master Shader (1 PSO Vulkan unique)
//
// Role :
//   Single Opaque/Cutout shader (Visibility Buffer) covering the main volume of spells
//   across all 5 elements (Arcane, Fire, Water, Lightning, Corruption) and CorruptionLevel
//   tiers without shader permutations:
//   - Counter-flowing UV domain warping (flames, ripples, viscous ichor)
//   - 3-stop realistic palette ramp (BodyColor -> MidColor -> CoreColor) + Fresnel,
//     interpolated in perceptual sRGB space then converted to linear (matches master_spell_vfx_fire_sprite.shader)
//   - Optional UnlitMix uniform (0 permutation) to eliminate scene lighting tint on emissive fire
//   - Analytical normal perturbation from mask derivatives (zero extra textures)
//   - Non-linear tail erosion (pow(uv.y, 1.6)) for dense incandescent head and torn skirt
//
// Passes :
//   Generated automatically by sbox.surface.v1 (Depth, Forward, Shadow) with
//   [Features( FeatureSet.None ), AlphaTest, TwoSided] => fixed CullMode = NONE,
//   0 PSO permutations.
//
// Attributes read :
//   Material uniforms only (NoiseMask, g_v*, g_fl*).
//   Zero [Feature], zero [Specialize], zero [Attribute] / Scene.RenderAttributes.Set.
//
// Invariants :
//   - No [Feature] / [Specialize] / [Attribute]: new element or variant = new .vmat.
//   - Analytical CMAA2 cutout stabilization: fw = min( fwidth( mask ), 0.25 ) BEFORE clip(),
//     minimum edge width max( EdgeWidth, fw * 1.5 ), HDR attenuation with fw.
//   - Protect every pow() with max( x, 1e-4 ) to prevent NaN black squares in HDR Bloom.
//   - Zero transparent dithering, zero refraction / GrabPass.
//   - Displace() returns the NEW object-space position (v.Position + offset).
//   - Every NoiseMask read uses i.SampleGrad() with scaled gradients.
//   - AntiAliasedEdgeStrength = 0.0 so our stabilized clip() drives the cutout.

import sbox.surface.v1;

[Features( FeatureSet.None ), AlphaTest, TwoSided]
public struct SpellVfxCutoutSurface : ISurface
{
	[Group( "Noise Mask", 10 ), Srgb( false ), TextureAttribute( "RepresentativeTexture" )] Texture2D NoiseMask;
	[Group( "Noise Mask", 10 )] float4 PrimaryChannelWeights = float4( 0, 0, 1, 0 );
	[Group( "Noise Mask", 10 )] float4 SecondaryChannelWeights = float4( 1, 0, 0, 0 );
	[Group( "Noise Mask", 10 ), Range( 0, 1 )] float SecondaryBlend = 0.4;
	[Group( "Noise Mask", 10 ), Range( 0, 1 )] float LayerMultiplyBlend = 0.0;
	[Group( "Noise Mask", 10 ), Range( 0.1, 4 )] float PatternExponent = 0.664;
	[Group( "Noise Mask", 10 ), Range( 0.1, 8 )] float LayerGain = 2.0;

	[Group( "UV Animation", 20 )] float2 PrimaryUvScale = float2( 1, 1 );
	[Group( "UV Animation", 20 )] float2 PrimaryScrollSpeed = float2( 0, -0.85 );
	[Group( "UV Animation", 20 )] float2 SecondaryUvScale = float2( 1.6, 1.3 );
	[Group( "UV Animation", 20 )] float2 SecondaryScrollSpeed = float2( 0.14, -1.35 );
	[Group( "UV Animation", 20 ), Range( 0, 60 )] float TimeQuantizeSteps = 0.0;
	[Group( "UV Animation", 20 ), Range( 0, 0.25 )] float TriplanarScale = 0.0;

	[Group( "Distortion", 25 )] float4 DistortionChannelWeights = float4( 1, 0, 0, 0 );
	[Group( "Distortion", 25 )] float2 DistortionUvScale = float2( 1.4, 1.4 );
	[Group( "Distortion", 25 )] float2 DistortionScrollSpeed = float2( 0.17, -0.45 );
	[Group( "Distortion", 25 ), Range( 0, 0.35 )] float DistortionStrength = 0.08;

	[Group( "Cutout", 30 ), Range( 0, 1 )] float Erosion = 0.28;
	[Group( "Cutout", 30 ), Range( 0, 8 )] float FrequencyDamping = 2.5;
	[Group( "Cutout", 30 ), Range( 0.005, 0.5 )] float EdgeWidth = 0.09;
	[Group( "Cutout", 30 ), Range( 0, 16 )] float EdgeHdrDistanceDamping = 4.0;
	[Group( "Cutout", 30 ), Range( 0, 1 )] float TailErosionBias = 0.0;

	[Group( "Surface", 40 ), Color] float3 BodyColor = float3( 0.06, 0.02, 0.01 );
	[Group( "Surface", 40 ), Range( 0.02, 1 )] float BodyRoughness = 0.72;
	[Group( "Surface", 40 ), Range( 0, 1 )] float BodyMetalness = 0.0;
	[Group( "Surface", 40 ), Range( 0, 4 )] float BodyEmissionStrength = 0.15;
	[Group( "Surface", 40 ), Range( 0, 4 )] float NormalPerturbStrength = 0.0;
	[Group( "Surface", 40 ), Range( 0, 1 )] float UnlitMix = 0.0;

	[Group( "Palette Ramp", 45 ), Color] float3 MidColor = float3( 0.95, 0.20, 0.02 );
	[Group( "Palette Ramp", 45 ), Range( 0, 4 )] float MidEmissionStrength = 0.95;
	[Group( "Palette Ramp", 45 ), Color] float3 CoreColor = float3( 1.0, 0.92, 0.68 );
	[Group( "Palette Ramp", 45 ), Range( 0, 8 )] float CoreEmissionStrength = 1.9;
	[Group( "Palette Ramp", 45 ), Range( 0, 1 )] float BlendStart = 0.28;
	[Group( "Palette Ramp", 45 ), Range( 0, 1 )] float BlendEnd = 0.86;
	[Group( "Palette Ramp", 45 ), Range( 0.2, 8 )] float FresnelPower = 2.0;
	[Group( "Palette Ramp", 45 ), Range( -1, 1 )] float FresnelCoreBoost = 0.45;

	[Group( "Edge", 50 ), Color] float3 EdgeColor = float3( 1.0, 0.48, 0.10 );
	[Group( "Edge", 50 ), Range( 0, 8 )] float EdgeEmissionStrength = 2.1;
	[Group( "Edge", 50 ), Range( 0.02, 1 )] float EdgeRoughness = 0.75;

	[Group( "Corruption & Veins", 60 ), Range( 0, 1 )] float CorruptionLevel = 0.0;
	[Group( "Corruption & Veins", 60 )] float4 VeinChannelWeights = float4( 0, 1, 0, 0 );
	[Group( "Corruption & Veins", 60 ), Color] float3 VeinColor = float3( 0.65, 0.12, 0.22 );
	[Group( "Corruption & Veins", 60 ), Range( 0, 8 )] float VeinEmissionStrength = 1.5;
	[Group( "Corruption & Veins", 60 ), Range( 0.05, 0.99 )] float VeinThreshold = 0.65;

	[Group( "Vertex Offset", 70 ), Range( 0, 16 )] float VertexOffsetAmplitude = 0.0;
	[Group( "Vertex Offset", 70 ), Range( 0.1, 20 )] float VertexOffsetFrequency = 2.0;
	[Group( "Vertex Offset", 70 ), Range( 0, 20 )] float VertexOffsetSpeed = 4.0;

	static float SoftKneeHdr( float energy, float knee, float shoulder )
	{
		float excess = max( 0.0, energy - knee );
		return clamp( energy, 0.0, knee ) + shoulder * excess / ( shoulder + excess );
	}

	static float3 LerpPerceptual( float3 a, float3 b, float t )
	{
		float3 aSrgb = pow( max( a, 1e-4 ), 1.0 / 2.2 );
		float3 bSrgb = pow( max( b, 1e-4 ), 1.0 / 2.2 );
		return pow( max( lerp( aSrgb, bSrgb, saturate( t ) ), 1e-4 ), 2.2 );
	}

	float4 SampleNoiseTriplanar( SurfaceInput i, float3 worldPos, float3 triWeights, float2 uvScale, float2 offset )
	{
		float3 scaledPos = worldPos * TriplanarScale;
		float3 dpdx = ddx( scaledPos );
		float3 dpdy = ddy( scaledPos );

		float2 uvX = scaledPos.yz * uvScale + offset;
		float2 uvY = scaledPos.xz * uvScale + offset;
		float2 uvZ = scaledPos.xy * uvScale + offset;

		float4 tx = i.SampleGrad( NoiseMask, uvX, dpdx.yz * uvScale, dpdy.yz * uvScale );
		float4 ty = i.SampleGrad( NoiseMask, uvY, dpdx.xz * uvScale, dpdy.xz * uvScale );
		float4 tz = i.SampleGrad( NoiseMask, uvZ, dpdx.xy * uvScale, dpdy.xy * uvScale );
		return tx * triWeights.x + ty * triWeights.y + tz * triWeights.z;
	}

	public float3 Displace( VertexSurfaceInput v )
	{
		if ( VertexOffsetAmplitude > 0.0001 )
		{
			float wave = sin( dot( v.Position, float3( 0.11, 0.07, 0.13 ) ) * VertexOffsetFrequency + v.Time * VertexOffsetSpeed );
			float wave2 = cos( dot( v.Position, float3( -0.05, 0.15, 0.09 ) ) * VertexOffsetFrequency * 1.4 - v.Time * VertexOffsetSpeed * 0.8 );
			return v.Position + v.Normal * ( ( wave * 0.65 + wave2 * 0.35 ) * VertexOffsetAmplitude );
		}

		return v.Position;
	}

	public void Evaluate( SurfaceInput i, inout SurfaceOutput o )
	{
		float t = TimeQuantizeSteps > 0.5 ? floor( i.Time * TimeQuantizeSteps ) / TimeQuantizeSteps : i.Time;
		bool useTriplanar = TriplanarScale > 0.0001;
		float3 triWeights = float3( 0, 0, 1 );
		if ( useTriplanar )
		{
			float3 nAbs = pow( max( abs( i.Normal ), 1e-4 ), 4.0 );
			triWeights = nAbs / max( nAbs.x + nAbs.y + nAbs.z, 1e-4 );
		}

		// Counter-flowing domain warping (Shura cascade_fireball_aura inspired).
		float2 distOffset = DistortionScrollSpeed * t;
		float4 distSample = useTriplanar
			? SampleNoiseTriplanar( i, i.Position, triWeights, DistortionUvScale, distOffset )
			: i.SampleGrad( NoiseMask, i.Uv * DistortionUvScale + distOffset, i.UvDdx * DistortionUvScale, i.UvDdy * DistortionUvScale );
		float distNorm = max( dot( DistortionChannelWeights, 1.0 ), 0.001 );
		float distSignal = ( dot( distSample, DistortionChannelWeights ) / distNorm ) * 2.0 - 1.0;
		float2 warp = float2( distSignal * 0.45, distSignal ) * DistortionStrength;

		float2 primaryOffset = PrimaryScrollSpeed * t + warp;
		float2 secondaryOffset = SecondaryScrollSpeed * t - warp * 0.75;

		float4 n1 = useTriplanar
			? SampleNoiseTriplanar( i, i.Position, triWeights, PrimaryUvScale, primaryOffset )
			: i.SampleGrad( NoiseMask, i.Uv * PrimaryUvScale + primaryOffset, i.UvDdx * PrimaryUvScale, i.UvDdy * PrimaryUvScale );
		float4 n2 = useTriplanar
			? SampleNoiseTriplanar( i, i.Position, triWeights, SecondaryUvScale, secondaryOffset )
			: i.SampleGrad( NoiseMask, i.Uv * SecondaryUvScale + secondaryOffset, i.UvDdx * SecondaryUvScale, i.UvDdy * SecondaryUvScale );

		float primaryNorm = max( dot( PrimaryChannelWeights, 1.0 ), 0.001 );
		float secondaryNorm = max( dot( SecondaryChannelWeights, 1.0 ), 0.001 );
		float primaryMask = saturate( dot( n1, PrimaryChannelWeights ) / primaryNorm );
		float secondaryMask = saturate( dot( n2, SecondaryChannelWeights ) / secondaryNorm );
		float additiveMix = lerp( primaryMask, secondaryMask, SecondaryBlend );
		float multiplyMix = saturate( pow( max( primaryMask, 1e-4 ), PatternExponent ) * secondaryMask * LayerGain );
		float mask = lerp( additiveMix, multiplyMix, LayerMultiplyBlend );

		// Analytical CMAA2 cutout stabilization before clip().
		float fw = min( fwidth( mask ), 0.25 );
		float stabilizedMask = lerp( 0.5, mask, saturate( 1.0 - fw * FrequencyDamping ) );
		// Non-linear tail erosion keeps the leading nose (uv.y = 0) dense while shredding the rear skirt (uv.y = 1).
		float tailBias = pow( max( saturate( i.Uv.y ), 1e-4 ), 1.6 ) * TailErosionBias;
		float effectiveCutoff = saturate( Erosion + tailBias + ( 1.0 - i.VertexTint.a ) );
		float distFromCut = stabilizedMask - effectiveCutoff;
		clip( distFromCut );

		float safeEdgeWidth = max( EdgeWidth, fw * 1.5 );
		float edgeMask = 1.0 - smoothstep( 0.0, safeEdgeWidth, distFromCut );
		float hdrAtten = 1.0 / ( 1.0 + fw * EdgeHdrDistanceDamping );

		// Analytical normal perturbation for opaque liquids / viscous surfaces (zero extra texture).
		if ( NormalPerturbStrength > 0.0001 )
		{
			float dMaskX = ddx( mask );
			float dMaskY = ddy( mask );
			float3 perturbed = o.Normal - ( i.TangentU * dMaskX + i.TangentV * dMaskY ) * ( NormalPerturbStrength * 12.0 );
			o.Normal = normalize( perturbed );
		}

		// 3-stop realistic palette ramp modulated by facing/Fresnel.
		float facing = saturate( dot( o.Normal, i.View ) );
		float rim = lerp( 0.04, 1.0, pow( max( 1.0 - facing, 1e-4 ), FresnelPower ) );
		float fresnelTerm = FresnelCoreBoost >= 0.0
			? lerp( 0.0, facing, FresnelCoreBoost )
			: lerp( 0.0, rim, -FresnelCoreBoost );
		float rawEnergy = saturate( mask * 0.85 + fresnelTerm * 0.55 - tailBias * 0.35 );
		float span = max( BlendEnd - BlendStart, 0.001 );
		float rampT = saturate( ( rawEnergy - BlendStart ) / span );
		float midWeight = smoothstep( 0.0, 0.55, rampT );
		float coreWeight = smoothstep( 0.45, 1.0, rampT );

		float3 rampColor = LerpPerceptual( LerpPerceptual( BodyColor, MidColor, midWeight ), CoreColor, coreWeight );
		float3 albedo = LerpPerceptual( rampColor, EdgeColor, edgeMask * 0.85 );

		float bodyMidCoreEnergy = BodyEmissionStrength * ( 1.0 - midWeight )
			+ MidEmissionStrength * ( midWeight * ( 1.0 - coreWeight ) )
			+ CoreEmissionStrength * coreWeight * hdrAtten;
		float3 emission = rampColor * SoftKneeHdr( bodyMidCoreEnergy, 1.0, 5.0 )
			+ EdgeColor * ( SoftKneeHdr( EdgeEmissionStrength, 1.0, 5.0 ) * edgeMask * hdrAtten );

		// Corruption / Fracture veins (continuous uniform, 0 permutation).
		float veinNorm = max( dot( VeinChannelWeights, 1.0 ), 0.001 );
		float veinSignal = saturate( dot( n1, VeinChannelWeights ) / veinNorm );
		float veinMask = smoothstep( VeinThreshold, 1.0, veinSignal ) * saturate( CorruptionLevel );
		emission += VeinColor * ( SoftKneeHdr( VeinEmissionStrength, 1.0, 5.0 ) * veinMask * hdrAtten );

		o.Albedo = lerp( albedo * i.VertexTint.rgb, float3( 0.0, 0.0, 0.0 ), saturate( UnlitMix ) );
		o.Roughness = lerp( BodyRoughness, EdgeRoughness, edgeMask );
		o.Metalness = BodyMetalness * ( 1.0 - edgeMask );
		o.Emission = emission;
		o.Opacity = 1.0;
		o.AlphaTestReference = 0.5;
		o.AntiAliasedEdgeStrength = 0.0;
		o.Fog = true;
	}
}
