using System;

namespace Shura;

internal enum SpellElement { Fire, Lightning, Water }
internal enum SpellImpactKind { Contact, Burst, Guard, Ripple, WallContact }

internal static class ElementalSpellVfx
{
	internal const string FireDust = "vfx/fire/emitters/masters/fireball-embers.prefab";
	internal const string LightningRibbon = "vfx/lightning/emitters/masters/slash-ribbon.prefab";
	internal const string WaterSurface = "vfx/water/materials/water.vmat";
	internal const string WaterDrop = "vfx/water/emitters/masters/water-drop.prefab";

	internal static (Color Outer, Color Inner) Colors( SpellElement element )
	{
		var folder = element.ToString().ToLowerInvariant();
		var palette = ResourceLibrary.Get<VfxPalette>( $"vfx/{folder}/{folder}-palette.vfxpal" );
		return (palette?.LowColor ?? Color.White, palette?.CoreColor ?? Color.White);
	}

	internal static T Spawn<T>( Scene scene, string path, Transform pose, Action<T> configure = null ) where T : VfxReviewEffect
		=> Spawn( scene, PrefabFile.Load( path ), pose, configure );

	internal static T Spawn<T>( Scene scene, PrefabFile prefab, Transform pose, Action<T> configure = null ) where T : VfxReviewEffect
	{
		using var scope = scene.Push();
		return VfxReviewEffect.Spawn( prefab, pose, null, configure );
	}

	internal static GameObject Local( Scene scene, string name, GameObject parent = null )
	{
		var obj = scene.CreateObject( false );
		obj.Name = name;
		obj.NetworkMode = NetworkMode.Never;
		if ( parent.IsValid() )
			obj.SetParent( parent, false );
		return obj;
	}

	internal static void Activate( GameObject obj, bool preview )
	{
		if ( preview )
		{
			obj.NetworkMode = NetworkMode.Never;
			obj.Enabled = true;
		}
		else
			obj.NetworkSpawn( true, null );
	}

	internal static ModelRenderer Mesh( Scene scene, GameObject parent, string name, string model, string material )
		=> Mesh( scene, parent, name, model, Material.Load( material ) );

	internal static ModelRenderer Mesh( Scene scene, GameObject parent, string name, string model, Material material, SpellVfxPart part = null )
	{
		if ( part?.UsesLayers == true )
		{
			var template = part.Layers<SpellSurfaceLayer>().FirstOrDefault()?.GameObject;
			if ( template.IsValid() )
			{
				using var scope = scene.Push();
				var clone = template.Clone( global::Transform.Zero, parent, false );
				clone.LocalTransform = template.LocalTransform;
				clone.NetworkMode = NetworkMode.Never;
				var mesh = clone.Components.Get<ModelRenderer>( FindMode.EverythingInSelf );
				mesh.Enabled = template.Enabled && SpellVfx.Visible( scene, template );
				clone.Enabled = true;
				return mesh;
			}
		}
		var obj = Local( scene, name, parent );
		var renderer = obj.Components.Create<ModelRenderer>();
		renderer.Model = Model.Load( model );
		renderer.MaterialOverride = material;
		renderer.RenderType = ModelRenderer.ShadowRenderType.Off;
		renderer.Enabled = part?.UsesLayers != true;
		obj.Enabled = true;
		return renderer;
	}

	internal static void Size( ModelRenderer mesh, Vector3 dimensions ) =>
		mesh.GameObject.LocalScale = dimensions / mesh.Model.Bounds.Size;

	internal static Material SetWaterSurface( ModelRenderer mesh, float opacity, float refraction, float normalStrength,
		bool falling = false )
	{
		var layer = mesh.Components.Get<SpellSurfaceLayer>( FindMode.EverythingInSelf );
		opacity = layer?.Opacity ?? opacity;
		refraction = layer?.Refraction ?? refraction;
		normalStrength = layer?.NormalStrength ?? normalStrength;
		var water = mesh.MaterialOverride.CreateCopy( "elemental-water-surface" );
		water.Set( "g_flSurfaceOpacity", opacity );
		water.Set( "g_flRefractionIndex", refraction );
		water.Set( "g_flNormalIntensity", normalStrength );
		water.Set( "g_flEdgeEmission", 0.18f );
		if ( falling )
		{
			water.Set( "g_flUVScale1", 1.65f );
			water.Set( "g_vWaveSpeed1", new Vector2( 0.03f, -0.62f ) );
			water.Set( "g_vWaveSpeed2", new Vector2( -0.025f, -0.39f ) );
		}
		mesh.MaterialOverride = water;
		return water;
	}

	internal static LineRenderer Stroke( Scene scene, GameObject parent, string name, float width, SpellVfxPart part = null, int index = 0 )
	{
		var template = part?.Layers<SpellStrokeLayer>().ElementAtOrDefault( index );
		GameObject obj;
		LineRenderer line;
		if ( template.IsValid() )
		{
			using var scope = scene.Push();
			obj = template.GameObject.Clone( global::Transform.Zero, parent ?? scene, false );
			obj.NetworkMode = NetworkMode.Never;
			line = obj.Components.Get<LineRenderer>( FindMode.EverythingInSelf );
			width *= template.WidthScale;
			line.Enabled = template.Enabled && template.GameObject.Enabled && SpellVfx.Visible( scene, template.GameObject ) && width > 0f;
		}
		else
		{
			obj = Local( scene, name, parent );
			line = obj.Components.Create<LineRenderer>();
			line.Enabled = part?.UsesLayers != true && width > 0f;
		}
		line.UseVectorPoints = true;
		line.CastShadows = false;
		line.Width = new Curve( new Curve.Frame( 0f, width * 0.18f ), new Curve.Frame( 0.45f, width ),
			new Curve.Frame( 1f, width * 0.18f ) );
		obj.Enabled = true;
		return line;
	}

	internal static void SetColor( LineRenderer line, (Color Outer, Color Inner) colors, float alpha )
	{
		var tint = line.Components.Get<SpellStrokeLayer>( FindMode.EverythingInSelf )?.Tint ?? Color.White;
		line.Color = new Gradient( new Gradient.ColorFrame( 0f, (colors.Outer * tint).WithAlpha( alpha ) ),
			new Gradient.ColorFrame( 0.55f, (colors.Inner * tint).WithAlpha( alpha ) ),
			new Gradient.ColorFrame( 1f, (colors.Outer * tint).WithAlpha( alpha ) ) );
	}

	internal static List<Vector3> Ring( Vector3 center, Rotation facing, float width, float height, int sides = 32 ) =>
		Enumerable.Range( 0, sides + 1 ).Select( index =>
		{
			var angle = index * MathF.Tau / sides;
			return center + facing * new Vector3( MathF.Cos( angle ) * width, MathF.Sin( angle ) * height, 0f );
		} ).ToList();

	internal static List<Vector3> Arc( Vector3 from, Vector3 to, Vector3 side, float spread, float age, int seed )
	{
		var points = new List<Vector3>( 8 ) { from };
		for ( var i = 1; i < 7; i++ )
		{
			var t = i / 7f;
			var jitter = MathF.Sin( i * 31.7f + seed * 49.2f + MathF.Floor( age * 24f ) * 2.8f );
			points.Add( from + (to - from) * t + side * (spread * jitter * MathF.Sin( MathF.PI * t )) );
		}
		points.Add( to );
		return points;
	}

	internal static List<Vector3> LightningArc( Vector3 start, Vector3 segment, Vector3 side, Vector3 up,
		float amplitude, float age, int seed = 0 )
	{
		const int sections = 9;
		var points = new List<Vector3>( sections + 1 ) { start };
		var flicker = MathF.Floor( age * 32f ) + seed * 31f;
		for ( var i = 1; i < sections; i++ )
		{
			var progress = i / (float)sections;
			var lateral = MathF.Sin( i * 7.3f + flicker * 1.7f );
			var vertical = MathF.Cos( i * 3f + flicker * 2.2f );
			var envelope = MathF.Sin( progress * MathF.PI );
			points.Add( start + segment * progress + (side * lateral + up * vertical) * (amplitude * envelope) );
		}
		points.Add( start + segment );
		return points;
	}

	internal static void Stop( VfxReviewEffect effect )
	{
		if ( effect.IsValid() )
			effect.StopEmission();
	}
}

public sealed class ElementalSpellImpact : Component
{
	[Property] private SpellElement Element { get; set; }
	[Property] private SpellImpactKind Kind { get; set; }
	[Property] private Vector3 Normal { get; set; }
	[Property] private int SourceSpell { get; set; } = -1;
	private TimeSince _age;
	private LineRenderer[] _marks = [];
	private (Color Outer, Color Inner) _colors;
	private Rotation _plane;
	private bool _preview;
	private VfxEffectPlayer _player;
	private bool _modular;

	internal static void Emit( Scene scene, SpellElement element, SpellImpactKind kind, Vector3 position, Vector3 normal,
		bool preview = false, TechniqueId? spell = null )
	{
		var obj = scene.CreateObject( false );
		obj.Name = $"Impact · {element}";
		obj.WorldPosition = position;
		var effect = obj.Components.Create<ElementalSpellImpact>();
		effect.Element = element;
		effect.Kind = kind;
		effect.Normal = normal;
		effect.SourceSpell = spell is { } id ? (int)id : -1;
		effect._preview = preview;
		ElementalSpellVfx.Activate( obj, preview );
	}

	protected override void OnStart()
	{
		_age = 0f;
		if ( Application.IsDedicatedServer )
			return;
		if ( !_preview && SourceSpell >= 0 && Kind != SpellImpactKind.Burst )
			TechniqueAudioPlayback.PlayPhase( (TechniqueId)SourceSpell, TechniqueAudioEvent.Impact, WorldPosition );

		var part = SpellVfx.Part( (TechniqueId)SourceSpell, Kind == SpellImpactKind.Burst ? SpellVfxPhase.Release : SpellVfxPhase.Contact, Scene );
		_colors = part.Tint( Element );
		var scale = part?.VisualScale ?? 1f;
		var width = part?.StrokeWidth ?? 1f;
		var normal = Normal.LengthSquared > 0.01f ? Normal.Normal : Vector3.Up;
		var axis = MathF.Abs( normal.z ) > 0.9f ? Vector3.Left : Vector3.Up;
		_plane = Rotation.LookAt( Vector3.Cross( axis, normal ).Normal, normal );
		var pose = new Transform( WorldPosition, _plane );
		if ( part?.UsesLayers == true && Kind != SpellImpactKind.Burst )
			part.CloneLights( Scene, pose );
		switch ( Element )
		{
			case SpellElement.Fire:
				if ( Kind == SpellImpactKind.WallContact )
				{
					if ( part.IsValid() )
						part.PlayBurst<VfxReviewEffect>( Scene, null, pose.WithScale( part.AssemblyScale ) );
					break;
				}
				var path = Kind == SpellImpactKind.Guard ? "vfx/fire/fire-hit.prefab" : "vfx/fire/emitters/masters/impact-flame.prefab";
				part.PlayBurst<VfxReviewEffect>( Scene, path, pose.WithScale( 0.55f * scale ) );
				break;
			case SpellElement.Lightning:
				if ( !TryPlayModular( part, pose ) )
				{
					if ( part?.UsesLayers == true )
						part.PlayBurst<VfxReviewEffect>( Scene, null, pose.WithScale( part.AssemblyScale ) );
					else
						part.PlayBurst<LightningSparkEmitter>( Scene, "vfx/lightning/emitters/masters/spark.prefab",
							pose, sparks =>
							{
								sparks.BurstCount = Kind == SpellImpactKind.Guard ? 26 : 13;
								part?.Apply( sparks );
							} );
				}
				var lines = part?.UsesLayers == true
					? part.Layers<SpellStrokeLayer>().Count()
					: Kind == SpellImpactKind.Guard ? 11 : 3;
				_marks = CreateMarks( lines, 1.5f * width, part );
				break;
			case SpellElement.Water:
				part.PlayBurst<WaterSplashEmitter>( Scene, "vfx/water/emitters/masters/water-splash.prefab",
					pose.WithScale( (Kind == SpellImpactKind.Burst ? 0.75f : 0.42f) * scale ), splash =>
					{
						splash.CameraOffsetCm = 0f;
						splash.ConeAxis = Vector3.Up;
						splash.ConeAngle = 120f;
						part?.Apply( splash );
					} );
				if ( Kind == SpellImpactKind.Ripple )
					_marks = CreateMarks( 2, 1.2f * width, part );
				break;
		}
	}

	private bool TryPlayModular( SpellVfxPart part, Transform pose )
	{
		if ( part?.UsesLayers != true )
			return false;
		var player = part.SpawnLayer<VfxEffectPlayer>( Scene, null, pose );
		if ( !player.IsValid() )
			return false;

		_player = player;
		_modular = true;
		player.Dispatch( Kind == SpellImpactKind.WallContact ? VfxEvents.Crossing : VfxEvents.Contact,
			new VfxPlaybackContext
			{
				Scene = Scene,
				Origin = WorldPosition,
				Direction = _plane.Forward,
				ContactPoint = WorldPosition,
				ContactNormal = Normal.LengthSquared > 0.01f ? Normal.Normal : Vector3.Up
			} );
		return true;
	}

	private LineRenderer[] CreateMarks( int count, float width, SpellVfxPart part ) => Enumerable.Range( 0, width > 0f ? count : 0 )
		.Select( index => ElementalSpellVfx.Stroke( Scene, GameObject, "Trace du contact", width, part, index ) ).ToArray();

	protected override void OnUpdate()
	{
		var age = (float)_age;
		var fade = Math.Clamp( 1f - age / 0.38f, 0f, 1f );
		for ( var index = 0; index < _marks.Length; index++ )
		{
			var mark = _marks[index];
			var center = WorldPosition + _plane.Up * (1f + age * 25f);
			if ( Element == SpellElement.Water )
			{
				var radius = 4f + MathF.Max( 0f, age - index * 0.08f ) * 66f;
				mark.VectorPoints = ElementalSpellVfx.Ring( center, _plane, radius, radius );
			}
			else if ( Kind == SpellImpactKind.Guard )
				mark.VectorPoints = GuardArc( index, center, age );
			else
			{
				var angle = index * MathF.Tau / _marks.Length;
				var lateral = _plane.Forward * MathF.Cos( angle ) * 25f + _plane.Left * MathF.Sin( angle ) * 27f;
				var from = Kind == SpellImpactKind.WallContact
					? WorldPosition - _plane.Up * (22f + index * 6f) + lateral * 0.65f
					: center + lateral * 0.15f;
				mark.VectorPoints = ElementalSpellVfx.Arc( from, center + lateral * 0.51f,
					Kind == SpellImpactKind.WallContact ? _plane.Left : _plane.Up, 6f, age, index );
			}
			ElementalSpellVfx.SetColor( mark, _colors, fade );
		}
	}

	private List<Vector3> GuardArc( int index, Vector3 center, float age )
	{
		const float halfWidth = 60f / 2.54f;
		const float halfHeight = 65f / 2.54f;
		var split = MathF.Max( 0f, age - 0.06f ) * 97f;
		var turn = index * MathF.Tau / 7f;
		var side = _plane.Forward;
		var up = _plane.Left;
		var outward = side * MathF.Cos( turn ) + up * MathF.Sin( turn );
		if ( index < 7 )
		{
			var edge = side * (MathF.Cos( turn ) * halfWidth) + up * (MathF.Sin( turn ) * halfHeight);
			return ElementalSpellVfx.Arc( center + outward * split, center + edge + outward * split,
				_plane.Up, 5.5f, age, index );
		}

		var a = (index - 7) * MathF.PI * 0.5f + MathF.PI * 0.25f;
		var b = a + MathF.PI * 0.5f;
		Vector3 Corner( float theta ) => side * (MathF.Sign( MathF.Cos( theta ) ) * halfWidth) +
			up * (MathF.Sign( MathF.Sin( theta ) ) * halfHeight);
		var from = Corner( a );
		var to = Corner( b );
		var offset = (from + to).Normal * split;
		return ElementalSpellVfx.Arc( center + from + offset, center + to + offset, _plane.Up, 4f, age, index );
	}

	protected override void OnFixedUpdate()
	{
		if ( _modular )
		{
			if ( (_preview || Networking.IsHost) && !_player.IsValid() )
				GameObject.Destroy();
			return;
		}
		var maxAge = Application.IsDedicatedServer ? 2.5f : 0.6f;
		if ( (_preview || Networking.IsHost) && _age >= maxAge )
			GameObject.Destroy();
	}
}
