using System;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace Shura.EditorTools;

// Read the first version of the tree profile when a project upgrades.
internal sealed class TreeLodSettings : ConfigData
{
	public float Lod1 { get; set; } = 16;
	public float Lod2 { get; set; } = 36;
	public float Lod3 { get; set; } = 72;
	public float Lod4 { get; set; } = 110;
	public float Billboard { get; set; } = 150;
}

public sealed class LodGroupProfile
{
	[Title( "Nom du groupe" )] public string Name { get; set; } = "";
	[Title( "Dossiers" ), TextArea] public string Folders { get; set; } = "";
	[Title( "LOD 1" )] public float Lod1 { get; set; } = 12;
	[Title( "LOD 2" )] public float Lod2 { get; set; } = 28;
	[Title( "LOD 3" )] public float Lod3 { get; set; } = 55;
	[Title( "LOD 4" )] public float Lod4 { get; set; } = 100;
	[Title( "LOD 5" )] public float Lod5 { get; set; } = 180;
	[Title( "LOD 6" )] public float Lod6 { get; set; } = 320;
	[Title( "Billboard / imposteur" )] public float Billboard { get; set; } = 150;

	internal string[] FolderPaths => (Folders ?? "").Split( '\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries );

	private static readonly Regex LodNodes = new( @"\b_class\s*=\s*""LODGroup""" );
	private static readonly Regex Thresholds = new( @"(?m)^([ \t]*switch_threshold[ \t]*=[ \t]*)[+-]?(?:\d+(?:\.\d*)?|\.\d+)(?:[eE][+-]?\d+)?" );
	private static readonly Regex BillboardMaterial = new( @"\bto\s*=\s*""materials/[^""]*/(?:billboards|imposters|impostors)/", RegexOptions.IgnoreCase );

	internal void ValidateThresholds()
	{
		float previous = 0;
		foreach ( var threshold in new[] { Lod1, Lod2, Lod3, Lod4, Lod5, Lod6 } )
		{
			if ( !float.IsFinite( threshold ) || threshold <= previous )
				throw new InvalidOperationException( $"Les seuils 3D de « {Name} » doivent être strictement croissants." );

			previous = threshold;
		}

		if ( !float.IsFinite( Billboard ) || Billboard <= 0 )
			throw new InvalidOperationException( $"Le seuil de billboard de « {Name} » doit être positif." );
	}

	internal string UpdateModel( string file, string source )
	{
		int lodCount = LodNodes.Count( source );
		if ( lodCount <= 1 )
			return source;

		bool hasBillboard = BillboardMaterial.IsMatch( source );
		float[] geometry = [0, Lod1, Lod2, Lod3, Lod4, Lod5, Lod6];
		int lastGeometry = lodCount - (hasBillboard ? 2 : 1);
		if ( lastGeometry >= geometry.Length || Thresholds.Count( source ) != lodCount )
			throw new InvalidOperationException( $"Structure des LOD inattendue dans {Path.GetFileName( file )}." );
		if ( hasBillboard && Billboard <= geometry[lastGeometry] )
			throw new InvalidOperationException( $"Le seuil de billboard doit dépasser le dernier LOD 3D de {Path.GetFileName( file )}." );

		int slot = -1;
		return Thresholds.Replace( source, match =>
		{
			if ( ++slot == 0 )
				return match.Value;

			float value = hasBillboard && slot == lodCount - 1 ? Billboard : geometry[slot];
			return match.Groups[1].Value + value.ToString( "0.0######", CultureInfo.InvariantCulture );
		} );
	}
}

public sealed class LodGroupsSettings : ConfigData
{
	private const string ConfigFile = "LodGroups.config";
	public List<LodGroupProfile> Groups { get; set; } = [];

	private static string AssetsPath => Path.Combine(
		(Project.Current ?? throw new InvalidOperationException( "Ouvre le projet Shura." )).RootDirectory.FullName,
		"Assets" );

	internal static string ModelsPath => Path.Combine( AssetsPath, "models" );

	public static LodGroupsSettings Load()
	{
		if ( File.Exists( Path.Combine( AssetsPath, "..", "ProjectSettings", ConfigFile ) ) )
			return EditorUtility.LoadProjectSettings<LodGroupsSettings>( ConfigFile );

		var trees = EditorUtility.LoadProjectSettings<TreeLodSettings>( "TreeLods.config" );
		return new LodGroupsSettings
		{
			Groups =
			[
				new() { Name = "Arbres", Folders = "models/vegetation/trees", Lod1 = trees.Lod1, Lod2 = trees.Lod2,
					Lod3 = trees.Lod3, Lod4 = trees.Lod4, Billboard = trees.Billboard },
				new() { Name = "Plantes", Folders = "models/vegetation/plants" },
				new() { Name = "Buissons", Folders = "models/vegetation/bush" },
				new() { Name = "Herbes et couvre-sol", Folders = "models/vegetation/grass\nmodels/vegetation/groundCover" },
				new() { Name = "Lianes", Folders = "models/vegetation/vines" },
				new() { Name = "Rochers", Folders = "models/vegetation/rocks" },
				new() { Name = "Accessoires", Folders = "models/environment/props" }
			]
		};
	}

	private Dictionary<LodGroupProfile, string[]> ResolveGroups()
	{
		var names = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
		var result = new Dictionary<LodGroupProfile, string[]>();

		foreach ( var group in Groups )
		{
			if ( string.IsNullOrWhiteSpace( group.Name ) || !names.Add( group.Name.Trim() ) )
				throw new InvalidOperationException( "Chaque groupe doit avoir un nom unique." );

			group.ValidateThresholds();
			var directories = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
			foreach ( var relative in group.FolderPaths )
			{
				string directory = Path.TrimEndingDirectorySeparator( Path.GetFullPath( relative, AssetsPath ) );
				if ( Path.IsPathRooted( relative ) || !IsModelDirectory( directory ) )
					throw new InvalidOperationException( $"Dossier de modèles introuvable pour « {group.Name} » ({relative})." );

				foreach ( var other in result )
				{
					if ( other.Value.Any( root => Covers( root, directory ) || Covers( directory, root ) ) )
						throw new InvalidOperationException( $"Le dossier {relative} chevauche le groupe « {other.Key.Name} »." );
				}

				directories.Add( directory );
			}

			result.Add( group, directories.ToArray() );
		}

		return result;
	}

	private static bool IsModelDirectory( string directory )
	{
		return directory.StartsWith( ModelsPath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase )
			&& Directory.Exists( directory );
	}

	internal static bool AddFolder( LodGroupProfile group, string path )
	{
		string directory = Path.TrimEndingDirectorySeparator( Path.GetFullPath( path, AssetsPath ) );
		if ( !IsModelDirectory( directory ) )
			throw new InvalidOperationException( "Choisis un sous-dossier dans Assets/models." );

		var folders = group.FolderPaths;
		string relative = Path.GetRelativePath( AssetsPath, directory ).Replace( Path.DirectorySeparatorChar, '/' );
		if ( folders.Any( folder => string.Equals( folder.Replace( '\\', '/' ).TrimEnd( '/' ), relative, StringComparison.OrdinalIgnoreCase ) ) )
			return false;

		group.Folders = string.Join( '\n', folders.Append( relative ) );
		return true;
	}

	private static bool Covers( string root, string path )
	{
		return string.Equals( root, path, StringComparison.OrdinalIgnoreCase )
			|| path.StartsWith( root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase );
	}

	public void Save()
	{
		ResolveGroups();
		EditorUtility.SaveProjectSettings( this, ConfigFile );
	}

	public int Apply( LodGroupProfile group )
	{
		var directories = ResolveGroups()[group];
		if ( directories.Length == 0 )
			throw new InvalidOperationException( $"Ajoute au moins un dossier au groupe « {group.Name} »." );

		var files = directories.SelectMany( directory => Directory.EnumerateFiles( directory, "*.vmdl", SearchOption.AllDirectories ) )
			.Distinct( StringComparer.OrdinalIgnoreCase );
		var edits = new List<(string Path, string Before, string After)>();
		foreach ( var file in files )
		{
			var source = File.ReadAllText( file );
			var updated = group.UpdateModel( file, source );
			if ( source != updated )
				edits.Add( (file, source, updated) );
		}

		if ( global::Editor.ModelEditor.ModelDoc.Open
			&& global::Editor.ModelEditor.ModelDoc.ModelAsset is { } openModel
			&& edits.Any( edit => string.Equals( edit.Path, openModel.AbsolutePath, StringComparison.OrdinalIgnoreCase ) ) )
		{
			throw new InvalidOperationException( $"Enregistre ou ferme {openModel.Name} dans ModelDoc, puis applique le groupe." );
		}

		int applied = 0;
		try
		{
			foreach ( var edit in edits )
			{
				applied++;
				File.WriteAllText( edit.Path, edit.After );
			}

			EditorUtility.SaveProjectSettings( this, ConfigFile );
		}
		catch
		{
			foreach ( var edit in edits.Take( applied ) )
				File.WriteAllText( edit.Path, edit.Before );

			throw;
		}

		return edits.Count;
	}
}

[EditorApp( "Groupes de LOD", "park", "Régler les seuils de LOD par groupe de modèles." )]
internal sealed class LodGroupsWindow : BaseWindow
{
	private readonly LodGroupsSettings _settings;
	private readonly ComboBox _groups;
	private readonly Layout _fields;
	private readonly Label _status;
	private readonly Button _apply;
	private readonly Button _remove;
	private readonly Button _chooseFolder;
	private LodGroupProfile _selected;
	private bool _updatingList;

	public LodGroupsWindow()
	{
		WindowTitle = "Groupes de LOD";
		DeleteOnClose = true;
		Size = new Vector2( 580, 530 );
		Layout = Layout.Column();
		Layout.Margin = 16;
		Layout.Spacing = 8;

		_settings = LodGroupsSettings.Load();
		var selector = Layout.AddRow();
		selector.Spacing = 6;
		_groups = selector.Add( new ComboBox( this ), 1 );
		selector.Add( new Button( "Nouveau", "add" ) { Clicked = AddGroup } );
		_remove = selector.Add( new Button( "Retirer", "remove" ) { Clicked = RemoveGroup,
			ToolTip = "Retire le profil de la liste. Les modèles gardent leurs derniers seuils." } );

		var folderActions = Layout.AddRow();
		_chooseFolder = folderActions.Add( new Button( "Choisir un dossier…", "folder_open" ) { Clicked = ChooseFolder } );
		folderActions.AddStretchCell();
		Layout.Add( new Label( "Les sous-dossiers sont inclus. Augmente un seuil pour garder le LOD précédent visible plus loin." ) { WordWrap = true } );
		_fields = Layout.AddColumn();

		var actions = Layout.AddRow();
		actions.Spacing = 6;
		actions.Add( new Button( "Enregistrer les groupes", "save" ) { Clicked = SaveGroups } );
		_apply = actions.Add( new Button( "Appliquer au groupe", "check" ) { Clicked = ApplyGroup } );
		_status = Layout.Add( new Label( "" ) { WordWrap = true } );
		Layout.AddStretchCell();
		RebuildSelector( _settings.Groups.FirstOrDefault() );
	}

	private void RebuildSelector( LodGroupProfile selected )
	{
		_updatingList = true;
		_groups.Clear();
		foreach ( var group in _settings.Groups )
		{
			_groups.AddItem( string.IsNullOrWhiteSpace( group.Name ) ? "(sans nom)" : group.Name, null,
				() => { if ( !_updatingList ) Select( group ); }, null, group == selected );
		}
		_updatingList = false;
		Select( selected );
	}

	private void Select( LodGroupProfile group )
	{
		_selected = group;
		_fields.Clear( true );
		_remove.Enabled = _apply.Enabled = _chooseFolder.Enabled = group is not null;
		if ( group is null )
			return;

		var sheet = new ControlSheet();
		var serialized = group.GetSerialized();
		foreach ( var name in new[] { nameof( LodGroupProfile.Name ), nameof( LodGroupProfile.Folders ), nameof( LodGroupProfile.Lod1 ),
			nameof( LodGroupProfile.Lod2 ), nameof( LodGroupProfile.Lod3 ), nameof( LodGroupProfile.Lod4 ),
			nameof( LodGroupProfile.Lod5 ), nameof( LodGroupProfile.Lod6 ), nameof( LodGroupProfile.Billboard ) } )
			sheet.AddRow( serialized.GetProperty( name ) );

		_fields.Add( sheet );
	}

	private void ChooseFolder()
	{
		var dialog = new FileDialog( this ) { Title = "Choisir un dossier de modèles", Directory = LodGroupsSettings.ModelsPath };
		dialog.SetFindDirectory();
		dialog.SetModeOpen();
		if ( !dialog.Execute() || string.IsNullOrWhiteSpace( dialog.SelectedFile ) )
			return;

		Run( () =>
		{
			if ( !LodGroupsSettings.AddFolder( _selected, dialog.SelectedFile ) )
				return "Ce dossier figure déjà dans le groupe.";

			Select( _selected );
			return "Dossier ajouté au groupe. Enregistre les groupes pour conserver ce changement.";
		} );
	}

	private void AddGroup()
	{
		int index = 1;
		while ( _settings.Groups.Any( group => string.Equals( group.Name, $"Groupe {index}", StringComparison.OrdinalIgnoreCase ) ) )
			index++;

		var group = new LodGroupProfile { Name = $"Groupe {index}" };
		_settings.Groups.Add( group );
		RebuildSelector( group );
		_status.Text = "Renseigne les dossiers et les seuils du nouveau groupe.";
	}

	private void RemoveGroup()
	{
		_settings.Groups.Remove( _selected );
		RebuildSelector( _settings.Groups.FirstOrDefault() );
		_status.Text = "Profil retiré de la liste. Enregistre les groupes pour conserver ce changement.";
	}

	private void SaveGroups()
	{
		Run( () =>
		{
			_settings.Save();
			RebuildSelector( _selected );
			return "Groupes enregistrés.";
		} );
	}

	private void ApplyGroup()
	{
		Run( () =>
		{
			int count = _settings.Apply( _selected );
			RebuildSelector( _selected );
			return count == 0
				? $"« {_selected.Name} » enregistré. Les modèles avec LOD utilisent déjà ces seuils."
				: $"« {_selected.Name} » appliqué à {count} modèles. s&box les recompile.";
		} );
	}

	private void Run( Func<string> action )
	{
		try { _status.Text = action(); }
		catch ( Exception error )
		{
			_status.Text = error.Message;
			Log.Warning( error );
		}
	}
}
