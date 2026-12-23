using System;

namespace Shura;

[Title( "Explosive Seal VFX" ), Category( "Shura / VFX / Fire" )]
public sealed class ExplosiveSealVfx : Component
{
	/// <summary>Diamètre du sceau posé sur la surface, en cm.</summary>
	[Property] public float SealDiameterCm { get; set; } = TechniqueDefinitions.SealDiameterCm;
	/// <summary>Largeur du trait du sceau, en unités s&box.</summary>
	[Property] public float SealStrokeWidth { get; set; } = TechniqueDefinitions.SealStrokeWidth;
	/// <summary>Nombre de pulsations pendant l’armement. Leur rythme accélère jusqu’à ce que le sceau soit prêt.</summary>
	[Property] public float PulseCount { get; set; } = TechniqueDefinitions.SealPulseCount;
	/// <summary>Rayon de la lueur qui accompagne le sceau, en unités s&box. 0 désactive cette lumière.</summary>
	[Property] public float SealGlowRadius { get; set; } = TechniqueDefinitions.SealGlowRadius;
	/// <summary>Échelle du prefab d’impact utilisé à la détonation.</summary>
	[Property] public float ExplosionScale { get; set; } = TechniqueDefinitions.SealExplosionScale;

	private TechniqueField _field;
	private GameObject _warning;
	private VfxLightEffect _sealGlow;
	private readonly List<LineRenderer> _glyph = [];
	private Color _ember;
	private Color _core;
	private bool _detonated;
	private bool _preview;
	private bool _previewDetonation;
	private SpellVfxPart _arming;
	private SpellVfxPart _impact;
	private TechniqueAudioPlayback _audio;
	private bool _armed;

	internal float PreviewArmingProgress { get; set; }

	internal static ExplosiveSealVfx Preview( Scene scene, Vector3 position, bool detonation )
	{
		var obj = ElementalSpellVfx.Local( scene, "Sceau explosif" );
		obj.WorldPosition = position;
		var seal = obj.Components.Create<ExplosiveSealVfx>();
		seal._preview = true;
		seal._previewDetonation = detonation;
		obj.Enabled = true;
		return seal;
	}

	protected override void OnStart()
	{
		if ( Application.IsDedicatedServer )
			return;

		_field = Components.Get<TechniqueField>();
		if ( !_preview )
		{
			_audio = TechniqueAudioPlayback.Create( TechniqueId.ExplosiveSeal );
			_audio?.Signal( TechniqueAudioEvent.Preparation, WorldPosition );
		}
		_arming = SpellVfx.Part( TechniqueId.ExplosiveSeal, SpellVfxPhase.Main, Scene );
		_impact = SpellVfx.Part( TechniqueId.ExplosiveSeal, SpellVfxPhase.Contact, Scene );
		var palette = ResourceLibrary.Get<VfxPalette>( "vfx/fire/fire-palette.vfxpal" );
		_ember = palette?.LowColor ?? new Color( 1f, 0.25f, 0.06f );
		_core = palette?.CoreColor ?? new Color( 1f, 0.85f, 0.4f );
	}

	protected override void OnUpdate()
	{
		if ( (!_preview && !_field.IsValid()) || _detonated )
			return;

		if ( _preview ? _previewDetonation : _field.HasFired )
		{
			_detonated = true;
			RemoveWarning();
			Detonate();
			return;
		}

		if ( !_warning.IsValid() )
			CreateWarning();

		if ( !_preview && !_armed && _field.ArmingProgress >= 1f )
		{
			_armed = true;
			_audio?.Signal( TechniqueAudioEvent.Launch, WorldPosition );
		}
		UpdateArmingPulse( _preview ? PreviewArmingProgress : _field.ArmingProgress );
	}

	private void UpdateArmingPulse( float progress )
	{
		var cycles = PulseCount * progress * (0.25f + 0.75f * progress);
		var pulse = 0.5f + 0.5f * MathF.Cos( MathF.Tau * cycles );
		var flash = progress >= 1f ? 0.65f : pulse * pulse * (0.55f + 0.45f * progress);
		var glyphColor = Color.Lerp( _ember, _core, 0.4f + 0.6f * flash ).WithAlpha( 1f );
		if ( _sealGlow.IsValid() )
			_sealGlow.Intensity = (0.25f + 1.25f * flash) * (_arming?.UsesLayers == true
				? (_arming.Layers<VfxLightEffect>().FirstOrDefault()?.Intensity ?? 3f) / 3f : _arming?.LightIntensity ?? 1f);
		foreach ( var line in _glyph )
		{
			var tint = line.Components.Get<SpellStrokeLayer>( FindMode.EverythingInSelf )?.Tint ?? _arming?.StrokeTint ?? Color.White;
			line.Color = new Gradient( new Gradient.ColorFrame( 0.5f, glyphColor * tint ) );
		}
	}

	protected override void OnDisabled()
	{
		_audio?.Signal( TechniqueAudioEvent.End, WorldPosition );
		_audio = null;
		RemoveWarning();
		_field = null;
	}

	private void CreateWarning()
	{
		_warning = Scene.CreateObject();
		_warning.Name = "Marque du sceau";
		_warning.NetworkMode = NetworkMode.Never;

		var glyphCenter = WorldPosition + WorldRotation.Up * 0.75f;
		var glyphRadius = Math.Max( 0f, SealDiameterCm * (_arming?.VisualScale ?? 1f) ) / (2f * 2.54f);
		if ( SealGlowRadius > 0f )
			_sealGlow = SpawnLight( glyphCenter + WorldRotation.Up * 2f, SealGlowRadius, hold: true, parent: _warning );

		_glyph.Add( Stroke( "Contour du sceau", SealStrokeWidth, Circle( glyphCenter, WorldRotation, glyphRadius, 32 ) ) );
		_glyph.Add( Stroke( "Losange du sceau", SealStrokeWidth, Circle( glyphCenter, WorldRotation, glyphRadius * 0.78f, 4 ) ) );
		_glyph.Add( Stroke( "Inscription du sceau", SealStrokeWidth, new[]
		{
			new Vector2( -0.5f, -0.14f ), new Vector2( 0.06f, 0.32f ),
			new Vector2( -0.08f, -0.24f ), new Vector2( 0.5f, 0.14f )
		}.Select( p => glyphCenter + WorldRotation * new Vector3( p.x, p.y, 0f ) * glyphRadius ).ToList() ) );
	}

	private void Detonate()
	{
		using var scope = Scene.Push();
		var position = WorldPosition + WorldRotation.Up * 1.5f;
		var pose = new Transform( position );
		_impact.PlayBurst<VfxReviewEffect>( Scene, "vfx/fire/ky-hit-fire-shura.prefab",
			pose.WithScale( ExplosionScale * (_impact?.VisualScale ?? 1f) ) );

		var radius = _preview ? TechniqueDefinitions.ExplosiveSealField.Radius : _field.EffectRadius;
		SpawnLight( position, radius * 1.4f );
		if ( !_preview )
			_audio?.Signal( TechniqueAudioEvent.Impact, position );
	}

	private VfxLightEffect SpawnLight( Vector3 position, float radius, bool hold = false, GameObject parent = null )
	{
		var part = hold ? _arming : _impact;
		var instance = part.CloneLight( Scene, new Transform( position ), parent );
		if ( !instance.IsValid() )
			return null;
		var light = instance.Components.Get<VfxLightEffect>( FindMode.EverythingInSelf );
		if ( !light.IsValid() )
		{
			instance.Destroy();
			return null;
		}
		light.LightColor = _ember;
		if ( part?.UsesLayers != true )
		{
			light.Radius = radius * (part?.LightRadius ?? 1f);
			light.Intensity *= part?.LightIntensity ?? 1f;
		}
		light.HoldUntilStopped = hold;
		if ( hold )
			light.Intensity = 0.25f;
		instance.Enabled = true;
		return light;
	}

	private void RemoveWarning()
	{
		if ( _warning.IsValid() )
			_warning.Destroy();
		_warning = null;
		_sealGlow = null;
		_glyph.Clear();
	}

	private LineRenderer Stroke( string name, float width, List<Vector3> points )
	{
		var line = ElementalSpellVfx.Stroke( Scene, _warning, name, width * (_arming?.StrokeWidth ?? 1f), _arming, _glyph.Count );
		var scale = line.Components.Get<SpellStrokeLayer>( FindMode.EverythingInSelf )?.WidthScale ?? 1f;
		line.Width = new Curve( new Curve.Frame( 0.5f, width * (_arming?.StrokeWidth ?? 1f) * scale ) );
		line.VectorPoints = points;
		return line;
	}

	private static List<Vector3> Circle( Vector3 center, Rotation facing, float radius, int sides ) =>
		Enumerable.Range( 0, sides + 1 ).Select( i =>
			center + facing * Rotation.FromYaw( i * 360f / sides ).Forward * radius ).ToList();
}
