using System;

namespace Shura;

public sealed partial class ElementalDefense
{
	private readonly List<(LightningAuraBoltEmitter Emitter, bool Left)> _wristBolts = [];

	protected override void OnStart()
	{
		_age = 0f;
		_part = SpellVfx.Part( Spell, SpellVfxPhase.Main, Scene );
		if ( Application.IsDedicatedServer )
			return;
		if ( !_preview )
		{
			_audio = TechniqueAudioPlayback.Create( Spell );
			_audio?.Signal( TechniqueAudioEvent.Launch, Actor.IsValid() ? Actor.WorldPosition : WorldPosition );
		}
		_colors = _part.Tint( Element );
		if ( Element == SpellElement.Water )
		{
			_veil = ElementalSpellVfx.Mesh( Scene, GameObject, "Pellicule d’eau", "models/dev/sphere.vmdl",
				_part?.Surface ?? Material.Load( ElementalSpellVfx.WaterSurface ), _part );
			_veilMaterial = ElementalSpellVfx.SetWaterSurface( _veil, _part?.Opacity ?? 0.34f, _part?.Refraction ?? 1.09f, _part?.NormalStrength ?? 0.35f );
			MakeLines( 3, 0.95f );
		}
		else if ( Element == SpellElement.Fire )
		{
			MakeLines( 2, 1.65f );
			_flamePoses = _part?.UsesLayers == true
				? _part.Layers<CascadeFireballEmitter>().Select( emitter => emitter.LocalTransform ).ToArray()
				: Enumerable.Range( 0, 5 ).Select( index => new Transform( Vector3.Left * ((index / 4f - 0.5f) * ScreenWidth * 0.78f) ) ).ToArray();
			for ( var i = 0; i < _flamePoses.Length; i++ )
				_emitters.Add( _part.SpawnLayer<CascadeFireballEmitter>( Scene, ElementalSpellVfx.FireDust,
					new Transform( WorldPosition, Rotation.LookAt( Vector3.Up, Vector3.Forward ) ), fire =>
					{
						fire.EmissionDuration = Duration;
						fire.SpawnRate = 17f;
						fire.DistancePerParticleCm = 0f;
						fire.MinimumFireDustSpawnRadiusCm = 0f;
						fire.SpawnCenterOffsetCm = Vector3.Zero;
						fire.SpawnRadiusCm = 11f;
						fire.FireDustAxialSpawnRangeCm = new( 0f, 12f );
						fire.ForwardSpeedRangeCm = new( 190f, 360f );
						fire.LifetimeRangeSeconds = new( 0.16f, 0.37f );
						fire.SizeMinCm = new( 23f, 38f );
						fire.SizeMaxCm = new( 39f, 65f );
						_part?.Apply( fire );
					}, index: i, applyLocalPose: false ) );
		}
		else
		{
			MakeLines( _part?.UsesLayers == true ? _part.Layers<SpellStrokeLayer>().Count() : 4, 1.03f );
			_lights = _part.CloneLights( Scene, new Transform( WorldPosition + Vector3.Up * 40f ) );
			var layers = _part?.Layers<LightningAuraBoltEmitter>().ToArray() ?? [];
			_controller ??= Actor?.Components.Get<PlayerController>();
			var facing = _controller.IsValid() ? Facing : WorldRotation;
			for ( var i = 0; i < layers.Length; i++ )
			{
				var left = layers[i].LocalPosition.y > 0f;
				var pose = new Transform( Wrist( WorldPosition, facing, left ), facing );
				var emitter = _part.SpawnLayer<LightningAuraBoltEmitter>( Scene, null, pose, index: i, applyLocalPose: false );
				if ( !emitter.IsValid() )
					continue;
				_wristBolts.Add( (emitter, left) );
				_emitters.Add( emitter );
			}
		}
	}

	private void MakeLines( int count, float width ) => _lines = Enumerable.Range( 0, count )
		.Select( index => ElementalSpellVfx.Stroke( Scene, GameObject, "Contour de la défense", width * (_part?.StrokeWidth ?? 1f), _part, index ) ).ToArray();

	protected override void OnUpdate()
	{
		var sourcePos = Actor.IsValid() ? Actor.WorldPosition : WorldPosition;
		_audio?.MoveSource( sourcePos );
		foreach ( var light in _lights )
			if ( light.IsValid() )
				light.WorldPosition = sourcePos + Vector3.Up * 40f;
		if ( Broken && !_audioEnded )
		{
			_audioEnded = true;
			_audio?.Signal( TechniqueAudioEvent.End, sourcePos );
		}
		_controller ??= Actor?.Components.Get<PlayerController>();
		if ( !_controller.IsValid() || (_lines.Length == 0 && _wristBolts.Count == 0) )
			return;

		var age = (float)_age;
		var facing = Facing;
		var position = Actor.WorldPosition;
		if ( ContactCount != _lastContact )
		{
			_lastContact = ContactCount;
			_sinceContact = 0f;
		}
		if ( Broken && !_sawBreak )
		{
			_sawBreak = true;
			_breakAge = 0f;
			StopEmitters();
		}
		var fade = _sawBreak ? Math.Clamp( 1f - (float)_breakAge / 0.32f, 0f, 1f ) : 1f;
		switch ( Element )
		{
			case SpellElement.Fire: DrawFire( position, facing, age, fade ); break;
			case SpellElement.Lightning: DrawSparks( position, facing, age, fade ); break;
			case SpellElement.Water: DrawWater( position, facing, age, fade ); break;
		}
	}

	private TimeSince _breakAge;

	private void DrawFire( Vector3 position, Rotation facing, float age, float fade )
	{
		var center = position + facing.Forward * 26f + Vector3.Up * 37f;
		var contactWeight = _lastContact == 0 ? 0f : Math.Clamp( 1f - (float)_sinceContact / 0.26f, 0f, 1f );
		var contactSide = Vector3.Dot( ContactPosition - center, facing.Left );
		for ( var index = 0; index < _emitters.Count && !_sawBreak; index++ )
		{
			var effect = _emitters[index];
			if ( !effect.IsValid() )
				continue;
			var pose = _flamePoses[index];
			var side = Vector3.Dot( pose.Position, Vector3.Left ) * ShapeScale / 0.78f;
			var opening = contactWeight * MathF.Max( 0f, 1f - MathF.Abs( side - contactSide ) / 17f );
			var basePoint = center + facing * (pose.Position * ShapeScale) - Vector3.Up * (ScreenHeight * 0.42f * ShapeScale + opening * 18f);
			var fraction = Vector3.Dot( pose.Position, Vector3.Left ) / (ScreenWidth * 0.78f);
			var axis = (Vector3.Up + facing.Left * (fraction * 0.9f)).Normal;
			effect.WorldTransform = new Transform( basePoint, Rotation.LookAt( axis, facing.Forward ) * pose.Rotation, pose.Scale );
		}
		for ( var i = 0; i < _lines.Length; i++ )
		{
			var side = i == 0 ? -1f : 1f;
			_lines[i].VectorPoints = Enumerable.Range( 0, 9 ).Select( step =>
			{
				var t = step / 8f;
				return center + facing.Left * (side * (0.32f + 0.18f * t) * ScreenWidth * ShapeScale) +
					Vector3.Up * ((t - 0.5f) * ScreenHeight * ShapeScale + MathF.Sin( age * 12f + step * 0.8f ) * 2f);
			} ).ToList();
			ElementalSpellVfx.SetColor( _lines[i], _colors, fade * 0.74f );
		}
	}

	private void DrawSparks( Vector3 position, Rotation facing, float age, float fade )
	{
		foreach ( var (emitter, left) in _wristBolts )
			if ( !_sawBreak && emitter.IsValid() )
				emitter.WorldTransform = new Transform( Wrist( position, facing, left ), facing );

		for ( var index = 0; index < _lines.Length; index++ )
		{
			var left = index % 2 == 1;
			var center = Wrist( position, facing, left ) + Vector3.Up * (index < 2 ? -2f : 2f);
			_lines[index].VectorPoints = ElementalSpellVfx.Arc( center - facing.Forward * 3f, center + facing.Forward * 6f,
				facing.Left, 2.4f, age, index );
			var flicker = 0.3f + 0.7f * MathF.Abs( MathF.Sin( age * 15f + index * 2.7f ) );
			ElementalSpellVfx.SetColor( _lines[index], _colors, fade * flicker );
		}
	}

	private Vector3 Wrist( Vector3 position, Rotation facing, bool left )
	{
		var renderer = _controller?.Renderer;
		if ( renderer.IsValid() && renderer.TryGetBoneTransform( left ? "hand_L" : "hand_R", out var bone ) )
			return bone.Position;

		return position + Vector3.Up * 40f + facing.Forward * 13f + facing.Left * (left ? 16f : -16f);
	}

	private void DrawWater( Vector3 position, Rotation facing, float age, float fade )
	{
		var rise = Math.Clamp( age / 0.28f, 0.06f, 1f );
		var width = 110f / 2.54f * ShapeScale;
		var height = 200f / 2.54f * rise * ShapeScale;
		var center = position + Vector3.Up * (height * 0.5f);
		var rippleAge = (float)_sinceContact;
		var indent = _lastContact != 0 && rippleAge < 0.27f ? MathF.Sin( rippleAge / 0.27f * MathF.PI ) * 0.1f : 0f;
		_veil.WorldPosition = center;
		_veil.WorldRotation = facing;
		ElementalSpellVfx.Size( _veil, new Vector3( width * (0.86f - indent), width, height * MathF.Max( 0.1f, fade ) ) );
		if ( _sawBreak )
			_veilMaterial.Set( "g_flSurfaceOpacity", (_part?.Layers<SpellSurfaceLayer>().FirstOrDefault()?.Opacity ?? _part?.Opacity ?? 0.34f) * fade );
		for ( var i = 0; i < _lines.Length; i++ )
		{
			var band = (age * (0.52f + 0.08f * i) + i * 0.33f) % 1f;
			var radius = width * 0.53f * MathF.Sqrt( MathF.Max( 0.03f, 1f - MathF.Pow( band * 2f - 1f, 2f ) ) );
			_lines[i].VectorPoints = ElementalSpellVfx.Ring( position + Vector3.Up * (height * band), Rotation.FromYaw( age * 19f ),
				radius * 0.85f, radius );
			ElementalSpellVfx.SetColor( _lines[i], _colors, fade * 0.38f );
		}
	}

	protected override void OnDisabled()
	{
		if ( _audio is not null )
		{
			if ( !_audioEnded )
				_audio.Signal( TechniqueAudioEvent.End, Actor.IsValid() ? Actor.WorldPosition : WorldPosition );
			_audio = null;
		}
		StopEmitters();
	}
	protected override void OnDestroy() => _veilMaterial?.ReleaseCopy();

	private void StopEmitters()
	{
		foreach ( var light in _lights )
			if ( light.IsValid() )
				light.Stop();
		_lights.Clear();
		foreach ( var effect in _emitters )
			ElementalSpellVfx.Stop( effect );
		_emitters.Clear();
	}
}
