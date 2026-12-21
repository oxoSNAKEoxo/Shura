using Sandbox;
using Sandbox.Rendering;
using System;

public sealed class NativeTaaComponent : Component
{
	public enum TaaDebugView
	{
		Final = 0,
		Velocity = 1,
		HistoryDelta = 2,
		Depth = 3,
		RawJitterAmplified = 4,
		HistoryRejection = 5
	}

	[Property, Group( "Shaders" )]
	public string ResolveShaderPath { get; set; } = "shaders/taa_resolve.shader";

	[Property, Group( "Shaders" )]
	public string CopyHistoryShaderPath { get; set; } = "shaders/taa_copy_history.shader";

	[Property, Group( "TAA Quality" ), Range( 0.02f, 0.25f )]
	public float BlendAlpha { get; set; } = 0.08f;

	[Property, Group( "TAA Quality" ), Range( 0.0f, 0.30f )]
	[Description( "Current-frame weight targeted at high speed. Zero disables velocity weighting." )]
	public float MovingBlendAlpha { get; set; } = 0.25f;

	[Property, Group( "TAA Quality" ), Range( 0.0f, 0.5f )]
	[Description( "Sharpening applied after the temporal history is saved. Zero disables it." )]
	public float CasStrength { get; set; } = 0.35f;

	[Property, Group( "TAA Quality" ), Range( 0.0f, 1.0f )]
	[Description( "Allows similar-depth neighbours to help reproject foreground silhouettes." )]
	public float ForegroundDilation { get; set; } = 1.0f;

	[Property, Group( "TAA Quality" )]
	public bool AccumulateSky { get; set; } = true;

	[Property, Group( "TAA Quality" ), Range( 0.75f, 1.50f )]
	public float VarianceGamma { get; set; } = 1.15f;

	[Property, Group( "TAA Quality" )]
	public bool CompressHdrClipping { get; set; } = true;

	[Property, Group( "TAA Quality" ), Range( 1.15f, 1.60f )]
	public float HdrVarianceGamma { get; set; } = 1.25f;

	[Property, Group( "TAA Quality" )]
	public bool UseProjectionJitter { get; set; } = true;

	[Property, Group( "Calibration" )]
	public bool UseR2Sequence { get; set; }

	[Property, Group( "TAA Quality" )]
	public float TeleportResetDistance { get; set; } = 150.0f;

	[Property, Group( "TAA Quality" ), Range( 1.0f, 180.0f )]
	public float CameraCutAngle { get; set; } = 45.0f;

	[Property, Group( "Calibration" )]
	public TaaDebugView DebugMode { get; set; }

	private static readonly ProfilingSampler TaaProfileSampler = new( "Native TAA Resolve" );
	private static readonly Vector2[] Halton16 = BuildHalton16();

	private CameraComponent _camera;
	private CommandList _cmd;
	private Material _resolveMaterial;
	private Material _casMaterial;
	private ComputeShader _copyHistoryCompute;
	private Matrix? _originalProjection;
	private bool _originalDisableAntiAliasing;

	private Texture _history;
	private Vector2Int _lastSize;
	private int _frameIndex;
	private Vector3 _lastCameraPos;
	private Rotation _lastCameraRotation;
	private Matrix _lastProjection;
	private Vector2 _previousJitterPx;
	private (TaaDebugView Mode, bool UseJitter, bool UseR2, float MovingBlend, float Dilation, bool Sky, bool CompressHdr, float Gamma) _lastSettings;
	private bool _resetHistory = true;

	protected override void OnEnabled()
	{
		_camera = Components.Get<CameraComponent>();
		if ( _camera is null ) return;

		_resolveMaterial = Material.FromShader( ResolveShaderPath );
		_copyHistoryCompute = new ComputeShader( CopyHistoryShaderPath );
		_originalProjection = _camera.CustomProjectionMatrix;
		_originalDisableAntiAliasing = _camera.DisableAntiAliasing;
		_camera.DisableAntiAliasing = true;

		_cmd = new CommandList( "NativeTAA" );
		_camera.AddCommandList( _cmd, Stage.BeforePostProcess );
		_resetHistory = true;
	}

	protected override void OnDisabled()
	{
		if ( _camera is not null && _cmd is not null )
		{
			_camera.RemoveCommandList( _cmd );
			_camera.CustomProjectionMatrix = _originalProjection;
			_camera.DisableAntiAliasing = _originalDisableAntiAliasing;
		}

		DisposeHistory();
		_cmd = null;
		_camera = null;
	}

	protected override void OnPreRender()
	{
		if ( _camera is null || _cmd is null || _resolveMaterial is null || _copyHistoryCompute is null ) return;

		Vector2 rectSize = _camera.ScreenRect.Size;
		if ( rectSize.x <= 0 || rectSize.y <= 0 ) rectSize = Screen.Size;

		var size = new Vector2Int( Math.Max( 1, (int)MathF.Round( rectSize.x ) ), Math.Max( 1, (int)MathF.Round( rectSize.y ) ) );
		EnsureHistoryTexture( size );

		var projection = _originalProjection ?? _camera.ProjectionMatrix;
		var cameraPos = _camera.WorldPosition;
		var cameraRotation = _camera.WorldRotation;
		float varianceGamma = CompressHdrClipping ? HdrVarianceGamma : VarianceGamma;
		bool rawJitterView = DebugMode == TaaDebugView.RawJitterAmplified;
		bool useJitter = UseProjectionJitter && !_camera.Orthographic;
		var settings = (DebugMode, useJitter, UseR2Sequence, MovingBlendAlpha, ForegroundDilation, AccumulateSky, CompressHdrClipping, varianceGamma);
		bool resetHistory = _resetHistory
			|| cameraPos.Distance( _lastCameraPos ) > TeleportResetDistance
			|| cameraRotation.Distance( _lastCameraRotation ) > CameraCutAngle
			|| !projection.Equals( _lastProjection )
			|| settings != _lastSettings;

		if ( resetHistory ) _frameIndex = 0;

		bool saveResolvedColor = DebugMode == TaaDebugView.Final;
		var jitter = UseR2Sequence ? ComputeR2( _frameIndex ) : Halton16[_frameIndex % Halton16.Length];
		var currentJitterPx = useJitter && !rawJitterView ? jitter : Vector2.Zero;
		var projectionJitterPx = rawJitterView ? jitter * 8.0f : currentJitterPx;
		// Record the difference between the two raster phases before advancing.
		var jitterDeltaPx = resetHistory ? Vector2.Zero : currentJitterPx - _previousJitterPx;
		_camera.CustomProjectionMatrix = rawJitterView || useJitter
			? BuildJitteredProjection( projection, size, projectionJitterPx )
			: _originalProjection;

		_cmd.Reset();
		using ( _cmd.ProfileScope( TaaProfileSampler ) )
		{
			_cmd.Attributes.GrabFrameTexture( "ColorBuffer" );
			_cmd.Attributes.Set( "HistoryTexture", _history );
			_cmd.Attributes.Set( "ViewportAndJitter", new Vector4( size.x, size.y, jitterDeltaPx.x, jitterDeltaPx.y ) );
			_cmd.Attributes.Set( "BlendAlpha", resetHistory || rawJitterView ? 1.0f : BlendAlpha );
			_cmd.Attributes.Set( "MovingBlendAlpha", MovingBlendAlpha );
			_cmd.Attributes.Set( "ForegroundDilation", ForegroundDilation );
			_cmd.Attributes.Set( "AccumulateSky", AccumulateSky ? 1.0f : 0.0f );
			_cmd.Attributes.Set( "VarianceGamma", varianceGamma );
			_cmd.Attributes.Set( "CompressHdrClipping", CompressHdrClipping ? 1.0f : 0.0f );
			_cmd.Attributes.Set( "DebugMode", (float)DebugMode );
			_cmd.Blit( _resolveMaterial );

			if ( saveResolvedColor )
				_cmd.Attributes.GrabFrameTexture( "TaaResolvedFrame" );

			// Diagnostics accumulate the original scene colour, independently of the overlay.
			if ( !rawJitterView )
			{
				_cmd.Attributes.Set( "HistoryOut", _history );
				_cmd.Attributes.Set( "ViewportSize", new Vector2( size.x, size.y ) );
				_cmd.Attributes.Set( "CopyResolvedColor", saveResolvedColor ? 1.0f : 0.0f );
				_cmd.DispatchCompute( _copyHistoryCompute, size.x, size.y, 1 );
			}

			if ( saveResolvedColor && CasStrength > 0.0f )
			{
				_casMaterial ??= Material.FromShader( "shaders/taa_cas.shader" );
				_cmd.Attributes.Set( "CasStrength", Math.Clamp( CasStrength, 0.0f, 0.5f ) );
				_cmd.Blit( _casMaterial );
			}
		}

		_lastCameraPos = cameraPos;
		_lastCameraRotation = cameraRotation;
		_lastProjection = projection;
		_previousJitterPx = currentJitterPx;
		_lastSettings = settings;
		_resetHistory = false;
		_frameIndex = (_frameIndex + 1) % (Halton16.Length * 4096);
	}

	public void ResetHistory() => _resetHistory = true;

	private static Matrix BuildJitteredProjection( Matrix projection, Vector2Int size, Vector2 jitterPx )
	{
		float jitterNdcX = 2.0f * jitterPx.x / size.x;
		float jitterNdcY = -2.0f * jitterPx.y / size.y;

		// CameraComponent sends this projection to Borealis as a column-vector
		// matrix. Add jitter * clip W to clip XY before perspective division.
		return new Matrix(
			projection.M11 + jitterNdcX * projection.M41, projection.M12 + jitterNdcX * projection.M42, projection.M13 + jitterNdcX * projection.M43, projection.M14 + jitterNdcX * projection.M44,
			projection.M21 + jitterNdcY * projection.M41, projection.M22 + jitterNdcY * projection.M42, projection.M23 + jitterNdcY * projection.M43, projection.M24 + jitterNdcY * projection.M44,
			projection.M31, projection.M32, projection.M33, projection.M34,
			projection.M41, projection.M42, projection.M43, projection.M44
		);
	}

	private void EnsureHistoryTexture( Vector2Int size )
	{
		if ( _history is not null && _lastSize == size ) return;

		DisposeHistory();
		_lastSize = size;

		_history = Texture.Create( size.x, size.y, ImageFormat.RGBA16161616F )
			.WithUAVBinding()
			.Finish();

		_resetHistory = true;
	}

	private void DisposeHistory()
	{
		_history?.Dispose();
		_history = null;
	}

	private static Vector2 ComputeR2( int n )
	{
		const float a1 = 0.7548776662466927f;
		const float a2 = 0.5698402909980532f;
		float x = (0.5f + a1 * (n + 1)) % 1.0f - 0.5f;
		float y = (0.5f + a2 * (n + 1)) % 1.0f - 0.5f;
		return new Vector2( x, y );
	}

	private static Vector2[] BuildHalton16()
	{
		var arr = new Vector2[16];
		for ( int i = 0; i < 16; i++ )
			arr[i] = new Vector2( Halton( i + 1, 2 ) - 0.5f, Halton( i + 1, 3 ) - 0.5f );
		return arr;
	}

	private static float Halton( int index, int b )
	{
		float f = 1.0f, r = 0.0f;
		while ( index > 0 )
		{
			f /= b;
			r += f * (index % b);
			index /= b;
		}
		return r;
	}
}
