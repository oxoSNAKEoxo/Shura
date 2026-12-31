using System;
using Sandbox;

namespace SpellVfx;

public enum AlterationEffect
{
	InstantHeal,
	ChanneledHeal,
	Densification,
	Purge,
	EquipmentBuff,
	EquipmentDebuff
}

public sealed partial class ClientVfxSystem
{
	private const float AlterationRelease = 0.18f;
	private const float AlterationChannelContactTime = 0.14f;
	private readonly AlterationSlot[] _alterationSlots = new AlterationSlot[32];
	private readonly Material[] _alterationMaterials = new Material[5];
	private int _nextAlterationHandle;
	private int _activeAlterationCount;

	private struct AlterationSlot
	{
		public int Handle;
		public AlterationEffect Effect;
		public GameObject Target;
		public GameObject Caster;
		public Vector3 LocalAnchor;
		public Vector3 LocalAxis;
		public float Age;
		public float Duration;
		public float ReleaseAt;
		public SoundHandle ChannelVoice;
	}

	private void PreloadAlteration()
	{
		_alterationMaterials[0] = Material.Load( "vfx/alteration/materials/heal.vmat" );
		_alterationMaterials[1] = Material.Load( "vfx/alteration/materials/density.vmat" );
		_alterationMaterials[2] = Material.Load( "vfx/alteration/materials/purge.vmat" );
		_alterationMaterials[3] = Material.Load( "vfx/alteration/materials/equipment-buff.vmat" );
		_alterationMaterials[4] = Material.Load( "vfx/alteration/materials/equipment-debuff.vmat" );
	}

	/// <summary>Starts a target-bound visual. Channeling may also show an independent cue on the caster.</summary>
	public int BeginAlteration( AlterationEffect effect, GameObject target, GameObject caster = null,
		float duration = 0f, Vector3? localAnchor = null, Vector3? localAxis = null )
	{
		if ( Application.IsHeadless || !_poolsInitialized || !target.IsValid() || target.Scene != Scene
			|| (caster is not null && (!caster.IsValid() || caster.Scene != Scene))
			|| (uint)effect > (uint)AlterationEffect.EquipmentDebuff ) return 0;

		for ( int i = 0; i < _alterationSlots.Length; i++ )
		{
			if ( _alterationSlots[i].Handle != 0 ) continue;
			_nextAlterationHandle = _nextAlterationHandle == int.MaxValue ? 1 : _nextAlterationHandle + 1;
			bool equipment = effect is AlterationEffect.EquipmentBuff or AlterationEffect.EquipmentDebuff;
			_alterationSlots[i] = new AlterationSlot
			{
				Handle = _nextAlterationHandle,
				Effect = effect,
				Target = target,
				Caster = effect == AlterationEffect.ChanneledHeal && caster != target ? caster : null,
				LocalAnchor = localAnchor ?? (equipment ? Vector3.Zero : Vector3.Up * 34f),
				LocalAxis = localAxis ?? Vector3.Up * 22f,
				Duration = float.IsFinite( duration ) && duration > 0f ? duration : effect switch
				{
					AlterationEffect.InstantHeal => 1f,
					AlterationEffect.Purge => 0.72f,
					AlterationEffect.ChanneledHeal => 3f,
					_ => 4f
				},
				ReleaseAt = float.PositiveInfinity
			};
			_activeAlterationCount++;
			BeginAlterationAudio( ref _alterationSlots[i] );
			return _nextAlterationHandle;
		}
		return 0;
	}

	/// <summary>Releases only this instance, leaving concurrent visuals on the target active.</summary>
	public void EndAlteration( int handle )
	{
		if ( handle <= 0 ) return;
		for ( int i = 0; i < _alterationSlots.Length; i++ )
		{
			ref AlterationSlot slot = ref _alterationSlots[i];
			if ( slot.Handle != handle ) continue;
			slot.ReleaseAt = MathF.Min( slot.Age, slot.ReleaseAt );
			StopSpellAudio( ref slot.ChannelVoice, AlterationRelease );
			return;
		}
	}

	private void ClearAlteration()
	{
		Array.Clear( _alterationSlots );
		_activeAlterationCount = 0;
	}

	private void SimulateAlteration( float dt )
	{
		if ( _activeAlterationCount == 0 ) return;
		for ( int i = 0; i < _alterationSlots.Length; i++ )
		{
			ref AlterationSlot slot = ref _alterationSlots[i];
			if ( slot.Handle == 0 ) continue;
			float previousAge = slot.Age;
			slot.Age += dt;
			if ( slot.Target.IsValid() && (slot.Caster is null || slot.Caster.IsValid())
				&& slot.Age < MathF.Min( slot.Duration, slot.ReleaseAt + AlterationRelease ) )
			{
				if ( slot.Effect == AlterationEffect.ChanneledHeal && slot.Age < slot.ReleaseAt )
				{
					UpdateTrackedAudioPosition( slot.ChannelVoice, AlterationChannelPosition( in slot ) );
					if ( slot.Caster is not null && previousAge < AlterationChannelContactTime && slot.Age >= AlterationChannelContactTime )
						PlaySpellAudio( "alteration", "heal", slot.Target.WorldTransform.PointToWorld( slot.LocalAnchor ) );
				}
				continue;
			}
			StopSpellAudio( ref slot.ChannelVoice, AlterationRelease );
			slot = default;
			_activeAlterationCount--;
		}
	}

	private void BeginAlterationAudio( ref AlterationSlot slot )
	{
		if ( slot.Effect == AlterationEffect.ChanneledHeal )
		{
			Vector3 position = AlterationChannelPosition( in slot );
			PlaySpellAudio( "alteration", "channel-start", position );
			slot.ChannelVoice = PlaySpellAudio( "alteration", "channel-loop", position, fadeIn: AlterationRelease, isLoop: true );
			return;
		}

		string cue = slot.Effect switch
		{
			AlterationEffect.InstantHeal => "heal",
			AlterationEffect.Densification => "densification",
			AlterationEffect.Purge => "purge",
			AlterationEffect.EquipmentBuff => "equipment-buff",
			AlterationEffect.EquipmentDebuff => "equipment-debuff",
			_ => null
		};
		if ( cue is not null )
			PlaySpellAudio( "alteration", cue, slot.Target.WorldTransform.PointToWorld( slot.LocalAnchor ) );
	}

	private static Vector3 AlterationChannelPosition( in AlterationSlot slot )
		=> slot.Caster.IsValid() ? slot.Caster.WorldTransform.PointToWorld( Vector3.Up * 43f )
			: slot.Target.WorldTransform.PointToWorld( slot.LocalAnchor );

	private static int AlterationPalette( AlterationEffect effect )
		=> effect == AlterationEffect.InstantHeal ? 0 : (int)effect - 1;

	private void DrawAlteration( Vector3 camera, Vector3 forward )
	{
		if ( _activeAlterationCount == 0 && _warmupFramesRemaining == 0 ) return;
		for ( int palette = 0; palette < _alterationMaterials.Length; palette++ )
		{
			Material material = _alterationMaterials[palette];
			if ( material is null ) continue;
			int count = 0;
			for ( int i = 0; i < _alterationSlots.Length; i++ )
			{
				ref readonly AlterationSlot slot = ref _alterationSlots[i];
				if ( slot.Handle == 0 || !slot.Target.IsValid() || AlterationPalette( slot.Effect ) != palette ) continue;
				float alpha = Math.Clamp( slot.Age * 14f, 0f, 1f )
					* Math.Clamp( (MathF.Min( slot.Duration, slot.ReleaseAt + AlterationRelease ) - slot.Age ) / AlterationRelease, 0f, 1f );
				Vector3 center = slot.Target.WorldTransform.PointToWorld( slot.LocalAnchor );
				DrawAlterationSubject( in slot, center, alpha, false, camera, forward, ref count );
				if ( slot.Caster.IsValid() )
				{
					Vector3 casterCenter = slot.Caster.WorldTransform.PointToWorld( Vector3.Up * 43f );
					DrawAlterationSubject( in slot, casterCenter, alpha, true, camera, forward, ref count );
				}
			}
			if ( _warmupFramesRemaining > 0 )
				AppendElementBillboard( camera + forward * 120f, 2f, 0.04f, 0.2f, camera, forward, ref count, 0f );
			DrawElementBatch( _elementEnergyVertices, count, material );
		}
	}

	private void DrawAlterationSubject( in AlterationSlot slot, Vector3 center, float alpha, bool caster,
		Vector3 camera, Vector3 forward, ref int count )
	{
		bool equipment = slot.Effect is AlterationEffect.EquipmentBuff or AlterationEffect.EquipmentDebuff;
		float distanceSq = (center - camera).LengthSquared;
		if ( distanceSq > _scalability.MidDistanceUnits * _scalability.MidDistanceUnits ) return;
		int stride = distanceSq > _scalability.NearDistanceUnits * _scalability.NearDistanceUnits ? 2 : 1;
		int motes = Math.Max( 4, (int)((caster || equipment ? 16 : 26) * _scalability.GlobalParticleDensity) );
		float age = slot.Age;
		float normalized = Math.Clamp( age / slot.Duration, 0f, 1f );
		Vector3 halfAxis = Vector3.Zero;
		Vector3 side = Vector3.Right;
		Vector3 up = Vector3.Up;
		if ( equipment )
		{
			halfAxis = slot.Target.WorldTransform.PointToWorld( slot.LocalAnchor + slot.LocalAxis ) - center;
			Vector3 axis = halfAxis.LengthSquared > 0.01f ? halfAxis.Normal : slot.Target.WorldRotation.Up;
			side = Vector3.Cross( axis, MathF.Abs( axis.z ) < 0.92f ? Vector3.Up : Vector3.Right ).Normal;
			up = Vector3.Cross( axis, side ).Normal;
		}
		for ( int i = 0; i < motes; i += stride )
		{
			int seed = unchecked(slot.Handle * 173 + i * 31);
			float spread = LightningRandom( seed + 3 );
			float phase = i / (float)motes;
			float angle = i * 2.399963f + LightningRandom( seed + 9 ) * 0.35f;
			float size = Blend( 1.8f, 5.2f, spread );
			float opacity = alpha;
			Vector3 position;
			switch ( slot.Effect )
			{
				case AlterationEffect.InstantHeal:
				case AlterationEffect.ChanneledHeal:
				{
					bool instant = slot.Effect == AlterationEffect.InstantHeal;
					float lift = instant ? Math.Clamp( normalized * 1.48f - phase * 0.46f, 0f, 1f )
						: WrapAlteration( age * 0.83f + phase );
					opacity *= MathF.Sin( MathF.PI * lift );
					angle += age * (caster ? -4.8f : 2.8f);
					float radius = caster ? Blend( 20f, 10f, lift )
						: Blend( 11f, 21f, MathF.Sin( lift * MathF.PI ) ) * Blend( 0.84f, 1.12f, spread );
					float height = caster ? Blend( 9f, -7f, lift ) : Blend( -27f, 30f, lift );
					position = center + AlterationRadial( angle ) * radius + Vector3.Up * height;
					break;
				}
				case AlterationEffect.Purge:
				{
					float burst = 1f - (1f - normalized) * (1f - normalized);
					float radius = Blend( 7f, Blend( 34f, 52f, spread ), burst );
					float height = (LightningRandom( seed + 13 ) - 0.5f) * Blend( 20f, 44f, burst );
					position = center + AlterationRadial( angle ) * radius + Vector3.Up * height;
					opacity *= 1f - normalized * 0.78f;
					break;
				}
				case AlterationEffect.Densification:
				{
					float impact = Math.Clamp( age / 0.52f, 0f, 1f );
					float radius = Blend( 30f, 12.5f, impact * (2f - impact) ) * Blend( 0.85f, 1.15f, spread );
					float height = Blend( -16f, 22f, LightningRandom( seed + 13 ) );
					float glint = MathF.Pow( MathF.Max( 0f, MathF.Sin( age * 4f + angle ) ), 3f );
					opacity *= Blend( 0.84f, 0.28f + glint * 0.58f, impact );
					position = center + AlterationRadial( angle ) * radius + Vector3.Up * height;
					size *= 1.16f;
					break;
				}
				case AlterationEffect.EquipmentBuff:
				{
					float sweep = WrapAlteration( age * 1.20f + phase );
					float radial = Blend( 1.2f, 3.2f, spread );
					position = center + halfAxis * (sweep * 2f - 1f)
						+ radial * (side * MathF.Cos( angle ) + up * MathF.Sin( angle ));
					opacity *= MathF.Sin( MathF.PI * sweep );
					size *= 0.86f;
					break;
				}
				default:
				{
					float shed = WrapAlteration( age * 1.44f + phase );
					float radial = Blend( 3f, 13f, shed );
					position = center + halfAxis * (spread * 1.9f - 0.95f)
						+ radial * (side * MathF.Cos( angle ) + up * MathF.Sin( angle )) + Vector3.Down * (8f * shed * shed);
					opacity *= MathF.Sin( MathF.PI * shed ) * (1f - shed * 0.6f);
					break;
				}
			}
			float width = slot.Effect == AlterationEffect.Densification ? size * 0.58f : size;
			AppendElementOctagon( _elementEnergyVertices, ref count, position, width, size, opacity,
				0.2f, 0f, camera, forward, rotation: angle );
		}
	}

	private static float WrapAlteration( float phase ) => phase - MathF.Floor( phase );
	private static Vector3 AlterationRadial( float angle ) => new( MathF.Cos( angle ), MathF.Sin( angle ), 0f );
}
