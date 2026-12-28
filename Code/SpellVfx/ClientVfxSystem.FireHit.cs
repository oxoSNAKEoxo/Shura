using System;
using Sandbox;

namespace SpellVfx;

public sealed partial class ClientVfxSystem
{
	public const string FireHitDefinitionPath = "spell_vfx/spells/fire-hit.svfx";
	private const int FireHitSequence = -2;

	// Evenly sampled from the compact Shura fire-hit's own curves.
	private static readonly float[] FireHitFlameSize =
		[0f, .351f, .792f, 1.188f, 1.253f, 1.308f, 1.372f, 1.413f, 1.448f, 1.478f, 1.503f, 1.530f, 1.545f, 1.557f, 1.568f, 1.573f, 1.575f];
	private static readonly float[] FireHitFlashSize =
		[0f, .263f, .448f, .599f, .676f, .732f, .793f, .847f, .890f, .918f, .941f, .950f, .800f, .592f, .383f, .209f, 0f];

	/// <summary>Plays only the contact layers of a cached definition at the point of impact.</summary>
	public void TriggerContactImpactFromDefinition( SpellVfxDefinition spell, Vector3 position, Func<string, bool> isLayerEnabled = null )
	{
		if ( Application.IsHeadless || !_poolsInitialized || spell?.Layers is null ) return;
		SpellVfxDistanceTier tier = EvaluateCulling( position, DefaultBoundsRadius, out _ );
		if ( tier == SpellVfxDistanceTier.Culled ) return;

		float scale = MathF.Max( 0.1f, spell.ImpactScale );
		bool emitted = false;
		foreach ( SpellVfxLayerDef layer in spell.Layers )
		{
			if ( layer is null || !layer.Enabled || layer.Phase != SpellVfxPhase.Contact ) continue;
			if ( isLayerEnabled is not null && !isLayerEnabled( layer.Id ) ) continue;
			TriggerSingleLayerInternal( layer, position, Vector3.Forward, scale, tier );
			emitted = true;
		}
		if ( emitted )
			PlaySpellAudio( spell.Element, "hit", position );
	}

	private void EmitFireHitLayer( SpellVfxLayerDef layer, Vector3 position, SpellVfxDistanceTier tier, float scale )
	{
		if ( layer.BurstCount <= 0 ) return;
		bool flash = layer.Kind == SpellVfxLayerKind.FireHitFlash;
		bool spark = layer.Kind == SpellVfxLayerKind.FireHitSparks;
		ParticleEffect pool = flash ? _coreParticlePool : spark ? _sparkParticlePool : _flameParticlePool;
		if ( !pool.IsValid() ) return;

		int count = flash ? 1 : ComputeCulledParticleCount( tier, layer.BurstCount, allowSmoke: false, allowFarFlash: false, isSmoke: false );
		Vector3 curlOffset = spark && count > 0
			? new Vector3( 0.65f, 0.125f, 0.37f ) * SampleRange( 0f, 4096f )
			: Vector3.Zero;

		for ( int i = 0; i < count && pool.ParticleCount < pool.MaxParticles; i++ )
		{
			float life = Math.Clamp( SampleRange( layer.LifetimeMin, layer.LifetimeMax ), 0.01f, 1f );
			float width = (flash ? layer.SizeMin : SampleRange( layer.SizeMin, layer.SizeMax )) * scale;
			float height = flash ? layer.SizeMax * scale : SampleRange( Blend( layer.SizeMin, layer.SizeMax, 10f / 21f ), layer.SizeMax ) * scale;
			Vector3 vel = flash ? Vector3.Zero : SampleSphereDirection() * (SampleRange( layer.SpeedMin, layer.SpeedMax ) * scale);
			if ( spark && UseGpuParticles )
			{
				float drag = MathF.Max( 0f, SampleRange( layer.DragMin, layer.DragMax ) );
				EnqueueGpuSpark( new GpuSparkParticle
				{
					PositionAndAge = new Vector4( position.x, position.y, position.z, 0f ),
					VelocityAndLife = new Vector4( vel.x, vel.y, vel.z, life ),
					OriginAndSeed = new Vector4( position.x, position.y, position.z, (float)_rng.NextDouble() ),
					CurlAndScale = new Vector4( curlOffset.x, curlOffset.y, curlOffset.z, scale ),
					SizeAndAlpha = new Vector4( width, width * SparkLengthLut[0], 0f, 1f ),
					Params = new Vector4( drag, width, 0f, layer.GravityDown * scale ),
					Extra = new Vector4( SparkModeFireHit, layer.CurlStrength * scale, 0f, 0f )
				} );
				continue;
			}
			Particle p = pool.Emit( position, i / (float)Math.Max( 1, count - 1 ) );
			p.Sequence = FireHitSequence;
			p.StartPosition = position;
			p.Velocity = vel;
			p.DeathTime = p.BornTime + life;
			p.HitTime = 0f;
			p.HitPos = new Vector3( life, width, spark ? MathF.Max( 0f, SampleRange( layer.DragMin, layer.DragMax ) ) : height );
			p.HitNormal = new Vector3( SampleRange( 0f, 1f ), layer.GravityDown * scale, layer.CurlStrength * scale );
			p.Color = new Color( curlOffset.x, curlOffset.y, curlOffset.z, scale );
			p.Angles = new Angles( 0f, 0f, SampleRange( 0f, 360f ) );
			p.Alpha = 0f;
		}
	}

	private static bool StepFireHitAge( Particle p, out float age01, out float step )
	{
		// Native pool lifetimes vary by pool. Hold the authored age independently.
		step = p.Age;
		float elapsed = p.HitTime + step;
		p.HitTime = elapsed;
		p.Age = 0f;
		float life = p.HitPos.x;
		age01 = Math.Clamp( elapsed / life, 0f, 1f );
		return !RetireExpiredParticle( p, life, elapsed );
	}

	private static void ApplyFireHitFlameStep( Particle p )
	{
		if ( !StepFireHitAge( p, out float age, out _ ) ) return;
		float size = SampleLut( FireHitFlameSize, age );
		p.Size = new Vector3( p.HitPos.y * size, p.HitPos.z * size, 1f );
		float crest = MathF.Sin( MathF.PI * age );
		p.Alpha = crest * crest * 0.72f;
	}

	private static void ApplyFireHitFlashStep( Particle p )
	{
		if ( !StepFireHitAge( p, out float age, out _ ) ) return;
		float size = SampleLut( FireHitFlashSize, age );
		p.Size = new Vector3( p.HitPos.y * size, p.HitPos.z * size, 1f );
		p.Alpha = MathF.Min( 1f, SampleLut( SparkOpacityLut, age ) * 0.9f );
	}

	private static void ApplyFireHitSparkStep( Particle p )
	{
		if ( !StepFireHitAge( p, out float age, out float step ) ) return;
		if ( step > 0f )
		{
			Vector3 local = (p.Position - p.StartPosition) / (InchesPerCm * p.Color.a);
			local.y = -local.y;
			Vector3 curl = SpellVfxCurlField.Sample( local, new Vector3( p.Color.r, p.Color.g, p.Color.b ), 22f, Vector3.Forward, p.HitTime );
			curl.y = -curl.y;
			Vector3 acceleration = Vector3.Down * p.HitNormal.y + curl * p.HitNormal.z;
			p.Velocity = (p.Velocity + acceleration * step) / (1f + p.HitPos.z * step);
		}
		p.Size = new Vector3( p.HitPos.y * (1f - 0.5f * age), p.HitPos.y * SampleLut( SparkLengthLut, age ), 1f );
		p.Alpha = SampleLut( SparkOpacityLut, age ) * 1.65f;
	}
}
