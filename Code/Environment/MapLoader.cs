using System.Linq;

namespace Shura;

[Title( "Map Loader" )]
[Category( "Environment" )]
public sealed class MapLoader : Component
{
	public const string DefaultMapScene = "scenes/maps/capture-arena.scene";

	[Property] public SceneFile MapScene { get; set; }
	[Property] public string FallbackScenePath { get; set; } = DefaultMapScene;

	private bool _loaded;

	protected override void OnStart() => EnsureLoaded();

	public void EnsureLoaded()
	{
		if ( _loaded || Scene.IsEditor )
			return;

		_loaded = true;
		var options = CreateLoadOptions();
		if ( !Scene.Load( options ) )
		{
			Log.Warning( $"MapLoader failed to load additive map scene '{options.Target}'." );
		}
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
