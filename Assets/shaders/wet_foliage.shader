import sbox.surface.v1;

[Features( FeatureSet.None ), StreamWhen( Stream.Color, "FoliageAnimation == 1" ), ShaderFlagIf( "alphatest", "UseAlphaTest" ), ShaderFlagIf( "AnimatesVertices", "FoliageAnimation" ),
	ShaderFlag( "VertexNeedsPropOrigin" ), ShaderFlag( "SupportsMappingDimensions" ),
	ShaderFlagOf( "renderbackfaces", "RenderBackfaces" )]
public struct WetFoliage : ISurface
{
	[Group( "Rendering" ), Feature, AlphaTest] bool UseAlphaTest;
	[Group( "Foliage Animation" ), Feature, Options( "None | Vertex Color Based | Trunk Only" ), Range( 0, 2 )] int FoliageAnimation;
	[Group( "Rendering" ), Feature] bool Transmissive;
	[Group( "Rendering" ), Feature] bool GrazingFade;
	[Group( "Rendering" ), Feature, TwoSided] bool RenderBackfaces;

	// The common inputs: colour with opacity, normal with tint mask, roughness/metalness/occlusion/transmission
	[Group( "Material", 10 ), Opacity, TextureAttribute( "RepresentativeTexture" )] Texture2D Color;
	[Group( "Material", 10 )] Texture2D Normal;
	[Group( "Material", 10 )] Rma Rma;
	[Group( "Material", 10, 90 ), Color] float3 TintColor = float3( 1, 1, 1 );
	[Group( "Fog", 300 )] bool FogEnabled = true;

	[Group( "Foliage" ), Range( 0, 1 ), ShowIf( "Transmissive != 0" )] float WrapAmount = 0.5;
	[Group( "Foliage" ), Range( 0, 1 ), ShowIf( "Transmissive != 0" )] float WrapStrength = 0.3;
	[Group( "Foliage" ), Range( 0, 2 )] float RimStrength = 0;
	[Group( "Foliage" ), Range( 1, 8 )] float RimPower = 4;
	[Group( "Foliage" ), Range( 0, 0.5 )] float AmbientBoost = 0;
	[Group( "Foliage" ), Range( 100, 2000 )] float DetailFadeDistance = 500;
	[Group( "Foliage" ), Range( 0, 1 )] float MinRoughness = 0.5;
	[Group( "Foliage" ), Range( 0, 0.5 )] float NormalVariation = 0.1;
	[Group( "Foliage" ), Range( 0, 1 )] float GrassNormalUp = 0;
	[Group( "Foliage" ), Range( 0, 1 )] float SpecularOcclusion = 0;

	[Group( "Wetness", 60, 10 ), Range( 0, 1 )] float WetnessResponse = 1.0;
	[Group( "Wetness", 60, 20 ), Range( 0.02, 1 )] float WetRoughness = 0.12;
	[Group( "Wetness", 60, 30 ), Range( 0, 1 )] float WetDarkening = 0.20;
	[Group( "Wetness", 60, 40 ), Range( 0, 1 )] float WetNormalSmoothing = 0.35;

	[Attribute( "ShuraSurfaceWetness" )] float SceneSurfaceWetness = 0.0;
	[Attribute( "ShuraFoliageWetnessOverride" )] float FoliageWetnessOverride = 0.0;
	[Attribute( "ShuraFoliageWetnessResponse" )] float FoliageWetnessResponse = 1.0;
	[Attribute( "ShuraFoliageWetRoughness" )] float FoliageWetRoughness = 0.12;
	[Attribute( "ShuraFoliageWetDarkening" )] float FoliageWetDarkening = 0.20;
	[Attribute( "ShuraFoliageWetNormalSmoothing" )] float FoliageWetNormalSmoothing = 0.35;
	[Attribute( "ShuraClutterFadeStart" )] float ClutterFadeStart = 0.0;
	[Attribute( "ShuraClutterFadeEnd" )] float ClutterFadeEnd = 0.0;
	[Attribute( "ShuraShadowFadeStart" )] float ShadowFadeStart = 0.0;
	[Attribute( "ShuraShadowFadeEnd" )] float ShadowFadeEnd = 0.0;
	[Attribute( "ShuraShadowUnshadowedDiffuse" )] float ShadowUnshadowedDiffuse = 0.55;

	[Group( "Material", 10 ), When( "Transmissive" ), Input( Inputs.TransmissiveColor, "Material", 10, 60 ), Channel( Mask.RGB, Inputs.TransmissiveColor )] Texture2D TransmissiveColor;
	[Group( "Transmissive" ), Range( 0, 10 ), ShowIf( "Transmissive != 0" )] float TransmissionScale = 1;

	// Relax the cutoff with distance to avoid popping between LODs.
	[Group( "Translucent" ), Range( 0.01, 0.99 ), ShowIf( "UseAlphaTest != 0" )] float AlphaTestReference = 0.5;
	[Group( "Translucent" ), Range( 0, 1 ), ShowIf( "UseAlphaTest != 0" )] float AntiAliasedEdgeStrength = 1;
	[Group( "Alpha Test" ), Range( 0, 5000 ), ShowIf( "UseAlphaTest != 0" )] float AlphaDistanceStart = 500;
	[Group( "Alpha Test" ), Range( 0, 10000 ), ShowIf( "UseAlphaTest != 0" )] float AlphaDistanceEnd = 2000;

	// Leaf cards fade out as they turn edge-on (F_GRAZING_FADE)
	[Group( "Grazing Fade" ), Range( 0, 1 ), ShowIf( "GrazingFade != 0" )] float GrazingFadeStart = 0.5;
	[Group( "Grazing Fade" ), Range( 0, 1 ), ShowIf( "GrazingFade != 0" )] float GrazingFadeEnd = 0.1;

	// Vertex red and green scale edge and branch bending. Blue sets the phase.
	[Group( "Foliage Animation", 10 ), Subgroup( "Detail" ), Range( 0.1, 5 ), ShowIf( "FoliageAnimation == 1" )] float EdgeFrequency = 1;
	[Group( "Foliage Animation", 10 ), Subgroup( "Detail" ), Range( 0, 1 ), ShowIf( "FoliageAnimation == 1" )] float EdgeAmplitude = 0.1;
	[Group( "Foliage Animation", 10 ), Subgroup( "Detail" ), Range( 0.1, 5 ), ShowIf( "FoliageAnimation == 1" )] float BranchFrequency = 0.5;
	[Group( "Foliage Animation", 10 ), Subgroup( "Detail" ), Range( 0, 1 ), ShowIf( "FoliageAnimation == 1" )] float BranchAmplitude = 0.1;
	[Group( "Foliage Animation", 20 ), Subgroup( "Trunk" ), Range( 0, 25 ), ShowIf( "FoliageAnimation != 0" )] float SwayStrength = 1;
	[Group( "Foliage Animation", 20 ), Subgroup( "Trunk" ), Range( 0, 10 ), ShowIf( "FoliageAnimation != 0" )] float SwaySpeed = 1;

	public void Evaluate( SurfaceInput i, inout SurfaceOutput o )
	{
		float4 color = i.Sample( Color, i.Uv );
		float4 normal = i.Sample( Normal, i.Uv );
		float4 rma = i.Sample( Rma, i.Uv );

		o.Albedo = color.rgb * TintColor * i.VertexTint.rgb;
		o.Opacity = color.a;
		o.Metalness = rma.g;
		o.Roughness = max( rma.r, MinRoughness );
		o.AmbientOcclusion = rma.b;
		o.TintMask = normal.a;

		o.Normal = i.NormalFromMap( normal.xyz );
		o.Normal = normalize( lerp( o.Normal, float3( 0, 0, 1 ), GrassNormalUp ) );

		if ( NormalVariation > 0.0 )
		{
			float2 cell = floor( i.Uv * 2.0 );
			float angle = frac( sin( dot( cell, float2( 12.9898, 78.233 ) ) ) * 43758.5453 ) * 6.283;
			o.Normal = normalize( o.Normal + i.TangentU * cos( angle ) * NormalVariation + i.TangentV * sin( angle ) * NormalVariation );
		}

		bool useGlobalWetness = FoliageWetnessOverride > 0.5;
		float wetResponse = useGlobalWetness ? ( FoliageWetnessResponse * WetnessResponse ) : WetnessResponse;
		float wetRoughness = useGlobalWetness ? FoliageWetRoughness : max( WetRoughness, MinRoughness );
		float wetDarkening = useGlobalWetness ? FoliageWetDarkening : WetDarkening;
		float wetNormalSmooth = useGlobalWetness ? FoliageWetNormalSmoothing : WetNormalSmoothing;
		float wetness = saturate( SceneSurfaceWetness * wetResponse );
		if ( wetness > 0.0 )
		{
			float3 baseNormal = normalize( lerp( i.Normal, float3( 0, 0, 1 ), GrassNormalUp ) );
			o.Albedo *= 1.0 - wetDarkening * wetness;
			float waterFilm = smoothstep( 0.20, 0.68, wetness );
			o.Roughness = lerp( o.Roughness, min( o.Roughness, wetRoughness ), waterFilm );
			o.Normal = normalize( lerp( o.Normal, baseNormal, wetness * wetNormalSmooth ) );
		}

		if ( !i.Orthographic && ShadowFadeEnd > ShadowFadeStart )
		{
			float horizDist = length( i.PositionFromOrigin.xy );
			float unshadowed = saturate( ( horizDist - ShadowFadeStart ) / max( ShadowFadeEnd - ShadowFadeStart, 1.0 ) );
			o.Roughness = lerp( o.Roughness, 1.0, unshadowed );
			o.SpecularScale = lerp( 1.0, 0.0, unshadowed );
			o.DiffuseScale = lerp( 1.0, ShadowUnshadowedDiffuse, unshadowed );
			if ( unshadowed >= 0.99 )
				o.Specular = false;
		}

		// Scale opacity so the pass cutoff falls at the material's distance-adjusted edge. The scale cancels in
		// derivative sharpening.
		float distance = saturate( ( i.ViewDistance - AlphaDistanceStart ) / max( AlphaDistanceEnd - AlphaDistanceStart, 0.001 ) );
		o.Opacity *= i.AlphaReference / max( lerp( AlphaTestReference, 0.1, distance ), 0.001 );

		if ( ClutterFadeEnd > ClutterFadeStart )
		{
			float horizDist = length( i.PositionFromOrigin.xy );
			float fade = saturate( ( ClutterFadeEnd - horizDist ) / max( ClutterFadeEnd - ClutterFadeStart, 1.0 ) );
			float dither = frac( 52.9829189 * frac( dot( i.ScreenPosition.xy, float2( 0.06711056, 0.00583715 ) ) ) );
			if ( fade <= dither )
			{
				o.Opacity = 0.0;
				o.Coverage = 0.0;
			}
		}
		else if ( ClutterFadeStart > ClutterFadeEnd )
		{
			float horizDist = length( i.PositionFromOrigin.xy );
			float fadeOut = saturate( ( ClutterFadeStart - horizDist ) / max( ClutterFadeStart - ClutterFadeEnd, 1.0 ) );
			float dither = frac( 52.9829189 * frac( dot( i.ScreenPosition.xy, float2( 0.06711056, 0.00583715 ) ) ) );
			if ( fadeOut > dither )
			{
				o.Opacity = 0.0;
				o.Coverage = 0.0;
			}
		}

		if ( i.Orthographic && ShadowFadeEnd > ShadowFadeStart )
		{
			float horizDist = length( i.PositionFromOrigin.xy );
			float shadowFade = saturate( ( ShadowFadeEnd - horizDist ) / max( ShadowFadeEnd - ShadowFadeStart, 1.0 ) );
			float dither = frac( 52.9829189 * frac( dot( i.ScreenPosition.xy, float2( 0.06711056, 0.00583715 ) ) ) );
			if ( shadowFade <= dither )
				o.Opacity = 0.0;
		}

		// Apply the grazing fade to triangle coverage after the alpha cutoff.
		if ( GrazingFade )
			o.Coverage = saturate( ( abs( dot( i.FaceNormal, i.View ) ) - GrazingFadeEnd ) / max( GrazingFadeStart - GrazingFadeEnd, 0.001 ) );

		if ( RimStrength > 0.0 && i.ViewDistance < DetailFadeDistance * 10.0 )
			o.Emission += o.Albedo * pow( 1.0 - saturate( dot( o.Normal, i.View ) ), RimPower ) * RimStrength;

		if ( AmbientBoost > 0.0 )
			o.Emission += o.Albedo * AmbientBoost;
	}

	// Only the sun contributes wrap lighting and back-scattered transmission.
	public float3 SunLight( SurfaceOutput m, SurfaceInput i, LightSample light )
	{
		if ( !Transmissive ) return 0;

		const float boost = 1.5;
		float scatterShadow = lerp( 0.2, 1.0, light.Visibility );
		float3 result = 0;

		if ( WrapStrength > 0.0 )
		{
			float ndl = dot( m.Normal, light.Direction );
			float wrapped = saturate( ( ndl + WrapAmount ) / ( 1.0 + WrapAmount ) );
			result += m.Albedo * light.Color * max( wrapped - saturate( ndl ), 0.0 ) * WrapStrength * light.Attenuation * boost;
		}

		{
			float3 tint = i.Sample( TransmissiveColor, i.Uv ).rgb;
			float3 scatter = normalize( light.Direction + m.Normal * 0.2 );
			float backlit = pow( saturate( dot( i.View, -scatter ) ), 3.0 );
			result += m.Albedo * tint * light.Color * ( backlit + 0.1 ) * light.Attenuation * scatterShadow * TransmissionScale * boost;
		}

		if ( !i.Orthographic && ShadowFadeEnd > ShadowFadeStart )
		{
			float horizDist = length( i.PositionFromOrigin.xy );
			float unshadowed = saturate( ( horizDist - ShadowFadeStart ) / max( ShadowFadeEnd - ShadowFadeStart, 1.0 ) );
			result *= lerp( 1.0, 0.25, unshadowed );
		}

		return result;
	}

	public float3 Displace( VertexSurfaceInput v )
	{
		float3 position = v.Position;
		if ( FoliageAnimation == 0 ) return position;

		float bend = position.z * SwayStrength * 0.0001;
		bend *= bend;
		float windStrength = length( v.Wind );
		float3 windDirection = windStrength > 0.01 ? v.Wind / windStrength : float3( 1, 0, 0 );
		float sway = sin( v.Time * SwaySpeed ) + sin( v.Time * SwaySpeed * 0.7 ) * 0.5;
		position.xy += windDirection.xy * bend * ( windStrength + sway );

		const float4 frequencies = float4( 1.975, 0.793, 0.375, 0.193 );
		float branchPhase = v.MeshColor.b + dot( v.ObjectOrigin, 1 );
		float vertexPhase = dot( position, v.MeshColor.b + branchPhase );
		float2 phase = fmod( float2( vertexPhase, branchPhase ), 50000.0 );
		float4 waves = frac( ( v.Time * float2( EdgeFrequency, BranchFrequency ) + phase ).xxyy * frequencies ) * 2.0 - 1.0;
		waves = abs( frac( waves + 0.5 ) * 2.0 - 1.0 );
		waves = waves * waves * ( 3.0 - 2.0 * waves );
		float2 sum = waves.xz + waves.yw;

		float windIntensity = saturate( windStrength * 0.2 );
		float branchBend = 1.0 - abs( dot( normalize( v.Wind + 0.001 ), normalize( float3( position.xy, 0.0 ) + 0.001 ) ) );
		branchBend *= branchBend;

		position += sum.x * v.MeshColor.r * EdgeAmplitude * windIntensity * v.Normal;
		position += sum.y * v.MeshColor.g * BranchAmplitude * windIntensity * float3( 0, 0, 1 );
		position += sum.y * v.MeshColor.g * BranchAmplitude * branchBend * windIntensity * v.Wind;
		return position;
	}
}
