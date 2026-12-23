using System;
using System.Threading.Tasks;

namespace Shura;

[Flags]
internal enum TechniqueAudioEvent
{
	None = 0,
	Activation = 1 << 0,
	Preparation = 1 << 1,
	Launch = 1 << 2,
	Impact = 1 << 3,
	Cancelled = 1 << 4,
	End = 1 << 5
}

// A cue keeps its natural length unless a stop event or a maximum duration cuts it short.
// FollowUntil keeps the cue at the moving source until that event, then leaves it at the last position.
internal sealed record TechniqueSound(
	string Sound,
	TechniqueAudioEvent StartOn,
	TechniqueAudioEvent StopOn = TechniqueAudioEvent.None,
	TechniqueAudioEvent? FollowUntil = null,
	float? MaxDuration = null,
	float FadeOut = 0.06f,
	float Volume = 1f,
	float Pitch = 1f );

internal sealed class TechniqueAudioPlayback( IReadOnlyList<TechniqueSound> sounds )
{
	private sealed record Playing( TechniqueSound Settings, SoundHandle Handle, bool FollowsSource );

	private readonly List<Playing> _playing = new();

	internal void Signal( TechniqueAudioEvent phase, Vector3 position )
	{
		for ( var index = _playing.Count - 1; index >= 0; index-- )
		{
			var sound = _playing[index];
			var stop = (sound.Settings.StopOn & phase) != 0;
			var detach = sound.FollowsSource && (sound.Settings.FollowUntil.GetValueOrDefault() & phase) != 0;
			if ( detach )
				sound.Handle.Position = position;
			if ( stop )
				sound.Handle.Stop( sound.Settings.FadeOut );

			if ( stop || !sound.Handle.IsValid || sound.Handle.IsStopped || (detach && sound.Settings.StopOn == TechniqueAudioEvent.None) )
				_playing.RemoveAt( index );
			else if ( detach )
				_playing[index] = sound with { FollowsSource = false };
		}

		foreach ( var sound in sounds )
		{
			if ( (sound.StartOn & phase) == 0 )
				continue;

			var handle = Play( sound, position );
			if ( handle is not null && (sound.FollowUntil.HasValue || sound.StopOn != TechniqueAudioEvent.None) )
				_playing.Add( new( sound, handle, sound.FollowUntil.HasValue ) );
		}
	}

	internal void MoveSource( Vector3 position )
	{
		foreach ( var sound in _playing )
		{
			if ( sound.FollowsSource )
				sound.Handle.Position = position;
		}
	}

	internal static SoundHandle Play( TechniqueSound sound, Vector3 position )
	{
		if ( string.IsNullOrWhiteSpace( sound.Sound ) )
			return null;
		var handle = Sound.Play( sound.Sound, position );
		if ( handle is not null )
		{
			if ( sound.Volume != 1f )
				handle.Volume *= sound.Volume;
			if ( sound.Pitch != 1f )
				handle.Pitch *= sound.Pitch;
			if ( sound.MaxDuration is { } duration )
				_ = StopAfter( handle, duration, sound.FadeOut );
		}
		return handle;
	}

	internal static TechniqueAudioPlayback Create( TechniqueId technique )
	{
		if ( Application.IsDedicatedServer )
			return null;
		var sounds = TechniqueCatalog.Find( (int)technique )?.Audio;
		return sounds is { Count: > 0 } ? new TechniqueAudioPlayback( sounds ) : null;
	}

	internal static void PlayPhase( TechniqueId technique, TechniqueAudioEvent phase, Vector3 position )
	{
		if ( Application.IsDedicatedServer )
			return;
		var sounds = TechniqueCatalog.Find( (int)technique )?.Audio;
		if ( sounds is null )
			return;
		foreach ( var sound in sounds )
		{
			if ( (sound.StartOn & phase) != 0 )
				Play( sound, position );
		}
	}

	private static async Task StopAfter( SoundHandle handle, float duration, float fade )
	{
		duration = MathF.Max( 0f, duration );
		fade = Math.Clamp( fade, 0f, duration );
		await GameTask.DelaySeconds( duration - fade );
		if ( handle.IsValid && !handle.IsStopped )
			handle.Stop( fade );
	}
}
