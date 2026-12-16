using System;

namespace Shura;

internal static class FireImpactCurlField
{
	private const string DataPath = "resources/vfx/fire/tiling-curl32.bin";
	private const int Resolution = 32;
	private static Vector3[] Field = [];
	private static float _lastLoadAttempt = float.NegativeInfinity;
	private static bool _missingFieldReported;

	internal static Vector3 Sample( Vector3 localPositionCm, Vector3 seedOffset, float engineTime )
		=> Sample( localPositionCm, seedOffset, 22f, Vector3.Forward, engineTime );

	internal static Vector3 Sample( Vector3 positionCm, Vector3 seedOffset, float frequency, Vector3 scroll, float engineTime )
	{
		// A joining client can load game code before network files are mounted.
		// Retry on demand so an early miss does not disable turbulence for the session.
		if ( Field.Length == 0 && (Time.Now < _lastLoadAttempt || Time.Now - _lastLoadAttempt >= 1f) )
		{
			_lastLoadAttempt = Time.Now;
			Field = LoadField();
		}
		if ( Field.Length == 0 )
			return Vector3.Zero;

		// Niagara's texture sample normalizes to the field bounds before wrapping and filtering.
		var point = ((positionCm + seedOffset) * (frequency / 1000f) - scroll * engineTime) * 125f;
		var cell = (point + new Vector3( 500f, 500f, 0f )) * (Resolution / 1000f) - Vector3.One * 0.5f;
		var x = (int)MathF.Floor( cell.x );
		var y = (int)MathF.Floor( cell.y );
		var z = (int)MathF.Floor( cell.z );

		var lower = InterpolateSlice( x, y, z, cell.x - x, cell.y - y );
		var upper = InterpolateSlice( x, y, z + 1, cell.x - x, cell.y - y );
		return Vector3.Lerp( lower, upper, cell.z - z );
	}

	private static Vector3 InterpolateSlice( int x, int y, int z, float fx, float fy )
	{
		var lower = Vector3.Lerp( GetCell( x, y, z ), GetCell( x + 1, y, z ), fx );
		var upper = Vector3.Lerp( GetCell( x, y + 1, z ), GetCell( x + 1, y + 1, z ), fx );
		return Vector3.Lerp( lower, upper, fy );
	}

	private static Vector3 GetCell( int x, int y, int z )
	{
		const int mask = Resolution - 1;
		return Field[(x & mask) + ((y & mask) + (z & mask) * Resolution) * Resolution];
	}

	private static Vector3[] LoadField()
	{
		var fileSystem = FileSystem.Mounted;
		var data = fileSystem.FileExists( DataPath ) ? fileSystem.ReadAllBytes( DataPath ) : [];
		const int bytesPerVector = 6;
		const int cellCount = Resolution * Resolution * Resolution;
		if ( data.Length != cellCount * bytesPerVector )
		{
			if ( !_missingFieldReported )
			{
				Log.Warning( $"Missing or invalid Niagara vector field: {DataPath}" );
				_missingFieldReported = true;
			}
			return [];
		}

		var vectors = new Vector3[cellCount];
		for ( int i = 0; i < vectors.Length; i++ )
		{
			var offset = i * bytesPerVector;
			vectors[i] = new Vector3( (float)BitConverter.ToHalf( data.Slice( offset ) ),
				(float)BitConverter.ToHalf( data.Slice( offset + 2 ) ), (float)BitConverter.ToHalf( data.Slice( offset + 4 ) ) );
		}

		return vectors;
	}
}
