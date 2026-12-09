namespace Shura;

[Title( "Advanced Fire Hit Render Group" ), Category( "Shura / VFX / Niagara" )]
public sealed class AdvancedFireHitRenderGroup : Component
{
	private SceneCustomObject _renderer;
	private AdvancedFireHitEmitter[] _layers = [];

	protected override void OnEnabled()
	{
		_layers = GameObject.Children.Where( child => child.Enabled )
			.Select( child => child.Components.Get<AdvancedFireHitEmitter>( FindMode.EverythingInSelf ) )
			.Where( layer => layer.IsValid() ).ToArray();
		_renderer = CascadeFireballEmitter.CreateTranslucentRenderer( Scene, WorldPosition, DrawLayers );
	}

	protected override void OnDisabled()
	{
		_renderer?.Delete();
		_renderer = null;
		_layers = [];
	}

	protected override void OnUpdate()
	{
		if ( _renderer is null )
			return;

		var origin = WorldPosition;
		var bounds = CascadeFireballEmitter.DefaultRenderBounds;
		foreach ( var layer in _layers )
			if ( layer.IsValid() && layer.Enabled )
				bounds = layer.IncludeLayerBounds( bounds, origin );
		_renderer.Position = origin;
		_renderer.LocalBounds = bounds;
	}

	private void DrawLayers()
	{
		foreach ( var layer in _layers )
			if ( layer.IsValid() && layer.Enabled )
				layer.DrawLayer();
	}
}
