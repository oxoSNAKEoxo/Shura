using System;
using Sandbox;

namespace SpellVfx;

public sealed partial class ClientVfxSystem
{
	public const string FireAuraDefinitionPath = "spell_vfx/spells/fire-aura.svfx";
	private const int MaxFireAuraTargets = 32;

	private struct FireAuraSlot
	{
		public GameObject Target;
		public SkinnedModelRenderer Skeleton;
		public SkinnedModelRenderer BodyRenderer;
		public int BoneIndex;
		public int Generation;
		public bool Tier0;
		public bool Visible;
		public bool HumanoidHalo;
		public bool BladeHalo;
		public bool PoseInitialized;
		public bool HasBodyHalo;
		public bool DashHaloActive;
		public float DashHaloStrength;
		public SpellVfxDistanceTier DistanceTier;
		public Transform Pose;
		public Transform PreviousPose;
		public Transform FollowPose;
		public Vector3 Start;
		public Vector3 End;
		public float Radius;
		public float Density;
		public float EmberCredit;
		public float SparkCredit;
		public float HaloTime;
		public SpellVfxLayerDef Embers;
		public SpellVfxLayerDef Sparks;
		public SpellVfxLayerDef Halo;
		public SpellVfxLayerDef DashHalo;
		public SoundHandle FlameAudio;
		public SoundHandle CrackleAudio;
	}

	private readonly FireAuraSlot[] _fireAuras = new FireAuraSlot[MaxFireAuraTargets];
	private int _fireAuraGeneration;

	/// <summary>Attaches a capsule in model or bone space. Call once when the aura is enabled.</summary>
	public bool AttachFireAura( GameObject target, SpellVfxDefinition spell, Vector3 start, Vector3 end,
		float radius, float density = 1f, Func<string, bool> isLayerEnabled = null,
		SkinnedModelRenderer skeleton = null, int boneIndex = -1, bool humanoidHalo = false, bool bladeHalo = false )
	{
		if ( Application.IsHeadless || !target.IsValid() || target.Scene != Scene || spell?.IsAura != true || radius <= 0f )
			return false;

		SpellVfxLayerDef embers = null;
		SpellVfxLayerDef sparks = null;
		SpellVfxLayerDef halo = null;
		foreach ( SpellVfxLayerDef layer in spell.Layers )
		{
			if ( layer is null || !layer.Enabled || (isLayerEnabled is not null && !isLayerEnabled( layer.Id )) )
				continue;
			if ( layer.Kind == SpellVfxLayerKind.AuraEmbers ) embers = layer;
			if ( layer.Kind == SpellVfxLayerKind.AuraSparks ) sparks = layer;
			if ( layer.Kind == SpellVfxLayerKind.AuraHalo ) halo = layer;
		}

		if ( embers is null && sparks is null && halo is null )
		{
			DetachFireAura( target );
			return false;
		}
		int index = FindAuraSlot( target, allowFreeSlot: true );
		if ( index < 0 ) return false;
		ref FireAuraSlot aura = ref _fireAuras[index];
		FireAuraSlot previous = aura.Target == target ? aura : default;
		bool hadAura = previous.Halo is not null || previous.Embers is not null || previous.Sparks is not null;
		aura = new FireAuraSlot
		{
			Target = target, Skeleton = skeleton, BoneIndex = boneIndex, Generation = NextAuraGeneration(),
			Tier0 = true, Start = start, End = end, Radius = radius, Density = Math.Clamp( density, 0f, 1f ),
			Embers = embers, Sparks = sparks, Halo = halo, HumanoidHalo = humanoidHalo, BladeHalo = bladeHalo,
			DashHalo = previous.DashHalo, DashHaloActive = previous.DashHaloActive, DashHaloStrength = previous.DashHaloStrength,
			FlameAudio = previous.FlameAudio, CrackleAudio = previous.CrackleAudio,
			Pose = previous.Pose, FollowPose = previous.FollowPose, PoseInitialized = previous.PoseInitialized
		};
		if ( humanoidHalo && (halo is not null || aura.DashHalo is not null) )
			BindAuraBody( index, skeleton.IsValid() ? skeleton : target.Components.Get<SkinnedModelRenderer>() );
		if ( !hadAura )
			PlaySpellAura( SpellElementId.Fire, target.WorldTransform.PointToWorld( (start + end) * 0.5f ) );
		return true;
	}

	public void DetachFireAura( GameObject target )
	{
		int index = FindAuraSlot( target );
		if ( index < 0 ) return;
		ref FireAuraSlot aura = ref _fireAuras[index];
		StopSpellAudio( ref aura.FlameAudio, 0.30f );
		StopSpellAudio( ref aura.CrackleAudio, 0.30f );
		if ( aura.DashHalo is null )
		{
			aura = default;
			return;
		}
		aura.Halo = null;
		aura.Embers = null;
		aura.Sparks = null;
		aura.Generation = NextAuraGeneration();
	}

	private int NextAuraGeneration() => _fireAuraGeneration = (_fireAuraGeneration % 16_000_000) + 1;

	private int FindAuraSlot( GameObject target, bool allowFreeSlot = false )
	{
		if ( !target.IsValid() ) return -1;
		int available = -1;
		for ( int i = 0; i < _fireAuras.Length; i++ )
		{
			if ( _fireAuras[i].Target == target ) return i;
			if ( allowFreeSlot && available < 0 && !_fireAuras[i].Target.IsValid() ) available = i;
		}
		return available;
	}

	private void BeginDashAura( GameObject target, Vector3 anchor, SpellVfxLayerDef halo )
	{
		int index = FindAuraSlot( target, allowFreeSlot: true );
		if ( index < 0 ) return;
		ref FireAuraSlot aura = ref _fireAuras[index];
		if ( aura.Target != target )
		{
			aura = new FireAuraSlot
			{
				Target = target, BoneIndex = -1, Generation = NextAuraGeneration(),
				Tier0 = true, Start = anchor - Vector3.Up * 28f, End = anchor + Vector3.Up * 24f,
				Radius = 14f, HumanoidHalo = true
			};
		}
		if ( aura.HumanoidHalo && !aura.BodyRenderer.IsValid() )
			BindAuraBody( index, target.Components.Get<SkinnedModelRenderer>() );
		aura.DashHalo = halo;
		aura.DashHaloActive = true;
	}

	private void EndDashAura( GameObject target )
	{
		int index = FindAuraSlot( target );
		if ( index >= 0 ) _fireAuras[index].DashHaloActive = false;
	}

	public void SetFireAuraTier0( GameObject target, bool isTier0 )
	{
		for ( int i = 0; i < _fireAuras.Length; i++ )
		{
			if ( _fireAuras[i].Target == target ) _fireAuras[i].Tier0 = isTier0;
		}
	}

	private void ClearFireAuras()
	{
		for ( int i = 0; i < _fireAuras.Length; i++ )
		{
			StopSpellAudio( ref _fireAuras[i].FlameAudio, 0.10f );
			StopSpellAudio( ref _fireAuras[i].CrackleAudio, 0.10f );
		}
		Array.Clear( _fireAuras );
	}

	private bool HasNearbyFireAuraLoop( int selfIndex, Vector3 position )
	{
		for ( int i = 0; i < _fireAuras.Length; i++ )
		{
			if ( i == selfIndex ) continue;
			ref readonly FireAuraSlot other = ref _fireAuras[i];
			if ( !other.Target.IsValid() || !IsSpellAudioActive( other.FlameAudio ) ) continue;
			Vector3 otherCenter = other.Target.WorldTransform.PointToWorld( (other.Start + other.End) * 0.5f );
			if ( (otherCenter - position).LengthSquared <= 48f * 48f ) return true;
		}
		return false;
	}

	private void SimulateFireAuras( float dt )
	{
		Span<int> order = stackalloc int[MaxFireAuraTargets];
		Span<float> distance = stackalloc float[MaxFireAuraTargets];
		int candidates = 0;
		int cap = _scalability.PersistentAvatarVfxCap;
		for ( int i = 0; i < _fireAuras.Length; i++ )
		{
			ref FireAuraSlot aura = ref _fireAuras[i];
			aura.Visible = false;
			if ( !aura.Target.IsValid() )
			{
				StopSpellAudio( ref aura.FlameAudio, 0.25f );
				StopSpellAudio( ref aura.CrackleAudio, 0.25f );
				aura = default;
				continue;
			}
			if ( aura.DashHalo is not null )
			{
				float fadeOut = Math.Clamp( aura.DashHalo.LifetimeMax, 0.06f, 0.6f );
				aura.DashHaloStrength = Math.Clamp( aura.DashHaloStrength + dt * (aura.DashHaloActive ? 25f : -1f / fadeOut), 0f, 1f );
				if ( !aura.DashHaloActive && aura.DashHaloStrength == 0f )
				{
					aura.DashHalo = null;
					if ( aura.Halo is null && aura.Embers is null && aura.Sparks is null )
					{
						StopSpellAudio( ref aura.FlameAudio, 0.25f );
						StopSpellAudio( ref aura.CrackleAudio, 0.25f );
						aura = default;
						continue;
					}
				}
			}
			if ( !aura.Target.Active || !aura.Tier0 || cap == 0 )
			{
				StopSpellAudio( ref aura.FlameAudio, 0.25f );
				StopSpellAudio( ref aura.CrackleAudio, 0.25f );
				aura.PoseInitialized = false;
				continue;
			}

			Transform pose = aura.Target.WorldTransform;
			if ( aura.BoneIndex >= 0 )
			{
				if ( !SpellVfxBoneAnchor.TryGetBoneWorldTransform( aura.Skeleton, aura.BoneIndex, out Transform bonePose ) )
					continue;
				pose = bonePose;
			}

			Vector3 center = pose.PointToWorld( (aura.Start + aura.End) * 0.5f );
			bool hasAuraLayers = aura.Halo is not null || aura.Embers is not null || aura.Sparks is not null;
			if ( hasAuraLayers && !HasNearbyFireAuraLoop( i, center ) )
			{
				UpdateSpellLoop( ref aura.FlameAudio, SpellElementId.Fire, "flame-loop", center );
				UpdateSpellLoop( ref aura.CrackleAudio, SpellElementId.Fire, "crackle-loop", center );
			}
			else
			{
				StopSpellAudio( ref aura.FlameAudio, 0.25f );
				StopSpellAudio( ref aura.CrackleAudio, 0.25f );
			}
			Vector3 scale = pose.Scale;
			float largestScale = MathF.Max( MathF.Abs( scale.x ), MathF.Max( MathF.Abs( scale.y ), MathF.Abs( scale.z ) ) );
			float bounds = ((aura.End - aura.Start).Length * 0.5f + aura.Radius + 24f) * largestScale;
			UpdateAuraFollowPose( ref aura, pose, dt, largestScale );
			aura.Pose = pose;
			aura.DistanceTier = EvaluateCulling( center, bounds, out float distanceSq );
			if ( aura.DistanceTier == SpellVfxDistanceTier.Culled ||
				(aura.DistanceTier != SpellVfxDistanceTier.NearFull && aura.DashHalo is null) )
				continue;
			int index = candidates++;
			while ( index > 0 && distance[index - 1] > distanceSq )
			{
				distance[index] = distance[index - 1];
				order[index] = order[index - 1];
				index--;
			}
			order[index] = i;
			distance[index] = distanceSq;
		}

		for ( int i = 0; i < Math.Min( cap, candidates ); i++ )
		{
			int index = order[i];
			ref FireAuraSlot aura = ref _fireAuras[index];
			aura.Visible = true;
			aura.HaloTime += dt;
			if ( aura.DistanceTier == SpellVfxDistanceTier.NearFull )
			{
				EmitAuraLayer( index, in aura, aura.Embers, _coreParticlePool, dt, ref aura.EmberCredit );
				EmitAuraLayer( index, in aura, aura.Sparks, _sparkParticlePool, dt, ref aura.SparkCredit );
			}
		}
	}

	private static void UpdateAuraFollowPose( ref FireAuraSlot aura, Transform pose, float dt, float scale )
	{
		Vector3 jump = pose.Position - aura.Pose.Position;
		float snapDistance = aura.DashHaloActive ? DashDiscontinuity : 48f * scale;
		if ( !aura.PoseInitialized || jump.LengthSquared > snapDistance * snapDistance )
		{
			aura.PoseInitialized = true;
			aura.FollowPose = pose;
			aura.PreviousPose = pose;
			return;
		}

		aura.PreviousPose = aura.Pose;
		// Exponential response keeps the delay stable across render and studio step rates.
		float follow = 1f - MathF.Exp( -dt / 0.15f );
		Vector3 lag = (aura.FollowPose.Position - pose.Position) * (1f - follow);
		aura.FollowPose = new Transform( pose.Position + LimitAuraOffset( lag, 16f * scale ),
			Rotation.Slerp( aura.FollowPose.Rotation, pose.Rotation, follow ), pose.Scale );
	}

	private static Vector3 LimitAuraOffset( Vector3 offset, float limit )
		=> offset.LengthSquared > limit * limit ? offset.Normal * limit : offset;

	private void EmitAuraLayer( int index, in FireAuraSlot aura, SpellVfxLayerDef layer, ParticleEffect pool, float dt, ref float credit )
	{
		if ( layer is null || layer.EmissionRate <= 0f || !pool.IsValid() ) return;

		credit += layer.EmissionRate * aura.Density * _scalability.GlobalParticleDensity * dt;
		int count = (int)credit;
		credit -= count;
		if ( count == 0 ) return;

		Vector3 axis = aura.End - aura.Start;
		Vector3 direction = axis.LengthSquared > 0.001f ? axis.Normal : Vector3.Up;
		Vector3 side = Vector3.Cross( direction, MathF.Abs( direction.z ) > 0.9f ? Vector3.Forward : Vector3.Up ).Normal;
		Vector3 otherSide = Vector3.Cross( direction, side );
		bool isEmber = layer.Kind == SpellVfxLayerKind.AuraEmbers;
		for ( int i = 0; i < count && pool.ParticleCount < pool.MaxParticles; i++ )
		{
			float along = (float)_rng.NextDouble();
			float angle = SampleRange( 0f, MathF.Tau );
			Vector3 outward = side * MathF.Cos( angle ) + otherSide * MathF.Sin( angle );
			float radius = aura.Radius * SampleRange( 0.80f, 1.15f ) * Blend( 0.65f, 1f, MathF.Sin( MathF.PI * along ) );
			Vector3 position = aura.Start + axis * along + outward * radius;
			Vector3 rise = direction * 0.7f + Vector3.Up * 0.3f;
			Vector3 velocity = (rise + outward * SampleRange( 0.15f, 0.40f ) + Vector3.Cross( direction, outward ) * 0.2f)
				* SampleRange( layer.SpeedMin, layer.SpeedMax );
			float life = Math.Clamp( SampleRange( layer.LifetimeMin, layer.LifetimeMax ), 0.05f, 1f );
			float size = MathF.Max( 0.02f, SampleRange( layer.SizeMin, layer.SizeMax ) );
			if ( isEmber && layer.CurlStrength > 0f && TryDetachAuraEmber( in aura, layer, pool, position, outward, velocity, life, size, dt ) )
				continue;
			if ( !isEmber && UseGpuParticles )
			{
				EnqueueGpuSpark( new GpuSparkParticle
				{
					PositionAndAge = new Vector4( position.x, position.y, position.z, 0f ),
					VelocityAndLife = new Vector4( velocity.x, velocity.y, velocity.z, life ),
					OriginAndSeed = new Vector4( position.x, position.y, position.z, (float)_rng.NextDouble() ),
					CurlAndScale = new Vector4( 0f, 0f, 0f, index ),
					SizeAndAlpha = new Vector4( size, size * 7f, 0f, 1f ),
					Params = new Vector4( 0f, size, _fireVfxSimTime, 0f ),
					Extra = new Vector4( SparkModeFireAura, 0f, 0f, aura.Generation )
				} );
				continue;
			}
			Particle p = pool.Emit( position, (float)_rng.NextDouble() );
			p.Velocity = velocity;
			p.DeathTime = p.BornTime + life;
			p.HitPos = new Vector3( life, size, _rng.Next( 0, 6 ) );
			p.HitNormal = new Vector3( isEmber ? SampleRange( 0f, MathF.Tau ) : 0f, aura.Generation, -index - 1f );
			p.Sequence = -1;
			p.Color = new Color( 0f, isEmber ? SampleRange( 1.05f, 1.50f ) : SampleRange( 0.85f, 1.35f ), 0f );
			p.Angles = new Angles( 0f, 0f, SampleRange( -22f, 22f ) );
			p.HitTime = 0f;
			p.Alpha = 0f;
		}
	}

	private bool TryDetachAuraEmber( in FireAuraSlot aura, SpellVfxLayerDef layer, ParticleEffect pool,
		Vector3 localPosition, Vector3 outward, Vector3 velocity, float life, float size, float dt )
	{
		Vector3 current = aura.Pose.PointToWorld( localPosition );
		Vector3 previous = aura.PreviousPose.PointToWorld( localPosition );
		Vector3 travel = current - previous;
		float distance = travel.Length;
		float speed = distance / MathF.Max( dt, 0.001f );
		if ( speed < 9f || !float.IsFinite( speed ) ) return false;

		Vector3 direction = travel / distance;
		Vector3 worldOutward = aura.Pose.Rotation * outward;
		float rear = Math.Clamp( -Vector3.Dot( worldOutward, direction ), 0f, 1f );
		float release = Math.Clamp( (speed - 9f) / 55f, 0f, 0.55f ) * Blend( 0.28f, 1f, rear );
		if ( _rng.NextDouble() >= release ) return false;

		Vector3 position = previous + travel * SampleRange( 0f, 1f );
		Vector3 impulse = aura.Pose.Rotation * velocity * 0.45f + worldOutward * 8f
			- direction * MathF.Min( speed * 0.42f, 44f );
		EmitMovingFireParticle( layer, pool, position, impulse, life, size, FireAuraWakeSequence );
		return true;
	}

	private static void ApplyAuraParticleStep( Particle p, bool spark )
	{
		float step = p.Age;
		float age = p.HitTime + step;
		p.Age = 0f;
		p.HitTime = age;
		float life = p.HitPos.x;
		if ( RetireExpiredParticle( p, life, age ) ) return;

		float t = Math.Clamp( age / life, 0f, 1f );
		if ( spark )
		{
			float width = p.HitPos.y * Blend( 1f, 0.45f, t );
			float height = width * Blend( 7f, 3f, t );
			p.Size = new Vector3( width, height, width );
			p.Alpha = MathF.Min( t / 0.18f, (1f - t) / 0.72f ) * 1.15f;
			return;
		}

		// Embers share the global Ember1/2 look (zero-alloc Curl 3D, crisp EndOfLife, single taper in DrawOctagonAtlasPool).
		if ( step > 0f )
		{
			Vector3 curlOffset = new( p.HitNormal.x * 137f, p.HitNormal.y * 19f, p.HitPos.z * 91f );
			Vector3 curl = SpellVfxCurlField.Sample( p.Position / InchesPerCm, curlOffset, 48.16f, Vector3.One, p.BornTime + age );
			p.Velocity += curl * (65f * step);
			p.Velocity *= MathF.Exp( -1.2f * step );
		}

		float emberSize = p.HitPos.y;
		p.Size = new Vector3( emberSize, emberSize, emberSize );
		float fadeIn = t < 0.05f ? (t / 0.05f) : 1f;
		float fadeOut = t < 0.65f ? 1f : Math.Clamp( (1f - t) / 0.35f, 0f, 1f );
		float twinkle = 0.78f + 0.22f * MathF.Sin( age * 14f + p.HitNormal.x );
		p.Alpha = Math.Clamp( fadeIn * fadeOut * twinkle, 0f, 1f );
	}

	private static bool IsAuraParticle( Particle p ) => p.Sequence == -1 && p.HitNormal.z < 0f;

	private bool ResolveAuraParticlePose( Particle p, out Vector3 position, out Vector3 velocity )
	{
		int index = -(int)p.HitNormal.z - 1;
		if ( (uint)index >= _fireAuras.Length )
		{
			position = default;
			velocity = default;
			return false;
		}
		ref FireAuraSlot aura = ref _fireAuras[index];
		position = aura.Pose.PointToWorld( p.Position );
		Vector3 lag = aura.FollowPose.PointToWorld( p.Position ) - position;
		float weight = Math.Clamp( p.HitTime / 0.22f, 0f, 1f );
		position += LimitAuraOffset( lag, 18f ) * weight;
		velocity = aura.Pose.Rotation * (p.Velocity * aura.Pose.Scale);
		return aura.Visible && aura.DistanceTier == SpellVfxDistanceTier.NearFull
			&& aura.Generation == (int)p.HitNormal.y && aura.Target.IsValid() && aura.Target.Active;
	}
}
