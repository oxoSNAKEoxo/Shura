using System;
using System.Collections.Generic;
using System.Linq;
using Editor.TerrainEditor;
using Sandbox.Clutter;

namespace Shura.EditorTools;

[EditorTool]
[Title( "Gomme Clutter" )]
[Icon( "cleaning_services" )]
[Alias( "clutter-eraser" )]
public sealed class ClutterEraserTool : EditorTool
{
	private const string RadiusCookieKey = "Shura.ClutterEraser.Radius";
	private const string PrefabTag = "shura-clutter-prefab";

	[Title( "Rayon du pinceau" ), Range( 32f, 2000f ), Step( 16f )]
	public float BrushRadius
	{
		get => Math.Clamp( EditorCookie.Get( RadiusCookieKey, 250f ), 32f, 2000f );
		set => EditorCookie.Set( RadiusCookieKey, Math.Clamp( value, 32f, 2000f ) );
	}

	private ClutterDefinition _selectedDefinition;
	private ComboBox _layerCombo;
	private Label _status;
	private BrushPreviewSceneObject _preview;
	private Vector3? _lastPosition;
	private ClutterEditHistory _strokeEdit;
	private int _strokeRemoved;

	public ClutterEraserTool()
	{
		RebuildSidebarOnSelectionChange = false;
	}

	public override Widget CreateToolSidebar()
	{
		var sidebar = new Widget { Layout = Layout.Column() };
		sidebar.Layout.Margin = 10;
		sidebar.Layout.Spacing = 8;

		var layerRow = sidebar.Layout.AddRow();
		layerRow.Spacing = 6;
		layerRow.Add( new Label( "Couche cible" ) );
		_layerCombo = layerRow.Add( new ComboBox( sidebar ), 1 );
		layerRow.Add( new Button( "Rafraîchir", "refresh" ) { Clicked = RefreshLayerList } );

		var sheet = new ControlSheet();
		sheet.AddRow( this.GetSerialized().GetProperty( nameof( BrushRadius ) ) );
		sidebar.Layout.Add( sheet );

		sidebar.Layout.Add( new Label( "Clic gauche (maintenir) : effacer dans le rayon. Ctrl+Z pour annuler." ) { WordWrap = true } );
		_status = sidebar.Layout.Add( new Label( "" ) { WordWrap = true } );
		sidebar.Layout.AddStretchCell();

		RefreshLayerList();
		return sidebar;
	}

	private void RefreshLayerList()
	{
		if ( !_layerCombo.IsValid() )
			return;

		_layerCombo.Clear();
		_layerCombo.AddItem( "Toutes les couches", null, () =>
		{
			_selectedDefinition = null;
			FinishStroke();
		}, null, _selectedDefinition is null );

		var scene = Scene ?? SceneEditorSession.Active?.Scene;
		if ( scene is null )
			return;

		var layers = scene.GetAllComponents<ClutterComponent>()
			.Where( c => c.IsValid() && c.Clutter is not null )
			.GroupBy( c => DefinitionKey( c.Clutter ), StringComparer.OrdinalIgnoreCase )
			.OrderBy( g => g.First().Clutter.ResourceName, StringComparer.OrdinalIgnoreCase )
			.ToList();

		bool matchedSelected = _selectedDefinition is null;
		foreach ( var group in layers )
		{
			var def = group.First().Clutter;
			int count = group.Sum( CountLayerInstances );
			bool isSelected = _selectedDefinition is not null && SameDefinition( def, _selectedDefinition );
			if ( isSelected )
				matchedSelected = true;

			_layerCombo.AddItem( $"{def.ResourceName} ({count:N0})", null, () =>
			{
				_selectedDefinition = def;
				FinishStroke();
			}, null, isSelected );
		}

		if ( !matchedSelected )
			_selectedDefinition = null;
	}

	private static int CountLayerInstances( ClutterComponent layer )
	{
		int models = layer.Storage?.TotalCount ?? 0;
		int prefabs = layer.GameObject.Children.Count( c => c.IsValid() && !c.IsDestroyed && c.Tags.Has( PrefabTag ) );
		int forest = layer.GameObject.Components.Get<InstancedTreeForest>( FindMode.EverythingInSelf )?.Groups?.Sum( g => g?.Instances?.Count ?? 0 ) ?? 0;
		return models + prefabs + forest;
	}

	private static string DefinitionKey( ClutterDefinition def ) =>
		string.IsNullOrEmpty( def?.ResourcePath ) ? (def?.ResourceName ?? "") : def.ResourcePath;

	private static bool SameDefinition( ClutterDefinition a, ClutterDefinition b )
	{
		if ( a is null || b is null )
			return false;
		return ReferenceEquals( a, b )
			|| (!string.IsNullOrEmpty( a.ResourcePath ) && string.Equals( a.ResourcePath, b.ResourcePath, StringComparison.OrdinalIgnoreCase ));
	}

	public override void OnUpdate()
	{
		if ( !Gizmo.IsLeftMouseDown )
			FinishStroke();

		if ( Scene is null )
		{
			ClearPreview();
			return;
		}

		var hit = Scene.Trace.Ray( Gizmo.CurrentRay, 100000 )
			.UseRenderMeshes( true )
			.WithTag( "solid" )
			.WithoutTags( "clutter", PrefabTag )
			.Run();

		if ( !hit.Hit )
		{
			ClearPreview();
			return;
		}

		DrawPreview( hit );
		Gizmo.Hitbox.BBox( BBox.FromPositionAndSize( Vector3.Zero, 999999 ) );

		if ( !Gizmo.IsLeftMouseDown )
			return;

		var center = hit.HitPosition;
		if ( _lastPosition is { } last && Vector3.DistanceBetween( last, center ) < MathF.Max( 12f, BrushRadius * 0.2f ) )
			return;

		_lastPosition = center;
		var edit = _strokeEdit ??= new ClutterEditHistory( Scene,
			_selectedDefinition is null
				? "Gomme Clutter · Toutes les couches"
				: $"Gomme Clutter · {_selectedDefinition.ResourceName}" );

		int removed = EraseAt( center, BrushRadius, edit );
		_strokeRemoved += removed;
		if ( _status.IsValid() )
		{
			var scope = _selectedDefinition is null ? "toutes les couches" : _selectedDefinition.ResourceName;
			_status.Text = $"Effacé ({scope}) : {_strokeRemoved:N0} instance(s).";
		}
	}

	private int EraseAt( Vector3 center, float radius, ClutterEditHistory edit )
	{
		int removed = 0;
		float radiusSq = radius * radius;
		bool Contains( Vector3 position ) => position.DistanceSquared( center ) <= radiusSq;

		foreach ( var layer in Scene.GetAllComponents<ClutterComponent>() )
		{
			if ( !layer.IsValid() || layer.Clutter is null )
				continue;
			if ( _selectedDefinition is not null && !SameDefinition( layer.Clutter, _selectedDefinition ) )
				continue;

			var children = layer.GameObject.Children
				.Where( go => go.IsValid() && !go.IsDestroyed && go.Tags.Has( PrefabTag ) && Contains( go.WorldPosition ) )
				.ToArray();
			bool hasModels = layer.Storage is not null && layer.Storage.GetAllInstances().Values
				.Any( bucket => bucket.Any( instance => Contains( instance.Position ) ) );
			var forest = layer.GameObject.Components.Get<InstancedTreeForest>( FindMode.EverythingInSelf );
			bool hasForest = forest.IsValid() && forest.Groups is not null && forest.Groups
				.Any( g => g?.Instances is not null && g.Instances.Any( inst => Contains( inst.Position ) ) );

			if ( !hasModels && children.Length == 0 && !hasForest )
				continue;

			edit.RecordObject( layer.GameObject );
			if ( hasModels )
			{
				int before = layer.Storage.TotalCount;
				layer.Storage.Erase( center, radius );
				removed += before - layer.Storage.TotalCount;
				ClutterByDefinitionTool.RefreshLayer( layer );
			}
			foreach ( var child in children )
			{
				child.DestroyImmediate();
				removed++;
			}
			if ( hasForest )
			{
				foreach ( var g in forest.Groups )
				{
					if ( g?.Instances is not null )
						removed += g.Instances.RemoveAll( inst => Contains( inst.Position ) );
				}
				forest.Rebuild();
			}
		}

		if ( _selectedDefinition is null )
		{
			var grid = Scene.GetSystem<ClutterGridSystem>();
			if ( grid?.Storage is not null )
			{
				var matchingPaths = new List<string>();
				foreach ( var (path, instances) in grid.Storage.GetAllInstances() )
				{
					if ( instances.Any( instance => Contains( instance.Position ) ) )
					{
						edit.RecordLegacy( path );
						matchingPaths.Add( path );
					}
				}
				if ( matchingPaths.Count > 0 )
				{
					int before = grid.Storage.TotalCount;
					grid.Storage.Erase( center, radius );
					removed += before - grid.Storage.TotalCount;
					grid.Flush();
				}
			}
		}

		if ( removed > 0 )
			ClutterSceneChanges.MarkModified( SceneEditorSession.Resolve( Scene ) );

		return removed;
	}

	private void FinishStroke()
	{
		var edit = _strokeEdit;
		bool hadChanges = _strokeRemoved > 0;
		_strokeEdit = null;
		_lastPosition = null;
		_strokeRemoved = 0;
		edit?.Commit();
		if ( hadChanges )
			RefreshLayerList();
	}

	private void DrawPreview( SceneTraceResult hit )
	{
		_preview ??= new BrushPreviewSceneObject( Gizmo.World );
		_preview.RenderLayer = SceneRenderLayer.OverlayWithDepth;
		_preview.Bounds = BBox.FromPositionAndSize( Vector3.Zero, float.MaxValue );
		_preview.Transform = new Transform( hit.HitPosition + hit.Normal, Rotation.LookAt( hit.Normal ) );
		_preview.Radius = BrushRadius;
		_preview.Texture = TerrainEditorTool.Brush?.Texture;
		_preview.Color = Color.FromBytes( 250, 90, 90 ).WithAlpha( 0.75f );
	}

	private void ClearPreview()
	{
		_preview?.Delete();
		_preview = null;
	}

	public override void OnDisabled()
	{
		FinishStroke();
		ClearPreview();
	}
}
