using System;

namespace Shura;

internal enum CombatFeedbackKind
{
	Damage, Heal, Defense, Control, Boost
}

[Alias( "Shura.PracticeCombatFeedback" )]
public sealed class CombatFeedback : Component
{
	private const float NoticeDuration = 1.25f;
	private const float FlashDuration = 0.18f;
	private const int NoticeLimit = 4;

	internal sealed record Notice( string Label, CombatFeedbackKind Kind, TextRenderer Text, float StartedAt );

	private readonly List<Notice> _notices = new();
	private TextRenderer _statusLabel;
	private PlayerController _player;
	private CombatStatusEffects _effects;
	private TimeUntil _damageFlash;
	private Color? _tintBeforeFlash;

	internal IReadOnlyList<Notice> Notices => _notices;
	internal int Revision { get; private set; }

	protected override void OnStart()
	{
		_player = Components.Get<PlayerController>();
		_effects = Components.Get<CombatStatusEffects>();
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	internal void Report( string label, CombatFeedbackKind kind )
	{
		if ( Application.IsDedicatedServer )
			return;

		if ( _notices.Count >= NoticeLimit )
			RemoveNotice( _notices.Count - 1 );

		var text = CreateText( label, FeedbackColor( kind ), TextScale( WorldPosition + Vector3.Up * 87f ) );
		_notices.Insert( 0, new Notice( label, kind, text, Time.Now ) );
		Revision++;

		if ( kind == CombatFeedbackKind.Damage )
			_damageFlash = FlashDuration;
	}

	protected override void OnUpdate()
	{
		if ( !_player.IsValid() || !_effects.IsValid() )
			return;

		var head = WorldPosition + Vector3.Up * (_player.CurrentHeight + 7f);
		var scale = TextScale( head );
		var spacing = MathF.Max( 4.5f, scale * 34f );
		var camera = Scene.Camera;
		var hidden = Components.Get<TechniqueActions>()?.Camouflaged == true ||
			(camera.IsValid() && TechniqueObject.Obscures( Scene, camera.WorldPosition, head ));
		UpdateStatus( head, scale * 0.73f );
		if ( hidden && _statusLabel.IsValid() )
			_statusLabel.Enabled = false;

		for ( var index = _notices.Count - 1; index >= 0; index-- )
		{
			var notice = _notices[index];
			var age = Time.Now - notice.StartedAt;
			if ( age >= NoticeDuration )
			{
				RemoveNotice( index );
				continue;
			}

			notice.Text.Scale = scale;
			notice.Text.Enabled = !hidden;
			notice.Text.WorldPosition = head + Vector3.Up * (spacing * (index + 1) + age * scale * 13f);
		}

		UpdateDamageFlash();
	}

	private float TextScale( Vector3 position )
	{
		var camera = Scene.Camera;
		return camera.IsValid() ? Math.Clamp( (camera.WorldPosition - position).Length / 610f, 0.07f, 2.4f ) : 0.4f;
	}

	private void UpdateStatus( Vector3 head, float scale )
	{
		var description = _effects.Describe();
		var bot = Components.Get<PracticeTrainingBot>();
		if ( bot.IsValid() )
			description = string.IsNullOrEmpty( description ) ? bot.Label : $"{bot.Label} · {description}";

		if ( string.IsNullOrEmpty( description ) )
		{
			if ( _statusLabel.IsValid() )
				_statusLabel.Enabled = false;
			return;
		}

		if ( !_statusLabel.IsValid() )
			_statusLabel = CreateText( description, new Color( 0.96f, 0.94f, 0.7f ), scale );

		_statusLabel.WorldPosition = head;
		_statusLabel.Scale = scale;
		_statusLabel.Enabled = true;
		if ( _statusLabel.Text != description )
			_statusLabel.Text = description;
	}

	private void UpdateDamageFlash()
	{
		var renderer = _player.Renderer;
		if ( !renderer.IsValid() )
			return;

		if ( _damageFlash > 0f )
		{
			_tintBeforeFlash ??= renderer.Tint;
			renderer.Tint = _tintBeforeFlash.Value.LerpTo( new Color( 1f, 0.1f, 0.23f ), 0.8f * _damageFlash / FlashDuration );
		}
		else if ( _tintBeforeFlash is { } original )
		{
			renderer.Tint = original;
			_tintBeforeFlash = null;
		}
	}

	private TextRenderer CreateText( string label, Color color, float scale )
	{
		var obj = Scene.CreateObject( false );
		obj.Name = "Indication de combat";
		obj.NetworkMode = NetworkMode.Never;
		obj.WorldPosition = WorldPosition + Vector3.Up * 87f;
		var text = obj.Components.Create<TextRenderer>();
		text.Text = label;
		text.Scale = scale;
		text.Color = color;
		text.FontFamily = "Roboto";
		text.FontSize = 32;
		text.FontWeight = 700;
		text.HorizontalAlignment = TextRenderer.HAlignment.Center;
		text.VerticalAlignment = TextRenderer.VAlignment.Center;
		text.Billboard = TextRenderer.BillboardMode.Always;
		var scope = text.TextScope;
		scope.Outline = new TextRendering.Outline { Enabled = true, Color = Color.Black, Size = 2f };
		text.TextScope = scope;
		obj.Enabled = true;
		return text;
	}

	private void RemoveNotice( int index )
	{
		_notices[index].Text.GameObject.Destroy();
		_notices.RemoveAt( index );
		Revision++;
	}

	protected override void OnDestroy()
	{
		foreach ( var notice in _notices )
		{
			if ( notice.Text.IsValid() )
				notice.Text.GameObject.Destroy();
		}
		if ( _statusLabel.IsValid() )
			_statusLabel.GameObject.Destroy();
	}

	private static Color FeedbackColor( CombatFeedbackKind kind ) => kind switch
	{
		CombatFeedbackKind.Damage => new Color( 1f, 0.39f, 0.48f ),
		CombatFeedbackKind.Heal => new Color( 0.47f, 1f, 0.72f ),
		CombatFeedbackKind.Defense => new Color( 0.56f, 0.85f, 1f ),
		CombatFeedbackKind.Control => new Color( 1f, 0.8f, 0.43f ),
		_ => new Color( 0.83f, 0.76f, 1f )
	};
}
