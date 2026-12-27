using System;
using Sandbox;

namespace SpellVfx;

public sealed partial class ClientVfxSystem
{
	private void AppendFireTetherRibbons( Vector3 camera, Vector3 cameraForward, ref int count )
	{
		for ( int i = 0; i < _fireTethers.Length; i++ )
		{
			ref readonly FireTetherSlot tether = ref _fireTethers[i];
			if ( tether.Ribbon is null || !tether.HasSpan || tether.Opacity <= 0f || tether.Tier == SpellVfxDistanceTier.Culled ) continue;

			int segments = Math.Clamp( (int)MathF.Ceiling( tether.Length / 9f ), 6, MaxTetherSegments );
			if ( tether.Tier != SpellVfxDistanceTier.NearFull ) segments = Math.Max( 4, segments / 2 );
			MakeFireTetherEdge( in tether, 0f, camera, cameraForward, out Vertex first, out Vertex second );
			for ( int j = 1; j <= segments; j++ )
			{
				MakeFireTetherEdge( in tether, j / (float)segments, camera, cameraForward, out Vertex left, out Vertex right );
				_fireAuraHaloVertices[count++] = first;
				_fireAuraHaloVertices[count++] = second;
				_fireAuraHaloVertices[count++] = left;
				_fireAuraHaloVertices[count++] = left;
				_fireAuraHaloVertices[count++] = second;
				_fireAuraHaloVertices[count++] = right;
				first = left;
				second = right;
			}
		}
	}

	private static void MakeFireTetherEdge( in FireTetherSlot tether, float t, Vector3 camera, Vector3 cameraForward,
		out Vertex left, out Vertex right )
	{
		Vector3 center = SampleFireTether( in tether, t );
		Vector3 tangent = FireTetherTangent( in tether, t );
		Vector3 side = Vector3.Cross( (camera - center).Normal, tangent ).Normal;
		if ( side.LengthSquared < 0.01f ) side = tether.Lateral;

		float flicker = 0.5f + 0.5f * MathF.Sin( t * 32f - tether.Age * 9f );
		float tierScale = tether.Tier == SpellVfxDistanceTier.FarSilhouette ? 0.55f : 1f;
		float width = Math.Clamp( Blend( tether.Ribbon.SizeMin, tether.Ribbon.SizeMax, flicker ), 0.3f, 16f ) * tierScale;
		float depth = Vector3.Dot( center - camera, cameraForward );
		float endFade = Math.Clamp( MathF.Min( t, 1f - t ) * 14f, 0f, 1f );
		float opacity = tether.Opacity * tierScale * Blend( 0.22f, 0.68f, endFade ) * Blend( 0.75f, 1f, flicker );
		Vector4 channels = new( 0.85f, Blend( 0.43f, 0.75f, flicker ), width / MathF.Max( 1f, depth ), depth );
		left = new Vertex( center - side * (0.5f * width) ) { TexCoord0 = new Vector4( 0f, t, opacity, 0f ), TexCoord1 = channels };
		right = new Vertex( center + side * (0.5f * width) ) { TexCoord0 = new Vector4( 1f, t, opacity, 0f ), TexCoord1 = channels };
	}

	private void AppendFireTetherFlames( Vector3 camera, Vector3 cameraForward, ref int count )
	{
		for ( int i = 0; i < _fireTethers.Length; i++ )
		{
			ref readonly FireTetherSlot tether = ref _fireTethers[i];
			SpellVfxLayerDef layer = tether.Flames;
			if ( layer is null || layer.EmissionRate <= 0f || !tether.HasSpan || tether.Opacity <= 0f
				|| tether.Tier >= SpellVfxDistanceTier.FarSilhouette ) continue;

			int flames = Math.Clamp( (int)(layer.EmissionRate * (layer.LifetimeMin + layer.LifetimeMax) * 0.5f), 1, 26 );
			if ( tether.Tier == SpellVfxDistanceTier.MidReduced ) flames = Math.Max( 1, flames / 2 );
			float packingFade = Math.Clamp( tether.Length / (flames * 6f), 0.05f, 1f );

			for ( int j = 0; j < flames && count + OctagonVerticesPerParticle <= _fireTrailFlameVertices.Length; j++ )
			{
				float t = (j / (float)flames + tether.Age * 0.62f) % 1f;
				Vector3 center = SampleFireTether( in tether, t );
				float depth = Vector3.Dot( center - camera, cameraForward );
				if ( depth <= 1f ) continue;

				Vector3 toCamera = (camera - center).Normal;
				Vector3 tangent = FireTetherTangent( in tether, t );
				Vector3 right = Vector3.Cross( tangent, toCamera ).Normal;
				if ( right.LengthSquared < 0.01f ) right = tether.Lateral;
				Vector3 axis = Vector3.Cross( toCamera, right ).Normal;
				float riseSide = Vector3.Dot( right, Vector3.Up ) >= 0f ? 1f : -1f;
				float phase = (tether.Age * 2.45f + j * 0.381966f) % 1f;
				float lifeFade = SampleLut( TrailFlameBellOpacityLut, phase );
				float edge = Math.Clamp( MathF.Min( t, 1f - t ) * 10f, 0f, 1f );
				float width = Math.Clamp( Blend( layer.SizeMin, layer.SizeMax, lifeFade ), 0.2f, 14f );
				float length = MathF.Min( tether.Length * 0.43f, width * Blend( 1.4f, 2.35f, lifeFade ) );
				float alpha = tether.Opacity * edge * Blend( 2f, 18f, lifeFade );
				float lift = Blend( 0.08f, 0.56f, lifeFade ) + 0.16f * MathF.Sin( j * 4.37f + tether.Age * 5f );
				center += Vector3.Up * (width * lift);
				axis = (axis + right * (riseSide * (0.20f + lifeFade * 0.26f))).Normal;
				right = Vector3.Cross( axis, toCamera ).Normal;
				Vector4 channels = new( 0.74f + (j % 4) * 0.11f, tether.Opacity * edge * packingFade,
					MathF.Max( length, width ) / depth, depth );
				AppendSlashFlameOctagon( center, right * (width * 0.5f), axis * (length * 0.5f), alpha,
					_fireVfxSimTime + (j % 7) * 0.082f, channels, ref count );
			}
		}
	}
}
