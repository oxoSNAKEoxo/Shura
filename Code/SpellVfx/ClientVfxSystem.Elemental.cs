using System;
using Sandbox;

namespace SpellVfx;

public sealed partial class ClientVfxSystem
{
	public const int MaxElementalSlots = 96;
	private const int ElementPathCapacity = 40;
	public const int MaxElementParticles = 1536;
	private readonly ElementalSlot[] _elementalSlots = new ElementalSlot[MaxElementalSlots];
	private readonly int[] _activeElementalIndices = new int[MaxElementalSlots];
	private readonly ElementalPathSample[] _elementalPaths = new ElementalPathSample[MaxElementalSlots * ElementPathCapacity];
	private readonly ElementalParticle[] _elementalParticles = new ElementalParticle[MaxElementParticles];
	private int _activeElementalCount;
	private int _elementalParticleCount;
	private int _elementalHandle;

	private readonly record struct ElementalPathSample( Vector3 Position, Vector3 Tip, float Time, float Distance = 0f, float TipDistance = 0f );

	private struct ElementalSlot
	{
		public SpellVfxDefinition Spell;
		public GameObject Source;
		public GameObject Target;
		public int Index;
		public int Handle;
		public ulong LayerMask;
		public SpellVfxPhase Phase;
		public SpellVfxDistanceTier Tier;
		public Vector3 Origin;
		public Vector3 Direction;
		public Vector3 From;
		public Vector3 To;
		public Vector3 PreviousFrom;
		public Vector3 PreviousTo;
		public float Age;
		public float PhaseAge;
		public float Duration;
		public float FlightDuration;
		public float Length;
		public float Opacity;
		public float EmissionCredit;
		public float EndAge;
		public float StopTail;
		public float NextTrailSample;
		public int PathStart;
		public int PathCount;
		public bool HasAnchors;
		public bool BurstEmitted;
		public int WaterMeshIndex;
		public int WaterAuraMeshIndex;
		public int LightningSwordMeshIndex;
		public int ArcaneMeshIndex;
		public int CorruptionMeshIndex;
		public SoundHandle AudioVoice;
		public float NextAudioPulse;
		public float LastAudioMotion;
		public bool DashAudioStarted;
		public bool DashSplashAudioStarted;
	}

	private struct ElementalParticle
	{
		public SpellElementId Element;
		public Vector3 Position;
		public Vector3 Velocity;
		public float Age;
		public float Lifetime;
		public float Size;
		public float Drag;
		public float AccelerationUp;
		public float Alpha;
		public bool Streak;
	}

	private int CountActiveElementalSlots() => _activeElementalCount;

	/// <summary>Starts a presentation-only elemental effect. The caller owns movement and collision.</summary>
	public int BeginElementalVfx( SpellVfxDefinition spell, Vector3 origin, Vector3 direction,
		GameObject source = null, GameObject target = null, Func<string, bool> layerFilter = null )
	{
		if ( Application.IsHeadless || !_poolsInitialized || spell?.Layers is not { Count: > 0 }
			|| spell.Element is not (SpellElementId.Lightning or SpellElementId.Water or SpellElementId.Arcane or SpellElementId.Corruption) ) return 0;
		if ( source.IsValid() && source.Scene != Scene || target.IsValid() && target.Scene != Scene ) return 0;

		ulong mask = 0;
		SpellVfxPhase phase = SpellVfxPhase.Explosion;
		bool first = true;
		bool hasExplosion = false;
		float zoneDuration = 0f;
		float explosionLifetime = 0f;
		float stopTail = 0.28f;
		bool arcane = spell.Element == SpellElementId.Arcane;
		bool corruption = spell.Element == SpellElementId.Corruption;
		bool hasWake = arcane || corruption;
		for ( int i = 0; i < Math.Min( 64, spell.Layers.Count ); i++ )
		{
			SpellVfxLayerDef layer = spell.Layers[i];
			if ( layer is null || !layer.Enabled || (layerFilter is not null && !layerFilter( layer.Id )) ) continue;
			mask |= 1UL << i;
			if ( first || layer.Phase == SpellVfxPhase.Flight ) phase = layer.Phase;
			first = false;
			hasExplosion |= layer.Phase == SpellVfxPhase.Explosion;
			if ( layer.Phase == SpellVfxPhase.Explosion )
				explosionLifetime = MathF.Max( explosionLifetime, layer.DelaySeconds + layer.LifetimeMax );
			if ( layer.Phase == SpellVfxPhase.Zone ) zoneDuration = Math.Max( zoneDuration, layer.EmissionDuration );
			if ( layer.Phase == SpellVfxPhase.Trail )
				stopTail = MathF.Max( stopTail, MathF.Max( layer.TrailLifetimeSeconds, layer.LifetimeMax ) );
			if ( layer.Phase == SpellVfxPhase.Dash && (layer.Kind == SpellVfxLayerKind.ElementSplash || hasWake) )
				stopTail = MathF.Max( stopTail, MathF.Max( layer.TrailLifetimeSeconds, layer.LifetimeMax ) );
		}
		if ( mask == 0 ) return 0;
		if ( phase is SpellVfxPhase.Aura or SpellVfxPhase.Dash or SpellVfxPhase.Trail or SpellVfxPhase.Tether && !source.IsValid() ) return 0;
		if ( phase == SpellVfxPhase.Tether && (!target.IsValid() || target == source) ) return 0;

		float flight = Math.Clamp( spell.FlightDistanceUnits / MathF.Max( 1f, spell.ProjectileSpeedUnits ), 0.06f, 4f );
		bool water = spell.Element == SpellElementId.Water;
		float explosionTail = hasWake ? MathF.Max( 0.33f, explosionLifetime + 0.12f ) : water ? 1.05f : 0.92f;
		float duration = phase switch
		{
			SpellVfxPhase.Flight => flight + (hasExplosion ? explosionTail : 0f),
			SpellVfxPhase.Explosion => explosionTail,
			SpellVfxPhase.Contact => water ? 1.05f : arcane ? 0.48f : corruption ? 0.57f : 0.65f,
			SpellVfxPhase.Zone => (zoneDuration > 0f ? zoneDuration : 3.2f) + 0.45f,
			SpellVfxPhase.Dash => Math.Clamp( spell.DashDurationSeconds, 0.04f, 1f ) + (hasWake ? stopTail + 0.04f : 0.85f),
			_ => float.PositiveInfinity
		};

		for ( int i = 0; i < _elementalSlots.Length; i++ )
		{
			if ( _elementalSlots[i].Spell is not null ) continue;
			_elementalHandle = _elementalHandle % int.MaxValue + 1;
			_elementalSlots[i] = new ElementalSlot
			{
				Spell = spell, Source = source, Target = target, Index = i, Handle = _elementalHandle, LayerMask = mask,
				Phase = phase, Origin = origin, Direction = direction.LengthSquared > 0.001f ? direction.Normal : Vector3.Forward,
				From = origin, To = origin, Duration = duration, FlightDuration = phase == SpellVfxPhase.Flight ? flight : 0f,
				EndAge = float.PositiveInfinity, StopTail = stopTail, Tier = SpellVfxDistanceTier.Culled,
				WaterMeshIndex = -1, WaterAuraMeshIndex = -1, LightningSwordMeshIndex = -1, ArcaneMeshIndex = -1,
				CorruptionMeshIndex = -1,
				LastAudioMotion = float.NegativeInfinity
			};
			BeginElementalAudio( ref _elementalSlots[i] );
			InsertActiveElementalIndex( i );
			return _elementalHandle;
		}
		return 0;
	}

	public void EndElementalVfx( int handle )
	{
		if ( handle <= 0 ) return;
		for ( int i = 0; i < _elementalSlots.Length; i++ )
		{
			ref ElementalSlot slot = ref _elementalSlots[i];
			if ( slot.Handle != handle ) continue;
			slot.EndAge = MathF.Min( slot.EndAge, slot.Age );
			StopElementalAudio( ref slot );
		}
	}

	private static SpellVfxLayerDef ElementLayer( in ElementalSlot slot, SpellVfxLayerKind kind, SpellVfxPhase phase )
	{
		for ( int i = 0; i < Math.Min( 64, slot.Spell.Layers.Count ); i++ )
		{
			if ( (slot.LayerMask & (1UL << i)) == 0 ) continue;
			SpellVfxLayerDef layer = slot.Spell.Layers[i];
			if ( layer.Kind == kind && layer.Phase == phase ) return layer;
		}
		return null;
	}

	private void InsertActiveElementalIndex( int slotIndex )
	{
		int insertPos = _activeElementalCount;
		while ( insertPos > 0 && _activeElementalIndices[insertPos - 1] > slotIndex )
		{
			_activeElementalIndices[insertPos] = _activeElementalIndices[insertPos - 1];
			insertPos--;
		}
		_activeElementalIndices[insertPos] = slotIndex;
		_activeElementalCount++;
	}

	private void RemoveActiveElementalIndexAt( int activePos )
	{
		_activeElementalCount--;
		if ( activePos < _activeElementalCount )
			Array.Copy( _activeElementalIndices, activePos + 1, _activeElementalIndices, activePos, _activeElementalCount - activePos );
	}

	private void ClearElementalVfx()
	{
		Array.Clear( _elementalSlots );
		_activeElementalCount = 0;
		_elementalParticleCount = 0;
	}

	private void SimulateElementalVfx( float dt )
	{
		for ( int i = _elementalParticleCount - 1; i >= 0; i-- )
		{
			ref ElementalParticle p = ref _elementalParticles[i];
			p.Age += dt;
			if ( p.Age >= p.Lifetime )
			{
				p = _elementalParticles[--_elementalParticleCount];
				continue;
			}
			p.Velocity = (p.Velocity + Vector3.Up * (p.AccelerationUp * dt)) / (1f + p.Drag * dt);
			p.Position += p.Velocity * dt;
		}

		for ( int a = _activeElementalCount - 1; a >= 0; a-- )
		{
			int i = _activeElementalIndices[a];
			ref ElementalSlot slot = ref _elementalSlots[i];
			if ( slot.Spell is null )
			{
				RemoveActiveElementalIndexAt( a );
				continue;
			}
			slot.Age += dt;
			float fadeStart = MathF.Min( slot.EndAge, slot.Duration - 0.20f );
			if ( slot.Age >= slot.Duration || slot.Age >= slot.EndAge + slot.StopTail )
			{
				StopElementalAudio( ref slot );
				if ( slot.Spell.Element == SpellElementId.Water )
				{
					ReleaseWaterVolume( ref slot );
					ReleaseWaterAuraSurface( ref slot );
				}
				else if ( slot.Spell.Element == SpellElementId.Arcane ) ReleaseArcaneSurface( ref slot );
				else if ( slot.Spell.Element == SpellElementId.Corruption ) ReleaseCorruptionSurface( ref slot );
				else ReleaseLightningSword( ref slot );
				slot = default;
				RemoveActiveElementalIndexAt( a );
				continue;
			}

			bool arrived = slot.Age < slot.EndAge && slot.FlightDuration > 0f
				&& slot.Age >= slot.FlightDuration && slot.Phase == SpellVfxPhase.Flight
				&& slot.Duration > slot.FlightDuration;
			if ( arrived )
			{
				StopElementalAudio( ref slot );
				slot.Phase = SpellVfxPhase.Explosion;
				slot.EmissionCredit = 0f;
				slot.BurstEmitted = false;
			}
			slot.PhaseAge = slot.Phase == SpellVfxPhase.Explosion ? slot.Age - slot.FlightDuration : slot.Age;
			slot.PreviousFrom = slot.From;
			slot.PreviousTo = slot.To;
			UpdateElementAnchors( ref slot, dt );
			float release = slot.Age - fadeStart;
			// A slash samples the individual ribbon and sprite lifetimes after emission stops.
			bool sampleFade = slot.Phase == SpellVfxPhase.Trail
				|| (slot.Phase == SpellVfxPhase.Dash && (slot.Spell.Element is SpellElementId.Arcane or SpellElementId.Corruption));
			slot.Opacity = sampleFade ? 1f : Math.Clamp( 1f - release / 0.25f, 0f, 1f );
			slot.Length = (slot.To - slot.From).Length;
			if ( arrived ) PlaySpellAudio( slot.Spell.Element, "explosion", slot.To );
			UpdateElementalAudio( ref slot );

			Vector3 center = (slot.From + slot.To) * 0.5f;
			float bounds = slot.Length * 0.5f + 48f;
			if ( slot.Phase == SpellVfxPhase.Zone ) bounds += MathF.Max( slot.Spell.ZoneRadiusUnits, 82f );
			if ( slot.PathCount > 0 )
			{
				Vector3 tail = ElementPathPoint( in slot, 0 ).Position;
				bounds += (tail - center).Length;
			}
			slot.Tier = EvaluateCulling( center, bounds, out _ );
			if ( slot.Spell.Element == SpellElementId.Water )
			{
				if ( slot.Phase == SpellVfxPhase.Aura ) UpdateWaterAuraSurface( ref slot );
				else UpdateWaterVolume( ref slot );
			}
			else if ( slot.Spell.Element == SpellElementId.Arcane ) UpdateArcaneSurface( ref slot );
			else if ( slot.Spell.Element == SpellElementId.Corruption ) UpdateCorruptionSurface( ref slot );
			else UpdateLightningSword( ref slot );
			if ( slot.Tier >= SpellVfxDistanceTier.FarSilhouette || slot.Age >= slot.EndAge ) continue;
			if ( slot.Spell.Element == SpellElementId.Lightning ) EmitLightning( ref slot, dt );
			else if ( slot.Spell.Element == SpellElementId.Arcane ) EmitArcane( ref slot, dt );
			else if ( slot.Spell.Element == SpellElementId.Corruption ) EmitCorruption( ref slot, dt );
			else EmitWater( ref slot, dt );
		}
	}

	private void UpdateElementAnchors( ref ElementalSlot slot, float dt )
	{
		if ( slot.Phase is SpellVfxPhase.Flight or SpellVfxPhase.Explosion )
		{
			float distance = slot.Phase == SpellVfxPhase.Flight
				? slot.Spell.FlightDistanceUnits * Math.Clamp( slot.Age / slot.FlightDuration, 0f, 1f )
				: slot.FlightDuration > 0f ? slot.Spell.FlightDistanceUnits : 0f;
			slot.To = slot.Origin + slot.Direction * distance;
			slot.From = slot.Phase == SpellVfxPhase.Flight ? slot.Origin : slot.To;
			return;
		}
		if ( slot.Phase is SpellVfxPhase.Zone or SpellVfxPhase.Contact ) return;
		if ( !slot.Source.IsValid() || !slot.Source.Active ||
			(slot.Phase == SpellVfxPhase.Tether && (!slot.Target.IsValid() || !slot.Target.Active)) )
		{
			slot.EndAge = MathF.Min( slot.EndAge, slot.Age );
			return;
		}
		if ( slot.Age >= slot.EndAge ) return;
		Transform pose = slot.Source.WorldTransform;
		switch ( slot.Phase )
		{
			case SpellVfxPhase.Aura:
				if ( !slot.HasAnchors ) slot.Direction = slot.Source.Components.Get<SkinnedModelRenderer>().IsValid() ? Vector3.Up : Vector3.Forward;
				bool character = slot.Direction == Vector3.Up;
				slot.From = pose.PointToWorld( character ? Vector3.Up * 12f : new Vector3( -4f, 18.5f, -24f ) );
				slot.To = pose.PointToWorld( character ? Vector3.Up * 64f : new Vector3( -11f, -19f, 24f ) );
				break;
			case SpellVfxPhase.Tether:
				slot.From = pose.PointToWorld( Vector3.Up * 49f );
				slot.To = slot.Target.WorldTransform.PointToWorld( Vector3.Up * 46f );
				break;
			case SpellVfxPhase.Dash:
				if ( slot.HasAnchors && slot.Age - slot.Spell.DashDurationSeconds > 1f / 30f ) return;
				slot.From = pose.PointToWorld( Vector3.Up * 40f );
				slot.To = slot.From;
				break;
			case SpellVfxPhase.Trail:
				slot.From = pose.PointToWorld( new Vector3( -4f, 18.5f, -24f ) );
				slot.To = pose.PointToWorld( new Vector3( -11f, -19f, 24f ) );
				break;
		}
		if ( !slot.HasAnchors )
		{
			slot.PreviousFrom = slot.From;
			slot.PreviousTo = slot.To;
			slot.NextTrailSample = slot.Age;
			slot.HasAnchors = true;
		}
		if ( slot.Phase == SpellVfxPhase.Trail ) RecordElementTrail( ref slot, dt );
		else if ( slot.Phase == SpellVfxPhase.Dash ) RecordElementPath( ref slot );
	}

	private void RecordElementTrail( ref ElementalSlot slot, float dt )
	{
		const float maxGapSquared = 64_000f;
		float travel = MathF.Max( (slot.From - slot.PreviousFrom).LengthSquared, (slot.To - slot.PreviousTo).LengthSquared );
		if ( travel > maxGapSquared )
		{
			slot.PathCount = slot.PathStart = 0;
			slot.NextTrailSample = slot.Age;
			slot.PreviousFrom = slot.From;
			slot.PreviousTo = slot.To;
		}

		float rate = slot.Spell.Element == SpellElementId.Water ? 46.55456f : 50f;
		float interval = 1f / rate;
		float previousAge = slot.Age - dt;
		// Cap catch-up to the samples the ring can hold if the caller advances with a long step.
		slot.NextTrailSample = MathF.Max( slot.NextTrailSample, slot.Age - (ElementPathCapacity - 1) * interval );
		for ( int i = 0; i < ElementPathCapacity && slot.NextTrailSample <= slot.Age; i++ )
		{
			float t = Math.Clamp( (slot.NextTrailSample - previousAge) / dt, 0f, 1f );
			Vector3 from = slot.PreviousFrom + (slot.From - slot.PreviousFrom) * t;
			Vector3 to = slot.PreviousTo + (slot.To - slot.PreviousTo) * t;
			float distance = 0f;
			float tipDistance = 0f;
			if ( slot.PathCount > 0 )
			{
				ElementalPathSample last = ElementPathPoint( in slot, slot.PathCount - 1 );
				distance = last.Distance + ((from + to - last.Position - last.Tip) * 0.5f).Length;
				tipDistance = last.TipDistance + (to - last.Tip).Length;
			}
			AppendElementPath( ref slot, new( from, to, slot.NextTrailSample, distance, tipDistance ) );
			slot.NextTrailSample += interval;
		}
	}

	private void RecordElementPath( ref ElementalSlot slot )
	{
		float distance = 0f;
		if ( slot.PathCount > 0 )
		{
			ElementalPathSample last = ElementPathPoint( in slot, slot.PathCount - 1 );
			float squared = Math.Max( (slot.From - last.Position).LengthSquared, (slot.To - last.Tip).LengthSquared );
			if ( squared < 1f ) return;
			if ( squared > 64_000f )
				slot.PathCount = slot.PathStart = 0;
			else
				distance = last.Distance + MathF.Sqrt( squared );
		}

		AppendElementPath( ref slot, new( slot.From, slot.To, slot.Age, distance ) );
	}

	private void AppendElementPath( ref ElementalSlot slot, ElementalPathSample sample )
	{
		int ring = (slot.PathStart + slot.PathCount) % ElementPathCapacity;
		_elementalPaths[slot.Index * ElementPathCapacity + ring] = sample;
		if ( slot.PathCount < ElementPathCapacity ) slot.PathCount++;
		else slot.PathStart = (slot.PathStart + 1) % ElementPathCapacity;
	}

	private ElementalPathSample ElementPathPoint( in ElementalSlot slot, int i )
		=> _elementalPaths[slot.Index * ElementPathCapacity + (slot.PathStart + i) % ElementPathCapacity];

	private void EmitElementParticle( SpellElementId element, Vector3 position, Vector3 velocity, float lifetime,
		float size, float drag, float accelerationUp, float alpha, bool streak )
	{
		if ( _elementalParticleCount >= _elementalParticles.Length || size <= 0f || lifetime <= 0f ) return;
		_elementalParticles[_elementalParticleCount++] = new ElementalParticle
		{
			Element = element, Position = position, Velocity = velocity, Lifetime = lifetime, Size = size,
			Drag = MathF.Max( 0f, drag ), AccelerationUp = accelerationUp, Alpha = alpha, Streak = streak
		};
	}

	private static float ElementNoise( int seed )
	{
		uint hash = unchecked( (uint)seed * 747796405u + 2891336453u );
		hash = (hash ^ (hash >> 16)) * 2246822519u;
		return (hash & 0x00ffffff) / 16777215f;
	}
}
