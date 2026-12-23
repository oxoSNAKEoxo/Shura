// wet_foliage_static: standalone Borealis module for foliage (no DithersLodFade -> clean 1-frame LOD switch without MSAA black-pixel cross-fade artifacts).
//
// Wind animation (opt-in per material via F_WIND_MODE):
// - F_WIND_MODE == 0 ("None"): static VS (billboards, dry branches, palm fruit).
// - F_WIND_MODE == 1 ("Grass / Plant Sway"): root-anchored directional breeze + cross-wobble + tip flutter using object-space Z height.
// - F_WIND_MODE == 2 ("Tree Canopy Flutter"): coherent slow canopy breath + localized leaf rustle (small amplitude to stay anchored to static wet_bark branches).
// - Displaces identically in both Forward and Depth (shadow) passes via MainVs.
// - Global A/B switch via RenderAttributes float "ShuraWindStrength" (default 1.0; set 0.0 to disable globally).
// - Invariants: MainPs untouched (preserves AA, cutout, wetness, SSR roughness >= 0.51), DithersLodFade remains disabled, subtle amplitudes stay within culling bounds without forcing AnimatesVertices.
//
// Pillar 1 AA upgrades:
// - Pre-clip screen derivatives + SampleGrad across all texture reads (clean quad mips on cutout edges)
// - World-space PCG Hashed Alpha Testing when 1x MSAA (non-ortho) for Voie A / Native TAA, with clean alphaRef fallback in shadow views
// - Tokuyoshi-Kaplanyan projected-space Geometric Specular AA (alpha^2 = r^4) evaluated before UV normal jitter and applied independently to wet lobe
// - Mip-flattening variance compensation for normalMipFade + optional negative mip bias for TAA sharpness
// - AlphaDistanceFadeStrength controls distance-based cutout threshold easing in Forward and Depth. At 0, the base threshold stays fixed.
// - Sun transmission (transDirect: wrap + backlit) is modulated by Borealis cached s_flSunShadow (zero extra shadow samples),
//   with global A/B switch via RenderAttributes float "ShuraShadowedTransmission" (default 1.0; set 0.0 to restore unshadowed transmission).
//
#include "sbox/pass.slangh"

Mode( Forward );
Mode( Depth, S_MODE_DEPTH );

#include "sbox/features.slangh"

Feature( F_USE_ALPHA_TEST, 0..1, "Rendering" );
Feature( F_TRANSMISSIVE, 0..1, "Rendering" );
Feature( F_GRAZING_FADE, 0..1, "Rendering" );
Feature( F_RENDER_BACKFACES, 0..1, "Rendering" );
Feature( F_WIND_MODE, 0..2 ( 0 = "None", 1 = "Grass / Plant Sway", 2 = "Tree Canopy Flutter" ), "Wind" );

StaticCombo( S_ALPHA_TEST, F_USE_ALPHA_TEST, Sys( ALL ) );
StaticCombo( S_RENDER_BACKFACES, F_RENDER_BACKFACES, Sys( ALL ) );
StaticCombo( S_TRANSMISSIVE, F_TRANSMISSIVE, Sys( ALL ) );
StaticCombo( S_GRAZING_FADE, F_GRAZING_FADE, Sys( ALL ) );
StaticCombo( S_WIND_MODE, F_WIND_MODE, Sys( ALL ) );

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

	float g_flWindStrength < Default( 2.0 ); Range( 0.0, 15.0 ); UiGroup( "Wind,80/10" ); >;
	float g_flWindSpeed < Default( 1.0 ); Range( 0.0, 5.0 ); UiGroup( "Wind,80/20" ); >;
	float g_flWindHeightScale < Default( 32.0 ); Range( 1.0, 200.0 ); UiGroup( "Wind,80/30" ); >;
	float g_flWindFlutter < Default( 0.35 ); Range( 0.0, 5.0 ); UiGroup( "Wind,80/40" ); >;
	float g_flGlobalWindStrength < Attribute( "ShuraWindStrength" ); Default( 1.0 ); >;

	[shader( "vertex" )] PixelInput MainVs( VertexInput input )
	{
		PixelInput output = ProcessVertex( input );

		#if ( S_WIND_MODE != 0 )
			float windAmp = g_flWindStrength * max( 0.0, g_flGlobalWindStrength );
			float flutterAmp = g_flWindFlutter * max( 0.0, g_flGlobalWindStrength );
			if ( windAmp > 0.0001 || flutterAmp > 0.0001 )
			{
				float2 rawWindDir = g_vWindDirection.xy;
				float2 windDir = ( dot( rawWindDir, rawWindDir ) > 0.0001 ) ? normalize( rawWindDir ) : float2( 0.85, 0.52 );
				float2 windPerp = float2( -windDir.y, windDir.x );
				float3 worldPos = output.vPositionWs;
				float3x4 matObjToWorld = GetTransformMatrix( input.nInstanceTransformID, input.nBoneIndex.x );
				float3 objOrigin = mul( matObjToWorld, float4( 0.0, 0.0, 0.0, 1.0 ) );
				float t = g_flTime * g_flWindSpeed;

				#if ( S_WIND_MODE == 1 )
					// Grass / Plants: root-anchored directional breeze wave + gentle cross-wobble + tip flutter
					float heightT = saturate( max( input.vPositionOs.z, 0.0 ) / max( g_flWindHeightScale, 1.0 ) );
					float bend = heightT * heightT;

					float waveCoord = dot( worldPos.xy, windDir ) * 0.014 + dot( worldPos.xy, windPerp ) * 0.005;
					float objPhase = frac( sin( dot( objOrigin.xy, float2( 12.9898, 78.233 ) ) ) * 43758.5453 ) * 6.283185;

					float primary = sin( t * 1.45 - waveCoord ) * 0.65
						+ sin( t * 0.73 - waveCoord * 0.55 + objPhase * 0.35 ) * 0.35;
					float crossSway = sin( t * 1.95 - waveCoord * 0.8 + objPhase ) * 0.28;
					float flutter = sin( t * 4.3 + dot( worldPos.xyz, float3( 0.13, 0.17, 0.11 ) ) ) * flutterAmp;

					float2 horizOffset = windDir * ( ( primary + 0.25 ) * windAmp + flutter ) + windPerp * ( crossSway * windAmp );
					float arcDrop = -length( horizOffset ) * 0.15;

					output.vPositionWs.xy += horizOffset * bend;
					output.vPositionWs.z += arcDrop * bend;
				#elif ( S_WIND_MODE == 2 )
					// Tree Canopy Leaves & Vines: coherent slow canopy breath + localized per-cluster leaf rustle
					// Kept small so leaf cards stay anchored to static wet_bark branches.
					float canopyWave = dot( worldPos.xy, windDir ) * 0.008 + dot( objOrigin.xy, float2( 0.013, 0.017 ) );
					float breath = sin( t * 0.95 - canopyWave ) * 0.65
						+ sin( t * 0.48 - canopyWave * 0.6 + objOrigin.z * 0.02 ) * 0.35;

					float leafPhase1 = dot( worldPos.xyz, float3( 0.095, 0.115, 0.075 ) );
					float leafPhase2 = dot( worldPos.xyz, float3( -0.070, 0.085, 0.120 ) );
					float flutterA = sin( t * 3.2 + leafPhase1 );
					float flutterB = cos( t * 2.45 + leafPhase2 );

					float nLen = length( output.vNormalWs.xyz );
					float3 nWs = ( nLen > 1e-5 ) ? ( output.vNormalWs.xyz / nLen ) : float3( 0.0, 0.0, 1.0 );

					float3 offset = float3( 0.0, 0.0, 0.0 );
					offset.xy += windDir * ( breath * windAmp ) + windPerp * ( flutterB * windAmp * 0.30 );
					offset += nWs * ( flutterA * flutterAmp );
					offset.z += ( flutterB * 0.45 + breath * 0.25 ) * flutterAmp;

					output.vPositionWs += offset;
				#endif

				output.vPositionPs = Position3WsToPs( output.vPositionWs );
			}
		#endif

		return FinalizeVertex( output );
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
	SamplerState g_sFoliageTrilinear < Filter( TRILINEAR ); AddressU( WRAP ); AddressV( WRAP ); >;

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

	float g_flAlphaDistanceFadeStrength < Default( 1.0 ); Range( 0.0, 1.0 ); UiGroup( "Alpha Test" ); >;
	float g_flAlphaDistanceStart < Default( 500.0 ); Range( 0.0, 5000.0 ); UiGroup( "Alpha Test" ); >;
	float g_flAlphaDistanceEnd < Default( 2000.0 ); Range( 0.0, 10000.0 ); UiGroup( "Alpha Test" ); >;

	float g_flGrazingFadeStart < Default( 0.5 ); Range( 0.0, 1.0 ); UiGroup( "Grazing Fade" ); >;
	float g_flGrazingFadeEnd < Default( 0.1 ); Range( 0.0, 1.0 ); UiGroup( "Grazing Fade" ); >;

	// Réglages Pilier 1 (Anti-Aliasing)
	float g_flSpecAaVariance < Default( 0.25 ); Range( 0.0, 1.0 ); UiGroup( "Anti-Aliasing,70/10" ); >;
	float g_flSpecAaThreshold < Default( 0.18 ); Range( 0.0, 0.5 ); UiGroup( "Anti-Aliasing,70/20" ); >;
	float g_flHashedAlphaEnabled < Default( 1.0 ); Range( 0.0, 1.0 ); UiGroup( "Anti-Aliasing,70/30" ); >;
	float g_flHashedAlphaScale < Default( 1.0 ); Range( 0.25, 4.0 ); UiGroup( "Anti-Aliasing,70/40" ); >;
	float g_flMipBias < Default( 0.0 ); Range( -1.0, 0.5 ); UiGroup( "Anti-Aliasing,70/50" ); >;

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
	float g_flShadowedTransmission < Attribute( "ShuraShadowedTransmission" ); Default( 1.0 ); >;

	// --- Helpers Pilier 1 ---

	// Filtrage spéculaire géométrique en espace projeté (Tokuyoshi & Kaplanyan, I3D 2019 / JCGT 2021)
	// Opère en alpha^2 = r^4 (convention rugosité perceptuelle PBR/S&box)
	float ApplyGeometricSpecularAA( float perceptualRoughness, float normalVariance )
	{
		float r = saturate( perceptualRoughness );
		float alpha = r * r;
		float alpha2 = alpha * alpha;
		float kernelRoughness2 = min( 2.0 * g_flSpecAaVariance * normalVariance, g_flSpecAaThreshold );
		float filteredAlpha2 = saturate( alpha2 + kernelRoughness2 );
		return sqrt( sqrt( filteredAlpha2 ) );
	}

	// Hash entier 3D (PCG) : robuste aux grandes coordonnées monde en pouces de Source 2
	float Hash3DInt( int3 p )
	{
		uint3 v = asuint( p ) * 1664525u + 1013904223u;
		v.x += v.y * v.z;
		v.y += v.z * v.x;
		v.z += v.x * v.y;
		v ^= v >> 16u;
		v.x += v.y * v.z;
		v.y += v.z * v.x;
		v.z += v.x * v.y;
		return float( v.x & 0x00FFFFFFu ) * ( 1.0 / 16777216.0 );
	}

	// Hashed Alpha Testing (Wyman & McGuire) ancré en espace monde statique
	// Utilise dPosDx/dPosDy précalculés avant tout discard/clip
	float ComputeHashedAlphaThreshold( float3 worldPos, float3 dPosDx, float3 dPosDy, float hashScale )
	{
		// Garde-fou >= 1e-3 pouces (~0.025 mm) pour éviter tout débordement int32 très près de la caméra
		float maxDeriv = max( max( length( dPosDx ), length( dPosDy ) ), 1e-3 );
		float pixScale = 1.0 / ( max( hashScale, 0.05 ) * maxDeriv );

		float logScale = log2( pixScale );
		float2 pixScales = float2( exp2( floor( logScale ) ), exp2( ceil( logScale ) ) );

		float2 h = float2(
			Hash3DInt( int3( floor( pixScales.x * worldPos ) ) ),
			Hash3DInt( int3( floor( pixScales.y * worldPos ) ) )
		);

		float lerpFactor = frac( logScale );
		float x = lerp( h.x, h.y, lerpFactor );

		// Remapping CDF garantissant une distribution uniforme sur [0, 1]
		float a = min( lerpFactor, 1.0 - lerpFactor );
		float denom = max( 2.0 * a * ( 1.0 - a ), 1e-6 );
		float3 cases = float3(
			( x * x ) / denom,
			( x - 0.5 * a ) / max( 1.0 - a, 1e-6 ),
			1.0 - ( ( 1.0 - x ) * ( 1.0 - x ) ) / denom
		);

		float threshold = ( x < ( 1.0 - a ) ) ? ( ( x < a ) ? cases.x : cases.y ) : cases.z;
		return clamp( threshold, 1e-5, 1.0 );
	}

	float InterleavedGradientNoise( float2 screenPos )
	{
		return frac( 52.9829189 * frac( dot( screenPos, float2( 0.06711056, 0.00583715 ) ) ) );
	}

	[shader( "pixel" )] float4 MainPs( PixelInput input ) : SV_Target0
	{
		float2 uv = input.vTextureCoords.xy;

		bool isOrtho = g_matViewToProjection[3].w != 0.0;
		bool useMsaaA2C = g_nMSAASampleCount > 1;
		bool useHashedAlpha = !useMsaaA2C && !isOrtho && ( g_flHashedAlphaEnabled > 0.5 );

		// 1. Calcul de TOUTES les dérivées écran AVANT le premier discard / clip
		float2 dUVdxRaw = ddx( uv );
		float2 dUVdyRaw = ddy( uv );
		float3 dPosDx = ddx( input.vPositionWithOffsetWs.xyz );
		float3 dPosDy = ddy( input.vPositionWithOffsetWs.xyz );

		#if ( !S_MODE_DEPTH )
			float3 unitInputNormal = NormalizeSafe( input.vNormalWs.xyz );
			float3 dGeomNdx = ddx( unitInputNormal );
			float3 dGeomNdy = ddy( unitInputNormal );
		#endif

		// Biais LOD optionnel (recommandé à -0.35..-0.5 uniquement une fois la Voie A / TAA active)
		float mipBiasScale = ( !useMsaaA2C && !isOrtho ) ? exp2( g_flMipBias ) : 1.0;
		float2 dUVdx = dUVdxRaw * mipBiasScale;
		float2 dUVdy = dUVdyRaw * mipBiasScale;

		float4 color = g_tColor.SampleGrad( g_sFoliage, uv, dUVdx, dUVdy );

		float2 colorTexSize = float2( TextureDimensions2DS( g_tColor, 0 ) );
		float2 colorDx = dUVdx * colorTexSize;
		float2 colorDy = dUVdy * colorTexSize;
		float flColorMip = max( 0.0, 0.5 * log2( max( max( dot( colorDx, colorDx ), dot( colorDy, colorDy ) ), 1e-8 ) ) );

		float viewDist = length( input.vPositionWithOffsetWs.xyz );
		float horizDist = length( input.vPositionWithOffsetWs.xy );
		float3 staticWorldPos = input.vPositionWithOffsetWs.xyz + g_vCameraPositionWs.xyz;

		float opacity = color.a;

		#if ( S_ALPHA_TEST )
			float alphaRef = g_flAlphaTestReference;
			float distT = saturate( ( viewDist - g_flAlphaDistanceStart ) / max( g_flAlphaDistanceEnd - g_flAlphaDistanceStart, 0.001 ) );
			opacity *= alphaRef / max( lerp( alphaRef, 0.1, distT * g_flAlphaDistanceFadeStrength ), 0.001 );
		#else
			float alphaRef = 0.5;
		#endif

		float clutterFade = 1.0;
		if ( g_flClutterFadeEnd > g_flClutterFadeStart )
			clutterFade = saturate( ( g_flClutterFadeEnd - horizDist ) / max( g_flClutterFadeEnd - g_flClutterFadeStart, 1.0 ) );

		// Shadow fade dédié aux vues orthographiques (cascades d'ombres)
		if ( isOrtho && g_flShadowFadeEnd > g_flShadowFadeStart )
		{
			float shadowFade = saturate( ( g_flShadowFadeEnd - horizDist ) / max( g_flShadowFadeEnd - g_flShadowFadeStart, 1.0 ) );
			if ( shadowFade <= InterleavedGradientNoise( input.vPositionSs.xy ) )
				discard;
		}

		float grazingCov = 1.0;
		#if ( S_GRAZING_FADE )
			float3 faceNormal = NormalizeSafe( cross( dPosDx, dPosDy ) );
			float3 viewDirPre = NormalizeSafe( -input.vPositionWithOffsetWs.xyz );
			grazingCov = saturate( ( abs( dot( faceNormal, viewDirPre ) ) - g_flGrazingFadeEnd ) / max( g_flGrazingFadeStart - g_flGrazingFadeEnd, 0.001 ) );
		#endif

		float adjustedAlpha = 1.0;

		if ( useMsaaA2C )
		{
			// Chemin MSAA > 1x : Alpha-to-Coverage matériel
			opacity *= clutterFade;
			adjustedAlpha = opacity;

			#if ( S_ALPHA_TEST )
				float edgeStrength = g_flAntiAliasedEdgeStrength * saturate( 1.0 - flColorMip * 0.35 );
				adjustedAlpha = AdjustOpacityForAlphaToCoverage( opacity, alphaRef, edgeStrength, uv, colorTexSize );
				clip( min( opacity - 1.0 / 255.0, adjustedAlpha - 0.000001 ) );
			#endif

			#if ( S_GRAZING_FADE )
				if ( grazingCov < 1.0 )
					clip( grazingCov - ( ( S_ALPHA_TEST != 0 ) ? ( 1.0 / 255.0 ) : 0.5 ) );
				if ( S_ALPHA_TEST != 0 )
					adjustedAlpha *= grazingCov;
			#endif
		}
		else if ( useHashedAlpha )
		{
			// Chemin 1x MSAA (Voie A / TAA natif) : Hashed Alpha Testing en espace monde statique
			// Unifie alpha-test + clutter fade + grazing fade sans gonflement opaque A2C
			float combinedCov = clutterFade * grazingCov;
			#if ( S_ALPHA_TEST )
				float remappedAlpha = saturate( opacity / max( 2.0 * alphaRef, 1e-4 ) );
				combinedCov *= remappedAlpha;
			#endif

			if ( combinedCov <= 1.0 / 255.0 )
				discard;

			if ( combinedCov < 0.999 )
			{
				float hashThreshold = ComputeHashedAlphaThreshold( staticWorldPos, dPosDx, dPosDy, g_flHashedAlphaScale );
				clip( combinedCov - hashThreshold );
			}
			adjustedAlpha = 1.0;
		}
		else
		{
			// Chemin 1x MSAA sans Hashed Alpha (shadow maps ortho ou test A/B désactivé) :
			// Clip propre sur alphaRef (corrige le gonflement des bords que provoquait A2C en 1x)
			if ( clutterFade < 1.0 && clutterFade <= InterleavedGradientNoise( input.vPositionSs.xy ) )
				discard;

			#if ( S_ALPHA_TEST )
				clip( opacity - alphaRef );
			#endif

			#if ( S_GRAZING_FADE )
				if ( grazingCov < 1.0 )
					clip( grazingCov - 0.5 );
			#endif

			adjustedAlpha = 1.0;
		}

		#if ( S_MODE_DEPTH )
			return float4( 0.0, 0.0, 0.0, adjustedAlpha );
		#else

			// Lectures post-clip avec dérivées précalculées (zéro artefact de quad sur bords découpés)
			float4 normalSample = g_tNormal.SampleGrad( g_sFoliage, uv, dUVdx, dUVdy );
			float4 rmaSample = g_tRma.SampleGrad( g_sFoliageTrilinear, uv, dUVdx, dUVdy );

			Material m = Material::Init( input.vPositionWithOffsetWs.xyz, input.vPositionSs );
			m.GeometricNormal = unitInputNormal * ( input.face ? 1.0 : -1.0 );
			m.WorldTangentU = input.vTangentUWs;
			m.WorldTangentV = input.vTangentVWs;
			m.LightmapUV = input.vLightmapUV;
			m.TextureCoords = uv;
			m.Opacity = adjustedAlpha;

			// Conserve primary roughness >= 0.51 pour que la classification SSR ignore le feuillage
			float baseRoughness = max( rmaSample.r, max( g_flMinRoughness, 0.51 ) );
			m.Roughness = baseRoughness;

			float3 rawNormalTs = DecodeNormal( normalSample.xyz );
			float normalMipFade = saturate( flColorMip * 0.30 );
			float3 normalTs = normalize( lerp( rawNormalTs, float3( 0.0, 0.0, 1.0 ), normalMipFade ) );

			// Normale espace monde évaluée AVANT la discontinuité UV de g_flNormalVariation
			float3 smoothWorldNormal = TransformNormal( normalTs, m.GeometricNormal, m.WorldTangentU, m.WorldTangentV );
			smoothWorldNormal = normalize( lerp( smoothWorldNormal, float3( 0.0, 0.0, 1.0 ), g_flGrassNormalUp ) );

			// Variance géométrique (pré-clip) + variance shading (normal map) + compensation d'aplatissement mip
			float geomNormalVar = dot( dGeomNdx, dGeomNdx ) + dot( dGeomNdy, dGeomNdy );
			float3 dNdx = ddx( smoothWorldNormal );
			float3 dNdy = ddy( smoothWorldNormal );
			float shadingNormalVar = dot( dNdx, dNdx ) + dot( dNdy, dNdy );
			float mipFlattenVar = normalMipFade * dot( rawNormalTs.xy, rawNormalTs.xy ) * 0.5;
			float totalNormalVariance = max( geomNormalVar, shadingNormalVar ) + mipFlattenVar;

			m.Normal = smoothWorldNormal;
			if ( g_flNormalVariation > 0.0 )
			{
				float2 cell = floor( uv * 2.0 );
				float angle = frac( sin( dot( cell, float2( 12.9898, 78.233 ) ) ) * 43758.5453 ) * 6.283;
				float s, c;
				sincos( angle, s, c );
				m.Normal = normalize( m.Normal + ( m.WorldTangentU * c + m.WorldTangentV * s ) * g_flNormalVariation );
			}

			bool useGlobalWetness = g_flFoliageWetnessOverride > 0.5;
			float wetResponse = useGlobalWetness ? ( g_flFoliageWetnessResponse * g_flWetnessResponse ) : g_flWetnessResponse;
			float targetWetRoughness = useGlobalWetness ? g_flFoliageWetRoughness : max( g_flWetRoughness, g_flMinRoughness );
			float wetDarkening = useGlobalWetness ? g_flFoliageWetDarkening : g_flWetDarkening;
			float wetNormalSmooth = useGlobalWetness ? g_flFoliageWetNormalSmoothing : g_flWetNormalSmoothing;
			float wetness = saturate( g_flSceneSurfaceWetness * wetResponse );

			float twoLobeRatio = 0.0;
			float rawSecondLobeR = baseRoughness;
			float effectiveVariance = totalNormalVariance;

			if ( wetness > 0.0 )
			{
				float3 baseNormal = normalize( lerp( m.GeometricNormal, float3( 0.0, 0.0, 1.0 ), g_flGrassNormalUp ) );
				float waterFilm = smoothstep( 0.20, 0.68, wetness );
				m.Normal = normalize( lerp( m.Normal, baseNormal, wetness * wetNormalSmooth ) );

				// Le film d'eau atténue le micro-relief de la normal map mais conserve la courbure géométrique
				effectiveVariance = lerp( totalNormalVariance, geomNormalVar, wetness * wetNormalSmooth );

				if ( targetWetRoughness < 0.51 )
				{
					twoLobeRatio = waterFilm * 0.55;
					rawSecondLobeR = targetWetRoughness;
				}
				else
				{
					m.Roughness = lerp( baseRoughness, max( targetWetRoughness, 0.51 ), waterFilm );
				}
			}

			// Filtrage Tokuyoshi-Kaplanyan sur le lobe principal
			m.Roughness = max( m.Roughness, ApplyGeometricSpecularAA( m.Roughness, effectiveVariance ) );
			float preFadeRoughness = m.Roughness;

			float diffuseScale = 1.0;
			float specularScale = 1.0;
			bool enableSpecular = true;
			float unshadowed = 0.0;

			if ( !isOrtho && g_flShadowFadeEnd > g_flShadowFadeStart )
			{
				unshadowed = saturate( ( horizDist - g_flShadowFadeStart ) / max( g_flShadowFadeEnd - g_flShadowFadeStart, 1.0 ) );
				m.Roughness = lerp( m.Roughness, 1.0, unshadowed );
				specularScale = 1.0 - unshadowed;
				diffuseScale = lerp( 1.0, g_flShadowUnshadowedDiffuse, unshadowed );
				enableSpecular = ( unshadowed < 0.99 );
			}

			// Sortie anticipée DepthNormals avant albedo/transmissive/emission/lighting
			if ( DepthNormals::WantsDepthNormals() )
				return DepthNormals::Output( m.Normal, m.Roughness, m.Opacity );

			#ifdef FORWARD_NORMALS_KEEP
				ForwardNormalsKeep( m.Normal, m.Roughness );
			#endif

			float secondLobeRoughness = 1.0;
			if ( twoLobeRatio > 0.001 )
			{
				float filteredSecondLobeR = ApplyGeometricSpecularAA( rawSecondLobeR, effectiveVariance );
				secondLobeRoughness = saturate( filteredSecondLobeR / max( preFadeRoughness, 0.001 ) );
			}

			m.Albedo = color.rgb * g_flTintColor * input.vVertexColor.rgb;
			if ( wetness > 0.0 )
				m.Albedo *= 1.0 - wetDarkening * wetness;
			m.Metalness = 0.0;
			m.AmbientOcclusion = rmaSample.b;
			m.TintMask = normalSample.a;

			float3 viewDir = NormalizeSafe( -input.vPositionWithOffsetWs.xyz );
			if ( g_flRimStrength > 0.0 && viewDist < g_flDetailFadeDistance * 10.0 )
				m.Emission += m.Albedo * pow( 1.0 - saturate( dot( m.Normal, viewDir ) ), g_flRimPower ) * g_flRimStrength;

			if ( g_flAmbientBoost > 0.0 )
				m.Emission += m.Albedo * g_flAmbientBoost;

			// Transmissive + specFill évalués AVANT PS_FinalCombinerDoLighting pour libérer les VGPR
			float3 transDirect = 0.0;
			float3 specFillDirect = 0.0;
			if ( g_DirectionalLightEnabled )
			{
				#if ( S_TRANSMISSIVE )
					float3 sunDir = -g_DirectionalLightDirection.xyz;
					float3 sunColor = g_DirectionalLightColor.rgb;
					const float boost = 1.5;
					float3 transResult = 0.0;
					if ( g_flWrapStrength > 0.0 )
					{
						float ndl = dot( m.Normal, sunDir );
						float wrapped = saturate( ( ndl + g_flWrapAmount ) / ( 1.0 + g_flWrapAmount ) );
						transResult += m.Albedo * sunColor * max( wrapped - saturate( ndl ), 0.0 ) * g_flWrapStrength * boost;
					}
					{
						float3 tint = g_tTransmissiveColor.SampleGrad( g_sFoliageTrilinear, uv, dUVdx, dUVdy ).rgb;
						float3 scatter = normalize( sunDir + m.Normal * 0.2 );
						float b = saturate( dot( viewDir, -scatter ) );
						float backlit = b * b * b;
						transResult += m.Albedo * tint * sunColor * ( backlit + 0.1 ) * g_flTransmissionScale * boost;
					}
					if ( !isOrtho && g_flShadowFadeEnd > g_flShadowFadeStart )
						transResult *= lerp( 1.0, 0.25, unshadowed );
					transDirect += transResult;
				#endif

				if ( g_flGlobalSpecFillEnabled > 0.5 && enableSpecular && specularScale > 0.01 )
				{
					float3 fillDir = NormalizeSafe( float3( 3300.0, 600.0, 4500.0 ) - m.WorldPosition );
					float3 halfVec = NormalizeSafe( fillDir + viewDir );
					float ndh = saturate( dot( m.Normal, halfVec ) );
					float ndlFill = saturate( dot( m.Normal, fillDir ) );
					float rough = saturate( m.Roughness * ( twoLobeRatio > 0.01 ? secondLobeRoughness : 1.0 ) );
					float specPower = lerp( 48.0, 6.0, rough );
					float spec = pow( ndh, specPower ) * ndlFill * 0.08 * specularScale;
					specFillDirect += float3( 0.82, 0.89, 1.0 ) * 0.15 * spec;
				}
			}

			s_bSpecularDropped = !enableSpecular;
			CombinerInput combinerInput = ShadingModelStandard::MaterialToCombinerInput( m );
			combinerInput.vDiffuseColor *= diffuseScale;
			combinerInput.vSpecularColor *= specularScale;
			combinerInput.vRoughness.y *= secondLobeRoughness;
			combinerInput.flTwoLobeSpecularRatio = twoLobeRatio;

			LightingTerms_t terms = InitLightingTerms();
			PS_OUTPUT psOut = PS_FinalCombinerDoLighting( combinerInput, terms );
			float sunShadowMask = lerp( 1.0, s_flSunShadow, saturate( g_flShadowedTransmission ) );
			psOut.vColor.rgb += transDirect * sunShadowMask + specFillDirect;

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

		#endif
	}

#endif // PS