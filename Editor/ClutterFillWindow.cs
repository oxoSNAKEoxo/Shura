using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Sandbox.Clutter;

namespace Shura.EditorTools;

public sealed class ClutterFillConfig
{
	[Title( "Zone autour de la caméra uniquement" )]
	public bool UseCameraRadius { get; set; } = false;

	[Title( "Rayon autour de la caméra" ), Range( 256, 15000 ), Step( 64 )]
	public float CameraRadius { get; set; } = 3000f;

	[Title( "Multiplicateur de densité" ), Range( 0.05f, 5f ), Step( 0.05f )]
	public float DensityMultiplier { get; set; } = 1f;

	[Title( "Espacement minimum (unités)" ), Range( 0f, 1000f ), Step( 5f )]
	public float MinSpacing { get; set; } = 0f;

	[Title( "Éviter les autres couches Clutter" )]
	public bool AvoidOtherClutter { get; set; } = true;

	[Title( "Rayon d’exclusion autres clutter (unités)" ), Range( 0f, 500f ), Step( 5f )]
	public float OtherClutterClearance { get; set; } = 60f;

	[Title( "Activer le regroupement par espèce" )]
	public bool EnableSpeciesClustering { get; set; } = false;

	[Title( "Regroupement par espèce (0=aléatoire, 1=massifs)" ), Range( 0f, 1f ), Step( 0.05f )]
	public float SpeciesClustering { get; set; } = 0.65f;

	[Title( "Taille des groupes (unités)" ), Range( 100f, 2000f ), Step( 25f )]
	public float ClusterSize { get; set; } = 400f;

	[Title( "Pente max (degrés)" ), Range( 0f, 89f ), Step( 1f )]
	public float MaxSlopeDegrees { get; set; } = 35f;

	[Title( "Adapter au relief (inclinaison sur pente)" )]
	public bool AlignToSlope { get; set; } = true;

	[Title( "Suivi de pente (0=vertical, 1=normale)" ), Range( 0f, 1f ), Step( 0.05f )]
	public float SlopeAlignment { get; set; } = 0.7f;

	[Title( "Inclinaison max (degrés)" ), Range( 0f, 60f ), Step( 1f )]
	public float MaxTiltDegrees { get; set; } = 25f;

	[Title( "Inclinaison aléatoire (± degrés)" ), Range( 0f, 25f ), Step( 0.5f )]
	public float RandomTiltDegrees { get; set; } = 5f;

	[Title( "Poids matériau minimum" ), Range( 0.05f, 1f ), Step( 0.05f )]
	public float MinMaterialWeight { get; set; } = 0.5f;

	[Title( "Hauteur Z min" )]
	public float MinWorldZ { get; set; } = -10000f;

	[Title( "Hauteur Z max" )]
	public float MaxWorldZ { get; set; } = 10000f;

	[Title( "Seed (0 = aléatoire)" )]
	public int Seed { get; set; } = 0;

	[Title( "Plafond de sécurité (instances)" ), Range( 50, 500000 ), Step( 100 )]
	public int MaxInstances { get; set; } = 100000;

	public string LastClutterPath { get; set; } = "";
	public string LastMaterialName { get; set; } = "";
	public List<string> UncheckedAvoidLayers { get; set; } = new();
}

[EditorApp( "Remplissage Clutter", "grass", "Pré-remplir une couche Clutter sur tout le terrain ou sur un matériau spécifique." )]
internal sealed class ClutterFillWindow : BaseWindow
{
	private const string LayerTag = "shura-clutter-layer";
	private const string PrefabTag = "shura-clutter-prefab";
	private const string ConfigCookieKey = "Shura.ClutterFill.Config";

	private readonly ClutterFillConfig _config;
	private readonly ComboBox _defCombo;
	private readonly ComboBox _matCombo;
	private readonly Label _layerInfo;
	private readonly Layout _avoidLayersLayout;
	private readonly List<Widget> _avoidLayerWidgets = new();
	private readonly Label _status;

	private ClutterDefinition _selectedDef;
	private TerrainMaterial _selectedMat;

	public ClutterFillWindow()
	{
		_config = LoadConfig();
		_config.UncheckedAvoidLayers ??= new();
		WindowTitle = "Remplissage Clutter";
		DeleteOnClose = true;
		Size = new Vector2( 560, 820 );

		Layout = Layout.Column();
		Layout.Margin = 14;
		Layout.Spacing = 8;

		var defRow = Layout.AddRow();
		defRow.Spacing = 6;
		defRow.Add( new Label( "Définition Clutter" ) );
		_defCombo = defRow.Add( new ComboBox( this ), 1 );
		defRow.Add( new Button( "Rafraîchir", "refresh" ) { Clicked = RefreshLists } );

		var matRow = Layout.AddRow();
		matRow.Spacing = 6;
		matRow.Add( new Label( "Matériau de terrain" ) );
		_matCombo = matRow.Add( new ComboBox( this ), 1 );

		_layerInfo = Layout.Add( new Label( "" ) { WordWrap = true } );

		Layout.Add( new Label( "Couches à éviter :" ) );
		_avoidLayersLayout = Layout.AddColumn();
		_avoidLayersLayout.Spacing = 2;

		var sheet = new ControlSheet();
		var serialized = _config.GetSerialized();
		foreach ( var propName in new[]
		{
			nameof( ClutterFillConfig.UseCameraRadius ),
			nameof( ClutterFillConfig.CameraRadius ),
			nameof( ClutterFillConfig.DensityMultiplier ),
			nameof( ClutterFillConfig.MinSpacing ),
			nameof( ClutterFillConfig.AvoidOtherClutter ),
			nameof( ClutterFillConfig.OtherClutterClearance ),
			nameof( ClutterFillConfig.EnableSpeciesClustering ),
			nameof( ClutterFillConfig.SpeciesClustering ),
			nameof( ClutterFillConfig.ClusterSize ),
			nameof( ClutterFillConfig.MaxSlopeDegrees ),
			nameof( ClutterFillConfig.AlignToSlope ),
			nameof( ClutterFillConfig.SlopeAlignment ),
			nameof( ClutterFillConfig.MaxTiltDegrees ),
			nameof( ClutterFillConfig.RandomTiltDegrees ),
			nameof( ClutterFillConfig.MinMaterialWeight ),
			nameof( ClutterFillConfig.MinWorldZ ),
			nameof( ClutterFillConfig.MaxWorldZ ),
			nameof( ClutterFillConfig.Seed ),
			nameof( ClutterFillConfig.MaxInstances )
		} )
		{
			sheet.AddRow( serialized.GetProperty( propName ) );
		}
		Layout.Add( sheet );

		var actions = Layout.AddRow();
		actions.Spacing = 6;
		actions.Add( new Button( "Remplir (remplacer)", "auto_fix_high" ) { Clicked = () => Fill( replaceExisting: true ) } );
		actions.Add( new Button( "Ajouter par-dessus", "add" ) { Clicked = () => Fill( replaceExisting: false ) } );
		actions.Add( new Button( "Vider cette couche", "delete" ) { Clicked = ClearLayer } );

		_status = Layout.Add( new Label( "" ) { WordWrap = true } );
		Layout.AddStretchCell();

		RefreshLists();
	}

	public override void OnDestroyed()
	{
		SaveConfig();
		base.OnDestroyed();
	}

	private static ClutterFillConfig LoadConfig()
	{
		try
		{
			var json = EditorCookie.Get<string>( ConfigCookieKey, null );
			if ( !string.IsNullOrWhiteSpace( json ) && Json.Deserialize<ClutterFillConfig>( json ) is { } loaded )
				return loaded;
		}
		catch
		{
		}
		return new ClutterFillConfig();
	}

	private void SaveConfig()
	{
		_config.LastClutterPath = _selectedDef?.ResourcePath ?? "";
		_config.LastMaterialName = _selectedMat?.ResourceName ?? "";
		EditorCookie.Set( ConfigCookieKey, Json.Serialize( _config ) );
	}

	private void RefreshLists()
	{
		_defCombo.Clear();
		var defs = AssetSystem.All
			.Where( a => string.Equals( a.AssetType?.FileExtension, "clutter", StringComparison.OrdinalIgnoreCase ) )
			.OrderBy( a => a.Name, StringComparer.OrdinalIgnoreCase )
			.ToList();

		ClutterDefinition firstDef = null;
		string targetDefPath = _selectedDef?.ResourcePath ?? _config.LastClutterPath;
		foreach ( var asset in defs )
		{
			if ( !asset.TryLoadResource<ClutterDefinition>( out var def ) || def is null )
				continue;

			firstDef ??= def;
			bool match = !string.IsNullOrEmpty( targetDefPath )
				&& string.Equals( def.ResourcePath, targetDefPath, StringComparison.OrdinalIgnoreCase );
			if ( match )
				_selectedDef = def;
			_defCombo.AddItem( $"{asset.Name} ({def.Entries.Count})", null, () =>
			{
				_selectedDef = def;
				SaveConfig();
				UpdateLayerInfo();
				RefreshAvoidLayers();
			}, null, match );
		}
		if ( _selectedDef is null )
			_selectedDef = firstDef;

		_matCombo.Clear();
		string targetMatName = _selectedMat?.ResourceName ?? _config.LastMaterialName;
		_matCombo.AddItem( "Tous les matériaux", null, () => { _selectedMat = null; SaveConfig(); }, null, string.IsNullOrEmpty( targetMatName ) );
		var terrain = SceneEditorSession.Active?.Scene?.GetAllComponents<Terrain>().FirstOrDefault();
		if ( terrain.IsValid() && terrain.Storage?.Materials is { } mats )
		{
			foreach ( var mat in mats.Where( m => m is not null ) )
			{
				bool match = !string.IsNullOrEmpty( targetMatName )
					&& string.Equals( mat.ResourceName, targetMatName, StringComparison.OrdinalIgnoreCase );
				if ( match )
					_selectedMat = mat;
				_matCombo.AddItem( mat.ResourceName, null, () => { _selectedMat = mat; SaveConfig(); }, null, match );
			}
		}

		UpdateLayerInfo();
		RefreshAvoidLayers();
	}

	private void RefreshAvoidLayers()
	{
		foreach ( var widget in _avoidLayerWidgets )
		{
			if ( widget.IsValid() )
				widget.Destroy();
		}
		_avoidLayerWidgets.Clear();

		var scene = SceneEditorSession.Active?.Scene;
		if ( scene is null )
		{
			var empty = new Label( "Ouvre une scène pour lister les couches Clutter." );
			_avoidLayersLayout.Add( empty );
			_avoidLayerWidgets.Add( empty );
			return;
		}

		var otherLayers = scene.GetAllComponents<ClutterComponent>()
			.Where( c => c.IsValid() && c.Clutter is not null && !SameDefinition( c.Clutter, _selectedDef ) )
			.GroupBy( c => AvoidLayerKey( c.Clutter ), StringComparer.OrdinalIgnoreCase )
			.Select( g => g.First() )
			.OrderBy( c => c.Clutter.ResourceName, StringComparer.OrdinalIgnoreCase )
			.ToList();

		if ( otherLayers.Count == 0 )
		{
			var none = new Label( "Aucune autre couche Clutter dans la scène." );
			_avoidLayersLayout.Add( none );
			_avoidLayerWidgets.Add( none );
			return;
		}

		foreach ( var layer in otherLayers )
		{
			var def = layer.Clutter;
			var key = AvoidLayerKey( def );
			int count = (layer.Storage?.TotalCount ?? 0)
				+ (layer.GameObject?.Children.Count( c => c.IsValid() && c.Tags.Has( PrefabTag ) ) ?? 0)
				+ CountForestInstances( layer );
			var cb = new Checkbox( $"{def.ResourceName} ({count:N0})" )
			{
				Value = !IsLayerUnchecked( def )
			};
			cb.Toggled = () =>
			{
				if ( cb.Value )
					_config.UncheckedAvoidLayers.RemoveAll( k => string.Equals( k, key, StringComparison.OrdinalIgnoreCase ) );
				else if ( !_config.UncheckedAvoidLayers.Any( k => string.Equals( k, key, StringComparison.OrdinalIgnoreCase ) ) )
					_config.UncheckedAvoidLayers.Add( key );
				SaveConfig();
			};
			_avoidLayersLayout.Add( cb );
			_avoidLayerWidgets.Add( cb );
		}
	}

	private static string AvoidLayerKey( ClutterDefinition def ) =>
		string.IsNullOrEmpty( def?.ResourcePath ) ? (def?.ResourceName ?? "") : def.ResourcePath;

	private bool IsLayerUnchecked( ClutterDefinition def )
	{
		var key = AvoidLayerKey( def );
		return _config.UncheckedAvoidLayers.Any( k => string.Equals( k, key, StringComparison.OrdinalIgnoreCase ) );
	}

	private static bool SameDefinition( ClutterDefinition a, ClutterDefinition b )
	{
		if ( a is null || b is null )
			return false;
		return ReferenceEquals( a, b )
			|| (!string.IsNullOrEmpty( a.ResourcePath ) && string.Equals( a.ResourcePath, b.ResourcePath, StringComparison.OrdinalIgnoreCase ));
	}

	private void UpdateLayerInfo()
	{
		var scene = SceneEditorSession.Active?.Scene;
		if ( scene is null || _selectedDef is null )
		{
			_layerInfo.Text = "Sélectionne une définition Clutter et ouvre une scène avec un Terrain.";
			return;
		}

		var layer = FindLayer( scene, _selectedDef );
		int models = layer?.Storage?.TotalCount ?? 0;
		int prefabs = layer?.GameObject?.Children.Count( c => c.IsValid() && c.Tags.Has( PrefabTag ) ) ?? 0;
		int forest = CountForestInstances( layer );
		var (density, scale, heightOffset, alignToNormal, _) = ReadScattererParams( _selectedDef );
		string forestNote = forest > 0 ? $", {forest:N0} forêt instanciée" : "";
		_layerInfo.Text = $"Couche « Clutter · {_selectedDef.ResourceName} » : {models + prefabs + forest:N0} instance(s) ({models:N0} modèles, {prefabs:N0} prefabs{forestNote}).\n"
			+ $"Définition : Density={density:0.##}, Scale={scale.Min:0.##}–{scale.Max:0.##}, HeightOffset={heightOffset:0.##}, AlignToNormal={alignToNormal}";
	}

	private static int CountForestInstances( ClutterComponent layer )
	{
		var forest = layer?.GameObject?.Components.Get<InstancedTreeForest>( FindMode.EverythingInSelf );
		if ( !forest.IsValid() || forest.Groups is null )
			return 0;
		return forest.Groups.Sum( g => g?.Instances?.Count ?? 0 );
	}

	private static bool LayerPrefabsHaveImpostors( ClutterComponent layer )
	{
		if ( layer?.GameObject is null )
			return false;

		foreach ( var child in layer.GameObject.Children )
		{
			if ( !child.IsValid() || child.IsDestroyed || !child.Tags.Has( PrefabTag ) )
				continue;

			var modelPath = child.Components.Get<ModelRenderer>( FindMode.EverythingInSelf )?.Model?.ResourcePath;
			if ( string.IsNullOrEmpty( modelPath ) )
				continue;

			string stem = Path.GetFileNameWithoutExtension( modelPath );
			if ( Model.Load( $"models/vegetation/impostors/{stem}_impostor.vmdl" ) is not null )
				return true;
		}
		return false;
	}

	private static (float density, RangedFloat scale, float heightOffset, bool alignToNormal, bool randomYaw) ReadScattererParams( ClutterDefinition def )
	{
		return def?.Scatterer.Value switch
		{
			SimpleScatterer s => (s.Density, s.Scale, s.HeightOffset, s.AlignToNormal, true),
			SlopeScatterer s => (s.Density, s.Scale, s.HeightOffset, s.AlignToNormal, true),
			TerrainMaterialScatterer s => (s.Density, s.Scale, s.HeightOffset, s.AlignToNormal, s.RandomYaw),
			_ => (1f, new RangedFloat( 0.85f, 1.15f ), 0f, false, true)
		};
	}

	private static ClutterComponent FindLayer( Scene scene, ClutterDefinition def )
	{
		return scene.FindAllWithTag( LayerTag )
			.Where( go => !go.IsDestroyed )
			.Select( go => go.Components.Get<ClutterComponent>( FindMode.EverythingInSelf ) )
			.FirstOrDefault( c => c.IsValid() && c.Clutter is not null
				&& (ReferenceEquals( c.Clutter, def )
					|| string.Equals( c.Clutter.ResourcePath, def.ResourcePath, StringComparison.OrdinalIgnoreCase )) );
	}

	private void ClearLayer()
	{
		var session = SceneEditorSession.Active;
		var scene = session?.Scene;
		if ( scene is null || _selectedDef is null )
		{
			_status.Text = "Aucune scène ou définition sélectionnée.";
			return;
		}

		var layer = FindLayer( scene, _selectedDef );
		if ( !layer.IsValid() )
		{
			_status.Text = "Aucune couche trouvée pour cette définition.";
			return;
		}

		int removed = ClearLayerContents( layer );
		ClutterByDefinitionTool.RefreshLayer( layer );
		ClutterSceneChanges.MarkModified( session );
		SaveConfig();
		_status.Text = $"{removed:N0} instance(s) supprimée(s) de Clutter · {_selectedDef.ResourceName}.";
		UpdateLayerInfo();
		RefreshAvoidLayers();
	}

	private static int ClearLayerContents( ClutterComponent layer )
	{
		int removed = layer.Storage?.TotalCount ?? 0;
		layer.Storage?.ClearAll();
		foreach ( var child in layer.GameObject.Children.Where( c => !c.IsDestroyed && c.Tags.Has( PrefabTag ) ).ToArray() )
		{
			child.DestroyImmediate();
			removed++;
		}
		var forest = layer.GameObject.Components.Get<InstancedTreeForest>( FindMode.EverythingInSelf );
		if ( forest.IsValid() && forest.Groups is not null )
		{
			removed += forest.Groups.Sum( g => g?.Instances?.Count ?? 0 );
			forest.Groups.Clear();
			forest.Rebuild();
		}
		return removed;
	}

	private void Fill( bool replaceExisting )
	{
		var session = SceneEditorSession.Active;
		var scene = session?.Scene;
		if ( scene is null || _selectedDef is null )
		{
			_status.Text = "Aucune scène ou définition sélectionnée.";
			return;
		}

		var terrain = scene.GetAllComponents<Terrain>().FirstOrDefault();
		if ( !terrain.IsValid() || terrain.Storage?.HeightMap is not { Length: > 0 } )
		{
			_status.Text = "Aucun Terrain valide trouvé dans la scène active.";
			return;
		}

		var validEntries = _selectedDef.Entries.Where( e => e.HasAsset && (e.Prefab is not null || e.Model is not null) && e.Weight > 0f ).ToList();
		if ( validEntries.Count == 0 )
		{
			_status.Text = "Cette définition Clutter ne contient aucune entrée valide.";
			return;
		}

		var sw = Stopwatch.StartNew();
		var origin = terrain.WorldPosition;
		float terrainSize = terrain.Storage.TerrainSize;
		float minX = origin.x;
		float minY = origin.y;
		float maxX = origin.x + terrainSize;
		float maxY = origin.y + terrainSize;

		Vector2 camCenter = default;
		float radiusSq = _config.CameraRadius * _config.CameraRadius;
		if ( _config.UseCameraRadius )
		{
			var camPos = SceneViewWidget.Current?.LastSelectedViewportWidget?.State?.CameraPosition
				?? scene.Camera?.WorldPosition
				?? Vector3.Zero;
			camCenter = new Vector2( camPos.x, camPos.y );
			minX = MathF.Max( minX, camCenter.x - _config.CameraRadius );
			maxX = MathF.Min( maxX, camCenter.x + _config.CameraRadius );
			minY = MathF.Max( minY, camCenter.y - _config.CameraRadius );
			maxY = MathF.Min( maxY, camCenter.y + _config.CameraRadius );
		}

		if ( maxX <= minX || maxY <= minY )
		{
			_status.Text = "La zone sélectionnée est hors du terrain.";
			return;
		}

		var layer = FindLayer( scene, _selectedDef ) ?? ClutterByDefinitionTool.CreateLayer( scene, _selectedDef );
		layer.Storage ??= new ClutterGridSystem.ClutterStorage();

		if ( replaceExisting )
			ClearLayerContents( layer );

		int hardCap = _config.MaxInstances;

		var (defDensity, scaleRange, heightOffset, alignToNormal, randomYaw) = ReadScattererParams( _selectedDef );
		float densityPer1000 = MathF.Max( 0.05f, defDensity * 60f * _config.DensityMultiplier );
		float cellSize = MathF.Max( 8f, 1000f / MathF.Sqrt( densityPer1000 ) );
		int cols = Math.Max( 1, (int)MathF.Ceiling( (maxX - minX) / cellSize ) );
		int rows = Math.Max( 1, (int)MathF.Ceiling( (maxY - minY) / cellSize ) );

		float spacing = MathF.Max( 0f, _config.MinSpacing );
		float spacingSq = spacing * spacing;
		Dictionary<Vector2Int, List<Vector2>> spatial = spacing > 0f ? new() : null;
		if ( spatial is not null && !replaceExisting )
			SeedExistingSpacing( layer, spatial, spacing );

		float avoidClearance = _config.AvoidOtherClutter ? MathF.Max( 0f, _config.OtherClutterClearance ) : 0f;
		float avoidClearanceSq = avoidClearance * avoidClearance;
		Dictionary<Vector2Int, List<Vector2>> avoidSpatial = avoidClearance > 0f ? new() : null;
		if ( avoidSpatial is not null )
			SeedAvoidSpatial( scene, _selectedDef, avoidSpatial, avoidClearance, _config.UseCameraRadius, camCenter, _config.CameraRadius );

		float minScale = MathF.Min( scaleRange.Min, scaleRange.Max );
		float maxScale = MathF.Max( scaleRange.Min, scaleRange.Max );
		float totalWeight = validEntries.Sum( e => e.Weight );
		float cosMaxSlope = MathF.Cos( Math.Clamp( _config.MaxSlopeDegrees, 0f, 89f ) * MathF.PI / 180f );
		var rng = _config.Seed == 0 ? Random.Shared : new Random( _config.Seed );
		int clusterSeed = _config.Seed == 0 ? rng.Next() : _config.Seed;
		float clusterSize = MathF.Max( 50f, _config.ClusterSize );
		float clustering = _config.EnableSpeciesClustering ? Math.Clamp( _config.SpeciesClustering, 0f, 1f ) : 0f;

		int placed = 0;
		int skippedByOtherClutter = 0;
		bool hitCap = false;

		using var scope = scene.Push();
		for ( int gy = 0; gy < rows && !hitCap; gy++ )
		{
			for ( int gx = 0; gx < cols; gx++ )
			{
				if ( placed >= hardCap )
				{
					hitCap = true;
					break;
				}

				float wx = minX + (gx + (float)rng.NextDouble()) * cellSize;
				float wy = minY + (gy + (float)rng.NextDouble()) * cellSize;
				if ( wx > maxX || wy > maxY )
					continue;

			if ( _config.UseCameraRadius )
			{
				float dx = wx - camCenter.x;
				float dy = wy - camCenter.y;
				if ( dx * dx + dy * dy > radiusSq )
					continue;
			}

			if ( !SampleTerrain( terrain, wx, wy, out float wz, out Vector3 normal ) )
				continue;

			if ( wz < _config.MinWorldZ || wz > _config.MaxWorldZ )
				continue;

			if ( normal.z < cosMaxSlope )
				continue;

			if ( _selectedMat is not null )
			{
				var info = terrain.GetMaterialAtWorldPosition( new Vector3( wx, wy, wz ) );
				if ( info is null || info.Value.IsHole )
					continue;

				float weight = 0f;
				if ( ReferenceEquals( info.Value.BaseMaterial, _selectedMat ) )
					weight += 1f - info.Value.BlendFactor;
				if ( ReferenceEquals( info.Value.OverlayMaterial, _selectedMat ) )
					weight += info.Value.BlendFactor;
				if ( weight < _config.MinMaterialWeight )
					continue;
			}

			if ( avoidSpatial is not null && IsWithinDistance( avoidSpatial, new Vector2( wx, wy ), avoidClearance, avoidClearanceSq ) )
			{
				skippedByOtherClutter++;
				continue;
			}

			if ( spatial is not null && !TryReserveSpacing( spatial, new Vector2( wx, wy ), spacing, spacingSq ) )
				continue;

			var entry = PickClusteredEntry( validEntries, totalWeight, wx, wy, clusterSize, clustering, clusterSeed, rng );
			float scale = MathX.Lerp( minScale, maxScale, (float)rng.NextDouble() ) * entry.LocalScale;
			var rot = ComputePlacementRotation( normal, randomYaw, _config.AlignToSlope,
				_config.SlopeAlignment, _config.MaxTiltDegrees, _config.RandomTiltDegrees, rng );

			var pos = new Vector3( wx, wy, wz + heightOffset );
			if ( entry.Prefab is { } prefab )
			{
				var go = prefab.Clone( pos, rot );
				go.WorldScale = Vector3.One * scale;
				go.SetParent( layer.GameObject, true );
				go.Tags.Add( PrefabTag );
			}
			else if ( entry.Model is { } model )
			{
				layer.Storage.AddInstance( model.ResourcePath, pos, rot, scale, entry.EnablePhysics );
			}

				placed++;
			}
		}

		bool bakedImpostors = false;
		if ( LayerPrefabsHaveImpostors( layer ) )
		{
			var forest = layer.GameObject.Components.GetOrCreate<InstancedTreeForest>();
			forest.BakeChildTreePrefabs();
			forest.AutoLinkImpostorModels();
			bakedImpostors = true;
		}

		ClutterByDefinitionTool.RefreshLayer( layer );
		ClutterSceneChanges.MarkModified( session );
		SaveConfig();
		sw.Stop();

		string impostorNote = bakedImpostors ? " (converti en forêt instanciée + impostors)" : "";
		string avoidNote = skippedByOtherClutter > 0 ? $" · {skippedByOtherClutter:N0} évité(s) sur autres clutter" : "";
		string capNote = hitCap ? $" — PLAFOND {hardCap:N0} ATTEINT (augmente le plafond ou réduis la zone)" : "";
		_status.Text = $"{placed:N0} instance(s) générée(s) (pas ~{cellSize:0.#} u) dans Clutter · {_selectedDef.ResourceName}{impostorNote} en {sw.ElapsedMilliseconds} ms{avoidNote}{capNote}.";
		UpdateLayerInfo();
		RefreshAvoidLayers();
	}

	private static Rotation ComputePlacementRotation( Vector3 terrainNormal, bool randomYaw, bool alignToSlope,
		float slopeAlignment, float maxTiltDegrees, float randomTiltDegrees, Random rng )
	{
		var yawRot = randomYaw ? Rotation.FromYaw( (float)rng.NextDouble() * 360f ) : Rotation.Identity;
		if ( !alignToSlope )
			return yawRot;

		var align = Math.Clamp( slopeAlignment, 0f, 1f );
		var slopeRot = align > 0f
			? Rotation.Slerp( Rotation.Identity, Rotation.FromToRotation( Vector3.Up, terrainNormal ), align )
			: Rotation.Identity;
		var up = (slopeRot * Vector3.Up).Normal;

		if ( randomTiltDegrees > 0f )
		{
			float az = (float)rng.NextDouble() * MathF.PI * 2f;
			var randomAxis = new Vector3( MathF.Cos( az ), MathF.Sin( az ), 0f );
			float randDeg = (float)rng.NextDouble() * Math.Clamp( randomTiltDegrees, 0f, 45f );
			if ( randDeg > 0.001f )
				up = (Rotation.FromAxis( randomAxis, randDeg ) * up).Normal;
		}

		float maxTiltDeg = Math.Clamp( maxTiltDegrees, 0f, 89f );
		float currentTiltDeg = MathF.Acos( Math.Clamp( up.z, -1f, 1f ) ) * (180f / MathF.PI);
		if ( currentTiltDeg > maxTiltDeg )
		{
			var clampAxis = Vector3.Cross( Vector3.Up, up );
			up = clampAxis.LengthSquared > 1e-8f
				? (Rotation.FromAxis( clampAxis.Normal, maxTiltDeg ) * Vector3.Up).Normal
				: Vector3.Up;
		}

		return Rotation.FromToRotation( Vector3.Up, up ) * yawRot;
	}

	private static ClutterEntry PickClusteredEntry( List<ClutterEntry> entries, float totalWeight, float wx, float wy, float clusterSize, float clustering, int clusterSeed, Random rng )
	{
		if ( entries.Count <= 1 || clustering <= 0f || rng.NextDouble() >= clustering )
			return PickWeightedEntry( entries, totalWeight, rng );

		int cx = (int)MathF.Floor( wx / clusterSize );
		int cy = (int)MathF.Floor( wy / clusterSize );
		int bestX = cx, bestY = cy;
		float bestDistSq = float.MaxValue;

		for ( int dx = -1; dx <= 1; dx++ )
		{
			for ( int dy = -1; dy <= 1; dy++ )
			{
				int nx = cx + dx;
				int ny = cy + dy;
				float px = (nx + Hash01( nx, ny, clusterSeed )) * clusterSize;
				float py = (ny + Hash01( nx, ny, clusterSeed ^ 0x27d4eb2d )) * clusterSize;
				float ddx = wx - px;
				float ddy = wy - py;
				float d2 = ddx * ddx + ddy * ddy;
				if ( d2 < bestDistSq )
				{
					bestDistSq = d2;
					bestX = nx;
					bestY = ny;
				}
			}
		}

		float r = Hash01( bestX, bestY, clusterSeed ^ 0x51f15e ) * totalWeight;
		return PickWeightedEntryByRoll( entries, r );
	}

	private static float Hash01( int x, int y, int seed )
	{
		unchecked
		{
			uint h = (uint)seed;
			h ^= (uint)x * 0x9e3779b1u;
			h = (h ^ (h >> 16)) * 0x85ebca6bu;
			h ^= (uint)y * 0xc2b2ae35u;
			h = (h ^ (h >> 13)) * 0xc2b2ae35u;
			h ^= h >> 16;
			return (h & 0x00FFFFFFu) / 16777216f;
		}
	}

	private static ClutterEntry PickWeightedEntry( List<ClutterEntry> entries, float totalWeight, Random rng )
	{
		return PickWeightedEntryByRoll( entries, (float)rng.NextDouble() * totalWeight );
	}

	private static ClutterEntry PickWeightedEntryByRoll( List<ClutterEntry> entries, float r )
	{
		float acc = 0f;
		for ( int i = 0; i < entries.Count; i++ )
		{
			acc += entries[i].Weight;
			if ( r <= acc )
				return entries[i];
		}
		return entries[^1];
	}

	private static void SeedExistingSpacing( ClutterComponent layer, Dictionary<Vector2Int, List<Vector2>> spatial, float spacing )
	{
		if ( layer.Storage is not null )
		{
			foreach ( var bucket in layer.Storage.GetAllInstances().Values )
			{
				foreach ( var inst in bucket )
					AddToSpatial( spatial, new Vector2( inst.Position.x, inst.Position.y ), spacing );
			}
		}
		foreach ( var child in layer.GameObject.Children )
		{
			if ( child.IsValid() && child.Tags.Has( PrefabTag ) )
				AddToSpatial( spatial, new Vector2( child.WorldPosition.x, child.WorldPosition.y ), spacing );
		}
		var forest = layer.GameObject.Components.Get<InstancedTreeForest>( FindMode.EverythingInSelf );
		if ( forest.IsValid() && forest.Groups is not null )
		{
			foreach ( var g in forest.Groups )
			{
				if ( g?.Instances is null )
					continue;
				foreach ( var inst in g.Instances )
					AddToSpatial( spatial, new Vector2( inst.Position.x, inst.Position.y ), spacing );
			}
		}
	}

	private void SeedAvoidSpatial( Scene scene, ClutterDefinition targetDef, Dictionary<Vector2Int, List<Vector2>> spatial,
		float clearance, bool useCameraRadius, Vector2 camCenter, float cameraRadius )
	{
		float maxCamDist = cameraRadius + clearance;
		float maxCamDistSq = maxCamDist * maxCamDist;

		foreach ( var other in scene.GetAllComponents<ClutterComponent>() )
		{
			if ( !other.IsValid() || other.Clutter is null || SameDefinition( other.Clutter, targetDef ) || IsLayerUnchecked( other.Clutter ) )
				continue;

			if ( other.Storage is not null )
			{
				foreach ( var bucket in other.Storage.GetAllInstances().Values )
				{
					foreach ( var inst in bucket )
					{
						var p = new Vector2( inst.Position.x, inst.Position.y );
						if ( useCameraRadius && p.DistanceSquared( camCenter ) > maxCamDistSq )
							continue;
						AddToSpatial( spatial, p, clearance );
					}
				}
			}

			foreach ( var child in other.GameObject.Children )
			{
				if ( !child.IsValid() || !child.Tags.Has( PrefabTag ) )
					continue;
				var p = new Vector2( child.WorldPosition.x, child.WorldPosition.y );
				if ( useCameraRadius && p.DistanceSquared( camCenter ) > maxCamDistSq )
					continue;
				AddToSpatial( spatial, p, clearance );
			}

			var forest = other.GameObject.Components.Get<InstancedTreeForest>( FindMode.EverythingInSelf );
			if ( forest.IsValid() && forest.Groups is not null )
			{
				foreach ( var g in forest.Groups )
				{
					if ( g?.Instances is null )
						continue;
					foreach ( var inst in g.Instances )
					{
						var p = new Vector2( inst.Position.x, inst.Position.y );
						if ( useCameraRadius && p.DistanceSquared( camCenter ) > maxCamDistSq )
							continue;
						AddToSpatial( spatial, p, clearance );
					}
				}
			}
		}
	}

	private static bool IsWithinDistance( Dictionary<Vector2Int, List<Vector2>> spatial, Vector2 p, float radius, float radiusSq )
	{
		int cx = (int)MathF.Floor( p.x / radius );
		int cy = (int)MathF.Floor( p.y / radius );
		for ( int dx = -1; dx <= 1; dx++ )
		{
			for ( int dy = -1; dy <= 1; dy++ )
			{
				if ( !spatial.TryGetValue( new Vector2Int( cx + dx, cy + dy ), out var list ) )
					continue;
				for ( int i = 0; i < list.Count; i++ )
				{
					if ( list[i].DistanceSquared( p ) < radiusSq )
						return true;
				}
			}
		}
		return false;
	}

	private static bool TryReserveSpacing( Dictionary<Vector2Int, List<Vector2>> spatial, Vector2 p, float spacing, float spacingSq )
	{
		int cx = (int)MathF.Floor( p.x / spacing );
		int cy = (int)MathF.Floor( p.y / spacing );
		for ( int dx = -1; dx <= 1; dx++ )
		{
			for ( int dy = -1; dy <= 1; dy++ )
			{
				if ( !spatial.TryGetValue( new Vector2Int( cx + dx, cy + dy ), out var list ) )
					continue;
				for ( int i = 0; i < list.Count; i++ )
				{
					if ( list[i].DistanceSquared( p ) < spacingSq )
						return false;
				}
			}
		}
		AddToSpatial( spatial, p, spacing );
		return true;
	}

	private static void AddToSpatial( Dictionary<Vector2Int, List<Vector2>> spatial, Vector2 p, float spacing )
	{
		var key = new Vector2Int( (int)MathF.Floor( p.x / spacing ), (int)MathF.Floor( p.y / spacing ) );
		if ( !spatial.TryGetValue( key, out var list ) )
		{
			list = new List<Vector2>( 4 );
			spatial[key] = list;
		}
		list.Add( p );
	}

	private static bool SampleTerrain( Terrain terrain, float wx, float wy, out float wz, out Vector3 normal )
	{
		wz = 0f;
		normal = Vector3.Up;
		var storage = terrain.Storage;
		var hm = storage?.HeightMap;
		if ( hm is null || hm.Length == 0 )
			return false;

		int res = storage.Resolution;
		float size = storage.TerrainSize;
		float height = storage.TerrainHeight;
		var origin = terrain.WorldPosition;
		if ( res <= 1 || size <= 0f )
			return false;

		float fu = (wx - origin.x) / size * (res - 1);
		float fv = (wy - origin.y) / size * (res - 1);
		if ( fu < 0f || fu > res - 1 || fv < 0f || fv > res - 1 )
			return false;

		int u0 = Math.Clamp( (int)MathF.Floor( fu ), 0, res - 1 );
		int v0 = Math.Clamp( (int)MathF.Floor( fv ), 0, res - 1 );
		int u1 = Math.Min( u0 + 1, res - 1 );
		int v1 = Math.Min( v0 + 1, res - 1 );
		float tx = fu - u0;
		float ty = fv - v0;

		float h00 = hm[v0 * res + u0];
		float h10 = hm[v0 * res + u1];
		float h01 = hm[v1 * res + u0];
		float h11 = hm[v1 * res + u1];
		float h = MathX.Lerp( MathX.Lerp( h00, h10, tx ), MathX.Lerp( h01, h11, tx ), ty );
		wz = origin.z + (h / 65535f) * height;

		float cellWorld = size / (res - 1);
		float zL = (hm[v0 * res + Math.Max( u0 - 1, 0 )] / 65535f) * height;
		float zR = (hm[v0 * res + Math.Min( u0 + 1, res - 1 )] / 65535f) * height;
		float zD = (hm[Math.Max( v0 - 1, 0 ) * res + u0] / 65535f) * height;
		float zU = (hm[Math.Min( v0 + 1, res - 1 ) * res + u0] / 65535f) * height;
		normal = new Vector3( (zL - zR) / (2f * cellWorld), (zD - zU) / (2f * cellWorld), 1f ).Normal;
		return true;
	}
}
