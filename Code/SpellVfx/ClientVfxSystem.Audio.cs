using System;
using System.Collections.Generic;
using Sandbox;

namespace SpellVfx;

public sealed partial class ClientVfxSystem
{
	public const int MaxAudioVoices = 24;

	private struct SpellAudioVoice
	{
		public SoundHandle Handle;
		public Vector3 Position;
		public bool IsLoop;
	}

	private record struct FireZoneAudio( Vector3 Position, float Remaining, SoundHandle FlameLoop, SoundHandle CrackleLoop );

	[Property, Group( "Scalability" ), Range( 8, 64 )]
	public int MaxConcurrentAudioVoices { get; set; } = MaxAudioVoices;

	private readonly List<SpellAudioVoice> _spellAudioVoices = new( MaxAudioVoices );
	private readonly List<FireZoneAudio> _fireZoneAudio = new();
	private readonly List<(SpellElementId Element, Vector3 Position)> _spellAuraStarts = new();
	private bool _spellAudioSuppressed;
	private bool _spellAudioPaused;

	private bool CanPlaySpellAudio => !_spellAudioSuppressed && !_spellAudioPaused
		&& !Application.IsHeadless && !Application.IsDedicatedServer;

	public void SetAudioSuppressed( bool suppressed ) => _spellAudioSuppressed = suppressed;

	public void SetAudioPaused( bool paused )
	{
		_spellAudioPaused = paused;
		for ( int i = 0; i < _spellAudioVoices.Count; i++ )
		{
			SoundHandle voice = _spellAudioVoices[i].Handle;
			if ( IsSpellAudioActive( voice ) ) voice.Paused = paused;
		}
	}

	public void StopAllVfxAudio()
	{
		for ( int i = 0; i < _spellAudioVoices.Count; i++ )
		{
			SoundHandle voice = _spellAudioVoices[i].Handle;
			if ( IsSpellAudioActive( voice ) ) voice.Stop();
		}
		_spellAudioVoices.Clear();
		_spellAuraStarts.Clear();
	}

	private void PruneInactiveAudioVoices()
	{
		for ( int i = _spellAudioVoices.Count - 1; i >= 0; i-- )
		{
			if ( !IsSpellAudioActive( _spellAudioVoices[i].Handle ) )
				_spellAudioVoices.RemoveAt( i );
		}
	}

	private SoundHandle PlaySpellAudio( SpellElementId element, string cue, Vector3 position, float fadeIn = 0f, bool isLoop = false )
	{
		string folder = element switch
		{
			SpellElementId.Fire => "fire",
			SpellElementId.Lightning => "lightning",
			SpellElementId.Water => "water",
			SpellElementId.Arcane => "arcane",
			SpellElementId.Corruption => "corruption",
			_ => null
		};
		return PlaySpellAudio( folder, cue, position, fadeIn, isLoop );
	}

	private SoundHandle PlaySpellAudio( string folder, string cue, Vector3 position, float fadeIn = 0f, bool isLoop = false )
	{
		if ( folder is null || !CanPlaySpellAudio ) return null;

		PruneInactiveAudioVoices();
		int cap = Math.Clamp( MaxConcurrentAudioVoices, 8, 64 );
		if ( _spellAudioVoices.Count >= cap )
		{
			CameraComponent cam = Scene?.Camera;
			int evictIndex = 0;
			if ( cam.IsValid() )
			{
				Vector3 listener = cam.WorldPosition;
				float newDistSq = (position - listener).LengthSquared;
				float maxDistSq = -1f;
				evictIndex = -1;
				for ( int i = 0; i < _spellAudioVoices.Count; i++ )
				{
					float dSq = (_spellAudioVoices[i].Position - listener).LengthSquared;
					if ( dSq > maxDistSq )
					{
						maxDistSq = dSq;
						evictIndex = i;
					}
				}
				if ( evictIndex < 0 || newDistSq >= maxDistSq ) return null;
			}
			SoundHandle evicted = _spellAudioVoices[evictIndex].Handle;
			if ( IsSpellAudioActive( evicted ) ) evicted.Stop( 0.05f );
			_spellAudioVoices.RemoveAt( evictIndex );
		}

		SoundHandle voice = Sound.Play( $"spell_vfx/audio/{folder}/{cue}.sound", position );
		if ( !IsSpellAudioActive( voice ) ) return null;
		if ( fadeIn > 0f ) voice.Fadein = fadeIn;
		_spellAudioVoices.Add( new SpellAudioVoice { Handle = voice, Position = position, IsLoop = isLoop } );
		return voice;
	}

	private void UpdateTrackedAudioPosition( SoundHandle handle, Vector3 position )
	{
		if ( !IsSpellAudioActive( handle ) ) return;
		handle.Position = position;
		for ( int i = 0; i < _spellAudioVoices.Count; i++ )
		{
			if ( _spellAudioVoices[i].Handle == handle )
			{
				SpellAudioVoice v = _spellAudioVoices[i];
				v.Position = position;
				_spellAudioVoices[i] = v;
				return;
			}
		}
	}

	private static bool IsSpellAudioActive( SoundHandle handle ) => handle is { IsValid: true, IsStopped: false };

	private static void StopSpellAudio( ref SoundHandle handle, float fadeOut )
	{
		if ( IsSpellAudioActive( handle ) ) handle.Stop( fadeOut );
		handle = null;
	}

	private void PlaySpellAura( SpellElementId element, Vector3 position )
	{
		if ( !CanPlaySpellAudio ) return;
		foreach ( var start in _spellAuraStarts )
		{
			if ( start.Element == element && (start.Position - position).LengthSquared <= 48f * 48f ) return;
		}
		_spellAuraStarts.Add( (element, position) );
		PlaySpellAudio( element, "aura", position );
	}

	private void BeginFireZoneAudio( Vector3 position, float duration )
	{
		PlaySpellAudio( SpellElementId.Fire, "zone-start", position );
		if ( duration <= 0f ) return;
		var flameLoop = PlaySpellAudio( SpellElementId.Fire, "flame-loop", position, 0.15f, isLoop: true );
		var crackleLoop = PlaySpellAudio( SpellElementId.Fire, "crackle-loop", position, 0.20f, isLoop: true );
		_fireZoneAudio.Add( new( position, duration, flameLoop, crackleLoop ) );
	}

	private void StepSpellAudio( float dt )
	{
		_spellAuraStarts.Clear();
		PruneInactiveAudioVoices();
		for ( int i = _fireZoneAudio.Count - 1; i >= 0; i-- )
		{
			var zone = _fireZoneAudio[i];
			var flameLoop = zone.FlameLoop;
			var crackleLoop = zone.CrackleLoop;
			float remaining = zone.Remaining - dt;
			if ( remaining <= 0f )
			{
				StopSpellAudio( ref flameLoop, 0.40f );
				StopSpellAudio( ref crackleLoop, 0.40f );
				_fireZoneAudio.RemoveAt( i );
				continue;
			}
			if ( CanPlaySpellAudio && !IsSpellAudioActive( flameLoop ) )
				flameLoop = PlaySpellAudio( SpellElementId.Fire, "flame-loop", zone.Position, 0.15f, isLoop: true );
			if ( CanPlaySpellAudio && !IsSpellAudioActive( crackleLoop ) )
				crackleLoop = PlaySpellAudio( SpellElementId.Fire, "crackle-loop", zone.Position, 0.20f, isLoop: true );
			_fireZoneAudio[i] = new( zone.Position, remaining, flameLoop, crackleLoop );
		}
	}

	private void ResetSpellAudio()
	{
		StopAllVfxAudio();
		_fireZoneAudio.Clear();
	}

	private void BeginElementalAudio( ref ElementalSlot slot )
	{
		SpellElementId element = slot.Spell.Element;
		switch ( slot.Phase )
		{
			case SpellVfxPhase.Flight:
				slot.AudioVoice = PlaySpellAudio( element, "projectile", slot.Origin );
				break;
			case SpellVfxPhase.Explosion:
				PlaySpellAudio( element, "explosion", slot.Origin );
				break;
			case SpellVfxPhase.Contact:
				PlaySpellAudio( element, "hit", slot.Origin );
				break;
			case SpellVfxPhase.Zone when element is SpellElementId.Water or SpellElementId.Arcane or SpellElementId.Corruption:
				PlaySpellAudio( element, "zone-start", slot.Origin );
				break;
			case SpellVfxPhase.Aura when element is SpellElementId.Lightning or SpellElementId.Water:
				PlaySpellAura( element, slot.Source.WorldPosition + Vector3.Up * 24f );
				break;
			case SpellVfxPhase.Tether when element is SpellElementId.Water or SpellElementId.Arcane or SpellElementId.Corruption:
				Vector3 center = (slot.Source.WorldPosition + slot.Target.WorldPosition) * 0.5f + Vector3.Up * 47.5f;
				PlaySpellAudio( element, "tether-start", center );
				break;
		}
	}

	private static void StopElementalAudio( ref ElementalSlot slot )
	{
		// Let dash one-shots ring out their full decaying tail instead of cutting them off.
		if ( slot.Phase == SpellVfxPhase.Dash )
		{
			slot.AudioVoice = null;
			return;
		}
		float fade = slot.Phase switch
		{
			SpellVfxPhase.Flight => 0.06f,
			SpellVfxPhase.Zone => 0.40f,
			SpellVfxPhase.Tether => 0.35f,
			SpellVfxPhase.Aura => 0.30f,
			_ => 0.10f
		};
		StopSpellAudio( ref slot.AudioVoice, fade );
	}

	private void UpdateElementalAudio( ref ElementalSlot slot )
	{
		if ( slot.Age >= slot.EndAge )
		{
			StopElementalAudio( ref slot );
			return;
		}

		SpellElementId element = slot.Spell.Element;
		switch ( slot.Phase )
		{
			case SpellVfxPhase.Flight:
				if ( IsSpellAudioActive( slot.AudioVoice ) ) slot.AudioVoice.Position = slot.To;
				break;
			case SpellVfxPhase.Aura when element is SpellElementId.Lightning or SpellElementId.Water:
				if ( !slot.Source.IsValid() ) break;
				Vector3 auraCenter = slot.Source.WorldPosition + Vector3.Up * 32f;
				if ( !HasNearbyElementalAuraLoop( slot.Index, element, auraCenter ) )
					UpdateSpellLoop( ref slot.AudioVoice, element, "aura-loop", auraCenter );
				else
					StopSpellAudio( ref slot.AudioVoice, 0.15f );
				break;
			case SpellVfxPhase.Zone when element == SpellElementId.Lightning:
				if ( slot.Age >= slot.Duration - 0.45f )
				{
					StopElementalAudio( ref slot );
					break;
				}
				UpdateSpellLoop( ref slot.AudioVoice, element, "zone-loop", slot.Origin );
				UpdateLightningZoneAudio( ref slot );
				break;
			case SpellVfxPhase.Tether when element is SpellElementId.Lightning or SpellElementId.Water:
				Vector3 mid = (slot.From + slot.To) * 0.5f;
				if ( element == SpellElementId.Water )
				{
					UpdateSpellLoop( ref slot.AudioVoice, element, "tether-loop", mid );
				}
				else
				{
					UpdateSpellLoop( ref slot.AudioVoice, element, "aura-loop", mid );
					UpdateLightningTetherAudio( ref slot );
				}
				break;
			case SpellVfxPhase.Dash:
				UpdateElementalDashAudio( ref slot );
				break;
			case SpellVfxPhase.Trail:
				float motion = MathF.Max( (slot.From - slot.PreviousFrom).LengthSquared, (slot.To - slot.PreviousTo).LengthSquared );
				if ( motion < 1f ) break;
				if ( slot.Age - slot.LastAudioMotion >= 0.16f ) PlaySpellAudio( element, "trail", (slot.From + slot.To) * 0.5f );
				slot.LastAudioMotion = slot.Age;
				break;
		}
	}

	private bool HasNearbyElementalAuraLoop( int selfIndex, SpellElementId element, Vector3 position )
	{
		for ( int i = 0; i < _elementalSlots.Length; i++ )
		{
			if ( i == selfIndex ) continue;
			ref readonly ElementalSlot other = ref _elementalSlots[i];
			if ( other.Spell?.Element != element || other.Phase != SpellVfxPhase.Aura || !IsSpellAudioActive( other.AudioVoice ) )
				continue;
			if ( other.Source.IsValid() && (other.Source.WorldPosition + Vector3.Up * 32f - position).LengthSquared <= 48f * 48f )
				return true;
		}
		return false;
	}

	private void UpdateSpellLoop( ref SoundHandle voice, SpellElementId element, string cue, Vector3 position )
	{
		if ( IsSpellAudioActive( voice ) ) UpdateTrackedAudioPosition( voice, position );
		else if ( CanPlaySpellAudio ) voice = PlaySpellAudio( element, cue, position, 0.10f, isLoop: true );
	}

	private void UpdateLightningZoneAudio( ref ElementalSlot slot )
	{
		if ( ElementLayer( in slot, SpellVfxLayerKind.ElementMain, SpellVfxPhase.Zone ) is null
			&& ElementLayer( in slot, SpellVfxLayerKind.ElementDetail, SpellVfxPhase.Zone ) is null ) return;
		int cycle = (int)(slot.Age / LightningZoneSalvoInterval);
		int seed = slot.Index * 163 + cycle * 67;
		float start = cycle * LightningZoneSalvoInterval + LightningRandom( seed + 43 ) * 0.032f;
		if ( slot.NextAudioPulse > slot.Age || slot.Age < start ) return;
		slot.NextAudioPulse = (cycle + 1) * LightningZoneSalvoInterval;
		float angle = MathF.Tau * LightningRandom( seed + 31 );
		float radius = Math.Clamp( slot.Spell.ZoneRadiusUnits, 20f, 180f );
		float spread = radius * Blend( 0.14f, 0.49f, LightningRandom( seed + 53 ) );
		var position = slot.Origin + new Vector3( MathF.Cos( angle ) * spread, MathF.Sin( angle ) * spread, 12f );
		PlaySpellAudio( SpellElementId.Lightning, "zone-pulse", position );
	}

	private void UpdateLightningTetherAudio( ref ElementalSlot slot )
	{
		if ( slot.Length <= 2f ) return;
		float cycle = slot.Age * LightningTetherPulseRate;
		float progress = cycle % 1f;
		if ( slot.Age >= slot.NextAudioPulse )
		{
			// Fire overlapping one-shots independently so previous pulse tails finish naturally.
			slot.NextAudioPulse = (MathF.Floor( cycle ) + 1.5f) / LightningTetherPulseRate;
			PlaySpellAudio( SpellElementId.Lightning, "tether-pulse", Vector3.Lerp( slot.From, slot.To, progress ) );
		}
	}

	private void UpdateElementalDashAudio( ref ElementalSlot slot )
	{
		if ( slot.Age > slot.Spell.DashDurationSeconds + 1f / 30f ) return;
		if ( !slot.DashAudioStarted && (slot.To - slot.PreviousTo).LengthSquared >= 1f )
		{
			slot.DashAudioStarted = true;
			slot.AudioVoice = PlaySpellAudio( slot.Spell.Element, "dash", slot.To );
		}
		if ( IsSpellAudioActive( slot.AudioVoice ) ) slot.AudioVoice.Position = slot.To;

		if ( slot.Spell.Element != SpellElementId.Water || slot.DashSplashAudioStarted || slot.PathCount < 2 ) return;
		var layer = ElementLayer( in slot, SpellVfxLayerKind.ElementSplash, SpellVfxPhase.Dash );
		if ( layer is null ) return;
		float spacing = WaterDashSplashSpacing( layer );
		var previous = ElementPathPoint( in slot, slot.PathCount - 2 );
		var last = ElementPathPoint( in slot, slot.PathCount - 1 );
		if ( previous.Distance >= spacing || last.Distance < spacing ) return;
		slot.DashSplashAudioStarted = true;
		float t = (spacing - previous.Distance) / (last.Distance - previous.Distance);
		PlaySpellAudio( SpellElementId.Water, "dash-splash", Vector3.Lerp( previous.Position, last.Position, t ) );
	}
}
