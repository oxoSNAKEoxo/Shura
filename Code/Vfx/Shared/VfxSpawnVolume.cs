using System;

namespace Shura;

internal static class VfxSpawnVolume
{
	internal static Vector3 SampleSphere( Random random, float diameter )
	{
		if ( diameter <= 0f )
			return Vector3.Zero;

		var angle = random.NextSingle() * MathF.Tau;
		var z = 2f * random.NextSingle() - 1f;
		var radial = MathF.Sqrt( 1f - z * z );
		var direction = new Vector3( MathF.Cos( angle ) * radial, MathF.Sin( angle ) * radial, z );
		return direction * (0.5f * diameter * MathF.Cbrt( random.NextSingle() ));
	}

	internal static Vector3 SampleBox( Random random, Vector3 size )
	{
		if ( size == Vector3.Zero )
			return Vector3.Zero;

		return new Vector3( random.NextSingle() - 0.5f, random.NextSingle() - 0.5f, random.NextSingle() - 0.5f ) * size;
	}
}
