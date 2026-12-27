using System;
using Sandbox;

namespace SpellVfx;

public sealed partial class ClientVfxSystem
{
	// Each stroke keeps its endpoints fixed while its interior is regenerated 20 times per second.
	private void DrawLightning( in ElementalSlot slot, Vector3 camera, Vector3 forward, ref int count )
	{
		SpellVfxPhase phase = slot.Phase;
		SpellVfxLayerDef main = ElementLayer( in slot, SpellVfxLayerKind.ElementMain, phase );
		SpellVfxLayerDef detail = ElementLayer( in slot, SpellVfxLayerKind.ElementDetail, phase );
		int tick = (int)MathF.Floor( slot.Age * 20f );
		float opacity = slot.Opacity;
		if ( opacity <= 0f ) return;
		if ( slot.Tier == SpellVfxDistanceTier.FarSilhouette )
		{
			if ( main is null ) return;
			if ( phase == SpellVfxPhase.Tether )
				AppendElementStrip( slot.From, slot.To, 1.5f, opacity * 0.6f, 0.8f, camera, forward, ref count );
			else if ( phase == SpellVfxPhase.Flight )
				AppendElementStrip( slot.To - slot.Direction * 28f, slot.To, 1.7f, opacity * 0.7f, 0.9f, camera, forward, ref count );
			else if ( phase is SpellVfxPhase.Contact or SpellVfxPhase.Explosion )
				AppendElementBillboard( slot.To, 12f, opacity * Math.Clamp( 1f - slot.PhaseAge * 6f, 0f, 1f ),
					0.96f, camera, forward, ref count );
			else if ( phase == SpellVfxPhase.Zone )
				AppendElementBillboard( slot.Origin + Vector3.Up * 4f, 12f,
					opacity * Math.Clamp( 1f - (slot.Age * 2.3f % 1f) * 3f, 0f, 1f ), 0.9f, camera, forward, ref count );
			return;
		}

		switch ( phase )
		{
			case SpellVfxPhase.Flight:
			{
				Vector3 head = slot.To;
				Vector3 axis = slot.Direction.LengthSquared > 0.001f ? slot.Direction.Normal : Vector3.Forward;
				float traveled = (head - slot.Origin).Length;
				float length = MathF.Min( traveled, 45f );
				if ( main is not null )
				{
					AppendLightningArc( head - axis * length, head, MathF.Max( 0.55f, main.SizeMin ),
						opacity, 1.8f, tick + slot.Index * 17, camera, forward, ref count );
					AppendElementBillboard( head, MathF.Max( 2f, main.SizeMax ), opacity, 1f, camera, forward, ref count );
				}
				if ( detail is not null && length > 2f )
				{
					LightningBasis( axis, out Vector3 side, out Vector3 up );
					for ( int i = 0; i < 3; i++ )
					{
						float t = 0.2f + i * 0.24f;
						Vector3 start = head - axis * (length * t);
						Vector3 end = start - axis * (5f + i * 2f) + (i % 2 == 0 ? side : -side) * (4f + i * 1.5f) + up * (i - 1f);
						AppendLightningArc( start, end, MathF.Max( 0.24f, detail.SizeMin ), opacity * 0.7f,
							1.5f, tick + i * 23, camera, forward, ref count );
					}
				}
				break;
			}
			case SpellVfxPhase.Explosion:
			case SpellVfxPhase.Contact:
			{
				bool heavy = phase == SpellVfxPhase.Explosion;
				float fade = Math.Clamp( 1f - slot.PhaseAge / (heavy ? 0.48f : 0.25f), 0f, 1f ) * opacity;
				float expansion = Math.Clamp( slot.PhaseAge / (heavy ? 0.08f : 0.045f), 0f, 1f );
				if ( main is not null && fade > 0f )
				{
					float size = MathF.Max( 2f, main.SizeMax ) * (1f - 0.50f * (1f - fade));
					AppendElementBillboard( slot.To, size, fade, 1f, camera, forward, ref count );
					int rays = heavy ? 8 : 4;
					for ( int i = 0; i < rays; i++ )
					{
						Vector3 axis = LightningRadial( i, rays, tick + slot.Index * 41 );
						float length = (heavy ? 36f : 17f) * expansion * (0.72f + 0.28f * LightningRandom( i + 13 ));
						AppendLightningArc( slot.To, slot.To + axis * length, MathF.Max( 0.35f, main.SizeMin ),
							fade, heavy ? 3f : 1.8f, tick + i * 31, camera, forward, ref count );
					}
				}
				if ( detail is not null && fade > 0f )
				{
					int rayCount = heavy ? 5 : 2;
					for ( int i = 0; i < rayCount; i++ )
					{
						Vector3 radial = LightningRadial( i + 2, rayCount + 2, tick + 97 );
						Vector3 start = slot.To + radial * (heavy ? 18f : 7f) * expansion;
						Vector3 end = start + (radial + Vector3.Up * 0.3f).Normal * (heavy ? 15f : 7f) * expansion;
						AppendLightningArc( start, end, MathF.Max( 0.20f, detail.SizeMin ), fade * 0.62f,
							1.5f, tick + i * 13 + 113, camera, forward, ref count );
					}
				}
				break;
			}
			case SpellVfxPhase.Zone:
			{
				float radius = Math.Clamp( slot.Spell.ZoneRadiusUnits, 20f, 180f );
				SpellVfxLayerDef mist = ElementLayer( in slot, SpellVfxLayerKind.ElementMist, phase );
				if ( mist is not null && slot.Tier == SpellVfxDistanceTier.NearFull )
				{
					float intensity = Math.Clamp( mist.EmissionRate, 0.01f, 0.65f ) * opacity;
					for ( int i = 0; i < 9; i++ )
					{
						float angle = i * 2.399963f;
						float r = radius * MathF.Sqrt( (i + 0.5f) / 9f ) * 0.75f;
						float drift = slot.Age * 0.32f + i * 1.73f;
						Vector3 location = slot.Origin + new Vector3(
							MathF.Cos( angle ) * r + MathF.Sin( drift ) * 3f,
							MathF.Sin( angle ) * r + MathF.Cos( drift * 0.8f ) * 3f,
							4f + (i % 3) * 2.5f + MathF.Sin( drift * 0.7f ) );
						float size = Blend( MathF.Max( 8f, mist.SizeMin ), MathF.Max( 12f, mist.SizeMax ), LightningRandom( i * 19 + 67 ) ) * 1.8f;
						AppendElementMist( location, size, size * 0.38f, intensity * 0.50f, camera, forward, ref count );
					}
				}
				float burstAge = (slot.Age * 2.3f) % 1f;
				float pulse = Math.Clamp( (0.63f - burstAge) / 0.20f, 0f, 1f );
				int branches = slot.Tier == SpellVfxDistanceTier.NearFull ? 6 : 3;
				for ( int i = 0; i < branches; i++ )
				{
					int burst = (int)MathF.Floor( slot.Age * 2.3f );
					float flicker = 0.62f + LightningRandom( tick * 79 + i * 17 ) * 0.38f;
					float flash = pulse * flicker * opacity;
					float angle = i * MathF.Tau / branches + burst * 0.31f;
					Vector3 a = slot.Origin + new Vector3( MathF.Cos( angle ), MathF.Sin( angle ), 0f ) * radius * 0.25f + Vector3.Up * 2f;
					Vector3 b = slot.Origin + new Vector3( MathF.Cos( angle + 0.31f ), MathF.Sin( angle + 0.31f ), 0f ) * radius * 0.90f + Vector3.Up * 3f;
					if ( main is not null && flash > 0f )
						AppendLightningArc( a, b, MathF.Max( 1f, main.SizeMin * 1.35f ), flash, 2.1f, tick + i * 37, camera, forward, ref count );
					if ( detail is not null && flash > 0f )
					{
						Vector3 branch = (a + b) * 0.58f;
						Vector3 outwards = new Vector3( -MathF.Sin( angle ), MathF.Cos( angle ), 0.4f );
						AppendLightningArc( branch, branch + outwards * radius * 0.30f, MathF.Max( 0.45f, detail.SizeMin ),
							flash * 0.60f, 1.2f, tick + i * 37 + 72, camera, forward, ref count );
						if ( slot.Tier == SpellVfxDistanceTier.NearFull && (i + tick) % 3 == 0 )
							AppendElementBillboard( branch + Vector3.Up * 2f, 13f, flash * 0.26f, 0.6f,
								camera, forward, ref count, 8f + (i + tick) % 4 );
					}
				}
				break;
			}
			case SpellVfxPhase.Aura:
			{
				float radius = slot.Direction == Vector3.Up ? 12f : 3.2f;
				int arcs = slot.Tier == SpellVfxDistanceTier.NearFull ? 7 : 3;
				AppendLightningAura( slot.From, slot.To, radius, main, detail, opacity, tick, arcs, camera, forward, ref count );
				break;
			}
			case SpellVfxPhase.Dash:
			case SpellVfxPhase.Trail:
			{
				int stride = slot.Tier == SpellVfxDistanceTier.NearFull ? 1 : 2;
				for ( int i = stride; i < slot.PathCount; i += stride )
				{
					var a = ElementPathPoint( in slot, i - stride );
					var b = ElementPathPoint( in slot, i );
					float age = MathF.Max( 0f, slot.Age - b.Time );
					float trailFade = Math.Clamp( 1f - age / (phase == SpellVfxPhase.Dash ? 0.32f : 0.20f), 0f, 1f ) * opacity;
					if ( trailFade <= 0f ) continue;
					if ( main is not null )
						AppendLightningArc( a.Tip, b.Tip, MathF.Max( 0.28f, main.SizeMin ), trailFade,
							1.4f, tick + i * 17, camera, forward, ref count );
					if ( detail is not null && phase == SpellVfxPhase.Trail )
					{
						AppendElementMembrane( a.Position, a.Tip, b.Position, b.Tip, trailFade * 0.064f, 0.05f,
							camera, forward, ref count );
						AppendLightningArc( a.Position, b.Position, MathF.Max( 0.18f, detail.SizeMin ),
							trailFade * 0.6f, 0.8f, tick + i * 23 + 31, camera, forward, ref count );
					}
				}
				if ( phase == SpellVfxPhase.Dash && (main is not null || detail is not null) )
				{
					float fade = Math.Clamp( 1f - (slot.Age - slot.Spell.DashDurationSeconds) / 0.24f, 0f, 1f );
					int arcs = slot.Tier == SpellVfxDistanceTier.NearFull ? 7 : 3;
					AppendLightningAura( slot.To - Vector3.Up * 28f, slot.To + Vector3.Up * 24f, 12f,
						main, detail, opacity * fade, tick, arcs, camera, forward, ref count );
				}
				break;
			}
			case SpellVfxPhase.Tether:
			{
				if ( slot.Length < 2f ) break;
				Vector3 span = slot.To - slot.From;
				Vector3 axis = span.Normal;
				LightningBasis( axis, out Vector3 side, out Vector3 up );
				if ( main is not null )
					AppendLightningArc( slot.From, slot.To, MathF.Max( 0.40f, main.SizeMin ), opacity * 0.85f,
						MathF.Min( slot.Length * 0.035f, 5f ), tick + slot.Index * 41, camera, forward, ref count );
				if ( detail is not null )
				{
					int branches = slot.Tier == SpellVfxDistanceTier.NearFull ? 5 : 2;
					for ( int i = 0; i < branches; i++ )
					{
						float startT = (i + 0.25f + (tick % 3) * 0.13f) / branches;
						float endT = MathF.Min( 0.98f, startT + 0.15f );
						Vector3 a = slot.From + span * startT;
						Vector3 b = slot.From + span * endT + (i % 2 == 0 ? side : -side) * (3f + i) + up * 2f;
						AppendLightningArc( a, b, MathF.Max( 0.22f, detail.SizeMin ), opacity * 0.72f,
							1.5f, tick + i * 59 + 13, camera, forward, ref count );
					}
					for ( int i = 0; i < 4; i++ )
					{
						float t = (slot.Age * 1.65f + i * 0.25f) % 1f;
						Vector3 pos = slot.From + span * t;
						AppendElementBillboard( pos, MathF.Max( 4f, detail.SizeMax * 1.5f ), opacity * 0.70f, 1f, camera, forward, ref count );
						AppendElementBillboard( pos + up * 2f, 8f, opacity * 0.32f, 0.65f,
							camera, forward, ref count, 8f + (i + tick) % 4 );
					}
				}
				break;
			}
		}
	}

	private void AppendLightningAura( Vector3 from, Vector3 to, float radius,
		SpellVfxLayerDef main, SpellVfxLayerDef detail, float opacity, int tick, int arcs,
		Vector3 camera, Vector3 forward, ref int count )
	{
		Vector3 axis = to - from;
		float length = axis.Length;
		if ( length < 0.1f || opacity <= 0f ) return;
		axis /= length;
		LightningBasis( axis, out Vector3 side, out Vector3 up );
		for ( int i = 0; i < arcs; i++ )
		{
			float t = (i + 0.5f) / arcs;
			float angle = i * 2.399963f + tick * 0.19f;
			Vector3 radial = side * MathF.Cos( angle ) + up * MathF.Sin( angle );
			Vector3 start = from + axis * (t * length) + radial * radius;
			Vector3 end = from + axis * (Math.Clamp( t + 0.18f, 0f, 1f ) * length)
				+ (side * MathF.Cos( angle + 1.4f ) + up * MathF.Sin( angle + 1.4f )) * radius;
			SpellVfxLayerDef layer = i % 2 == 0 ? main : detail;
			if ( layer is null ) continue;
			AppendLightningArc( start, end, MathF.Max( 0.25f, layer.SizeMin ), opacity * 0.75f,
				1.4f, tick + i * 67, camera, forward, ref count );
		}
	}

	private void AppendLightningArc( Vector3 start, Vector3 end, float width, float opacity, float deviation, int seed,
		Vector3 camera, Vector3 forward, ref int count )
	{
		Vector3 axis = end - start;
		float length = axis.Length;
		if ( length < 0.1f || opacity <= 0f ) return;
		axis /= length;
		LightningBasis( axis, out Vector3 side, out Vector3 up );
		int segments = Math.Clamp( (int)MathF.Ceiling( length / 15f ), 2, 14 );
		Vector3 previous = start;
		for ( int i = 1; i <= segments; i++ )
		{
			float t = i / (float)segments;
			float envelope = MathF.Sin( t * MathF.PI );
			float a = LightningRandom( seed * 31 + i * 71 ) * 2f - 1f;
			float b = LightningRandom( seed * 47 + i * 89 + 19 ) * 2f - 1f;
			Vector3 current = start + axis * (length * t) + (side * a + up * b) * deviation * envelope;
			AppendElementStrip( previous, current, width * 2.8f, opacity * 0.13f, 0.02f, camera, forward, ref count );
			AppendElementStrip( previous, current, width, opacity, 0.85f, camera, forward, ref count );
			previous = current;
		}
	}

	private static void LightningBasis( Vector3 axis, out Vector3 side, out Vector3 up )
	{
		side = Vector3.Cross( axis, Vector3.Up ).Normal;
		if ( side.LengthSquared < 0.01f ) side = Vector3.Cross( axis, Vector3.Forward ).Normal;
		up = Vector3.Cross( side, axis ).Normal;
	}

	private static Vector3 LightningRadial( int index, int count, int seed )
	{
		float angle = MathF.Tau * (index / (float)count + LightningRandom( seed + index * 29 ) * 0.07f);
		float z = LightningRandom( seed * 11 + index * 13 ) * 1.2f - 0.35f;
		return new Vector3( MathF.Cos( angle ), MathF.Sin( angle ), z ).Normal;
	}

	private static float LightningRandom( int seed )
	{
		unchecked
		{
			uint n = (uint)seed;
			n ^= n >> 16;
			n *= 0x7feb352du;
			n ^= n >> 15;
			n *= 0x846ca68bu;
			n ^= n >> 16;
			return (n & 0x00ffffff) / 16777215f;
		}
	}

	private void EmitLightning( ref ElementalSlot slot, float dt )
	{
		SpellVfxLayerDef particles = ElementLayer( in slot, SpellVfxLayerKind.ElementParticles, slot.Phase );
		if ( particles is null || dt <= 0f || slot.Tier >= SpellVfxDistanceTier.FarSilhouette ) return;

		bool burst = slot.Phase is SpellVfxPhase.Explosion or SpellVfxPhase.Contact;
		if ( !burst && particles.EmissionDuration > 0f && slot.PhaseAge > particles.EmissionDuration ) return;
		int count;
		if ( burst )
		{
			if ( slot.BurstEmitted ) return;
			slot.BurstEmitted = true;
			count = Math.Clamp( particles.BurstCount, 0, 100 );
			if ( slot.Tier == SpellVfxDistanceTier.MidReduced ) count = (count + 1) / 2;
		}
		else
		{
			float density = slot.Tier == SpellVfxDistanceTier.MidReduced ? 0.4f : 1f;
			if ( slot.Phase == SpellVfxPhase.Zone )
				density *= 0.45f + 0.55f * MathF.Max( 0f, MathF.Sin( slot.Age * 8f ) );
			bool byDistance = slot.Phase is SpellVfxPhase.Flight or SpellVfxPhase.Dash or SpellVfxPhase.Trail;
			if ( byDistance && particles.DistancePerParticleCm > 0f )
			{
				float distance = (slot.To - slot.PreviousTo).Length;
				float spacing = MathF.Max( 1.5f, particles.DistancePerParticleCm * InchesPerCm );
				slot.EmissionCredit += distance * density / spacing;
			}
			else
			{
				slot.EmissionCredit += MathF.Max( 0f, particles.EmissionRate ) * density * dt;
			}
			count = Math.Min( 64, (int)slot.EmissionCredit );
			slot.EmissionCredit -= MathF.Floor( slot.EmissionCredit );
		}

		for ( int i = 0; i < count; i++ )
		{
			float along = SampleRange( 0f, 1f );
			float frameFraction = (i + along) / Math.Max( 1, count );
			Vector3 position = slot.To;
			switch ( slot.Phase )
			{
				case SpellVfxPhase.Zone:
				{
					float radius = Math.Clamp( slot.Spell.ZoneRadiusUnits, 20f, 180f );
					float angle = SampleRange( 0f, MathF.Tau );
					float distance = radius * MathF.Sqrt( along );
					position = slot.Origin + new Vector3( MathF.Cos( angle ) * distance, MathF.Sin( angle ) * distance, 2f );
					break;
				}
				case SpellVfxPhase.Tether:
				case SpellVfxPhase.Aura:
					Vector3 source = slot.PreviousFrom + (slot.From - slot.PreviousFrom) * frameFraction;
					Vector3 target = slot.PreviousTo + (slot.To - slot.PreviousTo) * frameFraction;
					position = source + (target - source) * along;
					break;
				case SpellVfxPhase.Flight:
					position = slot.PreviousTo + (slot.To - slot.PreviousTo) * frameFraction;
					break;
				case SpellVfxPhase.Trail:
				case SpellVfxPhase.Dash:
					position = slot.PreviousTo + (slot.To - slot.PreviousTo) * frameFraction;
					break;
			}
			Vector3 direction = new Vector3( SampleRange( -1f, 1f ), SampleRange( -1f, 1f ), SampleRange( -0.5f, 1f ) );
			if ( direction.LengthSquared < 0.001f ) direction = Vector3.Up;
			direction = direction.Normal;
			float spread = MathF.Max( 0f, SampleRange( particles.SpawnRadiusMin, particles.SpawnRadiusMax ) );
			position += direction * spread;
			float speed = MathF.Max( 0f, SampleRange( particles.SpeedMin, particles.SpeedMax ) );
			float life = Math.Clamp( SampleRange( particles.LifetimeMin, particles.LifetimeMax ), 0.03f, 1f );
			float size = MathF.Max( 0.05f, SampleRange( particles.SizeMin, particles.SizeMax ) );
			float drag = MathF.Max( 0f, SampleRange( particles.DragMin, particles.DragMax ) );
			EmitElementParticle( SpellElementId.Lightning, position, direction * speed, life, size, drag,
				particles.BuoyancyUp - particles.GravityDown, 1f, true );
		}
	}
}
