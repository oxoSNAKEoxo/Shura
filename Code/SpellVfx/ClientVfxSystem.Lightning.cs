using System;
using Sandbox;
using Sandbox.Rendering;

namespace SpellVfx;

public sealed partial class ClientVfxSystem
{
	private const float LightningSlashLife = 0.159091f;
	private readonly Vertex[] _lightningSlashVertices = new Vertex[16_384];
	private Material _lightningSlashMaterial;
	private Material _lightningSwordMaterial;
	private Model _lightningSwordModel;

	private void PreloadLightningTrail()
	{
		_lightningSlashMaterial = Material.Load( "spell_vfx/materials/m_spell_lightning_slash.vmat" );
		_lightningSwordMaterial = Material.Load( "spell_vfx/materials/m_spell_lightning_sword.vmat" );
		Texture swordMask = Texture.Load( "spell_vfx/textures/t_spell_lightning_sword_rgba.png" );
		if ( _lightningSwordMaterial is not null && swordMask is not null && _lightningSwordMaterial.GetTexture( "g_tNoiseMask" ) is null )
			_lightningSwordMaterial.Set( "NoiseMask", swordMask );
		_lightningSwordModel = Model.Load( "spell_vfx/models/sm_spell_lightning_sword.vmdl" );
	}

	// Shura's slash ribbon samples the two edges of the weapon, and each point lives 0.159091 s.
	private void DrawLightningTrailRibbons()
	{
		if ( _lightningSlashMaterial is null ) return;
		Vector3 camera = Graphics.CameraPosition;
		Vector3 forward = Graphics.CameraRotation.Forward;
		int count = 0;
		for ( int i = 0; i < _elementalSlots.Length; i++ )
		{
			ref readonly ElementalSlot slot = ref _elementalSlots[i];
			if ( slot.Spell?.Element != SpellElementId.Lightning || slot.Phase != SpellVfxPhase.Trail
				|| slot.Tier >= SpellVfxDistanceTier.FarSilhouette || slot.PathCount < 2 ) continue;
			SpellVfxLayerDef layer = ElementLayer( in slot, SpellVfxLayerKind.ElementMain, slot.Phase );
			if ( layer is null ) continue;
			float trailLife = layer.TrailLifetimeSeconds > 0f ? layer.TrailLifetimeSeconds : LightningSlashLife;

			int first = 0;
			while ( first < slot.PathCount - 1 && slot.Age - ElementPathPoint( in slot, first ).Time > trailLife ) first++;
			int last = slot.PathCount - 1;
			if ( first == last ) continue;
			float total = 0f;
			for ( int j = first + 1; j <= last; j++ )
				total += (ElementPathPoint( in slot, j ).Tip - ElementPathPoint( in slot, j - 1 ).Tip).Length;
			if ( total < 0.01f ) continue;

			int subdivisions = slot.Tier == SpellVfxDistanceTier.NearFull ? 4 : 2;
			if ( count + (last - first) * subdivisions * 6 > _lightningSlashVertices.Length ) continue;
			ElementalPathSample initial = ElementPathPoint( in slot, first );
			float u = 1f;
			float tierOpacity = slot.Tier == SpellVfxDistanceTier.MidReduced ? 0.65f : 1f;
			MakeTrailEdgeVertices( initial.Position, initial.Tip, u, Math.Clamp( (slot.Age - initial.Time) / trailLife, 0f, 1f ),
				slot.Age, slot.Opacity * tierOpacity, camera, forward, out Vertex prevBase, out Vertex prevTip );
			for ( int j = first; j < last; j++ )
			{
				ElementalPathSample a = ElementPathPoint( in slot, j );
				ElementalPathSample b = ElementPathPoint( in slot, j + 1 );
				ElementalPathSample prev = j > first ? ElementPathPoint( in slot, j - 1 ) : a;
				ElementalPathSample next = j + 1 < last ? ElementPathPoint( in slot, j + 2 ) : b;
				float span = (b.Tip - a.Tip).Length / total;
				for ( int sub = 1; sub <= subdivisions; sub++ )
				{
					float t = sub / (float)subdivisions;
					Vector3 basePosition = Hermite( a.Position, (b.Position - prev.Position) * 0.5f,
						b.Position, (next.Position - a.Position) * 0.5f, t );
					Vector3 tipPosition = Hermite( a.Tip, (b.Tip - prev.Tip) * 0.5f,
						b.Tip, (next.Tip - a.Tip) * 0.5f, t );
					float age = Math.Clamp( (slot.Age - Blend( a.Time, b.Time, t )) / trailLife, 0f, 1f );
					MakeTrailEdgeVertices( basePosition, tipPosition, Math.Clamp( u - span * t, 0f, 1f ), age,
						slot.Age, slot.Opacity * tierOpacity, camera, forward, out Vertex currBase, out Vertex currTip );
					_lightningSlashVertices[count++] = prevBase;
					_lightningSlashVertices[count++] = prevTip;
					_lightningSlashVertices[count++] = currBase;
					_lightningSlashVertices[count++] = currBase;
					_lightningSlashVertices[count++] = prevTip;
					_lightningSlashVertices[count++] = currTip;
					prevBase = currBase;
					prevTip = currTip;
				}
				u -= span;
			}
		}
		if ( _warmupFramesRemaining > 0 && count + 6 <= _lightningSlashVertices.Length )
		{
			Vector3 anchor = camera + forward * 120f;
			MakeTrailEdgeVertices( anchor - Vector3.Up, anchor + Vector3.Up, 1f, 0f, 0f, 0.01f,
				camera, forward, out Vertex a, out Vertex b );
			MakeTrailEdgeVertices( anchor + Vector3.Right - Vector3.Up, anchor + Vector3.Right + Vector3.Up, 0f, 0f, 0f, 0.01f,
				camera, forward, out Vertex c, out Vertex d );
			_lightningSlashVertices[count++] = a;
			_lightningSlashVertices[count++] = b;
			_lightningSlashVertices[count++] = c;
			_lightningSlashVertices[count++] = c;
			_lightningSlashVertices[count++] = b;
			_lightningSlashVertices[count++] = d;
		}
		if ( count > 0 )
			Graphics.Draw( _lightningSlashVertices.AsSpan( 0, count ), count, _lightningSlashMaterial, null, Graphics.PrimitiveType.Triangles );
	}

	private void UpdateLightningSword( ref ElementalSlot slot )
	{
		// Keep weapon aura purely on electric arcs + Bolt sprites (matching character aura)
		// to avoid opaque cutout cylinder flashing on the blade.
		ReleaseLightningSword( ref slot );
	}

	private void ReleaseLightningSword( ref ElementalSlot slot )
	{
		if ( slot.Spell?.Element != SpellElementId.Lightning || slot.LightningSwordMeshIndex < 0 ) return;
		DeactivateMeshSlot( ref _meshPool[slot.LightningSwordMeshIndex] );
		slot.LightningSwordMeshIndex = -1;
	}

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
					LightningBasis( axis, out Vector3 side, out Vector3 up );
					for ( int i = 0; i < 3; i++ )
					{
						float cycle = slot.Age * 8.2f + i / 3f;
						float progress = cycle % 1f;
						int seed = slot.Index * 31 + (int)cycle * 37 + i * 19;
						Vector3 center = head - axis * (length * (0.13f + progress * 0.77f))
							+ (side * (LightningRandom( seed ) - 0.5f) + up * (LightningRandom( seed + 2 ) - 0.5f)) * 11f;
						AppendBoltSprite( center, 15f + detail.SizeMax * 2f, progress * 0.15f, 0.15f, opacity * 0.78f,
							seed, camera, forward, ref count );
					}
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
				DrawLightningZone( in slot, main, detail, camera, forward, ref count );
				break;
			}
			case SpellVfxPhase.Aura:
			{
				bool character = slot.Direction == Vector3.Up;
				float radius = character ? 12f : 4.2f;
				int arcs = slot.Tier == SpellVfxDistanceTier.NearFull ? (character ? 5 : 6) : 2;
				AppendLightningAura( slot.From, slot.To, radius, main, detail, opacity, slot.Age, arcs, camera, forward, ref count );
				break;
			}
			case SpellVfxPhase.Dash:
			case SpellVfxPhase.Trail:
			{
				if ( phase == SpellVfxPhase.Trail && detail is not null )
					DrawLightningSlashBolts( in slot, detail, camera, forward, ref count );
				int stride = slot.Tier == SpellVfxDistanceTier.NearFull ? 1 : 2;
				for ( int i = stride; i < slot.PathCount; i += stride )
				{
					var a = ElementPathPoint( in slot, i - stride );
					var b = ElementPathPoint( in slot, i );
					float age = MathF.Max( 0f, slot.Age - b.Time );
					float trailFade = Math.Clamp( 1f - age / (phase == SpellVfxPhase.Dash ? 0.32f : 0.20f), 0f, 1f ) * opacity;
					if ( trailFade <= 0f ) continue;
					if ( main is not null && phase == SpellVfxPhase.Dash )
						AppendLightningArc( a.Tip, b.Tip, MathF.Max( 0.28f, main.SizeMin ), trailFade,
							1.4f, tick + i * 17, camera, forward, ref count );
					if ( detail is not null && phase == SpellVfxPhase.Dash && i % (stride * 3) == 0 )
						AppendBoltSprite( (b.Position + b.Tip) * 0.5f, phase == SpellVfxPhase.Dash ? 22f : 16f,
							age, 0.15f, trailFade, i * 37 + slot.Index, camera, forward, ref count );
				}
				if ( phase == SpellVfxPhase.Dash && (main is not null || detail is not null) )
				{
					float fade = Math.Clamp( 1f - (slot.Age - slot.Spell.DashDurationSeconds) / 0.24f, 0f, 1f );
					int arcs = slot.Tier == SpellVfxDistanceTier.NearFull ? 5 : 2;
					AppendLightningAura( slot.To - Vector3.Up * 28f, slot.To + Vector3.Up * 24f, 12f,
						main, detail, opacity * fade, slot.Age, arcs, camera, forward, ref count );
				}
				break;
			}
			case SpellVfxPhase.Tether:
			{
				if ( slot.Length < 2f ) break;
				DrawLightningTether( in slot, main, detail, tick, camera, forward, ref count );
				break;
			}
		}
	}

	private void DrawLightningSlashBolts( in ElementalSlot slot, SpellVfxLayerDef layer, Vector3 camera, Vector3 forward, ref int count )
	{
		if ( slot.PathCount < 2 ) return;
		float minLife = Math.Clamp( layer.LifetimeMin, 0.01f, 2f );
		float maxLife = Math.Clamp( MathF.Max( minLife, layer.LifetimeMax ), minLife, 2f );
		int stride = slot.Tier == SpellVfxDistanceTier.MidReduced ? 2 : 1;

		if ( layer.DistancePerParticleCm > 0f )
		{
			float spacing = MathF.Max( 1.5f, layer.DistancePerParticleCm * InchesPerCm );
			for ( int segment = 0; segment < slot.PathCount - 1; segment++ )
			{
				ElementalPathSample a = ElementPathPoint( in slot, segment );
				ElementalPathSample b = ElementPathPoint( in slot, segment + 1 );
				if ( a.Time >= slot.EndAge ) break;
				float span = b.TipDistance - a.TipDistance;
				if ( span <= 0.0001f || slot.Age - b.Time >= maxLife ) continue;
				int firstBirth = (int)MathF.Floor( a.TipDistance / spacing ) + 1;
				int lastBirth = (int)MathF.Floor( b.TipDistance / spacing );
				int offset = ((firstBirth % stride) + stride) % stride;
				if ( offset != 0 ) firstBirth += stride - offset;
				for ( int i = firstBirth; i <= lastBirth; i += stride )
				{
					float t = Math.Clamp( (i * spacing - a.TipDistance) / span, 0f, 1f );
					float birth = Blend( a.Time, b.Time, t );
					if ( birth > slot.EndAge ) continue;
					EmitSlashBolt( in slot, layer, a, b, t, birth, minLife, maxLife, i, camera, forward, ref count );
				}
			}
			return;
		}

		if ( layer.EmissionRate <= 0f ) return;
		// Fallback time-based emission when DistancePerParticleCm is not set.
		float rate = layer.EmissionRate;
		float firstTime = ElementPathPoint( in slot, 0 ).Time;
		float finalTime = MathF.Min( ElementPathPoint( in slot, slot.PathCount - 1 ).Time, slot.EndAge );
		int firstTimeBirth = Math.Max( 0, (int)MathF.Ceiling( MathF.Max( firstTime, slot.Age - maxLife ) * rate ) );
		int lastTimeBirth = (int)MathF.Floor( finalTime * rate );
		int timeSegment = 0;
		for ( int i = firstTimeBirth; i <= lastTimeBirth; i += stride )
		{
			float birth = i / rate;
			while ( timeSegment < slot.PathCount - 2 && ElementPathPoint( in slot, timeSegment + 1 ).Time < birth ) timeSegment++;
			ElementalPathSample a = ElementPathPoint( in slot, timeSegment );
			ElementalPathSample b = ElementPathPoint( in slot, timeSegment + 1 );
			if ( b.Time - a.Time > 0.10f && birth < b.Time - 1f / 30f ) continue;
			if ( (b.Position - a.Position).LengthSquared < 0.0001f && (b.Tip - a.Tip).LengthSquared < 0.0001f ) continue;
			float t = Math.Clamp( (birth - a.Time) / MathF.Max( 0.0001f, b.Time - a.Time ), 0f, 1f );
			EmitSlashBolt( in slot, layer, a, b, t, birth, minLife, maxLife, i, camera, forward, ref count );
		}
	}

	private void EmitSlashBolt( in ElementalSlot slot, SpellVfxLayerDef layer, ElementalPathSample a, ElementalPathSample b,
		float t, float birth, float minLife, float maxLife, int birthIndex, Vector3 camera, Vector3 forward, ref int count )
	{
		int seed = birthIndex * 37 + slot.Index * 521;
		float life = Blend( minLife, maxLife, LightningRandom( seed + 9 ) );
		float age = slot.Age - birth;
		if ( age < 0f || age >= life ) return;
		Vector3 basePosition = a.Position + (b.Position - a.Position) * t;
		Vector3 tip = a.Tip + (b.Tip - a.Tip) * t;
		Vector3 axis = (tip - basePosition).Normal;
		LightningBasis( axis, out Vector3 side, out Vector3 up );
		float minR = MathF.Max( 0f, layer.SpawnRadiusMin );
		float maxR = MathF.Max( minR, layer.SpawnRadiusMax );
		float radius = Blend( minR, maxR, MathF.Sqrt( LightningRandom( seed + 7 ) ) );
		float angle = LightningRandom( seed + 13 ) * MathF.Tau;
		Vector3 pos = tip + radius * (side * MathF.Cos( angle ) + up * MathF.Sin( angle ));
		float size = Blend( layer.SizeMin, MathF.Max( layer.SizeMin, layer.SizeMax ), LightningRandom( seed + 21 ) ) * 0.72f;
		float opacity = (slot.Age >= slot.EndAge ? 1f : slot.Opacity) * (layer.DistancePerParticleCm > 0f ? 0.28f : 0.17f);
		AppendBoltSprite( pos, size, age, life, opacity, seed, camera, forward, ref count );
	}

	private readonly record struct LightningCloudFlash( Vector3 Position, float Strength );

	private void DrawLightningZone( in ElementalSlot slot, SpellVfxLayerDef main, SpellVfxLayerDef detail,
		Vector3 camera, Vector3 forward, ref int count )
	{
		const float interval = 0.46f;
		float radius = Math.Clamp( slot.Spell.ZoneRadiusUnits, 20f, 180f );
		int cycle = (int)(slot.Age / interval);
		float cycleAge = slot.Age - cycle * interval;
		int strikes = slot.Tier == SpellVfxDistanceTier.NearFull ? 5 : 2;
		Span<LightningCloudFlash> glows = stackalloc LightningCloudFlash[strikes];
		int glowsCount = 0;
		for ( int i = 0; i < strikes && (main is not null || detail is not null); i++ )
		{
			int seed = slot.Index * 163 + cycle * 67 + i * 193;
			float age = cycleAge - i * 0.036f - LightningRandom( seed + 43 ) * 0.032f;
			float life = Blend( 0.115f, 0.205f, LightningRandom( seed + 83 ) );
			if ( age < 0f || age >= life ) continue;
			float angle = MathF.Tau * LightningRandom( seed + 31 );
			Vector3 radial = new( MathF.Cos( angle ), MathF.Sin( angle ), 0f );
			Vector3 tangent = new( -radial.y, radial.x, 0f );
			float spread = radius * Blend( 0.14f, 0.49f, LightningRandom( seed + 53 ) );
			Vector3 foot = slot.Origin + radial * spread + Vector3.Up * 3.2f;
			Vector3 root = foot - radial * (0.08f * radius) + tangent * ((LightningRandom( seed + 61 ) - 0.5f) * radius * 0.36f)
				+ Vector3.Up * Math.Clamp( radius * Blend( 0.25f, 0.50f, LightningRandom( seed + 75 ) ), 13f, 49f );
			float fade = slot.Opacity * BoltFade( age, life ) * 0.84f;
			int tick = seed + (int)(age * 32f);
			AppendLightningArc( root, foot, MathF.Max( 1.4f, main?.SizeMin ?? 0f ), fade, 13f, tick,
				camera, forward, ref count, branches: detail is null ? 0 : 1, filament: main is not null );
			Vector3 middle = (root + foot) * 0.5f;
			if ( detail is not null )
			{
				float size = Math.Clamp( radius * 0.33f, 15f, 37f );
				AppendBoltSprite( middle, size, age, life, slot.Opacity * 0.86f, seed, camera, forward, ref count );
			}
			glows[glowsCount++] = new( middle, fade );
		}
		SpellVfxLayerDef mist = ElementLayer( in slot, SpellVfxLayerKind.ElementMist, SpellVfxPhase.Zone );
		if ( mist is not null && slot.Tier == SpellVfxDistanceTier.NearFull )
			DrawLightningCloud( in slot, mist, radius, glows[..glowsCount], camera, forward );
	}

	private void DrawLightningCloud( in ElementalSlot slot, SpellVfxLayerDef mist, float radius,
		ReadOnlySpan<LightningCloudFlash> flashes, Vector3 camera, Vector3 forward )
	{
		const int lobes = 13;
		Span<Vector3> centers = stackalloc Vector3[lobes];
		Span<float> widths = stackalloc float[lobes];
		Span<int> order = stackalloc int[lobes];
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
		Vector3 split = slot.Origin + Vector3.Up * 22f;
		foreach ( int i in order )
		{
			float frame = (i * 3 + slot.Age * 0.65f) % 4f;
			float glow = 0f;
			foreach ( var flash in flashes )
				glow = MathF.Max( glow, flash.Strength * Math.Clamp( 1f - (centers[i] - flash.Position).Length / widths[i], 0f, 1f ) );
			float front = Math.Clamp( (10f - Vector3.Dot( centers[i] - split, forward )) / 12f, 0f, 1f );
			float illumination = 0.82f + glow * 0.58f + 0.18f * LightningRandom( i * 53 );
			if ( front < 1f )
				AppendElementMist( centers[i], widths[i], widths[i] * 0.87f, density * (1f - front),
					illumination, frame, camera, forward );
			if ( front > 0f )
				AppendElementMist( centers[i], widths[i], widths[i] * 0.87f, density * front * 1.16f,
					illumination, frame, camera, forward, front: true );
		}
	}

	private void AppendLightningAura( Vector3 from, Vector3 to, float radius,
		SpellVfxLayerDef main, SpellVfxLayerDef detail, float opacity, float age, int arcs,
		Vector3 camera, Vector3 forward, ref int count )
	{
		Vector3 axis = to - from;
		float length = axis.Length;
		if ( length < 0.1f || opacity <= 0f ) return;
		axis /= length;
		LightningBasis( axis, out Vector3 side, out Vector3 up );
		for ( int i = 0; i < arcs; i++ )
		{
			float life = Blend( 0.27f, 0.51f, LightningRandom( i * 127 + 11 ) );
			float cycle = age / life + i * 0.37f;
			float localAge = (cycle % 1f) * life;
			int seed = i * 67 + (int)cycle * 113;
			float t = (i + Blend( 0.18f, 0.79f, LightningRandom( seed + 7 ) )) / arcs;
			float angle = MathF.Tau * LightningRandom( seed + 37 );
			Vector3 radial = side * MathF.Cos( angle ) + up * MathF.Sin( angle );
			Vector3 start = from + axis * (t * length) + radial * radius;
			Vector3 end = from + axis * (Math.Clamp( t + 0.18f, 0f, 1f ) * length)
				+ (side * MathF.Cos( angle + 0.9f ) + up * MathF.Sin( angle + 0.9f )) * radius;
			if ( main is not null && localAge < 0.14f )
				AppendLightningArc( start, end, MathF.Max( 0.85f, main.SizeMin ), opacity * BoltFade( localAge, 0.14f ),
					radius > 6f ? 5f : 3.2f, seed + (int)(localAge * 32f), camera, forward, ref count );
			if ( detail is not null )
				AppendBoltSprite( start + axis * (2f * localAge / life), (radius > 6f ? 25f : 14f) + detail.SizeMax,
					localAge, life, opacity * 0.72f, seed, camera, forward, ref count );
		}
	}

	private void DrawLightningTether( in ElementalSlot slot, SpellVfxLayerDef main, SpellVfxLayerDef detail,
		int tick, Vector3 camera, Vector3 forward, ref int count )
	{
		if ( main is null && detail is null ) return;
		Vector3 span = slot.To - slot.From;
		LightningBasis( span / slot.Length, out Vector3 side, out Vector3 up );
		Span<Vector3> carrier = stackalloc Vector3[10];
		BuildLightningPath( carrier, slot.From, span, side, up, Math.Clamp( slot.Length * 0.026f, 0.5f, 6f ), slot.Index * 37 + 3 );
		float sag = MathF.Min( slot.Length * 0.027f, 7f );
		for ( int i = 1; i < carrier.Length - 1; i++ )
			carrier[i] -= Vector3.Up * (sag * MathF.Sin( MathF.PI * i / (carrier.Length - 1) ));
		float width = MathF.Max( 1.15f, main?.SizeMin ?? 0f );
		if ( main is not null )
			DrawLightningPath( carrier, width, slot.Opacity * 0.46f, camera, forward, ref count );
		if ( detail is null ) return;

		int impulses = slot.Tier == SpellVfxDistanceTier.NearFull ? 3 : 1;
		for ( int i = 0; i < impulses; i++ )
		{
			float cycle = slot.Age * 2.25f + i / (float)impulses;
			float progress = cycle % 1f;
			int seed = (int)cycle * 53 + i * 73 + slot.Index * 31;
			float window = MathF.Sin( progress * MathF.PI );
			Vector3 a = SampleLightningCarrier( carrier, MathF.Max( 0f, progress - 0.15f ) );
			Vector3 b = SampleLightningCarrier( carrier, MathF.Min( 1f, progress + 0.10f ) );
			AppendLightningArc( a, b, width * 1.35f, slot.Opacity * window, 8f, tick + seed, camera, forward, ref count, branches: 1 );
			float flashAge = (cycle * 2f % 1f) * 0.20f;
			AppendBoltSprite( SampleLightningCarrier( carrier, progress ), 17f + detail.SizeMax * 1.5f, flashAge, 0.20f,
				slot.Opacity * window * 0.85f, seed, camera, forward, ref count );
		}
	}

	private static Vector3 SampleLightningCarrier( ReadOnlySpan<Vector3> path, float t )
	{
		float index = t * (path.Length - 1);
		int section = Math.Min( (int)index, path.Length - 2 );
		return path[section] + (path[section + 1] - path[section]) * (index - section);
	}

	private void DrawLightningStrike( in ElementalSlot slot, SpellVfxLayerDef main, SpellVfxLayerDef detail,
		bool heavy, int tick, Vector3 camera, Vector3 forward, ref int count )
	{
		float age = slot.PhaseAge;
		float fade = Math.Clamp( 1f - (age - 0.03f) / (heavy ? 0.28f : 0.15f), 0f, 1f ) * slot.Opacity;
		SpellVfxLayerDef flare = ElementLayer( in slot, SpellVfxLayerKind.ElementFlare, slot.Phase );
		if ( age >= (heavy ? 0.31f : 0.27f) || (main is null && detail is null && flare is null) ) return;

		Vector3 contact = slot.To;
		Vector3 direction = heavy ? -slot.Direction : (-slot.Direction * 0.55f + Vector3.Up).Normal;
		Vector3 start = contact + direction * (heavy ? 56f : 26f);
		int seed = slot.Index * 17 + tick;
		AppendLightningArc( start, contact, MathF.Max( 1.25f, main?.SizeMin ?? 0f ), fade, 10f, seed,
			camera, forward, ref count, branches: detail is null ? 0 : heavy ? 2 : 1, filament: main is not null );
		if ( flare is not null )
		{
			// The impact-bolt Flare override is 13–18 by 104–135 cm, for 0.095–0.12 s.
			float flareAge = Math.Clamp( age / MathF.Max( 0.01f, flare.LifetimeMax ), 0f, 1f );
			float flareSize = Math.Clamp( flareAge * 3f, 0f, 1f ) * Math.Clamp( (1f - flareAge) * 2.5f, 0f, 1f );
			float flareOpacity = Math.Clamp( flareAge * 10f, 0f, 1f ) * MathF.Pow( 1f - flareAge, 2f ) * slot.Opacity;
			AppendElementOctagon( _elementEnergyVertices, ref count, contact, flare.SizeMin * flareSize, flare.SizeMax * flareSize,
				flareOpacity, 0.95f, 12f, camera, forward );
		}
		if ( detail is null || slot.Tier != SpellVfxDistanceTier.NearFull ) return;

		int sprites = heavy ? 5 : 3;
		for ( int i = 0; i < sprites; i++ )
		{
			int spriteSeed = slot.Index * 83 + i * 29;
			float life = Blend( 0.13f, 0.27f, LightningRandom( spriteSeed + 3 ) );
			float progress = age / life;
			Vector3 radial = LightningRadial( i, sprites, 13 + slot.Index * 41 );
			Vector3 location = contact + radial * ((heavy ? 15f : 7f) * Blend( 0.28f, 1f, progress ));
			float size = (heavy ? 33f : 21f) * Blend( 0.7f, 1.25f, LightningRandom( spriteSeed + 7 ) );
			AppendBoltSprite( location, size, age, life, slot.Opacity * 0.8f, spriteSeed, camera, forward, ref count );
		}
	}

	private static float BoltFade( float age, float life ) => Math.Clamp( 1f - (age - 0.025f) / (life - 0.025f), 0f, 1f );

	private void AppendBoltSprite( Vector3 position, float size, float age, float life, float opacity, int seed,
		Vector3 camera, Vector3 forward, ref int count )
	{
		if ( age < 0f || age >= life || opacity <= 0f ) return;
		float frame = 8f + Math.Min( 3, (int)(age / life * 4f) );
		float period = Blend( 0.045f, 0.093f, LightningRandom( seed + 17 ) );
		float flicker = 0.56f + 0.44f * MathF.Max( 0f, MathF.Sin( age * MathF.Tau / period + seed ) );
		AppendElementOctagon( _elementEnergyVertices, ref count, position, size, size, opacity * BoltFade( age, life ) * flicker,
			0.81f, frame, camera, forward, rotation: MathF.Tau * LightningRandom( seed + 8 ) );
	}

	private void AppendLightningArc( Vector3 start, Vector3 end, float width, float opacity, float deviation, int seed,
		Vector3 camera, Vector3 forward, ref int count, int branches = 0, bool filament = true )
	{
		Vector3 span = end - start;
		float length = span.Length;
		if ( length < 0.2f || opacity <= 0f || (!filament && branches == 0) ) return;
		LightningBasis( span / length, out Vector3 side, out Vector3 up );
		int sections = Math.Clamp( (int)MathF.Ceiling( length / 4f ), 5, 17 );
		Span<Vector3> stroke = stackalloc Vector3[18];
		stroke = stroke[..(sections + 1)];
		float amplitude = MathF.Min( deviation, length * 0.13f );
		BuildLightningPath( stroke, start, span, side, up, amplitude, seed );
		if ( filament ) DrawLightningPath( stroke, width, opacity, camera, forward, ref count );

		Span<Vector3> fork = stackalloc Vector3[5];
		for ( int i = 0; i < branches; i++ )
		{
			int anchor = Math.Clamp( (int)(sections * (0.25f + i * 0.18f)), 1, sections - 1 );
			float sign = i % 2 == 0 ? 1f : -1f;
			float spread = MathF.Min( length * (0.19f - i * 0.025f), 35f );
			Vector3 outward = side * sign + up * (0.66f - i * 0.53f);
			Vector3 tip = start + span * (0.60f + i * 0.16f) + outward * spread;
			Vector3 branchSpan = tip - stroke[anchor];
			if ( branchSpan.LengthSquared < 0.1f ) continue;
			LightningBasis( branchSpan.Normal, out Vector3 branchSide, out Vector3 branchUp );
			BuildLightningPath( fork, stroke[anchor], branchSpan, branchSide, branchUp * 0.75f,
				MathF.Min( amplitude * 0.55f, branchSpan.Length * 0.15f ), seed + i * 131 + 19 );
			DrawLightningPath( fork, width * (0.63f - i * 0.08f), opacity * (0.76f - i * 0.08f),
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

	private void DrawLightningPath( ReadOnlySpan<Vector3> path, float width, float opacity,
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
			side *= 0.5f * width * taper;
			float heat = Blend( 0.58f, 0.98f, taper );
			float alpha = Math.Clamp( opacity, 0f, 1f );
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
		if ( slot.Phase == SpellVfxPhase.Trail && (slot.To - slot.PreviousTo).LengthSquared < 0.0001f
			&& (slot.From - slot.PreviousFrom).LengthSquared < 0.0001f ) return;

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
			bool byDistance = slot.Phase is SpellVfxPhase.Flight or SpellVfxPhase.Dash;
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
					float distance = radius * 0.56f * MathF.Sqrt( along );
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
