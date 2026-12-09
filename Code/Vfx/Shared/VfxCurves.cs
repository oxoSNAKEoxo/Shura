using System;

namespace Shura;

internal static class VfxCurves
{
	internal static readonly Curve EndOfLife = new( new Curve.Frame( 0f, 1f ), new Curve.Frame( 0.75f, 1f ), new Curve.Frame( 1f, 0f ) );
	internal static readonly Curve SmoothIn = new( new Curve.Frame( 0f, 0f ), new Curve.Frame( 1f, 1f ) );
	internal static readonly Curve SmoothOut = new( new Curve.Frame( 0f, 1f ), new Curve.Frame( 1f, 0f ) );
	internal static readonly Curve One = Linear( new( 0f, 1f ), new( 1f, 1f ) );

	internal static Curve FromSamples( float[] samples, int stride = 1, int channel = 0, float start = 0f )
	{
		var count = samples.Length / stride;
		var lead = start > 0f ? 1 : 0;
		var points = new Vector2[count + lead];
		if ( lead != 0 )
			points[0] = new Vector2( 0f, samples[channel] );
		for ( var i = 0; i < count; i++ )
			points[i + lead] = new Vector2( start + (1f - start) * i / (count - 1), samples[i * stride + channel] );
		return Linear( points );
	}

	internal static Curve Linear( params Vector2[] points )
	{
		var frames = new Curve.Frame[points.Length];
		var min = 0f;
		var max = 1f;
		foreach ( var point in points )
		{
			min = Math.Min( min, point.y );
			max = Math.Max( max, point.y );
		}
		var amplitude = max - min;
		var previousSlope = 0f;
		for ( var i = 0; i < points.Length; i++ )
		{
			var point = points[i];
			var nextSlope = i + 1 < points.Length
				? (points[i + 1].y - point.y) / (points[i + 1].x - point.x)
				: 0f;
			// s&box stores the incoming tangent opposite to the slope.
			frames[i] = new Curve.Frame( point.x, (point.y - min) / amplitude, -previousSlope / amplitude, nextSlope / amplitude );
			previousSlope = nextSlope;
		}
		return new Curve( frames ) { ValueRange = new Vector2( min, max ) };
	}

	internal static float[] SampleBirthTimes( Curve rate, int count )
	{
		const int intervals = 256;
		Span<float> cumulative = stackalloc float[intervals + 1];
		cumulative[0] = 0f;
		var previous = Math.Max( 0f, rate.Evaluate( 0f ) );
		for ( var i = 1; i <= intervals; i++ )
		{
			var current = Math.Max( 0f, rate.Evaluate( i / (float)intervals ) );
			cumulative[i] = cumulative[i - 1] + (previous + current) * 0.5f;
			previous = current;
		}
		if ( cumulative[^1] <= 0f )
			return [];

		var births = new float[count];
		var interval = 1;
		for ( var i = 1; i <= count; i++ )
		{
			var mass = cumulative[^1] * (i / (float)count);
			while ( cumulative[interval] < mass )
				interval++;
			var span = cumulative[interval] - cumulative[interval - 1];
			var progress = span > 0f ? (mass - cumulative[interval - 1]) / span : 0f;
			births[i - 1] = (interval - 1 + progress) / intervals;
		}
		return births;
	}
}
