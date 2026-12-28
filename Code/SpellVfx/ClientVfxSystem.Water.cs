using System;
using Sandbox;

namespace SpellVfx;

public sealed partial class ClientVfxSystem
{
	private void DrawWater( in ElementalSlot slot, Vector3 camera, Vector3 forward )
	{
		SpellVfxPhase phase = slot.Phase;
		SpellVfxLayerDef main = ElementLayer( in slot, SpellVfxLayerKind.ElementMain, phase );
		SpellVfxLayerDef detail = ElementLayer( in slot, SpellVfxLayerKind.ElementDetail, phase );
		if ( phase == SpellVfxPhase.Dash && slot.Tier < SpellVfxDistanceTier.FarSilhouette )
		{
			SpellVfxLayerDef splash = ElementLayer( in slot, SpellVfxLayerKind.ElementSplash, phase );
			if ( splash is not null ) DrawWaterDashSplashes( in slot, splash, camera, forward );
		}
		float opacity = slot.Opacity;
		if ( opacity <= 0f ) return;

		if ( slot.Tier == SpellVfxDistanceTier.FarSilhouette )
		{
			if ( main is null ) return;
			if ( phase == SpellVfxPhase.Tether && slot.Length > 2f )
				AppendWaterBand( slot.From, slot.To, MathF.Max( 1f, main.SizeMin * 0.6f ), opacity * 0.5f, camera, forward );
			else if ( phase == SpellVfxPhase.Flight )
				AppendWaterBand( slot.To - slot.Direction * 20f, slot.To, MathF.Max( 1f, main.SizeMin * 0.5f ), opacity * 0.6f, camera, forward );
			else if ( phase is SpellVfxPhase.Contact or SpellVfxPhase.Explosion )
				AppendElementBillboard( slot.To, 8f, opacity * Math.Clamp( 1f - slot.PhaseAge * 5f, 0f, 1f ),
					0.7f, camera, forward, ref _waterDetailCount, 2f );
			else if ( phase == SpellVfxPhase.Zone )
				DrawWaterRipple( slot.Origin + Vector3.Up * 2f, MathF.Max( 20f, slot.Spell.ZoneRadiusUnits ) * 0.70f,
					1.8f, opacity * 0.55f, slot.Age * 0.8f, 18, WaterSurfaceTexture.Film, camera, forward );
			return;
		}

		switch ( phase )
		{
			case SpellVfxPhase.Flight:
			{
				Vector3 head = slot.To;
				float traveled = (head - slot.Origin).Length;
				float length = MathF.Min( traveled, 43f );
				DrawWaterJet( head - slot.Direction * length, head, length, slot.Age, opacity, main, detail, camera, forward );
				break;
			}
			case SpellVfxPhase.Explosion:
			case SpellVfxPhase.Contact:
			{
				DrawWaterImpactSplash( in slot, main, detail, camera, forward );
				break;
			}
			case SpellVfxPhase.Zone:
			{
				float radius = Math.Clamp( slot.Spell.ZoneRadiusUnits, 20f, 180f );
				DrawWaterPuddleRipples( in slot, radius, main, detail, camera, forward );
				break;
			}
			case SpellVfxPhase.Aura:
			{
				float radius = slot.Direction == Vector3.Up ? 11.5f : 3.2f;
				if ( main is not null )
					DrawWaterAuraCurrents( in slot, radius, camera, forward );
				if ( detail is not null )
					DrawWaterAuraGlints( slot.From, slot.To, radius, slot.Age, opacity, camera, forward );
				break;
			}
			case SpellVfxPhase.Dash:
			case SpellVfxPhase.Trail:
			{
				if ( phase == SpellVfxPhase.Trail )
				{
					if ( detail is not null ) DrawWaterSlashSplashes( in slot, detail, camera, forward );
					break;
				}
				int stride = slot.Tier == SpellVfxDistanceTier.NearFull ? 1 : 2;
				for ( int i = stride; i < slot.PathCount; i += stride )
				{
					ElementalPathSample a = ElementPathPoint( in slot, i - stride );
					ElementalPathSample b = ElementPathPoint( in slot, i );
					float duration = main is not null && main.TrailLifetimeSeconds > 0f
						? main.TrailLifetimeSeconds : 0.34f;
					float fade = Math.Clamp( 1f - (slot.Age - b.Time) / duration, 0f, 1f ) * opacity;
					if ( fade <= 0f ) continue;
					float flowAge = slot.Age * 0.4f;
					float uvA = WaterFlowUv( a.Time * 160f, flowAge );
					float uvB = WaterFlowUv( b.Time * 160f, flowAge );
					float tailA = Math.Clamp( (i - stride) / 5f, 0f, 1f );
					float tailB = Math.Clamp( i / 5f, 0f, 1f );
					if ( main is not null )
					{
						var (leftA, rightA) = WaterWakeSection( a, slot.Age, tailA );
						var (leftB, rightB) = WaterWakeSection( b, slot.Age, tailB );
						AppendWaterSheet( leftA, rightA, leftB, rightB,
							fade * tailA * 0.60f, camera, forward, uvA, uvB, endAlpha: fade * tailB * 0.60f );
					}
					if ( detail is not null )
						AppendWaterBand( a.Position + Vector3.Up * 7f, b.Position + Vector3.Up * 7f,
							MathF.Max( 2f, detail.SizeMin ), fade * tailA * 0.54f, camera, forward, WaterSurfaceTexture.Foam, uvA, uvB );
				}
				float auraFade = Math.Clamp( 1f - (slot.Age - slot.Spell.DashDurationSeconds) / 0.24f, 0f, 1f );
				AppendWaterAura( slot.To - Vector3.Up * 28f, slot.To + Vector3.Up * 24f, 11.5f,
					slot.Age, main, detail, opacity * auraFade, camera, forward );
				break;
			}
			case SpellVfxPhase.Tether:
			{
				if ( slot.Length < 2f ) break;
				int segments = Math.Clamp( (int)MathF.Ceiling( slot.Length / 14f ), 6, 24 );
				if ( slot.Tier == SpellVfxDistanceTier.MidReduced ) segments = Math.Max( 4, segments / 2 );
				Vector3 previous = SampleWaterTetherSurface( in slot, 0f );
				Vector3 previousSide = WaterTetherSide( in slot, previous, 0f, main?.SizeMax ?? 1f, camera );
				for ( int i = 1; i <= segments; i++ )
				{
					float t = i / (float)segments;
					float uvA = WaterFlowUv( slot.Length * ((i - 1f) / segments), slot.Age * 0.30f );
					float uvB = WaterFlowUv( slot.Length * t, slot.Age * 0.30f );
					Vector3 current = SampleWaterTetherSurface( in slot, t );
					Vector3 side = WaterTetherSide( in slot, current, t, main?.SizeMax ?? 1f, camera );
					if ( main is not null )
						AppendWaterSheet( previous - previousSide, previous + previousSide, current - side, current + side,
							opacity * 0.80f, camera, forward, uvA, uvB );
					if ( detail is not null )
					{
						Vector3 a = previous + Vector3.Up * 1.45f;
						Vector3 b = current + Vector3.Up * 1.45f;
						float gleam = 0.72f + 0.18f * MathF.Sin( t * 9f - slot.Age * 2f );
						AppendWaterBand( a, b, MathF.Max( 1.7f, detail.SizeMin ), opacity * gleam * 0.80f,
							camera, forward, WaterSurfaceTexture.Foam, uvA, uvB );
					}
					previous = current;
					previousSide = side;
				}
				break;
			}
		}
	}

	private static (Vector3, Vector3) WaterWakeSection( ElementalPathSample sample, float age, float fade )
	{
		float phase = sample.Time * 23f - age * 3f;
		Vector3 center = sample.Position + Vector3.Up * (MathF.Sin( phase ) * 0.8f);
		Vector3 section = (Vector3.Up + Vector3.Right * (0.12f * MathF.Cos( phase ))) * Blend( 1.8f, 10f, fade );
		return (center - section, center + section);
	}

	private void DrawWaterJet( Vector3 start, Vector3 end, float length, float age, float opacity,
		SpellVfxLayerDef main, SpellVfxLayerDef detail, Vector3 camera, Vector3 forward )
	{
		if ( length < 1f || (main is null && detail is null) ) return;
		Vector3 axis = (end - start) / length;
		WaterBasis( axis, out Vector3 side, out Vector3 up );
		const int sections = 10;
		for ( int sheet = 0; sheet < 2; sheet++ )
		{
			Vector3 previous = start;
			Vector3 previousWidth = Vector3.Zero;
			float uvA = WaterFlowUv( 0f, age );
			float alpha = 0f;
			for ( int i = 1; i <= sections; i++ )
			{
				float t = i / (float)sections;
				float twist = sheet * 1.57f + t * 1.15f - age * 5.2f;
				Vector3 cross = side * MathF.Cos( twist ) + up * MathF.Sin( twist );
				float envelope = MathF.Sin( t * MathF.PI );
				Vector3 center = start + axis * (length * t) + cross * (1.7f * envelope);
				Vector3 width = cross * MathF.Max( 8f, main?.SizeMax ?? 8f ) * (0.18f * t + 0.53f * envelope);
				float uvB = WaterFlowUv( length * t, age );
				float nextAlpha = opacity * 0.64f * MathF.Min( t * 4f, 1f );
				if ( main is not null )
					AppendWaterSheet( previous - previousWidth, previous + previousWidth, center - width, center + width,
						alpha, camera, forward, uvA, uvB, endAlpha: nextAlpha );
				if ( detail is not null && t > 0.25f )
					AppendWaterBand( previous + previousWidth * 0.76f, center + width * 0.76f,
						2.6f, nextAlpha * (0.64f + 0.24f * envelope), camera, forward, WaterSurfaceTexture.Foam, uvA, uvB );
				previous = center;
				previousWidth = width;
				uvA = uvB;
				alpha = nextAlpha;
			}
		}
	}

	private void DrawWaterAuraGlints( Vector3 start, Vector3 end, float radius, float age,
		float opacity, Vector3 camera, Vector3 forward )
	{
		Vector3 axis = end - start;
		float length = axis.Length;
		if ( length < 1f || opacity <= 0f ) return;
		axis /= length;
		WaterBasis( axis, out Vector3 side, out Vector3 up );
		int count = radius > 5f ? 5 : 3;
		for ( int i = 0; i < count; i++ )
		{
			float cycle = (age * 0.43f + i * 0.29f) % 1f;
			float alpha = MathF.Sin( cycle * MathF.PI ) * opacity * 0.54f;
			float height = Blend( 0.34f, 0.73f, cycle );
			float angle = i * 2.399963f + 0.12f * MathF.Sin( age * 0.7f + i );
			Vector3 center = start + axis * (length * height);
			Vector3 previous = center + (side * MathF.Cos( angle ) + up * MathF.Sin( angle )) * (radius * 1.21f);
			for ( int section = 1; section <= 4; section++ )
			{
				float t = section * 0.25f;
				float turn = angle + t * (radius > 5f ? 0.70f : 0.30f);
				Vector3 radial = side * MathF.Cos( turn ) + up * MathF.Sin( turn );
				Vector3 next = center + radial * (radius * (1.21f + 0.045f * MathF.Sin( t * MathF.PI )))
					+ axis * (length * t * (radius > 5f ? 0.06f : 0.16f));
				AppendWaterBand( previous, next, radius * 0.30f, alpha, camera, forward,
					WaterSurfaceTexture.Foam, (section - 1) * 0.20f + 0.1f, section * 0.20f + 0.1f );
				previous = next;
			}
		}
	}

	private void DrawWaterAuraCurrents( in ElementalSlot slot, float radius, Vector3 camera, Vector3 forward )
	{
		Vector3 span = slot.To - slot.From;
		if ( span.LengthSquared < 1f ) return;
		Vector3 axis = span.Normal;
		WaterBasis( axis, out Vector3 side, out Vector3 up );
		bool character = radius > 5f;
		int currents = slot.Tier == SpellVfxDistanceTier.NearFull ? 3 : 2;
		for ( int i = 0; i < currents; i++ )
		{
			float age = (slot.Age * (0.36f + 0.08f * i) + i * 0.33f) % 1f;
			float alpha = MathF.Sin( age * MathF.PI ) * slot.Opacity * 0.45f;
			float phase = i * 2.399963f + slot.Age * 0.20f;
			Vector3 center = slot.From + span * Blend( 0.30f, 0.76f, age );
			float extent = radius * (character ? 1.24f : 1.12f);
			Vector3 previous = center + (side * MathF.Cos( phase ) + up * MathF.Sin( phase )) * extent;
			float previousStrength = 0f;
			const int sections = 8;
			Vector3 width = axis * (character ? 2.7f : 1.7f);
			for ( int section = 1; section <= sections; section++ )
			{
				float t = section / (float)sections;
				float angle = phase + t * (character ? 2.2f : 1.45f);
				Vector3 radial = side * MathF.Cos( angle ) + up * MathF.Sin( angle );
				Vector3 point = center + radial * extent + span * ((character ? 0.12f : 0.23f) * t
					+ 0.036f * MathF.Sin( t * MathF.PI ));
				float strength = alpha * MathF.Sin( t * MathF.PI );
				AppendWaterSheet( previous - width, previous + width, point - width, point + width,
					previousStrength, camera, forward, (section - 1f) / sections, t, endAlpha: strength );
				previous = point;
				previousStrength = strength;
			}
		}
	}

	private void AppendWaterAura( Vector3 start, Vector3 end, float radius, float age,
		SpellVfxLayerDef main, SpellVfxLayerDef detail, float opacity, Vector3 camera, Vector3 forward )
	{
		Vector3 axis = end - start;
		float length = axis.Length;
		if ( length < 0.1f || opacity <= 0f || (main is null && detail is null) ) return;
		WaterBasis( axis / length, out Vector3 side, out Vector3 up );
		const int sections = 12;
		bool character = radius > 5f;
		int sheets = character ? 5 : 3;
		for ( int sheet = 0; sheet < sheets; sheet++ )
		{
			float angle = sheet * 2.399963f;
			float top = character ? 0.78f + 0.13f * MathF.Sin( 1.64f * sheet + 0.7f ) : 0.82f + sheet * 0.076f;
			float bottom = character ? MathF.Max( 0.05f, top - 0.48f - 0.12f * MathF.Cos( sheet * 2.1f ) ) : 0.06f + (sheet % 2) * 0.17f;
			Vector3 sheetStart = start + axis * top;
			Vector3 sheetSpan = axis * (bottom - top);
			var (a, b) = WaterAuraSection( sheetStart, sheetSpan, side, up, radius, angle, age, 0f );
			float filmLength = length * (top - bottom);
			float uvA = WaterFlowUv( sheet * 17f, age * 0.26f );
			for ( int i = 1; i <= sections; i++ )
			{
				float t = i / (float)sections;
				var (c, d) = WaterAuraSection( sheetStart, sheetSpan, side, up, radius, angle, age, t );
				float uvB = WaterFlowUv( t * filmLength + sheet * 17f, age * 0.26f );
				float previousT = (i - 1f) / sections;
				float fade = opacity * 0.86f * MathF.Sin( previousT * MathF.PI );
				float nextFade = opacity * 0.86f * MathF.Sin( t * MathF.PI );
				if ( main is not null )
					AppendWaterSheet( a, b, c, d, fade, camera, forward, uvA, uvB, endAlpha: nextFade );
				float glint = MathF.Max( 0f, MathF.Sin( t * 9f - age * 1.65f + angle ) );
				if ( detail is not null && nextFade > 0f )
					AppendWaterBand( b, d, MathF.Max( 1.7f, radius * 0.32f ), nextFade * (0.18f + glint * 0.82f),
						camera, forward, WaterSurfaceTexture.Foam, uvA, uvB );
				a = c;
				b = d;
				uvA = uvB;
			}
		}
	}

	private static (Vector3, Vector3) WaterAuraSection( Vector3 start, Vector3 axis, Vector3 side, Vector3 up,
		float radius, float angle, float age, float t )
	{
		float swell = MathF.Sin( MathF.PI * t );
		float radiusAtHeight = radius * (0.75f + 0.31f * swell
			+ 0.037f * MathF.Sin( t * 13f - age * 1.25f + angle ));
		angle += 0.23f * MathF.Sin( t * 4.5f + angle ) + 0.03f * MathF.Sin( age * 1.2f + t * 5f );
		float width = 0.055f + (0.63f + 0.13f * MathF.Sin( t * 10f + angle )) * swell;
		Vector3 center = start + axis * t;
		return (center + (side * MathF.Cos( angle - width ) + up * MathF.Sin( angle - width )) * radiusAtHeight,
			center + (side * MathF.Cos( angle + width ) + up * MathF.Sin( angle + width )) * radiusAtHeight);
	}

	private void DrawWaterPuddleRipples( in ElementalSlot slot, float radius, SpellVfxLayerDef main, SpellVfxLayerDef detail,
		Vector3 camera, Vector3 forward )
	{
		int ripples = slot.Tier == SpellVfxDistanceTier.NearFull ? 4 : 2;
		for ( int i = 0; i < ripples; i++ )
		{
			float cycle = slot.Age * (0.88f + i * 0.044f) + i * 0.25f;
			float age = cycle % 1f;
			float angle = i * 2.399963f + MathF.Floor( cycle ) * 1.11f;
			Vector3 radial = new( MathF.Cos( angle ), MathF.Sin( angle ), 0f );
			Vector3 source = slot.Origin + radial * radius * (0.25f + 0.12f * MathF.Sin( i * 1.88f )) + Vector3.Up * 1.75f;
			float extent = radius * Blend( 0.035f, 0.60f - i * 0.032f, age );
			float fade = MathF.Sin( age * MathF.PI ) * slot.Opacity;
			if ( main is not null )
				DrawWaterRipple( source, extent, Blend( 3.5f, 1.15f, age ), fade * 0.37f, angle,
					24, WaterSurfaceTexture.Film, camera, forward );
			if ( detail is not null )
				DrawWaterRipple( source + Vector3.Up * 0.2f, extent, Blend( 2.6f, 1.2f, age ),
					fade * 0.64f, angle, 24, WaterSurfaceTexture.Foam, camera, forward );
		}
	}

	private void DrawWaterRipple( Vector3 center, float radius, float width, float alpha, float phase, int segments,
		WaterSurfaceTexture texture, Vector3 camera, Vector3 forward )
	{
		Vector3 previous = Vector3.Forward;
		float previousRadius = radius * (1f + 0.031f * MathF.Sin( phase ));
		float previousUv = 0.5f;
		for ( int i = 1; i <= segments; i++ )
		{
			float angle = i * MathF.Tau / segments;
			Vector3 radial = new( MathF.Cos( angle ), MathF.Sin( angle ), 0f );
			float distance = radius * (1f + 0.065f * MathF.Sin( angle * 3f + phase ) + 0.034f * MathF.Sin( angle * 5f - phase ));
			float uv = 0.5f + 0.37f * MathF.Sin( angle * 3f );
			float crest = texture == WaterSurfaceTexture.Foam ? MathF.Max( 0f, MathF.Cos( angle * 3f + phase ) + 0.24f ) : 1f;
			AppendWaterSheet( center + previous * (previousRadius - width), center + previous * (previousRadius + width),
				center + radial * (distance - width), center + radial * (distance + width),
				alpha * crest, camera, forward, previousUv, uv, texture );
			previous = radial;
			previousRadius = distance;
			previousUv = uv;
		}
	}

	private static Vector3 SampleWaterTether( in ElementalSlot slot, float t )
	{
		Vector3 span = slot.To - slot.From;
		Vector3 side = Vector3.Cross( span.Normal, Vector3.Up ).Normal;
		if ( side.LengthSquared < 0.01f ) side = Vector3.Right;
		float envelope = MathF.Sin( MathF.PI * t );
		float ripple = MathF.Sin( t * 11f - slot.Age * 3.1f ) * MathF.Min( slot.Length * 0.012f, 2.8f );
		return slot.From + span * t
			+ (Vector3.Down * MathF.Min( slot.Length * 0.045f, 10f ) + side * ripple) * envelope;
	}

	private static Vector3 SampleWaterTetherSurface( in ElementalSlot slot, float t )
	{
		Vector3 straight = slot.From + (slot.To - slot.From) * t;
		Vector3 displaced = SampleWaterTether( in slot, t ) - straight;
		return straight + new Vector3( displaced.x * 0.28f, displaced.y * 0.28f, displaced.z );
	}

	private static Vector3 WaterTetherSide( in ElementalSlot slot, Vector3 center, float t, float width, Vector3 camera )
	{
		Vector3 a = SampleWaterTetherSurface( in slot, MathF.Max( 0f, t - 0.02f ) );
		Vector3 b = SampleWaterTetherSurface( in slot, MathF.Min( 1f, t + 0.02f ) );
		Vector3 side = Vector3.Cross( (camera - center).Normal, (b - a).Normal ).Normal;
		if ( side.LengthSquared < 0.01f ) side = Vector3.Up;
		float pulse = 0.94f + 0.04f * MathF.Sin( t * 10f - slot.Age * 1.8f );
		return side * (0.5f * MathF.Max( 1f, width ) * pulse);
	}

	private static void WaterBasis( Vector3 axis, out Vector3 side, out Vector3 up )
	{
		side = Vector3.Cross( axis, Vector3.Up ).Normal;
		if ( side.LengthSquared < 0.01f ) side = Vector3.Cross( axis, Vector3.Forward ).Normal;
		if ( side.LengthSquared < 0.01f ) side = Vector3.Right;
		up = Vector3.Cross( side, axis ).Normal;
	}

	private void EmitWater( ref ElementalSlot slot, float dt )
	{
		SpellVfxLayerDef layer = ElementLayer( in slot, SpellVfxLayerKind.ElementParticles, slot.Phase );
		if ( layer is null || dt <= 0f || slot.Tier >= SpellVfxDistanceTier.FarSilhouette ) return;
		bool burst = slot.Phase is SpellVfxPhase.Explosion or SpellVfxPhase.Contact;
		if ( !burst && layer.EmissionDuration > 0f && slot.PhaseAge > layer.EmissionDuration ) return;

		int count;
		if ( burst )
		{
			if ( slot.BurstEmitted ) return;
			slot.BurstEmitted = true;
			count = Math.Clamp( layer.BurstCount, 0, 100 );
			if ( slot.Tier == SpellVfxDistanceTier.MidReduced ) count = (count + 1) / 2;
		}
		else
		{
			float density = _scalability.GlobalParticleDensity * (slot.Tier == SpellVfxDistanceTier.MidReduced ? 0.4f : 1f);
			bool byDistance = slot.Phase is SpellVfxPhase.Flight or SpellVfxPhase.Dash or SpellVfxPhase.Trail;
			if ( byDistance && layer.DistancePerParticleCm > 0f )
			{
				float distance = (slot.To - slot.PreviousTo).Length;
				float spacing = MathF.Max( 1.5f, layer.DistancePerParticleCm * InchesPerCm );
				slot.EmissionCredit += distance * density / spacing;
			}
			else
			{
				float lengthFactor = slot.Phase == SpellVfxPhase.Tether ? Math.Clamp( slot.Length / 140f, 0.10f, 1.45f ) : 1f;
				slot.EmissionCredit += MathF.Max( 0f, layer.EmissionRate ) * density * lengthFactor * dt;
			}
			count = Math.Min( 64, (int)slot.EmissionCredit );
			slot.EmissionCredit -= MathF.Floor( slot.EmissionCredit );
		}

		for ( int i = 0; i < count; i++ )
		{
			float along = SampleRange( 0f, 1f );
			float fraction = (i + along) / Math.Max( 1, count );
			Vector3 position = slot.To;
			Vector3 releaseNormal = Vector3.Zero;
			switch ( slot.Phase )
			{
				case SpellVfxPhase.Zone:
				{
					float radius = Math.Clamp( slot.Spell.ZoneRadiusUnits, 20f, 180f );
					float angle = SampleRange( 0f, MathF.Tau );
					float distance = radius * MathF.Sqrt( along ) * 0.85f;
					position = slot.Origin + new Vector3( MathF.Cos( angle ) * distance, MathF.Sin( angle ) * distance, 2f );
					break;
				}
				case SpellVfxPhase.Aura:
				case SpellVfxPhase.Tether:
				{
					Vector3 source = slot.PreviousFrom + (slot.From - slot.PreviousFrom) * fraction;
					Vector3 target = slot.PreviousTo + (slot.To - slot.PreviousTo) * fraction;
					position = source + (target - source) * along;
					if ( slot.Phase == SpellVfxPhase.Tether )
					{
						position += SampleWaterTether( in slot, along ) - (slot.From + (slot.To - slot.From) * along);
						WaterBasis( (target - source).Normal, out Vector3 tetherSide, out Vector3 tetherUp );
						float angle = SampleRange( 0f, MathF.Tau );
						releaseNormal = tetherSide * MathF.Cos( angle ) + tetherUp * MathF.Sin( angle );
						position += releaseNormal * 2f;
					}
					else
					{
						WaterBasis( (target - source).Normal, out Vector3 auraSide, out Vector3 auraUp );
						float angle = SampleRange( 0f, MathF.Tau );
						releaseNormal = auraSide * MathF.Cos( angle ) + auraUp * MathF.Sin( angle );
						position += releaseNormal * (slot.Direction == Vector3.Up ? 11.5f : 3.2f);
					}
					break;
				}
				case SpellVfxPhase.Flight:
				case SpellVfxPhase.Dash:
				case SpellVfxPhase.Trail:
					position = slot.PreviousTo + (slot.To - slot.PreviousTo) * fraction;
					break;
			}

			Vector3 direction = new( SampleRange( -1f, 1f ), SampleRange( -1f, 1f ), SampleRange( 0.15f, 1f ) );
			if ( direction.LengthSquared < 0.001f ) direction = Vector3.Up;
			direction = direction.Normal;
			if ( releaseNormal.LengthSquared > 0.5f )
				direction = (releaseNormal * 0.85f + direction * 0.45f).Normal;
			float spread = MathF.Max( 0f, SampleRange( layer.SpawnRadiusMin, layer.SpawnRadiusMax ) );
			position += direction * spread;
			float speed = MathF.Max( 0f, SampleRange( layer.SpeedMin, layer.SpeedMax ) );
			Vector3 velocity = direction * speed;
			if ( slot.Phase is SpellVfxPhase.Dash or SpellVfxPhase.Trail )
			{
				Vector3 movement = slot.To - slot.PreviousTo;
				if ( movement.LengthSquared > 0.01f )
					velocity -= movement.Normal * MathF.Min( movement.Length / dt * 0.09f, 60f );
			}
			float life = Math.Clamp( SampleRange( layer.LifetimeMin, layer.LifetimeMax ), 0.03f, 1.3f );
			float size = MathF.Max( 0.05f, SampleRange( layer.SizeMin, layer.SizeMax ) );
			float drag = MathF.Max( 0f, SampleRange( layer.DragMin, layer.DragMax ) );
			EmitElementParticle( SpellElementId.Water, position, velocity, life, size, drag,
				layer.BuoyancyUp - MathF.Max( 25f, layer.GravityDown ), 0.85f, false );
		}
	}
}
