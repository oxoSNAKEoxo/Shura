using System;
using Sandbox;

namespace SpellVfx;

public sealed partial class ClientVfxSystem
{
	public const string FireTetherDefinitionPath = "spell_vfx/spells/fire-tether.svfx";
	private const int FireTetherEmberSequence = -6;
	private const int MaxFireTethers = 16;
	private const int MaxTetherSegments = 28;
	private readonly FireTetherSlot[] _fireTethers = new FireTetherSlot[MaxFireTethers];

	private struct FireTetherSlot
	{
		public GameObject Source;
		public GameObject Target;
		public Vector3 SourceAnchor;
		public Vector3 TargetAnchor;
		public Vector3 Start;
		public Vector3 End;
		public Vector3 Lateral;
		public Vector3 Bow;
		public SpellVfxLayerDef Ribbon;
		public SpellVfxLayerDef Flames;
		public SpellVfxLayerDef Embers;
		public SpellVfxDistanceTier Tier;
		public float Age;
		public float Length;
		public float Opacity;
		public float EmberCredit;
		public bool Active;
		public bool HasSpan;
		public SoundHandle Audio;
		public SoundHandle CrackleAudio;
	}

	/// <summary>Starts a client-side directional link. Offsets are in each endpoint's local space.</summary>
	public bool AttachFireTether( GameObject source, Vector3 sourceAnchor, GameObject target, Vector3 targetAnchor,
		SpellVfxDefinition spell, Func<string, bool> isLayerEnabled = null )
	{
		if ( Application.IsHeadless || !_poolsInitialized || !source.IsValid() || !target.IsValid() || source == target
			|| source.Scene != Scene || target.Scene != Scene || spell?.IsTether != true )
			return false;

		FireTetherSlot tether = new()
		{
			Source = source, Target = target, SourceAnchor = sourceAnchor, TargetAnchor = targetAnchor,
			Active = true, Tier = SpellVfxDistanceTier.Culled
		};
		foreach ( SpellVfxLayerDef layer in spell.Layers )
		{
			if ( layer is null || !layer.Enabled || (isLayerEnabled is not null && !isLayerEnabled( layer.Id )) ) continue;
			switch ( layer.Kind )
			{
				case SpellVfxLayerKind.FireTetherRibbon: tether.Ribbon = layer; break;
				case SpellVfxLayerKind.FireTetherFlames: tether.Flames = layer; break;
				case SpellVfxLayerKind.FireTetherEmbers: tether.Embers = layer; break;
			}
		}
		if ( tether.Ribbon is null && tether.Flames is null && tether.Embers is null ) return false;

		int freeIndex = -1;
		for ( int i = 0; i < _fireTethers.Length; i++ )
		{
			ref FireTetherSlot existing = ref _fireTethers[i];
			if ( existing.Source == source && existing.Target == target )
			{
				freeIndex = i;
				break;
			}
			if ( !existing.Active && existing.Opacity <= 0f && freeIndex < 0 ) freeIndex = i;
		}
		if ( freeIndex < 0 ) return false;
		bool isNew = !_fireTethers[freeIndex].Active;
		StopSpellAudio( ref _fireTethers[freeIndex].Audio, 0.15f );
		StopSpellAudio( ref _fireTethers[freeIndex].CrackleAudio, 0.15f );
		_fireTethers[freeIndex] = tether;
		if ( isNew )
		{
			Vector3 start = source.WorldTransform.PointToWorld( sourceAnchor );
			Vector3 end = target.WorldTransform.PointToWorld( targetAnchor );
			PlaySpellAudio( SpellElementId.Fire, "tether-start", (start + end) * 0.5f );
		}
		return true;
	}

	public void DetachFireTether( GameObject source, GameObject target )
	{
		if ( !source.IsValid() || !target.IsValid() ) return;
		for ( int i = 0; i < _fireTethers.Length; i++ )
		{
			ref FireTetherSlot tether = ref _fireTethers[i];
			if ( tether.Source == source && tether.Target == target )
			{
				tether.Active = false;
				StopSpellAudio( ref tether.Audio, 0.35f );
				StopSpellAudio( ref tether.CrackleAudio, 0.35f );
			}
		}
	}

	private void SimulateFireTethers( float dt )
	{
		for ( int i = 0; i < _fireTethers.Length; i++ )
		{
			ref FireTetherSlot tether = ref _fireTethers[i];
			if ( !tether.Active && tether.Opacity <= 0f ) continue;

			tether.Age += dt;
			tether.Active = tether.Active && tether.Source.IsValid() && tether.Source.Active && tether.Target.IsValid() && tether.Target.Active;
			if ( !tether.Active )
			{
				StopSpellAudio( ref tether.Audio, 0.35f );
				StopSpellAudio( ref tether.CrackleAudio, 0.35f );
			}
			float fadeOut = Math.Clamp( tether.Ribbon?.TrailLifetimeSeconds ?? 0.20f, 0.06f, 0.8f );
			tether.Opacity = Math.Clamp( tether.Opacity + dt * (tether.Active ? 10f : -1f / fadeOut), 0f, 1f );
			if ( !tether.Active && tether.Opacity <= 0f )
			{
				tether = default;
				continue;
			}

			Vector3 previousStart = tether.Start;
			Vector3 previousEnd = tether.End;
			Vector3 previousBow = tether.Bow;
			bool interpolate = tether.HasSpan;
			if ( tether.Active )
			{
				tether.Start = tether.Source.WorldTransform.PointToWorld( tether.SourceAnchor );
				tether.End = tether.Target.WorldTransform.PointToWorld( tether.TargetAnchor );
				Vector3 span = tether.End - tether.Start;
				tether.Length = span.Length;
				tether.HasSpan = float.IsFinite( tether.Length ) && tether.Length >= 4f;
				if ( !tether.HasSpan )
				{
					tether.Tier = SpellVfxDistanceTier.Culled;
					tether.EmberCredit = 0f;
					continue;
				}

				Vector3 axis = span / tether.Length;
				tether.Lateral = Vector3.Cross( axis, Vector3.Up ).Normal;
				if ( tether.Lateral.LengthSquared < 0.01f )
					tether.Lateral = Vector3.Cross( axis, Vector3.Forward ).Normal;
				Vector3 midpointMove = ((tether.Start - previousStart) + (tether.End - previousEnd)) * 0.5f;
				interpolate &= (tether.Start - previousStart).LengthSquared < 6400f && (tether.End - previousEnd).LengthSquared < 6400f;
				float lag = interpolate ? -Vector3.Dot( midpointMove, tether.Lateral ) / MathF.Max( dt, 0.001f ) : 0f;
				Vector3 desiredBow = Vector3.Down * MathF.Min( tether.Length * 0.064f, 15f )
					+ tether.Lateral * Math.Clamp( lag * 0.12f, -12f, 12f );
				tether.Bow = interpolate
					? tether.Bow + (desiredBow - tether.Bow) * (1f - MathF.Exp( -dt / 0.13f ))
					: desiredBow;
			}
			if ( !tether.HasSpan ) continue;

			Vector3 center = (tether.Start + tether.End) * 0.5f;
			if ( tether.Active )
			{
				UpdateSpellLoop( ref tether.Audio, SpellElementId.Fire, "flame-loop", center );
				UpdateSpellLoop( ref tether.CrackleAudio, SpellElementId.Fire, "crackle-loop", center );
			}
			tether.Tier = EvaluateCulling( center, tether.Length * 0.5f + 32f, out _ );
			if ( tether.Active && tether.Tier < SpellVfxDistanceTier.FarSilhouette )
				EmitFireTetherEmbers( ref tether, previousStart, previousEnd, previousBow, interpolate, dt );
		}
	}

	private static Vector3 SampleFireTether( in FireTetherSlot tether, float t )
	{
		float profile = MathF.Sin( MathF.PI * t );
		float ripple = MathF.Sin( t * 9f - tether.Age * 3.8f ) * MathF.Min( tether.Length * 0.017f, 4f );
		return tether.Start + (tether.End - tether.Start) * t + (tether.Bow + tether.Lateral * ripple) * profile;
	}

	private static Vector3 FireTetherTangent( in FireTetherSlot tether, float t )
		=> (SampleFireTether( in tether, MathF.Min( 1f, t + 0.012f ) ) -
			SampleFireTether( in tether, MathF.Max( 0f, t - 0.012f ) )).Normal;

	private void EmitFireTetherEmbers( ref FireTetherSlot tether, Vector3 previousStart, Vector3 previousEnd,
		Vector3 previousBow, bool interpolate, float dt )
	{
		SpellVfxLayerDef layer = tether.Embers;
		if ( layer is null || layer.EmissionRate <= 0f || !_coreParticlePool.IsValid() ) return;

		float density = Math.Clamp( tether.Length / 140f, 0.10f, 1.45f ) * _scalability.GlobalParticleDensity;
		if ( tether.Tier == SpellVfxDistanceTier.MidReduced ) density *= 0.38f;
		tether.EmberCredit += layer.EmissionRate * density * dt;
		int count = (int)tether.EmberCredit;
		tether.EmberCredit -= count;
		for ( int i = 0; i < count && _coreParticlePool.ParticleCount < _coreParticlePool.MaxParticles; i++ )
		{
			float along = SampleRange( 0.03f, 0.97f );
			Vector3 position = SampleFireTether( in tether, along );
			if ( interpolate )
			{
				Vector3 motion = (tether.Start - previousStart) * (1f - along) + (tether.End - previousEnd) * along
					+ (tether.Bow - previousBow) * MathF.Sin( along * MathF.PI );
				position -= motion * SampleRange( 0f, 1f );
			}
			Vector3 tangent = FireTetherTangent( in tether, along );
			Vector3 radialUp = Vector3.Cross( tether.Lateral, tangent ).Normal;
			float angle = SampleRange( 0f, MathF.Tau );
			Vector3 radial = tether.Lateral * MathF.Cos( angle ) + radialUp * MathF.Sin( angle );
			position += radial * SampleRange( layer.SpawnRadiusMin, layer.SpawnRadiusMax );
			Vector3 velocity = (radial + tangent * 0.33f) * SampleRange( layer.SpeedMin, layer.SpeedMax );
			float life = Math.Clamp( SampleRange( layer.LifetimeMin, layer.LifetimeMax ), 0.04f, 1f );
			float size = MathF.Max( 0.04f, SampleRange( layer.SizeMin, layer.SizeMax ) );
			EmitMovingFireParticle( layer, _coreParticlePool, position, velocity, life, size, FireTetherEmberSequence );
		}
	}
}
