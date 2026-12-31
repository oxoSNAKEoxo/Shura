using System;
using Sandbox;

namespace SpellVfx;

public sealed partial class ClientVfxSystem
{
	// Shura WaterCurves.SplashSize, sampled over the particle's normalized lifetime.
	private static readonly float[] WaterSplashSize =
	[
		0f, 0.142033f, 0.330500f, 0.507414f, 0.614792f, 0.643713f, 0.668718f, 0.692516f,
		0.715138f, 0.736613f, 0.756973f, 0.776247f, 0.794465f, 0.811658f, 0.827855f, 0.843088f,
		0.857386f, 0.870779f, 0.883298f, 0.894973f, 0.905835f, 0.915912f, 0.925236f, 0.933836f,
		0.941744f, 0.948989f, 0.955601f, 0.961610f, 0.967048f, 0.971943f, 0.976326f, 0.980228f,
		0.983678f, 0.986708f, 0.989346f, 0.991623f, 0.993570f, 0.995216f, 0.996593f, 0.997729f,
		0.998655f, 0.999402f, 1f
	];

	// Each row marks tiles containing the source mask in either interpolated breakup frame.
	private static readonly ushort[] WaterSplashTiles =
	[
		0x036,0x3ff,0xffc,0xf7f,0xfff,0x3fe,0x3fc,0xffe,0x7fa,0x3f8,0x3f0,0x1c0,
		0x03f,0x77f,0xffc,0xf7f,0xfbf,0x7fe,0x3fc,0xffe,0xffe,0x3f8,0x3f0,0x1c0,
		0x07f,0x67f,0xffc,0xf7f,0xf3f,0x77e,0x1fc,0xffe,0xfff,0x7f8,0x7f0,0x1c0,
		0x2ff,0x67f,0xffd,0xf7f,0xf3f,0x7ff,0x1fc,0xffe,0xfff,0xff8,0x7f0,0x1e0
	];

	private void DrawWaterImpactSplash( in ElementalSlot slot, SpellVfxLayerDef main, SpellVfxLayerDef detail,
		Vector3 camera, Vector3 forward )
	{
		float age = slot.PhaseAge;
		float splashAge = age - (main?.Kind == SpellVfxLayerKind.ElementSplash ? main.DelaySeconds : 0f);
		bool heavy = slot.Phase == SpellVfxPhase.Explosion;
		float scale = heavy ? 1f : 0.72f;
		if ( main is not null && splashAge >= 0f )
		{
			int count = main.BurstCount > 0 ? Math.Min( 18, main.BurstCount ) : heavy ? 18 : 12;
			if ( slot.Tier == SpellVfxDistanceTier.MidReduced ) count /= 2;
			float minLife = Math.Clamp( main.LifetimeMin, 0.05f, 1f );
			float maxLife = Math.Clamp( main.LifetimeMax, minLife, 1f );
			// Shura applies drag 1/s and gravity −178.688 cm/s². Integrate their smooth
			// reference motion here without retaining or allocating per-cast particles.
			float integratedDrag = 1f - MathF.Exp( -splashAge );
			for ( int i = 0; i < count; i++ )
			{
				int seed = slot.Index * 73 + i * 127;
				float life = Blend( minLife, maxLife, LightningRandom( seed + 17 ) );
				float normalized = splashAge / life;
				if ( normalized >= 1f ) continue;

				float azimuth = MathF.Tau * LightningRandom( seed + 3 );
				float z = LightningRandom( seed + 9 ) * 2f - 1f;
				float ring = MathF.Sqrt( MathF.Max( 0f, 1f - z * z ) );
				Vector3 direction = new( ring * MathF.Cos( azimuth ), ring * MathF.Sin( azimuth ), z );
				float speed = Blend( 219.230804f, 395.132721f, LightningRandom( seed + 5 ) ) * InchesPerCm * scale;
				Vector3 location = slot.To + direction * (speed * integratedDrag)
					+ Vector3.Down * (178.688f * InchesPerCm * (splashAge - integratedDrag) * scale);
				float width = Blend( main.SizeMin, MathF.Max( main.SizeMin, main.SizeMax ), LightningRandom( seed + 21 ) );
				float height = Blend( 70f, 113.320763f, LightningRandom( seed + 23 ) ) * InchesPerCm * scale;
				float growth = WaterSplashCurve( normalized );
				float fade = MathF.Min( 1f, normalized * 14f ) * MathF.Pow( MathF.Max( 0f, 1f - normalized ), 1.65f );
				DrawWaterSplashSprite( location, width * growth, height * growth, slot.Opacity * fade,
					normalized, MathF.Tau * LightningRandom( seed + 27 ), camera, forward );
			}
		}
		if ( detail is not null && age < detail.LifetimeMax )
		{
			float t = age / detail.LifetimeMax;
			float alpha = MathF.Sin( t * MathF.PI ) * slot.Opacity * 0.7f;
			AppendElementOctagon( _elementEnergyVertices, ref _waterDetailCount, slot.To,
				detail.SizeMax, detail.SizeMin, alpha, 0f, 9f, camera, forward );
		}
	}

	private static float WaterSplashCurve( float age )
	{
		float index = Math.Clamp( age, 0f, 1f ) * (WaterSplashSize.Length - 1);
		int from = Math.Min( (int)index, WaterSplashSize.Length - 2 );
		return Blend( WaterSplashSize[from], WaterSplashSize[from + 1], index - from );
	}

	private static float WaterDashSplashSpacing( SpellVfxLayerDef layer )
		=> MathF.Max( 1.5f, (layer.DistancePerParticleCm > 0f ? layer.DistancePerParticleCm : 32f) * InchesPerCm );

	private void DrawWaterDashSplashes( in ElementalSlot slot, SpellVfxLayerDef layer, Vector3 camera, Vector3 forward )
	{
		float spacing = WaterDashSplashSpacing( layer );
		float minLife = Math.Clamp( layer.LifetimeMin > 0f ? layer.LifetimeMin : 0.38f, 0.05f, 1f );
		float maxLife = Math.Clamp( layer.LifetimeMax > 0f ? layer.LifetimeMax : 0.60f, minLife, 1f );
		bool reduced = slot.Tier == SpellVfxDistanceTier.MidReduced;
		for ( int i = 1; i < slot.PathCount; i++ )
		{
			ElementalPathSample previous = ElementPathPoint( in slot, i - 1 );
			ElementalPathSample sample = ElementPathPoint( in slot, i );
			float span = sample.Distance - previous.Distance;
			if ( previous.Time >= slot.EndAge || span <= 0.0001f || slot.Age - sample.Time >= maxLife ) continue;

			Vector3 movement = (sample.Position - previous.Position).WithZ( 0f );
			if ( movement.LengthSquared < 0.01f ) continue;
			Vector3 direction = movement.Normal;
			Vector3 lateral = Vector3.Cross( direction, Vector3.Up ).Normal;
			int first = (int)MathF.Floor( previous.Distance / spacing ) + 1;
			int last = (int)MathF.Floor( sample.Distance / spacing );
			for ( int birth = first; birth <= last; birth++ )
			{
				if ( reduced && (birth & 3) >= 2 ) continue;
				float t = Math.Clamp( (birth * spacing - previous.Distance) / span, 0f, 1f );
				float birthTime = Blend( previous.Time, sample.Time, t );
				if ( birthTime > slot.EndAge ) continue;
				float age = slot.Age - birthTime;
				int seed = slot.Handle * 41 + birth * 79;
				float life = Blend( minLife, maxLife, LightningRandom( seed + 3 ) );
				if ( age < 0f || age >= life ) continue;
				float normalized = age / life;
				float side = birth % 2 == 0 ? 1f : -1f;
				float speed = Blend( MathF.Max( 0f, layer.SpeedMin ), MathF.Max( layer.SpeedMin, layer.SpeedMax ),
					LightningRandom( seed + 9 ) );
				Vector3 velocity = lateral * (side * speed) - direction * (speed * 0.48f) + Vector3.Up * (speed * 0.8f);
				Vector3 anchor = Vector3.Lerp( previous.Position, sample.Position, t ) + lateral * (side * 7f);
				Vector3 position = anchor + velocity * age - Vector3.Up * (0.5f * MathF.Max( 0f, layer.GravityDown ) * age * age);
				float size = Blend( MathF.Max( 0f, layer.SizeMin ), MathF.Max( layer.SizeMin, layer.SizeMax ),
					LightningRandom( seed + 17 ) ) * WaterSplashCurve( normalized );
				float alpha = MathF.Min( 1f, normalized * 12f ) * MathF.Pow( 1f - normalized, 1.8f );
				DrawWaterSplashSprite( position, size, size * 0.9f, alpha, normalized,
					MathF.Tau * LightningRandom( seed + 23 ), camera, forward );
			}
		}
	}

	private void DrawWaterSlashSplashes( in ElementalSlot slot, SpellVfxLayerDef detail, Vector3 camera, Vector3 forward )
	{
		float spacing = MathF.Max( 1.5f, (detail.DistancePerParticleCm > 0f ? detail.DistancePerParticleCm : 32f) * InchesPerCm );
		float life = detail.LifetimeMax > 0f ? detail.LifetimeMax : 0.53f;
		int stride = slot.Tier == SpellVfxDistanceTier.NearFull ? 1 : 2;
		for ( int i = 1; i < slot.PathCount; i++ )
		{
			ElementalPathSample previous = ElementPathPoint( in slot, i - 1 );
			ElementalPathSample sample = ElementPathPoint( in slot, i );
			if ( previous.Time >= slot.EndAge ) break;
			float span = sample.TipDistance - previous.TipDistance;
			if ( span <= 0.0001f || slot.Age - sample.Time >= life ) continue;
			int first = (int)MathF.Floor( previous.TipDistance / spacing ) + 1;
			int last = (int)MathF.Floor( sample.TipDistance / spacing );
			int offset = ((first % stride) + stride) % stride;
			if ( offset != 0 ) first += stride - offset;
			for ( int birth = first; birth <= last; birth += stride )
			{
				float t = Math.Clamp( (birth * spacing - previous.TipDistance) / span, 0f, 1f );
				float birthTime = Blend( previous.Time, sample.Time, t );
				if ( birthTime > slot.EndAge ) continue;
				float age = slot.Age - birthTime;
				if ( age < 0f || age >= life ) continue;
				int seed = slot.Handle * 31 + birth * 53;
				float normalized = age / life;
				float sizeMix = LightningRandom( seed + 1 );
				float size = detail.Kind == SpellVfxLayerKind.ElementSplash
					? Blend( detail.SizeMin, MathF.Max( detail.SizeMin, detail.SizeMax ), sizeMix )
					: 18f * (0.68f + 0.32f * sizeMix);
				float curve = MathF.Min( 1.17f, WaterSplashCurve( normalized ) * 1.18f );
				Vector3 basePos = Vector3.Lerp( previous.Position, sample.Position, t );
				Vector3 tip = Vector3.Lerp( previous.Tip, sample.Tip, t );
				Vector3 axis = (tip - basePos).Normal;
				WaterBasis( axis, out Vector3 side, out Vector3 up );
				float minR = MathF.Max( 0f, detail.SpawnRadiusMin );
				float maxR = MathF.Max( minR, detail.SpawnRadiusMax );
				float radius = maxR > 0f ? Blend( minR, maxR, MathF.Sqrt( LightningRandom( seed + 7 ) ) ) : 0f;
				float angle = LightningRandom( seed + 19 ) * MathF.Tau;
				Vector3 anchor = tip + radius * (side * MathF.Cos( angle ) + up * MathF.Sin( angle ));
				Vector3 position = anchor + Vector3.Down * (0.5f * 600f * InchesPerCm * age * age);
				float alpha = MathF.Min( 1f, normalized * 12f ) * MathF.Pow( 1f - normalized, 1.8f ) * slot.Opacity;
				DrawWaterSplashSprite( position, size * curve, size * curve, alpha, normalized,
					MathF.Tau * LightningRandom( seed + 13 ), camera, forward );
			}
		}
	}

	private void DrawWaterSplashSprite( Vector3 position, float width, float height, float alpha, float age,
		float rotation, Vector3 camera, Vector3 forward )
	{
		float depth = Vector3.Dot( position - camera, forward );
		if ( width < 0.05f || height < 0.05f || alpha <= 0f || depth <= 1f ) return;
		Vector3 toCamera = (camera - position).Normal;
		Vector3 right = Vector3.Cross( Vector3.Up, toCamera ).Normal;
		if ( right.LengthSquared < 0.01f ) right = Vector3.Right;
		Vector3 up = Vector3.Cross( toCamera, right ).Normal;
		var (sin, cos) = MathF.SinCos( rotation );
		Vector3 horizontal = (right * cos + up * sin) * width;
		Vector3 vertical = (up * cos - right * sin) * height;
		Vector4 channels = new( 1.22f, 0f, MathF.Max( width, height ) / depth, depth );
		float frame = 4f + Math.Clamp( age * 4f, 0f, 3.999f );
		int tileFrame = Math.Clamp( (int)(age * 4f), 0, 3 );
		for ( int row = 0; row < 12; row++ )
		{
			ushort columns = WaterSplashTiles[tileFrame * 12 + row];
			int col = 0;
			while ( col < 12 )
			{
				if ( (columns & (1 << col)) == 0 )
				{
					col++;
					continue;
				}
				int firstColumn = col++;
				while ( col < 12 && (columns & (1 << col)) != 0 ) col++;
				if ( _waterBodyCount + 6 > _waterBodyVertices.Length ) return;
				float x0 = firstColumn / 12f, x1 = col / 12f;
				float y0 = row / 12f, y1 = (row + 1f) / 12f;
				Vertex a = WaterSplashVertex( position, horizontal, vertical, x0, y0, alpha, frame, channels );
				Vertex b = WaterSplashVertex( position, horizontal, vertical, x1, y0, alpha, frame, channels );
				Vertex c = WaterSplashVertex( position, horizontal, vertical, x0, y1, alpha, frame, channels );
				Vertex d = WaterSplashVertex( position, horizontal, vertical, x1, y1, alpha, frame, channels );
				_waterBodyVertices[_waterBodyCount++] = a;
				_waterBodyVertices[_waterBodyCount++] = b;
				_waterBodyVertices[_waterBodyCount++] = c;
				_waterBodyVertices[_waterBodyCount++] = c;
				_waterBodyVertices[_waterBodyCount++] = b;
				_waterBodyVertices[_waterBodyCount++] = d;
			}
		}
	}

	private static Vertex WaterSplashVertex( Vector3 position, Vector3 right, Vector3 up,
		float x, float y, float alpha, float frame, Vector4 channels )
		=> new( position + right * (x - 0.5f) + up * (0.5f - y) )
		{
			TexCoord0 = new Vector4( x, y, alpha, frame ),
			TexCoord1 = channels
		};
}
