using System;
using System.Buffers;

namespace Shura;

internal sealed class FireSlashRibbon
{
	private const int SubdivisionsPerSegment = 4;
	private readonly SceneCustomObject _renderer;
	private readonly Material _material;
	private readonly float _intensity;
	private readonly Vector3? _sourceColor;
	private readonly Curve _opacityCurve;
	private readonly Curve? _emissionCurve;
	private readonly Curve? _refractionCurve;
	private readonly float _opacityScale;
	private readonly List<RibbonPoint> _points = new();
	private volatile RibbonFrame _frame;

	internal FireSlashRibbon( Scene scene, Material material, float intensity, Curve opacityCurve, Vector3? sourceColor = null,
		Curve? emissionCurve = null, Curve? refractionCurve = null, float opacityScale = 1f )
	{
		_material = material;
		_intensity = intensity;
		_sourceColor = sourceColor;
		_opacityCurve = opacityCurve;
		_emissionCurve = emissionCurve;
		_refractionCurve = refractionCurve;
		_opacityScale = opacityScale;
		_renderer = new SceneCustomObject( scene.SceneWorld );
		_renderer.Flags.IsOpaque = false;
		_renderer.Flags.IsTranslucent = true;
		_renderer.Flags.CastShadows = false;
		_renderer.RenderOverride = _ => Draw();
	}

	internal int PointCount => _points.Count;

	internal void Clear()
	{
		_points.Clear();
		_frame = null;
	}
	internal void Delete() => _renderer.Delete();
	internal void Add( Vector3 center, Vector3 halfWidth, float time, Vector2 flicker = default ) =>
		_points.Add( new( center, halfWidth, time, flicker ) );

	internal void Advance( float time, float lifetime )
	{
		var cutoff = time - lifetime;
		while ( _points.Count > 0 && _points[0].Time <= cutoff )
			_points.RemoveAt( 0 );

		if ( _points.Count < 2 )
		{
			_frame = null;
			return;
		}

		var min = _points[0].Center;
		var max = min;
		var padding = 0f;
		for ( var i = 0; i < _points.Count; i++ )
		{
			var point = _points[i];
			var radius = Vector3.One * point.HalfWidth.Length;
			min = Vector3.Min( min, point.Center - radius );
			max = Vector3.Max( max, point.Center + radius );
			if ( i > 0 )
				padding = System.MathF.Max( padding, (point.Center - _points[i - 1].Center).Length * 0.25f );
		}

		var center = (min + max) * 0.5f;
		_renderer.Position = center;
		var margin = Vector3.One * (1f + padding);
		_renderer.LocalBounds = new BBox( min - center - margin, max - center + margin );
		_frame = new RibbonFrame( _points.ToArray(), time, lifetime );
	}

	private void Draw()
	{
		// Rendering can outlive the simulation step or overlap another view.
		var frame = _frame;
		if ( frame is null )
			return;

		var vertices = ArrayPool<Vertex>.Shared.Rent( (frame.Points.Length - 1) * SubdivisionsPerSegment * 6 );
		var attributes = VfxRenderAttributePool.Rent();
		try
		{
			var count = BuildVertices( frame, vertices );
			if ( count == 0 )
				return;

			attributes.Set( "RibbonTime", frame.Time );
			attributes.Set( "RibbonIntensity", _intensity );
			attributes.Set( "RibbonAlpha", 6f );
			attributes.Set( "RibbonFadeBound", 1f );
			attributes.Set( "RibbonFrameBound", 1f );
			if ( _sourceColor is Vector3 color )
				attributes.Set( "RibbonColor", color );
			Graphics.GrabFrameTexture( "SlashFrame", attributes, Graphics.DownsampleMethod.None, 1 );
			Graphics.Draw( vertices.AsSpan( 0, count ), count, _material, attributes, Graphics.PrimitiveType.Triangles );
		}
		finally
		{
			VfxRenderAttributePool.Return( attributes );
			ArrayPool<Vertex>.Shared.Return( vertices );
		}
	}

	private int BuildVertices( RibbonFrame frame, Span<Vertex> vertices )
	{
		ReadOnlySpan<RibbonPoint> points = frame.Points;
		var length = 0f;
		for ( var i = 1; i < points.Length; i++ )
			length += (points[i].Center - points[i - 1].Center).Length;

		if ( length < 0.01f )
			return 0;

		// Niagara orders the points from youngest to oldest. UV0 is locked at both ends.
		var count = 0;
		var u = 1f;
		for ( var i = 1; i < points.Length; i++ )
		{
			var a = points[i - 1];
			var b = points[i];
			var segmentLength = (b.Center - a.Center).Length;
			var tangentA = TangentAt( points, i - 1 ) * segmentLength;
			var tangentB = TangentAt( points, i ) * segmentLength;
			var fadeA = GetOpacity( frame, a );
			var fadeB = GetOpacity( frame, b );
			var dataA = GetPointData( frame, a );
			var dataB = GetPointData( frame, b );
			var previousLeft = VertexAt( a.Center + a.HalfWidth, u, 0f, fadeA, dataA );
			var previousRight = VertexAt( a.Center - a.HalfWidth, u, 1f, fadeA, dataA );
			for ( var sub = 1; sub <= SubdivisionsPerSegment; sub++ )
			{
				var t = sub / (float)SubdivisionsPerSegment;
				var center = InterpolateCenter( a.Center, tangentA, b.Center, tangentB, t );
				var radius = a.HalfWidth.Length + (b.HalfWidth.Length - a.HalfWidth.Length) * t;
				var side = Vector3.Lerp( a.HalfWidth, b.HalfWidth, t ).Normal * radius;
				var segmentU = u - t * segmentLength / length;
				var fade = fadeA + (fadeB - fadeA) * t;
				var data = dataA + (dataB - dataA) * t;
				var left = VertexAt( center + side, segmentU, 0f, fade, data );
				var right = VertexAt( center - side, segmentU, 1f, fade, data );
				vertices[count++] = previousLeft;
				vertices[count++] = left;
				vertices[count++] = previousRight;
				vertices[count++] = left;
				vertices[count++] = right;
				vertices[count++] = previousRight;
				previousLeft = left;
				previousRight = right;
			}
			u -= segmentLength / length;
		}

		return count;
	}

	private float GetOpacity( RibbonFrame frame, RibbonPoint point )
	{
		var age = (frame.Time - point.Time) / frame.Lifetime;
		return _opacityCurve.Evaluate( age ) * _opacityScale;
	}

	private static Vector3 TangentAt( ReadOnlySpan<RibbonPoint> points, int index )
	{
		var p = points[index].Center;
		var previous = index > 0 ? (p - points[index - 1].Center).Normal : Vector3.Zero;
		var next = index + 1 < points.Length ? (points[index + 1].Center - p).Normal : Vector3.Zero;
		return (previous + next).Normal;
	}

	private static Vector3 InterpolateCenter( Vector3 a, Vector3 tangentA, Vector3 b, Vector3 tangentB, float t )
	{
		var squared = t * t;
		var cubed = squared * t;
		return a * (2f * cubed - 3f * squared + 1f) + tangentA * (cubed - 2f * squared + t)
			+ b * (-2f * cubed + 3f * squared) + tangentB * (cubed - squared);
	}

	private Vector2 GetPointData( RibbonFrame frame, RibbonPoint point )
	{
		if ( _emissionCurve is not Curve emission || _refractionCurve is not Curve refraction )
			return Vector2.Zero;

		var time = frame.Time - point.Time;
		var age = time / frame.Lifetime;
		var pulse = System.MathF.Max( 0f, System.MathF.Sin( time * System.MathF.Tau / point.Flicker.x ) * point.Flicker.y );
		return new Vector2( emission.Evaluate( age ) * pulse, refraction.Evaluate( age ) );
	}

	private static Vertex VertexAt( Vector3 position, float u, float v, float fade, Vector2 data ) =>
		new( position ) { TexCoord0 = new Vector4( u, v, fade, 0f ), TexCoord1 = new Vector4( data.x, data.y, 0f, 0f ) };

	private readonly record struct RibbonPoint( Vector3 Center, Vector3 HalfWidth, float Time, Vector2 Flicker );
	private sealed record RibbonFrame( RibbonPoint[] Points, float Time, float Lifetime );
}
