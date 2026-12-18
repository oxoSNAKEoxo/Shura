using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Editor.Mcp;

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
	private static readonly Regex FbxImposterMaterial = new( @"\bM[I]?_[A-Za-z0-9_]+(?:Imposter|Impostor|Billboard)\b", RegexOptions.IgnoreCase );
	private static readonly Regex RenderMeshFileName = new( @"filename\s*=\s*""([^""]+\.fbx)""", RegexOptions.IgnoreCase );
	private static readonly Regex RenderMeshImportScale = new( @"import_scale\s*=\s*([^\r\n]+)" );
	private static readonly Regex FbxLodMeshName = new( @"\b(?!UCX_)[A-Za-z0-9_]+_LOD([0-6])\b" );
	private static readonly Regex RenderMeshListBlock = new( @"(?s)\t\t\t\{\s*\r?\n\t\t\t\t_class = ""RenderMeshList"".*?\r?\n\t\t\t\}," );
	private static readonly Regex LodGroupListBlock = new( @"(?s)\t\t\t\{\s*\r?\n\t\t\t\t_class = ""LODGroupList"".*?\r?\n\t\t\t\}," );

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

		float[] geometry = [0, Lod1, Lod2, Lod3, Lod4, Lod5, Lod6];
		if ( lodCount > geometry.Length || Thresholds.Count( source ) != lodCount )
			throw new InvalidOperationException( $"Structure des LOD inattendue dans {Path.GetFileName( file )}." );

		int slot = -1;
		return Thresholds.Replace( source, match =>
		{
			if ( ++slot == 0 )
				return match.Value;

			return match.Groups[1].Value + geometry[slot].ToString( "0.0######", CultureInfo.InvariantCulture );
		} );
	}

	internal string SyncFromFbx( string vmdlFile, string source, string assetsPath )
	{
		var fileMatch = RenderMeshFileName.Match( source );
		if ( !fileMatch.Success )
			return source;

		string fbxRel = fileMatch.Groups[1].Value;
		string fbxAbs = Path.GetFullPath( fbxRel, assetsPath );
		if ( !File.Exists( fbxAbs ) )
			return source;

		string fbxText = Encoding.ASCII.GetString( File.ReadAllBytes( fbxAbs ) );
		var byLevel = new Dictionary<int, string>();
		foreach ( Match m in FbxLodMeshName.Matches( fbxText ) )
		{
			if ( int.TryParse( m.Groups[1].Value, out int lvl ) && !byLevel.ContainsKey( lvl ) )
				byLevel[lvl] = m.Value;
		}

		if ( byLevel.Count <= 1 || !byLevel.ContainsKey( 0 ) )
			return source;

		var levels = byLevel.Keys.OrderBy( k => k ).ToList();
		// Drop the coarsest FBX LOD when it is a legacy 2D billboard / imposter card.
		if ( levels.Count >= 3 && (BillboardMaterial.IsMatch( source ) || FbxImposterMaterial.IsMatch( fbxText )) )
			levels.RemoveAt( levels.Count - 1 );

		if ( levels.Count <= 1 )
			return source;

		string scale = RenderMeshImportScale.Match( source ) is { Success: true } sm
			? sm.Groups[1].Value.Trim()
			: "0.39370078740157477";

		float[] thresholds = [0f, Lod1, Lod2, Lod3, Lod4, Lod5, Lod6];
		var renderMeshSb = new StringBuilder();
		renderMeshSb.AppendLine( "\t\t\t{" );
		renderMeshSb.AppendLine( "\t\t\t\t_class = \"RenderMeshList\"" );
		renderMeshSb.AppendLine( "\t\t\t\tchildren =" );
		renderMeshSb.AppendLine( "\t\t\t\t[" );
		foreach ( int lvl in levels )
		{
			string meshName = byLevel[lvl];
			renderMeshSb.AppendLine( "\t\t\t\t\t{" );
			renderMeshSb.AppendLine( "\t\t\t\t\t\t_class = \"RenderMeshFile\"" );
			renderMeshSb.AppendLine( $"\t\t\t\t\t\tname = \"{meshName}\"" );
			renderMeshSb.AppendLine( $"\t\t\t\t\t\tfilename = \"{fbxRel}\"" );
			renderMeshSb.AppendLine( $"\t\t\t\t\t\timport_scale = {scale}" );
			renderMeshSb.AppendLine( "\t\t\t\t\t\timport_filter =" );
			renderMeshSb.AppendLine( "\t\t\t\t\t\t{" );
			renderMeshSb.AppendLine( "\t\t\t\t\t\t\texclude_by_default = true" );
			renderMeshSb.AppendLine( "\t\t\t\t\t\t\texception_list =" );
			renderMeshSb.AppendLine( "\t\t\t\t\t\t\t[" );
			renderMeshSb.AppendLine( $"\t\t\t\t\t\t\t\t\"{meshName}\"," );
			renderMeshSb.AppendLine( "\t\t\t\t\t\t\t]" );
			renderMeshSb.AppendLine( "\t\t\t\t\t\t}" );
			renderMeshSb.AppendLine( "\t\t\t\t\t}," );
		}
		renderMeshSb.AppendLine( "\t\t\t\t]" );
		renderMeshSb.Append( "\t\t\t}," );

		var lodGroupSb = new StringBuilder();
		lodGroupSb.AppendLine( "\t\t\t{" );
		lodGroupSb.AppendLine( "\t\t\t\t_class = \"LODGroupList\"" );
		lodGroupSb.AppendLine( "\t\t\t\tchildren =" );
		lodGroupSb.AppendLine( "\t\t\t\t[" );
		for ( int i = 0; i < levels.Count && i < thresholds.Length; i++ )
		{
			string meshName = byLevel[levels[i]];
			string thresh = thresholds[i].ToString( "0.0######", CultureInfo.InvariantCulture );
			lodGroupSb.AppendLine( "\t\t\t\t\t{" );
			lodGroupSb.AppendLine( "\t\t\t\t\t\t_class = \"LODGroup\"" );
			lodGroupSb.AppendLine( $"\t\t\t\t\t\tswitch_threshold = {thresh}" );
			lodGroupSb.AppendLine( "\t\t\t\t\t\tmeshes =" );
			lodGroupSb.AppendLine( "\t\t\t\t\t\t[" );
			lodGroupSb.AppendLine( $"\t\t\t\t\t\t\t\"{meshName}\"," );
			lodGroupSb.AppendLine( "\t\t\t\t\t\t]" );
			lodGroupSb.AppendLine( "\t\t\t\t\t}," );
		}
		lodGroupSb.AppendLine( "\t\t\t\t]" );
		lodGroupSb.Append( "\t\t\t}," );

		string updated = RenderMeshListBlock.Replace( source, renderMeshSb.ToString(), 1 );
		if ( LodGroupListBlock.IsMatch( updated ) )
			updated = LodGroupListBlock.Replace( updated, lodGroupSb.ToString(), 1 );
		else
			updated = updated.Replace( "\t\t]\r\n\t\tmodel_archetype", lodGroupSb.ToString() + "\r\n\t\t]\r\n\t\tmodel_archetype" )
				.Replace( "\t\t]\n\t\tmodel_archetype", lodGroupSb.ToString() + "\n\t\t]\n\t\tmodel_archetype" );

		updated = Regex.Replace(
			updated,
			@"[ \t]*\{\s*\r?\n[ \t]*from\s*=\s*""mi_[^""]+_impostor\.vmat""\s*\r?\n[ \t]*to\s*=\s*""materials/vegetation/impostors/[^""]+""\s*\r?\n[ \t]*\},?\r?\n",
			"",
			RegexOptions.IgnoreCase );

		return updated;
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

	public int Apply( LodGroupProfile group ) => Apply( group, out _ );

	public int Apply( LodGroupProfile group, out string impostorNote )
	{
		var directories = ResolveGroups()[group];
		if ( directories.Length == 0 )
			throw new InvalidOperationException( $"Ajoute au moins un dossier au groupe « {group.Name} »." );

		var files = directories.SelectMany( directory => Directory.EnumerateFiles( directory, "*.vmdl", SearchOption.AllDirectories ) )
			.Distinct( StringComparer.OrdinalIgnoreCase )
			.ToArray();
		var edits = new List<(string Path, string Before, string After)>();
		foreach ( var file in files )
		{
			if ( file.Contains( "impostor", StringComparison.OrdinalIgnoreCase ) )
				continue;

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
				var asset = AssetSystem.FindByPath( Path.GetRelativePath( AssetsPath, edit.Path ).Replace( '\\', '/' ) );
				asset?.Compile( false );
			}

			EditorUtility.SaveProjectSettings( this, ConfigFile );
		}
		catch
		{
			foreach ( var edit in edits.Take( applied ) )
				File.WriteAllText( edit.Path, edit.Before );

			throw;
		}

		impostorNote = SyncForestImpostors( group, directories, files );
		return edits.Count;
	}

	private static string SyncForestImpostors( LodGroupProfile group, string[] directories, string[] files )
	{
		var scene = SceneEditorSession.Active?.Scene;
		if ( scene is null )
			return null;

		var forests = scene.GetAllComponents<Shura.InstancedTreeForest>().ToArray();
		if ( forests.Length == 0 )
			return null;

		int maxLodCount = 0;
		foreach ( var file in files )
		{
			if ( file.Contains( "impostor", StringComparison.OrdinalIgnoreCase ) )
				continue;
			int count = Regex.Matches( File.ReadAllText( file ), @"\b_class\s*=\s*""LODGroup""" ).Count;
			if ( count > maxLodCount )
				maxLodCount = count;
		}

		float[] thresholds = [0f, group.Lod1, group.Lod2, group.Lod3, group.Lod4, group.Lod5, group.Lod6];
		if ( maxLodCount <= 1 || maxLodCount >= thresholds.Length )
			return null;

		float threshold = thresholds[maxLodCount];
		float start = Math.Clamp( MathF.Round( threshold * 30.5f ), 500f, 30000f );
		float end = start + 1500f;

		int updatedForests = 0;
		foreach ( var forest in forests )
		{
			if ( forest?.Groups is null )
				continue;

			bool usesGroup = forest.Groups.Any( g =>
			{
				if ( g?.ImpostorModel is null || string.IsNullOrWhiteSpace( g.Model?.ResourcePath ) )
					return false;
				string modelAbs = Path.GetFullPath( g.Model.ResourcePath, AssetsPath );
				return directories.Any( dir => Covers( dir, modelAbs ) );
			} );

			if ( !usesGroup )
				continue;

			forest.ImpostorStartDistance = start;
			forest.ImpostorEndDistance = end;
			updatedForests++;
		}

		return updatedForests > 0 ? $"Imposteurs forêt → LOD {maxLodCount} ({start:0})" : null;
	}

	public int SyncFbxLods( LodGroupProfile group )
	{
		var directories = ResolveGroups()[group];
		if ( directories.Length == 0 )
			return 0;

		var files = directories.SelectMany( d => Directory.EnumerateFiles( d, "*.vmdl", SearchOption.AllDirectories ) )
			.Distinct( StringComparer.OrdinalIgnoreCase );

		int updatedCount = 0;
		foreach ( var file in files )
		{
			if ( file.Contains( "impostor", StringComparison.OrdinalIgnoreCase ) )
				continue;

			var source = File.ReadAllText( file );
			var updated = group.SyncFromFbx( file, source, AssetsPath );
			if ( source == updated )
				continue;

			File.WriteAllText( file, updated );
			var asset = AssetSystem.FindByPath( Path.GetRelativePath( AssetsPath, file ).Replace( '\\', '/' ) );
			asset?.Compile( false );
			updatedCount++;
		}

		return updatedCount;
	}

	[McpTool( "sync_vegetation_lods" )]
	public static string McpSyncVegetationLods()
	{
		var settings = Load();
		int total = 0;
		var summary = new List<string>();
		foreach ( var name in new[] { "Arbres", "Plantes", "Buissons", "Herbes et couvre-sol" } )
		{
			var g = settings.Groups.FirstOrDefault( x => string.Equals( x.Name, name, StringComparison.OrdinalIgnoreCase ) );
			if ( g is null ) continue;
			int n = settings.SyncFbxLods( g );
			total += n;
			summary.Add( $"{name}={n}" );
		}
		return $"Synced {total} vmdl files ({string.Join( ", ", summary )})";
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
		actions.Add( new Button( "Sync LODs depuis FBX", "auto_fix_high" ) { Clicked = SyncGroupFromFbx } );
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
			nameof( LodGroupProfile.Lod5 ), nameof( LodGroupProfile.Lod6 ) } )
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
			int count = _settings.Apply( _selected, out var impostorNote );
			RebuildSelector( _selected );
			string msg = count == 0
				? $"« {_selected.Name} » enregistré. Les modèles avec LOD utilisent déjà ces seuils."
				: $"« {_selected.Name} » appliqué à {count} modèles. s&box les recompile.";
			return string.IsNullOrEmpty( impostorNote ) ? msg : $"{msg} {impostorNote}.";
		} );
	}

	private void SyncGroupFromFbx()
	{
		Run( () =>
		{
			int count = _settings.SyncFbxLods( _selected );
			return $"« {_selected.Name} » : {count} modèles synchronisés depuis leurs FBX et recompilés.";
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
