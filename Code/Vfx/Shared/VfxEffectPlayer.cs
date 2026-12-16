using System;

namespace Shura;

/// <summary>Lit une composition déclarative en adaptant les presets VFX existants à un contexte de jeu.</summary>
[Title( "Lecteur de composition VFX" ), Category( "Shura / VFX / Composition" )]
public sealed class VfxEffectPlayer : VfxReviewEffect
{
	/// <summary>Détruit le lecteur lorsque les effets déclenchés ont terminé leur vie. Désactiver pour attendre d'autres événements.</summary>
	[Property] public bool OneShot { get; set; } = true;
	/// <summary>Durée maximale affichée par l'aperçu, en secondes.</summary>
	[Property] public float PreviewDuration { get; set; } = 2f;
	/// <summary>Événement joué dans VFX Review. Vide utilise Activate, ou le premier événement déclaré si Activate est absent.</summary>
	[Property, Group( "Aperçu" )] public string PreviewEventId { get; set; }

	/// <summary>Contexte courant fourni par la technique ou par le scénario de revue.</summary>
	public VfxPlaybackContext Context { get; set; }
	/// <summary>Indique que l'arrêt a été demandé et que seules les survivantes restent à terminer.</summary>
	public bool IsStopping => _stopping;
	private string PreviewEvent => !string.IsNullOrWhiteSpace( PreviewEventId ) ? PreviewEventId
		: GameObject.Children.Select( child => child.Components.Get<VfxEventLayer>( FindMode.EverythingInSelf ) )
			.Where( layer => layer.IsValid() && layer.Effect is not null && !string.IsNullOrWhiteSpace( layer.EventId ) )
			.Select( layer => layer.EventId )
			.FirstOrDefault( eventId => string.Equals( eventId, VfxEvents.Activate, StringComparison.OrdinalIgnoreCase ) )
		?? GameObject.Children.Select( child => child.Components.Get<VfxEventLayer>( FindMode.EverythingInSelf ) )
			.Where( layer => layer.IsValid() && layer.Effect is not null && !string.IsNullOrWhiteSpace( layer.EventId ) )
			.Select( layer => layer.EventId ).FirstOrDefault()
		?? VfxEvents.Activate;

	private sealed class ActiveLayer
	{
		public VfxEventLayer Layer { get; init; }
		public VfxReviewEffect Effect { get; set; }
		public bool Pending { get; set; } = true;
		public bool Stopped { get; set; }
		public float Age { get; set; }
	}

	private readonly List<ActiveLayer> _layers = [];
	private bool _stopping;
	private bool _hasStarted;
	private int _previewFrame;

	protected override void OnEnabled()
	{
		foreach ( var active in _layers )
			if ( active.Effect.IsValid() )
				active.Effect.GameObject.Destroy();
		_layers.Clear();
		_stopping = false;
		_hasStarted = false;
		_previewFrame = 0;
		Context ??= new VfxPlaybackContext
		{
			Scene = Scene,
			Origin = WorldPosition,
			Direction = WorldRotation.Forward,
			ContactPoint = WorldPosition,
			ContactNormal = WorldRotation.Up
		};
		Dispatch( ManualPreview ? PreviewEvent : VfxEvents.Activate );
	}

	/// <summary>Transmet un événement de jeu à la composition. Le contexte courant peut être remplacé au même instant.</summary>
	public void Dispatch( string eventId, VfxPlaybackContext context = null )
	{
		if ( string.IsNullOrWhiteSpace( eventId ) )
			return;
		if ( context is not null )
			Context = context;
		Context ??= new VfxPlaybackContext { Scene = Scene, Origin = WorldPosition, Direction = WorldRotation.Forward };

		for ( var index = _layers.Count - 1; index >= 0; index-- )
		{
			var active = _layers[index];
			if ( string.Equals( active.Layer.StopEventId, eventId, StringComparison.OrdinalIgnoreCase ) )
				Stop( active );
		}

		if ( _stopping )
			return;

		foreach ( var layer in GameObject.Children
			.Select( child => child.Components.Get<VfxEventLayer>( FindMode.EverythingInSelf ) )
			.Where( layer => layer.IsValid() && layer.Enabled && layer.GameObject.Enabled &&
				string.Equals( layer.EventId, eventId, StringComparison.OrdinalIgnoreCase ) ) )
		{
			if ( !layer.AllowRetrigger && _layers.Any( active => active.Layer == layer && !active.Stopped ) )
				continue;
			_layers.Add( new ActiveLayer { Layer = layer } );
		}

		if ( !ManualPreview )
			StartPending();
	}

	protected override void OnUpdate()
	{
		if ( ManualPreview )
			return;
		Advance( Time.Delta );
	}

	private void Advance( float delta )
	{
		StartPending();
		for ( var index = _layers.Count - 1; index >= 0; index-- )
		{
			var active = _layers[index];
			active.Age += delta;
			if ( active.Pending )
				continue;
			if ( !active.Effect.IsValid() || !active.Effect.Enabled )
			{
				_layers.RemoveAt( index );
				continue;
			}

			if ( active.Layer.FollowAttachment )
				active.Effect.WorldTransform = active.Layer.Evaluate( Context );
			if ( !active.Stopped && active.Layer.Duration > 0f && active.Age - active.Layer.Delay >= active.Layer.Duration )
				Stop( active );
		}

		StartPending();
		if ( (_stopping || OneShot && _hasStarted) && _layers.Count == 0 )
			GameObject.Destroy();
	}

	private void StartPending()
	{
		using var scope = Scene.Push();
		foreach ( var active in _layers )
		{
			if ( !active.Pending || active.Age + 0.000001f < active.Layer.Delay )
				continue;
			active.Pending = false;
			if ( active.Stopped || active.Layer.Effect is null )
				continue;
			active.Effect = VfxReviewEffect.Spawn( active.Layer.Effect, active.Layer.Evaluate( Context ), null,
				preview: ManualPreview, name: active.Layer.GameObject.Name );
			if ( active.Effect.IsValid() )
				_hasStarted = true;
		}
	}

	private static void Stop( ActiveLayer active )
	{
		if ( active.Stopped )
			return;
		active.Stopped = true;
		if ( active.Effect.IsValid() )
			active.Effect.StopEmission();
	}

	protected override void OnDisabled() => StopEmission();

	public override void StopEmission()
	{
		_stopping = true;
		foreach ( var active in _layers )
			Stop( active );
	}

	internal override bool IsPreviewReady => ManualPreview && _layers
		.Where( active => active.Effect.IsValid() )
		.All( active => active.Effect.IsPreviewReady );
	internal override int PreviewFrame => _previewFrame;
	internal override int PreviewEndFrame => (int)MathF.Ceiling( MathF.Max( 0f, PreviewDuration ) * PreviewFramesPerSecond );

	internal override void SeekPreview( int frame )
	{
		if ( frame < _previewFrame )
			RestartPreview();
		_previewFrame = Math.Clamp( frame, 0, PreviewEndFrame );
		var age = _previewFrame / (float)PreviewFramesPerSecond;
		foreach ( var active in _layers )
			active.Age = age;
		StartPending();
		foreach ( var active in _layers )
		{
			if ( active.Pending || !active.Effect.IsValid() || !active.Effect.IsPreviewReady )
				continue;
			var layerFrame = Math.Max( 0, _previewFrame - (int)MathF.Round( active.Layer.Delay * PreviewFramesPerSecond ) );
			active.Effect.SeekPreview( layerFrame );
			if ( active.Layer.FollowAttachment )
				active.Effect.WorldTransform = active.Layer.Evaluate( Context );
			if ( !active.Stopped && active.Layer.Duration > 0f && age - active.Layer.Delay >= active.Layer.Duration )
				Stop( active );
		}
	}

	internal override void RestartPreview()
	{
		VfxReviewEffect.SeedPreview( Scene );
		foreach ( var active in _layers )
			if ( active.Effect.IsValid() )
				active.Effect.GameObject.DestroyImmediate();
		_layers.Clear();
		_previewFrame = 0;
		_stopping = false;
		_hasStarted = false;
		Dispatch( PreviewEvent );
		StartPending();
	}
}
