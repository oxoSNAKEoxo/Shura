// Run with sbox-cli --call run_csharp and the absolute path to this script.
// Run after the arena has loaded. Cold GPU uploads can give empty captures.
// RenderToBitmap cannot verify generated LODs or the live view's LOD cross-fade.
// A black/white pair estimates covered area independently of the plant's colour.
var scene = new Scene();
var report = new List<object>();
try
{
	using var scope = scene.Push();
	var camera = new GameObject( true, "Coverage camera" ).Components.Create<CameraComponent>();
	camera.DisableAntiAliasing = true;
	camera.EnablePostProcessing = false;
	camera.FovAxis = CameraComponent.Axis.Horizontal;
	camera.ZNear = 1;
	camera.ZFar = 10000;
	const int width = 384, height = 224;
	const float focal = 960f;
	camera.FieldOfView = 2 * MathF.Atan( width / (2 * focal) ) * 180 / MathF.PI;
	var direction = new Angles( 15, 22, 0 ).ToRotation();
	camera.WorldRotation = direction;
	using var black = new Bitmap( width, height );
	using var white = new Bitmap( width, height );
	var linear = Enumerable.Range( 0, 256 ).Select( v =>
		v <= 10 ? v / 3294.6 : Math.Pow( (v / 255.0 + 0.055) / 1.055, 2.4 ) ).ToArray();
	var previous = new double[width * height];
	foreach ( var path in new[] { "grass/sm_grass_01", "grass/sm_grass_03", "plants/sm_fern_02",
		"plants/sm_monstera_01", "plants/sm_rafflesia", "bush/sm_busha_02",
		"plants/sm_plant01", "plants/sm_plant02" } )
	{
		var model = Model.Load( $"models/vegetation/{path}.vmdl" );
		if ( model.IsError ) throw new Exception( path );
		var instances = new SceneModelInstances( scene.SceneWorld, model );
		instances.SetInstances( new[] { new Transform( Vector3.Zero ) } );
		var grass = path.StartsWith( "grass/" );
		int outside = grass ? 2700 : 4400;
		// In this projection the explicit switches at 28, 38 and 48 are near
		// 538, 730 and 922 units respectively. Include both sides of each.
		int[] switches = path switch
		{
			"grass/sm_grass_01" => new[] { 536, 539 },
			"grass/sm_grass_03" => new[] { 920, 924 },
			"plants/sm_plant01" or "plants/sm_plant02" => new[] { 728, 731 },
			_ => Array.Empty<int>()
		};
		foreach ( int distance in switches.Concat( new[] { 800, grass ? 2000 : 3200, outside } ) )
		{
			var areas = new List<double>();
			double change = 0;
			for ( int i = 0; i <= 8; ++i )
			{
				cancellationToken.ThrowIfCancellationRequested();
				camera.WorldPosition = model.Bounds.Center - direction.Forward * distance
					+ direction.Right * (distance / focal * i / 8f);
				camera.BackgroundColor = Color.Black;
				camera.RenderToBitmap( black, false );
				camera.BackgroundColor = Color.White;
				camera.RenderToBitmap( white, false );
				var b = black.GetPixels32();
				var w = white.GetPixels32();
				double area = 0;
				for ( int j = 0; j < previous.Length; ++j )
				{
					double coverage = Math.Clamp( 1 - linear[w[j].r] + linear[b[j].r], 0, 1 );
					area += coverage;
					double delta = coverage - previous[j];
					if ( i > 0 ) change += delta * delta;
					previous[j] = coverage;
				}
				areas.Add( area );
			}
			double mean = areas.Average();
			if ( distance == 800 && areas.Min() < 1 )
				throw new Exception( $"Empty near capture for {path}. Check GPU residency and repeat." );
			report.Add( new { path, distance, pixels = Math.Round( mean, 2 ),
				rangePixels = Math.Round( areas.Max() - areas.Min(), 2 ),
				squaredChangePerPixel = Math.Round( change / (8 * Math.Max( mean, 1 )), 5 ) } );
		}
		instances.Delete();
	}
}
finally
{
	scene.Destroy();
}
return report;
