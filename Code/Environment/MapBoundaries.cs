using System;
using System.Linq;

namespace Shura;

/// <summary>Builds invisible perimeter colliders around the active terrain and rescues players who escape bounds.</summary>
[Title( "Map Boundaries" )]
[Category( "Environment" )]
public sealed class MapBoundaries : Component
{
	public const string BoundaryTag = "map-boundary";

	private const float EdgeInset = 96f;
	private const float WallThickness = 256f;
	private const float BottomMargin = 2000f;
	private const float TopMargin = 4000f;
	private const float VoidThresholdOffset = 200f;

	private bool _built;
	private float _minX;
	private float _maxX;
	private float _minY;
	private float _maxY;
	private float _minZ;
	private float _maxZ;

	protected override void OnUpdate()
	{
		if ( Scene.IsEditor || _built )
			return;

		var terrain = Scene.GetAllComponents<Terrain>().FirstOrDefault();
		if ( !terrain.IsValid() )
			return;

		var pos = terrain.WorldPosition;
		var size = terrain.TerrainSize;
		var height = terrain.TerrainHeight;
		if ( size <= 0f )
			return;

		_minX = pos.x;
		_maxX = pos.x + size;
		_minY = pos.y;
		_maxY = pos.y + size;
		_minZ = pos.z;
		_maxZ = pos.z + height;

		BuildWalls();
		_built = true;
	}

	protected override void OnFixedUpdate()
	{
		if ( Scene.IsEditor || !_built )
			return;

		foreach ( var controller in Scene.GetAllComponents<PlayerController>() )
		{
			if ( !controller.IsValid() )
				continue;

			var pos = controller.WorldPosition;
			var inBounds = pos.z >= _minZ - VoidThresholdOffset &&
				pos.x >= _minX + EdgeInset && pos.x <= _maxX - EdgeInset &&
				pos.y >= _minY + EdgeInset && pos.y <= _maxY - EdgeInset;

			if ( controller.Components.Get<PracticeTrainingBot>() is { } bot && bot.IsValid() )
			{
				if ( Networking.IsHost && !inBounds )
					bot.ReturnHome();
				continue;
			}

			if ( controller.IsProxy || inBounds )
				continue;

			var safeX = Math.Clamp( pos.x, _minX + EdgeInset + 64f, _maxX - EdgeInset - 64f );
			var safeY = Math.Clamp( pos.y, _minY + EdgeInset + 64f, _maxY - EdgeInset - 64f );
			var groundZ = FindGroundZ( safeX, safeY );

			controller.WorldPosition = new Vector3( safeX, safeY, groundZ + 8f );
			controller.Transform.ClearInterpolation();
			controller.WishVelocity = Vector3.Zero;
			if ( controller.Body.IsValid() )
				controller.Body.Velocity = Vector3.Zero;
		}
	}

	private void BuildWalls()
	{
		var container = new GameObject( true, "Map Boundaries" );
		container.SetParent( GameObject, false );
		container.NetworkMode = NetworkMode.Never;
		container.Tags.Add( BoundaryTag );

		var zMin = _minZ - BottomMargin;
		var zMax = _maxZ + TopMargin;
		var totalHeight = zMax - zMin;
		var centerZ = 0.5f * (zMin + zMax);
		var centerX = 0.5f * (_minX + _maxX);
		var centerY = 0.5f * (_minY + _maxY);
		var spanX = (_maxX - _minX) + 2f * WallThickness;
		var spanY = (_maxY - _minY) + 2f * WallThickness;

		AddWall( container, new Vector3( (_minX + EdgeInset) - WallThickness * 0.5f, centerY, centerZ ),
			new Vector3( WallThickness, spanY, totalHeight ) );
		AddWall( container, new Vector3( (_maxX - EdgeInset) + WallThickness * 0.5f, centerY, centerZ ),
			new Vector3( WallThickness, spanY, totalHeight ) );
		AddWall( container, new Vector3( centerX, (_minY + EdgeInset) - WallThickness * 0.5f, centerZ ),
			new Vector3( spanX, WallThickness, totalHeight ) );
		AddWall( container, new Vector3( centerX, (_maxY - EdgeInset) + WallThickness * 0.5f, centerZ ),
			new Vector3( spanX, WallThickness, totalHeight ) );
	}

	private static void AddWall( GameObject container, Vector3 center, Vector3 scale )
	{
		var wall = container.Components.Create<BoxCollider>();
		wall.Center = center;
		wall.Scale = scale;
		wall.Static = true;
		wall.IsTrigger = false;
		wall.Friction = 0f;
		wall.Elasticity = 0f;
	}

	private float FindGroundZ( float x, float y )
	{
		var trace = Scene.Trace.Ray( new Vector3( x, y, _maxZ + 200f ), new Vector3( x, y, _minZ - 200f ) )
			.WithoutTags( BoundaryTag );
		foreach ( var player in Scene.GetAllComponents<PlayerController>() )
			trace = trace.IgnoreGameObjectHierarchy( player.GameObject );

		var result = trace.Run();
		return result.Hit ? result.EndPosition.z : _minZ + 200f;
	}
}
