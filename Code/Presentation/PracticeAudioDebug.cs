namespace Shura;

internal sealed class PracticeAudioDebug
{
	private const float RefreshInterval = 0.1f;
	private const float HistoryDuration = 3f;
	private const int VisibleCount = 8;

	private readonly List<SoundHandle> _active = new();
	private readonly Dictionary<SoundHandle, Entry> _history = new();
	private TimeUntil _refresh;

	private sealed record Entry( string Asset, float Started, float LastSeen, Vector3 Position, float? Meters );

	internal sealed record Row( string Asset, bool Active, Vector3 Position, float? Meters )
	{
		internal string Status => !Active ? "Récent" : Meters is { } distance ? $"En cours · {distance:0.0} m" : "En cours · 2D";
	}

	internal Row[] Rows { get; private set; } = [];
	internal int Revision { get; private set; }

	internal void Update( CameraComponent camera )
	{
		if ( !TechniqueDebug.ShowAudioActive || !camera.IsValid() )
		{
			_history.Clear();
			if ( Rows.Length > 0 )
				Revision++;
			Rows = [];
			return;
		}

		if ( _refresh > 0f )
			return;
		_refresh = RefreshInterval;

		var now = Time.Now;
		_active.Clear();
		SoundHandle.GetActive( _active );
		foreach ( var sound in _active )
		{
			if ( !sound.IsPlaying || sound.Paused || sound.Volume <= 0f )
				continue;

			var spatial = sound.SpacialBlend > 0f;
			var distance = (sound.Position - camera.WorldPosition).Length;
			if ( spatial && sound.DistanceAttenuation && sound.Distance > 0f && distance > sound.Distance )
				continue;

			_history.TryGetValue( sound, out var previous );
			var asset = previous?.Asset ?? sound.SoundFile?.ResourcePath ?? sound.Name;
			if ( string.IsNullOrWhiteSpace( asset ) )
				asset = "Sans nom";
			_history[sound] = new( asset, previous?.Started ?? now, now, sound.Position,
				spatial ? distance * 0.0254f : null );
		}
		_active.Clear();

		foreach ( var sound in _history.Where( pair => now - pair.Value.LastSeen > HistoryDuration ).Select( pair => pair.Key ).ToArray() )
			_history.Remove( sound );

		var rows = _history.Values
			.OrderByDescending( entry => entry.LastSeen )
			.ThenByDescending( entry => entry.Started )
			// Keep the most recent footstep variant without filling the history as the bot walks.
			.DistinctBy( entry => entry.LastSeen != now && entry.Asset.StartsWith( "sounds/footsteps/", System.StringComparison.Ordinal )
				? null : entry )
			.Take( VisibleCount )
			.Select( entry => new Row( entry.Asset, entry.LastSeen == now, entry.Position, entry.Meters ) )
			.ToArray();

		if ( !Rows.SequenceEqual( rows ) )
			Revision++;
		Rows = rows;
	}
}
