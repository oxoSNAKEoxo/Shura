namespace Shura;

[Title( "Cascade Fireball Render Group" ), Category( "Shura / VFX / Cascade" )]
public sealed class CascadeFireballRenderGroup : Component
{
	private SceneCustomObject _renderer;
	private CascadeFireballEmitter[] _layers = [];

	protected override void OnEnabled()
	{
		// The prefab's child order is the source ParticleSystem.Emitters order.
		_layers = GameObject.Children
			.Select( child => child.Components.Get<CascadeFireballEmitter>( FindMode.EverythingInSelf ) )
			.Where( layer => layer.IsValid() )
			.ToArray();
		_renderer = CascadeFireballEmitter.CreateTranslucentRenderer( Scene, WorldPosition, DrawLayers );
	}

	protected override void OnUpdate()
	{
		if ( _renderer is null )
			return;

		var origin = WorldPosition;
		var bounds = CascadeFireballEmitter.DefaultRenderBounds;
		foreach ( var layer in _layers )
			if ( layer.IsValid() )
				bounds = layer.IncludeLayerBounds( bounds, origin );
		_renderer.Position = origin;
		_renderer.LocalBounds = bounds;
	}

	protected override void OnDisabled()
	{
		_renderer?.Delete();
		_renderer = null;
		_layers = [];
	}

	private void DrawLayers()
	{
		foreach ( var layer in _layers )
			if ( layer.IsValid() )
				layer.DrawLayer();
	}
}
