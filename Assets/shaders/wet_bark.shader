import sbox.surface.v1;

[Features( FeatureSet.None ), TwoLobeSpecular, ShaderFlag( "SupportsMappingDimensions" )]
public struct WetBark : ISurface
{
	[Group( "Material", 10 ), TextureAttribute( "RepresentativeTexture" )] Texture2D Color;
	[Group( "Material", 10 )] Texture2D Normal;
	[Group( "Material", 10 )] Rma Rma;
	[Group( "Material", 10, 90 ), Color] float3 TintColor = float3( 1, 1, 1 );
	[Group( "Fog", 300 )] bool FogEnabled = true;

	[Group( "Foliage" ), Range( 0, 1 )] float MinRoughness = 0.5;
	[Group( "Foliage" ), Range( 0, 0.5 )] float NormalVariation = 0.0;

	[Group( "Wetness", 60, 10 ), Range( 0, 1 )] float WetnessResponse = 1.0;
	[Group( "Wetness", 60, 20 ), Range( 0.02, 1 )] float WetRoughness = 0.30;
	[Group( "Wetness", 60, 30 ), Range( 0, 1 )] float WetDarkening = 0.16;
	[Group( "Wetness", 60, 40 ), Range( 0, 1 )] float WetNormalSmoothing = 0.10;

	[Attribute( "ShuraSurfaceWetness" )] float SceneSurfaceWetness = 0.0;
	[Attribute( "ShuraFoliageWetnessOverride" )] float FoliageWetnessOverride = 0.0;
	[Attribute( "ShuraFoliageWetnessResponse" )] float FoliageWetnessResponse = 1.0;
	[Attribute( "ShuraFoliageWetRoughness" )] float FoliageWetRoughness = 0.12;
	[Attribute( "ShuraFoliageWetDarkening" )] float FoliageWetDarkening = 0.20;
	[Attribute( "ShuraFoliageWetNormalSmoothing" )] float FoliageWetNormalSmoothing = 0.35;

	public void Evaluate( SurfaceInput i, inout SurfaceOutput o )
	{
		float4 color = i.Sample( Color, i.Uv );
		float4 normal = i.Sample( Normal, i.Uv );
		float4 rma = i.Sample( Rma, i.Uv );

		o.Albedo = color.rgb * TintColor * i.VertexTint.rgb;
		o.Opacity = 1.0;
		o.Metalness = rma.g;
		o.AmbientOcclusion = rma.b;
		o.TintMask = normal.a;
		o.Normal = i.NormalFromMap( normal.xyz );

		float baseRoughness = max( rma.r, max( MinRoughness, 0.51 ) );
		o.Roughness = baseRoughness;

		bool useGlobalWetness = FoliageWetnessOverride > 0.5;
		float wetResponse = useGlobalWetness ? ( FoliageWetnessResponse * WetnessResponse ) : WetnessResponse;
		float targetWetRoughness = useGlobalWetness ? FoliageWetRoughness : max( WetRoughness, MinRoughness );
		float wetDarkening = useGlobalWetness ? FoliageWetDarkening : WetDarkening;
		float wetNormalSmooth = useGlobalWetness ? FoliageWetNormalSmoothing : WetNormalSmoothing;
		float wetness = saturate( SceneSurfaceWetness * wetResponse );

		if ( wetness > 0.0 )
		{
			o.Albedo *= 1.0 - wetDarkening * wetness;
			float waterFilm = smoothstep( 0.20, 0.68, wetness );
			o.Normal = normalize( lerp( o.Normal, i.Normal, wetness * wetNormalSmooth ) );

			if ( targetWetRoughness < 0.51 )
			{
				o.TwoLobeSpecularRatio = waterFilm * 0.45;
				o.SecondLobeRoughness = saturate( targetWetRoughness / baseRoughness );
			}
			else
			{
				o.Roughness = lerp( baseRoughness, max( targetWetRoughness, 0.51 ), waterFilm );
			}
		}
	}
}
