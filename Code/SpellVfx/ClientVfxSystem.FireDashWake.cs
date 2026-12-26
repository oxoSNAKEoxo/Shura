using System;
using Sandbox;

namespace SpellVfx;

public sealed partial class ClientVfxSystem
{
	private const int DashWakePointsPerSlot = 12;
	private const int DashEchoSegments = 8;
	private const int MaxArticulatedDashEchoes = 24;
	private const float DashWakeSpacing = 39f;
	private readonly record struct DashWakePoint( Vector3 Position, float Time, float Distance, bool HasPose = false );
	private readonly DashWakePoint[] _dashWakePoints = new DashWakePoint[MaxFireDashes * DashWakePointsPerSlot];
	private readonly BodyHaloLink[] _dashWakeBones = new BodyHaloLink[MaxFireDashes * BodyHaloParts.Length];
	private readonly BodyHaloLink[] _dashEchoPoses = new BodyHaloLink[MaxFireDashes * DashWakePointsPerSlot * BodyHaloParts.Length];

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

	private static int GetDashWakeIndex( in FireDashSlot dash, int index, int point )
		=> index * DashWakePointsPerSlot + (dash.WakeStart + point) % DashWakePointsPerSlot;

	private DashWakePoint GetDashWakePoint( in FireDashSlot dash, int index, int point )
		=> point == dash.WakeCount
			? new DashWakePoint( dash.PreviousPosition, dash.LastMovementTime, dash.Distance )
			: _dashWakePoints[GetDashWakeIndex( in dash, index, point )];

	private void CaptureDashWakeShapes()
	{
		for ( int i = 0; i < _fireDashes.Length; i++ )
		{
			ref readonly FireDashSlot dash = ref _fireDashes[i];
			if ( dash.WakeCount == 0 || dash.WakeTier != SpellVfxDistanceTier.NearFull || !dash.WakeRenderer.IsValid() ) continue;

			Span<BodyHaloLink> links = _dashWakeBones.AsSpan( i * BodyHaloParts.Length, BodyHaloParts.Length );
			bool sampled = false;
			Vector3 anchor = dash.WakeRenderer.WorldTransform.PointToWorld( dash.LocalAnchor );
			for ( int j = 0; j < dash.WakeCount; j++ )
			{
				int pointIndex = GetDashWakeIndex( in dash, i, j );
				ref DashWakePoint point = ref _dashWakePoints[pointIndex];
				if ( point.HasPose || dash.Age - point.Time >= dash.WakeLife ) continue;
				if ( !sampled )
				{
					if ( !ReadAuraBodyLinks( dash.WakeRenderer.BoneWorldTransforms, links ) ) break;
					sampled = true;
				}
				for ( int part = 0; part < links.Length; part++ )
				{
					_dashEchoPoses[pointIndex * links.Length + part] = new BodyHaloLink
					{
						Start = links[part].Start - anchor,
						End = links[part].End - anchor
					};
				}
				point = point with { HasPose = true };
			}
		}
	}

	private void AppendFireDashWakes( Vector3 camera, Vector3 forward, ref int count )
	{
		int articulated = 0;
		for ( int i = 0; i < _fireDashes.Length; i++ )
		{
			ref readonly FireDashSlot dash = ref _fireDashes[i];
			if ( dash.WakeCount == 0 || dash.Distance < 0.1f || dash.WakeTier >= SpellVfxDistanceTier.FarSilhouette ) continue;

			for ( int j = dash.WakeCount - 1; j >= 0; j-- )
			{
				int pointIndex = GetDashWakeIndex( in dash, i, j );
				DashWakePoint point = _dashWakePoints[pointIndex];
				float freshness = Math.Clamp( 1f - (dash.Age - point.Time) / dash.WakeLife, 0f, 1f );
				if ( freshness <= 0f ) break;
				DashWakePoint previous = GetDashWakePoint( in dash, i, Math.Max( 0, j - 1 ) );
				DashWakePoint next = GetDashWakePoint( in dash, i, j + 1 );
				Vector3 rear = (previous.Position - next.Position).Normal;
				float separation = Math.Clamp( (dash.Distance - point.Distance) / 28f, 0f, 1f );
				float launchFade = Blend( 0.55f, 1f, Math.Clamp( point.Distance / DashWakeSpacing, 0f, 1f ) );
				float opacity = freshness * Blend( 0.14f, 0.51f, separation ) * launchFade;
				Vector3 stretch = rear * Blend( 8f, 19f, freshness ) * separation;
				if ( dash.WakeTier == SpellVfxDistanceTier.NearFull && point.HasPose && articulated < MaxArticulatedDashEchoes )
				{
					AppendDashWakePose( in dash, pointIndex, point.Position, stretch, opacity, camera, forward, ref count );
					articulated++;
					continue;
				}

				float scale = dash.WakeScale;
				AppendFireAuraHalo( point.Position - Vector3.Up * (26f * scale), point.Position + Vector3.Up * (24f * scale),
					9f * scale, point.Time * 2f, dash.Halo.SizeMin, dash.Halo.SizeMax, true, camera, forward, ref count,
					stretch, stretch, DashEchoSegments, intensity: opacity * 0.42f );
			}
		}
	}

	private void AppendDashWakePose( in FireDashSlot dash, int pointIndex, Vector3 position, Vector3 stretch,
		float opacity, Vector3 camera, Vector3 forward, ref int count )
	{
		int startIndex = pointIndex * BodyHaloParts.Length;
		for ( int i = 0; i < BodyHaloParts.Length; i++ )
		{
			BodyHaloPart part = BodyHaloParts[i];
			ref readonly BodyHaloLink link = ref _dashEchoPoses[startIndex + i];
			Vector3 start = position + link.Start;
			Vector3 end = position + link.End + (link.End - link.Start).Normal * (part.Extension * dash.WakeScale);
			AppendFireAuraHalo( start, end, part.StartRadius * dash.WakeScale, i * 0.31f,
				dash.Halo.SizeMin * 0.65f, dash.Halo.SizeMax * 0.65f, false, camera, forward, ref count, stretch, stretch,
				DashEchoSegments, part.EndRadius / part.StartRadius, part.Opacity * opacity, bodyPart: true );
		}
	}
}
