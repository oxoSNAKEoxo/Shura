using System;
using Sandbox;

namespace SpellVfx;

public sealed partial class ClientVfxSystem
{
	// Shura Bolt updates the interior at 32 Hz while keeping both endpoints fixed.
	private void DrawLightning( in ElementalSlot slot, Vector3 camera, Vector3 forward, ref int count )
	{
		SpellVfxPhase phase = slot.Phase;
		SpellVfxLayerDef main = ElementLayer( in slot, SpellVfxLayerKind.ElementMain, phase );
		SpellVfxLayerDef detail = ElementLayer( in slot, SpellVfxLayerKind.ElementDetail, phase );
		int tick = (int)MathF.Floor( slot.Age * 32f );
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
				float length = MathF.Min( traveled, 65f );
				if ( main is not null )
				{
					AppendLightningArc( head - axis * length, head, MathF.Max( 0.85f, main.SizeMin ),
						opacity, 7.5f, tick + slot.Index * 17, camera, forward, ref count );
					AppendElementBillboard( head, MathF.Max( 2f, main.SizeMax * 0.48f ), opacity * 0.62f, 1f, camera, forward, ref count );
				}
				if ( detail is not null && length > 2f )
				{
					AppendLightningArc( head - axis * length, head, MathF.Max( 0.7f, detail.SizeMin ),
						opacity * 0.8f, 7.5f, tick + slot.Index * 17, camera, forward, ref count, branches: 2, filament: false );
				}
				break;
			}
			case SpellVfxPhase.Explosion:
			case SpellVfxPhase.Contact:
			{
				bool heavy = phase == SpellVfxPhase.Explosion;
				DrawLightningStrike( in slot, main, detail, heavy, tick, camera, forward, ref count );
				break;
			}
			case SpellVfxPhase.Zone:
			{
				float radius = Math.Clamp( slot.Spell.ZoneRadiusUnits, 20f, 180f );
				SpellVfxLayerDef mist = ElementLayer( in slot, SpellVfxLayerKind.ElementMist, phase );
				if ( mist is not null && slot.Tier == SpellVfxDistanceTier.NearFull )
				{
					DrawLightningCloud( in slot, mist, radius, camera, forward );
				}
				float cycle = slot.Age * 2.3f;
				int burst = (int)cycle;
				int arcs = slot.Tier == SpellVfxDistanceTier.NearFull ? 5 : 2;
				for ( int i = 0; i < arcs; i++ )
				{
					int seed = burst * 53 + i * 37;
					float localAge = cycle - burst - 0.18f * LightningRandom( seed + 3 );
					if ( localAge < 0f || localAge > 0.46f ) continue;
					float flash = opacity * Math.Clamp( (0.46f - localAge) / 0.28f, 0f, 1f );
					float angle = MathF.Tau * (i / (float)arcs + LightningRandom( seed + 31 ) * 0.24f) + burst * 0.57f;
					Vector3 radial = new( MathF.Cos( angle ), MathF.Sin( angle ), 0f );
					Vector3 side = new( -radial.y, radial.x, 0f );
					Vector3 a = slot.Origin + radial * radius * 0.24f + side * radius * 0.21f + Vector3.Up * 8f;
					Vector3 b = slot.Origin + (radial * 0.82f - side * 0.30f) * radius + Vector3.Up * 3.5f;
					AppendLightningArc( a, b, MathF.Max( 1.2f, main?.SizeMin ?? 0f ), flash, 11f, tick + seed,
						camera, forward, ref count, branches: detail is null ? 0 : 1, filament: main is not null, ground: true );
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
				AppendLightningArc( slot.From, slot.To, MathF.Max( 1.4f, main?.SizeMin ?? 0f ), opacity * 0.86f,
					MathF.Min( slot.Length * 0.078f, 15f ), tick + slot.Index * 41, camera, forward, ref count,
					branches: detail is null ? 0 : slot.Tier == SpellVfxDistanceTier.NearFull ? 3 : 1,
					filament: main is not null, pulse: detail is null ? -1f : slot.Age * 3.8f );
				break;
			}
		}
	}

	private void DrawLightningCloud( in ElementalSlot slot, SpellVfxLayerDef mist, float radius, Vector3 camera, Vector3 forward )
	{
		const int lobes = 13;
		Span<Vector3> centers = stackalloc Vector3[lobes];
		Span<float> widths = stackalloc float[lobes];
		Span<int> order = stackalloc int[lobes];
		float flicker = 0.16f * MathF.Max( 0f, MathF.Sin( slot.Age * 2.3f * MathF.Tau ) );
		for ( int i = 0; i < lobes; i++ )
		{
			float angle = i * 2.399963f;
			float r = radius * MathF.Sqrt( i / (float)(lobes - 1) ) * 0.70f;
			float drift = slot.Age * 0.85f + i * 1.73f;
			float height = (1f - r / radius) * (18f + 32f * LightningRandom( i * 19 + 67 ));
			centers[i] = slot.Origin + new Vector3(
				MathF.Cos( angle ) * r + MathF.Sin( drift ) * 6f,
				MathF.Sin( angle ) * r + MathF.Cos( drift * 0.8f ) * 6f,
				7f + height + MathF.Sin( drift * 0.7f ) * 3f );
			widths[i] = Blend( MathF.Max( 12f, mist.SizeMin ), MathF.Max( 18f, mist.SizeMax ),
				LightningRandom( i * 73 + 23 ) ) * 1.85f;
			float depth = Vector3.Dot( centers[i] - camera, forward );
			int index = i;
			while ( index > 0 && Vector3.Dot( centers[order[index - 1]] - camera, forward ) < depth )
			{
				order[index] = order[index - 1];
				index--;
			}
			order[index] = i;
		}
		float density = Math.Clamp( mist.EmissionRate, 0.01f, 0.65f ) * slot.Opacity;
		foreach ( int i in order )
		{
			float frame = (i * 3 + slot.Age * 0.65f) % 4f;
			AppendElementMist( centers[i], widths[i], widths[i] * 0.87f, density,
				0.82f + flicker + 0.18f * LightningRandom( i * 53 ), frame, camera, forward );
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
			float flicker = 0.48f + 0.52f * LightningRandom( tick / 3 + i * 67 );
			AppendLightningArc( start, end, MathF.Max( 0.72f, layer.SizeMin ), opacity * flicker,
				4.2f, tick + i * 67, camera, forward, ref count, branches: i % 3 == 0 ? 1 : 0 );
		}
	}

	private void DrawLightningStrike( in ElementalSlot slot, SpellVfxLayerDef main, SpellVfxLayerDef detail,
		bool heavy, int tick, Vector3 camera, Vector3 forward, ref int count )
	{
		float age = slot.PhaseAge;
		float fade = Math.Clamp( 1f - (age - 0.03f) / (heavy ? 0.28f : 0.15f), 0f, 1f ) * slot.Opacity;
		if ( age >= (heavy ? 0.31f : 0.27f) || (main is null && detail is null) ) return;

		Vector3 contact = slot.To;
		Vector3 direction = heavy ? -slot.Direction : (-slot.Direction * 0.55f + Vector3.Up).Normal;
		Vector3 start = contact + direction * (heavy ? 56f : 26f);
		int seed = slot.Index * 17 + tick;
		AppendLightningArc( start, contact, MathF.Max( 1.25f, main?.SizeMin ?? 0f ), fade, 10f, seed,
			camera, forward, ref count, branches: detail is null ? 0 : heavy ? 2 : 1, filament: main is not null );
		float flash = Math.Clamp( 1f - age / 0.08f, 0f, 1f );
		if ( main is not null )
		{
			AppendElementBillboard( contact, (heavy ? 16f : 10f) * (0.82f + flash * 0.18f),
				flash * slot.Opacity, 1f, camera, forward, ref count );
		}
		if ( detail is null || slot.Tier != SpellVfxDistanceTier.NearFull ) return;

		int sprites = heavy ? 5 : 3;
		for ( int i = 0; i < sprites; i++ )
		{
			int spriteSeed = slot.Index * 83 + i * 29;
			float life = Blend( 0.13f, 0.27f, LightningRandom( spriteSeed + 3 ) );
			float progress = age / life;
			if ( progress >= 1f ) continue;
			Vector3 radial = LightningRadial( i, sprites, 13 + slot.Index * 41 );
			Vector3 location = contact + radial * ((heavy ? 15f : 7f) * Blend( 0.28f, 1f, progress ));
			float size = (heavy ? 33f : 21f) * Blend( 0.7f, 1.25f, LightningRandom( spriteSeed + 7 ) );
			float flicker = Blend( 0.62f, 1f, LightningRandom( spriteSeed + tick * 79 ) );
			float frame = 8f + ((int)(progress * 8f) + i) % 4;
			AppendElementOctagon( _elementEnergyVertices, ref count, location, size, size,
				MathF.Sin( MathF.PI * Math.Clamp( progress + 0.12f, 0f, 1f ) ) * slot.Opacity * flicker * 0.8f,
				0.80f, frame, camera, forward, rotation: MathF.Tau * LightningRandom( spriteSeed + 8 ) );
		}
	}

	private void AppendLightningArc( Vector3 start, Vector3 end, float width, float opacity, float deviation, int seed,
		Vector3 camera, Vector3 forward, ref int count, int branches = 0, bool filament = true, bool ground = false, float pulse = -1f )
	{
		Vector3 span = end - start;
		float length = span.Length;
		if ( length < 0.2f || opacity <= 0f || (!filament && branches == 0) ) return;
		LightningBasis( span / length, out Vector3 side, out Vector3 up );
		int sections = Math.Clamp( (int)MathF.Ceiling( length / 4f ), 5, 17 );
		Span<Vector3> stroke = stackalloc Vector3[18];
		stroke = stroke[..(sections + 1)];
		float amplitude = MathF.Min( deviation, length * 0.13f );
		BuildLightningPath( stroke, start, span, side, up * (ground ? 0.30f : 1f), amplitude, seed );
		if ( filament ) DrawLightningPath( stroke, width, opacity, pulse, camera, forward, ref count );

		Span<Vector3> fork = stackalloc Vector3[5];
		for ( int i = 0; i < branches; i++ )
		{
			int anchor = Math.Clamp( (int)(sections * (0.25f + i * 0.18f)), 1, sections - 1 );
			float sign = i % 2 == 0 ? 1f : -1f;
			float spread = MathF.Min( length * (0.19f - i * 0.025f), 35f );
			Vector3 outward = side * sign + up * (ground ? 0.16f : 0.66f - i * 0.53f);
			Vector3 tip = start + span * (0.60f + i * 0.16f) + outward * spread;
			Vector3 branchSpan = tip - stroke[anchor];
			if ( branchSpan.LengthSquared < 0.1f ) continue;
			LightningBasis( branchSpan.Normal, out Vector3 branchSide, out Vector3 branchUp );
			BuildLightningPath( fork, stroke[anchor], branchSpan, branchSide, branchUp * (ground ? 0.2f : 0.75f),
				MathF.Min( amplitude * 0.55f, branchSpan.Length * 0.15f ), seed + i * 131 + 19 );
			DrawLightningPath( fork, width * (0.63f - i * 0.08f), opacity * (0.76f - i * 0.08f), -1f,
				camera, forward, ref count );
		}
	}

	private static void BuildLightningPath( Span<Vector3> path, Vector3 start, Vector3 span,
		Vector3 side, Vector3 up, float amplitude, int seed )
	{
		path[0] = start;
		path[^1] = start + span;
		for ( int i = 1; i < path.Length - 1; i++ )
		{
			float t = (i + (LightningRandom( seed * 13 + i * 37 ) - 0.5f) * 0.62f) / (path.Length - 1);
			float index = t * Math.Min( 9f, path.Length - 1f );
			float lateral = MathF.Sin( index * 7.3f + seed * 1.7f ) + 0.24f * MathF.Sin( i * 11.7f + seed );
			float vertical = MathF.Cos( index * 3f + seed * 2.2f ) + 0.18f * MathF.Cos( i * 9.5f + seed );
			path[i] = start + span * t + (side * lateral + up * vertical) * (amplitude * MathF.Sin( t * MathF.PI ));
		}
	}

	private void DrawLightningPath( ReadOnlySpan<Vector3> path, float width, float opacity, float pulse,
		Vector3 camera, Vector3 forward, ref int count )
	{
		Vector3 previousSide = Vector3.Zero;
		float previousHeat = 0f;
		float previousAlpha = 0f;
		int sections = path.Length - 1;
		for ( int i = 0; i <= sections; i++ )
		{
			float t = i / (float)sections;
			Vector3 point = path[i];
			Vector3 tangent = (path[Math.Min( i + 1, sections )] - path[Math.Max( i - 1, 0 )]).Normal;
			Vector3 side = Vector3.Cross( (camera - point).Normal, tangent ).Normal;
			if ( side.LengthSquared < 0.01f ) LightningBasis( tangent, out side, out _ );
			if ( Vector3.Dot( side, previousSide ) < 0f ) side = -side;
			float taper = Blend( 0.18f, 1f, MathF.Sin( t * MathF.PI ) );
			float surge = pulse < 0f ? 0f : MathF.Pow( MathF.Max( 0f, MathF.Cos( (t * 3f - pulse) * MathF.Tau ) ), 5f );
			side *= 0.5f * width * taper * (1f + surge * 0.55f);
			float heat = Blend( 0.58f, 0.98f, taper );
			float alpha = Math.Clamp( opacity * (0.77f + surge * 0.36f), 0f, 1f );
			if ( i > 0 )
			{
				Vector3 previous = path[i - 1];
				AppendElementMembraneTo( _elementEnergyVertices, ref count, previous - previousSide * 3.2f, previous + previousSide * 3.2f,
					point - side * 3.2f, point + side * 3.2f, previousAlpha * 0.33f, 0.05f, 0.5f, 0.5f, camera, forward, alpha * 0.33f );
				AppendElementMembraneTo( _elementEnergyVertices, ref count, previous - previousSide, previous + previousSide,
					point - side, point + side, previousAlpha, previousHeat, 0.5f, 0.5f, camera, forward, alpha, heat );
			}
			previousSide = side;
			previousHeat = heat;
			previousAlpha = alpha;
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
