using System;

namespace Shura;

[Title( "Explosive Seal VFX" ), Category( "Shura / VFX / Fire" )]
public sealed class ExplosiveSealVfx : Component
{
	/// <summary>Diamètre du sceau posé sur la surface, en cm.</summary>
	[Property] public float SealDiameterCm { get; set; } = 20f;
	/// <summary>Largeur du trait du sceau, en unités s&box.</summary>
	[Property] public float SealStrokeWidth { get; set; } = 0.45f;
	/// <summary>Largeur du cercle qui annonce la zone avant la détonation, en unités s&box.</summary>
	[Property] public float WarningStrokeWidth { get; set; } = 1.8f;
	/// <summary>Nombre de pulsations pendant l’armement. Leur rythme accélère en approchant de la détonation.</summary>
	[Property] public float PulseCount { get; set; } = 3.5f;
	/// <summary>Rayon de la lueur qui accompagne le sceau, en unités s&box. 0 désactive cette lumière.</summary>
	[Property] public float SealGlowRadius { get; set; } = 30f;
	/// <summary>Échelle du prefab d’impact utilisé à la détonation.</summary>
	[Property] public float ExplosionScale { get; set; } = 1.75f;

	private TechniqueField _field;
	private GameObject _warning;
	private LineRenderer _outline;
	private VfxLightEffect _sealGlow;
	private readonly List<LineRenderer> _glyph = [];
	private Color _ember;
	private Color _core;
	private bool _detonated;

	protected override void OnStart()
	{
		if ( Application.IsDedicatedServer || Components.Get<TechniqueField>() is not { } field )
			return;

		_field = field;
		var palette = ResourceLibrary.Get<VfxPalette>( "vfx/fire/fire-palette.vfxpal" );
		_ember = palette?.LowColor ?? new Color( 1f, 0.25f, 0.06f );
		_core = palette?.CoreColor ?? new Color( 1f, 0.85f, 0.4f );
	}

	protected override void OnUpdate()
	{
		if ( !_field.IsValid() || _detonated )
			return;

		if ( _field.HasFired )
		{
			_detonated = true;
			RemoveWarning();
			Detonate();
			return;
		}

		if ( !_warning.IsValid() )
			CreateWarning();

		var progress = _field.ArmingProgress;
		var cycles = PulseCount * progress * (0.25f + 0.75f * progress);
		var pulse = 0.5f + 0.5f * MathF.Cos( MathF.Tau * cycles );
		var flash = pulse * pulse * (0.55f + 0.45f * progress);
		var glyphColor = Color.Lerp( _ember, _core, 0.4f + 0.6f * flash ).WithAlpha( 1f );
		if ( _sealGlow.IsValid() )
			_sealGlow.Intensity = 0.25f + 1.25f * flash;
		var glyphGlow = new Gradient( new Gradient.ColorFrame( 0.5f, glyphColor ) );
		foreach ( var line in _glyph )
			line.Color = glyphGlow;
		_outline.Color = new Gradient( new Gradient.ColorFrame( 0.5f,
			Color.Lerp( _ember, _core, flash * 0.65f ).WithAlpha( 0.45f + 0.45f * flash ) ) );
	}

	protected override void OnDisabled()
	{
		RemoveWarning();
		_field = null;
	}

	private void CreateWarning()
	{
		_warning = Scene.CreateObject();
		_warning.Name = "Sceau et zone d’armement";
		_warning.NetworkMode = NetworkMode.Never;

		var glyphCenter = WorldPosition + WorldRotation.Up * 0.75f;
		var glyphRadius = Math.Max( 0f, SealDiameterCm ) / (2f * 2.54f);
		if ( SealGlowRadius > 0f )
			_sealGlow = SpawnLight( glyphCenter + WorldRotation.Up * 2f, SealGlowRadius, hold: true, parent: _warning );

		_glyph.Add( Stroke( "Contour du sceau", SealStrokeWidth, Circle( glyphCenter, WorldRotation, glyphRadius, 32 ) ) );
		_glyph.Add( Stroke( "Losange du sceau", SealStrokeWidth, Circle( glyphCenter, WorldRotation, glyphRadius * 0.78f, 4 ) ) );
		_glyph.Add( Stroke( "Inscription du sceau", SealStrokeWidth, new[]
		{
			new Vector2( -0.5f, -0.14f ), new Vector2( 0.06f, 0.32f ),
			new Vector2( -0.08f, -0.24f ), new Vector2( 0.5f, 0.14f )
		}.Select( p => glyphCenter + WorldRotation * new Vector3( p.x, p.y, 0f ) * glyphRadius ).ToList() ) );

		var (center, facing, radius) = WarningPlane( _field.EffectRadius );
		_outline = Stroke( "Périmètre avant détonation", WarningStrokeWidth, Circle( center, facing, radius, 64 ) );
	}

	private (Vector3 Center, Rotation Facing, float Radius) WarningPlane( float radius )
	{
		var probe = WorldPosition + WorldRotation.Up * 1.5f;
		var trace = Scene.Trace.Ray( probe + Vector3.Up * 2f, probe - Vector3.Up * radius );
		foreach ( var player in Scene.GetAllComponents<PlayerController>() )
			trace = trace.IgnoreGameObjectHierarchy( player.GameObject );

		var floor = trace.Run();
		if ( floor.Hit && floor.Normal.z > 0.5f )
		{
			var up = floor.Normal;
			var height = Vector3.Dot( WorldPosition - floor.EndPosition, up );
			if ( MathF.Abs( height ) < radius )
			{
				var section = MathF.Sqrt( radius * radius - height * height );
				var center = WorldPosition - up * (height - 1.25f);
				var along = Vector3.Forward - up * Vector3.Dot( Vector3.Forward, up );
				return (center, Rotation.LookAt( along.Normal, up ), section);
			}
		}

		return (WorldPosition + WorldRotation.Up * 1.25f, WorldRotation, radius);
	}

	private void Detonate()
	{
		using var scope = Scene.Push();
		var position = WorldPosition + WorldRotation.Up * 1.5f;
		var pose = new Transform( position );
		var impact = VfxReviewEffect.Spawn( PrefabFile.Load( "vfx/fire/ky-hit-fire-shura.prefab" ),
			pose.WithScale( ExplosionScale ), null, preview: false, name: "Détonation du sceau" );
		if ( impact.IsValid() )
			impact.GameObject.NetworkMode = NetworkMode.Never;

		SpawnLight( position, _field.EffectRadius * 1.4f );
		Sound.Play( "audio/techniques/fireball/impact.sound", position );
	}

	private VfxLightEffect SpawnLight( Vector3 position, float radius, bool hold = false, GameObject parent = null )
	{
		if ( PrefabFile.Load( VfxLightEffect.PrefabPath ) is not { } prefab )
			return null;

		using var scope = Scene.Push();
		var instance = GameObject.Clone( prefab, global::Transform.Zero, parent, false );
		instance.WorldPosition = position;
		instance.NetworkMode = NetworkMode.Never;
		var light = instance.Components.Get<VfxLightEffect>( FindMode.EverythingInSelf );
		if ( !light.IsValid() )
		{
			instance.Destroy();
			return null;
		}
		light.LightColor = _ember;
		light.Radius = radius;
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
		var line = new GameObject( _warning, true, name ).Components.Create<LineRenderer>();
		line.UseVectorPoints = true;
		line.CastShadows = false;
		line.Width = new Curve( new Curve.Frame( 0.5f, width ) );
		line.VectorPoints = points;
		return line;
	}

	private static List<Vector3> Circle( Vector3 center, Rotation facing, float radius, int sides ) =>
		Enumerable.Range( 0, sides + 1 ).Select( i =>
			center + facing * Rotation.FromYaw( i * 360f / sides ).Forward * radius ).ToList();
}
