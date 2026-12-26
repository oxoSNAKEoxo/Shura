using System;
using Sandbox;

namespace SpellVfx;

public sealed partial class ClientVfxSystem
{
	public const string FireDashDefinitionPath = "spell_vfx/spells/fire-dash.svfx";
	private const int FireDashSequence = -3;
	private const int MaxFireDashes = 24;
	private const float DashDiscontinuity = 384f;

	private readonly FireDashSlot[] _fireDashes = new FireDashSlot[MaxFireDashes];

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
				case SpellVfxLayerKind.FireDashHalo: dash.Halo = layer; break;
				case SpellVfxLayerKind.FireDashEmbers: dash.Embers = layer; break;
				case SpellVfxLayerKind.FireDashSparks: dash.Sparks = layer; break;
			}
		}
		if ( dash.Halo is null && dash.Embers is null && dash.Sparks is null ) return;

		int freeIndex = -1;
		for ( int i = 0; i < _fireDashes.Length; i++ )
		{
			ref FireDashSlot existing = ref _fireDashes[i];
			if ( existing.Target == target )
			{
				if ( existing.Halo is not null && dash.Halo is null ) EndDashAura( target );
				freeIndex = i;
				break;
			}
			if ( !existing.Target.IsValid() && freeIndex < 0 ) freeIndex = i;
		}
		if ( freeIndex < 0 ) return;

		_fireDashes[freeIndex] = dash;
		if ( dash.Halo is not null ) BeginDashAura( target, localAnchor, dash.Halo );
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
			if ( !dash.Target.IsValid() )
			{
				dash = default;
				continue;
			}
			dash.Age += dt;
			bool sampleIsContinuous = false;
			if ( dash.Target.Active )
			{
				Vector3 position = dash.Target.WorldTransform.PointToWorld( dash.LocalAnchor );
				sampleIsContinuous = SampleFireDash( ref dash, position );
			}
			if ( sampleIsContinuous && dash.Age < dash.Duration ) continue;
			if ( dash.Halo is not null ) EndDashAura( dash.Target );
			dash = default;
		}
	}

	private bool SampleFireDash( ref FireDashSlot dash, Vector3 position )
	{
		Vector3 start = dash.PreviousPosition;
		Vector3 delta = position - start;
		float distance = delta.Length;
		if ( distance < 0.01f ) return true;
		if ( distance > DashDiscontinuity || !float.IsFinite( distance ) ) return false;
		dash.PreviousPosition = position;

		SpellVfxDistanceTier tier = EvaluateCulling( start + delta * 0.5f, distance * 0.5f + 36f, out _ );
		if ( tier >= SpellVfxDistanceTier.FarSilhouette ) return true;
		float density = _scalability.GlobalParticleDensity;
		if ( tier == SpellVfxDistanceTier.MidReduced ) density *= 0.45f;
		EmitDashParticles( dash.Embers, _coreParticlePool, start, delta, distance, density, false, ref dash.EmberCredit );
		if ( tier == SpellVfxDistanceTier.NearFull )
			EmitDashParticles( dash.Sparks, _sparkParticlePool, start, delta, distance, density, true, ref dash.SparkCredit );
		return true;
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
}
