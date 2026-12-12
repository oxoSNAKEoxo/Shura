using System;
using Sandbox.UI;

namespace Shura;

internal readonly record struct VfxReviewView( Vector3 Focus, Vector3 CameraOffset )
{
	internal static readonly VfxReviewView Actor = new( Vector3.Up * 42f, new Vector3( 96f, -146f, 35f ) );
	internal static readonly VfxReviewView Ground = new( Vector3.Up * 3f, new Vector3( -42f, -47f, 76f ) );
	internal static readonly VfxReviewView Contact = new( Vector3.Up * 35f, new Vector3( -100f, -145f, 58f ) );
	internal static readonly VfxReviewView Impact = new( Vector3.Up * 35f, new Vector3( -270f, -224f, 126f ) );
	internal static readonly VfxReviewView Line = new( Vector3.Up * 47f, new Vector3( -48f, -268f, 96f ) );
	internal static readonly VfxReviewView Wall = new( Vector3.Up * 43f, new Vector3( -218f, -102f, 70f ) );
}

internal sealed record VfxReviewStage( string Name, float Duration, VfxReviewView View, Func<VfxReviewPreview, Action<float>> Setup )
{
	internal Func<VfxReviewPreview, float> ReadDuration { get; init; }
	internal SpellVfxPhase LayerPhase { get; init; } = SpellVfxPhase.Main;
}
internal sealed record VfxReviewSpell( TechniqueId Id, string Name, VfxReviewStage[] Stages, PrefabFile Variant = null );

internal sealed class VfxReviewPreview : IDisposable
{
	private const float FrameSeconds = 1f / VfxReviewEffect.PreviewFramesPerSecond;
	private readonly HashSet<GameObject> _backdrop;
	private readonly CameraComponent _camera;
	private VfxReviewStage _stage;
	private Action<float> _animate;
	private ScenePanel _viewport;

	internal Scene Scene { get; }
	internal CameraComponent Camera => _camera;
	internal float TargetDistance { get; set; } = 106f;
	internal float ObstacleDistance { get; set; }
	internal Vector3 Floor { get; }
	internal int Frame { get; private set; }
	internal int EndFrame { get; private set; }

	internal VfxReviewPreview( Scene source, CameraComponent reviewCamera, Vector3 anchor )
	{
		Scene = new Scene();
		using var scope = Scene.Push();
		var environment = source.Children.FirstOrDefault( obj =>
			obj.PrefabInstanceSource == "prefabs/visual-study-environment.prefab" );
		if ( environment.IsValid() )
			environment.Clone( environment.WorldTransform, Scene, true );
		else
			GameObject.Clone( PrefabFile.Load( "prefabs/visual-study-environment.prefab" ), Transform.Zero, Scene, true );

		_camera = Scene.CreateObject().Components.Create<CameraComponent>();
		_camera.BackgroundColor = reviewCamera?.BackgroundColor ?? Color.Gray;
		_camera.EnablePostProcessing = reviewCamera?.EnablePostProcessing ?? true;
		_camera.FieldOfView = 53f;
		if ( reviewCamera.IsValid() )
			_camera.FovAxis = reviewCamera.FovAxis;
		_camera.IsMainCamera = true;
		_camera.ZNear = reviewCamera?.ZNear ?? 1f;
		_camera.ZFar = reviewCamera?.ZFar ?? 10000f;
		Tick( FrameSeconds );
		var floor = Scene.Trace.Ray( anchor + Vector3.Up * 20f, anchor - Vector3.Up * 380f ).Run();
		Floor = floor.Hit ? floor.HitPosition : anchor - Vector3.Up * 100f;
		_backdrop = Scene.Children.ToHashSet();
	}

	internal void SetViewport( ScenePanel viewport )
	{
		if ( _viewport == viewport )
			return;
		_viewport = viewport;
		_viewport.RenderScene = Scene;
		_viewport.RenderOnce = true;
		_viewport.RenderNextFrame();
	}

	internal void Select( VfxReviewStage stage ) => Select( stage, null );

	internal void Select( VfxReviewStage stage, SpellVfxSelection layer )
	{
		_stage = stage;
		SpellVfx.Isolate( Scene, layer );
		Reset();
		Seek( 2 );
	}

	internal void Reset()
	{
		using var scope = Scene.Push();
		foreach ( var obj in Scene.Children.Where( obj => !_backdrop.Contains( obj ) ).ToArray() )
			obj.Destroy();
		VfxReviewEffect.SeedPreview( Scene );
		Track( Vector3.Zero );
		Frame = 0;
		EndFrame = (int)MathF.Ceiling( (_stage.ReadDuration?.Invoke( this ) ?? _stage.Duration) / FrameSeconds );
		_animate = _stage.Setup( this );
		Tick( 0 );
		_viewport?.RenderNextFrame();
	}

	internal void Seek( int target )
	{
		if ( target < Frame )
			Reset();
		target = Math.Clamp( target, 0, EndFrame );
		using var scope = Scene.Push();
		while ( Frame < target )
		{
			Frame++;
			_animate?.Invoke( Frame * FrameSeconds );
			Tick( FrameSeconds );
		}
		_viewport?.RenderNextFrame();
	}

	internal void Advance( int frames )
	{
		var target = Frame + frames;
		if ( target > EndFrame )
		{
			target %= EndFrame + 1;
			Reset();
		}
		Seek( target );
	}

	internal PlayerController Actor( Vector3 offset = default )
	{
		var root = GameObject.Clone( PrefabFile.Load( "prefabs/practice-player.prefab" ),
			new Transform( Floor + offset + Vector3.Up * 2f ), null, false );
		root.NetworkMode = NetworkMode.Never;
		var actor = root.Components.Get<PlayerController>( FindMode.EverythingInSelf );
		actor.UseInputControls = false;
		actor.UseCameraControls = false;
		root.Enabled = true;
		return actor;
	}

	internal void Track( Vector3 offset )
	{
		_camera.WorldPosition = Floor + _stage.View.Focus + _stage.View.CameraOffset + offset;
		_camera.WorldRotation = Rotation.LookAt( -_stage.View.CameraOffset );
	}

	private void Tick( float seconds )
	{
		// The panel also ticks its scene. Only the review timeline should advance it.
		Scene.TimeScale = 1f;
		try
		{
			Scene.GameTick( seconds );
		}
		finally
		{
			Scene.TimeScale = 0f;
		}
	}

	public void Dispose()
	{
		SpellVfx.Isolate( Scene, null );
		if ( _viewport is not null )
			_viewport.RenderScene = null;
		Scene.Destroy();
	}
}
