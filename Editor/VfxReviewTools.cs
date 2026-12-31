using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json.Nodes;
using Editor.Mcp;

namespace Shura.EditorTools;

[McpToolset( "shura_vfx", "Synchronisation et contrôle rapide des effets visuels de Shura." )]
public static partial class VfxReviewTools
{
	private const string ReviewScene = "scenes/vfx-review.scene";
	private const string SurfaceTag = "vfx-review-surface";
	private static double _nextScan;
	private static string _autoSyncError;

	/// <summary>Actualise la scène VFX Review à partir des assets VFX du projet.</summary>
	[McpTool( "vfx_review_sync" )]
	public static object SyncReview()
	{
		var session = RequireReviewSession();
		var elements = Discover();
		var changed = Sync( session, elements );
		return new { changed, elements = elements.Select( x => new { x.Folder, effects = x.Effects.Count, surfaces = x.Surfaces.Count } ) };
	}

	[EditorEvent.Frame]
	private static void AutoSyncReview()
	{
		var session = SceneEditorSession.Active;
		if ( session?.IsPlaying != false || session.HasUnsavedChanges )
			return;

		var now = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
		if ( now < _nextScan || GetHud( session ) is null )
			return;

		_nextScan = now + 1.5;
		try
		{
			Sync( session, Discover() );
			_autoSyncError = null;
		}
		catch ( Exception error )
		{
			if ( _autoSyncError != error.Message )
				Log.Warning( $"VFX Review · {error.Message}" );
			_autoSyncError = error.Message;
		}
	}

	private static SceneEditorSession RequireReviewSession()
	{
		var session = SceneEditorSession.Active;
		if ( session is null || GetHud( session ) is null || session.IsPlaying )
			throw new InvalidOperationException( "Ouvrir VFX Review en mode édition pour actualiser son catalogue." );
		if ( session.HasUnsavedChanges )
			throw new InvalidOperationException( "Enregistrer les modifications de VFX Review avant d’actualiser le catalogue." );
		return session;
	}

	private static VfxReviewHud GetHud( SceneEditorSession session )
	{
		if ( session?.Scene?.Source?.ResourcePath != ReviewScene )
			return null;

		return session.Scene.GetAllComponents<VfxReviewHud>().SingleOrDefault();
	}

	private static List<ReviewEntry> Discover()
	{
		var assetsPath = Path.GetFullPath( Path.Combine( Project.Current.RootDirectory.FullName, "Assets" ) ) + Path.DirectorySeparatorChar;
		var entries = new SortedDictionary<string, ReviewEntry>( StringComparer.OrdinalIgnoreCase );
		foreach ( var asset in AssetSystem.All.Where( item => item.Path.StartsWith( "vfx/", StringComparison.OrdinalIgnoreCase ) )
			.OrderBy( item => item.Path, StringComparer.OrdinalIgnoreCase ) )
		{
			var path = asset.Path;
			var folder = ElementFolder( path );
			if ( folder is null || asset.IsDeleted || asset.IsCloud )
				continue;

			var isEffect = path.EndsWith( ".prefab", StringComparison.OrdinalIgnoreCase ) && path.Count( c => c == '/' ) == 2;
			var isSpell = path.EndsWith( ".prefab", StringComparison.OrdinalIgnoreCase )
				&& path.StartsWith( $"vfx/{folder}/spells/", StringComparison.OrdinalIgnoreCase );
			var isSurface = path.EndsWith( ".vmat", StringComparison.OrdinalIgnoreCase ) && asset.Tags.Contains( SurfaceTag );
			if ( (!isEffect && !isSurface && !isSpell) || !File.Exists( Path.Combine( assetsPath, path ) ) )
				continue;

			if ( isEffect && PrefabFile.Load( path ) is { } prefab && HasReviewEffect( prefab ) )
				GetEntry( folder ).Effects.Add( prefab );
			else if ( isSurface && Material.Load( path ) is { } material )
			{
				if ( path == global::SpellVfx.ClientVfxSystem.CorruptionSurfacePreviewPath )
					global::SpellVfx.ClientVfxSystem.BindCorruptionFlow( material );
				GetEntry( folder ).Surfaces.Add( material );
			}
			else if ( isSpell && TechniqueCatalog.FindByVisualPrefab( path ) is null
				&& PrefabFile.Load( path ) is { } spell
				&& ProjectileVfxComposition.IsDeclaredBy( spell ) )
				GetEntry( folder ).ProjectileVariants.Add( spell );
		}

		return entries.Values.ToList();

		ReviewEntry GetEntry( string folder )
		{
			if ( !entries.TryGetValue( folder, out var entry ) )
				entries.Add( folder, entry = new ReviewEntry( folder ) );
			return entry;
		}
	}

	private static string ElementFolder( string path )
	{
		if ( path is null || !path.StartsWith( "vfx/", StringComparison.OrdinalIgnoreCase ) )
			return null;

		var end = path.IndexOf( '/', 4 );
		return end > 4 ? path[4..end] : null;
	}

	private static bool HasReviewEffect( PrefabFile prefab ) =>
		prefab.RootObject?["Enabled"]?.GetValue<bool>() != false &&
		prefab.RootObject?["Components"] is JsonArray components && components.Any( component =>
			component?["__enabled"]?.GetValue<bool>() != false &&
			component?["__type"]?.GetValue<string>() is { } name &&
			TypeLibrary.GetType( name )?.TargetType is { } type && typeof( VfxReviewEffect ).IsAssignableFrom( type ) );

	internal static string[] ReviewFolders() => Discover().Select( entry => entry.Folder ).ToArray();

	private static bool Sync( SceneEditorSession session, List<ReviewEntry> entries )
	{
		var hud = GetHud( session );
		var existing = hud.GameObject.Children.Select( child => child.Components.Get<VfxReviewElement>( FindMode.EverythingInSelf ) )
			.Concat( hud.Elements ).Where( element => element.IsValid() ).Distinct().ToArray();
		var known = existing.ToDictionary( item => item, item => item.ElementFolder ?? ExistingFolder( item ) );
		var active = new List<VfxReviewElement>();
		var changed = false;
		foreach ( var entry in entries )
		{
			var element = existing.FirstOrDefault( item => string.Equals( known[item], entry.Folder, StringComparison.OrdinalIgnoreCase ) );
			if ( !element.IsValid() )
			{
				var name = entry.Folder.Equals( "fire", StringComparison.OrdinalIgnoreCase ) ? "Feu"
					: CultureInfo.InvariantCulture.TextInfo.ToTitleCase( entry.Folder.Replace( '-', ' ' ).Replace( '_', ' ' ) );
				var child = new GameObject( hud.GameObject, true, name );
				element = child.Components.Create<VfxReviewElement>();
				element.ElementName = name;
				changed = true;
			}

			changed |= Assign( element, entry );
			active.Add( element );
		}

		// If an asset disappears, hide its empty entry while keeping the element's authored display name.
		var ordered = hud.Elements.Where( item => item.IsValid() && (active.Contains( item ) || known.GetValueOrDefault( item ) is null) )
			.Concat( active ).Distinct().ToList();
		if ( !hud.Elements.SequenceEqual( ordered ) )
		{
			hud.Elements = ordered;
			changed = true;
		}

		foreach ( var inactive in existing.Where( item => known[item] is not null && !active.Contains( item ) ) )
			changed |= Assign( inactive, new ReviewEntry( known[inactive] ) );

		if ( changed )
		{
			session.HasUnsavedChanges = true;
			session.Save( false );
		}
		return changed;
	}

	private static string ExistingFolder( VfxReviewElement element ) =>
		element.Effects.Select( item => ElementFolder( item?.ResourcePath ) )
			.Concat( element.SurfaceMaterials.Select( item => ElementFolder( item?.Name ) ) ).FirstOrDefault( x => x is not null );

	private static bool Assign( VfxReviewElement element, ReviewEntry entry )
	{
		var effects = PreserveOrder( element.Effects, entry.Effects, x => x.ResourcePath );
		var surfaces = PreserveOrder( element.SurfaceMaterials, entry.Surfaces, x => x.Name );
		var variants = PreserveOrder( element.ProjectileVariants, entry.ProjectileVariants, x => x.ResourcePath );
		if ( element.ElementFolder == entry.Folder &&
			element.Effects.Select( x => x?.ResourcePath ).SequenceEqual( effects.Select( x => x.ResourcePath ) ) &&
			element.SurfaceMaterials.Select( x => x?.Name ).SequenceEqual( surfaces.Select( x => x.Name ) ) &&
			element.ProjectileVariants.Select( x => x?.ResourcePath ).SequenceEqual( variants.Select( x => x.ResourcePath ) ) )
			return false;

		element.ElementFolder = entry.Folder;
		element.Effects = effects;
		element.SurfaceMaterials = surfaces;
		element.ProjectileVariants = variants;
		return true;
	}

	private static List<T> PreserveOrder<T>( IEnumerable<T> existing, IEnumerable<T> discovered, Func<T, string> key ) where T : class
	{
		var byPath = discovered.ToDictionary( key, StringComparer.OrdinalIgnoreCase );
		var ordered = new List<T>();
		foreach ( var item in existing )
			if ( item is not null && byPath.Remove( key( item ), out var updated ) )
				ordered.Add( updated );
		ordered.AddRange( byPath.Values );
		return ordered;
	}

	private sealed record ReviewEntry( string Folder )
	{
		internal List<PrefabFile> Effects { get; } = [];
		internal List<Material> Surfaces { get; } = [];
		internal List<PrefabFile> ProjectileVariants { get; } = [];
	}
}
