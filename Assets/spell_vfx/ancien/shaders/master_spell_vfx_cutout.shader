// MasterSpellVfxCutout — Borealis 80/20 Spell VFX Master Shader (1 PSO Vulkan unique)
//
// Rôle :
//   Shader unique Opaque/Cutout (Visibility Buffer) couvrant 80 % du volume visuel
//   des sorts pour les 5 éléments (Mana brut / Arcane, Feu, Eau, Foudre, Corruption)
//   et tous les paliers de CorruptionLevel, avec rendu relativement réaliste :
//   - UV domain warping (distorsion contre-courant sur les langues de feu / remous)
//   - Dégradé 3 tons (BodyColor -> MidColor -> CoreColor) + Fresnel directionnel
//   - Perturbation de normale analytique (ddx/ddy du masque, 0 texture supplémentaire)
//
// Passes concernées :
//   générées automatiquement par sbox.surface.v1 (Depth, Forward, Shadow) avec
//   [Features( FeatureSet.None ), AlphaTest, TwoSided] => CullMode = NONE figé,
//   0 permutation PSO.
//
// Attributs lus :
//   Uniformes Material uniquement (g_tNoiseMask, g_v*, g_fl*).
//   Zéro [Feature], zéro [Specialize], zéro [Attribute] / Scene.RenderAttributes.Set.
//
// Invariants à ne pas casser :
//   - Aucun [Feature] / [Specialize] / [Attribute] : ajouter un élément = créer un .vmat.
//   - Stabilisation analytique CMAA2 : fw = min( fwidth( mask ), 0.25 ) AVANT clip(),
//     largeur de bordure plancher max( EdgeWidth, fw * 1.5 ), atténuation HDR avec fw.
//   - Zéro dithering transparent, zéro réfraction / GrabPass.
//   - Displace() retourne la NOUVELLE position en espace objet (v.Position + offset).
//   - Toutes les lectures de NoiseMask utilisent i.SampleGrad() avec gradients scalés.
//   - AntiAliasedEdgeStrength = 0.0 pour laisser notre clip() stabilisé décider.

import sbox.surface.v1;

[Features( FeatureSet.None ), AlphaTest, TwoSided]
public struct MasterSpellVfxCutout : ISurface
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
		float multiplyMix = saturate( pow( max( primaryMask, 0.0001 ), PatternExponent ) * secondaryMask * LayerGain );
		float mask = lerp( additiveMix, multiplyMix, LayerMultiplyBlend );

		// Analytical CMAA2 cutout stabilization before clip().
		float fw = min( fwidth( mask ), 0.25 );
		float stabilizedMask = lerp( 0.5, mask, saturate( 1.0 - fw * FrequencyDamping ) );
		float tailBias = i.Uv.y * TailErosionBias;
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

		// 3-stop realistic palette ramp modulated by facing/Fresnel (fire_weapon.shader inspired).
		float facing = saturate( dot( o.Normal, i.View ) );
		float rim = lerp( 0.04, 1.0, pow( 1.0 - facing, FresnelPower ) );
		float fresnelTerm = FresnelCoreBoost >= 0.0
			? lerp( 0.0, facing, FresnelCoreBoost )
			: lerp( 0.0, rim, -FresnelCoreBoost );
		float rawEnergy = saturate( mask * 0.85 + fresnelTerm * 0.55 - tailBias * 0.35 );
		float span = max( BlendEnd - BlendStart, 0.001 );
		float rampT = saturate( ( rawEnergy - BlendStart ) / span );
		float midWeight = smoothstep( 0.0, 0.55, rampT );
		float coreWeight = smoothstep( 0.45, 1.0, rampT );

		float3 albedo = lerp( BodyColor, MidColor, midWeight );
		albedo = lerp( albedo, CoreColor, coreWeight );
		albedo = lerp( albedo, EdgeColor, edgeMask * 0.85 );

		float3 emission = BodyColor * SoftKneeHdr( BodyEmissionStrength, 1.0, 4.5 ) * ( 1.0 - midWeight )
			+ MidColor * SoftKneeHdr( MidEmissionStrength, 1.0, 4.5 ) * ( midWeight * ( 1.0 - coreWeight ) )
			+ CoreColor * ( SoftKneeHdr( CoreEmissionStrength, 1.0, 4.5 ) * coreWeight * hdrAtten )
			+ EdgeColor * ( SoftKneeHdr( EdgeEmissionStrength, 1.0, 4.5 ) * edgeMask * hdrAtten );

		// Corruption / Fracture veins (continuous uniform, 0 permutation).
		float veinNorm = max( dot( VeinChannelWeights, 1.0 ), 0.001 );
		float veinSignal = saturate( dot( n1, VeinChannelWeights ) / veinNorm );
		float veinMask = smoothstep( VeinThreshold, 1.0, veinSignal ) * saturate( CorruptionLevel );
		emission += VeinColor * ( SoftKneeHdr( VeinEmissionStrength, 1.0, 4.5 ) * veinMask * hdrAtten );

		o.Albedo = albedo * i.VertexTint.rgb;
		o.Roughness = lerp( BodyRoughness, EdgeRoughness, edgeMask );
		o.Metalness = BodyMetalness * ( 1.0 - edgeMask );
		o.Emission = emission;
		o.Opacity = 1.0;
		o.AlphaTestReference = 0.5;
		o.AntiAliasedEdgeStrength = 0.0;
		o.Fog = true;
	}
}
