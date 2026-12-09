using System;

namespace Shura;

internal sealed partial class ProjectileVfx
{
	private const string DebugStrokeTag = "technique-debug-stroke";

	private readonly Scene _scene;
	private readonly ProjectileVisuals _visuals;
	private readonly float _explosionRadius;
	private readonly Color _lowColor;
	private readonly Color _coreColor;
	private readonly List<LineRenderer> _strokes = [];
	private CombatProjectile.CastPhase? _phase;
	private GameObject _head;
	private VfxReviewEffect _travel;
	private VfxLightEffect _travelLight;
	private float _age;

	internal ProjectileVfx( Scene scene, ProjectileVisuals visuals, float explosionRadius )
	{
		_scene = scene;
		_visuals = visuals;
		_explosionRadius = explosionRadius;
		var palette = ResourceLibrary.Get<VfxPalette>( visuals.Palette );
		_lowColor = palette?.LowColor ?? Color.White;
		_coreColor = palette?.CoreColor ?? Color.White;
	}

	internal void Update( CombatProjectile.CastPhase phase, Transform pose, float charge, Vector3 normal )
	{
		if ( phase != _phase )
		{
			Release();
			_phase = phase;
			_age = 0f;
			switch ( phase )
			{
				case CombatProjectile.CastPhase.Charging:
					if ( _visuals.BeginCharge is { } beginCharge )
						beginCharge( this, pose );
					else
						CreateHead( pose );
					break;
				case CombatProjectile.CastPhase.Flying:
					_visuals.BeginFlight( this, pose );
					break;
				default:
					Impact( pose, normal );
					break;
			}
		}

		_age += Time.Delta;
		switch ( phase )
		{
			case CombatProjectile.CastPhase.Charging:
				if ( _visuals.UpdateCharge is { } updateCharge )
					updateCharge( this, pose, charge );
				else
					SetHeadPose( pose, 0.2f + 0.8f * charge );
				break;
			case CombatProjectile.CastPhase.Flying:
				UpdateFlight( pose );
				break;
			default:
				foreach ( var line in _strokes )
				{
					if ( line.GameObject.Tags.Has( DebugStrokeTag ) )
						line.Enabled = TechniqueDebug.DrawTraces;
					SetStrokeColor( line, 1f - Math.Clamp( _age / MathF.Max( _visuals.ImpactStrokeFade, 0.001f ), 0f, 1f ) );
				}
				break;
		}
	}

	internal void Release()
	{
		if ( _head.IsValid() )
			_head.Destroy();
		_head = null;
		if ( _travel.IsValid() )
			_travel.StopEmission();
		_travel = null;
		if ( _travelLight.IsValid() )
			_travelLight.Stop();
		_travelLight = null;
		foreach ( var stroke in _strokes )
			if ( stroke.IsValid() )
				stroke.GameObject.Destroy();
		_strokes.Clear();
	}

	private void CreateHead( Transform pose )
	{
		_head = NewLocalObject( "Tête du projectile" );
		var renderer = _head.Components.Create<ModelRenderer>();
		renderer.Model = Model.Load( "models/dev/sphere.vmdl" );
		renderer.MaterialOverride = Material.Load( _visuals.HeadMaterial );
		renderer.RenderType = ModelRenderer.ShadowRenderType.Off;
		SetHeadPose( pose, 1f );
		_head.Enabled = true;
	}

	private void SetHeadPose( Transform pose, float size )
	{
		if ( !_head.IsValid() )
			return;
		var bounds = _head.Components.Get<ModelRenderer>( FindMode.EverythingInSelf ).Model.Bounds.Size;
		var diameter = _visuals.Diameter * size;
		_head.WorldTransform = new Transform( pose.Position, pose.Rotation, Vector3.One * diameter / bounds );
	}

	private void UpdateFlight( Transform pose )
	{
		SetHeadPose( pose, 1f );
		var travelPose = _visuals.UpdateFlight?.Invoke( this, pose ) ?? pose;
		if ( _travel.IsValid() )
			_travel.WorldTransform = new Transform( travelPose.Position, pose.Rotation, _travel.WorldScale );
		if ( _travelLight.IsValid() )
			_travelLight.WorldPosition = pose.Position;
	}

	private void Impact( Transform pose, Vector3 normal )
	{
		var position = pose.Position;
		var up = normal.LengthSquared > 0.01f ? normal.Normal : -pose.Rotation.Forward;
		var along = pose.Rotation.Forward - up * Vector3.Dot( pose.Rotation.Forward, up );
		if ( along.LengthSquared < 0.001f )
			along = Vector3.Cross( up, MathF.Abs( up.z ) > 0.9f ? Vector3.Left : Vector3.Up );
		var surfacePose = new Transform( position + up * 1.5f, Rotation.LookAt( along.Normal, up ) );
		_visuals.Impact( this, _visuals.UseProjectileImpactPose ? pose : surfacePose, _explosionRadius );
	}

	private VfxLightEffect Light( Transform pose, bool follow, float impactScale = 1f )
	{
		var obj = CloneLocal( VfxLightEffect.PrefabPath, pose );
		if ( !obj.IsValid() )
			return null;
		var light = obj.Components.Get<VfxLightEffect>( FindMode.EverythingInSelf );
		light.LightColor = _lowColor;
		light.HoldUntilStopped = follow;
		light.Intensity = follow ? 1.4f : 3f;
		light.Radius = follow ? 112f : 144f * impactScale;
		obj.Enabled = true;
		return light;
	}

	private VfxReviewEffect Spawn( string path, Transform pose ) => Spawn<VfxReviewEffect>( path, pose );

	private T Spawn<T>( string path, Transform pose, Action<T> configure = null ) where T : VfxReviewEffect
	{
		var obj = CloneLocal( path, pose );
		if ( !obj.IsValid() )
			return null;
		var effect = obj.Components.Get<T>( FindMode.EverythingInSelf );
		if ( !effect.IsValid() )
		{
			obj.Destroy();
			return null;
		}
		configure?.Invoke( effect );
		obj.Enabled = true;
		return effect;
	}

	private GameObject CloneLocal( string path, Transform pose )
	{
		var prefab = PrefabFile.Load( path );
		if ( prefab is null )
			return null;
		using var scope = _scene.Push();
		var obj = GameObject.Clone( prefab, pose, null, false );
		obj.NetworkMode = NetworkMode.Never;
		return obj;
	}

	private GameObject NewLocalObject( string name )
	{
		var obj = _scene.CreateObject( false );
		obj.Name = name;
		obj.NetworkMode = NetworkMode.Never;
		return obj;
	}

	private LineRenderer CreateStroke( string name, float width, bool debugOnly = false )
	{
		var obj = NewLocalObject( name );
		var line = obj.Components.Create<LineRenderer>();
		line.UseVectorPoints = true;
		line.CastShadows = false;
		line.Width = new Curve( new Curve.Frame( 0.5f, width ) );
		if ( debugOnly )
		{
			obj.Tags.Add( DebugStrokeTag );
			line.Enabled = TechniqueDebug.DrawTraces;
		}
		SetStrokeColor( line, 1f );
		obj.Enabled = true;
		_strokes.Add( line );
		return line;
	}

	private void SetStrokeColor( LineRenderer line, float alpha )
	{
		line.Color = new Gradient( new Gradient.ColorFrame( 0f, _lowColor.WithAlpha( alpha ) ),
			new Gradient.ColorFrame( 0.5f, _coreColor.WithAlpha( alpha ) ),
			new Gradient.ColorFrame( 1f, _lowColor.WithAlpha( alpha ) ) );
	}
}
