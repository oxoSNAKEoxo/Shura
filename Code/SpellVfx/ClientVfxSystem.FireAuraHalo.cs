using System;
using Sandbox;
using Sandbox.Rendering;

namespace SpellVfx;

public sealed partial class ClientVfxSystem
{
	private const int HaloSegments = 36;
	private readonly Vertex[] _fireAuraHaloVertices = new Vertex[
		(MaxFireAuraTargets * BodyHaloParts.Length * BodyHaloSegments + HaloSegments) * 6
		+ MaxDashWakeVertices + MaxFireTethers * MaxTetherSegments * 6];

	private void DrawFireAuraHalos()
	{
		Material material = Manifest.FireAuraHaloMaterial;
		if ( material is null ) return;

		Vector3 cameraPosition = Graphics.CameraPosition;
		Vector3 forward = Graphics.CameraRotation.Forward;
		int count = 0;
		for ( int i = 0; i < _fireAuras.Length; i++ )
		{
			ref readonly FireAuraSlot aura = ref _fireAuras[i];
			if ( !aura.Visible || !aura.Target.IsValid() || !aura.Target.Active )
				continue;
			bool near = aura.DistanceTier == SpellVfxDistanceTier.NearFull;
			SpellVfxLayerDef halo = (near ? aura.Halo : null) ?? aura.DashHalo;
			if ( halo is null ) continue;
			float opacity = near && aura.Halo is not null ? 1f : aura.DashHaloStrength;
			if ( !near ) opacity *= aura.DistanceTier == SpellVfxDistanceTier.MidReduced ? 0.63f : 0.32f;
			if ( opacity <= 0f ) continue;
			if ( near && aura.HasBodyHalo )
			{
				AppendAuraBody( i, in aura, halo, opacity, cameraPosition, forward, ref count );
				continue;
			}

			Vector3 start = aura.Pose.PointToWorld( aura.Start );
			Vector3 end = aura.Pose.PointToWorld( aura.End );
			Vector3 scale = aura.Pose.Scale;
			float radius = aura.Radius * MathF.Max( MathF.Abs( scale.x ), MathF.Abs( scale.y ) );
			if ( aura.BladeHalo ) radius *= 0.78f;
			Vector3 bladeCurve = aura.BladeHalo
				? aura.Pose.Rotation * Vector3.Cross( Vector3.Forward, (aura.End - aura.Start).Normal ).Normal * 1.6f
				: Vector3.Zero;
			AppendFireAuraHalo( start, end, radius, aura.HaloTime, halo.SizeMin,
				halo.SizeMax, aura.HumanoidHalo, cameraPosition, forward, ref count,
				GetAuraHaloWake( in aura, start, 3f ), GetAuraHaloWake( in aura, end, 3f ),
				intensity: opacity, blade: aura.BladeHalo, curvature: bladeCurve );
		}

		if ( _warmupFramesRemaining > 0 )
		{
			Vector3 anchor = cameraPosition + forward * 120f;
			AppendFireAuraHalo( anchor - Vector3.Up * 5f, anchor + Vector3.Up * 5f,
				2f, 0f, 2f, 3f, false, cameraPosition, forward, ref count );
		}

		AppendFireDashWakes( cameraPosition, forward, ref count );
		AppendFireTetherRibbons( cameraPosition, forward, ref count );
		if ( count > 0 )
			Graphics.Draw( _fireAuraHaloVertices.AsSpan( 0, count ), count, material, null, Graphics.PrimitiveType.Triangles );
	}

	private void AppendFireAuraHalo( Vector3 start, Vector3 end, float radius, float elapsed,
		float minWidth, float maxWidth, bool humanoid, Vector3 cameraPosition, Vector3 forward, ref int count,
		Vector3 wakeStart = default, Vector3 wakeEnd = default, int segments = HaloSegments,
		float taper = 1f, float intensity = 1f, bool bodyPart = false, bool blade = false, Vector3 curvature = default )
	{
		Vector3 axis = end - start;
		float length = axis.Length;
		if ( length < 0.1f || radius < 0.1f ) return;
		axis /= length;

		Vector3 center = (start + end) * 0.5f;
		Vector3 normal = (cameraPosition - center).Normal;
		Vector3 side = Vector3.Cross( normal, axis ).Normal;
		if ( side.LengthSquared < 0.001f ) return;
		float depth = Vector3.Dot( center - cameraPosition, forward );
		if ( depth <= 1f ) return;

		// Move the narrow strip slightly behind the subject so depth hides it where it crosses the mesh.
		center -= normal * (bodyPart ? radius * 0.8f : MathF.Min( radius * 0.18f, 2f ));
		float cap = bodyPart ? 0.24f : blade ? 0.10f : humanoid ? 0.32f : 0.72f;
		float span = length * 0.5f + radius * cap;
		float widthScale = Math.Clamp( radius / 11f, 0.34f, 1f );
		float apparentSize = (length + radius) / depth;

		void Sample( int index, out Vertex inner, out Vertex outer )
		{
			float fraction = index / (float)segments;
			float angle = fraction * MathF.Tau;
			float up = MathF.Sin( angle );
			float across = MathF.Cos( angle );
			float rise = up * 5.2f - elapsed * 3.1f + across;
			float pulse = 0.5f + 0.5f * MathF.Sin( rise );
			float drift = MathF.Sin( rise * 1.8f + across * 2.4f ) * radius * 0.085f;

			float lateral = MathF.Abs( across );
			float height = (up + 1f) * 0.5f;
			float silhouette = MathF.CopySign( MathF.Pow( lateral, blade ? 0.28f : 0.56f ), across );
			float profile = Blend( 1f, taper, height );
			float endFade = Blend( 0.45f, 1f, lateral );
			if ( humanoid )
			{
				float shoulder = MathF.Max( 0f, 1f - MathF.Abs( height - 0.63f ) / 0.28f );
				float neck = MathF.Max( 0f, 1f - MathF.Abs( height - 0.85f ) / 0.14f );
				profile = 0.74f + 0.38f * shoulder - 0.20f * neck;
				endFade = Blend( 0.08f, 1f, lateral * lateral );
			}
			else if ( blade )
			{
				float guard = MathF.Max( 0f, 1f - MathF.Abs( height - 0.73f ) / 0.10f );
				profile = Blend( 0.68f, 1f, height ) + guard * 0.28f;
			}
			else if ( bodyPart )
			{
				endFade = Blend( 0.20f, 1f, lateral );
			}
			Vector3 edge = center + axis * (up * span) + side * (silhouette * profile * radius)
				+ curvature * MathF.Sin( height * MathF.PI );
			Vector3 outward = (axis * (up * radius / span) + side * across).Normal;
			Vector3 wake = wakeStart + (wakeEnd - wakeStart) * height;
			float stretch = MathF.Max( 0f, Vector3.Dot( wake, outward ) );
			float wakePulse = 0.5f + 0.5f * MathF.Sin( rise * 2.15f + across * 4.1f );
			float outerOpacity = Blend( 1f, Blend( 0.40f, 0.92f, wakePulse ), Math.Clamp( stretch / 4f, 0f, 1f ) );
			stretch *= Blend( 0.64f, 1.12f, wakePulse );
			float width = MathF.Max( 0.4f, Blend( minWidth, maxWidth, pulse ) * widthScale );
			float opacity = Blend( 0.19f, 0.90f, pulse ) * endFade * intensity;
			edge += outward * drift;
			Vector4 channels = new( 0.88f, 0.38f + 0.45f * pulse, apparentSize, depth );
			float inset = humanoid || bodyPart || blade ? 0.5f : 0.26f;
			inner = new Vertex( edge - outward * (width * inset) )
			{
				TexCoord0 = new Vector4( 0f, fraction, opacity, 0f ),
				TexCoord1 = channels
			};
			outer = new Vertex( edge + outward * (width * (1f - inset) + stretch) )
			{
				TexCoord0 = new Vector4( 1f, fraction, opacity * outerOpacity, 0f ),
				TexCoord1 = channels
			};
		}

		Sample( 0, out Vertex lastInner, out Vertex lastOuter );
		for ( int i = 1; i <= segments; i++ )
		{
			Sample( i, out Vertex nextInner, out Vertex nextOuter );
			_fireAuraHaloVertices[count++] = lastInner;
			_fireAuraHaloVertices[count++] = lastOuter;
			_fireAuraHaloVertices[count++] = nextInner;
			_fireAuraHaloVertices[count++] = nextInner;
			_fireAuraHaloVertices[count++] = lastOuter;
			_fireAuraHaloVertices[count++] = nextOuter;
			lastInner = nextInner;
			lastOuter = nextOuter;
		}
	}

	private static Vector3 GetAuraHaloWake( in FireAuraSlot aura, Vector3 world, float limit )
	{
		Vector3 lag = aura.FollowPose.PointToWorld( aura.Pose.PointToLocal( world ) ) - world;
		float dash = aura.DashHaloStrength;
		return LimitAuraOffset( lag * Blend( 0.45f, 1.25f, dash ), limit * Blend( 1f, 4.5f, dash ) );
	}
}
