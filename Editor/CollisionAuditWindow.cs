using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using Editor;
using Editor.Mcp;
using Sandbox;

namespace Shura.EditorTools;

public static class CollisionAudit
{
	public sealed record SceneIssue(
		[property: System.Text.Json.Serialization.JsonIgnore] GameObject Object,
		string ObjectName,
		string ModelPath,
		string IssueKind,
		bool CanAutoAddCollider );

	public sealed record ModelIssue( string ModelPath, string Reason );

	public sealed record AuditSummary(
		string ActiveScene,
		int SceneIssueCount,
		int ModelIssueCount,
		IReadOnlyList<SceneIssue> SceneIssues,
		IReadOnlyList<ModelIssue> ModelIssues );

	private static readonly string[] ExcludedTags =
	[
		"clutter",
		"clutter_painted",
		"shura-clutter-layer",
		"shura-clutter-prefab",
	];

	private static readonly string[] ExcludedModelPrefixes =
	[
		"models/vegetation/bush/",
		"models/vegetation/grass/",
		"models/vegetation/groundcover/",
		"models/vegetation/particle/",
		"models/vegetation/plants/",
		"models/vegetation/vines/",
		"models/dev/",
		"vfx/",
	];

	private static readonly string[] ExcludedComponentTypeNames =
	[
		"ClutterComponent",
		"PlayerController",
		"SkinnedModelRenderer",
		"VfxReviewEffect",
		"VfxCompositeEffect",
		"VfxEffectPlayer",
		"SpellSurfaceLayer",
		"SpellStrokeLayer",
	];

	public static bool IsClutterModelPath( string path )
	{
		if ( string.IsNullOrWhiteSpace( path ) )
			return true;

		var norm = path.Replace( '\\', '/' ).TrimStart( '/' ).ToLowerInvariant();
		return ExcludedModelPrefixes.Any( norm.StartsWith );
	}

	private static bool IsExcludedObject( GameObject go, Model model )
	{
		for ( var current = go; current.IsValid(); current = current.Parent )
		{
			if ( ExcludedTags.Any( tag => current.Tags.Has( tag ) ) )
				return true;

			foreach ( var comp in current.Components.GetAll() )
			{
				var typeName = comp.GetType().Name;
				if ( typeName.Contains( "Clutter", StringComparison.OrdinalIgnoreCase )
					|| ExcludedComponentTypeNames.Contains( typeName, StringComparer.Ordinal ) )
				{
					return true;
				}
			}
		}

		var modelPath = model.ResourcePath ?? "";
		var norm = modelPath.Replace( '\\', '/' ).TrimStart( '/' ).ToLowerInvariant();

		// Exclude clutter model folders unless it's a plants/ model that explicitly has compiled physics (e.g. sm_rafflesia)
		if ( norm.StartsWith( "models/vegetation/plants/" ) )
		{
			bool hasPhysics = model.Physics is { Parts.Count: > 0 };
			return !hasPhysics;
		}

		return IsClutterModelPath( modelPath );
	}

	public static List<SceneIssue> AuditScene( Scene scene )
	{
		var issues = new List<SceneIssue>();
		if ( !scene.IsValid() )
			return issues;

		foreach ( var renderer in scene.GetAllComponents<ModelRenderer>() )
		{
			if ( !renderer.Enabled || !renderer.GameObject.Enabled )
				continue;

			var model = renderer.Model;
			if ( model == null || model.IsError )
				continue;

			var go = renderer.GameObject;
			if ( IsExcludedObject( go, model ) )
				continue;

			bool hasPhysics = model.Physics is { Parts.Count: > 0 };
			bool hasCollider = go.Components.Get<Collider>( FindMode.EnabledInSelfAndDescendants ).IsValid();

			if ( !hasPhysics )
			{
				issues.Add( new SceneIssue(
					go,
					go.Name,
					model.ResourcePath,
					"Modèle sans physique",
					false ) );
			}
			else if ( !hasCollider )
			{
				issues.Add( new SceneIssue(
					go,
					go.Name,
					model.ResourcePath,
					"ModelCollider manquant",
					true ) );
			}
		}

		return issues
			.OrderBy( i => i.IssueKind, StringComparer.Ordinal )
			.ThenBy( i => i.ModelPath, StringComparer.OrdinalIgnoreCase )
			.ThenBy( i => i.ObjectName, StringComparer.OrdinalIgnoreCase )
			.ToList();
	}

	public static List<ModelIssue> AuditProjectModels()
	{
		var issues = new List<ModelIssue>();
		var assetsRoot = Project.Current != null
			? Path.Combine( Project.Current.RootDirectory.FullName, "Assets" )
			: null;

		var vmdls = Editor.AssetSystem.All
			.Where( a => a.Path.StartsWith( "models/", StringComparison.OrdinalIgnoreCase )
				&& a.Path.EndsWith( ".vmdl", StringComparison.OrdinalIgnoreCase )
				&& (assetsRoot == null || File.Exists( Path.Combine( assetsRoot, a.Path ) )) )
			.OrderBy( a => a.Path, StringComparer.OrdinalIgnoreCase );

		foreach ( var asset in vmdls )
		{
			if ( IsClutterModelPath( asset.Path ) )
				continue;

			var model = Model.Load( asset.Path );
			if ( model == null || model.IsError )
			{
				issues.Add( new ModelIssue( asset.Path, "Erreur de chargement / compilation" ) );
				continue;
			}

			if ( model.Physics is not { Parts.Count: > 0 } )
				issues.Add( new ModelIssue( asset.Path, "Aucune forme physique (PhysicsShapeList)" ) );
		}

		return issues;
	}

	public static int AddMissingColliders( Scene scene, IEnumerable<SceneIssue> issues )
	{
		if ( !scene.IsValid() )
			return 0;

		var targets = issues.Where( i => i.CanAutoAddCollider && i.Object.IsValid() ).ToList();
		if ( targets.Count == 0 )
			return 0;

		int added = 0;
		var session = SceneEditorSession.Active;
		using ( session?.UndoScope( "Ajouter ModelCollider manquants" ).WithComponentCreations().Push() )
		{
			foreach ( var issue in targets )
			{
				var go = issue.Object;
				var renderer = go.Components.Get<ModelRenderer>( FindMode.EnabledInSelf );
				if ( !renderer.IsValid() || renderer.Model == null )
					continue;

				if ( go.Components.Get<Collider>( FindMode.EnabledInSelfAndDescendants ).IsValid() )
					continue;

				var collider = go.Components.Create<ModelCollider>();
				collider.Model = renderer.Model;
				collider.Static = true;
				added++;
			}
		}

		if ( added > 0 && session != null )
			session.HasUnsavedChanges = true;

		return added;
	}

	/// <summary>Vérifie les collisions de la scène active et des modèles non-clutter du projet.</summary>
	[McpTool.ReadOnly( "collision_audit" )]
	public static AuditSummary RunMcpAudit()
	{
		var scene = SceneEditorSession.Active?.Scene;
		var sceneIssues = scene.IsValid() ? AuditScene( scene ) : [];
		var modelIssues = AuditProjectModels();
		return new AuditSummary(
			scene.IsValid() ? scene.Name : "(aucune scène)",
			sceneIssues.Count,
			modelIssues.Count,
			sceneIssues,
			modelIssues );
	}
}

[EditorApp( "Audit Collisions", "shield", "Vérifie que les objets non-clutter de la scène et les modèles du projet ont bien leurs collisions." )]
internal sealed class CollisionAuditWindow : BaseWindow
{
	private readonly Label _status;
	private readonly Button _fixAllButton;
	private readonly Layout _sceneList;
	private readonly Layout _modelList;
	private List<CollisionAudit.SceneIssue> _sceneIssues = [];

	public CollisionAuditWindow()
	{
		WindowTitle = "Audit Collisions";
		DeleteOnClose = true;
		Size = new Vector2( 760, 620 );
		Layout = Layout.Column();
		Layout.Margin = 14;
		Layout.Spacing = 10;

		var toolbar = Layout.AddRow();
		toolbar.Spacing = 8;
		toolbar.Add( new Button( "Analyser", "refresh" ) { Clicked = RefreshAudit } );
		_fixAllButton = toolbar.Add( new Button( "Ajouter ModelCollider aux manquants", "add_box" ) { Clicked = FixAllMissing } );
		toolbar.AddStretchCell();

		_status = Layout.Add( new Label( "Analyse en cours..." ) );

		Layout.AddSpacingCell( 4 );
		Layout.Add( new Label( "Problèmes dans la scène active (hors clutter)" ) );
		var sceneScroll = Layout.Add( new ScrollArea( this ), 1 );
		sceneScroll.Canvas = new Widget( sceneScroll );
		sceneScroll.Canvas.Layout = Layout.Column();
		sceneScroll.Canvas.Layout.Spacing = 4;
		_sceneList = sceneScroll.Canvas.Layout;

		Layout.AddSpacingCell( 4 );
		Layout.Add( new Label( "Modèles du projet sans physique (hors clutter)" ) );
		var modelScroll = Layout.Add( new ScrollArea( this ), 1 );
		modelScroll.Canvas = new Widget( modelScroll );
		modelScroll.Canvas.Layout = Layout.Column();
		modelScroll.Canvas.Layout.Spacing = 4;
		_modelList = modelScroll.Canvas.Layout;

		RefreshAudit();
	}

	private void RefreshAudit()
	{
		_sceneList.Clear( true );
		_modelList.Clear( true );

		var session = SceneEditorSession.Active;
		var scene = session?.Scene;
		_sceneIssues = scene.IsValid() ? CollisionAudit.AuditScene( scene ) : [];
		var modelIssues = CollisionAudit.AuditProjectModels();

		int fixableCount = _sceneIssues.Count( i => i.CanAutoAddCollider );
		_fixAllButton.Enabled = fixableCount > 0;

		var sceneName = scene.IsValid() ? scene.Name : "(aucune scène)";
		_status.Text = $"Scène « {sceneName} » : {_sceneIssues.Count} problème(s) ({fixableCount} corrigeable(s) auto)  |  Modèles projet : {modelIssues.Count} sans physique";

		if ( _sceneIssues.Count == 0 )
		{
			_sceneList.Add( new Label( "Aucun problème détecté dans la scène active." ) );
		}
		else
		{
			foreach ( var issue in _sceneIssues )
			{
				var row = _sceneList.AddRow();
				row.Spacing = 6;
				row.Add( new Label( $"[{issue.IssueKind}] {issue.ObjectName} — {issue.ModelPath}" ), 1 );

				var captured = issue;
				row.Add( new Button( "Sélectionner", "my_location" ) { Clicked = () => SelectInScene( captured.Object ) } );
				if ( captured.CanAutoAddCollider )
				{
					row.Add( new Button( "+ Collider", "add_box" )
					{
						Clicked = () =>
						{
							if ( SceneEditorSession.Active?.Scene is { } s && s.IsValid() )
							{
								CollisionAudit.AddMissingColliders( s, [captured] );
								RefreshAudit();
							}
						}
					} );
				}
			}
		}

		if ( modelIssues.Count == 0 )
		{
			_modelList.Add( new Label( "Tous les modèles non-clutter du projet ont une physique." ) );
		}
		else
		{
			foreach ( var issue in modelIssues )
			{
				var row = _modelList.AddRow();
				row.Spacing = 6;
				row.Add( new Label( $"{issue.ModelPath} — {issue.Reason}" ), 1 );

				var capturedPath = issue.ModelPath;
				row.Add( new Button( "Ouvrir", "open_in_new" )
				{
					Clicked = () => Editor.AssetSystem.FindByPath( capturedPath )?.OpenInEditor()
				} );
			}
		}
	}

	private void FixAllMissing()
	{
		if ( SceneEditorSession.Active?.Scene is not { } scene || !scene.IsValid() )
			return;

		CollisionAudit.AddMissingColliders( scene, _sceneIssues );
		RefreshAudit();
	}

	private static void SelectInScene( GameObject go )
	{
		if ( !go.IsValid() || SceneEditorSession.Active is not { } session )
			return;

		session.Selection.Clear();
		session.Selection.Add( go );
	}
}
