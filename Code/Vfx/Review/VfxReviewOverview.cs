using System;

namespace Shura;

internal sealed class VfxReviewOverview
{
	private const float Width = 1850f;
	private const float Left = -880f;
	private const float LeftWidth = 690f;
	private const float Right = -115f;
	private const float RightWidth = 1000f;
	private const float EffectTop = 130f;
	private const float EffectRowHeight = 162f;
	private const float EmitterTop = 100f;
	private const float EmitterRowHeight = 172f;
	private const float SurfaceRowHeight = 176f;
	private const int EffectColumns = 2;
	private const int EmitterColumns = 3;
	private readonly CameraComponent _camera;
	private readonly CameraSettings _original;
	private readonly GameObject _stage;
	private readonly Transform _anchor;
	private readonly Vector3 _center;
	private readonly float _height;
	private readonly List<VfxReviewEffect> _effects = [];
	private readonly List<VfxReviewEffect> _emitters = [];
	private readonly List<ModelRenderer> _surfaces = [];
	private long _elapsedFrames;

	internal List<Label> Labels { get; } = [];

	internal VfxReviewOverview( VfxReviewElement element, CameraComponent camera, GameObject anchor )
	{
		_camera = camera;
		_anchor = anchor.WorldTransform;
		_original = new( camera.WorldTransform, camera.Orthographic, camera.OrthographicHeight,
			camera.ZFar, camera.BackgroundColor, camera.PostProcessAnchor );
		_stage = new GameObject( anchor.Parent, true, $"VFX Review — {element.ElementName}" );
		_center = anchor.WorldPosition + Vector3.Up * 8192f;
		_stage.WorldPosition = _center;

		var effects = element.Effects.Select( VfxReviewElement.ResolvePrefab ).Where( item => item is not null ).ToArray();
		var surfaces = element.SurfaceMaterials.Where( item => item is not null ).ToArray();
		var seenMasters = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
		var groups = effects.Select( prefab => VfxReviewElement.EmittersFor( prefab )
			.Select( child => child.MasterPath )
			.Where( path => !string.IsNullOrEmpty( path ) && seenMasters.Add( path ) )
			.Select( path => PrefabFile.Load( path ) )
			.Where( master => master is not null ).ToArray() )
			.Where( group => group.Length > 0 ).ToArray();
		var surfaceTop = EffectTop + RowCount( effects.Length, EffectColumns ) * EffectRowHeight;
		var leftEnd = surfaceTop + RowCount( surfaces.Length, EffectColumns ) * SurfaceRowHeight;
		var rightEnd = EmitterTop + groups.Sum( group => RowCount( group.Length, EmitterColumns ) ) * EmitterRowHeight;
		_height = MathF.Max( leftEnd, rightEnd ) + 210f;

		var rotation = _original.Transform.Rotation;
		camera.WorldTransform = new Transform( _center - rotation.Forward * 1000f, rotation );
		camera.Orthographic = true;
		camera.ZFar = 2100f;
		camera.BackgroundColor = new Color( 0.045f, 0.055f, 0.065f );
		camera.PostProcessAnchor = anchor;
		CreateBackdrop( rotation );

		if ( effects.Length > 0 )
			Labels.Add( new Label( "Effets assemblés", Position( Left, 48f ), "heading" ) );
		for ( var i = 0; i < effects.Length; i++ )
		{
			var prefab = effects[i];
			var position = CellPosition( i, EffectColumns, Left, LeftWidth, EffectTop, EffectRowHeight );
			var instance = VfxReviewEffect.Spawn( prefab, new Transform( position, _anchor.Rotation, _anchor.Scale ), _stage, true );
			if ( instance.IsValid() )
				_effects.Add( instance );
			Labels.Add( new Label( VfxReviewElement.EffectName( prefab ), position - rotation.Up * 63f, "effect-label", prefab ) );
		}

		if ( groups.Length > 0 )
			Labels.Add( new Label( "Émetteurs maîtres", Position( Right, 48f ), "heading" ) );
		var groupTop = EmitterTop;
		foreach ( var group in groups )
		{
			AddEmitterGroup( group, groupTop );
			groupTop += RowCount( group.Length, EmitterColumns ) * EmitterRowHeight;
		}

		AddSurfaces( surfaces, surfaceTop );
		UpdateViewport();
		Reset();
	}

	private void AddEmitterGroup( PrefabFile[] emitters, float top )
	{
		for ( var i = 0; i < emitters.Length; i++ )
		{
			var emitter = emitters[i];
			var position = CellPosition( i, EmitterColumns, Right, RightWidth, top + 42f, EmitterRowHeight );
			var effect = VfxReviewEffect.Spawn( emitter, new Transform( position, _anchor.Rotation, _anchor.Scale ), _stage, true );
			if ( effect.IsValid() )
				_emitters.Add( effect );
			Labels.Add( new Label( VfxReviewElement.EffectName( emitter ), position - _original.Transform.Rotation.Up * 64f, "emitter-label", emitter ) );
		}
	}

	private void AddSurfaces( Material[] materials, float top )
	{
		if ( materials.Length == 0 )
			return;

		Labels.Add( new Label( "Matériaux de surface", Position( Left, top - 4f ), "heading" ) );
		var sphere = Model.Load( "models/dev/sphere.vmdl" );
		for ( var i = 0; i < materials.Length; i++ )
		{
			var material = materials[i];
			if ( material.Name == global::SpellVfx.ClientVfxSystem.CorruptionSurfacePreviewPath )
				global::SpellVfx.ClientVfxSystem.BindCorruptionFlow( material );
			var name = System.IO.Path.GetFileNameWithoutExtension( material.Name );
			var position = CellPosition( i, EffectColumns, Left, LeftWidth, top + 77f, SurfaceRowHeight );
			var root = new GameObject( _stage, true, name );
			root.WorldPosition = position;
			root.WorldScale = Vector3.One * (112f / sphere.Bounds.Size.x);
			var renderer = root.Components.Create<ModelRenderer>();
			renderer.Model = sphere;
			renderer.MaterialOverride = material;
			_surfaces.Add( renderer );
			Labels.Add( new Label( name, position - _original.Transform.Rotation.Up * 65f, "surface-label" ) );
		}
	}

	internal void UpdateViewport()
	{
		var aspect = Screen.Width / MathF.Max( 1f, Screen.Height );
		var height = MathF.Max( _height, (Width + 60f) / MathF.Max( 0.1f, aspect ) );
		if ( height != _camera.OrthographicHeight )
			_camera.OrthographicHeight = height;

	}

	internal void Advance( int frames )
	{
		_elapsedFrames += frames;
		foreach ( var effect in _effects )
			AdvanceEffect( effect, frames );
		foreach ( var effect in _emitters )
			AdvanceEffect( effect, frames );
	}

	internal void UpdateMaterials()
	{
		var time = _elapsedFrames / (float)VfxReviewEffect.PreviewFramesPerSecond;
		foreach ( var surface in _surfaces )
			if ( surface.SceneObject.IsValid() )
				surface.SceneObject.Attributes.Set( "WeaponTime", time );
	}

	internal static void AdvanceEffect( VfxReviewEffect effect, int frames )
	{
		if ( !effect.IsValid() || !effect.IsPreviewReady || effect.PreviewEndFrame <= 0 )
			return;

		var next = effect.PreviewFrame + frames;
		if ( next >= effect.PreviewEndFrame )
		{
			next %= effect.PreviewEndFrame;
			effect.BeginNextPreviewCycle();
		}
		effect.SeekPreview( next );
	}

	internal void Reset()
	{
		_elapsedFrames = 0;
		for ( var i = 0; i < _effects.Count; i++ )
		{
			var effect = _effects[i];
			if ( !effect.IsValid() || !effect.IsPreviewReady )
				continue;
			effect.RestartPreview();
			effect.SeekPreview( Math.Min( 2 + i * 7, effect.PreviewEndFrame - 1 ) );
		}
		foreach ( var effect in _emitters )
			if ( effect.IsValid() && effect.IsPreviewReady )
			{
				effect.RestartPreview();
				effect.SeekPreview( Math.Min( 4, effect.PreviewEndFrame - 1 ) );
			}
	}

	internal void Delete()
	{
		if ( _stage.IsValid() )
			_stage.Destroy();
		if ( !_camera.IsValid() )
			return;
		_camera.WorldTransform = _original.Transform;
		_camera.Orthographic = _original.Orthographic;
		_camera.OrthographicHeight = _original.Height;
		_camera.ZFar = _original.Far;
		_camera.BackgroundColor = _original.Background;
		_camera.PostProcessAnchor = _original.PostProcessAnchor;
	}

	private static int RowCount( int count, int columns ) => (count + columns - 1) / columns;

	private Vector3 CellPosition( int index, int columns, float left, float width, float top, float rowHeight )
	{
		var row = index / columns;
		var x = left + (index % columns + 0.5f) * width / columns;
		return Position( x, top + row * rowHeight );
	}

	private Vector3 Position( float x, float y )
	{
		var rotation = _original.Transform.Rotation;
		return _center + rotation.Right * x + rotation.Up * (_height * 0.5f - y);
	}

	private void CreateBackdrop( Rotation rotation )
	{
		var model = Model.Load( "models/dev/box.vmdl" );
		var backdrop = new GameObject( _stage, true, "Fond de revue" );
		backdrop.WorldPosition = _center + rotation.Forward * 400f;
		backdrop.WorldRotation = rotation;
		backdrop.WorldScale = new Vector3( 4f, 16000f, 16000f ) / model.Bounds.Size;
		var renderer = backdrop.Components.Create<ModelRenderer>();
		renderer.Model = model;
		renderer.MaterialOverride = Material.Load( "materials/dev/primary_white_emissive.vmat" );
		renderer.Tint = new Color( 0.035f, 0.045f, 0.06f );
	}

	internal readonly record struct Label( string Name, Vector3 Position, string Style, PrefabFile Effect = null );
	private readonly record struct CameraSettings( Transform Transform, bool Orthographic, float Height,
		float Far, Color Background, GameObject PostProcessAnchor );
}
