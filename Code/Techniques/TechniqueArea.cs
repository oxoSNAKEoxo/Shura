using System;

namespace Shura;

internal static class TechniqueArea
{
	internal static bool Intersects( PlayerController player, Vector3 origin, float radius, float height, bool sphere )
	{
		foreach ( var collider in player.GameObject.GetComponentsInChildren<Collider>() )
		{
			if ( !collider.Enabled )
				continue;

			if ( collider is CapsuleCollider capsule && IntersectsCapsule( capsule, origin, radius, height, sphere ) )
				return true;
			if ( collider is BoxCollider box && IntersectsBox( box, origin, radius, height, sphere ) )
				return true;
		}
		return false;
	}

	private static bool IntersectsCapsule( CapsuleCollider capsule, Vector3 origin, float radius, float height, bool sphere )
	{
		var transform = capsule.WorldTransform;
		var a = transform.PointToWorld( capsule.Start );
		var b = transform.PointToWorld( capsule.End );
		var low = MathF.Min( a.z, b.z );
		var high = MathF.Max( a.z, b.z );
		var horizontal = (a - origin).WithZ( 0 ).Length;
		var capsuleRadius = capsule.Radius * MathF.Abs( transform.UniformScale );
		var vertical = MathF.Max( 0f, MathF.Max( origin.z - high, low - origin.z - height ) );
		if ( sphere )
			return horizontal * horizontal + vertical * vertical <= (radius + capsuleRadius) * (radius + capsuleRadius);

		var outside = MathF.Max( 0f, horizontal - radius );
		return outside * outside + vertical * vertical <= capsuleRadius * capsuleRadius;
	}

	private static bool IntersectsBox( BoxCollider box, Vector3 origin, float radius, float height, bool sphere )
	{
		var transform = box.WorldTransform;
		var half = box.Scale * 0.5f;
		var point = transform.PointToLocal( origin ) - box.Center;
		var nearest = new Vector3( Math.Clamp( point.x, -half.x, half.x ),
			Math.Clamp( point.y, -half.y, half.y ), Math.Clamp( point.z, -half.z, half.z ) );
		var difference = transform.PointToWorld( nearest + box.Center ) - origin;
		return sphere
			? difference.LengthSquared <= radius * radius
			: difference.z >= -0.01f && difference.z <= height && difference.WithZ( 0 ).LengthSquared <= radius * radius;
	}
}
