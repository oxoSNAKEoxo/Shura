using System;
using Sandbox;
using Sandbox.Rendering;

namespace SpellVfx;

public sealed partial class ClientVfxSystem
{
	private const int HaloSegments = 36;
	private readonly Vertex[] _fireAuraHaloVertices = new Vertex[((MaxFireAuraTargets + 1) * HaloSegments + MaxFireDashes * DashPointsPerSlot) * 6];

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
			if ( !aura.Visible || aura.Halo is null || !aura.Target.IsValid() || !aura.Target.Active )
				continue;

			Vector3 start = aura.Pose.PointToWorld( aura.Start );
			Vector3 end = aura.Pose.PointToWorld( aura.End );
			Vector3 scale = aura.Pose.Scale;
			float radius = aura.Radius * MathF.Max( MathF.Abs( scale.x ), MathF.Abs( scale.y ) );
			AppendFireAuraHalo( start, end, radius, aura.HaloTime, aura.Halo.SizeMin,
				aura.Halo.SizeMax, aura.HumanoidHalo, cameraPosition, forward, ref count );
		}

		if ( _warmupFramesRemaining > 0 )
		{
			Vector3 anchor = cameraPosition + forward * 120f;
			AppendFireAuraHalo( anchor - Vector3.Up * 5f, anchor + Vector3.Up * 5f,
				2f, 0f, 2f, 3f, false, cameraPosition, forward, ref count );
		}

		AppendFireDashRibbons( cameraPosition, forward, ref count );
		if ( count > 0 )
			Graphics.Draw( _fireAuraHaloVertices.AsSpan( 0, count ), count, material, null, Graphics.PrimitiveType.Triangles );
	}

	private void AppendFireAuraHalo( Vector3 start, Vector3 end, float radius, float elapsed,
		float minWidth, float maxWidth, bool humanoid, Vector3 cameraPosition, Vector3 forward, ref int count )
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
		center -= normal * MathF.Min( radius * 0.18f, 2f );
		float span = length * 0.5f + radius * (humanoid ? 0.32f : 0.72f);
		float widthScale = Math.Clamp( radius / 11f, 0.34f, 1f );
		float apparentSize = (length + radius) / depth;

		void Sample( int index, out Vertex inner, out Vertex outer )
		{
			float fraction = index / (float)HaloSegments;
			float angle = fraction * MathF.Tau;
			float up = MathF.Sin( angle );
			float across = MathF.Cos( angle );
			float rise = up * 5.2f - elapsed * 3.1f + across;
			float pulse = 0.5f + 0.5f * MathF.Sin( rise );
			float drift = MathF.Sin( rise * 1.8f + across * 2.4f ) * radius * 0.085f;

			float lateral = MathF.Abs( across );
			float silhouette = MathF.CopySign( MathF.Pow( lateral, 0.56f ), across );
			float profile = 1f;
			float endFade = Blend( 0.45f, 1f, lateral );
			if ( humanoid )
			{
				float height = (up + 1f) * 0.5f;
				float shoulder = MathF.Max( 0f, 1f - MathF.Abs( height - 0.63f ) / 0.28f );
				float neck = MathF.Max( 0f, 1f - MathF.Abs( height - 0.85f ) / 0.14f );
				profile = 0.74f + 0.38f * shoulder - 0.20f * neck;
				endFade = Blend( 0.08f, 1f, lateral * lateral );
			}
			Vector3 edge = center + axis * (up * span) + side * (silhouette * profile * radius);
			Vector3 outward = (axis * up + side * across).Normal;
			float width = MathF.Max( 0.4f, Blend( minWidth, maxWidth, pulse ) * widthScale );
			float opacity = Blend( 0.19f, 0.90f, pulse ) * endFade;
			edge += outward * drift;
			Vector4 channels = new( 0.88f, 0.38f + 0.45f * pulse, apparentSize, depth );
			float inset = humanoid ? 0.47f : 0.26f;
			inner = new Vertex( edge - outward * (width * inset) )
			{
				TexCoord0 = new Vector4( 0f, fraction, opacity, 0f ),
				TexCoord1 = channels
			};
			outer = new Vertex( edge + outward * (width * (1f - inset)) )
			{
				TexCoord0 = new Vector4( 1f, fraction, opacity, 0f ),
				TexCoord1 = channels
			};
		}

		Sample( 0, out Vertex lastInner, out Vertex lastOuter );
		for ( int i = 1; i <= HaloSegments; i++ )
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
}
