using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Editor;
using Editor.Mcp;
using Sandbox;

namespace Shura.EditorTools;

public sealed class TreeImpostorOptions
{
	public int GridSize { get; set; } = 8;
	public int AtlasResolution { get; set; } = 1024;
	public int DilationPasses { get; set; } = 12;
	public float AlbedoBrightness { get; set; } = 1.20f;
}

public sealed record TreeImpostorResult(
	string SourceModelPath,
	string ImpostorModelPath,
	string MaterialPath,
	string ColorTexturePath,
	string OpacityTexturePath,
	string NormalTexturePath,
	int TriangleCount,
	string DebugInfo );

public static class TreeImpostorGenerator
{
	private const string ModelsSubDir = "models/vegetation/impostors";
	private const string MaterialsSubDir = "materials/vegetation/impostors";
	private const string TexturesSubDir = "textures/materials/vegetation/impostors";

	public static string AssetsRoot => Path.Combine(
		(Project.Current ?? throw new InvalidOperationException( "Aucun projet actif." )).RootDirectory.FullName,
		"Assets" );

	public static List<TreeImpostorResult> GenerateForModels( IEnumerable<string> modelPaths, TreeImpostorOptions options = null )
	{
		options ??= new TreeImpostorOptions();
		var results = new List<TreeImpostorResult>();

		foreach ( var rawPath in modelPaths.Where( p => !string.IsNullOrWhiteSpace( p ) ).Distinct( StringComparer.OrdinalIgnoreCase ) )
		{
			string normPath = NormalizeAssetPath( rawPath );
			var model = Model.Load( normPath );
			if ( model is null || model.IsError )
				throw new InvalidOperationException( $"Impossible de charger le modèle « {normPath} »." );

			results.Add( GenerateSingle( model, normPath, options ) );
		}

		return results;
	}

	public static TreeImpostorResult GenerateSingle( Model sourceModel, string sourceModelPath, TreeImpostorOptions options )
	{
		options ??= new TreeImpostorOptions();
		int gridSize = Math.Clamp( options.GridSize, 4, 16 );
		int atlasRes = Math.Clamp( options.AtlasResolution, 512, 4096 );
		int cellSize = atlasRes / gridSize;
		int finalAtlasRes = cellSize * gridSize;
		string stem = Path.GetFileNameWithoutExtension( sourceModelPath );

		BBox bounds = sourceModel.Bounds;
		Vector3 center = bounds.Center;
		float radius = (bounds.Size * 0.5f).Length * 1.03f;
		radius = MathF.Max( radius, 10f );

		using var colorAtlas = new Bitmap( finalAtlasRes, finalAtlasRes );
		using var opacityAtlas = new Bitmap( finalAtlasRes, finalAtlasRes );
		using var normalAtlas = new Bitmap( finalAtlasRes, finalAtlasRes );

		colorAtlas.Clear( new Color32( 40, 55, 30, 255 ) );
		opacityAtlas.Clear( new Color32( 0, 0, 0, 255 ) );
		normalAtlas.Clear( new Color32( 128, 128, 255, 255 ) );

		var scene = new Scene();
		try
		{
			using var scope = scene.Push();

			var modelGo = new GameObject( true, "ImpostorSource" );
			modelGo.WorldPosition = Vector3.Zero;
			var renderer = modelGo.Components.Create<ModelRenderer>();
			renderer.Model = sourceModel;

			// Soft-AO studio rig: shadowed overhead key light bakes natural canopy depth & self-occlusion
			var ambientGo = new GameObject( true, "Ambient" );
			var ambient = ambientGo.Components.Create<AmbientLight>();
			ambient.Color = Color.White * 0.28f;
			AddCaptureLight( new Angles( 65, 35, 0 ), Color.White * 1.15f, shadows: true );
			AddCaptureLight( new Angles( 35, 215, 0 ), Color.White * 0.35f, shadows: false );
			AddCaptureLight( new Angles( -20, 125, 0 ), Color.White * 0.22f, shadows: false );

			var camGo = new GameObject( true, "ImpostorCaptureCamera" );
			var cam = camGo.Components.Create<CameraComponent>();
			cam.Orthographic = true;
			cam.EnablePostProcessing = false;
			cam.DebugMode = SceneCameraDebugMode.Normal;
			cam.ZNear = 1f;
			cam.ZFar = radius * 10f;
			cam.OrthographicHeight = radius * 2f;

			using var blackFrame = new Bitmap( cellSize, cellSize );
			using var whiteFrame = new Bitmap( cellSize, cellSize );

			for ( int gy = 0; gy < gridSize; gy++ )
			{
				float v = (float)gy / (gridSize - 1);
				float hy = v * 2f - 1f;

				for ( int gx = 0; gx < gridSize; gx++ )
				{
					float u = (float)gx / (gridSize - 1);
					float hx = u * 2f - 1f;

					float ox = (hx - hy) * 0.5f;
					float oy = (hx + hy) * 0.5f;
					float oz = 1f - MathF.Abs( ox ) - MathF.Abs( oy );
					Vector3 dir = new Vector3( ox, oy, MathF.Max( oz, 0f ) ).Normal;
					Vector3 upRef = MathF.Abs( dir.z ) > 0.999f ? new Vector3( 1, 0, 0 ) : new Vector3( 0, 0, 1 );

					cam.WorldPosition = center + dir * (radius * 4f);
					cam.WorldRotation = Rotation.LookAt( -dir, upRef );

					cam.BackgroundColor = Color.Black;
					cam.RenderToBitmap( blackFrame );
					cam.BackgroundColor = Color.White;
					cam.RenderToBitmap( whiteFrame );

					Vector3 camRight = Vector3.Cross( upRef, dir ).Normal;
					Vector3 camUp = Vector3.Cross( dir, camRight ).Normal;

					ExtractOctCellToAtlas(
						blackFrame,
						whiteFrame,
						colorAtlas,
						opacityAtlas,
						normalAtlas,
						gx,
						gy,
						cellSize,
						options.DilationPasses,
						options.AlbedoBrightness,
						dir,
						camRight,
						camUp );
				}
			}
		}
		finally
		{
			scene.Destroy();
		}

		string texDir = Path.Combine( AssetsRoot, TexturesSubDir );
		string matDir = Path.Combine( AssetsRoot, MaterialsSubDir );
		string mdlDir = Path.Combine( AssetsRoot, ModelsSubDir );
		Directory.CreateDirectory( texDir );
		Directory.CreateDirectory( matDir );
		Directory.CreateDirectory( mdlDir );

		string colorRel = $"{TexturesSubDir}/t_{stem}_oct_color.png";
		string opacityRel = $"{TexturesSubDir}/t_{stem}_oct_opacity.png";
		string normalRel = $"{TexturesSubDir}/t_{stem}_oct_normal.png";
		string matRel = $"{MaterialsSubDir}/mi_{stem}_impostor.vmat";
		string objRel = $"{ModelsSubDir}/{stem}_impostor.obj";
		string vmdlRel = $"{ModelsSubDir}/{stem}_impostor.vmdl";

		File.WriteAllBytes( Path.Combine( AssetsRoot, colorRel ), colorAtlas.ToPng() );
		File.WriteAllBytes( Path.Combine( AssetsRoot, opacityRel ), opacityAtlas.ToPng() );
		File.WriteAllBytes( Path.Combine( AssetsRoot, normalRel ), normalAtlas.ToPng() );

		string vmatContent = BuildMaterialContent( colorRel, opacityRel, normalRel, gridSize, center, radius );
		File.WriteAllText( Path.Combine( AssetsRoot, matRel ), vmatContent, Encoding.UTF8 );

		string objContent = BuildQuadObjContent( stem, center, radius );
		File.WriteAllText( Path.Combine( AssetsRoot, objRel ), objContent, Encoding.UTF8 );

		string vmdlContent = BuildVmdlContent( objRel, matRel );
		File.WriteAllText( Path.Combine( AssetsRoot, vmdlRel ), vmdlContent, Encoding.UTF8 );

		RegisterAndCompile( colorRel );
		RegisterAndCompile( opacityRel );
		RegisterAndCompile( normalRel );
		RegisterAndCompile( matRel, compile: true );
		RegisterAndCompile( objRel );
		RegisterAndCompile( vmdlRel, compile: true );

		return new TreeImpostorResult(
			sourceModelPath,
			vmdlRel,
			matRel,
			colorRel,
			opacityRel,
			normalRel,
			2,
			$"Grid={gridSize}x{gridSize}, Atlas={finalAtlasRes}, Center={center}, Radius={radius:0.0}, SelfShadowAO+SobelNormals" );
	}

	private static void AddCaptureLight( Angles angles, Color color, bool shadows )
	{
		var go = new GameObject( true, "CaptureLight" );
		go.WorldRotation = Rotation.From( angles );
		var light = go.Components.Create<DirectionalLight>();
		light.LightColor = color;
		light.Shadows = shadows;
	}

	private static void ExtractOctCellToAtlas(
		Bitmap blackFrame,
		Bitmap whiteFrame,
		Bitmap colorAtlas,
		Bitmap opacityAtlas,
		Bitmap normalAtlas,
		int gx,
		int gy,
		int cellSize,
		int dilationPasses,
		float brightness,
		Vector3 viewDir,
		Vector3 camRight,
		Vector3 camUp )
	{
		var bPixels = blackFrame.GetPixels32();
		var wPixels = whiteFrame.GetPixels32();

		var rgb = new float[cellSize * cellSize * 3];
		var alpha = new byte[cellSize * cellSize];

		for ( int y = 0; y < cellSize; y++ )
		{
			for ( int x = 0; x < cellSize; x++ )
			{
				int idx = y * cellSize + x;
				var bp = bPixels[idx];
				var wp = wPixels[idx];

				float dr = (wp.r - bp.r) / 255f;
				float dg = (wp.g - bp.g) / 255f;
				float db = (wp.b - bp.b) / 255f;
				float bgLeak = MathF.Max( dr, MathF.Max( dg, db ) );
				float a = Math.Clamp( 1f - bgLeak, 0f, 1f );
				if ( bp.a < 250 )
					a = MathF.Min( a, bp.a / 255f );

				bool solidSeed = a > 0.70f;
				alpha[idx] = (byte)Math.Clamp( MathF.Round( a * 255f ), 0, 255 );

				if ( solidSeed )
				{
					float invA = 1f / MathF.Max( a, 0.85f );
					rgb[idx * 3 + 0] = Math.Clamp( (bp.r / 255f) * invA * brightness, 0f, 1f );
					rgb[idx * 3 + 1] = Math.Clamp( (bp.g / 255f) * invA * brightness, 0f, 1f );
					rgb[idx * 3 + 2] = Math.Clamp( (bp.b / 255f) * invA * brightness, 0f, 1f );
				}
			}
		}

		// Dilate RGB into transparent pixels
		var mask = new bool[cellSize * cellSize];
		for ( int i = 0; i < mask.Length; i++ )
			mask[i] = alpha[i] > 178;

		var nextMask = new bool[mask.Length];
		var nextRgb = new float[rgb.Length];

		for ( int pass = 0; pass < dilationPasses; pass++ )
		{
			Array.Copy( mask, nextMask, mask.Length );
			Array.Copy( rgb, nextRgb, rgb.Length );
			bool any = false;

			for ( int y = 0; y < cellSize; y++ )
			{
				for ( int x = 0; x < cellSize; x++ )
				{
					int idx = y * cellSize + x;
					if ( mask[idx] ) continue;

					float sr = 0, sg = 0, sb = 0;
					int count = 0;

					for ( int oy = -1; oy <= 1; oy++ )
					{
						int ny = y + oy;
						if ( ny < 0 || ny >= cellSize ) continue;
						for ( int ox = -1; ox <= 1; ox++ )
						{
							if ( ox == 0 && oy == 0 ) continue;
							int nx = x + ox;
							if ( nx < 0 || nx >= cellSize ) continue;
							int nidx = ny * cellSize + nx;
							if ( !mask[nidx] ) continue;
							sr += rgb[nidx * 3 + 0];
							sg += rgb[nidx * 3 + 1];
							sb += rgb[nidx * 3 + 2];
							count++;
						}
					}

					if ( count > 0 )
					{
						nextRgb[idx * 3 + 0] = sr / count;
						nextRgb[idx * 3 + 1] = sg / count;
						nextRgb[idx * 3 + 2] = sb / count;
						nextMask[idx] = true;
						any = true;
					}
				}
			}

			Array.Copy( nextMask, mask, mask.Length );
			Array.Copy( nextRgb, rgb, rgb.Length );
			if ( !any ) break;
		}

		// Compute luminance map for Sobel leaf-cluster normal detail
		var luma = new float[cellSize * cellSize];
		for ( int i = 0; i < luma.Length; i++ )
			luma[i] = 0.299f * rgb[i * 3 + 0] + 0.587f * rgb[i * 3 + 1] + 0.114f * rgb[i * 3 + 2];

		int dstX0 = gx * cellSize;
		int dstY0 = gy * cellSize;
		for ( int y = 0; y < cellSize; y++ )
		{
			int ym1 = Math.Max( y - 1, 0 );
			int yp1 = Math.Min( y + 1, cellSize - 1 );
			float ny = 1f - ((y + 0.5f) / cellSize) * 2f;

			for ( int x = 0; x < cellSize; x++ )
			{
				int xm1 = Math.Max( x - 1, 0 );
				int xp1 = Math.Min( x + 1, cellSize - 1 );
				float nx = ((x + 0.5f) / cellSize) * 2f - 1f;

				int idx = y * cellSize + x;
				colorAtlas.SetPixel( dstX0 + x, dstY0 + y, new Color32(
					(byte)Math.Clamp( MathF.Round( rgb[idx * 3 + 0] * 255f ), 0, 255 ),
					(byte)Math.Clamp( MathF.Round( rgb[idx * 3 + 1] * 255f ), 0, 255 ),
					(byte)Math.Clamp( MathF.Round( rgb[idx * 3 + 2] * 255f ), 0, 255 ),
					255 ) );

				byte a = alpha[idx];
				opacityAtlas.SetPixel( dstX0 + x, dstY0 + y, new Color32( a, a, a, 255 ) );

				float gxL = (luma[ym1 * cellSize + xp1] + 2f * luma[y * cellSize + xp1] + luma[yp1 * cellSize + xp1])
						  - (luma[ym1 * cellSize + xm1] + 2f * luma[y * cellSize + xm1] + luma[yp1 * cellSize + xm1]);
				float gyL = (luma[yp1 * cellSize + xm1] + 2f * luma[yp1 * cellSize + x] + luma[yp1 * cellSize + xp1])
						  - (luma[ym1 * cellSize + xm1] + 2f * luma[ym1 * cellSize + x] + luma[ym1 * cellSize + xp1]);

				Vector3 sn = (camRight * (nx * 0.55f - gxL * 1.8f)
							+ camUp * (ny * 0.40f + gyL * 1.8f)
							+ viewDir * 0.75f
							+ Vector3.Up * 0.25f).Normal;

				normalAtlas.SetPixel( dstX0 + x, dstY0 + y, new Color32(
					(byte)Math.Clamp( MathF.Round( (sn.x * 0.5f + 0.5f) * 255f ), 0, 255 ),
					(byte)Math.Clamp( MathF.Round( (sn.y * 0.5f + 0.5f) * 255f ), 0, 255 ),
					(byte)Math.Clamp( MathF.Round( (sn.z * 0.5f + 0.5f) * 255f ), 0, 255 ),
					255 ) );
			}
		}
	}

	private static string BuildQuadObjContent( string stem, Vector3 center, float radius )
	{
		var sb = new StringBuilder();
		var inv = CultureInfo.InvariantCulture;
		sb.AppendLine( $"# Auto-generated octahedral impostor quad for {stem}" );
		sb.AppendLine( $"o {stem}_impostor" );
		sb.AppendLine( $"usemtl mi_{stem}_impostor" );

		// Single quad in XZ plane centered at BoundsCenter so TangentU=(1,0,0) and Normal=(0,-1,0)
		Vector3 p00 = new Vector3( center.x - radius, center.y, center.z - radius );
		Vector3 p10 = new Vector3( center.x + radius, center.y, center.z - radius );
		Vector3 p11 = new Vector3( center.x + radius, center.y, center.z + radius );
		Vector3 p01 = new Vector3( center.x - radius, center.y, center.z + radius );

		// ModelDoc .obj import maps (obj.x, obj.y, obj.z) -> s&box (obj.z, obj.x, obj.y), so write (y, z, x)
		foreach ( var p in new[] { p00, p10, p11, p01 } )
			sb.AppendLine( string.Format( inv, "v {0:0.####} {1:0.####} {2:0.####}", p.y, p.z, p.x ) );

		sb.AppendLine( "vt 0 0" );
		sb.AppendLine( "vt 1 0" );
		sb.AppendLine( "vt 1 1" );
		sb.AppendLine( "vt 0 1" );

		// Normal = (0, -1, 0) in s&box -> (-1, 0, 0) in OBJ
		sb.AppendLine( "vn -1 0 0" );

		sb.AppendLine( "f 1/1/1 2/2/1 3/3/1" );
		sb.AppendLine( "f 1/1/1 3/3/1 4/4/1" );
		return sb.ToString();
	}

	private static string BuildMaterialContent( string colorRel, string opacityRel, string normalRel, int gridSize, Vector3 center, float radius )
	{
		var inv = CultureInfo.InvariantCulture;
		return $@"Layer0
{{
	shader ""shaders/tree_impostor.shader""
	TextureColor ""{colorRel}""
	TextureTranslucency ""{opacityRel}""
	TextureObjectNormal ""{normalRel}""
	g_flGridSize ""{gridSize.ToString( inv )}""
	g_vBoundsCenter ""[{center.x.ToString( "0.###", inv )} {center.y.ToString( "0.###", inv )} {center.z.ToString( "0.###", inv )}]""
	g_flRadius ""{radius.ToString( "0.###", inv )}""
	g_flAlphaTestReference ""0.45""
	g_flMinRoughness ""0.72""
}}
";
	}

	private static string BuildVmdlContent( string objRel, string matRel )
	{
		string matName = Path.GetFileNameWithoutExtension( matRel );
		return $@"<!-- kv3 encoding:text:version{{e21c7f3c-8a33-41c5-9977-a76d3a32aa0d}} format:modeldoc29:version{{3cec427c-1b0e-4d48-a90a-0436f33a6041}} -->
{{
	rootNode =
	{{
		_class = ""RootNode""
		children =
		[
			{{
				_class = ""RenderMeshList""
				children =
				[
					{{
						_class = ""RenderMeshFile""
						filename = ""{objRel}""
						import_scale = 1.0
					}},
				]
			}},
			{{
				_class = ""MaterialGroupList""
				children =
				[
					{{
						_class = ""DefaultMaterialGroup""
						remaps =
						[
							{{
								from = ""{matName}.vmat""
								to = ""{matRel}""
							}},
						]
						use_global_default = false
					}},
				]
			}},
		]
		model_archetype = ""static_prop_model""
		primary_associated_entity = """"
		anim_graph_name = """"
	}}
}}
";
	}

	private static string NormalizeAssetPath( string path )
	{
		string p = path.Trim().Replace( '\\', '/' );
		if ( p.StartsWith( "Assets/", StringComparison.OrdinalIgnoreCase ) )
			p = p["Assets/".Length..];
		return p;
	}

	private static void RegisterAndCompile( string relAssetPath, bool compile = false )
	{
		string fullPath = Path.Combine( AssetsRoot, relAssetPath.Replace( '/', Path.DirectorySeparatorChar ) );
		var asset = AssetSystem.RegisterFile( fullPath );
		if ( compile && asset is not null )
			asset.Compile( true );
	}

	[McpTool( "generate_tree_impostors" )]
	public static object GenerateTreeImpostorsTool(
		[Description( "Chemins .vmdl séparés par des virgules. Vide = tous les modèles de InstancedTreeForest dans la scène active." )] string models = "",
		[Description( "Résolution de l'atlas (512, 1024, 2048)." )] int atlasResolution = 1024,
		[Description( "Taille de la grille octaédrique (ex. 8 pour 8x8 = 64 vues)." )] int gridSize = 8,
		[Description( "Auto-lier les impostors générés à InstancedTreeForest dans la scène active." )] bool autoLink = true )
	{
		var paths = new List<string>();
		if ( string.IsNullOrWhiteSpace( models ) )
		{
			var scene = SceneEditorSession.Active?.Scene;
			if ( scene is null )
				throw new InvalidOperationException( "Aucune scène active." );

			foreach ( var forest in scene.GetAllComponents<InstancedTreeForest>() )
			{
				if ( forest.Groups is null ) continue;
				foreach ( var g in forest.Groups )
				{
					if ( !string.IsNullOrEmpty( g?.Model?.ResourcePath ) )
						paths.Add( g.Model.ResourcePath );
				}
			}
		}
		else
		{
			paths.AddRange( models.Split( ',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries ) );
		}

		if ( paths.Count == 0 )
			throw new InvalidOperationException( "Aucun modèle trouvé à convertir en impostor." );

		var opts = new TreeImpostorOptions { AtlasResolution = atlasResolution, GridSize = gridSize };
		var results = GenerateForModels( paths, opts );

		int linked = 0;
		if ( autoLink && SceneEditorSession.Active?.Scene is { } activeScene )
		{
			foreach ( var forest in activeScene.GetAllComponents<InstancedTreeForest>() )
			{
				forest.AutoLinkImpostorModels();
				linked++;
			}
		}

		return new { Generated = results.Count, LinkedForests = linked, Results = results };
	}

	[McpTool.ReadOnly( "debug_tree_forest" )]
	public static object DebugTreeForestTool()
	{
		var scene = SceneEditorSession.Active?.Scene;
		if ( scene is null )
			return new { Error = "No active scene" };

		var cam = scene.Camera;
		var forest = scene.GetAllComponents<InstancedTreeForest>().FirstOrDefault();
		var batches = scene.SceneWorld?.SceneObjects?.OfType<SceneModelInstances>().ToList() ?? new();

		int treeDetailTotal = 0, treeDetailEnabled = 0, treeDetailInstances = 0;
		int treeImpostorTotal = 0, treeImpostorEnabled = 0, treeImpostorInstances = 0;
		foreach ( var b in batches )
		{
			var p = b.Model?.ResourcePath ?? "";
			if ( p.Contains( "sm_tree_tropic", StringComparison.OrdinalIgnoreCase ) )
			{
				if ( p.Contains( "_impostor", StringComparison.OrdinalIgnoreCase ) )
				{
					treeImpostorTotal++;
					if ( b.RenderingEnabled )
					{
						treeImpostorEnabled++;
						treeImpostorInstances += b.Count;
					}
				}
				else
				{
					treeDetailTotal++;
					if ( b.RenderingEnabled )
					{
						treeDetailEnabled++;
						treeDetailInstances += b.Count;
					}
				}
			}
		}

		return new
		{
			CameraValid = cam.IsValid(),
			CameraName = cam.IsValid() ? cam.GameObject?.Name : null,
			CameraPos = cam.IsValid() ? cam.WorldPosition.ToString() : null,
			ForestEnabled = forest?.Enabled,
			EnableImpostors = forest?.EnableImpostors,
			TreeDetailBatches = treeDetailTotal,
			TreeDetailEnabled = treeDetailEnabled,
			TreeDetailInstances = treeDetailInstances,
			TreeImpostorBatches = treeImpostorTotal,
			TreeImpostorEnabled = treeImpostorEnabled,
			TreeImpostorInstances = treeImpostorInstances
		};
	}
}
