#include "surface_detail.hlsl"
#include "ground_wetness.hlsl"

int g_nDetailLayer < Default( 1 ); Range( 0, 63 ); UiGroup( "Terrain Layer,10/10" ); >;
float g_flAmbientOcclusionStrength < Default( 1.0 ); Range( 0.0, 1.0 ); UiGroup( "Terrain Layer,10/20" ); >;
float g_flParallaxDepthCentimeters < Default( 0.0 ); Range( 0.0, 8.0 ); UiGroup( "Terrain Layer,10/30" ); >;
float g_flRotationChance < Default( 0.0 ); Range( 0.0, 1.0 ); UiGroup( "Tile Rotation,40/10" ); >;
float g_flRotationStepDegrees < Default( 90.0 ); Range( 0.0, 180.0 ); UiGroup( "Tile Rotation,40/20" ); >;
float g_flRotationEdgeBlend < Default( 0.04 ); Range( 0.0, 0.25 ); UiGroup( "Tile Rotation,40/30" ); >;
float g_flMacroVariationStrength < Default( 0.0 ); Range( 0.0, 1.0 ); UiGroup( "Macro Variation,50/10" ); >;
float g_flMacroVariationSizeMeters < Default( 3.0 ); Range( 0.5, 20.0 ); UiGroup( "Macro Variation,50/20" ); >;

struct TerrainSurfaceContext
{
	float2 TileUV;
	float2 TileDdx;
	float2 TileDdy;
	float3 View;
	float MacroVariation;
	float Wetness;
};

struct TerrainSurfaceSample
{
	float3 Color;
	float2 NormalXY;
	float Roughness;
	float AO;
	float Height;
};

TerrainSurfaceSample SampleTerrainTile( TerrainMaterial layer, float2 tile, TerrainSurfaceContext context )
{
	float2 uv = context.TileUV * layer.uvscale;
	float2 du = context.TileDdx * layer.uvscale;
	float2 dv = context.TileDdy * layer.uvscale;
	float3 view = context.View;
	float2 rotation = float2( 1.0, 0.0 );

	if ( g_flRotationChance > 0.0 )
	{
		rotation = SurfaceTileRotation( tile, g_flRotationChance, g_flRotationStepDegrees );
		uv = RotateSurfaceUV( uv - tile - 0.5, rotation ) + 0.5;
		du = RotateSurfaceUV( du, rotation );
		dv = RotateSurfaceUV( dv, rotation );
		view.xy = RotateSurfaceUV( view.xy, rotation );
	}

	Texture2D normalHeightAO = Bindless::GetTexture2D( layer.nho_texid );
	SamplerState materialSampler = Bindless::GetSampler( Terrain::Get().samplerindex );
	// A native terrain repeat is 32 inches divided by the layer's UV scale.
	float depthInRepeats = g_flParallaxDepthCentimeters * layer.uvscale / ( 32.0 * 2.54 );
	if ( depthInRepeats > 0.0 && layer.nho_texid > 0 )
		uv = TraceSurfaceParallax( normalHeightAO, materialSampler, uv, du, dv, view, depthInRepeats );

	float4 bcr = Bindless::GetTexture2D( layer.bcr_texid ).SampleGrad( materialSampler, uv, du, dv );
	float4 nho = normalHeightAO.SampleGrad( materialSampler, uv, du, dv );

	TerrainSurfaceSample sample;
	sample.Color = SrgbGammaToLinear( bcr.rgb );
	sample.NormalXY = RotateSurfaceUV( ComputeNormalFromRGTexture( nho.rg ).xy, float2( rotation.x, -rotation.y ) );
	sample.Roughness = bcr.a;
	sample.AO = nho.a;
	sample.Height = nho.b;
	return sample;
}

TerrainSurfaceSample BlendTerrainTiles( TerrainSurfaceSample a, TerrainSurfaceSample b, float t )
{
	a.Color = lerp( a.Color, b.Color, t );
	a.NormalXY = lerp( a.NormalXY, b.NormalXY, t );
	a.Roughness = lerp( a.Roughness, b.Roughness, t );
	a.AO = lerp( a.AO, b.AO, t );
	a.Height = lerp( a.Height, b.Height, t );
	return a;
}

Material SampleTerrainSurfaceLayer( uint index, TerrainSurfaceContext context, out float height )
{
	TerrainMaterial layer = g_TerrainMaterials[index];
	if ( index != (uint)g_nDetailLayer )
		return Terrain_SampleLayer( layer, context.TileUV, context.TileDdx, context.TileDdy, height );

	float2 layerUV = context.TileUV * layer.uvscale;
	float2 tile = floor( layerUV );
	TerrainSurfaceSample sample = SampleTerrainTile( layer, tile, context );
	if ( g_flRotationChance > 0.0 && g_flRotationEdgeBlend > 0.0 )
	{
		float2 fromCenter = frac( layerUV ) - 0.5;
		float2 blend = SurfaceTileEdgeWeight( fromCenter, g_flRotationEdgeBlend );
		float2 nextX = float2( sign( fromCenter.x ), 0.0 );
		float2 nextY = float2( 0.0, sign( fromCenter.y ) );
		if ( blend.x > 0.0 )
			sample = BlendTerrainTiles( sample, SampleTerrainTile( layer, tile + nextX, context ), blend.x );
		if ( blend.y > 0.0 )
		{
			TerrainSurfaceSample neighbor = SampleTerrainTile( layer, tile + nextY, context );
			if ( blend.x > 0.0 )
				neighbor = BlendTerrainTiles( neighbor, SampleTerrainTile( layer, tile + nextX + nextY, context ), blend.x );
			sample = BlendTerrainTiles( sample, neighbor, blend.y );
		}
	}

	Material result = Material::Init();
	result.Albedo = sample.Color * ( 1.0 + context.MacroVariation * float3( 0.45, 0.40, 0.34 ) );
	result.Roughness = saturate( sample.Roughness + context.MacroVariation * 0.13 );
	float normalZ = sqrt( saturate( 1.0 - dot( sample.NormalXY, sample.NormalXY ) ) );
	result.Normal = normalize( float3( sample.NormalXY * layer.normalstrength, max( normalZ, 0.001 ) ) );
	result.AmbientOcclusion = lerp( 1.0, sample.AO, g_flAmbientOcclusionStrength );
	result.Metalness = layer.metalness;
	ApplyGroundWetnessFromField( result.Albedo, result.Roughness, result.Normal, float3( 0.0, 0.0, 1.0 ), context.Wetness, 1.0, sample.Height );
	height = sample.Height * layer.heightstrength;
	return result;
}

void AccumulateTerrainSurface( inout Material result, Material layer, float weight )
{
	result.Albedo += layer.Albedo * weight;
	result.Normal += layer.Normal * weight;
	result.Roughness += layer.Roughness * weight;
	result.AmbientOcclusion += layer.AmbientOcclusion * weight;
	result.Metalness += layer.Metalness * weight;
}

Material EmptyTerrainSurface()
{
	Material result = Material::Init();
	result.Albedo = 0;
	result.Normal = 0;
	result.Roughness = 0;
	result.AmbientOcclusion = 0;
	result.Metalness = 0;
	return result;
}

Material SampleTerrainSurfacePair( CompactTerrainMaterial pair, TerrainSurfaceContext context )
{
	float baseHeight;
	Material baseLayer = SampleTerrainSurfaceLayer( pair.BaseTextureId, context, baseHeight );
	float blend = pair.GetNormalizedBlend();
	if ( blend <= 0.0 || pair.BaseTextureId == pair.OverlayTextureId )
		return baseLayer;

	float overlayHeight;
	Material overlay = SampleTerrainSurfaceLayer( pair.OverlayTextureId, context, overlayHeight );
	if ( Terrain::Get().HeightBlending )
		blend = Terrain_HeightBlendWeight( blend, baseHeight, overlayHeight, Terrain::Get().HeightBlendSharpness );

	Material result = EmptyTerrainSurface();
	AccumulateTerrainSurface( result, baseLayer, 1.0 - blend );
	AccumulateTerrainSurface( result, overlay, blend );
	return result;
}

Material SampleTerrainSurface( float3 localPosition, float3 worldPosition, uint4 controlBits, float4 weights )
{
	float2 localDdx = ddx( localPosition.xy );
	float2 localDdy = ddy( localPosition.xy );
	CompactTerrainMaterial corners[4];
	bool useSurfaceDetail = false;
	[unroll]
	for ( int i = 0; i < 4; i++ )
	{
		corners[i] = CompactTerrainMaterial::Decode( controlBits[i] );
		useSurfaceDetail = useSurfaceDetail || ( weights[i] > 0.0 &&
			( corners[i].BaseTextureId == (uint)g_nDetailLayer || corners[i].OverlayTextureId == (uint)g_nDetailLayer ) );
	}
	if ( !useSurfaceDetail )
		return Terrain::Sample( localPosition.xy, localDdx, localDdy, controlBits, weights );

	TerrainSurfaceContext context;
	context.TileUV = localPosition.xy / TERRAIN_SPLAT_TILE_UNITS;
	context.TileDdx = localDdx / TERRAIN_SPLAT_TILE_UNITS;
	context.TileDdy = localDdy / TERRAIN_SPLAT_TILE_UNITS;
	context.View = float3( 0.0, 0.0, 1.0 );
	if ( g_flParallaxDepthCentimeters > 0.0 )
	{
		float3 view = mul( (float3x3)Terrain::Get().TransformInv, CalculatePositionToCameraDirWs( worldPosition ) );
		view = normalize( view );
		float3 geometryNormal = Terrain::SampleNormal( Terrain::LocalToUV( localPosition.xy ) );
		context.View = float3( view.xy, dot( view, geometryNormal ) );
	}

	// Evaluate once for the painted detail layer, before the terrain layers blend.
	context.Wetness = SampleGroundWetnessField( worldPosition );
	context.MacroVariation = 0.0;
	if ( g_flMacroVariationStrength > 0.0 )
		context.MacroVariation = SurfaceMacroNoise( worldPosition / 39.3700787, g_flMacroVariationSizeMeters ) * g_flMacroVariationStrength;

	if ( all( controlBits == controlBits.x ) )
		return SampleTerrainSurfacePair( corners[0], context );

	Material result = EmptyTerrainSurface();
	if ( Terrain::Get().HeightBlending )
	{
		[loop]
		for ( int corner = 0; corner < 4; corner++ )
		{
			if ( weights[corner] > 0.0 )
				AccumulateTerrainSurface( result, SampleTerrainSurfacePair( corners[corner], context ), weights[corner] );
		}
		return result;
	}

	uint ids00[4], ids10[4], ids01[4], ids11[4];
	float weights00[4], weights10[4], weights01[4], weights11[4];
	corners[0].GetMaterialStack( ids00, weights00 );
	corners[1].GetMaterialStack( ids10, weights10 );
	corners[2].GetMaterialStack( ids01, weights01 );
	corners[3].GetMaterialStack( ids11, weights11 );
	uint indices[4];
	float blendedWeights[4];
	Terrain_MergeBilinearStacks( ids00, weights00, weights.x, ids10, weights10, weights.y,
		ids01, weights01, weights.z, ids11, weights11, weights.w, indices, blendedWeights );

	float totalWeight = blendedWeights[0] + blendedWeights[1] + blendedWeights[2] + blendedWeights[3];
	[loop]
	for ( int layer = 0; layer < 4; layer++ )
	{
		if ( blendedWeights[layer] > 0.0 )
		{
			float height;
			Material sample = SampleTerrainSurfaceLayer( indices[layer], context, height );
			AccumulateTerrainSurface( result, sample, blendedWeights[layer] / totalWeight );
		}
	}
	return result;
}
