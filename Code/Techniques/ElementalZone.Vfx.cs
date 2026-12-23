using System;

namespace Shura;

public sealed partial class ElementalZone
{
	protected override void OnStart()
	{
		_age = 0f;
		_previousPosition = WorldPosition;
		if ( Application.IsDedicatedServer )
			return;
		if ( !_preview )
		{
			_audio = TechniqueAudioPlayback.Create( Spell );
			_audio?.Signal( TechniqueAudioEvent.Launch, WorldPosition );
		}

		_part = SpellVfx.Part( Spell, SpellVfxPhase.Main, Scene );
		_colors = _part.Tint( Element );
		switch ( Element )
		{
			case SpellElement.Fire: FireWallVfx.Attach( GameObject, _part ); break;
			case SpellElement.Lightning:
				CreateStrokes( 14, 1.4f );
				_lights = _part.CloneLights( Scene, WorldTransform );
				var layers = _part?.Layers<LightningSpriteEmitter>().Count() ?? 0;
				for ( var i = 0; i < layers; i++ )
				{
					var emitter = _part.SpawnLayer<LightningSpriteEmitter>( Scene, null, WorldTransform,
						index: i, configure: ConfigureLightningWallEmitter );
					if ( emitter.IsValid() )
						_emitters.Add( emitter );
				}
				break;
			case SpellElement.Water:
				_sheet = ElementalSpellVfx.Mesh( Scene, GameObject, IsWave ? "Lame d’eau" : "Nappe d’eau",
					IsWave ? "models/dev/sphere.vmdl" : "models/dev/box.vmdl",
					_part?.Surface ?? Material.Load( IsWave ? "vfx/water/materials/water-projectile.vmat" : ElementalSpellVfx.WaterSurface ), _part );
				_sheetMaterial = IsWave
					? ElementalSpellVfx.SetWaterSurface( _sheet, _part?.Opacity ?? 0.43f, _part?.Refraction ?? 1.09f, _part?.NormalStrength ?? 0.48f )
					: ElementalSpellVfx.SetWaterSurface( _sheet, _part?.Opacity ?? 0.62f, _part?.Refraction ?? 1.14f, _part?.NormalStrength ?? 0.57f, falling: true );
				var size = VisualSize;
				_meshSize = new( IsWave ? size.x : size.x * 0.14f, size.y, size.z );
				CreateStrokes( IsWave ? 2 : 5, IsWave ? 1.8f : 1.05f );
				AddSpray();
				break;
		}
	}

	private void ConfigureLightningWallEmitter( LightningSpriteEmitter emitter )
	{
		var referenceCm = TechniqueDefinitions.LightningWallZone.SizeCm;
		var sizeCm = VisualSize * 2.54f;
		var scale = new Vector3(
			sizeCm.x / referenceCm.x,
			sizeCm.y / referenceCm.y,
			sizeCm.z / referenceCm.z );
		emitter.SpawnBoxSizeCm = ScaleAxes( emitter.SpawnBoxSizeCm, scale );
		emitter.OffsetCm = ScaleAxes( emitter.OffsetCm, scale );

		// L'échelle de l'assemblage agit aussi sur chaque sprite ; la taille gameplay redistribue les naissances.
		var assemblyScale = _part?.VisualScale ?? 1f;
		emitter.SizeMinCm *= assemblyScale;
		emitter.SizeMaxCm *= assemblyScale;
		emitter.CameraOffsetCm *= assemblyScale;
	}

	private static Vector3 ScaleAxes( Vector3 value, Vector3 scale ) =>
		new( value.x * scale.x, value.y * scale.y, value.z * scale.z );

	private void AddSpray()
	{
		var size = VisualSize;
		var offset = IsWave ? new Vector3( size.x * 0.22f, 0f, size.z * 0.76f ) : Vector3.Up * 3f;
		_emitters.Add( _part.SpawnLayer<WaterDropEmitter>( Scene, ElementalSpellVfx.WaterDrop,
			new Transform( WorldPosition + WorldRotation * offset, WorldRotation ), drop =>
			{
				drop.Continuous = true;
				drop.LocalSpace = false;
				drop.CameraOffsetCm = 0f;
				drop.BurstCount = 0;
				drop.SpawnRate = IsWave ? 96f : 100f;
				drop.SpawnBoxSizeCm = new( 18f, size.y * 2.54f, 6f );
				drop.ConeAxis = Vector3.Up;
				drop.ConeAngle = 110f;
				drop.SpeedRangeCm = new( 35f, 110f );
				drop.GravityCm = -270f;
				drop.Lifetime = 0.27f;
				drop.SizeMinCm = new( 9f, 13f );
				drop.SizeMaxCm = new( 17f, 23f );
				_part?.Apply( drop );
			} ) );
	}

	private void CreateStrokes( int count, float width ) => _strokes = Enumerable.Range( 0, count )
		.Select( index => ElementalSpellVfx.Stroke( Scene, GameObject, "Bord de la technique", width * (_part?.StrokeWidth ?? 1f), _part, index ) ).ToArray();

	private float WaveHeight() => Math.Clamp( 1.1f - (float)_age / Duration * 0.57f, 0.32f, 1f );

	protected override void OnUpdate()
	{
		_audio?.MoveSource( WorldPosition );
		if ( Breaking && !_audioEnded )
		{
			_audioEnded = true;
			_audio?.Signal( TechniqueAudioEvent.End, WorldPosition );
		}
		if ( _strokes.Length == 0 )
			return;
		if ( Breaking && !_sawBreak )
		{
			_sawBreak = true;
			_breakAge = 0f;
			foreach ( var light in _lights )
				if ( light.IsValid() )
					light.Stop();
			_lights.Clear();
			foreach ( var effect in _emitters )
				ElementalSpellVfx.Stop( effect );
		}
		var age = (float)_age;
		var fade = _sawBreak ? Math.Clamp( 1f - (float)_breakAge / 0.24f, 0f, 1f ) : 1f;
		var rise = IsWave ? WaveHeight() * fade : 1f;
		if ( _sheet.IsValid() )
		{
			var height = MathF.Max( 0.5f, _meshSize.z * rise );
			_sheet.GameObject.LocalPosition = Vector3.Up * (height * 0.5f);
			ElementalSpellVfx.Size( _sheet, _meshSize.WithZ( height ) );
			if ( _sawBreak )
				_sheetMaterial.Set( "g_flSurfaceOpacity", (_part?.Layers<SpellSurfaceLayer>().FirstOrDefault()?.Opacity ?? _part?.Opacity ?? 0.43f) * fade );
		}

		for ( var index = 0; index < _strokes.Length; index++ )
		{
			var line = _strokes[index];
			line.VectorPoints = Element switch
			{
				SpellElement.Lightning => WallArc( index, age ),
				_ when IsWave => CurtainLine( VisualSize.z * rise * (index == 0 ? 0.91f : 0.62f), 5f, age, index ),
				_ => WaterLine( index, age )
			};
			var alpha = Element == SpellElement.Lightning
				? 0.15f + 0.72f * MathF.Max( 0f, MathF.Sin( age * 23f + index * 2.4f ) )
				: 0.65f;
			ElementalSpellVfx.SetColor( line, _colors, fade * alpha );
		}

		if ( IsWave && !_sawBreak && _emitters.FirstOrDefault() is { } spray && spray.IsValid() )
			spray.WorldPosition = WorldPosition + WorldRotation.Forward * (VisualSize.x * 0.22f) + Vector3.Up * (VisualSize.z * rise * 0.76f);
	}

	private List<Vector3> CurtainLine( float height, float amplitude, float age, int lane ) =>
		Enumerable.Range( 0, 25 ).Select( index =>
		{
			var lateral = (index / 24f - 0.5f) * VisualSize.y;
			var ripple = MathF.Sin( index * 0.87f - age * 12f + lane * 2f ) * amplitude;
			return WorldPosition + WorldRotation * new Vector3( (lane - 0.5f) * 2f, lateral, height + ripple );
		} ).ToList();

	private List<Vector3> WallArc( int index, float age )
	{
		var fraction = (index % 10) / 9f - 0.5f;
		var size = VisualSize;
		var side = WorldRotation.Left;
		var basePoint = WorldPosition + side * (fraction * size.y);
		if ( index >= 10 )
		{
			var start = (Width: -0.5f, Height: 0.1f);
			var end = (Width: 0.5f, Height: 0.18f);
			if ( index == 11 )
				(start, end) = ((-0.44f, 0.25f), (0.28f, 0.64f));
			else if ( index == 12 )
				(start, end) = ((-0.22f, 0.73f), (0.5f, 0.38f));
			else if ( index == 13 )
				(start, end) = ((-0.5f, 0.88f), (0.5f, 0.96f));
			return WallDischarge( WorldPosition + side * (size.y * start.Width) + Vector3.Up * (size.z * start.Height),
				WorldPosition + side * (size.y * end.Width) + Vector3.Up * (size.z * end.Height), Vector3.Up, age, index );
		}
		var edge = index is 0 or 9;
		var bend = edge ? 0f : MathF.Sin( index * 4f + age * 9f ) * size.y * 0.11f;
		var bottom = edge ? 0.04f : 0.17f + MathF.Sin( age * 5f + index * 2.3f ) * 0.13f;
		var top = edge ? 0.97f : 0.76f + MathF.Cos( age * 7f + index * 3.7f ) * 0.2f;
		return WallDischarge( basePoint + Vector3.Up * (size.z * bottom),
			basePoint + Vector3.Up * (size.z * top) + side * bend, side, age, index );
	}

	private List<Vector3> WallDischarge( Vector3 start, Vector3 end, Vector3 across, float age, int index ) =>
		ElementalSpellVfx.LightningArc( start, end - start, WorldRotation.Forward, across, index < 10 ? 5.4f : 10f, age, index );

	private List<Vector3> WaterLine( int index, float age )
	{
		if ( index < 3 )
			return CurtainLine( index == 0 ? 3f : (1f - ((age * 0.68f + index * 0.4f) % 1f)) * VisualSize.z, 3f, age, index );
		var side = index == 3 ? -0.5f : 0.5f;
		return Enumerable.Range( 0, 13 ).Select( segment =>
			WorldPosition + WorldRotation * new Vector3( MathF.Sin( segment * 0.8f + age * 5f ) * 2f,
				side * VisualSize.y, VisualSize.z * segment / 12f ) ).ToList();
	}

	protected override void OnDisabled()
	{
		if ( _audio is not null )
		{
			if ( !_audioEnded )
				_audio.Signal( TechniqueAudioEvent.End, WorldPosition );
			_audio = null;
		}
		foreach ( var light in _lights )
			if ( light.IsValid() )
				light.Stop();
		_lights.Clear();
		foreach ( var effect in _emitters )
			ElementalSpellVfx.Stop( effect );
		_emitters.Clear();
	}

	protected override void OnDestroy() => _sheetMaterial?.ReleaseCopy();
}
