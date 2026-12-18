using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Editor;
using Sandbox;

namespace Shura.EditorTools;

public sealed class TreeImpostorWindowConfig
{
	[Title( "Grille octaédrique (NxN)" ), Range( 4, 16 )]
	public int GridSize { get; set; } = 8;

	[Title( "Résolution Atlas" )]
	public int AtlasResolution { get; set; } = 1024;

	[Title( "Dilatation bords (passes)" ), Range( 0, 32 )]
	public int DilationPasses { get; set; } = 12;

	[Title( "Luminosité Albedo" ), Range( 0.5f, 2.0f )]
	public float AlbedoBrightness { get; set; } = 1.20f;

	[Title( "Modèles .vmdl (un par ligne)" ), TextArea]
	public string ModelPaths { get; set; } = "";
}

[EditorApp( "Impostors Arbres", "forest", "Générer automatiquement des billboards / impostors pour n'importe quel modèle .vmdl." )]
internal sealed class TreeImpostorGeneratorWindow : BaseWindow
{
	private readonly TreeImpostorWindowConfig _config = new();
	private readonly ControlSheet _sheet;
	private readonly Label _status;

	public TreeImpostorGeneratorWindow()
	{
		WindowTitle = "Générateur d'Impostors (Arbres)";
		DeleteOnClose = true;
		Size = new Vector2( 580, 560 );

		Layout = Layout.Column();
		Layout.Margin = 12;
		Layout.Spacing = 8;

		var intro = new Label( "Génère automatiquement un atlas 2×2 (Color, Opacity, Normal), un mesh .obj léger, un matériau .vmat et un .vmdl pour chaque arbre." );
		intro.WordWrap = true;
		Layout.Add( intro );

		_sheet = new ControlSheet();
		_sheet.AddObject( _config.GetSerialized() );
		Layout.Add( _sheet );

		var row1 = Layout.Row();
		row1.Spacing = 6;
		row1.Add( new Button( "Charger depuis la scène (InstancedTreeForest)" ) { Clicked = LoadFromActiveScene } );
		row1.Add( new Button( "Ajouter un dossier..." ) { Clicked = AddFolderDialog } );
		Layout.Add( row1 );

		var row2 = Layout.Row();
		row2.Spacing = 6;
		row2.Add( new Button( "Générer les Impostors" ) { Clicked = GenerateAll } );
		row2.Add( new Button( "Lier automatiquement à InstancedTreeForest" ) { Clicked = LinkActiveScene } );
		Layout.Add( row2 );

		_status = new Label( "Prêt." );
		_status.WordWrap = true;
		Layout.Add( _status );
		Layout.AddStretchCell();
	}

	private void LoadFromActiveScene()
	{
		var scene = SceneEditorSession.Active?.Scene;
		if ( scene is null )
		{
			_status.Text = "Aucune scène active.";
			return;
		}

		var paths = scene.GetAllComponents<InstancedTreeForest>()
			.SelectMany( f => f.Groups ?? Enumerable.Empty<TreeModelGroup>() )
			.Select( g => g?.Model?.ResourcePath )
			.Where( p => !string.IsNullOrEmpty( p ) )
			.Distinct( StringComparer.OrdinalIgnoreCase )
			.OrderBy( p => p, StringComparer.OrdinalIgnoreCase )
			.ToList();

		_config.ModelPaths = string.Join( '\n', paths );
		_sheet.Clear( true );
		_sheet.AddObject( _config.GetSerialized() );
		_status.Text = $"{paths.Count} modèle(s) chargé(s) depuis la scène.";
	}

	private void AddFolderDialog()
	{
		var fd = new FileDialog( this );
		fd.Title = "Choisir un dossier de modèles d'arbres";
		fd.Directory = Path.Combine( TreeImpostorGenerator.AssetsRoot, "models" );
		fd.SetFindDirectory();
		if ( !fd.Execute() || string.IsNullOrEmpty( fd.SelectedFile ) )
			return;

		var found = Directory.EnumerateFiles( fd.SelectedFile, "*.vmdl", SearchOption.AllDirectories )
			.Where( f => !f.EndsWith( "_impostor.vmdl", StringComparison.OrdinalIgnoreCase ) )
			.Select( f => Path.GetRelativePath( TreeImpostorGenerator.AssetsRoot, f ).Replace( '\\', '/' ) );

		var existing = (_config.ModelPaths ?? "")
			.Split( '\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries )
			.Concat( found )
			.Distinct( StringComparer.OrdinalIgnoreCase )
			.OrderBy( p => p, StringComparer.OrdinalIgnoreCase )
			.ToList();

		_config.ModelPaths = string.Join( '\n', existing );
		_sheet.Clear( true );
		_sheet.AddObject( _config.GetSerialized() );
		_status.Text = $"{existing.Count} modèle(s) dans la liste.";
	}

	private void GenerateAll()
	{
		var paths = (_config.ModelPaths ?? "")
			.Split( '\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries );
		if ( paths.Length == 0 )
		{
			_status.Text = "Ajoute au moins un chemin .vmdl ou charge depuis la scène.";
			return;
		}

		try
		{
			var opts = new TreeImpostorOptions
			{
				GridSize = _config.GridSize,
				AtlasResolution = _config.AtlasResolution,
				DilationPasses = _config.DilationPasses,
				AlbedoBrightness = _config.AlbedoBrightness
			};
			var results = TreeImpostorGenerator.GenerateForModels( paths, opts );
			_status.Text = $"Succès : {results.Count} impostor(s) généré(s) dans models/vegetation/impostors/.";
		}
		catch ( Exception ex )
		{
			_status.Text = $"Erreur : {ex.Message}";
			Log.Warning( ex, "TreeImpostorGenerator failed" );
		}
	}

	private void LinkActiveScene()
	{
		var scene = SceneEditorSession.Active?.Scene;
		if ( scene is null )
		{
			_status.Text = "Aucune scène active.";
			return;
		}

		int count = 0;
		foreach ( var forest in scene.GetAllComponents<InstancedTreeForest>() )
		{
			forest.AutoLinkImpostorModels();
			count++;
		}
		_status.Text = count > 0
			? $"Impostors liés sur {count} composant(s) InstancedTreeForest."
			: "Aucun composant InstancedTreeForest trouvé dans la scène.";
	}
}
