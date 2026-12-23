using System;

namespace Shura;

public sealed partial class MeleeSwing
{
	private LightningRibbonEmitter _lightningSweepTrail;
	private bool _sweepTrailStarted;
	private List<VfxLightEffect> _phaseLights = [];
	private readonly List<Vector3> _slashPoints = new( 14 );

	protected override void OnStart()
	{
		_localArc = MakeArc( Reach, HalfAngle );
		if ( Application.IsDedicatedServer )
			return;

		_arc = Components.Get<LineRenderer>();
		if ( !_preview && AudioTechnique is { } audioTechnique )
		{
			_audio = TechniqueAudioPlayback.Create( audioTechnique );
			if ( Phase == SwingPhase.Windup )
				_audio?.Signal( TechniqueAudioEvent.Preparation, WorldPosition );
		}
		if ( LightningVisualTechnique.HasValue )
			_lightningColors = ElementalSpellVfx.Colors( SpellElement.Lightning );
		if ( !_arc.IsValid() )
			return;
		_windupWidth = CreateWidth( WindupWidth );
		_strikeWidth = CreateWidth( StrikeWidth );
		_arc.VectorPoints = _localArc.ToList();
		UpdateArcPoints();
		RefreshArc();
	}

	protected override void OnUpdate()
	{
		_audio?.MoveSource( WorldPosition );
		if ( !Application.IsDedicatedServer && GestureActor.IsValid() )
		{
			_gesture ??= new FrontalGesture( GestureActor, GestureWindup, GestureRecovery );
			_gesture.Update( Phase == SwingPhase.Windup );
		}
		if ( !_arc.IsValid() )
			return;
		if ( _renderedPhase != Phase )
			RefreshArc();
		if ( LightningVisualTechnique.HasValue )
			UpdateLightningArc();
		else
			UpdateStandardSlash();
	}

	protected override void OnDisabled()
	{
		if ( _audio is not null )
		{
			if ( !_audioLaunched && Phase == SwingPhase.Windup )
				_audio.Signal( TechniqueAudioEvent.Cancelled, WorldPosition );
			_audio.Signal( TechniqueAudioEvent.End, WorldPosition );
			_audio = null;
		}
		foreach ( var light in _phaseLights )
			if ( light.IsValid() )
				light.Stop();
		_phaseLights.Clear();
		_gesture?.Stop();
		_gesture = null;
		ElementalSpellVfx.Stop( _lightningSweepTrail );
	}

	private void RefreshArc()
	{
		_visualPhaseAge = 0f;
		if ( Phase != SwingPhase.Windup && !_audioLaunched )
		{
			_audioLaunched = true;
			_audio?.Signal( TechniqueAudioEvent.Launch, WorldPosition );
			if ( !LightningVisualTechnique.HasValue && Phase == SwingPhase.Hit )
				_audio?.Signal( TechniqueAudioEvent.Impact, WorldPosition + WorldRotation.Forward * (Reach * 0.5f) );
		}
		var color = Phase switch
		{
			SwingPhase.Windup => WindupTint,
			SwingPhase.Hit => HitTint,
			SwingPhase.Parried => ParryTint,
			_ => MissTint
		};
		_arc.Color = new Gradient( new Gradient.ColorFrame( 0.5f, color ) );
		_arc.Width = Phase == SwingPhase.Windup ? _windupWidth : _strikeWidth;
		if ( !LightningVisualTechnique.HasValue )
		{
			if ( Phase == SwingPhase.Windup )
			{
				_arc.Enabled = false;
			}
			else
			{
				_arc.Enabled = true;
				_arc.Width = CreateSlashWidth( StrikeWidth );
			}
		}
		if ( LightningVisualTechnique is { } technique )
		{
			var part = SpellVfx.Part( technique, Phase == SwingPhase.Windup ? SpellVfxPhase.Charge : SpellVfxPhase.Main, Scene );
			var amount = part?.StrokeWidth ?? 1f;
			var width = (Phase == SwingPhase.Windup ? WindupWidth : StrikeWidth) * amount;
			if ( part?.UsesLayers == true )
			{
				var old = _arc;
				_arc = ElementalSpellVfx.Stroke( Scene, GameObject, Phase == SwingPhase.Windup ? "Charge" : "Croissant", width, part );
				if ( old.GameObject == GameObject )
					old.Enabled = false;
				else
					old.GameObject.Destroy();
			}
			else
			{
				_arc.Enabled = amount > 0f;
				_arc.Width = CreateWidth( width );
			}
			_lightningColors = part.Tint( SpellElement.Lightning );
			foreach ( var light in _phaseLights )
				if ( light.IsValid() )
					light.Stop();
			_phaseLights.Clear();
			var lightPose = Phase == SwingPhase.Windup
				? new Transform( WorldPosition, WorldRotation )
				: new Transform( WorldPosition + WorldRotation.Forward * (Reach * 0.5f), WorldRotation );
			if ( !Application.IsDedicatedServer )
				_phaseLights = part.CloneLights( Scene, lightPose );
		}
		_renderedPhase = Phase;
	}

	private void UpdateLightningArc()
	{
		if ( Application.IsDedicatedServer )
			return;
		var age = (float)_visualPhaseAge;
		var facing = WorldRotation;
		if ( Phase == SwingPhase.Windup )
		{
			var hand = WorldPosition + facing.Forward * 12f - facing.Left * 13f;
			var body = GestureActor?.Components.Get<PlayerController>()?.Renderer;
			if ( body.IsValid() && body.TryGetBoneTransform( "hand_R", out var bone ) )
				hand = bone.Position;
			var radius = 7f - 3.5f * Math.Clamp( age / MathF.Max( GestureWindup, 0.01f ), 0f, 1f );
			var chargeLevel = 0.35f + 0.65f * Math.Clamp( age / MathF.Max( GestureWindup, 0.01f ), 0f, 1f );
			foreach ( var light in _phaseLights )
			{
				if ( !light.IsValid() )
					continue;
				light.WorldPosition = hand;
				light.IntensityScale = chargeLevel;
			}
			_arc.VectorPoints = Enumerable.Range( 0, 15 ).Select( step =>
			{
				var phase = step * 0.68f - age * 28f;
				return hand + facing.Forward * ((step - 9f) * 1.05f) +
					(facing.Left * MathF.Sin( phase ) + Vector3.Up * MathF.Cos( phase )) * radius;
			} ).ToList();
			ElementalSpellVfx.SetColor( _arc, _lightningColors, 0.78f );
			return;
		}

		var count = Math.Clamp( (int)(_localArc.Length * (0.18f + age / 0.16f)), 2, _localArc.Length );
		_arc.VectorPoints = _localArc.Take( count ).Select( ( point, index ) =>
			WorldPosition + facing * point + Vector3.Up * (MathF.Sin( index * 3.1f + age * 76f ) * 2f) ).ToList();
		ElementalSpellVfx.SetColor( _arc, _lightningColors, Math.Clamp( 0.88f - age / 0.22f, 0f, 1f ) );
		if ( Phase is SwingPhase.Hit or SwingPhase.Missed )
			UpdateLightningSweepTrail( facing, age );
	}

	private void UpdateLightningSweepTrail( Rotation facing, float age )
	{
		var cursor = Math.Clamp( age / 0.16f, 0f, 1f ) * (_localArc.Length - 1);
		var segment = Math.Min( (int)cursor, _localArc.Length - 2 );
		var from = _localArc[segment];
		var to = _localArc[segment + 1];
		var position = WorldPosition + facing * Vector3.Lerp( from, to, cursor - segment );
		var pose = new Transform( position, Rotation.LookAt( facing * (to - from) ) );
		if ( !_sweepTrailStarted )
		{
			_sweepTrailStarted = true;
			var part = SpellVfx.Part( LightningVisualTechnique.Value, SpellVfxPhase.Main, Scene );
			_lightningSweepTrail = part.SpawnLayer<LightningRibbonEmitter>( Scene, null, pose );
		}
		if ( _lightningSweepTrail.IsValid() )
			_lightningSweepTrail.WorldTransform = pose;
	}

	private static Curve CreateWidth( float center ) =>
		new( new Curve.Frame( 0f, 0.5f ), new Curve.Frame( 0.5f, center ), new Curve.Frame( 1f, 0.5f ) );

	private static Curve CreateSlashWidth( float peak ) =>
		new(
			new Curve.Frame( 0f, 0.1f ),
			new Curve.Frame( 0.25f, peak * 0.45f ),
			new Curve.Frame( 0.72f, peak ),
			new Curve.Frame( 1f, 0.05f )
		);

	private void UpdateStandardSlash()
	{
		if ( Phase == SwingPhase.Windup )
			return;

		var age = (float)_visualPhaseAge;
		var duration = MathF.Max( GestureRecovery, 0.22f );
		var head = Math.Clamp( age / 0.10f, 0f, 1f );
		var tail = Math.Clamp( (age - 0.045f) / MathF.Max( duration - 0.045f, 0.01f ), 0f, 1f );
		if ( tail >= head - 0.01f )
		{
			_arc.Enabled = false;
			return;
		}

		_arc.Enabled = true;
		var origin = WorldPosition;
		var rotation = WorldRotation;
		var radius = Reach * (0.92f + 0.08f * head);
		const int pointCount = 14;
		_slashPoints.Clear();
		for ( var i = 0; i < pointCount; i++ )
		{
			var u = i / (float)(pointCount - 1);
			var t = tail + (head - tail) * u;
			var angle = HalfAngle - 2f * HalfAngle * t;
			var local = new Angles( 0f, angle, 0f ).Forward * radius + Vector3.Up * ( -6f + 14f * t );
			_slashPoints.Add( origin + rotation * local );
		}
		_arc.VectorPoints = _slashPoints;

		var baseColor = Phase switch
		{
			SwingPhase.Hit => HitTint,
			SwingPhase.Parried => ParryTint,
			_ => MissTint
		};
		var fade = Math.Clamp( 1f - age / duration, 0f, 1f );
		var peakAlpha = baseColor.a * fade;
		_arc.Color = new Gradient(
			new Gradient.ColorFrame( 0f, baseColor.WithAlpha( 0f ) ),
			new Gradient.ColorFrame( 0.45f, baseColor.WithAlpha( peakAlpha * 0.6f ) ),
			new Gradient.ColorFrame( 0.8f, baseColor.WithAlpha( peakAlpha ) ),
			new Gradient.ColorFrame( 1f, baseColor.WithAlpha( peakAlpha * 0.2f ) )
		);
	}

	private void UpdateArcPoints()
	{
		var origin = WorldPosition;
		var rotation = WorldRotation;
		for ( var index = 0; index < _localArc.Length; index++ )
			_arc.VectorPoints[index] = origin + rotation * _localArc[index];
	}
}
