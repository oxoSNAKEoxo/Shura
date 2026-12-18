import sbox.surface.v1;

public struct ImpostorVaryings
{
	public float2 QuadUv;
	public float2 Cell0;
	public float2 Cell1;
	public float2 Cell2;
	public float3 Weights;
	public float3 AxisX;
	public float3 AxisY;
	public float3 AxisZ;
}

[Features( FeatureSet.None ), AlphaTest, TwoSided, ShaderFlag( "VertexNeedsPropOrigin" ), ShaderFlag( "AnimatesVertices" )]
public struct TreeImpostor : ISurface
{
	public typealias Varyings = ImpostorVaryings;

	[Group( "Impostor", 10 ), Opacity, TextureAttribute( "RepresentativeTexture" )] Texture2D Color;
	[Group( "Impostor", 10 ), Srgb( false )] Texture2D ObjectNormal;
	[Group( "Impostor", 20 )] float GridSize = 8.0;
	[Group( "Impostor", 20 )] float3 BoundsCenter = float3( 0, 0, 250 );
	[Group( "Impostor", 20 )] float Radius = 300.0;
	[Group( "Translucent", 30 ), Range( 0.01, 0.99 )] float AlphaTestReference = 0.45;
	[Group( "Material", 40 ), Range( 0, 1 )] float MinRoughness = 0.72;
	[Group( "Fog", 300 )] bool FogEnabled = true;

	[Attribute( "ShuraClutterFadeStart" )] float ClutterFadeStart = 0.0;
	[Attribute( "ShuraClutterFadeEnd" )] float ClutterFadeEnd = 0.0;
	[Attribute( "ShuraImpostorDiffuseScale" )] float ShadowUnshadowedDiffuse = 0.85;
	[Attribute( "ShuraImpostorSpecularScale" )] float ImpostorSpecularScale = 0.25;

	public void Vertex( inout WorldVertexInput v, inout Varyings values )
	{
		float3 axisX = normalize( v.TangentU );
		float3 axisY = normalize( -v.Normal );
		float3 axisZ = normalize( cross( axisX, axisY ) );

		float instScale = length( v.Position - v.ObjectOrigin ) / max( length( v.ObjectPosition ), 0.001 );
		float3 worldCenter = v.ObjectOrigin + ( axisX * BoundsCenter.x + axisY * BoundsCenter.y + axisZ * BoundsCenter.z ) * instScale;

		float3 toCam = normalize( v.Camera - worldCenter );
		float3 upRef = abs( toCam.z ) > 0.999 ? float3( 1, 0, 0 ) : float3( 0, 0, 1 );
		float3 bbRight = normalize( cross( upRef, toCam ) );
		float3 bbUp = cross( toCam, bbRight );

		float2 corner = v.Uv * 2.0 - 1.0;
		v.Position = worldCenter + ( bbRight * corner.x + bbUp * corner.y ) * ( Radius * instScale );
		v.Normal = toCam;
		v.TangentU = bbRight;
		v.TangentV = bbUp;

		float3 localDir = float3( dot( toCam, axisX ), dot( toCam, axisY ), max( dot( toCam, axisZ ), 0.0 ) );
		localDir = normalize( localDir );
		float3 oct = localDir / max( abs( localDir.x ) + abs( localDir.y ) + abs( localDir.z ), 0.0001 );
		float2 octUv = saturate( float2( oct.x + oct.y, oct.y - oct.x ) * 0.5 + 0.5 );

		float maxIdx = max( GridSize - 1.0, 1.0 );
		float2 gridPos = octUv * maxIdx;
		float2 cell = min( floor( gridPos ), maxIdx - 1.0 );
		float2 f = gridPos - cell;

		float2 c0 = cell;
		float2 c1;
		float2 c2 = cell + float2( 1.0, 1.0 );
		float3 weights;
		if ( f.x > f.y )
		{
			c1 = cell + float2( 1.0, 0.0 );
			weights = float3( 1.0 - f.x, f.x - f.y, f.y );
		}
		else
		{
			c1 = cell + float2( 0.0, 1.0 );
			weights = float3( 1.0 - f.y, f.y - f.x, f.x );
		}

		values.QuadUv = v.Uv;
		values.Cell0 = c0;
		values.Cell1 = c1;
		values.Cell2 = c2;
		values.Weights = weights;
		values.AxisX = axisX;
		values.AxisY = axisY;
		values.AxisZ = axisZ;
	}

	public void Evaluate( SurfaceInput<Varyings> i, inout SurfaceOutput o )
	{
		float2 localUv = clamp( float2( i.Varyings.QuadUv.x, 1.0 - i.Varyings.QuadUv.y ), 0.004, 0.996 );
		float invGrid = 1.0 / max( GridSize, 1.0 );

		float2 uv0 = ( i.Varyings.Cell0 + localUv ) * invGrid;
		float2 uv1 = ( i.Varyings.Cell1 + localUv ) * invGrid;
		float2 uv2 = ( i.Varyings.Cell2 + localUv ) * invGrid;
		float3 w = pow( max( i.Varyings.Weights, 0.0 ), 2.5 );
		w /= max( w.x + w.y + w.z, 0.0001 );

		float4 c0 = i.Sample( Color, uv0 );
		float4 c1 = i.Sample( Color, uv1 );
		float4 c2 = i.Sample( Color, uv2 );

		float alpha = c0.a * w.x + c1.a * w.y + c2.a * w.z;
		float3 albedo = ( c0.rgb * c0.a * w.x + c1.rgb * c1.a * w.y + c2.rgb * c2.a * w.z ) / max( alpha, 0.001 );

		float3 n0 = i.Sample( ObjectNormal, uv0 ).rgb * 2.0 - 1.0;
		float3 n1 = i.Sample( ObjectNormal, uv1 ).rgb * 2.0 - 1.0;
		float3 n2 = i.Sample( ObjectNormal, uv2 ).rgb * 2.0 - 1.0;
		float3 nLocal = n0 * c0.a * w.x + n1 * c1.a * w.y + n2 * c2.a * w.z;
		nLocal = length( nLocal ) > 0.001 ? normalize( nLocal ) : float3( 0, 0, 1 );

		o.Albedo = albedo;
		o.Opacity = alpha * ( i.AlphaReference / max( AlphaTestReference, 0.001 ) );
		o.Normal = normalize( i.Varyings.AxisX * nLocal.x + i.Varyings.AxisY * nLocal.y + i.Varyings.AxisZ * nLocal.z );
		o.Roughness = MinRoughness;
		o.Metalness = 0.0;
		o.Specular = ImpostorSpecularScale > 0.001;
		o.SpecularScale = ImpostorSpecularScale;
		o.DiffuseScale = ShadowUnshadowedDiffuse;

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
	}

	public float3 SunLight( SurfaceOutput m, SurfaceInput<Varyings> i, LightSample light )
	{
		float ndl = dot( m.Normal, light.Direction );
		float wrapped = saturate( ( ndl + 0.5 ) / 1.5 );
		return m.Albedo * light.Color * max( wrapped - saturate( ndl ), 0.0 ) * 0.15 * light.Attenuation;
	}
}
