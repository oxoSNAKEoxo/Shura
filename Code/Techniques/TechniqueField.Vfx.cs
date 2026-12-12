using System;

namespace Shura;

public sealed partial class TechniqueField
{
	private void ConfigurePresentation( FieldProfile profile, FieldAppearance appearance, Rotation facing )
	{
		Tint = appearance.Tint ?? (Kind == FieldKind.Marker ? new Color( 0.55f, 0.92f, 1f ) : new Color( 1f, 0.71f, 0.18f ));
		TriggeredTint = appearance.TriggeredTint ?? (profile.Push is not null && profile.Damage == 0
			? new Color( 1f, 0.8f, 0.43f ) : new Color( 1f, 0.31f, 0.5f ));
		Width = appearance.Width;
		TriggeredWidth = appearance.TriggeredWidth;
		PulseFlash = appearance.PulseFlash;

		if ( Kind == FieldKind.Wall )
			CreateWall( facing );
		else if ( appearance.ShowMarker )
		{
			var line = Components.Create<LineRenderer>();
			line.UseVectorPoints = true;
			line.CastShadows = false;
		}

		appearance.AttachVisuals?.Invoke( this, facing );
	}

	protected override void OnStart()
	{
		_line = Components.Get<LineRenderer>();
		_thinLine = new Curve( new Curve.Frame( 0.5f, Width ) );
		_thickLine = new Curve( new Curve.Frame( 0.5f, TriggeredWidth ) );
	}

	protected override void OnUpdate()
	{
		if ( !_line.IsValid() )
			return;

		if ( _displayedPulse != PulseCount )
		{
			_displayedPulse = PulseCount;
			_pulseFlash = PulseFlash;
		}

		var radius = Kind == FieldKind.Wave ? WaveRadius : Radius;
		var flashing = Kind == FieldKind.Emitter ? _pulseFlash > 0f : Fired;
		if ( _lastRenderedRadius == radius && _renderedFire == flashing )
			return;

		_lastRenderedRadius = radius;
		_renderedFire = flashing;
		_line.Width = flashing || Kind == FieldKind.Wave ? _thickLine : _thinLine;
		var color = flashing ? TriggeredTint : Tint;
		_line.Color = new Gradient( new Gradient.ColorFrame( 0.5f, color ) );
		_line.VectorPoints = Kind == FieldKind.Marker
			? [WorldPosition, RayEnd]
			: Outline( radius );
	}

	private List<Vector3> Outline( float radius )
	{
		const int slices = 36;
		var center = WorldPosition + Vector3.Up * (Spherical ? 0f : 2f);
		var points = new List<Vector3>( 2 * (slices + 1) );
		for ( var i = 0; i <= slices; i++ )
			points.Add( center + new Angles( 0, i * 360f / slices, 0 ).Forward * radius );
		if ( Spherical )
		{
			for ( var i = 0; i <= slices; i++ )
				points.Add( center + new Angles( i * 360f / slices, 0, 0 ).Forward * radius );
		}
		else if ( Kind == FieldKind.Delayed && Fired )
		{
			for ( var i = 0; i <= slices; i++ )
				points.Add( center + Vector3.Up * Height + new Angles( 0, i * 360f / slices, 0 ).Forward * radius );
		}
		return points;
	}
}
