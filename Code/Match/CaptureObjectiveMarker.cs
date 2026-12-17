using System;
using System.Collections.Generic;
using System.Linq;

namespace Shura;

/// <summary>Local 3D perimeter ring, capture progress ring, and beacon above the active capture base.</summary>
public sealed class CaptureObjectiveMarker : Component
{
	private const int RingSegments = 48;
	private const float BeaconHeight = 260f;

	private GameObject _root;
	private GameObject _marker;
	private LineRenderer _perimeterLine;
	private LineRenderer _progressLine;
	private LineRenderer _beaconLine;

	protected override void OnStart()
	{
		_root = Scene.CreateObject( true );
		_root.Name = "Zone de capture";
		_root.NetworkMode = NetworkMode.Never;

		_perimeterLine = CreateRingRenderer( "Périmètre", 6f );
		_progressLine = CreateRingRenderer( "Progression", 4f );
		_beaconLine = CreateLineObject( "Balise verticale", 5f, additive: true );

		_marker = Scene.CreateObject( true );
		_marker.Parent = _root;
		_marker.Name = "Objectif de capture";
		_marker.NetworkMode = NetworkMode.Never;
		_marker.LocalScale = new Vector3( 0.55f );
		var renderer = _marker.Components.Create<ModelRenderer>();
		renderer.Model = Model.Load( "models/dev/sphere.vmdl" );
		renderer.Tint = new Color( 1f, 0.68f, 0.15f );
		renderer.RenderType = ModelRenderer.ShadowRenderType.Off;
	}

	protected override void OnUpdate()
	{
		if ( !_root.IsValid() ) return;
		var match = Scene.GetAllComponents<CaptureMatch>().FirstOrDefault();
		var active = match.IsValid() && match.Objective.IsValid() && match.Phase == MatchPhase.Playing;
		_root.Enabled = active;
		if ( !active ) return;

		var center = match.Objective.WorldPosition;
		var localTeam = Scene.GetAllComponents<MatchTeam>().FirstOrDefault( x => !x.IsProxy );
		var isAttacking = localTeam.IsValid() && localTeam.Team == match.AttackingTeam;
		var capturing = match.CapturePercent > 0;

		Color zoneColor;
		if ( isAttacking )
		{
			zoneColor = capturing ? new Color( 0.53f, 0.87f, 0.82f ) : new Color( 0.95f, 0.62f, 0.25f );
		}
		else
		{
			var pulse = capturing ? 0.5f + 0.5f * MathF.Sin( Time.Now * 8f ) : 0f;
			zoneColor = capturing
				? Color.Lerp( new Color( 0.94f, 0.38f, 0.29f ), new Color( 1f, 0.72f, 0.35f ), pulse )
				: new Color( 0.37f, 0.78f, 0.9f );
		}

		WriteRing( _perimeterLine, center + Vector3.Up * 6f, match.CaptureRadius, zoneColor );

		_progressLine.GameObject.Enabled = capturing;
		if ( capturing )
		{
			var progressRadius = match.CaptureRadius * Math.Max( 0.08f, match.CapturePercent / 100f );
			var progressColor = isAttacking ? new Color( 0.72f, 0.95f, 0.89f ) : new Color( 1f, 0.45f, 0.35f );
			WriteRing( _progressLine, center + Vector3.Up * 10f, progressRadius, progressColor );
		}

		var bob = MathF.Sin( Time.Now * 2.5f ) * 10f;
		var topPos = center + Vector3.Up * (BeaconHeight + bob);
		_beaconLine.VectorPoints = new List<Vector3> { center + Vector3.Up * 8f, topPos };
		_beaconLine.Color = new Gradient( new Gradient.ColorFrame( 0f, zoneColor.WithAlpha( 0.75f ) ), new Gradient.ColorFrame( 1f, zoneColor.WithAlpha( 0.1f ) ) );

		if ( _marker.IsValid() )
		{
			_marker.WorldPosition = topPos;
			if ( _marker.Components.Get<ModelRenderer>() is { } mr )
				mr.Tint = zoneColor;
		}
	}

	protected override void OnDestroy() => _root?.Destroy();

	private LineRenderer CreateRingRenderer( string name, float width ) => CreateLineObject( name, width, additive: false );

	private LineRenderer CreateLineObject( string name, float width, bool additive )
	{
		var obj = Scene.CreateObject( true );
		obj.Parent = _root;
		obj.Name = name;
		obj.NetworkMode = NetworkMode.Never;
		var line = obj.Components.Create<LineRenderer>();
		line.UseVectorPoints = true;
		line.Width = new Curve( new Curve.Frame( 0f, width ), new Curve.Frame( 1f, width ) );
		line.CastShadows = false;
		line.Lighting = false;
		line.Additive = additive;
		line.Opaque = !additive;
		return line;
	}

	private static void WriteRing( LineRenderer line, Vector3 center, float radius, Color color )
	{
		var points = new List<Vector3>( RingSegments + 1 );
		for ( var i = 0; i <= RingSegments; i++ )
		{
			var angle = (float)i / RingSegments * MathF.PI * 2f;
			points.Add( center + new Vector3( MathF.Cos( angle ) * radius, MathF.Sin( angle ) * radius, 0f ) );
		}
		line.VectorPoints = points;
		line.Color = new Gradient( new Gradient.ColorFrame( 0f, color ), new Gradient.ColorFrame( 1f, color ) );
	}
}
