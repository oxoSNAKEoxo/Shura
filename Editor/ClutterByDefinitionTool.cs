using System;
using System.Reflection;
using Editor.TerrainEditor;
using Sandbox.Clutter;

namespace Shura.EditorTools;

[EditorTool( Hidden = true )]
[Title( "Clutter" )]
[Icon( "forest" )]
public sealed class ClutterByDefinitionTool : EditorTool
{
	private const string LayerTag = "shura-clutter-layer";
	private const string PrefabTag = "shura-clutter-prefab";
	private static readonly MethodInfo RebuildVolumeLayer = typeof( ClutterComponent ).GetMethod(
		"RebuildVolumeLayer", BindingFlags.Instance | BindingFlags.NonPublic );

	private readonly ClutterTool _native = new();
	private BrushSettings Brush => _native.BrushSettings;
	private bool _onlySelected = true;
	private ClutterDefinition _strokeDefinition;
	private BrushPreviewSceneObject _preview;
	private Vector3? _lastPosition;
	private bool _lastErase;
	private HashSet<string> _legacyModels;
	private ClutterEditHistory _strokeEdit;
	private Label _status;

	public ClutterByDefinitionTool()
	{
		RebuildSidebarOnSelectionChange = false;
	}

	[EditorEvent.Frame]
	private static void UseProjectClutter()
	{
		// Keep the stock menu entry and shortcut. The sealed stock tool has no erase filter.
		if ( EditorToolManager.CurrentModeName == nameof( ClutterTool ) )
			EditorToolManager.CurrentModeName = nameof( ClutterByDefinitionTool );
	}

	public override Widget CreateToolSidebar()
	{
		var sidebar = _native.CreateToolSidebar();
		var clear = FindClearButton( sidebar ) ?? throw new InvalidOperationException( "Bouton Clear All de Clutter introuvable." );
		var actions = clear.Parent.Layout;
		var filter = actions.Add( new Checkbox( "Effacer uniquement la définition sélectionnée" )
		{
			Value = _onlySelected,
			ToolTip = "S’applique à Ctrl + clic et à Clear All."
		} );
		filter.Toggled = () =>
		{
			_onlySelected = filter.Value;
			FinishStroke();
			UpdateClearHint( clear );
		};
		clear.Clicked = Clear;
		UpdateClearHint( clear );
		_status = actions.Add( new Label( "" ) { WordWrap = true } );
		return sidebar;
	}

	private static Button FindClearButton( Widget root )
	{
		if ( root is Button button && button.Text == "Clear All" )
			return button;
		foreach ( var child in root.Children )
			if ( FindClearButton( child ) is { } match )
				return match;
		return null;
	}

	private void UpdateClearHint( Button clear )
	{
		clear.ToolTip = _onlySelected ? "Effacer les placements de la définition sélectionnée." : "Effacer tous les placements peints.";
	}

	private void FinishStroke()
	{
		var edit = _strokeEdit;
		_strokeEdit = null;
		_lastPosition = null;
		_legacyModels = null;
		edit?.Commit();
	}

	public override void OnUpdate()
	{
		var selected = _native.SelectedClutter;
		if ( !ReferenceEquals( _strokeDefinition, selected ) )
		{
			_strokeDefinition = selected;
			FinishStroke();
			if ( _status.IsValid() )
				_status.Text = "";
		}
		if ( !Gizmo.IsLeftMouseDown )
			FinishStroke();
		if ( selected is null )
			return;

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

		bool erase = Gizmo.IsCtrlPressed;
		DrawPreview( hit, erase );
		Gizmo.Hitbox.BBox( BBox.FromPositionAndSize( Vector3.Zero, 999999 ) );
		var center = hit.HitPosition;
		if ( _lastPosition is not null && erase != _lastErase )
			FinishStroke();
		if ( !Gizmo.IsLeftMouseDown || (_lastPosition is { } last && erase == _lastErase
			&& Vector3.DistanceBetween( last, center ) < Brush.Size * 0.5f) )
			return;

		_lastPosition = center;
		_lastErase = erase;
		var edit = _strokeEdit ??= new ClutterEditHistory( Scene, erase ? "Clutter · Gommer" : "Clutter · Peindre" );
		if ( erase )
		{
			if ( _onlySelected )
			{
				_legacyModels ??= FindExclusiveModels( selected );
				Erase( Scene, selected, _legacyModels, edit, center, Brush.Size );
			}
			else
			{
				Erase( Scene, null, null, edit, center, Brush.Size );
			}
		}
		else
		{
			Paint( selected, center, edit );
		}
	}

	private void Paint( ClutterDefinition selected, Vector3 center, ClutterEditHistory edit )
	{
		if ( selected.Scatterer.Value is not { } scatterer || RebuildVolumeLayer is null )
			return;

		var random = Random.Shared;
		float radius = Brush.Size;
		var bounds = BBox.FromPositionAndSize( center, radius * 2f );
		var placements = scatterer.Scatter( bounds, selected, random.Next(), Scene )
			.Where( instance => instance.Entry?.HasAsset == true
				&& (instance.Transform.Position - center).WithZ( 0 ).LengthSquared <= radius * radius
				&& random.NextSingle() < Brush.Opacity )
			.ToArray();
		if ( placements.Length == 0 )
			return;

		var layer = GetLayers( Scene, selected ).FirstOrDefault();
		if ( layer is null )
		{
			layer = CreateLayer( Scene, selected );
			edit.RecordCreated( layer.GameObject );
		}
		else
		{
			edit.RecordObject( layer.GameObject );
		}
		foreach ( var placement in placements )
		{
			var transform = placement.Transform;
			if ( placement.Entry.Prefab is { } prefab )
			{
				using var scope = Scene.Push();
				var placed = prefab.Clone( transform.Position, transform.Rotation );
				placed.WorldScale = transform.Scale;
				placed.SetParent( layer.GameObject, true );
				placed.Tags.Add( PrefabTag );
			}
			else
			{
				layer.Storage.AddInstance( placement.Entry.Model.ResourcePath, transform.Position, transform.Rotation, transform.Scale.x, placement.Entry.EnablePhysics );
			}
		}
		RefreshLayer( layer );
		ClutterSceneChanges.MarkModified( SceneEditorSession.Resolve( Scene ) );
	}

	private void Clear()
	{
		var selected = _native.SelectedClutter;
		if ( Scene is null || (_onlySelected && selected is null) )
			return;

		FinishStroke();
		var edit = new ClutterEditHistory( Scene, _onlySelected ? "Clutter · Effacer la définition" : "Clutter · Tout effacer" );
		int count = _onlySelected
			? Erase( Scene, selected, FindExclusiveModels( selected ), edit )
			: Erase( Scene, null, null, edit );
		edit.Commit();
		_status.Text = count == 0 ? "Aucun placement effacé." : $"Placements effacés : {count}.";
	}

	internal static ClutterComponent CreateLayer( Scene scene, ClutterDefinition definition )
	{
		using var scope = scene.Push();
		var root = new GameObject( true, $"Clutter · {definition.ResourceName}" );
		root.Tags.Add( LayerTag );
		var layer = root.Components.Create<ClutterComponent>( false );
		layer.Clutter = definition;
		layer.Mode = ClutterComponent.ClutterMode.Volume;
		layer.Enabled = true;
		root.Components.GetOrCreate<Shura.ClutterRenderSettings>();
		return layer;
	}

	private static IEnumerable<ClutterComponent> GetLayers( Scene scene, ClutterDefinition definition )
	{
		return FindTaggedRoots( scene, LayerTag ).Select( go => go.Components.Get<ClutterComponent>( FindMode.EverythingInSelf ) )
			.Where( layer => layer.IsValid() && (definition is null || (layer.Clutter is { } owner && SameDefinition( owner, definition ))) );
	}

	private static IEnumerable<GameObject> FindTaggedRoots( Scene scene, string tag )
	{
		// Scene tag queries also return descendants that inherit the painted root's tag.
		var tagged = scene.FindAllWithTag( tag ).Where( go => !go.IsDestroyed ).ToHashSet();
		foreach ( var gameObject in tagged )
		{
			var parent = gameObject.Parent;
			while ( parent is not null && !tagged.Contains( parent ) )
				parent = parent.Parent;
			if ( parent is null )
				yield return gameObject;
		}
	}

	private static bool SameDefinition( ClutterDefinition a, ClutterDefinition b )
	{
		return ReferenceEquals( a, b )
			|| (!string.IsNullOrEmpty( a.ResourcePath ) && string.Equals( a.ResourcePath, b.ResourcePath, StringComparison.OrdinalIgnoreCase ));
	}

	internal static HashSet<string> FindExclusiveModels( ClutterDefinition definition )
	{
		var selected = definition.Entries.Where( x => x.Prefab is null && x.Model is not null )
			.Select( x => x.Model.ResourcePath ).ToHashSet( StringComparer.OrdinalIgnoreCase );
		foreach ( var asset in AssetSystem.All.Where( x => x.AssetType.FileExtension == "clutter" ) )
		{
			// A definition we cannot load might also use one of these models.
			if ( !asset.TryLoadResource<ClutterDefinition>( out var other ) )
				return new HashSet<string>( StringComparer.OrdinalIgnoreCase );
			if ( SameDefinition( other, definition ) )
				continue;
			selected.ExceptWith( other.Entries.Where( x => x.Prefab is null && x.Model is not null ).Select( x => x.Model.ResourcePath ) );
		}
		return selected;
	}

	internal static void RefreshLayer( ClutterComponent layer )
	{
		RebuildVolumeLayer?.Invoke( layer, null );
		layer.Components.GetOrCreate<Shura.ClutterRenderSettings>().ApplyNow();
	}

	internal static int Erase( Scene scene, ClutterDefinition definition, HashSet<string> exclusiveModels, ClutterEditHistory edit, Vector3? center = null, float radius = 0 )
	{
		if ( RebuildVolumeLayer is null )
			return 0;

		int removed = 0;
		bool Contains( Vector3 position ) => center is null || position.DistanceSquared( center.Value ) <= radius * radius;
		foreach ( var layer in GetLayers( scene, definition ) )
		{
			var children = layer.GameObject.Children.Where( go => !go.IsDestroyed && go.Tags.Has( PrefabTag ) && Contains( go.WorldPosition ) ).ToArray();
			bool hasModels = layer.Storage.GetAllInstances().Values.Any( bucket => bucket.Any( instance => Contains( instance.Position ) ) );
			if ( !hasModels && children.Length == 0 )
				continue;

			edit.RecordObject( layer.GameObject );
			if ( hasModels )
			{
				int before = layer.Storage.TotalCount;
				if ( center is { } point )
					layer.Storage.Erase( point, radius );
				else
					layer.Storage.ClearAll();
				removed += before - layer.Storage.TotalCount;
				RefreshLayer( layer );
			}
			foreach ( var child in children )
			{
				child.DestroyImmediate();
				removed++;
			}
		}

		var grid = scene.GetSystem<ClutterGridSystem>();
		int legacyRemoved = 0;
		if ( definition is null )
		{
			int before = grid.Storage.TotalCount;
			var prefabs = FindTaggedRoots( scene, "clutter_painted" ).Where( go => Contains( go.WorldPosition ) ).ToArray();
			foreach ( var prefab in prefabs )
			{
				edit.RecordObject( prefab );
				prefab.DestroyImmediate();
			}
			foreach ( var (path, instances) in grid.Storage.GetAllInstances() )
				if ( instances.Any( instance => Contains( instance.Position ) ) )
					edit.RecordLegacy( path );
			if ( center is { } point )
				grid.Storage.Erase( point, radius );
			else
				grid.Storage.ClearAll();
			legacyRemoved = before - grid.Storage.TotalCount + prefabs.Length;
		}
		else
		{
			var legacy = grid.Storage.GetAllInstances();
			foreach ( var path in exclusiveModels )
			{
				if ( !legacy.TryGetValue( path, out var instances ) || !instances.Any( instance => Contains( instance.Position ) ) )
					continue;
				edit.RecordLegacy( path );
				legacyRemoved += instances.RemoveAll( instance => Contains( instance.Position ) );
				if ( instances.Count == 0 )
					grid.Storage.ClearModel( path );
			}
		}
		if ( legacyRemoved > 0 )
			grid.Flush();

		int total = removed + legacyRemoved;
		if ( total > 0 )
			ClutterSceneChanges.MarkModified( SceneEditorSession.Resolve( scene ) );
		return total;
	}

	private void DrawPreview( SceneTraceResult hit, bool erase )
	{
		_preview ??= new BrushPreviewSceneObject( Gizmo.World );
		_preview.RenderLayer = SceneRenderLayer.OverlayWithDepth;
		_preview.Bounds = BBox.FromPositionAndSize( Vector3.Zero, float.MaxValue );
		_preview.Transform = new Transform( hit.HitPosition + hit.Normal, Rotation.LookAt( hit.Normal ) );
		_preview.Radius = Brush.Size;
		_preview.Texture = TerrainEditorTool.Brush?.Texture;
		_preview.Color = (erase ? Color.FromBytes( 250, 150, 150 ) : Color.FromBytes( 150, 150, 250 )).WithAlpha( Brush.Opacity );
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
