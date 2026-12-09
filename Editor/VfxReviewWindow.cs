using System;

namespace Shura.EditorTools;

[EditorApp( "VFX Review", "auto_awesome", "Actualiser le catalogue VFX et vérifier le rendu des assets." )]
internal sealed class VfxReviewWindow : BaseWindow
{
	private readonly Label _status;
	private readonly ComboBox _elements;
	private string _selectedElement = "";

	public VfxReviewWindow()
	{
		WindowTitle = "VFX Review";
		DeleteOnClose = true;
		Size = new Vector2( 560, 200 );
		Layout = Layout.Column();
		Layout.Margin = 16;
		Layout.Spacing = 8;

		var actions = Layout.AddRow();
		actions.Spacing = 6;
		actions.Add( new Button( "Actualiser la scène", "refresh" ) { Clicked = Sync } );
		_elements = actions.Add( new ComboBox( this ), 1 );
		actions.Add( new Button( "Contrôle rapide", "check" ) { Clicked = Check } );
		_status = Layout.Add( new Label( "" ) { WordWrap = true } );
		Layout.AddStretchCell();
		RefreshElements();
	}

	private void Sync() => ShowResult( () =>
	{
		VfxReviewTools.SyncReview();
		RefreshElements();
		return "Catalogue VFX Review à jour.";
	} );

	private void Check() => ShowResult( () =>
	{
		var report = VfxReviewTools.QuickCheck( _selectedElement );
		foreach ( var result in report.Results.Where( result => !result.Passed ) )
			Log.Warning( $"{result.Kind} · {result.Asset} · {result.Emitter} · {result.Error}" );
		return $"{report.Passed} réussis sur {report.Results.Count}."
			+ (report.Failed > 0 ? $" {report.Failed} à vérifier dans la console." : "");
	} );

	private void RefreshElements()
	{
		var folders = VfxReviewTools.ReviewFolders();
		if ( !folders.Contains( _selectedElement ) )
			_selectedElement = "";
		_elements.Clear();
		_elements.AddItem( "Tous les éléments", null, () => _selectedElement = "", null, _selectedElement == "" );
		foreach ( var folder in folders )
			_elements.AddItem( folder, null, () => _selectedElement = folder, null, _selectedElement == folder );
	}

	private void ShowResult( Func<string> action )
	{
		try
		{
			_status.Text = action();
		}
		catch ( Exception error )
		{
			_status.Text = error.Message;
		}
	}
}
