using System;

namespace Shura;

public sealed class WaterPrisonVfx : Component
{
	/// <summary>Diamètre de la bulle refermée, en unités s&box.</summary>
	[Property] public float Diameter { get; set; } = 220f / 2.54f;
	/// <summary>Temps de montée avant que la bulle se referme, en secondes.</summary>
	[Property] public float RiseDuration { get; set; } = TechniqueDefinitions.WaterPrisonRiseDuration;

	private ModelRenderer _surface;
	private Material _surfaceMaterial;
	private LineRenderer[] _currents = [];
	private (Color Outer, Color Inner) _colors;
	private TimeSince _age;
	private SpellVfxPart _part;
	private TechniqueAudioPlayback _audio;

	protected override void OnStart()
	{
		if ( Application.IsDedicatedServer )
			return;

		_age = 0f;
		if ( GameObject.NetworkMode != NetworkMode.Never )
		{
			_audio = TechniqueAudioPlayback.Create( TechniqueId.WaterPrison );
			_audio?.Signal( TechniqueAudioEvent.Launch, WorldPosition );
		}
		_part = SpellVfx.Part( TechniqueId.WaterPrison, SpellVfxPhase.Main, Scene );
		_colors = _part.Tint( SpellElement.Water );
		_surface = ElementalSpellVfx.Mesh( Scene, GameObject, "Surface de la bulle",
			"models/dev/sphere.vmdl", _part?.Surface ?? Material.Load( ElementalSpellVfx.WaterSurface ), _part );
		_surfaceMaterial = ElementalSpellVfx.SetWaterSurface( _surface, _part?.Opacity ?? 0.48f, _part?.Refraction ?? 1.13f, _part?.NormalStrength ?? 0.49f );
		var width = _part?.StrokeWidth ?? 1f;
		_currents = Enumerable.Range( 0, width > 0f ? 3 : 0 )
			.Select( index => ElementalSpellVfx.Stroke( Scene, GameObject, "Courant de surface", 1.4f * width, _part, index ) ).ToArray();
	}

	protected override void OnUpdate()
	{
		_audio?.MoveSource( WorldPosition );
		if ( !_surface.IsValid() )
			return;
		var age = (float)_age;
		var rise = Math.Clamp( age / MathF.Max( RiseDuration, 0.01f ), 0f, 1f );
		var diameter = Diameter * (_part?.VisualScale ?? 1f);
		var radius = diameter * 0.5f;
		var height = radius * MathF.Max( 0.07f, rise );
		_surface.GameObject.LocalPosition = Vector3.Up * (height - radius);
		_surface.GameObject.LocalRotation = Rotation.From( new Angles( age * 6f, age * 47f, 0f ) );
		ElementalSpellVfx.Size( _surface, new Vector3( diameter, diameter, height * 2f ) );
		DrawCurrents( age, rise, radius, height );
	}

	private void DrawCurrents( float age, float rise, float radius, float height )
	{
		for ( var i = 0; i < _currents.Length; i++ )
		{
			var closingRing = i == 0 && rise < 1f;
			var track = (age * (0.32f + 0.11f * i) + i * 0.37f) % 1f;
			var level = closingRing ? rise : track;
			var ringRadius = radius * MathF.Sqrt( MathF.Max( 0.05f, 1f - MathF.Pow( level * 2f - 1f, 2f ) ) );
			if ( closingRing )
				ringRadius = radius * MathF.Sqrt( MathF.Max( 0.04f, 1f - rise * rise ) );
			var center = WorldPosition + Vector3.Up * (closingRing ? (rise * 2f - 1f) * radius : height * level * 2f - radius);
			_currents[i].VectorPoints = ElementalSpellVfx.Ring( center,
				Rotation.From( new Angles( rise * MathF.Sin( age * 4f + i ) * 12f, age * 40f + i * 30f, 0f ) ),
				ringRadius, ringRadius * 0.92f );
			ElementalSpellVfx.SetColor( _currents[i], _colors, i == 0 ? 0.73f : 0.45f * rise );
		}
	}

	protected override void OnDisabled()
	{
		_audio?.Signal( TechniqueAudioEvent.End, WorldPosition );
		_audio = null;
	}

	protected override void OnDestroy() => _surfaceMaterial?.ReleaseCopy();
}
