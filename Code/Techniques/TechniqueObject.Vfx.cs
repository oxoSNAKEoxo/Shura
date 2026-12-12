using System;

namespace Shura;

public sealed partial class TechniqueObject
{
	private void CreateVisual()
	{
		if ( _profile.Model is { } model )
		{
			AddModel( model.Path, model.Offset, model.Scale, model.Tint );
			return;
		}

		if ( _profile.DrawOutline )
			CreateLine();
	}

	private void CreateLine()
	{
		var line = Components.Create<LineRenderer>();
		line.UseVectorPoints = true;
		line.CastShadows = false;
		line.Width = new Curve( new Curve.Frame( 0.5f, _profile.Line.Width ) );
		line.Color = new Gradient( new Gradient.ColorFrame( 0.5f, _profile.Line.Tint ) );
	}

	private void AddModel( string path, Vector3 offset, Vector3 scale, Color tint )
	{
		var child = Scene.CreateObject( true );
		child.SetParent( GameObject, false );
		child.LocalPosition = offset;
		child.LocalScale = scale;
		var renderer = child.Components.Create<ModelRenderer>();
		renderer.Model = Model.Load( path );
		renderer.Tint = tint;
	}

	protected override void OnStart()
	{
		_line = Components.Get<LineRenderer>();
		if ( Kind == TechniqueObjectKind.Mist && !Application.IsDedicatedServer )
			CreateMist();
	}

	protected override void OnUpdate()
	{
		if ( Kind == TechniqueObjectKind.Mist )
			UpdateMist();
		if ( !_line.IsValid() )
			return;

		var center = WorldPosition;
		_line.VectorPoints = Kind switch
		{
			TechniqueObjectKind.Wire => [center, End],
			TechniqueObjectKind.Charge => ThrustOutline( center ),
			TechniqueObjectKind.GroundBind => GroundBindOutline( center ),
			TechniqueObjectKind.Wind => WindOutline( center ),
			TechniqueObjectKind.Sound => Circle( center, Radius * Progress, false ),
			TechniqueObjectKind.Water => Circle( center, Radius, true ),
			_ => Circle( center, Radius, false )
		};
	}

	private static List<Vector3> Circle( Vector3 center, float radius, bool sphere )
	{
		var points = new List<Vector3>();
		for ( var i = 0; i <= 24; i++ )
			points.Add( center + Rotation.FromYaw( i * 15f ).Forward * radius );
		if ( sphere )
		{
			for ( var i = 0; i <= 24; i++ )
				points.Add( center + Rotation.FromPitch( i * 15f ).Forward * radius );
		}
		return points;
	}
}
