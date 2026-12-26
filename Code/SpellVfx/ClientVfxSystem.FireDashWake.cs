using System;
using Sandbox;

namespace SpellVfx;

public sealed partial class ClientVfxSystem
{
	private const int DashWakePointsPerSlot = 40;
	private const int MaxDashWakeVertices = 48_000;
	private const float DashWakeSpacing = 12f;

	private readonly record struct DashWakePoint( Vector3 Position, float Time, float Distance );
	private readonly record struct DashWakeContourPoint( Vector2 Position, Vector2 Normal );
	private readonly record struct DashWakeSection( Vector3 Center, Vector3 Side, Vector3 Up, float Scale, float Opacity,
		float OpeningOpacity, float Uv );
	private readonly DashWakePoint[] _dashWakePoints = new DashWakePoint[MaxFireDashes * DashWakePointsPerSlot];
	private static readonly DashWakeContourPoint[] DashWakeContour = CreateDashWakeContour();

	private static DashWakeContourPoint[] CreateDashWakeContour()
	{
		// Half of the rear silhouette in inches, relative to the preview's waist anchor.
		Vector2[] half =
		[
			new( 0f, 33f ), new( 4.1f, 32f ), new( 5.3f, 27f ), new( 3.8f, 22f ),
			new( 10.1f, 20f ), new( 13.2f, 15f ), new( 15.6f, 1f ), new( 15.5f, -6f ),
			new( 12.2f, -8f ), new( 10f, 6f ), new( 8.3f, 9f ), new( 8.8f, -7f ),
			new( 8.6f, -18f ), new( 7.4f, -36f ), new( 6.2f, -39f ), new( 3.1f, -38f ),
			new( 2.8f, -25f ), new( 2f, -16f ), new( 0f, -13f )
		];
		int length = half.Length * 2 - 2;
		var smooth = new Vector2[length * 2];
		Vector2 PositionAt( int index )
		{
			if ( index < half.Length ) return half[index];
			Vector2 p = half[length - index];
			return new Vector2( -p.x, p.y );
		}
		for ( int i = 0; i < length; i++ )
		{
			Vector2 a = PositionAt( i );
			Vector2 b = PositionAt( (i + 1) % length );
			smooth[i * 2] = a + (b - a) * 0.23f;
			smooth[i * 2 + 1] = a + (b - a) * 0.77f;
		}
		var contour = new DashWakeContourPoint[smooth.Length];
		for ( int i = 0; i < smooth.Length; i++ )
		{
			Vector2 tangent = smooth[(i + 1) % smooth.Length] - smooth[(i + smooth.Length - 1) % smooth.Length];
			contour[i] = new( smooth[i], new Vector2( -tangent.y, tangent.x ).Normal );
		}
		return contour;
	}

	private void RecordDashWakeSegment( ref FireDashSlot dash, int index, Vector3 start, Vector3 delta, float length, float dt )
	{
		for ( float traveled = DashWakeSpacing - dash.WakeCredit; traveled <= length; traveled += DashWakeSpacing )
		{
			float fraction = traveled / length;
			RecordDashWakePoint( ref dash, index, new DashWakePoint( start + delta * fraction,
				dash.Age - dt * (1f - fraction), dash.Distance + traveled ) );
		}
		dash.WakeCredit = (dash.WakeCredit + length) % DashWakeSpacing;
	}

	private void RecordDashWakePoint( ref FireDashSlot dash, int index, DashWakePoint point )
	{
		int ringIndex = (dash.WakeStart + dash.WakeCount) % DashWakePointsPerSlot;
		_dashWakePoints[index * DashWakePointsPerSlot + ringIndex] = point;
		if ( dash.WakeCount < DashWakePointsPerSlot )
			dash.WakeCount++;
		else
			dash.WakeStart = (dash.WakeStart + 1) % DashWakePointsPerSlot;
	}

	private DashWakePoint GetDashWakePoint( in FireDashSlot dash, int index, int point )
		=> point == dash.WakeCount
			? new DashWakePoint( dash.PreviousPosition, dash.LastMovementTime, dash.Distance )
			: _dashWakePoints[index * DashWakePointsPerSlot + (dash.WakeStart + point) % DashWakePointsPerSlot];

	private void AppendFireDashWakes( Vector3 camera, Vector3 cameraForward, ref int count )
	{
		int vertexLimit = count + MaxDashWakeVertices;
		Span<Vertex> previous = stackalloc Vertex[DashWakeContour.Length];
		Span<Vertex> next = stackalloc Vertex[DashWakeContour.Length];
		for ( int i = 0; i < _fireDashes.Length; i++ )
		{
			ref readonly FireDashSlot dash = ref _fireDashes[i];
			if ( dash.WakeCount == 0 || dash.Distance < 0.1f || dash.WakeTier >= SpellVfxDistanceTier.FarSilhouette ) continue;

			// A coarser profile still covers the full path at the middle distance tier.
			bool near = dash.WakeTier == SpellVfxDistanceTier.NearFull;
			int stride = near ? 2 : 4;
			int openingStride = near ? 1 : 2;
			int openingVertices = DashWakeContour.Length / openingStride * 6;
			int sideVertices = dash.WakeCount * (DashWakeContour.Length / stride) * 6;
			if ( stride == 2 && count + openingVertices + sideVertices > vertexLimit )
			{
				stride = 4;
				sideVertices /= 2;
			}
			if ( count + openingVertices + sideVertices > vertexLimit ) continue;

			DashWakeSection tail = BuildDashWakeSection( in dash, i, 0 );
			BuildDashWakeRing( in tail, camera, cameraForward, stride, previous );
			AppendDashWakeOpening( in tail, camera, cameraForward, openingStride, ref count );
			int last = dash.Distance - GetDashWakePoint( in dash, i, dash.WakeCount - 1 ).Distance < 0.001f
				? dash.WakeCount - 1 : dash.WakeCount;
			for ( int j = 1; j <= last; j++ )
			{
				DashWakeSection section = BuildDashWakeSection( in dash, i, j );
				BuildDashWakeRing( in section, camera, cameraForward, stride, next );
				AppendDashWakeStrip( previous, next, stride, ref count );
				var swap = previous;
				previous = next;
				next = swap;
			}
		}
	}

	private DashWakeSection BuildDashWakeSection( in FireDashSlot dash, int index, int pointIndex )
	{
		DashWakePoint point = GetDashWakePoint( in dash, index, pointIndex );
		DashWakePoint before = GetDashWakePoint( in dash, index, Math.Max( 0, pointIndex - 1 ) );
		DashWakePoint after = GetDashWakePoint( in dash, index, Math.Min( dash.WakeCount, pointIndex + 1 ) );
		Vector3 axis = after.Position - before.Position;
		if ( axis.LengthSquared < 0.001f ) axis = point.Position - before.Position;
		if ( axis.LengthSquared < 0.001f ) axis = Vector3.Forward;
		axis = axis.Normal;
		Vector3 side = Vector3.Cross( Vector3.Up, axis ).Normal;
		if ( side.LengthSquared < 0.01f ) side = Vector3.Left;
		Vector3 up = Vector3.Cross( axis, side ).Normal;

		float age = Math.Clamp( (dash.Age - point.Time) / dash.WakeLife, 0f, 1f );
		float wave = MathF.Sin( point.Distance * 0.070f - dash.Age * 9f );
		float scale = (0.88f + 0.12f * (1f - age) + wave * 0.018f) * dash.WakeScale;
		float fade = (1f - age) * (dash.WakeTier == SpellVfxDistanceTier.NearFull ? 1f : 0.56f);
		float entry = Math.Clamp( point.Distance / 35f, 0f, 1f );
		float tip = Math.Clamp( (dash.Distance - point.Distance + 8f) / 26f, 0f, 1f );
		float opacity = fade * entry * tip * Blend( 0.8f, 1f, 0.5f + 0.5f * wave );
		float uv = Math.Clamp( point.Distance / 450f + dash.Age * 0.16f + 0.08f, 0f, 1f );
		return new( point.Position + up * (2.4f * age * dash.WakeScale), side, up, scale, opacity, fade, uv );
	}

	private static void BuildDashWakeRing( in DashWakeSection section, Vector3 camera, Vector3 cameraForward, int stride, Span<Vertex> ring )
	{
		for ( int i = 0; i < DashWakeContour.Length; i += stride )
		{
			DashWakeContourPoint profile = DashWakeContour[i];
			Vector3 position = section.Center + (section.Side * profile.Position.x + section.Up * profile.Position.y) * section.Scale;
			Vector3 normal = section.Side * profile.Normal.x + section.Up * profile.Normal.y;
			float facing = Math.Clamp( Vector3.Dot( normal, (camera - position).Normal ), 0f, 1f );
			float feather = Math.Clamp( facing * 5f, 0f, 1f );
			float grazing = 1f - facing;
			float alpha = section.Opacity * feather * (0.028f + 0.34f * grazing * grazing);
			// Neighboring sections share UVs. The longitudinal surface has no intermediate outlines.
			float u = 0.50f + 0.28f * MathF.Sin( (i / (float)DashWakeContour.Length) * MathF.Tau * 3f + section.Uv * 19f );
			ring[i] = MakeDashWakeVertex( position, camera, cameraForward, section.Scale, u, section.Uv, alpha );
		}
	}

	private void AppendDashWakeOpening( in DashWakeSection section, Vector3 camera, Vector3 cameraForward, int stride, ref int count )
	{
		Vector3 axis = Vector3.Cross( section.Side, section.Up );
		float axial = Math.Clamp( (-Vector3.Dot( axis, (camera - section.Center).Normal ) - 0.32f) / 0.68f, 0f, 1f );
		float alpha = section.OpeningOpacity * axial * axial * 0.58f;
		if ( alpha <= 0.01f ) return;

		Span<Vertex> inner = stackalloc Vertex[DashWakeContour.Length];
		Span<Vertex> outer = stackalloc Vertex[DashWakeContour.Length];
		float phase = section.Uv * 29f;
		for ( int i = 0; i < DashWakeContour.Length; i += stride )
		{
			DashWakeContourPoint profile = DashWakeContour[i];
			Vector3 position = section.Center + (section.Side * profile.Position.x + section.Up * profile.Position.y) * section.Scale;
			Vector3 n = (section.Side * profile.Normal.x + section.Up * profile.Normal.y) * section.Scale;
			float v = i / (float)DashWakeContour.Length;
			float angle = v * MathF.Tau;
			float drift = MathF.Sin( angle * 6f + phase );
			float ripple = MathF.Sin( angle * 11f - phase * 0.8f + drift * 0.65f );
			float veil = Math.Clamp( 0.68f + 0.40f * drift + 0.26f * ripple, 0f, 1f );
			Vector2 before = DashWakeContour[(i + DashWakeContour.Length - stride) % DashWakeContour.Length].Normal;
			Vector2 after = DashWakeContour[(i + stride) % DashWakeContour.Length].Normal;
			float bend = Math.Clamp( Vector2.Dot( before, after ), 0f, 1f );
			float width = Blend( 3.6f, 5.6f, 0.5f + 0.5f * ripple ) * Blend( 0.35f, 1f, bend );
			position += n * (drift * 1.1f * bend) + axis * ((3.0f + 1.4f * drift) * section.Scale);
			// Widen the existing soft mask and erode its coverage in patches along the opening.
			float opacity = alpha * veil * veil * Blend( 0.14f, 1f, bend );
			inner[i] = MakeDashWakeVertex( position - n * (width * 0.58f), camera, cameraForward, section.Scale, 0f, v, opacity );
			outer[i] = MakeDashWakeVertex( position + n * width, camera, cameraForward, section.Scale, 1f, v, opacity );
		}
		AppendDashWakeStrip( inner, outer, stride, ref count, wrapUv: true );
	}

	private static Vertex MakeDashWakeVertex( Vector3 position, Vector3 camera, Vector3 cameraForward, float scale, float u, float v, float alpha )
	{
		float depth = Vector3.Dot( position - camera, cameraForward );
		return new Vertex( position )
		{
			TexCoord0 = new Vector4( u, v, alpha, 0f ),
			TexCoord1 = new Vector4( 0.90f, 0.62f, 64f * scale / Math.Max( 1f, depth ), depth )
		};
	}

	private void AppendDashWakeStrip( ReadOnlySpan<Vertex> first, ReadOnlySpan<Vertex> second, int stride, ref int count,
		bool wrapUv = false )
	{
		for ( int i = 0; i < DashWakeContour.Length; i += stride )
		{
			int next = (i + stride) % DashWakeContour.Length;
			Vertex firstNext = first[next];
			Vertex secondNext = second[next];
			if ( wrapUv && next == 0 )
			{
				firstNext.TexCoord0.y = 1f;
				secondNext.TexCoord0.y = 1f;
			}
			_fireAuraHaloVertices[count++] = first[i];
			_fireAuraHaloVertices[count++] = firstNext;
			_fireAuraHaloVertices[count++] = second[i];
			_fireAuraHaloVertices[count++] = second[i];
			_fireAuraHaloVertices[count++] = firstNext;
			_fireAuraHaloVertices[count++] = secondNext;
		}
	}
}
