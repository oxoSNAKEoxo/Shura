using System;
using Sandbox;
using Sandbox.Rendering;

namespace SpellVfx;

public sealed partial class ClientVfxSystem
{
	private readonly Vertex[] _waterSlashVertices = new Vertex[16_384];
	private Material _waterSlashMaterial;

	private void PreloadWaterTrail()
	{
		_waterSlashMaterial = Material.Load( "spell_vfx/materials/m_spell_water_slash_ribbon.vmat" );
	}

	private void DrawWaterTrailRibbons()
	{
		if ( _waterSlashMaterial is null ) return;
		Vector3 camera = Graphics.CameraPosition;
		Vector3 forward = Graphics.CameraRotation.Forward;
		int count = 0;
		for ( int i = 0; i < _elementalSlots.Length; i++ )
		{
			ref readonly ElementalSlot slot = ref _elementalSlots[i];
			if ( slot.Spell?.Element != SpellElementId.Water || slot.Phase != SpellVfxPhase.Trail
				|| slot.Tier >= SpellVfxDistanceTier.FarSilhouette || slot.PathCount < 2 ) continue;
			SpellVfxLayerDef ribbon = ElementLayer( in slot, SpellVfxLayerKind.ElementMain, slot.Phase );
			if ( ribbon is null ) continue;
			float life = ribbon.TrailLifetimeSeconds > 0f ? ribbon.TrailLifetimeSeconds : 0.322727f;
			int first = 0;
			while ( first < slot.PathCount - 1 && slot.Age - ElementPathPoint( in slot, first ).Time >= life )
				first++;
			int last = slot.PathCount - 1;
			if ( first >= last ) continue;

			// Shura locks U at both ends and parameterizes it by centerline distance.
			float total = 0f;
			for ( int p = first + 1; p <= last; p++ )
				total += WaterTrailDistance( ElementPathPoint( in slot, p - 1 ), ElementPathPoint( in slot, p ) );
			if ( total < 0.01f ) continue;
			int subdivisions = slot.Tier == SpellVfxDistanceTier.MidReduced ? 2 : 4;
			float u = 1f;
			for ( int p = first; p < last; p++ )
			{
				ElementalPathSample a = ElementPathPoint( in slot, p );
				ElementalPathSample b = ElementPathPoint( in slot, p + 1 );
				ElementalPathSample prev = ElementPathPoint( in slot, Math.Max( first, p - 1 ) );
				ElementalPathSample next = ElementPathPoint( in slot, Math.Min( last, p + 2 ) );
				float segmentU = WaterTrailDistance( a, b ) / total;
				if ( count + subdivisions * 6 > _waterSlashVertices.Length ) break;
				for ( int sub = 0; sub < subdivisions; sub++ )
				{
					float t0 = sub / (float)subdivisions;
					float t1 = (sub + 1f) / subdivisions;
					WaterTrailEdge( in slot, prev, a, b, next, life, t0, u - segmentU * t0,
						camera, forward, out Vertex aBase, out Vertex aTip );
					WaterTrailEdge( in slot, prev, a, b, next, life, t1, u - segmentU * t1,
						camera, forward, out Vertex bBase, out Vertex bTip );
					_waterSlashVertices[count++] = aBase;
					_waterSlashVertices[count++] = aTip;
					_waterSlashVertices[count++] = bBase;
					_waterSlashVertices[count++] = bBase;
					_waterSlashVertices[count++] = aTip;
					_waterSlashVertices[count++] = bTip;
				}
				u -= segmentU;
			}
		}
		if ( _warmupFramesRemaining > 0 && count + 6 <= _waterSlashVertices.Length )
		{
			Vector3 anchor = camera + forward * 120f;
			MakeWaterTrailVertices( anchor - Vector3.Up * 2f, anchor + Vector3.Up * 2f,
				0f, 0.01f, 0f, camera, forward, out Vertex a, out Vertex b );
			MakeWaterTrailVertices( anchor + Vector3.Right * 4f - Vector3.Up * 2f, anchor + Vector3.Right * 4f + Vector3.Up * 2f,
				1f, 0.01f, 0f, camera, forward, out Vertex c, out Vertex d );
			_waterSlashVertices[count++] = a;
			_waterSlashVertices[count++] = b;
			_waterSlashVertices[count++] = c;
			_waterSlashVertices[count++] = c;
			_waterSlashVertices[count++] = b;
			_waterSlashVertices[count++] = d;
		}
		if ( count > 0 )
			Graphics.Draw( _waterSlashVertices.AsSpan( 0, count ), count, _waterSlashMaterial, null, Graphics.PrimitiveType.Triangles );
	}

	private static float WaterTrailDistance( ElementalPathSample a, ElementalPathSample b )
		=> ((b.Position + b.Tip - a.Position - a.Tip) * 0.5f).Length;

	private void WaterTrailEdge( in ElementalSlot slot, ElementalPathSample previous, ElementalPathSample a,
		ElementalPathSample b, ElementalPathSample next, float life, float t, float u,
		Vector3 camera, Vector3 forward, out Vertex baseVertex, out Vertex tipVertex )
	{
		Vector3 basePosition = Hermite( a.Position, (b.Position - previous.Position) * 0.5f,
			b.Position, (next.Position - a.Position) * 0.5f, t );
		Vector3 tipPosition = Hermite( a.Tip, (b.Tip - previous.Tip) * 0.5f,
			b.Tip, (next.Tip - a.Tip) * 0.5f, t );
		float age = Math.Clamp( (slot.Age - Blend( a.Time, b.Time, t )) / life, 0f, 1f );
		// Niagara's inherited point velocity starts at zero and the curl accelerates each sample.
		Vector3 center = (basePosition + tipPosition) * 0.5f;
		Vector3 offset = new Vector3( 0.65f, 0.125f, 0.37f ) * (271f + slot.Index * 17f);
		Vector3 localCm = (center - slot.Origin) / InchesPerCm;
		localCm.y = -localCm.y;
		Vector3 curl = SpellVfxCurlField.Sample( localCm, offset, 16f, Vector3.Forward, slot.Age );
		curl.y = -curl.y;
		float elapsed = age * life;
		Vector3 displacement = curl * (0.5f * 780.284f * InchesPerCm * elapsed * elapsed);
		basePosition += displacement;
		tipPosition += displacement;
		float fadeAge = Math.Clamp( (age - 0.5f) * 2f, 0f, 1f );
		float fade = (1f - fadeAge * fadeAge * (3f - 2f * fadeAge)) * slot.Opacity;
		if ( slot.Tier == SpellVfxDistanceTier.MidReduced ) fade *= 0.65f;
		MakeWaterTrailVertices( basePosition, tipPosition, u, fade, slot.Age, camera, forward, out baseVertex, out tipVertex );
	}

	private static void MakeWaterTrailVertices( Vector3 basePosition, Vector3 tipPosition, float u, float opacity,
		float time, Vector3 camera, Vector3 forward, out Vertex baseVertex, out Vertex tipVertex )
	{
		float width = (tipPosition - basePosition).Length;
		float depthBase = MathF.Max( 1f, Vector3.Dot( basePosition - camera, forward ) );
		float depthTip = MathF.Max( 1f, Vector3.Dot( tipPosition - camera, forward ) );
		baseVertex = new Vertex( basePosition ) {
			TexCoord0 = new Vector4( u, 1f, opacity, time ), TexCoord1 = new Vector4( 1f, 0f, width / depthBase, depthBase ) };
		tipVertex = new Vertex( tipPosition ) {
			TexCoord0 = new Vector4( u, 0f, opacity, time ), TexCoord1 = new Vector4( 1f, 0f, width / depthTip, depthTip ) };
	}
}
