using System;
using Sandbox;
using Sandbox.Rendering;

namespace SpellVfx;

public sealed partial class ClientVfxSystem
{
	public const string FireDashDefinitionPath = "spell_vfx/spells/fire-dash.svfx";
	private const int FireDashSequence = -3;
	private const int MaxFireDashes = 24;
	private const int DashPointsPerSlot = 40;
	private const float DashPointSpacing = 7f;
	private const float DashDiscontinuity = 384f;

	private readonly FireDashSlot[] _fireDashes = new FireDashSlot[MaxFireDashes];
	private readonly DashPoint[] _fireDashPoints = new DashPoint[MaxFireDashes * DashPointsPerSlot];

	private readonly record struct DashPoint( Vector3 Position, float Time, float Distance );

	private struct FireDashSlot
	{
		public bool Active;
		public GameObject Target;
		public Vector3 LocalAnchor;
		public SpellVfxLayerDef Ribbon;
		public SpellVfxLayerDef Embers;
		public SpellVfxLayerDef Sparks;
		public DashPoint Head;
		public float Age;
		public float Duration;
		public float RibbonLife;
		public float TextureLength;
		public float EmberCredit;
		public float SparkCredit;
		public float RibbonCredit;
		public int FirstPoint;
		public int PointCount;
		public SpellVfxDistanceTier RibbonTier;
	}

	/// <summary>Samples an already moving target. Its controller owns movement and collision.</summary>
	public void BeginFireDash( GameObject target, SpellVfxDefinition spell, Vector3 localAnchor,
		Func<string, bool> isLayerEnabled = null )
	{
		if ( Application.IsHeadless || !_poolsInitialized || !target.IsValid() || spell?.Layers is null ) return;

		FireDashSlot dash = new()
		{
			Active = true,
			Target = target,
			LocalAnchor = localAnchor,
			Head = new DashPoint( target.WorldTransform.PointToWorld( localAnchor ), 0f, 0f ),
			Duration = Math.Clamp( spell.DashDurationSeconds, 0.04f, 1f ),
			TextureLength = Math.Max( 32f, spell.DashDistanceUnits )
		};
		foreach ( SpellVfxLayerDef layer in spell.Layers )
		{
			if ( layer is null || !layer.Enabled || layer.Phase != SpellVfxPhase.Dash ) continue;
			if ( isLayerEnabled is not null && !isLayerEnabled( layer.Id ) ) continue;
			switch ( layer.Kind )
			{
				case SpellVfxLayerKind.FireDashRibbon:
					dash.Ribbon = layer;
					dash.RibbonLife = Math.Clamp( layer.LifetimeMax, 0.04f, 1f );
					break;
				case SpellVfxLayerKind.FireDashEmbers: dash.Embers = layer; break;
				case SpellVfxLayerKind.FireDashSparks: dash.Sparks = layer; break;
			}
		}
		if ( dash.Ribbon is null && dash.Embers is null && dash.Sparks is null ) return;

		int freeIndex = -1;
		for ( int i = 0; i < _fireDashes.Length; i++ )
		{
			ref FireDashSlot existing = ref _fireDashes[i];
			if ( existing.Target == target ) existing.Target = null;
			if ( !existing.Active && freeIndex < 0 ) freeIndex = i;
		}
		if ( freeIndex < 0 ) return;

		_fireDashes[freeIndex] = dash;
		if ( dash.Ribbon is not null )
			AddDashPoint( ref _fireDashes[freeIndex], freeIndex, dash.Head );
	}

	/// <summary>Stops sampling on the next step, after collecting the target's final position.</summary>
	public void EndFireDash( GameObject target )
	{
		if ( !target.IsValid() ) return;
		for ( int i = 0; i < _fireDashes.Length; i++ )
		{
			ref FireDashSlot dash = ref _fireDashes[i];
			if ( dash.Target == target ) dash.Duration = dash.Age;
		}
	}

	private void SimulateFireDashes( float dt )
	{
		for ( int i = 0; i < _fireDashes.Length; i++ )
		{
			ref FireDashSlot dash = ref _fireDashes[i];
			if ( !dash.Active ) continue;
			dash.Age += dt;
			if ( dash.Target.IsValid() && dash.Target.Active )
			{
				Vector3 position = dash.Target.WorldTransform.PointToWorld( dash.LocalAnchor );
				SampleFireDash( ref dash, i, position, dt );
				if ( dash.Age >= dash.Duration ) dash.Target = null;
			}
			else
			{
				dash.Target = null;
			}
			if ( dash.Target is null && (dash.Ribbon is null || dash.Age >= dash.Head.Time + dash.RibbonLife) )
			{
				dash = default;
			}
			else if ( dash.Ribbon is not null && dash.PointCount > 0 )
			{
				DashPoint tail = _fireDashPoints[i * DashPointsPerSlot + dash.FirstPoint];
				float pathLength = dash.Head.Distance - tail.Distance;
				dash.RibbonTier = EvaluateCulling( (dash.Head.Position + tail.Position) * 0.5f, pathLength * 0.5f + 32f, out _ );
			}
		}
	}

	private void SampleFireDash( ref FireDashSlot dash, int index, Vector3 position, float dt )
	{
		Vector3 delta = position - dash.Head.Position;
		float distance = delta.Length;
		if ( distance < 0.01f ) return;
		if ( distance > DashDiscontinuity || !float.IsFinite( distance ) )
		{
			dash.Target = null;
			return;
		}

		Vector3 start = dash.Head.Position;
		float distanceAtStart = dash.Head.Distance;
		if ( dash.Ribbon is not null )
		{
			for ( float traveled = DashPointSpacing - dash.RibbonCredit; traveled <= distance; traveled += DashPointSpacing )
			{
				float fraction = traveled / distance;
				AddDashPoint( ref dash, index, new DashPoint( start + delta * fraction,
					dash.Age - dt * (1f - fraction), distanceAtStart + traveled ) );
			}
			dash.RibbonCredit = (dash.RibbonCredit + distance) % DashPointSpacing;
		}
		dash.Head = new DashPoint( position, dash.Age, distanceAtStart + distance );

		SpellVfxDistanceTier tier = EvaluateCulling( start + delta * 0.5f, distance * 0.5f + 36f, out _ );
		if ( tier >= SpellVfxDistanceTier.FarSilhouette ) return;
		float density = _scalability.GlobalParticleDensity;
		if ( tier == SpellVfxDistanceTier.MidReduced ) density *= 0.45f;
		EmitDashParticles( dash.Embers, _coreParticlePool, start, delta, distance, density, false, ref dash.EmberCredit );
		if ( tier == SpellVfxDistanceTier.NearFull )
			EmitDashParticles( dash.Sparks, _sparkParticlePool, start, delta, distance, density, true, ref dash.SparkCredit );
	}

	private void AddDashPoint( ref FireDashSlot dash, int index, DashPoint point )
	{
		int writeIndex = (dash.FirstPoint + dash.PointCount) % DashPointsPerSlot;
		_fireDashPoints[index * DashPointsPerSlot + writeIndex] = point;
		if ( dash.PointCount < DashPointsPerSlot )
			dash.PointCount++;
		else
			dash.FirstPoint = (dash.FirstPoint + 1) % DashPointsPerSlot;
	}

	private void EmitDashParticles( SpellVfxLayerDef layer, ParticleEffect pool, Vector3 start, Vector3 delta,
		float distance, float density, bool spark, ref float credit )
	{
		if ( layer is null || !pool.IsValid() || layer.DistancePerParticleCm <= 0f ) return;

		float spacing = Math.Max( 2f, layer.DistancePerParticleCm * InchesPerCm ) / Math.Max( 0.01f, density );
		float traveled = (1f - credit) * spacing;
		credit = (credit + distance / spacing) % 1f;
		Vector3 direction = delta / distance;
		Vector3 across = Vector3.Cross( direction, Vector3.Up ).Normal;
		for ( ; traveled <= distance && pool.ParticleCount < pool.MaxParticles; traveled += spacing )
		{
			float spread = SampleRange( layer.SpawnRadiusMin, layer.SpawnRadiusMax );
			Vector3 position = start + direction * traveled + across * (spread * SampleRange( -1f, 1f ))
				+ Vector3.Up * (spread * SampleRange( -0.85f, 0.85f ));
			float speed = SampleRange( layer.SpeedMin, layer.SpeedMax );
			Vector3 velocity = -direction * (speed * SampleRange( 0.45f, 0.95f ))
				+ across * (speed * SampleRange( -0.42f, 0.42f )) + Vector3.Up * (speed * SampleRange( 0.18f, 0.70f ));
			float life = Math.Clamp( SampleRange( layer.LifetimeMin, layer.LifetimeMax ), 0.03f, 1.15f );
			float size = Math.Max( 0.05f, SampleRange( layer.SizeMin, layer.SizeMax ) );
			Particle p = pool.Emit( position, SampleRange( 0f, 1f ) );
			p.Sequence = FireDashSequence;
			p.StartPosition = position;
			p.Velocity = velocity;
			p.DeathTime = p.BornTime + life;
			p.HitTime = 0f;
			p.HitPos = new Vector3( life, Math.Max( 0f, SampleRange( layer.DragMin, layer.DragMax ) ), _rng.Next( 0, 6 ) );
			p.HitNormal = new Vector3( SampleRange( 0f, MathF.Tau ), layer.BuoyancyUp - layer.GravityDown, layer.CurlStrength );
			p.Color = new Color( size, SampleRange( 0.68f, 1f ), 0f, 1f );
			p.Size = new Vector3( size, size, 1f );
			p.Alpha = 0f;
		}
	}

	private static void ApplyFireDashParticleStep( Particle p, bool spark )
	{
		float step = p.Age;
		p.HitTime += step;
		p.Age = 0f;
		if ( RetireExpiredParticle( p, p.HitPos.x, p.HitTime ) ) return;

		float age = Math.Clamp( p.HitTime / p.HitPos.x, 0f, 1f );
		Vector3 acceleration = Vector3.Up * p.HitNormal.y;
		if ( p.HitNormal.z > 0f )
		{
			Vector3 offset = new( p.HitNormal.x * 149f, p.HitPos.z * 53f, p.HitNormal.x * 91f );
			acceleration += SpellVfxCurlField.Sample( (p.Position - p.StartPosition) / InchesPerCm,
				offset, 48.16f, Vector3.One, p.HitTime ) * p.HitNormal.z;
		}
		p.Velocity = (p.Velocity + acceleration * step) / (1f + p.HitPos.y * step);

		if ( spark )
		{
			p.Size = new Vector3( p.Color.r * (1f - 0.5f * age), p.Color.r * SampleLut( SparkLengthLut, age ) * 0.85f, 1f );
			p.Alpha = SampleLut( SparkOpacityLut, age ) * 1.4f;
		}
		else
		{
			float twinkle = 0.83f + MathF.Sin( p.HitTime * 31f + p.HitNormal.x ) * 0.17f;
			p.Alpha = Math.Min( 1f, age / 0.08f ) * Math.Min( 1f, (1f - age) / 0.6f ) * twinkle;
		}
	}

	private void AppendFireDashRibbons( Vector3 cameraPosition, Vector3 forward, ref int count )
	{
		for ( int i = 0; i < _fireDashes.Length; i++ )
		{
			ref readonly FireDashSlot dash = ref _fireDashes[i];
			if ( !dash.Active || dash.Ribbon is null || dash.Head.Distance < 0.1f ) continue;

			int startIndex = i * DashPointsPerSlot;
			DashPoint previous = _fireDashPoints[startIndex + dash.FirstPoint];
			if ( dash.RibbonTier == SpellVfxDistanceTier.Culled ) continue;
			float lod = dash.RibbonTier == SpellVfxDistanceTier.FarSilhouette ? 0.45f : 1f;

			for ( int j = 1; j <= dash.PointCount; j++ )
			{
				DashPoint next = j == dash.PointCount ? dash.Head
					: _fireDashPoints[startIndex + (dash.FirstPoint + j) % DashPointsPerSlot];
				if ( dash.Age - next.Time < dash.RibbonLife )
				{
					Vector3 axis = (next.Position - previous.Position).Normal;
					Vector3 toCamera = (cameraPosition - (previous.Position + next.Position) * 0.5f).Normal;
					Vector3 across = Vector3.Cross( toCamera, axis );
					if ( across.LengthSquared > 0.001f )
					{
						across = across.Normal;
						BuildDashRibbonEdge( in dash, previous, across, cameraPosition, forward, lod, out Vertex a, out Vertex b );
						BuildDashRibbonEdge( in dash, next, across, cameraPosition, forward, lod, out Vertex c, out Vertex d );
						_fireAuraHaloVertices[count++] = a;
						_fireAuraHaloVertices[count++] = b;
						_fireAuraHaloVertices[count++] = c;
						_fireAuraHaloVertices[count++] = c;
						_fireAuraHaloVertices[count++] = b;
						_fireAuraHaloVertices[count++] = d;
					}
				}
				previous = next;
			}
		}
	}

	private static void BuildDashRibbonEdge( in FireDashSlot dash, DashPoint point, Vector3 across, Vector3 cameraPosition,
		Vector3 forward, float lod, out Vertex a, out Vertex b )
	{
		float freshness = Math.Clamp( 1f - (dash.Age - point.Time) / dash.RibbonLife, 0f, 1f );
		float wave = MathF.Sin( point.Distance * 0.068f - dash.Age * 12f );
		float flicker = MathF.Sin( point.Distance * 0.127f + dash.Age * 9f + wave );
		float halfWidth = Math.Clamp( Blend( dash.Ribbon.SizeMin, dash.Ribbon.SizeMax, wave * 0.5f + 0.5f ), 0.4f, 26f )
			* Blend( 0.35f, 1f, freshness ) * lod * 0.5f;
		float alpha = freshness * freshness * Math.Min( 1f, point.Distance / 19f ) * (0.66f + 0.23f * flicker) * lod;
		// Flip the facing axis toward world up so the mask stays oriented when orbiting.
		if ( Vector3.Dot( across, Vector3.Up ) < 0f ) across = -across;
		Vector3 center = point.Position + Vector3.Up * (wave * 4.5f + flicker * 1.6f + (1f - freshness) * 6f);
		float depth = Vector3.Dot( center - cameraPosition, forward );
		float uv = point.Distance / dash.TextureLength;
		Vector4 channels = new( 1.2f, Blend( 0.22f, 0.82f, freshness ), 2f * halfWidth / Math.Max( 1f, depth ), depth );
		a = new Vertex( center - across * halfWidth ) { TexCoord0 = new Vector4( 0f, uv, alpha, 0f ), TexCoord1 = channels };
		b = new Vertex( center + across * halfWidth ) { TexCoord0 = new Vector4( 1f, uv, alpha, 0f ), TexCoord1 = channels };
	}
}
