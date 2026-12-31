using System;
using Sandbox;

namespace SpellVfx;

public sealed partial class ClientVfxSystem
{
	private Material _arcaneRibbonMaterial;

	private void DrawElementalRibbons( SpellElementId element, Material material, Vector3 camera, Vector3 forward )
	{
		if ( material is null ) return;
		int count = 0;
		for ( int i = 0; i < _activeElementalCount; i++ )
		{
			ref readonly ElementalSlot slot = ref _elementalSlots[_activeElementalIndices[i]];
			if ( slot.Spell.Element != element || slot.Tier >= SpellVfxDistanceTier.FarSilhouette ) continue;
			SpellVfxLayerDef layer = ElementLayer( in slot, SpellVfxLayerKind.ElementMain, slot.Phase );
			if ( layer is null || slot.PhaseAge < layer.DelaySeconds ) continue;

			switch ( slot.Phase )
			{
				case SpellVfxPhase.Flight:
					float travel = MathF.Min( 53f, (slot.To - slot.Origin).Length );
					if ( travel < 2f ) break;
					Vector3 axis = Vector3.Cross( slot.Direction, MathF.Abs( slot.Direction.z ) < 0.9f ? Vector3.Up : Vector3.Right ).Normal;
					Vector3 tail = slot.To - slot.Direction * travel;
					float halfWidth = layer.SizeMax * 0.38f;
					AppendElementRibbon( tail - axis, tail + axis, slot.To - axis * halfWidth, slot.To + axis * halfWidth,
						0f, travel / 28f, 0f, slot.Opacity * 0.8f, slot.Age, camera, forward, ref count );
					break;
				case SpellVfxPhase.Dash:
				case SpellVfxPhase.Trail:
					DrawElementWake( in slot, layer, camera, forward, ref count );
					break;
				case SpellVfxPhase.Tether:
					DrawElementTether( in slot, layer, camera, forward, ref count );
					break;
				case SpellVfxPhase.Zone:
					DrawElementZone( in slot, layer, camera, forward, ref count );
					break;
			}
		}

		if ( _warmupFramesRemaining > 0 )
		{
			Vector3 anchor = camera + forward * 120f;
			Vector3 right = Vector3.Cross( forward, Vector3.Up ).Normal * 3f;
			AppendElementRibbon( anchor - right, anchor + right, anchor - right + Vector3.Up * 3f, anchor + right + Vector3.Up * 3f,
				0f, 1f, 0.04f, 0.04f, 0f, camera, forward, ref count );
		}
		DrawElementBatch( _elementEnergyVertices, count, material );
	}

	private void DrawElementWake( in ElementalSlot slot, SpellVfxLayerDef layer, Vector3 camera, Vector3 forward, ref int count )
	{
		bool dash = slot.Phase == SpellVfxPhase.Dash;
		float lifetime = dash ? MathF.Max( 0.1f, layer.LifetimeMax ) : MathF.Max( 0.1f, layer.TrailLifetimeSeconds );
		int subdivisions = slot.Tier == SpellVfxDistanceTier.NearFull && (!dash || slot.PathCount <= 38) ? 2 : 1;
		for ( int p = 1; p < slot.PathCount; p++ )
		{
			ElementalPathSample a = ElementPathPoint( in slot, p - 1 );
			ElementalPathSample b = ElementPathPoint( in slot, p );
			if ( slot.Age - b.Time >= lifetime ) continue;
			ElementalPathSample before = ElementPathPoint( in slot, Math.Max( 0, p - 2 ) );
			ElementalPathSample after = ElementPathPoint( in slot, Math.Min( slot.PathCount - 1, p + 1 ) );
			if ( (b.Position - a.Position).LengthSquared + (b.Tip - a.Tip).LengthSquared < 0.015f ) continue;
			Vector3 direction = ((b.Position + b.Tip) - (a.Position + a.Tip)).Normal;
			Vector3 side = Vector3.Cross( direction, Vector3.Up ).Normal;
			float start = Math.Clamp( (slot.Age - lifetime - a.Time) / MathF.Max( 0.0001f, b.Time - a.Time ), 0f, 1f );
			for ( int section = 0; section < subdivisions; section++ )
			{
				float t0 = Blend( start, 1f, section / (float)subdivisions );
				float t1 = Blend( start, 1f, (section + 1f) / subdivisions );
				var x = ElementWakeSection( before, a, b, after, slot.Age, lifetime, t0, dash );
				var y = ElementWakeSection( before, a, b, after, slot.Age, lifetime, t1, dash );
				AppendElementRibbon( x.Bottom, x.Top, y.Bottom, y.Top, x.U, y.U,
					x.Fade, y.Fade, slot.Age, camera, forward, ref count );
				if ( dash && side.LengthSquared > 0.01f )
				{
					Vector3 cx = (x.Bottom + x.Top) * 0.5f;
					Vector3 cy = (y.Bottom + y.Top) * 0.5f;
					Vector3 sx = side * Blend( layer.SizeMin, layer.SizeMax, x.Fade );
					Vector3 sy = side * Blend( layer.SizeMin, layer.SizeMax, y.Fade );
					AppendElementRibbon( cx - sx, cx + sx, cy - sy, cy + sy, x.U, y.U,
						x.Fade * 0.72f, y.Fade * 0.72f, slot.Age, camera, forward, ref count );
				}
			}
		}
	}

	private static (Vector3 Bottom, Vector3 Top, float U, float Fade) ElementWakeSection(
		ElementalPathSample before, ElementalPathSample a, ElementalPathSample b,
		ElementalPathSample after, float clock, float lifetime, float t, bool dash )
	{
		Vector3 bottom = Hermite( a.Position, (b.Position - before.Position) * 0.5f,
			b.Position, (after.Position - a.Position) * 0.5f, t );
		Vector3 top = Hermite( a.Tip, (b.Tip - before.Tip) * 0.5f,
			b.Tip, (after.Tip - a.Tip) * 0.5f, t );
		float age = Math.Clamp( (clock - Blend( a.Time, b.Time, t )) / lifetime, 0f, 1f );
		float remain = 1f - age;
		if ( dash )
		{
			float height = Blend( 16f, 43f, MathF.Sqrt( remain ) );
			top = bottom + Vector3.Up * (height * 0.58f);
			bottom -= Vector3.Up * (height * 0.42f);
		}
		else
		{
			bottom = Vector3.Lerp( top, bottom, Blend( 0.25f, 0.93f, remain ) );
		}
		float u = Blend( a.Distance, b.Distance, t ) / (dash ? 48f : 30f);
		float entered = Math.Clamp( (Blend( a.Time, b.Time, t ) - 1f / 60f) * 20f, 0f, 1f );
		float fade = remain * remain * entered;
		return (bottom, top, u, fade);
	}

	private static Vector3 ElementTetherPoint( in ElementalSlot slot, float t )
	{
		float envelope = MathF.Sin( MathF.PI * t );
		Vector3 side = Vector3.Cross( (slot.To - slot.From).Normal, Vector3.Up ).Normal;
		float sag = slot.Spell.Element == SpellElementId.Corruption ? -MathF.Min( 14f, slot.Length * 0.083f ) : 3f;
		return Vector3.Lerp( slot.From, slot.To, t ) + envelope *
			(Vector3.Up * (sag + MathF.Sin( t * 9f - slot.Age * 3f ) * 1.8f)
			+ side * (MathF.Sin( t * 7f + slot.Age * 2.4f ) * 1.9f));
	}

	private void DrawElementTether( in ElementalSlot slot, SpellVfxLayerDef layer, Vector3 camera, Vector3 forward, ref int count )
	{
		if ( slot.Length < 1f ) return;
		Vector3 axis = (slot.To - slot.From).Normal;
		Vector3 side = Vector3.Cross( axis, MathF.Abs( axis.z ) < 0.95f ? Vector3.Up : Vector3.Right ).Normal;
		Vector3 up = Vector3.Cross( side, axis ).Normal;
		int segments = Math.Clamp( (int)MathF.Ceiling( slot.Length / 9f ), 10, 28 );
		Vector3 previous = slot.From;
		float previousWidth = layer.SizeMin * 0.5f;
		float uScale = MathF.Max( 1f, slot.Length / 34f );
		float fade = slot.Opacity * Math.Clamp( slot.Age * 8f, 0f, 1f );
		for ( int i = 1; i <= segments; i++ )
		{
			float t = i / (float)segments;
			float u0 = (i - 1) / (float)segments * uScale;
			float u1 = t * uScale;
			Vector3 point = ElementTetherPoint( in slot, t );
			float w = Blend( layer.SizeMin, layer.SizeMax, MathF.Sin( MathF.PI * t ) ) * 0.5f;
			AppendElementRibbon( previous - up * previousWidth, previous + up * previousWidth, point - up * w, point + up * w,
				u0, u1, fade, fade, slot.Age, camera, forward, ref count );
			AppendElementRibbon( previous - side * previousWidth, previous + side * previousWidth, point - side * w, point + side * w,
				u0, u1, fade * 0.72f, fade * 0.72f, slot.Age, camera, forward, ref count );
			previous = point;
			previousWidth = w;
		}
	}

	private void DrawElementZone( in ElementalSlot slot, SpellVfxLayerDef layer, Vector3 camera, Vector3 forward, ref int count )
	{
		const int segments = 18;
		float age = slot.PhaseAge - layer.DelaySeconds;
		float extent = MathF.Max( 8f, slot.Spell.ZoneRadiusUnits );
		bool corruption = slot.Spell.Element == SpellElementId.Corruption;
		int ringCount = corruption ? 2 : 3;
		for ( int ring = 0; ring < ringCount; ring++ )
		{
			float cycle = age * (corruption ? 0.51f : 0.68f) + ring / (float)ringCount;
			if ( cycle < 0f ) continue;
			float progress = cycle - MathF.Floor( cycle );
			float strength = Math.Clamp( age * 6f, 0f, 1f ) * MathF.Sin( progress * MathF.PI ) * slot.Opacity;
			if ( corruption ) strength *= 0.64f;
			float radius = extent * Blend( 0.18f, 0.96f, progress );
			float width = MathF.Min( extent * 0.18f, Blend( layer.SizeMin, layer.SizeMax, progress ) );
			float angle0 = ring * 2.4f + age * (ring % 2 == 0 ? 0.25f : -0.22f);
			Vector3 previous = new( MathF.Cos( angle0 ), MathF.Sin( angle0 ), 0f );
			Vector3 origin = slot.Origin + Vector3.Up * (3.4f + ring * 0.55f);
			for ( int i = 1; i <= segments; i++ )
			{
				float t = i / (float)segments;
				float old = (i - 1) / (float)segments;
				float angle = angle0 + t * 5.26f;
				Vector3 next = new( MathF.Cos( angle ), MathF.Sin( angle ), 0f );
				float oldRadius = radius + MathF.Sin( (angle0 + old * 5.26f) * 3f + age ) * width * 0.33f;
				float newRadius = radius + MathF.Sin( angle * 3f + age ) * width * 0.33f;
				AppendElementRibbon( origin + previous * (oldRadius - width), origin + previous * (oldRadius + width),
					origin + next * (newRadius - width), origin + next * (newRadius + width),
					old * 4f, t * 4f, MathF.Sin( old * MathF.PI ) * strength, MathF.Sin( t * MathF.PI ) * strength,
					slot.Age + ring * 0.57f, camera, forward, ref count );
				previous = next;
			}
		}
	}

	private void AppendElementRibbon( Vector3 a, Vector3 b, Vector3 c, Vector3 d, float u0, float u1,
		float fade0, float fade1, float time, Vector3 camera, Vector3 forward, ref int count )
	{
		Vector3 along = (c + d - a - b).Normal;
		Vector3 normal = Vector3.Cross( along, (b - a).Normal ).Normal;
		Vector3 middle = (a + b + c + d) * 0.25f;
		float glint = 1f - MathF.Abs( Vector3.Dot( normal, (camera - middle).Normal ) );
		AppendElementMembraneTo( _elementEnergyVertices, ref count, a, b, c, d, fade0, glint, u0, u1,
			camera, forward, fade1, glint, time );
	}
}
