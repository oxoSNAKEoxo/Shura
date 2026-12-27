using System;
using Sandbox;

namespace SpellVfx;

public sealed partial class ClientVfxSystem
{
	private void DrawWater( in ElementalSlot slot, Vector3 camera, Vector3 forward, ref int count )
	{
		SpellVfxPhase phase = slot.Phase;
		SpellVfxLayerDef main = ElementLayer( in slot, SpellVfxLayerKind.ElementMain, phase );
		SpellVfxLayerDef detail = ElementLayer( in slot, SpellVfxLayerKind.ElementDetail, phase );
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
				AppendElementBillboard( slot.To, 8f, opacity * Math.Clamp( 1f - slot.PhaseAge * 5f, 0f, 1f ), 0.7f, camera, forward, ref count );
			else if ( phase == SpellVfxPhase.Zone )
				AppendWaterPuddle( slot.Origin, MathF.Max( 20f, slot.Spell.ZoneRadiusUnits ) * 0.65f, slot.Age, opacity * 0.32f, camera, forward );
			return;
		}

		switch ( phase )
		{
			case SpellVfxPhase.Flight:
			{
				Vector3 head = slot.To;
				float traveled = (head - slot.Origin).Length;
				float length = MathF.Min( traveled, 43f );
				Vector3 tail = head - slot.Direction * length;
				if ( main is not null )
				{
					Vector3 cross = Vector3.Cross( (camera - head).Normal, slot.Direction ).Normal;
					if ( cross.LengthSquared < 0.01f ) cross = Vector3.Up;
					Vector3 lastCenter = tail;
					Vector3 lastSide = Vector3.Zero;
					for ( int i = 1; i <= 8; i++ )
					{
						float t = i / 8f;
						Vector3 center = tail + (head - tail) * t;
						Vector3 sideWidth = cross * MathF.Max( 2f, main.SizeMax ) * 0.5f * MathF.Sin( MathF.PI * t );
						AppendWaterSheet( lastCenter - lastSide, lastCenter + lastSide, center - sideWidth, center + sideWidth,
							opacity * 0.56f, camera, forward );
						lastCenter = center;
						lastSide = sideWidth;
					}
				}
				if ( detail is not null && length > 2f )
				{
					WaterBasis( slot.Direction, out Vector3 side, out Vector3 up );
					for ( int i = 0; i < 3; i++ )
					{
						float offset = i - 1f;
						Vector3 a = tail + side * (offset * 3f) + up * MathF.Sin( slot.Age * 8f + i ) * 1.4f;
						Vector3 b = head + side * (offset * 1.4f);
						AppendWaterBand( a, b, MathF.Max( 0.6f, detail.SizeMin ), opacity * 0.60f, camera, forward );
					}
				}
				break;
			}
			case SpellVfxPhase.Explosion:
			case SpellVfxPhase.Contact:
			{
				bool heavy = phase == SpellVfxPhase.Explosion;
				float duration = heavy ? 0.60f : 0.30f;
				float age = Math.Clamp( slot.PhaseAge / duration, 0f, 1f );
				float fade = (1f - age) * opacity;
				float radius = (heavy ? 48f : 18f) * (1f - MathF.Exp( -slot.PhaseAge * 16f ));
				int strands = heavy ? 12 : 7;
				if ( slot.Tier == SpellVfxDistanceTier.MidReduced ) strands /= 2;
				for ( int i = 0; i < strands && fade > 0f; i++ )
				{
					float angle = i * MathF.Tau / strands;
					Vector3 radial = new( MathF.Cos( angle ), MathF.Sin( angle ), 0f );
					Vector3 tangent = new( -radial.y, radial.x, 0f );
					float lift = radius * (0.29f + 0.16f * MathF.Sin( i * 2.4f )) * (1f - age * 0.65f);
					Vector3 previous = slot.To + radial * (radius * 0.17f);
					Vector3 baseWidth = tangent * MathF.Max( 0.7f, (main?.SizeMin ?? 1f) * 0.48f );
					Vector3 previousWidth = baseWidth;
					const int segments = 4;
					for ( int segment = 1; segment <= segments; segment++ )
					{
						float t = segment / (float)segments;
						Vector3 point = slot.To + radial * (radius * Blend( 0.17f, 1f, t ))
							+ Vector3.Up * (lift * (MathF.Sin( t * 2.4f ) + t * 0.18f ))
							+ tangent * (radius * 0.10f * t * t * MathF.Cos( i * 1.7f ));
						Vector3 width = baseWidth * (1f - t * 0.7f);
						if ( main is not null )
							AppendWaterSheet( previous - previousWidth, previous + previousWidth, point - width, point + width,
								fade * (0.68f - t * 0.19f), camera, forward );
						if ( detail is not null && segment >= 2 )
							AppendWaterBand( previous + previousWidth, point + width, MathF.Max( 0.4f, detail.SizeMin ),
								fade * (0.60f - t * 0.24f), camera, forward );
						previous = point;
						previousWidth = width;
					}
				}
				break;
			}
			case SpellVfxPhase.Zone:
			{
				float radius = Math.Clamp( slot.Spell.ZoneRadiusUnits, 20f, 180f );
				if ( main is not null ) AppendWaterPuddle( slot.Origin, radius, slot.Age, opacity, camera, forward );
				if ( detail is not null )
				{
					int rippleCount = slot.Tier == SpellVfxDistanceTier.NearFull ? 4 : 2;
					for ( int i = 0; i < rippleCount; i++ )
					{
						float age = (slot.Age * 0.52f + i * 0.25f) % 1f;
						float ringRadius = radius * Blend( 0.10f, 0.91f, age );
						float ringFade = MathF.Sin( age * MathF.PI ) * opacity * 0.70f;
						Vector3 center = slot.Origin + new Vector3(
							MathF.Cos( i * 2.4f ) * radius * 0.16f,
							MathF.Sin( i * 2.4f ) * radius * 0.16f, 2.7f + i * 0.12f );
						DrawWaterRing( center, ringRadius, MathF.Max( 0.45f, detail.SizeMin ),
							ringFade, slot.Tier == SpellVfxDistanceTier.NearFull ? 18 : 10, camera, forward );
					}
				}
				break;
			}
			case SpellVfxPhase.Aura:
			{
				float radius = slot.Direction == Vector3.Up ? 11.5f : 3.2f;
				AppendWaterAura( slot.From, slot.To, radius, slot.Age, main, detail, opacity, camera, forward );
				break;
			}
			case SpellVfxPhase.Dash:
			case SpellVfxPhase.Trail:
			{
				int stride = slot.Tier == SpellVfxDistanceTier.NearFull ? 1 : 2;
				for ( int i = stride; i < slot.PathCount; i += stride )
				{
					ElementalPathSample a = ElementPathPoint( in slot, i - stride );
					ElementalPathSample b = ElementPathPoint( in slot, i );
					float duration = main is not null && main.TrailLifetimeSeconds > 0f
						? main.TrailLifetimeSeconds : phase == SpellVfxPhase.Dash ? 0.34f : 0.22f;
					float fade = Math.Clamp( 1f - (slot.Age - b.Time) / duration, 0f, 1f ) * opacity;
					if ( fade <= 0f ) continue;
					if ( phase == SpellVfxPhase.Dash )
					{
						if ( main is not null )
						{
							Vector3 upper = Vector3.Up * 10f;
							AppendWaterSheet( a.Position - upper, a.Position + upper, b.Position - upper, b.Position + upper,
								fade * 0.26f, camera, forward );
						}
						if ( detail is not null )
							AppendWaterBand( a.Position, b.Position, MathF.Max( 0.5f, detail.SizeMin ), fade * 0.45f, camera, forward );
					}
					else
					{
						if ( main is not null )
							AppendWaterSheet( a.Position, a.Tip, b.Position, b.Tip, fade * 0.32f, camera, forward );
						if ( detail is not null )
							AppendWaterBand( a.Tip, b.Tip, MathF.Max( 0.5f, detail.SizeMin ), fade * 0.75f, camera, forward );
					}
				}
				if ( phase == SpellVfxPhase.Dash )
				{
					float fade = Math.Clamp( 1f - (slot.Age - slot.Spell.DashDurationSeconds) / 0.24f, 0f, 1f );
					AppendWaterAura( slot.To - Vector3.Up * 28f, slot.To + Vector3.Up * 24f, 11.5f,
						slot.Age, main, detail, opacity * fade, camera, forward );
				}
				break;
			}
			case SpellVfxPhase.Tether:
			{
				if ( slot.Length < 2f ) break;
				int segments = Math.Clamp( (int)MathF.Ceiling( slot.Length / 14f ), 6, 24 );
				if ( slot.Tier == SpellVfxDistanceTier.MidReduced ) segments = Math.Max( 4, segments / 2 );
				Vector3 previous = SampleWaterTether( in slot, 0f );
				Vector3 previousSide = WaterTetherSide( in slot, previous, 0f, main?.SizeMax ?? 1f, camera );
				for ( int i = 1; i <= segments; i++ )
				{
					float t = i / (float)segments;
					Vector3 current = SampleWaterTether( in slot, t );
					Vector3 side = WaterTetherSide( in slot, current, t, main?.SizeMax ?? 1f, camera );
					if ( main is not null )
						AppendWaterSheet( previous - previousSide, previous + previousSide, current - side, current + side,
							opacity * 0.73f, camera, forward );
					if ( detail is not null )
					{
						Vector3 a = previous + Vector3.Up * 1.4f;
						Vector3 b = current + Vector3.Up * 1.4f;
						float gleam = 0.50f + 0.50f * MathF.Sin( t * 30f - slot.Age * 11f );
						AppendElementStrip( a, b, MathF.Max( 0.5f, detail.SizeMin ), opacity * gleam * 0.58f, 0f,
							camera, forward, ref count );
					}
					previous = current;
					previousSide = side;
				}
				break;
			}
		}
	}

	private void AppendWaterAura( Vector3 start, Vector3 end, float radius, float age,
		SpellVfxLayerDef main, SpellVfxLayerDef detail, float opacity, Vector3 camera, Vector3 forward )
	{
		Vector3 axis = end - start;
		float length = axis.Length;
		if ( length < 0.1f || opacity <= 0f ) return;
		axis /= length;
		WaterBasis( axis, out Vector3 side, out Vector3 up );
		const int segments = 20;
		float initialAngle = -age * 2.2f;
		Vector3 previous = start + (side * MathF.Cos( initialAngle ) + up * MathF.Sin( initialAngle )) * radius;
		for ( int i = 1; i <= segments; i++ )
		{
			float t = i / (float)segments;
			float angle = t * MathF.Tau * 1.5f - age * 2.2f;
			Vector3 radial = side * MathF.Cos( angle ) + up * MathF.Sin( angle );
			Vector3 current = start + axis * (length * t) + radial * radius;
			if ( main is not null )
				AppendWaterBand( previous, current, MathF.Max( 0.9f, main.SizeMin ), opacity * 0.58f, camera, forward );
			if ( detail is not null && i % 2 == 0 )
				AppendWaterBand( previous + axis * 2f, current + axis * 2f, MathF.Max( 0.35f, detail.SizeMin ), opacity * 0.38f, camera, forward );
			previous = current;
		}
	}

	private void DrawWaterRing( Vector3 center, float radius, float width, float alpha, int segments,
		Vector3 camera, Vector3 forward )
	{
		Vector3 previous = center + Vector3.Forward * radius;
		for ( int i = 1; i <= segments; i++ )
		{
			float angle = i * MathF.Tau / segments;
			Vector3 next = center + new Vector3( MathF.Cos( angle ), MathF.Sin( angle ), 0f ) * radius;
			AppendWaterBand( previous, next, width, alpha, camera, forward );
			previous = next;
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

	private static Vector3 WaterTetherSide( in ElementalSlot slot, Vector3 center, float t, float width, Vector3 camera )
	{
		Vector3 a = SampleWaterTether( in slot, MathF.Max( 0f, t - 0.02f ) );
		Vector3 b = SampleWaterTether( in slot, MathF.Min( 1f, t + 0.02f ) );
		Vector3 side = Vector3.Cross( (camera - center).Normal, (b - a).Normal ).Normal;
		if ( side.LengthSquared < 0.01f ) side = Vector3.Up;
		float pulse = 0.82f + 0.18f * MathF.Sin( t * 20f - slot.Age * 7f );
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
