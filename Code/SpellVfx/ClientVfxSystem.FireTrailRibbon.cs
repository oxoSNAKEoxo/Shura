using System;
using Sandbox;

namespace SpellVfx;

public sealed partial class ClientVfxSystem
{
	private const int TrailPointsPerSlot = 48;
	private const int MaxFireTrailVertices = 32_768;

	private readonly record struct FireTrailPoint( Vector3 Base, Vector3 Tip, float Time, float Distance );
	private readonly FireTrailPoint[] _fireTrailPoints = new FireTrailPoint[MaxFireTrails * TrailPointsPerSlot];
	private readonly Vertex[] _fireTrailRibbonVertices = new Vertex[MaxFireTrailVertices];
	private readonly Vertex[] _fireTrailFlameVertices = new Vertex[MaxFlameParticles * OctagonVerticesPerParticle];

	private void RecordFireTrailPoint( ref FireTrailSlot trail, int index, FireTrailPoint point )
	{
		int ringIndex = (trail.PointStart + trail.PointCount) % TrailPointsPerSlot;
		_fireTrailPoints[index * TrailPointsPerSlot + ringIndex] = point;
		if ( trail.PointCount < TrailPointsPerSlot )
			trail.PointCount++;
		else
			trail.PointStart = (trail.PointStart + 1) % TrailPointsPerSlot;
	}

	private void PruneFireTrailPoints( ref FireTrailSlot trail, int index )
	{
		float cutoff = trail.Age - trail.RibbonLife;
		while ( trail.PointCount > 0 && GetFireTrailPoint( in trail, index, 0 ).Time < cutoff )
		{
			trail.PointStart = (trail.PointStart + 1) % TrailPointsPerSlot;
			trail.PointCount--;
		}
	}

	private FireTrailPoint GetFireTrailPoint( in FireTrailSlot trail, int index, int pointIndex )
		=> _fireTrailPoints[index * TrailPointsPerSlot + (trail.PointStart + pointIndex) % TrailPointsPerSlot];

	private void DrawFireTrailRibbons()
	{
		Material material = Manifest.FireSlashRibbonMaterial;
		if ( material is null ) return;

		Vector3 camera = Graphics.CameraPosition;
		Vector3 cameraForward = Graphics.CameraRotation.Forward;
		int count = 0;

		for ( int i = 0; i < _fireTrails.Length; i++ )
		{
			ref readonly FireTrailSlot trail = ref _fireTrails[i];
			if ( trail.PointCount < 2 || trail.RibbonLife <= 0.001f || trail.Tier >= SpellVfxDistanceTier.FarSilhouette )
				continue;

			int subdivisions = trail.Tier == SpellVfxDistanceTier.MidReduced ? 2 : 4;
			int needed = (trail.PointCount - 1) * subdivisions * 6;
			if ( count + needed > _fireTrailRibbonVertices.Length )
				continue;

			// Compute total arc length along the outer blade Tip (fallback to midpoint if Tip barely moves).
			int lastIdx = trail.PointCount - 1;
			float tipTotalLength = 0f;
			float midTotalLength = 0f;
			FireTrailPoint firstPt = GetFireTrailPoint( in trail, i, 0 );
			Vector3 prevTipRef = firstPt.Tip;
			Vector3 prevMidRef = (firstPt.Base + firstPt.Tip) * 0.5f;
			for ( int seg = 1; seg <= lastIdx; seg++ )
			{
				FireTrailPoint pt = GetFireTrailPoint( in trail, i, seg );
				Vector3 midRef = (pt.Base + pt.Tip) * 0.5f;
				tipTotalLength += (pt.Tip - prevTipRef).Length;
				midTotalLength += (midRef - prevMidRef).Length;
				prevTipRef = pt.Tip;
				prevMidRef = midRef;
			}
			bool useTipLength = tipTotalLength >= 0.01f;
			float totalLength = useTipLength ? tipTotalLength : midTotalLength;
			if ( totalLength < 0.01f )
				continue;

			float tierOpacity = trail.Tier == SpellVfxDistanceTier.MidReduced ? 0.65f : 1.0f;
			float u = 1f;
			FireTrailPoint p0 = GetFireTrailPoint( in trail, i, 0 );
			ResolveTrailSegmentEnds( in p0, in p0, GetFireTrailPoint( in trail, i, 1 ), trail.FallbackRadius, camera, out Vector3 prevBase, out Vector3 prevTip );
			float prevAge = Math.Clamp( (trail.Age - p0.Time) / trail.RibbonLife, 0f, 1f );
			MakeTrailEdgeVertices( prevBase, prevTip, u, prevAge, trail.Age, tierOpacity, camera, cameraForward, out Vertex prevVBase, out Vertex prevVTip );

			for ( int seg = 0; seg < lastIdx; seg++ )
			{
				FireTrailPoint a = GetFireTrailPoint( in trail, i, seg );
				FireTrailPoint b = GetFireTrailPoint( in trail, i, seg + 1 );
				FireTrailPoint prev = seg > 0 ? GetFireTrailPoint( in trail, i, seg - 1 ) : a;
				FireTrailPoint next = seg + 1 < lastIdx ? GetFireTrailPoint( in trail, i, seg + 2 ) : b;

				Vector3 baseTanA = (b.Base - prev.Base) * 0.5f;
				Vector3 baseTanB = (next.Base - a.Base) * 0.5f;
				Vector3 tipTanA = (b.Tip - prev.Tip) * 0.5f;
				Vector3 tipTanB = (next.Tip - a.Tip) * 0.5f;

				float segLen = useTipLength
					? (b.Tip - a.Tip).Length
					: ((b.Base + b.Tip) * 0.5f - (a.Base + a.Tip) * 0.5f).Length;
				float uSpan = segLen / totalLength;

				for ( int sub = 1; sub <= subdivisions; sub++ )
				{
					float t = sub / (float)subdivisions;
					Vector3 interpBase = Hermite( a.Base, baseTanA, b.Base, baseTanB, t );
					Vector3 interpTip = Hermite( a.Tip, tipTanA, b.Tip, tipTanB, t );
					float interpTime = Blend( a.Time, b.Time, t );
					float age01 = Math.Clamp( (trail.Age - interpTime) / trail.RibbonLife, 0f, 1f );
					float segU = Math.Clamp( u - t * uSpan, 0f, 1f );

					Vector3 tangent = (b.Tip + b.Base - (a.Tip + a.Base)) * 0.5f;
					AdjustCompactTrailEnds( ref interpBase, ref interpTip, tangent, trail.FallbackRadius, camera );

					MakeTrailEdgeVertices( interpBase, interpTip, segU, age01, trail.Age, tierOpacity, camera, cameraForward, out Vertex currVBase, out Vertex currVTip );

					_fireTrailRibbonVertices[count++] = prevVBase;
					_fireTrailRibbonVertices[count++] = prevVTip;
					_fireTrailRibbonVertices[count++] = currVBase;
					_fireTrailRibbonVertices[count++] = currVBase;
					_fireTrailRibbonVertices[count++] = prevVTip;
					_fireTrailRibbonVertices[count++] = currVTip;

					prevVBase = currVBase;
					prevVTip = currVTip;
				}
				u -= uSpan;
			}
		}

		// Warmup PSO behind loading screen on the main camera.
		if ( _warmupFramesRemaining > 0 && count + 6 <= _fireTrailRibbonVertices.Length )
		{
			Vector3 anchor = camera + cameraForward * 120f;
			Vertex v0 = new( anchor - Vector3.Up * 2f ) { TexCoord0 = new Vector4( 0f, 0f, 0.01f, 0f ), TexCoord1 = new Vector4( 1f, 0f, 0.05f, 120f ) };
			Vertex v1 = new( anchor + Vector3.Up * 2f ) { TexCoord0 = new Vector4( 0f, 1f, 0.01f, 0f ), TexCoord1 = new Vector4( 1f, 0f, 0.05f, 120f ) };
			Vertex v2 = new( anchor + Vector3.Right * 2f - Vector3.Up * 2f ) { TexCoord0 = new Vector4( 1f, 0f, 0.01f, 0f ), TexCoord1 = new Vector4( 1f, 0f, 0.05f, 120f ) };
			Vertex v3 = new( anchor + Vector3.Right * 2f + Vector3.Up * 2f ) { TexCoord0 = new Vector4( 1f, 1f, 0.01f, 0f ), TexCoord1 = new Vector4( 1f, 0f, 0.05f, 120f ) };
			_fireTrailRibbonVertices[count++] = v0;
			_fireTrailRibbonVertices[count++] = v1;
			_fireTrailRibbonVertices[count++] = v2;
			_fireTrailRibbonVertices[count++] = v2;
			_fireTrailRibbonVertices[count++] = v1;
			_fireTrailRibbonVertices[count++] = v3;
		}

		if ( count > 0 )
			Graphics.Draw( _fireTrailRibbonVertices.AsSpan( 0, count ), count, material, null, Graphics.PrimitiveType.Triangles );
	}

	private void DrawFireTrailFlames()
	{
		Material material = Manifest.FireSlashFlameMaterial;
		if ( material is null ) return;

		Vector3 camera = Graphics.CameraPosition;
		Rotation cameraRot = Graphics.CameraRotation;
		Vector3 cameraForward = cameraRot.Forward;
		int count = 0;

		if ( _flameParticlePool.IsValid() && _flameParticlePool.ParticleCount > 0 )
		{
			foreach ( Particle p in _flameParticlePool.Particles )
			{
				if ( p.Sequence != FireTrailSequence || p.Alpha <= 0f || p.Size.x <= 0f || p.Size.y <= 0f )
					continue;
				if ( count + OctagonVerticesPerParticle > _fireTrailFlameVertices.Length )
					break;

				Vector3 pos = p.Position;
				float viewDepth = Vector3.Dot( pos - camera, cameraForward );
				if ( viewDepth <= 0.1f )
					continue;

				Vector3 toCamera = (camera - pos).Normal;
				Vector3 right = Vector3.Cross( Vector3.Up, toCamera ).Normal;
				if ( right.LengthSquared < 0.001f )
					right = cameraRot.Right;
				Vector3 up = Vector3.Cross( toCamera, right ).Normal;

				Vector3 projectedVelocity = p.Velocity - toCamera * Vector3.Dot( toCamera, p.Velocity );
				if ( projectedVelocity.LengthSquared > 0.001f )
				{
					up = p.Velocity.Normal;
					right = Vector3.Cross( up, toCamera ).Normal;
				}

				// Niagara pivot (0.5, 0.75) from FireParticleBatch.cs.
				Vector3 center = pos + up * (p.Size.y * 0.25f);
				Vector3 halfRight = right * (p.Size.x * 0.5f);
				Vector3 halfUp = up * (p.Size.y * 0.5f);

				float life = MathF.Max( 0.01f, p.HitPos.x );
				float age01 = Math.Clamp( p.HitTime / life, 0f, 1f );
				float lifetimeFade = age01 < 0.75f ? 1f : Math.Clamp( (1f - age01) / 0.25f, 0f, 1f );
				float noiseScale = p.Angles.pitch > 0.01f ? p.Angles.pitch : 0.85f;
				float apparent = MathF.Max( p.Size.x, p.Size.y ) / MathF.Max( 1f, viewDepth );

				AppendSlashFlameOctagon( center, halfRight, halfUp, p.Alpha, _fireVfxSimTime,
					new Vector4( noiseScale, lifetimeFade, apparent, viewDepth ), ref count );
			}
		}

		AppendFireTetherFlames( camera, cameraForward, ref count );
		// Warmup PSO behind loading screen on the main camera.
		if ( _warmupFramesRemaining > 0 && count + 6 <= _fireTrailFlameVertices.Length )
		{
			Vector3 anchor = camera + cameraForward * 120f;
			Vector4 tc1 = new( 0.85f, 0.01f, 0.05f, 120f );
			Vertex ul = new( anchor - Vector3.Right + Vector3.Up ) { TexCoord0 = new Vector4( 0f, 0f, 0.01f, 0f ), TexCoord1 = tc1 };
			Vertex ur = new( anchor + Vector3.Right + Vector3.Up ) { TexCoord0 = new Vector4( 1f, 0f, 0.01f, 0f ), TexCoord1 = tc1 };
			Vertex ll = new( anchor - Vector3.Right - Vector3.Up ) { TexCoord0 = new Vector4( 0f, 1f, 0.01f, 0f ), TexCoord1 = tc1 };
			Vertex lr = new( anchor + Vector3.Right - Vector3.Up ) { TexCoord0 = new Vector4( 1f, 1f, 0.01f, 0f ), TexCoord1 = tc1 };
			_fireTrailFlameVertices[count++] = ul;
			_fireTrailFlameVertices[count++] = ur;
			_fireTrailFlameVertices[count++] = ll;
			_fireTrailFlameVertices[count++] = ll;
			_fireTrailFlameVertices[count++] = ur;
			_fireTrailFlameVertices[count++] = lr;
		}

		if ( count > 0 )
			Graphics.Draw( _fireTrailFlameVertices.AsSpan( 0, count ), count, material, null, Graphics.PrimitiveType.Triangles );
	}

	private void AppendSlashFlameOctagon( Vector3 center, Vector3 halfRight, Vector3 halfUp, float alpha, float time,
		Vector4 channels, ref int count )
	{
		Vertex v0 = MakeSlashFlameVertex( 0, center, halfRight, halfUp, alpha, time, channels );
		for ( int k = 1; k < 7; k++ )
		{
			_fireTrailFlameVertices[count++] = v0;
			_fireTrailFlameVertices[count++] = MakeSlashFlameVertex( k, center, halfRight, halfUp, alpha, time, channels );
			_fireTrailFlameVertices[count++] = MakeSlashFlameVertex( k + 1, center, halfRight, halfUp, alpha, time, channels );
		}
	}

	private static Vertex MakeSlashFlameVertex( int index, Vector3 center, Vector3 halfRight, Vector3 halfUp,
		float alpha, float time, Vector4 channels )
		=> new( center + halfRight * OctagonOffsets[index].x + halfUp * OctagonOffsets[index].y )
		{
			TexCoord0 = new Vector4( OctagonUvs[index].x, OctagonUvs[index].y, alpha, time ),
			TexCoord1 = channels
		};

	private static void ResolveTrailSegmentEnds( in FireTrailPoint p, in FireTrailPoint prev, in FireTrailPoint next,
		float fallbackRadius, Vector3 camera, out Vector3 segBase, out Vector3 segTip )
	{
		segBase = p.Base;
		segTip = p.Tip;
		Vector3 tangent = (next.Tip + next.Base - (prev.Tip + prev.Base)) * 0.5f;
		AdjustCompactTrailEnds( ref segBase, ref segTip, tangent, fallbackRadius, camera );
	}

	private static void AdjustCompactTrailEnds( ref Vector3 segBase, ref Vector3 segTip, Vector3 tangent, float fallbackRadius, Vector3 camera )
	{
		if ( (segTip - segBase).LengthSquared >= 0.25f )
			return;

		Vector3 mid = (segBase + segTip) * 0.5f;
		Vector3 toCam = (camera - mid).Normal;
		Vector3 dir = tangent.LengthSquared > 0.001f ? tangent.Normal : Vector3.Forward;
		Vector3 side = Vector3.Cross( toCam, dir ).Normal;
		if ( side.LengthSquared < 0.001f )
			side = Vector3.Up;
		segBase = mid - side * fallbackRadius;
		segTip = mid + side * fallbackRadius;
	}

	private static void MakeTrailEdgeVertices( Vector3 segBase, Vector3 segTip, float u, float age01, float simTime, float tierOpacity,
		Vector3 camera, Vector3 cameraForward, out Vertex vBase, out Vertex vTip )
	{
		// Exact Shura FireSlashRibbon.cs UV orientation:
		// u: 0 at blade head (left bright streak of slash_ribbon_body), 1 at tail (right edge).
		// v: 0 at Tip (top bright edge of slash_ribbon_body/core), 1 at Base (bottom taper).
		float fade = (age01 < 0.75f ? 1f : Math.Clamp( (1f - age01) / 0.25f, 0f, 1f )) * tierOpacity;
		float width = (segTip - segBase).Length;
		float depthBase = MathF.Max( 1f, Vector3.Dot( segBase - camera, cameraForward ) );
		float depthTip = MathF.Max( 1f, Vector3.Dot( segTip - camera, cameraForward ) );

		vBase = new Vertex( segBase )
		{
			TexCoord0 = new Vector4( u, 1f, fade, simTime ),
			TexCoord1 = new Vector4( 1f, 0f, width / depthBase, depthBase )
		};
		vTip = new Vertex( segTip )
		{
			TexCoord0 = new Vector4( u, 0f, fade, simTime ),
			TexCoord1 = new Vector4( 1f, 0f, width / depthTip, depthTip )
		};
	}

	private static Vector3 Hermite( Vector3 a, Vector3 tanA, Vector3 b, Vector3 tanB, float t )
	{
		float t2 = t * t;
		float t3 = t2 * t;
		return a * (2f * t3 - 3f * t2 + 1f)
			+ tanA * (t3 - 2f * t2 + t)
			+ b * (-2f * t3 + 3f * t2)
			+ tanB * (t3 - t2);
	}
}
