using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

namespace Shura.EditorTools;

public sealed class DdgiTilesConfig
{
	[Title( "Colonnes (X)" ), Range( 1, 8 )]
	public int GridX { get; set; } = 3;

	[Title( "Lignes (Y)" ), Range( 1, 8 )]
	public int GridY { get; set; } = 3;

	[Title( "Probe Density" ), Range( 1, 15 )]
	public int ProbeDensity { get; set; } = 3;

	[Title( "Blend Distance" ), Range( 0, 1024 )]
	public float BlendDistance { get; set; } = 256f;

	[Title( "Décalage bas (au-dessus du sol)" ), Range( -256, 512 )]
	public float BottomOffset { get; set; } = 32f;

	[Title( "Marge haute (au-dessus du sol)" ), Range( 128, 6000 )]
	public float TopMargin { get; set; } = 1800f;

	[Title( "Chevauchement XY" ), Range( 0, 512 )]
	public float Overlap { get; set; } = 0f;

	[Title( "Inside Geometry" )]
	public IndirectLightVolume.InsideGeometryBehavior InsideGeometry { get; set; } = IndirectLightVolume.InsideGeometryBehavior.Relocate;

	[Title( "Tags exclus" )]
	public string ExcludeTags { get; set; } = "no-ddgi";

	[Title( "Proxy de canopée auto (arbres)" )]
	public bool UseCanopyProxies { get; set; } = true;

	[Title( "Couleur proxy canopée" )]
	public Color CanopyProxyColor { get; set; } = new Color( 0.11f, 0.17f, 0.08f, 1f );
}

[EditorApp( "Tuiles DDGI", "grid_on", "Gérer et baker les tuiles IndirectLightVolume (DDGI) de la scène active." )]
internal sealed class DdgiTilesWindow : BaseWindow
{
	private const string TilesRootName = "DDGI · Tuiles";
	private const string TilePrefix = "DDGI · Tuile ";
	private const double EstimatedKbPerProbe = 1.5;

	private static readonly PropertyInfo ProbesProp = typeof( IndirectLightVolume ).GetProperty( "Probes", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance );
	private static readonly PropertyInfo GenRelocProp = typeof( IndirectLightVolume ).GetProperty( "GeneratedRelocationTexture", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance );
	private static readonly MethodInfo LoadProbesMethod = typeof( IndirectLightVolume ).GetMethod( "LoadProbesFromRelocationTexture", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance );
	private static readonly MethodInfo GetProbeWorldPosMethod = typeof( IndirectLightVolume ).GetMethod( "GetProbeWorldPosition", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance );
	private static readonly MethodInfo UpdateRelocMethod = typeof( IndirectLightVolume ).GetMethod( "UpdateRelocationTexture", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance );
	private static readonly MethodInfo SaveTextureMethod = typeof( IndirectLightVolume ).GetMethod( "SaveTexture", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance );
	private static readonly MethodInfo MarkDirtyMethod = typeof( IndirectLightVolume ).GetMethod( "MarkDirty", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance );

	private readonly DdgiTilesConfig _config = new();
	private readonly Label _summary;
	private readonly Label _status;
	private readonly ScrollArea _scroll;
	private readonly Layout _tileList;
	private readonly Button _generateBtn;
	private readonly Button _bakeAllBtn;
	private readonly Button _bakeUnbakedBtn;
	private readonly Button _cancelBtn;

	private CancellationTokenSource _bakeCts;
	private bool _isBaking;

	public DdgiTilesWindow()
	{
		WindowTitle = "Tuiles DDGI";
		DeleteOnClose = true;
		Size = new Vector2( 620, 680 );

		Layout = Layout.Column();
		Layout.Margin = 14;
		Layout.Spacing = 8;

		var sheet = new ControlSheet();
		var serialized = _config.GetSerialized();
		foreach ( var propName in new[]
		{
			nameof( DdgiTilesConfig.GridX ),
			nameof( DdgiTilesConfig.GridY ),
			nameof( DdgiTilesConfig.ProbeDensity ),
			nameof( DdgiTilesConfig.BlendDistance ),
			nameof( DdgiTilesConfig.BottomOffset ),
			nameof( DdgiTilesConfig.TopMargin ),
			nameof( DdgiTilesConfig.Overlap ),
			nameof( DdgiTilesConfig.InsideGeometry ),
			nameof( DdgiTilesConfig.ExcludeTags ),
			nameof( DdgiTilesConfig.UseCanopyProxies ),
			nameof( DdgiTilesConfig.CanopyProxyColor )
		} )
		{
			sheet.AddRow( serialized.GetProperty( propName ) );
		}
		Layout.Add( sheet );

		_summary = Layout.Add( new Label( "" ) { WordWrap = true } );

		var row1 = Layout.AddRow();
		row1.Spacing = 6;
		_generateBtn = row1.Add( new Button( "Générer / Recaler les tuiles", "grid_on" ) { Clicked = GenerateOrUpdateTiles } );
		_bakeAllBtn = row1.Add( new Button( "Baker toutes les tuiles", "wb_sunny" ) { Clicked = () => _ = BakeTilesAsync( onlyUnbaked: false ) } );
		_bakeUnbakedBtn = row1.Add( new Button( "Baker non-bakées", "bolt" ) { Clicked = () => _ = BakeTilesAsync( onlyUnbaked: true ) } );

		var row2 = Layout.AddRow();
		row2.Spacing = 6;
		_cancelBtn = row2.Add( new Button( "Annuler", "cancel" ) { Clicked = CancelBake, Enabled = false } );
		row2.Add( new Button( "Tout activer", "visibility" ) { Clicked = () => SetAllTilesEnabled( true ) } );
		row2.Add( new Button( "Tout désactiver", "visibility_off" ) { Clicked = () => SetAllTilesEnabled( false ) } );
		row2.Add( new Button( "Rafraîchir", "refresh" ) { Clicked = RefreshTileList } );
		row2.AddStretchCell();

		_status = Layout.Add( new Label( "" ) { WordWrap = true } );

		_scroll = Layout.Add( new ScrollArea( this ), 1 );
		_scroll.Canvas = new Widget( _scroll );
		_tileList = _scroll.Canvas.Layout = Layout.Column();
		_tileList.Spacing = 4;
		_tileList.Margin = 4;

		RefreshTileList();
	}

	public override void OnDestroyed()
	{
		_bakeCts?.Cancel();
		_bakeCts?.Dispose();
		_bakeCts = null;
		base.OnDestroyed();
	}

	private void SetBusyState( bool baking )
	{
		_isBaking = baking;
		_generateBtn.Enabled = !baking;
		_bakeAllBtn.Enabled = !baking;
		_bakeUnbakedBtn.Enabled = !baking;
		_cancelBtn.Enabled = baking;
	}

	private static Scene GetActiveScene() => SceneEditorSession.Active?.Scene;

	private static GameObject FindTilesRoot( Scene scene )
	{
		return scene?.GetAllObjects( false ).FirstOrDefault( go => go.Name == TilesRootName );
	}

	private static List<GameObject> GetTileObjects( Scene scene )
	{
		var root = FindTilesRoot( scene );
		if ( !root.IsValid() )
			return new List<GameObject>();

		return root.Children
			.Where( c => c.IsValid() && c.Name.StartsWith( TilePrefix, StringComparison.Ordinal ) )
			.OrderBy( c => c.Name, StringComparer.Ordinal )
			.ToList();
	}

	private void GenerateOrUpdateTiles()
	{
		if ( _isBaking )
			return;

		var session = SceneEditorSession.Active;
		var scene = session?.Scene;
		if ( scene is null )
		{
			_status.Text = "Aucune scène active.";
			return;
		}

		int gx = Math.Clamp( _config.GridX, 1, 8 );
		int gy = Math.Clamp( _config.GridY, 1, 8 );
		int density = Math.Clamp( _config.ProbeDensity, 1, 15 );

		var terrain = scene.GetAllComponents<Terrain>().FirstOrDefault();
		float minX = -10000f, minY = -10000f, sizeX = 20000f, sizeY = 20000f;
		if ( terrain.IsValid() && terrain.Storage is not null )
		{
			var tPos = terrain.WorldPosition;
			minX = tPos.x;
			minY = tPos.y;
			sizeX = terrain.Storage.TerrainSize;
			sizeY = terrain.Storage.TerrainSize;
		}

		using var scope = scene.Push();

		// Disable legacy monolithic DDGI volumes outside the tiled root so they don't overlap.
		foreach ( var legacy in scene.GetAllComponents<IndirectLightVolume>() )
		{
			if ( legacy.GameObject?.Parent?.Name != TilesRootName )
				legacy.GameObject.Enabled = false;
		}

		var root = FindTilesRoot( scene );
		if ( !root.IsValid() )
		{
			root = new GameObject( true, TilesRootName );
			var env = scene.GetAllObjects( false ).FirstOrDefault( go => go.Name == "Environment" );
			if ( env.IsValid() )
				root.SetParent( env, false );
		}

		var tags = ParseTags( _config.ExcludeTags );
		var keptNames = new HashSet<string>( StringComparer.Ordinal );
		float cellW = sizeX / gx;
		float cellH = sizeY / gy;

		for ( int ix = 0; ix < gx; ix++ )
		{
			for ( int iy = 0; iy < gy; iy++ )
			{
				string tileName = $"{TilePrefix}[{ix},{iy}]";
				keptNames.Add( tileName );

				float x0 = minX + ix * cellW - _config.Overlap;
				float x1 = minX + (ix + 1) * cellW + _config.Overlap;
				float y0 = minY + iy * cellH - _config.Overlap;
				float y1 = minY + (iy + 1) * cellH + _config.Overlap;

				var (minZ, maxZ) = SampleTerrainZRange( terrain, x0, x1, y0, y1 );
				float z0 = minZ + _config.BottomOffset;
				float z1 = maxZ + _config.TopMargin;

				var center = new Vector3( (x0 + x1) * 0.5f, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f );
				var half = new Vector3( (x1 - x0) * 0.5f, (y1 - y0) * 0.5f, (z1 - z0) * 0.5f );

				var tileGo = root.Children.FirstOrDefault( c => c.IsValid() && c.Name == tileName )
					?? new GameObject( true, tileName );
				if ( tileGo.Parent != root )
					tileGo.SetParent( root, false );

				tileGo.WorldPosition = center;
				var vol = tileGo.Components.GetOrCreate<IndirectLightVolume>();
				vol.Bounds = new BBox( -half, half );
				vol.ProbeDensity = density;
				vol.BlendDistance = _config.BlendDistance;
				vol.InsideGeometry = _config.InsideGeometry;
				vol.RenderExcludeTags.RemoveAll();
				foreach ( var t in tags )
					vol.RenderExcludeTags.Add( t );
			}
		}

		foreach ( var child in root.Children.Where( c => c.IsValid() && c.Name.StartsWith( TilePrefix, StringComparison.Ordinal ) && !keptNames.Contains( c.Name ) ).ToArray() )
		{
			child.DestroyImmediate();
		}

		session.HasUnsavedChanges = true;
		_status.Text = $"{gx * gy} tuile(s) générées/recalées (ProbeDensity = {density}).";
		RefreshTileList();
	}

	private static (float minZ, float maxZ) SampleTerrainZRange( Terrain terrain, float x0, float x1, float y0, float y1 )
	{
		if ( !terrain.IsValid() || terrain.Storage?.HeightMap is not { Length: > 0 } hm )
			return (0f, 0f);

		int res = terrain.Storage.Resolution;
		float size = terrain.Storage.TerrainSize;
		float height = terrain.Storage.TerrainHeight;
		var origin = terrain.WorldPosition;
		if ( res <= 1 || size <= 0f )
			return (origin.z, origin.z);

		int u0 = Math.Clamp( (int)MathF.Floor( (x0 - origin.x) / size * (res - 1) ), 0, res - 1 );
		int u1 = Math.Clamp( (int)MathF.Ceiling( (x1 - origin.x) / size * (res - 1) ), 0, res - 1 );
		int v0 = Math.Clamp( (int)MathF.Floor( (y0 - origin.y) / size * (res - 1) ), 0, res - 1 );
		int v1 = Math.Clamp( (int)MathF.Ceiling( (y1 - origin.y) / size * (res - 1) ), 0, res - 1 );

		ushort minH = ushort.MaxValue;
		ushort maxH = ushort.MinValue;
		for ( int v = v0; v <= v1; v++ )
		{
			int row = v * res;
			for ( int u = u0; u <= u1; u++ )
			{
				ushort h = hm[row + u];
				if ( h < minH ) minH = h;
				if ( h > maxH ) maxH = h;
			}
		}

		if ( minH > maxH )
			return (origin.z, origin.z);

		float zMin = origin.z + (minH / 65535f) * height;
		float zMax = origin.z + (maxH / 65535f) * height;
		return (zMin, zMax);
	}

	private static float? SampleTerrainHeightAt( Terrain terrain, float worldX, float worldY )
	{
		if ( !terrain.IsValid() || terrain.Storage?.HeightMap is not { Length: > 0 } hm )
			return null;

		int res = terrain.Storage.Resolution;
		float size = terrain.Storage.TerrainSize;
		float height = terrain.Storage.TerrainHeight;
		var origin = terrain.WorldPosition;
		if ( res <= 1 || size <= 0f )
			return null;

		float fu = (worldX - origin.x) / size * (res - 1);
		float fv = (worldY - origin.y) / size * (res - 1);
		if ( fu < 0f || fu > res - 1 || fv < 0f || fv > res - 1 )
			return null;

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
		return origin.z + (h / 65535f) * height;
	}

	internal static int DeactivateUndergroundProbes( IndirectLightVolume vol, Terrain terrain, float clearance = 8f )
	{
		if ( !vol.IsValid() || !terrain.IsValid() || vol.IrradianceTexture is null )
			return 0;

		var counts = vol.ProbeCounts;
		if ( counts.x <= 0 || counts.y <= 0 || counts.z <= 0 )
			return 0;

		if ( ProbesProp is null || GetProbeWorldPosMethod is null || UpdateRelocMethod is null || GenRelocProp is null || SaveTextureMethod is null )
			return 0;

		var probes = ProbesProp.GetValue( vol ) as Array;
		if ( probes is null )
		{
			LoadProbesMethod?.Invoke( vol, null );
			probes = ProbesProp.GetValue( vol ) as Array;
		}
		if ( probes is null || probes.Length == 0 )
			return 0;

		var elemType = probes.GetValue( 0 ).GetType();
		var activeProp = elemType.GetProperty( "Active" );
		var offsetProp = elemType.GetProperty( "Offset" );
		if ( activeProp is null || offsetProp is null )
			return 0;

		int deactivated = 0;
		int idx = 0;
		for ( int z = 0; z < counts.z; z++ )
		{
			for ( int y = 0; y < counts.y; y++ )
			{
				for ( int x = 0; x < counts.x; x++ )
				{
					var probeObj = probes.GetValue( idx );
					if ( (bool)activeProp.GetValue( probeObj ) )
					{
						var offset = (Vector3)offsetProp.GetValue( probeObj );
						var basePos = (Vector3)GetProbeWorldPosMethod.Invoke( vol, new object[] { new Vector3Int( x, y, z ) } );
						var worldPos = basePos + offset;
						var terrainZ = SampleTerrainHeightAt( terrain, worldPos.x, worldPos.y );
						if ( terrainZ.HasValue && worldPos.z < terrainZ.Value + clearance )
						{
							activeProp.SetValue( probeObj, false );
							probes.SetValue( probeObj, idx );
							deactivated++;
						}
					}
					idx++;
				}
			}
		}

		if ( deactivated > 0 )
		{
			UpdateRelocMethod.Invoke( vol, null );
			if ( GenRelocProp.GetValue( vol ) is Texture genTex )
			{
				var saved = SaveTextureMethod.Invoke( vol, new object[] { genTex, "relocation", null } ) as Texture;
				if ( saved is not null )
					vol.RelocationTexture = saved;
			}
			MarkDirtyMethod?.Invoke( vol, null );
		}

		return deactivated;
	}

	private static string[] ParseTags( string raw )
	{
		return (raw ?? "")
			.Split( new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries );
	}

	private async Task BakeTilesAsync( bool onlyUnbaked )
	{
		if ( _isBaking )
			return;

		var scene = GetActiveScene();
		if ( scene is null )
		{
			_status.Text = "Aucune scène active.";
			return;
		}

		var targets = GetTileObjects( scene )
			.Where( go => go.Enabled )
			.Select( go => (go, vol: go.Components.Get<IndirectLightVolume>( FindMode.EverythingInSelf )) )
			.Where( x => x.vol.IsValid() && (!onlyUnbaked || x.vol.IrradianceTexture is null) )
			.ToList();

		if ( targets.Count == 0 )
		{
			_status.Text = onlyUnbaked ? "Toutes les tuiles actives sont déjà bakées." : "Aucune tuile active à baker.";
			return;
		}

		await BakeVolumeListAsync( targets );
	}

	private async Task BakeSingleTileAsync( GameObject tileGo )
	{
		if ( _isBaking || !tileGo.IsValid() )
			return;

		var vol = tileGo.Components.Get<IndirectLightVolume>( FindMode.EverythingInSelf );
		if ( !vol.IsValid() )
			return;

		await BakeVolumeListAsync( new List<(GameObject go, IndirectLightVolume vol)> { (tileGo, vol) } );
	}

	private async Task BakeVolumeListAsync( List<(GameObject go, IndirectLightVolume vol)> targets )
	{
		if ( string.IsNullOrEmpty( SceneEditorSession.Active?.Scene?.Source?.ResourcePath ) )
		{
			_status.Text = "Enregistre d'abord la scène avant de baker le DDGI.";
			return;
		}

		_bakeCts?.Dispose();
		_bakeCts = new CancellationTokenSource();
		var ct = _bakeCts.Token;
		SetBusyState( true );

		int done = 0;
		var scene = GetActiveScene();
		var terrain = scene?.GetAllComponents<Terrain>().FirstOrDefault();
		using var canopyScope = _config.UseCanopyProxies && scene is not null
			? BeginCanopyProxies( scene, _config.CanopyProxyColor )
			: null;
		try
		{
			for ( int i = 0; i < targets.Count; i++ )
			{
				ct.ThrowIfCancellationRequested();
				var (go, vol) = targets[i];
				if ( !vol.IsValid() )
					continue;

				_status.Text = $"Bake tuile {i + 1}/{targets.Count} ({go.Name})…";
				await vol.BakeProbes( ct );
				int deactivated = DeactivateUndergroundProbes( vol, terrain );
				done++;
				if ( deactivated > 0 )
					_status.Text = $"Tuile {go.Name} : {deactivated} probe(s) sous le terrain désactivée(s).";
				RefreshTileList();
			}

			SceneEditorSession.Active.HasUnsavedChanges = true;
			_status.Text = $"Bake terminé ({done}/{targets.Count} tuile(s)). Pense à sauvegarder la scène.";
		}
		catch ( OperationCanceledException )
		{
			_status.Text = $"Bake annulé ({done}/{targets.Count} tuile(s) terminée(s)).";
		}
		catch ( Exception ex )
		{
			_status.Text = $"Erreur pendant le bake : {ex.Message}";
		}
		finally
		{
			if ( IsValid )
			{
				SetBusyState( false );
				RefreshTileList();
			}
		}
	}

	private void CancelBake()
	{
		_bakeCts?.Cancel();
	}

	private void SetAllTilesEnabled( bool enabled )
	{
		var session = SceneEditorSession.Active;
		var tiles = GetTileObjects( session?.Scene );
		foreach ( var go in tiles )
			go.Enabled = enabled;

		if ( session is not null && tiles.Count > 0 )
			session.HasUnsavedChanges = true;

		_status.Text = enabled ? $"{tiles.Count} tuile(s) activée(s)." : $"{tiles.Count} tuile(s) désactivée(s).";
		RefreshTileList();
	}

	private void RefreshTileList()
	{
		if ( !IsValid || !_tileList.IsValid() )
			return;

		_tileList.Clear( true );

		var scene = GetActiveScene();
		if ( scene is null )
		{
			_summary.Text = "Aucune scène active.";
			return;
		}

		var terrain = scene.GetAllComponents<Terrain>().FirstOrDefault();
		string terrainInfo = terrain.IsValid() && terrain.Storage is not null
			? $"Terrain {terrain.Storage.TerrainSize:0}×{terrain.Storage.TerrainSize:0} (res {terrain.Storage.Resolution})"
			: "Aucun terrain (fallback 20000×20000)";

		var tiles = GetTileObjects( scene );
		long totalProbes = 0;
		int bakedCount = 0;

		foreach ( var go in tiles )
		{
			var vol = go.Components.Get<IndirectLightVolume>( FindMode.EverythingInSelf );
			if ( !vol.IsValid() )
				continue;

			var counts = vol.ProbeCounts;
			if ( counts.x <= 0 || counts.y <= 0 || counts.z <= 0 )
			{
				var size = vol.Bounds.Size;
				float spacing = 1024f / Math.Max( 1, vol.ProbeDensity );
				counts = new Vector3Int(
					Math.Max( 2, (int)MathF.Ceiling( size.x / spacing ) + 1 ),
					Math.Max( 2, (int)MathF.Ceiling( size.y / spacing ) + 1 ),
					Math.Max( 2, (int)MathF.Ceiling( size.z / spacing ) + 1 )
				);
			}
			long probes = (long)counts.x * counts.y * counts.z;
			totalProbes += probes;
			bool isBaked = vol.IrradianceTexture is not null;
			if ( isBaked ) bakedCount++;

			double vramMb = (probes * EstimatedKbPerProbe) / 1024.0;
			string state = !go.Enabled ? "Désactivée" : (isBaked ? "Bakée" : "Non bakée");

			var row = _tileList.AddRow();
			row.Spacing = 6;
			row.Add( new Label( $"{go.Name}  |  {state}  |  D={vol.ProbeDensity}  |  {counts.x}×{counts.y}×{counts.z} ({probes:N0} probes, ~{vramMb:0.1} Mo)" ), 1 );
			row.Add( new Button( "Sélectionner" )
			{
				Clicked = () =>
				{
					var sel = SceneEditorSession.Active?.Selection;
					if ( sel is not null )
					{
						sel.Clear();
						sel.Add( go );
					}
				}
			} );
			row.Add( new Button( "Baker" ) { Enabled = !_isBaking, Clicked = () => _ = BakeSingleTileAsync( go ) } );
			row.Add( new Button( "Vider" )
			{
				Enabled = !_isBaking && isBaked,
				Clicked = () =>
				{
					vol.IrradianceTexture = null;
					vol.DistanceTexture = null;
					vol.RelocationTexture = null;
					if ( SceneEditorSession.Active is { } s ) s.HasUnsavedChanges = true;
					RefreshTileList();
				}
			} );
		}

		double totalMb = (totalProbes * EstimatedKbPerProbe) / 1024.0;
		_summary.Text = $"Scène : {scene.Name} | {terrainInfo}\nTuiles : {tiles.Count} ({bakedCount} bakées) | Total : {totalProbes:N0} probes (~{totalMb:0.1} Mo VRAM estimés)";
	}

	internal static IDisposable BeginCanopyProxies( Scene scene, Color canopyColor )
	{
		return new CanopyProxyScope( scene, canopyColor );
	}

	private sealed class CanopyProxyScope : IDisposable
	{
		private const string ProxyRootName = "DDGI · Canopy Proxies (temp)";
		private const string NoDdgiTag = "no-ddgi";

		private readonly GameObject _proxyRoot;
		private readonly List<GameObject> _taggedTrees = new();

		public CanopyProxyScope( Scene scene, Color canopyColor )
		{
			if ( scene is null )
				return;

			using var scope = scene.Push();
			_proxyRoot = new GameObject( true, ProxyRootName );

			var trees = scene.GetAllComponents<ModelRenderer>()
				.Where( mr => IsTreeModel( mr.Model?.ResourcePath ) )
				.ToList();

			foreach ( var mr in trees )
			{
				var go = mr.GameObject;
				if ( !go.Tags.Has( NoDdgiTag ) )
				{
					go.Tags.Add( NoDdgiTag );
					_taggedTrees.Add( go );
				}

				var b = mr.Bounds;
				if ( b.Size.x <= 1f || b.Size.y <= 1f || b.Size.z <= 1f )
					continue;

				var center = new Vector3( b.Center.x, b.Center.y, b.Mins.z + b.Size.z * 0.78f );
				var scale = new Vector3( b.Size.x * 0.85f / 64f, b.Size.y * 0.85f / 64f, b.Size.z * 0.30f / 64f );

				var proxyGo = new GameObject( true, $"Proxy · {go.Name}" );
				proxyGo.SetParent( _proxyRoot, false );
				proxyGo.WorldPosition = center;
				proxyGo.WorldScale = scale;

				var proxyMr = proxyGo.Components.Create<ModelRenderer>();
				proxyMr.Model = Model.Sphere;
				proxyMr.Tint = canopyColor;
				proxyMr.RenderType = ModelRenderer.ShadowRenderType.On;
			}
		}

		private static bool IsTreeModel( string path )
		{
			if ( string.IsNullOrEmpty( path ) )
				return false;
			if ( !path.StartsWith( "models/vegetation/trees/", StringComparison.OrdinalIgnoreCase ) )
				return false;
			return !path.Contains( "deadtrunk", StringComparison.OrdinalIgnoreCase )
				&& !path.Contains( "fallentree", StringComparison.OrdinalIgnoreCase );
		}

		public void Dispose()
		{
			if ( _proxyRoot.IsValid() )
				_proxyRoot.DestroyImmediate();

			foreach ( var go in _taggedTrees )
			{
				if ( go.IsValid() )
					go.Tags.Remove( NoDdgiTag );
			}
			_taggedTrees.Clear();
		}
	}
}
