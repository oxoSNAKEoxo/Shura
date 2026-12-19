// Run from sbox-cli with run_csharp after loading capture-arena.
// Each series rotates in place. The white background and unlit dark leaves
// isolate binary silhouette coverage. Reject empty and cropped series.
var scene = new Scene();
var report = new List<object>();
try
{
	using var scope = scene.Push();
	var camera = new GameObject( true, "Foliage rotation" ).Components.Create<CameraComponent>();
	camera.DisableAntiAliasing = true;
	camera.EnablePostProcessing = false;
	camera.FovAxis = CameraComponent.Axis.Horizontal;
	camera.ZNear = 1;
	camera.ZFar = 10000;
	camera.BackgroundColor = Color.White;
	const int width = 288, height = 200, steps = 8;
	const float focal = 960f;
	camera.FieldOfView = 2 * MathF.Atan( width / (2 * focal) ) * 180 / MathF.PI;
	using var image = new Bitmap( width, height );
	var masks = Enumerable.Range( 0, 2 * steps ).Select( _ => new bool[width * height] ).ToArray();
	foreach ( var path in new[] { "grass/sm_grass_01", "grass/sm_grass_03", "plants/sm_fern_02", "plants/sm_monstera_01", "bush/sm_busha_02" } )
	{
		var model = Model.Load( $"models/vegetation/{path}.vmdl" );
		if ( model.IsError || model.Materials.Any( m => m.IsError ) ) throw new Exception( path );
		var instances = new SceneModelInstances( scene.SceneWorld, model );
		instances.SetInstances( new[] { new Transform( Vector3.Zero ) } );
		var material = model.Materials.First();
		const string parameter = "g_flMaskFootprint";
		float original = material.GetVector4( parameter ).x;
		if ( original <= 1 ) throw new Exception( $"Filter disabled on {path}" );
		try
		{
			foreach ( float azimuth in new[] { 22f, 78f, 143f } )
			foreach ( int distance in new[] { 800, 1250 } )
			foreach ( float scale in new[] { 1f, original } )
			{
				if ( !material.Set( parameter, scale ) ) throw new Exception( parameter );
				var direction = new Angles( 15, azimuth, 0 ).ToRotation();
				camera.WorldPosition = model.Bounds.Center - direction.Forward * distance;
				int changed = 0, shifted = 0;
				var areas = new List<int>();
				for ( int i = 0; i < masks.Length; i++ )
				{
					cancellationToken.ThrowIfCancellationRequested();
					float yaw = MathF.Atan( i / (steps * focal) ) * 180 / MathF.PI;
					camera.WorldRotation = direction * new Angles( 0, yaw, 0 ).ToRotation();
					camera.RenderToBitmap( image, false );
					var pixels = image.GetPixels32();
					int area = 0;
					for ( int j = 0; j < pixels.Length; j++ )
					{
						bool covered = masks[i][j] = pixels[j].r < 250;
						if ( covered )
						{
							if ( j < width || j >= pixels.Length - width || j % width == 0 || j % width == width - 1 )
								throw new Exception( $"Clipped silhouette at {path}, {distance}" );
							area++;
						}
						if ( i > 0 && covered != masks[i - 1][j] ) changed++;
						// Local yaw moves a point at the centre one pixel to the right in eight steps.
						if ( i >= steps && j % width != 0 && covered != masks[i - steps][j - 1] ) shifted++;
					}
					if ( area == 0 ) throw new Exception( $"Empty capture at {path}, {distance}" );
					areas.Add( area );
				}
				double mean = areas.Average();
				report.Add( new { path, azimuth, scale, distance, mean = Math.Round( mean, 2 ), spread = areas.Max() - areas.Min(),
					delta = Math.Round( changed * 100.0 / (masks.Length - 1) / mean, 3 ),
					residual = Math.Round( shifted * 100.0 / steps / mean, 3 ) } );
			}
		}
		finally
		{
			material.Set( parameter, original );
			instances.Delete();
		}
	}
}
finally
{
	scene.Destroy();
}
return report;
