namespace Shura.EditorTools;

internal sealed class VfxReviewViewport : Widget
{
	private static VfxReviewViewport _active;
	private readonly SceneViewportWidget _viewport;
	private readonly SceneEditorSession _document;
	private readonly Button _toggle;
	private VfxReviewPreviewWidget _preview;
	private bool _rendererWasVisible;
	private bool _overlayWasVisible;

	private VfxReviewViewport( SceneViewportWidget viewport, SceneEditorSession document ) : base( viewport )
	{
		_viewport = viewport;
		_document = document;
		Layout = Layout.Column();
		var controls = Layout.AddRow();
		_toggle = controls.Add( new Button( "Aperçu VFX", "play_circle" ) { Clicked = Toggle } );
		controls.AddStretchCell();
	}

	[EditorEvent.Frame]
	private static void Frame()
	{
		var document = SceneEditorSession.Active;
		var view = SceneViewWidget.Current;
		var viewport = view.IsValid() && view.Session == document ? view.LastSelectedViewportWidget : null;
		var valid = viewport.IsValid() && viewport.Visible && !viewport.State.Is2D
			&& VfxReviewPreviewWidget.Supports( document );

		if ( _active.IsValid() && (!valid || _active._viewport != viewport || _active._document != document) )
			_active.Destroy();

		if ( !valid )
			return;

		if ( !_active.IsValid() )
			_active = viewport.Layout.Add( new VfxReviewViewport( viewport, document ) );

		_active._preview?.TickPreview();
	}

	private void Toggle()
	{
		if ( _preview.IsValid() )
		{
			RestoreViewport();
			return;
		}

		_rendererWasVisible = _viewport.Renderer.Visible;
		_overlayWasVisible = _viewport.Overlay.Visible;
		_preview = Layout.Add( new VfxReviewPreviewWidget( this, _document ), 1 );
		_viewport.Renderer.Visible = false;
		_viewport.Overlay.Visible = false;
		_toggle.Text = "Revenir à la vue 3D";
	}

	private void RestoreViewport()
	{
		if ( _preview is null )
			return;

		_preview.Destroy();
		_preview = null;
		if ( _viewport.IsValid() )
		{
			if ( _viewport.Renderer.IsValid() )
				_viewport.Renderer.Visible = _rendererWasVisible;
			if ( _viewport.Overlay.IsValid() )
				_viewport.Overlay.Visible = _overlayWasVisible;
		}
		if ( _toggle.IsValid() )
			_toggle.Text = "Aperçu VFX";
	}

	public override void OnDestroyed()
	{
		RestoreViewport();
		if ( _active == this )
			_active = null;
		base.OnDestroyed();
	}
}
