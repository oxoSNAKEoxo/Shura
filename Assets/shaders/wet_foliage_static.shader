// wet_foliage_static: standalone Borealis module for static foliage (no vertex animation -> full Hi-Z + meshlet culling,
// no DithersLodFade -> clean 1-frame LOD switch without MSAA black-pixel cross-fade artifacts).

// Forward and Depth must test identical masks. Never blend or move vertices.
// Material-only controls, no new scene attributes. Existing scene inputs:
// ShuraSurfaceWetness, ShuraFoliageWetnessOverride, ShuraFoliageWetnessResponse,
// ShuraFoliageWetRoughness, ShuraFoliageWetDarkening, ShuraFoliageWetNormalSmoothing,
// ShuraShadowFadeStart, ShuraShadowFadeEnd, ShuraShadowUnshadowedDiffuse, ShuraGlobalSpecFillEnabled.
#include "sbox/pass.slangh"

Mode( Forward );
Mode( Depth, S_MODE_DEPTH );

#include "sbox/features.slangh"

Feature( F_USE_ALPHA_TEST, 0..1, "Rendering" );
Feature( F_TRANSMISSIVE, 0..1, "Rendering" );
Feature( F_GRAZING_FADE, 0..1, "Rendering" );
Feature( F_RENDER_BACKFACES, 0..1, "Rendering" );

StaticCombo( S_ALPHA_TEST, F_USE_ALPHA_TEST, Sys( ALL ) );
StaticCombo( S_RENDER_BACKFACES, F_RENDER_BACKFACES, Sys( ALL ) );
StaticCombo( S_TRANSMISSIVE, F_TRANSMISSIVE, Sys( ALL ) );
StaticCombo( S_GRAZING_FADE, F_GRAZING_FADE, Sys( ALL ) );

#define CUSTOM_MATERIAL_INPUTS
#define S_TWO_LOBE_SPECULAR 1
#define PS_INPUT_HAS_TANGENT_BASIS 1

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
	#include "sbox/utils/normal.slangh"

	CreateInputTexture2D( TextureColor, Srgb, 8, "", "_color", "Material,10/10", Default3( 1.0, 1.0, 1.0 ) );
	CreateInputTexture2D( TextureTranslucency, Linear, 8, "", "_trans", "Material,10/15", Default( 1.0 ) );
	CreateInputTexture2D( TextureNormal, Linear, 8, "NormalizeNormals", "_normal", "Material,10/20", Default3( 0.5, 0.5, 1.0 ) );
	CreateInputTexture2D( TextureRoughness, Linear, 8, "", "_rough", "Material,10/30", Default( 0.5 ) );
	CreateInputTexture2D( TextureMetalness, Linear, 8, "", "_metal", "Material,10/35", Default( 0.0 ) );
	CreateInputTexture2D( TextureAmbientOcclusion, Linear, 8, "", "_ao", "Material,10/40", Default( 1.0 ) );
	CreateInputTexture2D( TextureTransmissiveColor, Srgb, 8, "", "_transcolor", "Material,10/60", Default3( 1.0, 1.0, 1.0 ) );

	Texture2D g_tColor < Channel( RGB, Box( TextureColor ), Srgb ); Channel( A, Box( TextureTranslucency ), Linear ); OutputFormat( BC7 ); SrgbRead( true ); >;
	Texture2D g_tNormal < Channel( RGB, Box( TextureNormal ), Linear ); OutputFormat( BC7 ); SrgbRead( false ); >;
	Texture2D g_tRma < Channel( R, Box( TextureRoughness ), Linear ); Channel( G, Box( TextureMetalness ), Linear ); Channel( B, Box( TextureAmbientOcclusion ), Linear ); OutputFormat( BC7 ); SrgbRead( false ); >;
	Texture2D g_tTransmissiveColor < Channel( RGB, Box( TextureTransmissiveColor ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;

	TextureAttribute( RepresentativeTexture, g_tColor );
	TextureAttribute( LightSim_DiffuseAlbedoTexture, g_tColor );
	BoolAttribute( SupportsMappingDimensions, true );

	SamplerState g_sFoliage < Filter( ANISOTROPIC ); MaxAniso( 8 ); AddressU( WRAP ); AddressV( WRAP ); >;

	float3 g_flTintColor < Default3( 1.0, 1.0, 1.0 ); UiType( Color ); UiGroup( "Material,10/90" ); >;

	float g_flWrapAmount < Default( 0.5 ); Range( 0.0, 1.0 ); UiGroup( "Foliage" ); >;
	float g_flWrapStrength < Default( 0.3 ); Range( 0.0, 1.0 ); UiGroup( "Foliage" ); >;
	float g_flRimStrength < Default( 0.0 ); Range( 0.0, 2.0 ); UiGroup( "Foliage" ); >;
	float g_flRimPower < Default( 4.0 ); Range( 1.0, 8.0 ); UiGroup( "Foliage" ); >;
	float g_flAmbientBoost < Default( 0.0 ); Range( 0.0, 0.5 ); UiGroup( "Foliage" ); >;
	float g_flDetailFadeDistance < Default( 500.0 ); Range( 100.0, 2000.0 ); UiGroup( "Foliage" ); >;
	float g_flMinRoughness < Default( 0.5 ); Range( 0.0, 1.0 ); UiGroup( "Foliage" ); >;
	float g_flNormalVariation < Default( 0.1 ); Range( 0.0, 0.5 ); UiGroup( "Foliage" ); >;
	float g_flGrassNormalUp < Default( 0.0 ); Range( 0.0, 1.0 ); UiGroup( "Foliage" ); >;
	float g_flSpecularOcclusion < Default( 0.0 ); Range( 0.0, 1.0 ); UiGroup( "Foliage" ); >;

	float g_flClutterFadeStart < Default( 0.0 ); Range( 0.0, 20000.0 ); UiGroup( "Distance Fade" ); >;
	float g_flClutterFadeEnd < Default( 0.0 ); Range( 0.0, 20000.0 ); UiGroup( "Distance Fade" ); >;

	float g_flWetnessResponse < Default( 1.0 ); Range( 0.0, 1.0 ); UiGroup( "Wetness,60/10" ); >;
	float g_flWetRoughness < Default( 0.12 ); Range( 0.02, 1.0 ); UiGroup( "Wetness,60/20" ); >;
	float g_flWetDarkening < Default( 0.20 ); Range( 0.0, 1.0 ); UiGroup( "Wetness,60/30" ); >;
	float g_flWetNormalSmoothing < Default( 0.35 ); Range( 0.0, 1.0 ); UiGroup( "Wetness,60/40" ); >;

	float g_flTransmissionScale < Default( 1.0 ); Range( 0.0, 10.0 ); UiGroup( "Transmissive" ); >;

	// 1 is the original sampling footprint. Keep this local to the material.
	float g_flMaskFootprint < Default( 1.0 ); Range( 1.0, 2.0 ); UiGroup( "Alpha Test" ); >;
	float g_flAlphaDistanceStart < Default( 500.0 ); Range( 0.0, 5000.0 ); UiGroup( "Alpha Test" ); >;
	float g_flAlphaDistanceEnd < Default( 2000.0 ); Range( 0.0, 10000.0 ); UiGroup( "Alpha Test" ); >;

	float g_flGrazingFadeStart < Default( 0.5 ); Range( 0.0, 1.0 ); UiGroup( "Grazing Fade" ); >;
	float g_flGrazingFadeEnd < Default( 0.1 ); Range( 0.0, 1.0 ); UiGroup( "Grazing Fade" ); >;

	float g_flSceneSurfaceWetness < Attribute( "ShuraSurfaceWetness" ); Default( 0.0 ); >;
	float g_flFoliageWetnessOverride < Attribute( "ShuraFoliageWetnessOverride" ); Default( 0.0 ); >;
	float g_flFoliageWetnessResponse < Attribute( "ShuraFoliageWetnessResponse" ); Default( 1.0 ); >;
	float g_flFoliageWetRoughness < Attribute( "ShuraFoliageWetRoughness" ); Default( 0.12 ); >;
	float g_flFoliageWetDarkening < Attribute( "ShuraFoliageWetDarkening" ); Default( 0.20 ); >;
	float g_flFoliageWetNormalSmoothing < Attribute( "ShuraFoliageWetNormalSmoothing" ); Default( 0.35 ); >;
	float g_flShadowFadeStart < Attribute( "ShuraShadowFadeStart" ); Default( 0.0 ); >;
	float g_flShadowFadeEnd < Attribute( "ShuraShadowFadeEnd" ); Default( 0.0 ); >;
	float g_flShadowUnshadowedDiffuse < Attribute( "ShuraShadowUnshadowedDiffuse" ); Default( 0.55 ); >;
	float g_flGlobalSpecFillEnabled < Attribute( "ShuraGlobalSpecFillEnabled" ); Default( 0.0 ); >;

	[shader( "pixel" )] float4 MainPs( PixelInput input ) : SV_Target0
	{
		float2 uv = input.vTextureCoords.xy;
		float4 color = g_tColor.Sample( g_sFoliage, uv );

		float2 colorTexSize = float2( TextureDimensions2DS( g_tColor, 0 ) );
		float2 colorTexels = uv * colorTexSize;
		float2 colorDx = ddx( colorTexels );
		float2 colorDy = ddy( colorTexels );
		float flColorMip = max( 0.0, 0.5 * log2( max( max( dot( colorDx, colorDx ), dot( colorDy, colorDy ) ), 1e-8 ) ) );

		float viewDist = length( input.vPositionWithOffsetWs.xyz );
		float horizDist = length( input.vPositionWithOffsetWs.xy );
		bool isOrtho = g_matViewToProjection[3].w != 0.0;

		float opacity = color.a;

		#if ( S_ALPHA_TEST )
			float alphaRef = g_flAlphaTestReference;
			float distT = saturate( ( viewDist - g_flAlphaDistanceStart ) / max( g_flAlphaDistanceEnd - g_flAlphaDistanceStart, 0.001 ) );
			// Widen the anisotropic footprint only while minifying. Preserve the
			// original gradients for colour, normals and Borealis mip compensation.
			// A second alpha threshold or distance correction thins out fine masks.
			if ( g_nMSAASampleCount == 1 && !isOrtho && g_flMaskFootprint > 1.0 )
			{
				float scale = lerp( 1.0, g_flMaskFootprint, saturate( flColorMip * 0.5 ) );
				opacity = g_tColor.SampleGrad( g_sFoliage, uv, ddx( uv ) * scale, ddy( uv ) * scale ).a;
			}
			opacity *= alphaRef / max( lerp( alphaRef, 0.1, distT ), 0.001 );
		#else
			float alphaRef = 0.5;
		#endif

		if ( g_flClutterFadeEnd > g_flClutterFadeStart )
		{
			float fade = saturate( ( g_flClutterFadeEnd - horizDist ) / max( g_flClutterFadeEnd - g_flClutterFadeStart, 1.0 ) );
			if ( g_nMSAASampleCount > 1 )
			{
				opacity *= fade;
			}
			else
			{
				float dither = frac( 52.9829189 * frac( dot( input.vPositionSs.xy, float2( 0.06711056, 0.00583715 ) ) ) );
				if ( fade <= dither )
					discard;
			}
		}

		if ( isOrtho && g_flShadowFadeEnd > g_flShadowFadeStart )
		{
			float shadowFade = saturate( ( g_flShadowFadeEnd - horizDist ) / max( g_flShadowFadeEnd - g_flShadowFadeStart, 1.0 ) );
			float dither = frac( 52.9829189 * frac( dot( input.vPositionSs.xy, float2( 0.06711056, 0.00583715 ) ) ) );
			if ( shadowFade <= dither )
				discard;
		}

		float adjustedAlpha = opacity;
		#if ( S_ALPHA_TEST )
			float edgeStrength = g_flAntiAliasedEdgeStrength * saturate( 1.0 - flColorMip * 0.35 );
			adjustedAlpha = AdjustOpacityForAlphaToCoverage( opacity, alphaRef, edgeStrength, uv, colorTexSize );
			clip( min( opacity - 1.0 / 255.0, adjustedAlpha - 0.000001 ) );
		#endif

		#if ( S_GRAZING_FADE )
			float3 faceNormal = normalize( cross( ddx( input.vPositionWithOffsetWs.xyz ), ddy( input.vPositionWithOffsetWs.xyz ) ) );
			float3 viewDirPre = normalize( -input.vPositionWithOffsetWs.xyz );
			float grazingCov = saturate( ( abs( dot( faceNormal, viewDirPre ) ) - g_flGrazingFadeEnd ) / max( g_flGrazingFadeStart - g_flGrazingFadeEnd, 0.001 ) );
			bool spread = ( S_ALPHA_TEST != 0 ) && g_nMSAASampleCount > 1;
			if ( grazingCov < 1.0 )
				clip( grazingCov - ( spread ? 1.0 / 255.0 : 0.5 ) );
			if ( spread )
				adjustedAlpha *= grazingCov;
		#endif

		#if ( S_MODE_DEPTH )
			return float4( 0.0, 0.0, 0.0, adjustedAlpha );
		#endif

		float4 normalSample = g_tNormal.Sample( g_sFoliage, uv );
		float4 rmaSample = g_tRma.Sample( g_sFoliage, uv );

		Material m = Material::Init( input.vPositionWithOffsetWs.xyz, input.vPositionSs );
		float3 vGeomNormal = input.vNormalWs.xyz;
		#if ( S_RENDER_BACKFACES )
			vGeomNormal *= ( input.face ? 1.0 : -1.0 );
		#else
			vGeomNormal *= ( input.face ? 1.0 : -1.0 );
		#endif
		m.GeometricNormal = NormalizeSafe( vGeomNormal );
		m.WorldTangentU = input.vTangentUWs;
		m.WorldTangentV = input.vTangentVWs;
		m.LightmapUV = input.vLightmapUV;
		m.TextureCoords = uv;

		m.Albedo = color.rgb * g_flTintColor * input.vVertexColor.rgb;
		m.Opacity = adjustedAlpha;
		m.Metalness = rmaSample.g;
		m.AmbientOcclusion = rmaSample.b;
		m.TintMask = normalSample.a;

		// Keep primary roughness >= 0.51 so SSR tile classification skips foliage while two-lobe specular preserves wet highlights.
		float baseRoughness = max( rmaSample.r, max( g_flMinRoughness, 0.51 ) );
		m.Roughness = baseRoughness;

		float3 normalTs = DecodeNormal( normalSample.xyz );
		float normalMipFade = saturate( flColorMip * 0.30 );
		normalTs = normalize( lerp( normalTs, float3( 0.0, 0.0, 1.0 ), normalMipFade ) );
		m.Normal = TransformNormal( normalTs, m.GeometricNormal, m.WorldTangentU, m.WorldTangentV );
		m.Normal = normalize( lerp( m.Normal, float3( 0.0, 0.0, 1.0 ), g_flGrassNormalUp ) );

		if ( g_flNormalVariation > 0.0 )
		{
			float2 cell = floor( uv * 2.0 );
			float angle = frac( sin( dot( cell, float2( 12.9898, 78.233 ) ) ) * 43758.5453 ) * 6.283;
			m.Normal = normalize( m.Normal + m.WorldTangentU * cos( angle ) * g_flNormalVariation + m.WorldTangentV * sin( angle ) * g_flNormalVariation );
		}

		bool useGlobalWetness = g_flFoliageWetnessOverride > 0.5;
		float wetResponse = useGlobalWetness ? ( g_flFoliageWetnessResponse * g_flWetnessResponse ) : g_flWetnessResponse;
		float targetWetRoughness = useGlobalWetness ? g_flFoliageWetRoughness : max( g_flWetRoughness, g_flMinRoughness );
		float wetDarkening = useGlobalWetness ? g_flFoliageWetDarkening : g_flWetDarkening;
		float wetNormalSmooth = useGlobalWetness ? g_flFoliageWetNormalSmoothing : g_flWetNormalSmoothing;
		float wetness = saturate( g_flSceneSurfaceWetness * wetResponse );

		float twoLobeRatio = 0.0;
		float secondLobeRoughness = 1.0;

		if ( wetness > 0.0 )
		{
			float3 baseNormal = normalize( lerp( m.GeometricNormal, float3( 0.0, 0.0, 1.0 ), g_flGrassNormalUp ) );
			m.Albedo *= 1.0 - wetDarkening * wetness;
			float waterFilm = smoothstep( 0.20, 0.68, wetness );
			m.Normal = normalize( lerp( m.Normal, baseNormal, wetness * wetNormalSmooth ) );

			if ( targetWetRoughness < 0.51 )
			{
				twoLobeRatio = waterFilm * 0.55;
				secondLobeRoughness = saturate( targetWetRoughness / baseRoughness );
			}
			else
			{
				m.Roughness = lerp( baseRoughness, max( targetWetRoughness, 0.51 ), waterFilm );
			}
		}

		float3 dndu = ddx( m.Normal );
		float3 dndv = ddy( m.Normal );
		float normalVariance = saturate( max( dot( dndu, dndu ), dot( dndv, dndv ) ) * 0.5 );
		float specAaRoughness = sqrt( saturate( m.Roughness * m.Roughness + normalVariance * 0.35 ) );
		m.Roughness = max( m.Roughness, specAaRoughness );
		if ( twoLobeRatio > 0.001 )
		{
			float lobeR = m.Roughness * secondLobeRoughness;
			float lobeAaR = sqrt( saturate( lobeR * lobeR + normalVariance * 0.35 ) );
			secondLobeRoughness = saturate( lobeAaR / max( m.Roughness, 0.001 ) );
		}

		float diffuseScale = 1.0;
		float specularScale = 1.0;
		bool enableSpecular = true;
		float unshadowed = 0.0;

		if ( !isOrtho && g_flShadowFadeEnd > g_flShadowFadeStart )
		{
			unshadowed = saturate( ( horizDist - g_flShadowFadeStart ) / max( g_flShadowFadeEnd - g_flShadowFadeStart, 1.0 ) );
			m.Roughness = lerp( m.Roughness, 1.0, unshadowed );
			specularScale = lerp( 1.0, 0.0, unshadowed );
			diffuseScale = lerp( 1.0, g_flShadowUnshadowedDiffuse, unshadowed );
			if ( unshadowed >= 0.99 )
				enableSpecular = false;
		}

		float3 viewDir = normalize( -input.vPositionWithOffsetWs.xyz );
		if ( g_flRimStrength > 0.0 && viewDist < g_flDetailFadeDistance * 10.0 )
			m.Emission += m.Albedo * pow( 1.0 - saturate( dot( m.Normal, viewDir ) ), g_flRimPower ) * g_flRimStrength;

		if ( g_flAmbientBoost > 0.0 )
			m.Emission += m.Albedo * g_flAmbientBoost;

		Decals::Apply( m.WorldPosition, m );

		if ( DepthNormals::WantsDepthNormals() )
			return DepthNormals::Output( m.Normal, m.Roughness, m.Opacity );

		#ifdef FORWARD_NORMALS_KEEP
			ForwardNormalsKeep( m.Normal, m.Roughness );
		#endif

		s_bSpecularDropped = !enableSpecular;
		CombinerInput combinerInput = ShadingModelStandard::MaterialToCombinerInput( m );
		combinerInput.vDiffuseColor *= diffuseScale;
		combinerInput.vSpecularColor *= specularScale;
		combinerInput.vRoughness.y *= secondLobeRoughness;
		combinerInput.flTwoLobeSpecularRatio = twoLobeRatio;

		LightingTerms_t terms = InitLightingTerms();
		PS_OUTPUT psOut = PS_FinalCombinerDoLighting( combinerInput, terms );

		if ( g_DirectionalLightEnabled )
		{
			float3 sunDir = -g_DirectionalLightDirection.xyz;
			float3 sunColor = g_DirectionalLightColor.rgb;

			#if ( S_TRANSMISSIVE )
				const float boost = 1.5;
				float3 transResult = 0.0;
				if ( g_flWrapStrength > 0.0 )
				{
					float ndl = dot( m.Normal, sunDir );
					float wrapped = saturate( ( ndl + g_flWrapAmount ) / ( 1.0 + g_flWrapAmount ) );
					transResult += m.Albedo * sunColor * max( wrapped - saturate( ndl ), 0.0 ) * g_flWrapStrength * boost;
				}
				{
					float3 tint = g_tTransmissiveColor.Sample( g_sFoliage, uv ).rgb;
					float3 scatter = normalize( sunDir + m.Normal * 0.2 );
					float backlit = pow( saturate( dot( viewDir, -scatter ) ), 3.0 );
					transResult += m.Albedo * tint * sunColor * ( backlit + 0.1 ) * g_flTransmissionScale * boost;
				}
				if ( !isOrtho && g_flShadowFadeEnd > g_flShadowFadeStart )
					transResult *= lerp( 1.0, 0.25, unshadowed );
				psOut.vColor.rgb += transResult;
			#endif

			if ( g_flGlobalSpecFillEnabled > 0.5 && enableSpecular && specularScale > 0.01 )
			{
				float3 fillDir = normalize( float3( 3300.0, 600.0, 4500.0 ) - m.WorldPosition );
				float3 halfVec = normalize( fillDir + viewDir );
				float ndh = saturate( dot( m.Normal, halfVec ) );
				float ndlFill = saturate( dot( m.Normal, fillDir ) );
				float rough = saturate( m.Roughness * ( twoLobeRatio > 0.01 ? secondLobeRoughness : 1.0 ) );
				float specPower = lerp( 48.0, 6.0, rough );
				float spec = pow( ndh, specPower ) * ndlFill * 0.08 * specularScale;
				psOut.vColor.rgb += float3( 0.82, 0.89, 1.0 ) * 0.15 * spec;
			}
		}

		if ( !enableSpecular )
		{
			psOut.vColor.rgb -= terms.vSpecular.rgb + terms.vIndirectSpecular.rgb;
			terms.vSpecular = 0.0;
			terms.vIndirectSpecular = 0.0;
		}

		psOut = PS_FinalCombinerDoPostProcessing( combinerInput, terms, psOut );
		float4 outColor = psOut.vColor;
		outColor.a = m.Opacity;
		return outColor;
	}

#endif // PS
