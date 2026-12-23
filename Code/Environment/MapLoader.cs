using System;
using System.Collections.Generic;
using System.Linq;

namespace Shura;

[Title( "Map Loader" )]
[Category( "Environment" )]
public sealed class MapLoader : Component, Component.ExecuteInEditor
{
	public const string DefaultMapScene = "scenes/maps/capture-arena.scene";
	private const string PreviewTag = "shura-maploader-preview";

	[Property] public SceneFile MapScene { get; set; }
	[Property] public string FallbackScenePath { get; set; } = DefaultMapScene;
	[Property] public bool PreviewInEditor { get; set; } = true;

	private List<GameObject> _editorPreviewObjects;
	private string _previewTarget;
	private bool _loaded;

	protected override void OnEnabled()
	{
		if ( Scene.IsEditor && PreviewInEditor )
			RefreshEditorPreview();
	}

	protected override void OnUpdate()
	{
		if ( !Scene.IsEditor )
			return;

		if ( !PreviewInEditor )
		{
			if ( (_editorPreviewObjects?.Count ?? 0) > 0 || _previewTarget is not null )
				ClearEditorPreview();
			return;
		}

		var targetPath = ResolveTargetPath();
		if ( !string.Equals( _previewTarget, targetPath, StringComparison.OrdinalIgnoreCase ) )
			RefreshEditorPreview();
	}

	protected override void OnDisabled()
	{
		ClearEditorPreview();
	}

	protected override void OnDestroy()
	{
		ClearEditorPreview();
	}

	protected override void OnStart()
	{
		if ( Scene.IsEditor )
			return;

		ClearEditorPreview();
		EnsureLoaded();
	}

	public void EnsureLoaded()
	{
		if ( _loaded || Scene.IsEditor )
			return;

		_loaded = true;
		var options = CreateLoadOptions();
		if ( !Scene.Load( options ) )
		{
			var loadedFallback = false;
			if ( MapScene.IsValid() &&
				!string.IsNullOrWhiteSpace( FallbackScenePath ) &&
				!string.Equals( MapScene.ResourcePath, FallbackScenePath, StringComparison.OrdinalIgnoreCase ) )
			{
				var fallbackOptions = new SceneLoadOptions
				{
					IsAdditive = true,
					ShowLoadingScreen = false
				};
				fallbackOptions.SetScene( FallbackScenePath );
				loadedFallback = Scene.Load( fallbackOptions );
			}
			if ( !loadedFallback )
				Log.Warning( $"MapLoader failed to load additive map scene '{options.Target}'." );
		}
		Components.GetOrCreate<MapBoundaries>();
	}

	[Button( "Rafraîchir l'aperçu" )]
	public void RefreshEditorPreview()
	{
		ClearEditorPreview();

		if ( !Scene.IsEditor || !PreviewInEditor || Scene is null )
			return;

		var targetPath = ResolveTargetPath();
		if ( string.IsNullOrWhiteSpace( targetPath ) )
			return;

		if ( string.Equals( Scene.Source?.ResourcePath, targetPath, StringComparison.OrdinalIgnoreCase ) )
			return;

		var existingRoots = new HashSet<GameObject>( Scene.Children );
		var options = CreateLoadOptions();
		if ( !Scene.Load( options ) )
		{
			Log.Warning( $"MapLoader failed to load editor preview '{options.Target}'." );
			return;
		}

		_previewTarget = targetPath;
		_editorPreviewObjects ??= new();
		foreach ( var child in Scene.Children )
		{
			if ( !child.IsValid() || existingRoots.Contains( child ) )
				continue;

			_editorPreviewObjects.Add( child );
			child.Tags.Add( PreviewTag );
			child.Flags |= GameObjectFlags.Hidden;
			MarkTransientRecursive( child );
		}
	}

	private void ClearEditorPreview()
	{
		if ( _editorPreviewObjects is not null )
		{
			foreach ( var go in _editorPreviewObjects )
			{
				if ( go.IsValid() )
					go.Destroy();
			}
			_editorPreviewObjects.Clear();
		}

		if ( Scene.IsValid() )
		{
			foreach ( var child in Scene.Children.ToArray() )
			{
				if ( child.IsValid() && child.Tags.Has( PreviewTag ) )
					child.Destroy();
			}
		}

		_previewTarget = null;
	}

	private static void MarkTransientRecursive( GameObject go )
	{
		go.Flags |= GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked;
		foreach ( var child in go.Children )
		{
			if ( child.IsValid() )
				MarkTransientRecursive( child );
		}
	}

	private string ResolveTargetPath()
	{
		if ( MapScene.IsValid() )
			return MapScene.ResourcePath;

		return string.IsNullOrWhiteSpace( FallbackScenePath ) ? DefaultMapScene : FallbackScenePath;
	}

	public SceneLoadOptions CreateLoadOptions()
	{
		var options = new SceneLoadOptions
		{
			IsAdditive = true,
			ShowLoadingScreen = false
		};

		if ( MapScene.IsValid() )
		{
			options.SetScene( MapScene );
		}
		else
		{
			var path = string.IsNullOrWhiteSpace( FallbackScenePath ) ? DefaultMapScene : FallbackScenePath;
			options.SetScene( path );
		}

		return options;
	}

	public static SceneLoadOptions CreateLoadOptions( Scene source )
	{
		var loader = source.IsValid() ? source.GetAllComponents<MapLoader>().FirstOrDefault() : null;
		if ( loader.IsValid() )
			return loader.CreateLoadOptions();

		var options = new SceneLoadOptions
		{
			IsAdditive = true,
			ShowLoadingScreen = false
		};
		options.SetScene( DefaultMapScene );
		return options;
	}
}
