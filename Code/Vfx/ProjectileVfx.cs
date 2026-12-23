using System;

namespace Shura;

internal sealed partial class ProjectileVfx
{
	private const string DebugStrokeTag = "technique-debug-stroke";

	private readonly Scene _scene;
	private readonly ProjectileVisuals _visuals;
	private readonly float _explosionRadius;
	private readonly SpellVfxPart[] _parts;
	private readonly ProjectileVfxComposition _composition;
	private readonly Color _lowColor;
	private readonly Color _coreColor;
	private readonly List<LineRenderer> _strokes = [];
	private CombatProjectile.CastPhase? _phase;
	private GameObject _head;
	private VfxReviewEffect _travel;
	private readonly List<(VfxReviewEffect Effect, Transform Local, bool DestroyOnExit)> _travelLayers = [];
	private VfxLightEffect _chargeLight;
	private VfxLightEffect _travelLight;
	private float _age;
	private SpellVfxPart _part;

	internal ProjectileVfx( Scene scene, ProjectileVisuals visuals, float explosionRadius, string visualPrefabPath = null )
	{
		_scene = scene;
		_visuals = visuals;
		_explosionRadius = explosionRadius;
		var source = SpellVfx.Source( visuals.Technique, scene );
		if ( !string.IsNullOrWhiteSpace( visualPrefabPath ) && PrefabFile.Load( visualPrefabPath ) is { } variant )
		{
			var template = SceneUtility.GetPrefabScene( variant );
			if ( template?.Components.Get<ProjectileVfxComposition>( FindMode.EverythingInSelf ).IsValid() == true )
				source = template;
		}
		_parts = SpellVfx.Parts( source );
		_composition = source?.Components.Get<ProjectileVfxComposition>( FindMode.EverythingInSelf );
		var palette = ResourceLibrary.Get<VfxPalette>( visuals.Palette );
		_lowColor = palette?.LowColor ?? Color.White;
		_coreColor = palette?.CoreColor ?? Color.White;
	}

	// The phase transition creates or releases objects. Pose updates keep them attached between transitions.
	internal void Update( CombatProjectile.CastPhase phase, Transform pose, float charge, Vector3 normal )
	{
		if ( phase != _phase )
			EnterPhase( phase, pose, normal );

		_age += Time.Delta;
		switch ( phase )
		{
			case CombatProjectile.CastPhase.Charging:
				UpdateCharge( pose, charge );
				break;
			case CombatProjectile.CastPhase.Flying:
				UpdateFlight( pose );
				break;
			default:
				UpdateImpact();
				break;
		}
	}

	private void EnterPhase( CombatProjectile.CastPhase phase, Transform pose, Vector3 normal )
	{
		Release();
		_phase = phase;
		_age = 0f;
		var visualPhase = phase switch
		{
			CombatProjectile.CastPhase.Charging => SpellVfxPhase.Charge,
			CombatProjectile.CastPhase.Flying => SpellVfxPhase.Flight,
			_ => SpellVfxPhase.Contact
		};
		_part = _parts.FirstOrDefault( part => part.IsValid() && part.Phase == visualPhase );

		switch ( visualPhase )
		{
			case SpellVfxPhase.Charge:
				if ( _visuals.BeginCharge is { } beginCharge )
					beginCharge( this, pose );
				else
					CreateHead( pose );
				if ( _part?.UsesLayers == true && _part.Layers<VfxLightEffect>().Any() )
					_chargeLight = Light( pose, true );
				break;
			case SpellVfxPhase.Flight:
				if ( _composition.IsValid() )
				{
					CreateHead( pose );
					BeginTravelLayers( pose );
				}
				else
					_visuals.BeginFlight( this, pose );
				break;
			case SpellVfxPhase.Contact:
				Impact( pose, normal );
				break;
		}
	}

	private void UpdateCharge( Transform pose, float charge )
	{
		if ( _visuals.UpdateCharge is { } updateCharge )
			updateCharge( this, pose, charge );
		else
			SetHeadPose( pose, _composition.IsValid() ? _composition.ChargeScale.Evaluate( charge ) : 0.2f + 0.8f * charge );
		if ( _chargeLight.IsValid() )
		{
			_chargeLight.WorldPosition = pose.Position;
			_chargeLight.IntensityScale = 0.25f + 0.75f * Math.Clamp( charge, 0f, 1f );
		}
	}

	private void UpdateImpact()
	{
		var alpha = 1f - Math.Clamp( _age / MathF.Max( _visuals.ImpactStrokeFade, 0.001f ), 0f, 1f );
		foreach ( var line in _strokes )
		{
			if ( line.GameObject.Tags.Has( DebugStrokeTag ) )
				line.Enabled = TechniqueDebug.DrawTracesActive;
			SetStrokeColor( line, alpha );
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
		foreach ( var layer in _travelLayers )
			if ( layer.Effect.IsValid() )
			{
				if ( layer.DestroyOnExit )
					layer.Effect.GameObject.Destroy();
				else
					layer.Effect.StopEmission();
			}
		_travelLayers.Clear();
		if ( _chargeLight.IsValid() )
			_chargeLight.Stop();
		_chargeLight = null;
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
		var renderer = ElementalSpellVfx.Mesh( _scene, null, "Tête du projectile", "models/dev/sphere.vmdl",
			_part?.Surface ?? Material.Load( _visuals.HeadMaterial ), _part );
		_head = renderer.GameObject;
		SetHeadPose( pose, 1f );
		_head.Enabled = true;
	}

	private void SetHeadPose( Transform pose, float size )
	{
		if ( !_head.IsValid() )
			return;
		var bounds = _head.Components.Get<ModelRenderer>( FindMode.EverythingInSelf ).Model.Bounds.Size;
		var diameter = (_composition.IsValid() ? _composition.DiameterCm / 2.54f : _visuals.Diameter)
			* size * (_part?.VisualScale ?? 1f);
		_head.WorldTransform = new Transform( pose.Position, pose.Rotation, Vector3.One * diameter / bounds );
	}

	private void UpdateFlight( Transform pose )
	{
		SetHeadPose( pose, 1f );
		var travelPose = _visuals.UpdateFlight?.Invoke( this, pose ) ?? pose;
		if ( _travel.IsValid() )
			_travel.WorldTransform = new Transform( travelPose.Position, pose.Rotation, _travel.WorldScale );
		foreach ( var layer in _travelLayers )
			if ( layer.Effect.IsValid() )
				layer.Effect.WorldTransform = new Transform( travelPose.PointToWorld( layer.Local.Position ),
					travelPose.Rotation * layer.Local.Rotation, travelPose.Scale * layer.Local.Scale );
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
		if ( _composition.IsValid() )
		{
			if ( _part?.UsesLayers == true )
				_part.PlayBurst<VfxReviewEffect>( _scene, null, surfacePose.WithScale( _part.VisualScale ) );
		}
		else
			_visuals.Impact( this, _visuals.UseProjectileImpactPose ? pose : surfacePose, _explosionRadius );
	}

	private void BeginTravelLayers( Transform pose, float scale = 1f )
	{
		if ( _part?.UsesLayers != true )
			return;
		var layers = _part.Layers<VfxReviewEffect>().ToArray();
		for ( var i = 0; i < layers.Length; i++ )
		{
			var effect = _part.SpawnLayer<VfxReviewEffect>( _scene, null, pose.WithScale( pose.Scale * scale ), index: i );
			if ( effect.IsValid() )
			{
				var local = layers[i].LocalTransform;
				local = new Transform( local.Position * scale, local.Rotation, local.Scale * scale );
				_travelLayers.Add( (effect, local,
					layers[i].GameObject.Components.Get<ProjectileVfxLayer>( FindMode.EverythingInSelf )?.DestroyOnExit == true) );
			}
		}
	}

	private VfxLightEffect Light( Transform pose, bool follow, float impactScale = 1f )
	{
		var obj = _part.CloneLight( _scene, pose );
		if ( !obj.IsValid() )
			return null;
		var light = obj.Components.Get<VfxLightEffect>( FindMode.EverythingInSelf );
		if ( !light.IsValid() )
		{
			obj.Destroy();
			return null;
		}
		light.LightColor = _lowColor;
		light.HoldUntilStopped = follow;
		if ( _part?.UsesLayers != true )
		{
			light.Intensity = (follow ? 1.4f : 3f) * (_part?.LightIntensity ?? 1f);
			light.Radius = (follow ? 112f : 144f * impactScale) * (_part?.LightRadius ?? 1f);
		}
		else if ( !follow )
			light.Radius *= impactScale;
		obj.Enabled = true;
		return light;
	}

	private VfxReviewEffect Spawn( string path, Transform pose ) => Spawn<VfxReviewEffect>( path, pose );

	private T Spawn<T>( string path, Transform pose, Action<T> configure = null ) where T : VfxReviewEffect =>
		_part.SpawnLayer( _scene, path, pose, configure );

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
			line.Enabled = TechniqueDebug.DrawTracesActive;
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
