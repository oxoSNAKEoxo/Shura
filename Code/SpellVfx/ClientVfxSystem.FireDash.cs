using System;
using Sandbox;

namespace SpellVfx;

public sealed partial class ClientVfxSystem
{
	public const string FireDashDefinitionPath = "spell_vfx/spells/fire-dash.svfx";
	private const int FireDashSequence = -3;
	private const int FireAuraWakeSequence = -5;
	private const int MaxFireDashes = 24;
	private const float DashDiscontinuity = 384f;

	private readonly FireDashSlot[] _fireDashes = new FireDashSlot[MaxFireDashes];
	private static readonly Vector3 FireWakeCurlPrimary = new( 2140f, 510f, 1390f );
	private static readonly Vector3 FireWakeCurlSecondary = new( 860f, 1920f, 430f );

	private static bool IsFireWakeEmber( Particle p ) => p.Sequence is FireDashSequence or FireAuraWakeSequence or FireTetherEmberSequence;

	private struct FireDashSlot
	{
		public GameObject Target;
		public Vector3 LocalAnchor;
		public SpellVfxLayerDef Halo;
		public SpellVfxLayerDef Embers;
		public SpellVfxLayerDef Sparks;
		public Vector3 PreviousPosition;
		public float Age;
		public float Duration;
		public float EmberCredit;
		public float SparkCredit;
		public float WakeLife;
		public float WakeScale;
		public float Distance;
		public float LastMovementTime;
		public float WakeCredit;
		public int WakeStart;
		public int WakeCount;
		public SpellVfxDistanceTier WakeTier;
		public SoundHandle Audio;
		public bool AudioStarted;
	}

	/// <summary>Samples an already moving target. Its controller owns movement and collision.</summary>
	public void BeginFireDash( GameObject target, SpellVfxDefinition spell, Vector3 localAnchor,
		Func<string, bool> isLayerEnabled = null )
	{
		if ( Application.IsHeadless || !_poolsInitialized || !target.IsValid() || target.Scene != Scene || spell?.Layers is null ) return;

		FireDashSlot dash = new()
		{
			Target = target,
			LocalAnchor = localAnchor,
			PreviousPosition = target.WorldTransform.PointToWorld( localAnchor ),
			Duration = Math.Clamp( spell.DashDurationSeconds, 0.04f, 1f )
		};
		foreach ( SpellVfxLayerDef layer in spell.Layers )
		{
			if ( layer is null || !layer.Enabled || layer.Phase != SpellVfxPhase.Dash ) continue;
			if ( isLayerEnabled is not null && !isLayerEnabled( layer.Id ) ) continue;
			switch ( layer.Kind )
			{
				case SpellVfxLayerKind.FireDashHalo:
					dash.Halo = layer;
					dash.WakeLife = Math.Clamp( layer.TrailLifetimeSeconds, 0f, 0.8f );
					break;
				case SpellVfxLayerKind.FireDashEmbers: dash.Embers = layer; break;
				case SpellVfxLayerKind.FireDashSparks: dash.Sparks = layer; break;
			}
		}
		if ( dash.Halo is null && dash.Embers is null && dash.Sparks is null ) return;

		int freeIndex = -1;
		int previousIndex = -1;
		for ( int i = 0; i < _fireDashes.Length; i++ )
		{
			ref FireDashSlot existing = ref _fireDashes[i];
			if ( existing.Target == target )
				previousIndex = i;
			if ( !existing.Target.IsValid() && existing.WakeCount == 0 && freeIndex < 0 ) freeIndex = i;
		}
		if ( freeIndex < 0 ) freeIndex = previousIndex;
		if ( freeIndex < 0 ) return;

		if ( previousIndex >= 0 )
		{
			ref FireDashSlot previous = ref _fireDashes[previousIndex];
			if ( previous.Halo is not null && dash.Halo is null ) EndDashAura( target );
			previous.Audio = null;
			previous.Target = null;
		}
		if ( dash.Halo is not null ) BeginDashAura( target, localAnchor, dash.Halo );
		if ( dash.WakeLife > 0f )
			dash.WakeScale = MathF.Max( MathF.Abs( target.WorldScale.x ), MathF.Abs( target.WorldScale.y ) );
		_fireDashes[freeIndex] = dash;
		if ( dash.WakeLife > 0f )
			RecordDashWakePoint( ref _fireDashes[freeIndex], freeIndex, new DashWakePoint( dash.PreviousPosition, 0f, 0f ) );
	}

	/// <summary>Stops sampling on the next step, after collecting the target's final position.</summary>
	public void EndFireDash( GameObject target )
	{
		if ( !target.IsValid() ) return;
		for ( int i = 0; i < _fireDashes.Length; i++ )
		{
			ref FireDashSlot dash = ref _fireDashes[i];
			if ( dash.Target == target )
			{
				dash.Duration = dash.Age;
				dash.Audio = null;
			}
		}
	}

	private void SimulateFireDashes( float dt )
	{
		for ( int i = 0; i < _fireDashes.Length; i++ )
		{
			ref FireDashSlot dash = ref _fireDashes[i];
			if ( !dash.Target.IsValid() && dash.Audio is not null )
				dash.Audio = null;
			if ( !dash.Target.IsValid() && dash.WakeCount == 0 ) continue;
			dash.Age += dt;
			if ( dash.Target.IsValid() )
			{
				bool sampling = dash.Target.Active && SampleFireDash( ref dash, i, dt );
				if ( !sampling || dash.Age >= dash.Duration )
				{
					dash.Audio = null;
					if ( dash.Halo is not null ) EndDashAura( dash.Target );
					dash.Target = null;
				}
			}
			if ( !dash.Target.IsValid() && (dash.Distance < 0.01f || dash.Age >= dash.LastMovementTime + dash.WakeLife) )
			{
				dash = default;
				continue;
			}
			if ( dash.WakeCount > 0 && dash.Distance > 0.01f )
			{
				DashWakePoint tail = GetDashWakePoint( in dash, i, 0 );
				float length = dash.Distance - tail.Distance;
				dash.WakeTier = EvaluateCulling( (dash.PreviousPosition + tail.Position) * 0.5f, length * 0.5f + 44f * dash.WakeScale, out _ );
			}
		}
	}

	private bool SampleFireDash( ref FireDashSlot dash, int index, float dt )
	{
		Vector3 position = dash.Target.WorldTransform.PointToWorld( dash.LocalAnchor );
		Vector3 start = dash.PreviousPosition;
		Vector3 delta = position - start;
		float distance = delta.Length;
		if ( distance < 0.01f ) return true;
		if ( distance > DashDiscontinuity || !float.IsFinite( distance ) ) return false;
		if ( !dash.AudioStarted )
		{
			dash.AudioStarted = true;
			dash.Audio = PlaySpellAudio( SpellElementId.Fire, "dash", position );
		}
		if ( dash.Audio is not null && dash.Audio.IsValid && !dash.Audio.IsStopped )
			dash.Audio.Position = position;
		if ( dash.WakeLife > 0f )
			RecordDashWakeSegment( ref dash, index, start, delta, distance, dt );
		dash.Distance += distance;
		dash.LastMovementTime = dash.Age;
		dash.PreviousPosition = position;

		SpellVfxDistanceTier tier = EvaluateCulling( start + delta * 0.5f, distance * 0.5f + 36f, out _ );
		if ( tier >= SpellVfxDistanceTier.FarSilhouette ) return true;
		float density = _scalability.GlobalParticleDensity;
		if ( tier == SpellVfxDistanceTier.MidReduced ) density *= 0.45f;
		float travelSpeed = distance / MathF.Max( dt, 0.001f );
		EmitDashParticles( dash.Embers, _coreParticlePool, start, delta, distance, travelSpeed, density, false, ref dash.EmberCredit );
		if ( tier == SpellVfxDistanceTier.NearFull )
			EmitDashParticles( dash.Sparks, _sparkParticlePool, start, delta, distance, travelSpeed, density, true, ref dash.SparkCredit );
		return true;
	}

	private void EmitDashParticles( SpellVfxLayerDef layer, ParticleEffect pool, Vector3 start, Vector3 delta,
		float distance, float travelSpeed, float density, bool spark, ref float credit )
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
			float edge = spark ? SampleRange( -1f, 1f ) : SampleRange( 0.65f, 1f ) * (_rng.Next( 0, 2 ) == 0 ? -1f : 1f);
			Vector3 position = start + direction * traveled + across * (spread * edge)
				+ Vector3.Up * (spread * SampleRange( -0.85f, 0.85f ));
			float carriedSpeed = Math.Min( travelSpeed * 0.16f, spark ? 135f : 95f );
			float speed = (SampleRange( layer.SpeedMin, layer.SpeedMax ) + carriedSpeed) * SampleRange( 0.72f, 1f );
			Vector3 velocity = -direction * speed + across * (speed * SampleRange( -0.60f, 0.60f ))
				+ Vector3.Up * (speed * SampleRange( -0.14f, 0.42f ));
			float life = Math.Clamp( SampleRange( layer.LifetimeMin, layer.LifetimeMax ), 0.03f, 1.15f );
			float size = Math.Max( 0.05f, SampleRange( layer.SizeMin, layer.SizeMax ) );
			if ( spark && UseGpuParticles )
			{
				float drag = Math.Max( 0f, SampleRange( layer.DragMin, layer.DragMax ) );
				float secondary = _rng.Next( 0, 2 );
				EnqueueGpuSpark( new GpuSparkParticle
				{
					PositionAndAge = new Vector4( position.x, position.y, position.z, 0f ),
					VelocityAndLife = new Vector4( velocity.x, velocity.y, velocity.z, life ),
					OriginAndSeed = new Vector4( position.x, position.y, position.z, (float)_rng.NextDouble() ),
					CurlAndScale = new Vector4( 0f, 0f, 0f, 1f ),
					SizeAndAlpha = new Vector4( size, size, 0f, 1f ),
					Params = new Vector4( drag, size, _fireVfxSimTime, layer.BuoyancyUp - layer.GravityDown ),
					Extra = new Vector4( SparkModeFireDash, layer.CurlStrength, secondary, 0f )
				} );
				continue;
			}
			EmitMovingFireParticle( layer, pool, position, velocity, life, size, FireDashSequence );
		}
	}

	private void EmitMovingFireParticle( SpellVfxLayerDef layer, ParticleEffect pool, Vector3 position,
		Vector3 velocity, float life, float size, int sequence )
	{
		Particle p = pool.Emit( position, SampleRange( 0f, 1f ) );
		p.Sequence = sequence;
		p.StartPosition = position;
		p.Velocity = velocity;
		p.DeathTime = p.BornTime + life;
		p.HitTime = 0f;
		p.HitPos = new Vector3( life, Math.Max( 0f, SampleRange( layer.DragMin, layer.DragMax ) ), _rng.Next( 0, 6 ) );
		p.HitNormal = new Vector3( SampleRange( 0f, MathF.Tau ), layer.BuoyancyUp - layer.GravityDown, layer.CurlStrength );
		p.Color = new Color( size, SampleRange( 0.68f, 1f ), _fireVfxSimTime, 1f );
		p.Angles = new Angles( _rng.Next( 0, 2 ), 0f, 0f );
		p.Size = new Vector3( size, size, 1f );
		p.Alpha = 0f;
	}

	private static void ApplyMovingFireParticleStep( Particle p, bool spark )
	{
		float step = p.Age;
		p.HitTime += step;
		p.Age = 0f;
		if ( RetireExpiredParticle( p, p.HitPos.x, p.HitTime ) ) return;

		float age = Math.Clamp( p.HitTime / p.HitPos.x, 0f, 1f );
		Vector3 acceleration = Vector3.Up * p.HitNormal.y;
		if ( p.HitNormal.z > 0f )
		{
			bool secondary = p.Angles.pitch >= 0.5f;
			Vector3 seed = secondary ? FireWakeCurlSecondary : FireWakeCurlPrimary;
			float diffusion = p.Sequence == FireDashSequence ? Blend( 0.24f, 1f, Math.Clamp( p.HitTime / 0.15f, 0f, 1f ) ) : 1f;
			acceleration += SampleFireWakeCurl( p.Position, seed, secondary, p.Color.b + p.HitTime ) * (p.HitNormal.z * diffusion);
		}
		p.Velocity = (p.Velocity + acceleration * step) / (1f + p.HitPos.y * step);

		if ( spark )
		{
			float stretch = Math.Clamp( p.Velocity.Length / 110f, 0.7f, 2.2f );
			p.Size = new Vector3( p.Color.r * (1f - 0.5f * age), p.Color.r * SampleLut( SparkLengthLut, age ) * stretch, 1f );
			p.Alpha = SampleLut( SparkOpacityLut, age ) * 1.4f;
		}
		else
		{
			float stretch = 1f + Math.Clamp( p.Velocity.Length / 90f, 0f, 1.6f ) * Math.Max( 0f, 1f - age * 1.8f );
			p.Size = new Vector3( p.Color.r, p.Color.r * stretch, 1f );
			float twinkle = 0.78f + MathF.Sin( p.HitTime * 16f + p.HitNormal.x ) * 0.22f;
			p.Alpha = Math.Min( 1f, age / 0.06f ) * Math.Min( 1f, (1f - age) / 0.48f ) * twinkle;
		}
	}
}
