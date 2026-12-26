using System;
using Sandbox;
using Sandbox.Rendering;

namespace SpellVfx;

public sealed partial class ClientVfxSystem
{
	private const int DashWakePointsPerSlot = 56;
	private const int DashWakeVerticesPerSegment = 12;
	private const float DashWakeSpacing = 7f;
	private readonly record struct DashWakePoint( Vector3 Position, float Time, float Distance );
	private readonly DashWakePoint[] _dashWakePoints = new DashWakePoint[MaxFireDashes * DashWakePointsPerSlot];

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
		int writeIndex = (dash.WakeStart + dash.WakeCount) % DashWakePointsPerSlot;
		_dashWakePoints[index * DashWakePointsPerSlot + writeIndex] = point;
		if ( dash.WakeCount < DashWakePointsPerSlot )
			dash.WakeCount++;
		else
			dash.WakeStart = (dash.WakeStart + 1) % DashWakePointsPerSlot;
	}

	private DashWakePoint GetDashWakePoint( in FireDashSlot dash, int index, int point )
		=> point == dash.WakeCount
			? new DashWakePoint( dash.PreviousPosition, dash.LastMovementTime, dash.Distance )
			: _dashWakePoints[index * DashWakePointsPerSlot + (dash.WakeStart + point) % DashWakePointsPerSlot];

	private void AppendFireDashWakes( Vector3 camera, Vector3 forward, ref int count )
	{
		for ( int i = 0; i < _fireDashes.Length; i++ )
		{
			ref readonly FireDashSlot dash = ref _fireDashes[i];
			if ( dash.WakeCount == 0 || dash.Distance < 0.1f || dash.WakeTier >= SpellVfxDistanceTier.FarSilhouette ) continue;

			AppendFireDashWakeBand( in dash, i, 1f, camera, forward, ref count );
			if ( dash.WakeTier == SpellVfxDistanceTier.NearFull )
				AppendFireDashWakeBand( in dash, i, -1f, camera, forward, ref count );
		}
	}

	private void AppendFireDashWakeBand( in FireDashSlot dash, int index, float side, Vector3 camera, Vector3 forward, ref int count )
	{
		BuildFireDashWakeEdge( in dash, index, 0, side, camera, forward, out Vertex lastLow, out Vertex lastHigh );
		for ( int i = 1; i <= dash.WakeCount; i++ )
		{
			BuildFireDashWakeEdge( in dash, index, i, side, camera, forward, out Vertex low, out Vertex high );
			if ( (low.TexCoord0.z > 0f || lastLow.TexCoord0.z > 0f) && (low.Position - lastLow.Position).LengthSquared > 0.0001f )
			{
				_fireAuraHaloVertices[count++] = lastLow;
				_fireAuraHaloVertices[count++] = lastHigh;
				_fireAuraHaloVertices[count++] = low;
				_fireAuraHaloVertices[count++] = low;
				_fireAuraHaloVertices[count++] = lastHigh;
				_fireAuraHaloVertices[count++] = high;
			}
			lastLow = low;
			lastHigh = high;
		}
	}

	private void BuildFireDashWakeEdge( in FireDashSlot dash, int index, int pointIndex, float side, Vector3 camera, Vector3 forward,
		out Vertex low, out Vertex high )
	{
		DashWakePoint point = GetDashWakePoint( in dash, index, pointIndex );
		DashWakePoint previous = GetDashWakePoint( in dash, index, Math.Max( 0, pointIndex - 1 ) );
		DashWakePoint next = GetDashWakePoint( in dash, index, Math.Min( dash.WakeCount, pointIndex + 1 ) );
		Vector3 axis = (next.Position - previous.Position).Normal;
		Vector3 across = Vector3.Cross( (camera - point.Position).Normal, axis );
		float facing = across.Length;
		Vector3 height = facing > 0.01f ? across / facing : Vector3.Up;
		if ( Vector3.Dot( height, Vector3.Up ) < 0f ) height = -height;

		float freshness = Math.Clamp( 1f - (dash.Age - point.Time) / dash.WakeLife, 0f, 1f );
		float along = Math.Clamp( point.Distance / dash.WakeTextureLength, 0f, 1f );
		float wave = MathF.Sin( point.Distance * (side > 0f ? 0.059f : 0.088f) - dash.Age * 10f + side );
		float pulse = 0.5f + 0.5f * MathF.Sin( point.Distance * 0.14f + dash.Age * 7f + side * 4f );
		float opacity = freshness * Math.Clamp( point.Distance / 15f, 0f, 1f ) * Math.Clamp( facing * 3f, 0f, 1f );
		opacity *= side > 0f ? Blend( 0.48f, 0.86f, pulse ) : Blend( 0.19f, 0.65f, pulse ) * freshness;
		if ( dash.WakeTier == SpellVfxDistanceTier.MidReduced ) opacity *= 0.65f;

		float width = Math.Clamp( Blend( dash.Halo.SizeMin, dash.Halo.SizeMax, pulse ), 1f, 12f );
		float halfWidth = width * Blend( 0.52f, 1.4f, freshness );
		float offset = (side > 0f ? 10f : -8f) + wave * 3.1f + (1f - freshness) * 5f;
		Vector3 center = point.Position + height * offset;
		float depth = Vector3.Dot( center - camera, forward );
		Vector4 color = new( 1.1f, Blend( 0.32f, 0.78f, freshness ), 2f * halfWidth / Math.Max( 1f, depth ), depth );
		float uv = side > 0f ? along : 1f - along;
		low = new Vertex( center - height * halfWidth ) { TexCoord0 = new Vector4( 0f, uv, opacity, 0f ), TexCoord1 = color };
		high = new Vertex( center + height * halfWidth ) { TexCoord0 = new Vector4( 1f, uv, opacity, 0f ), TexCoord1 = color };
	}
}
