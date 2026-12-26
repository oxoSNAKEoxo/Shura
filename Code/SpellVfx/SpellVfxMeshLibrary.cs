using System;
using System.Collections.Generic;
using Sandbox;

namespace SpellVfx;

/// <summary>
/// Procedural low-poly mesh library for the Borealis 80/20 Spell VFX system.
/// Hard Charter ceilings:
/// - At most 250-300 triangles per primitive mesh (zero bevels).
/// - Mandatory LOD1 switch at 20 m.
/// </summary>
public static class SpellVfxMeshLibrary
{
	public const int ProjectileLod0TriangleCount = 112;
	public const int ProjectileLod1TriangleCount = 30;
	public const int FireballHeadLod0TriangleCount = 180;
	public const int FireballHeadLod1TriangleCount = 56;
	public const int FireballTrailLod0TriangleCount = 156;
	public const int FireballTrailLod1TriangleCount = 40;
	public const int ImpactShellTriangleCount = 48;
	public const int DebrisFlakeTriangleCount = 48;

	public static Model ProjectileCoreLod0 { get; private set; }
	public static Model ProjectileCoreLod1 { get; private set; }
	public static Model FireballHeadLod0 { get; private set; }
	public static Model FireballHeadLod1 { get; private set; }
	public static Model FireballTrailLod0 { get; private set; }
	public static Model FireballTrailLod1 { get; private set; }
	public static Model ImpactBurstShell { get; private set; }
	public static Model DebrisFlake { get; private set; }

	// Exact Fireball head silhouette sampled from Shura SM_ky_sphereHarf03.FBX
	// mapped directly onto +X (nose uv.y=0 -> rear rim uv.y=1), scaled to 90 cm (35.43 u) diameter
	// with Shura's 11/8 = 1.375 axial elongation (45.3 u length).
	private static readonly Vector2[] FireballHeadProfile =
	{
		new(  19.50f,  0.00f ),
		new(  18.60f,  3.20f ),
		new(  15.90f,  6.10f ),
		new(  11.65f,  8.95f ),
		new(   6.15f, 11.45f ),
		new(  -0.40f, 13.75f ),
		new(  -7.75f, 15.65f ),
		new( -16.20f, 17.15f ),
		new( -25.80f, 17.72f ),
	};

	// Exact Fireball trail sleeve silhouette sampled from Shura SM_ky_cylinderBend04.FBX
	// mapped directly onto +X (front collar uv.y=0 -> tapered rear tip uv.y=1).
	private static readonly Vector2[] FireballTrailProfile =
	{
		new(   0.00f,  9.60f ),
		new(  -7.50f,  9.45f ),
		new( -15.50f,  8.95f ),
		new( -24.50f,  8.05f ),
		new( -34.50f,  6.65f ),
		new( -44.50f,  4.85f ),
		new( -51.50f,  2.75f ),
		new( -56.50f,  0.00f ),
	};

	private static bool _initialized;

	public static void EnsureInitialized()
	{
		if ( _initialized )
			return;

		float lodDist = 20f * SpellVfxScalabilityOptions.InchesPerMeter;

		// Generic directional teardrop spearhead along +X: 8 radial x 7 rings -> 112 tris.
		Mesh lod0Mesh = BuildSpindleMesh( radialSegments: 8, rings: 7, length: 44f, maxRadius: 12f );
		Mesh lod1Mesh = BuildSpindleMesh( radialSegments: 5, rings: 3, length: 44f, maxRadius: 11f );
		Mesh shellMesh = BuildSpindleMesh( radialSegments: 8, rings: 3, length: 28f, maxRadius: 22f );

		// Autonomous Fireball head shell: 12x8 = 180 tris LOD0, 8x4 = 56 tris LOD1.
		Material fireMat = Material.Load( SpellVfxManifest.FireMaterialPath );
		Material fireTrailMat = Material.Load( SpellVfxManifest.FireTrailMaterialPath ) ?? fireMat;

		Mesh headLod0 = BuildProfileLatheMesh( FireballHeadProfile, radialSegments: 12, twistRadians: 0.35f, fireMat, closeTip: true, closeTail: false );
		Mesh headLod1 = BuildProfileLatheMesh( DownsampleProfile( FireballHeadProfile, 5 ), radialSegments: 8, twistRadians: 0f, fireMat, closeTip: true, closeTail: false );

		// Autonomous Fireball trailing sleeve: 12x7 = 156 tris LOD0, 8x3 = 40 tris LOD1.
		Mesh trailLod0 = BuildProfileLatheMesh( FireballTrailProfile, radialSegments: 12, twistRadians: 0.60f, fireTrailMat, closeTip: false, closeTail: true );
		Mesh trailLod1 = BuildProfileLatheMesh( DownsampleProfile( FireballTrailProfile, 4 ), radialSegments: 8, twistRadians: 0f, fireTrailMat, closeTip: false, closeTail: true );

		ProjectileCoreLod0 = new ModelBuilder()
			.WithName( "spell_vfx_projectile_lod0" )
			.AddMesh( lod0Mesh, 0 )
			.AddMesh( lod1Mesh, 1 )
			.WithLodDistance( 1, lodDist )
			.Create();

		ProjectileCoreLod1 = new ModelBuilder()
			.WithName( "spell_vfx_projectile_lod1" )
			.AddMesh( lod1Mesh, 0 )
			.Create();

		FireballHeadLod0 = new ModelBuilder()
			.WithName( "spell_vfx_fireball_head_lod0" )
			.AddMesh( headLod0, 0 )
			.AddMesh( headLod1, 1 )
			.WithLodDistance( 1, lodDist )
			.Create();

		FireballHeadLod1 = new ModelBuilder()
			.WithName( "spell_vfx_fireball_head_lod1" )
			.AddMesh( headLod1, 0 )
			.Create();

		FireballTrailLod0 = new ModelBuilder()
			.WithName( "spell_vfx_fireball_trail_lod0" )
			.AddMesh( trailLod0, 0 )
			.AddMesh( trailLod1, 1 )
			.WithLodDistance( 1, lodDist )
			.Create();

		FireballTrailLod1 = new ModelBuilder()
			.WithName( "spell_vfx_fireball_trail_lod1" )
			.AddMesh( trailLod1, 0 )
			.Create();

		ImpactBurstShell = new ModelBuilder()
			.WithName( "spell_vfx_impact_shell" )
			.AddMesh( shellMesh, 0 )
			.Create();

		Mesh flakeMesh = BuildCinderClusterMesh( shardRadius: 2.8f, spreadRadius: 9.0f );
		DebrisFlake = new ModelBuilder()
			.WithName( "spell_vfx_debris_flake" )
			.AddMesh( flakeMesh, 0 )
			.Create();

		_initialized = true;
	}

	private static Vector2[] DownsampleProfile( Vector2[] src, int targetCount )
	{
		var dst = new Vector2[targetCount];
		for ( int i = 0; i < targetCount; i++ )
		{
			float f = (float)i / (targetCount - 1) * (src.Length - 1);
			int idx = Math.Clamp( (int)MathF.Round( f ), 0, src.Length - 1 );
			dst[i] = src[idx];
		}
		return dst;
	}

	private static Mesh BuildProfileLatheMesh( Vector2[] profile, int radialSegments, float twistRadians, Material material, bool closeTip, bool closeTail )
	{
		int rings = profile.Length - 1;
		var vertices = new List<Vertex>( (rings + 1) * (radialSegments + 1) );
		var indices = new List<int>( rings * radialSegments * 6 );

		float minX = float.MaxValue;
		float maxX = float.MinValue;
		float maxR = 0f;

		for ( int r = 0; r <= rings; r++ )
		{
			float x = profile[r].x;
			float rad = profile[r].y;
			minX = MathF.Min( minX, x );
			maxX = MathF.Max( maxX, x );
			maxR = MathF.Max( maxR, rad );

			Vector2 prev = profile[Math.Max( 0, r - 1 )];
			Vector2 next = profile[Math.Min( rings, r + 1 )];
			float dx = next.x - prev.x;
			float dr = next.y - prev.y;

			float v = (float)r / rings; // uv.y = 0 at leading nose (+X), 1 at rear (-X)
			for ( int s = 0; s <= radialSegments; s++ )
			{
				float u = (float)s / radialSegments;
				float angle = u * MathF.Tau + v * twistRadians;
				float cy = MathF.Cos( angle );
				float cz = MathF.Sin( angle );

				var pos = new Vector3( x, cy * rad, cz * rad );
				// Outward surface normal perpendicular to profile tangent (dx, dr).
				var normal = new Vector3( -dr, cy * -dx, cz * -dx ).Normal;
				if ( normal.LengthSquared < 0.001f )
					normal = r == 0 ? Vector3.Forward : Vector3.Backward;

				var tangent = new Vector4( -cz, cy, 0f, 1f );
				vertices.Add( new Vertex( pos, normal, tangent, new Vector2( u, v ) ) );
			}
		}

		int stride = radialSegments + 1;
		for ( int r = 0; r < rings; r++ )
		{
			bool atTip = closeTip && r == 0;
			bool atTail = closeTail && r == rings - 1;
			for ( int s = 0; s < radialSegments; s++ )
			{
				int a = r * stride + s;
				int b = a + 1;
				int c = a + stride;
				int d = c + 1;

				if ( atTip )
				{
					indices.Add( a );
					indices.Add( c );
					indices.Add( d );
				}
				else if ( atTail )
				{
					indices.Add( a );
					indices.Add( c );
					indices.Add( b );
				}
				else
				{
					indices.Add( a );
					indices.Add( c );
					indices.Add( d );
					indices.Add( a );
					indices.Add( d );
					indices.Add( b );
				}
			}
		}

		var mesh = new Mesh( material ?? Material.Load( SpellVfxManifest.ArcaneMaterialPath ) );
		mesh.CreateVertexBuffer( vertices.Count, vertices );
		mesh.CreateIndexBuffer( indices.Count, indices );
		mesh.Bounds = new BBox( new Vector3( minX, -maxR, -maxR ), new Vector3( maxX, maxR, maxR ) );
		return mesh;
	}

	private static Mesh BuildSpindleMesh( int radialSegments, int rings, float length, float maxRadius )
	{
		var vertices = new List<Vertex>( (rings + 1) * (radialSegments + 1) );
		var indices = new List<int>( rings * radialSegments * 6 );

		float noseX = length * 0.55f;
		float tailX = -length * 0.45f;
		var boundsMin = new Vector3( tailX, -maxRadius, -maxRadius );
		var boundsMax = new Vector3( noseX, maxRadius, maxRadius );

		for ( int r = 0; r <= rings; r++ )
		{
			float v = (float)r / rings;
			float x = noseX + (tailX - noseX) * v;
			float profile = MathF.Sin( MathF.PI * MathF.Pow( v, 0.72f ) ) * maxRadius;
			if ( r == 0 || r == rings )
				profile = 0f;

			float dv = 0.01f;
			float vNext = Math.Clamp( v + dv, 0f, 1f );
			float pNext = MathF.Sin( MathF.PI * MathF.Pow( vNext, 0.72f ) ) * maxRadius;
			float dRadius = (pNext - profile) / (-(noseX - tailX) * dv);

			for ( int s = 0; s <= radialSegments; s++ )
			{
				float u = (float)s / radialSegments;
				float angle = u * MathF.Tau;
				float cy = MathF.Cos( angle );
				float cz = MathF.Sin( angle );

				var pos = new Vector3( x, cy * profile, cz * profile );
				var radial = new Vector3( 0f, cy, cz );
				var normal = (radial - Vector3.Forward * dRadius).Normal;
				if ( normal.LengthSquared < 0.001f )
					normal = r == 0 ? Vector3.Forward : Vector3.Backward;

				var tangent = new Vector4( -cz, cy, 0f, 1f );
				vertices.Add( new Vertex( pos, normal, tangent, new Vector2( u, v ) ) );
			}
		}

		int stride = radialSegments + 1;
		for ( int r = 0; r < rings; r++ )
		{
			for ( int s = 0; s < radialSegments; s++ )
			{
				int a = r * stride + s;
				int b = a + 1;
				int c = a + stride;
				int d = c + 1;

				if ( r == 0 )
				{
					indices.Add( a );
					indices.Add( c );
					indices.Add( d );
				}
				else if ( r == rings - 1 )
				{
					indices.Add( a );
					indices.Add( c );
					indices.Add( b );
				}
				else
				{
					indices.Add( a );
					indices.Add( c );
					indices.Add( d );
					indices.Add( a );
					indices.Add( d );
					indices.Add( b );
				}
			}
		}

		var mesh = new Mesh( Material.Load( SpellVfxManifest.ArcaneMaterialPath ) );
		mesh.CreateVertexBuffer( vertices.Count, vertices );
		mesh.CreateIndexBuffer( indices.Count, indices );
		mesh.Bounds = new BBox( boundsMin, boundsMax );
		return mesh;
	}

	private static Mesh BuildCinderClusterMesh( float shardRadius, float spreadRadius )
	{
		Vector3[] offsets =
		{
			new(  0.00f * spreadRadius,  0.00f * spreadRadius,  0.10f * spreadRadius ),
			new(  0.88f * spreadRadius,  0.34f * spreadRadius, -0.22f * spreadRadius ),
			new( -0.76f * spreadRadius,  0.52f * spreadRadius,  0.38f * spreadRadius ),
			new( -0.24f * spreadRadius, -0.92f * spreadRadius, -0.18f * spreadRadius ),
		};
		float[] scales = { 1.0f, 0.72f, 0.62f, 0.80f };
		Rotation[] rotations =
		{
			Rotation.From( 18f, 12f, 25f ),
			Rotation.From( -42f, 118f, 15f ),
			Rotation.From( 64f, -72f, 140f ),
			Rotation.From( -28f, -155f, 52f ),
		};

		var vertices = new List<Vertex>( 4 * 36 );
		var indices = new List<int>( 4 * 36 );

		void AddTri( Vector3 a, Vector3 b, Vector3 c )
		{
			Vector3 n = Vector3.Cross( b - a, c - a ).Normal;
			Vector4 tan = new( (b - a).Normal, 1f );
			int start = vertices.Count;
			vertices.Add( new Vertex( a, n, tan, new Vector2( 0f, 0f ) ) );
			vertices.Add( new Vertex( b, n, tan, new Vector2( 1f, 0f ) ) );
			vertices.Add( new Vertex( c, n, tan, new Vector2( 0.5f, 1f ) ) );
			indices.Add( start );
			indices.Add( start + 1 );
			indices.Add( start + 2 );
		}

		for ( int s = 0; s < offsets.Length; s++ )
		{
			float r = shardRadius * scales[s];
			Rotation rot = rotations[s];
			Vector3 off = offsets[s];

			Vector3 top = off + rot * new Vector3( 0.35f * r, 0.08f * r, 1.35f * r );
			Vector3 bottom = off + rot * new Vector3( -0.25f * r, -0.10f * r, -1.05f * r );
			Vector3[] ring =
			{
				off + rot * new Vector3(  1.25f * r,  0.12f * r,  0.10f * r ),
				off + rot * new Vector3(  0.30f * r,  0.72f * r, -0.14f * r ),
				off + rot * new Vector3( -0.95f * r,  0.52f * r,  0.18f * r ),
				off + rot * new Vector3( -1.08f * r, -0.35f * r, -0.08f * r ),
				off + rot * new Vector3( -0.15f * r, -0.78f * r,  0.16f * r ),
				off + rot * new Vector3(  0.78f * r, -0.48f * r, -0.06f * r ),
			};

			for ( int i = 0; i < 6; i++ )
			{
				int next = (i + 1) % 6;
				AddTri( top, ring[i], ring[next] );
				AddTri( bottom, ring[next], ring[i] );
			}
		}

		float extent = spreadRadius + shardRadius * 1.5f;
		var mesh = new Mesh( Material.Load( SpellVfxManifest.FireMaterialPath ) );
		mesh.CreateVertexBuffer( vertices.Count, vertices );
		mesh.CreateIndexBuffer( indices.Count, indices );
		mesh.Bounds = new BBox( new Vector3( -extent ), new Vector3( extent ) );
		return mesh;
	}
}
