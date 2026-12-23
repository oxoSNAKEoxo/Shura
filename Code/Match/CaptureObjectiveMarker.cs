using System;
using System.Collections.Generic;
using System.Linq;

namespace Shura;

/// <summary>Local 3D perimeter ring, boundary pillars, capture progress ring, and sky beacon above the active capture base.</summary>
public sealed class CaptureObjectiveMarker : Component
{
	private const int RingSegments = 64;
	private const float BeaconHeight = 850f;
	private const float OrbBaseHeight = 240f;

	private GameObject _root;
	private GameObject _marker;
	private LineRenderer _perimeterLine;
	private LineRenderer _upperRingLine;
	private LineRenderer _progressLine;
	private LineRenderer _beaconLine;
	private LineRenderer[] _pillarLines;

	protected override void OnStart()
	{
		_root = Scene.CreateObject( true );
		_root.Name = "Zone de capture";
		_root.NetworkMode = NetworkMode.Never;

		_perimeterLine = CreateLineObject( "Périmètre", 8f, additive: false );
		_upperRingLine = CreateLineObject( "Halo supérieur", 4f, additive: true );
		_progressLine = CreateLineObject( "Progression", 6f, additive: false );
		_beaconLine = CreateLineObject( "Balise verticale", 8f, additive: true );

		_pillarLines = new LineRenderer[4];
		for ( var i = 0; i < 4; i++ )
			_pillarLines[i] = CreateLineObject( $"Pilier {i + 1}", 5f, additive: true );

		_marker = Scene.CreateObject( true );
		_marker.Parent = _root;
		_marker.Name = "Objectif de capture";
		_marker.NetworkMode = NetworkMode.Never;
		_marker.LocalScale = new Vector3( 0.65f );
		var renderer = _marker.Components.Create<ModelRenderer>();
		renderer.Model = Model.Load( "models/dev/sphere.vmdl" );
		renderer.Tint = new Color( 1f, 0.68f, 0.15f );
		renderer.RenderType = ModelRenderer.ShadowRenderType.Off;
	}

	protected override void OnUpdate()
	{
		if ( !_root.IsValid() ) return;
		var match = Scene.GetAllComponents<CaptureMatch>().FirstOrDefault();
		var active = match.IsValid() && match.Objective.IsValid() && match.Phase is MatchPhase.Playing or MatchPhase.Waiting;
		_root.Enabled = active;
		if ( !active ) return;

		var center = match.Objective.WorldPosition;
		var radius = MathF.Max( 20f, match.CaptureRadius );
		var upperHeight = MathF.Min( 110f, MathF.Max( 40f, match.CaptureHeight * 0.7f ) );
		var localTeam = Scene.GetAllComponents<MatchTeam>().FirstOrDefault( x => !x.IsProxy );
		var isAttacking = localTeam.IsValid() && localTeam.Team == match.AttackingTeam;
		var capturing = match.CapturePercent > 0;
		var isWaiting = match.Phase == MatchPhase.Waiting;

		Color zoneColor;
		if ( match.IsContested )
		{
			var pulse = 0.5f + 0.5f * MathF.Sin( Time.Now * 10f );
			zoneColor = Color.Lerp( new Color( 1f, 0.78f, 0.25f ), new Color( 1f, 0.95f, 0.7f ), pulse );
		}
		else if ( isAttacking )
		{
			zoneColor = capturing ? new Color( 0.35f, 0.90f, 0.80f ) : new Color( 0.95f, 0.62f, 0.25f );
		}
		else
		{
			var pulse = capturing ? 0.5f + 0.5f * MathF.Sin( Time.Now * 8f ) : 0f;
			zoneColor = capturing
				? Color.Lerp( new Color( 0.96f, 0.30f, 0.24f ), new Color( 1f, 0.68f, 0.30f ), pulse )
				: new Color( 0.37f, 0.78f, 0.95f );
		}

		if ( isWaiting )
			zoneColor = zoneColor.WithAlpha( 0.55f );

		WriteRing( _perimeterLine, center + Vector3.Up * 6f, radius, zoneColor );
		WriteRing( _upperRingLine, center + Vector3.Up * upperHeight, radius, zoneColor.WithAlpha( isWaiting ? 0.3f : 0.55f ) );

		if ( _pillarLines is not null )
		{
			var offsets = new[]
			{
				new Vector3( radius, 0f, 0f ),
				new Vector3( -radius, 0f, 0f ),
				new Vector3( 0f, radius, 0f ),
				new Vector3( 0f, -radius, 0f )
			};
			var pillarGrad = new Gradient(
				new Gradient.ColorFrame( 0f, zoneColor.WithAlpha( isWaiting ? 0.35f : 0.7f ) ),
				new Gradient.ColorFrame( 1f, zoneColor.WithAlpha( 0.08f ) ) );
			for ( var i = 0; i < 4; i++ )
			{
				if ( !_pillarLines[i].IsValid() ) continue;
				var pBase = center + offsets[i] + Vector3.Up * 6f;
				var pTop = center + offsets[i] + Vector3.Up * upperHeight;
				_pillarLines[i].VectorPoints = new List<Vector3> { pBase, pTop };
				_pillarLines[i].Color = pillarGrad;
			}
		}

		_progressLine.GameObject.Enabled = capturing && match.Phase == MatchPhase.Playing;
		if ( _progressLine.GameObject.Enabled )
		{
			var progressRadius = radius * Math.Max( 0.08f, match.CapturePercent / 100f );
			var progressColor = isAttacking ? new Color( 0.72f, 0.95f, 0.89f ) : new Color( 1f, 0.40f, 0.32f );
			WriteRing( _progressLine, center + Vector3.Up * 10f, progressRadius, progressColor );
		}

		_beaconLine.VectorPoints = new List<Vector3> { center + Vector3.Up * 8f, center + Vector3.Up * BeaconHeight };
		_beaconLine.Color = new Gradient(
			new Gradient.ColorFrame( 0f, zoneColor.WithAlpha( isWaiting ? 0.45f : 0.85f ) ),
			new Gradient.ColorFrame( 0.55f, zoneColor.WithAlpha( isWaiting ? 0.20f : 0.40f ) ),
			new Gradient.ColorFrame( 1f, zoneColor.WithAlpha( 0.0f ) ) );

		if ( _marker.IsValid() )
		{
			var bob = MathF.Sin( Time.Now * 2.5f ) * 12f;
			_marker.WorldPosition = center + Vector3.Up * (OrbBaseHeight + bob);
			if ( _marker.Components.Get<ModelRenderer>() is { } mr )
				mr.Tint = zoneColor;
		}
	}

	protected override void OnDestroy() => _root?.Destroy();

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
