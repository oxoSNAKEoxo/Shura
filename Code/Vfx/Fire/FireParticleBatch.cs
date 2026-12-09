using System;
using System.Buffers;

namespace Shura;

internal sealed class FireParticleBatch
{
	internal const string NoiseScaleKey = "fire-noise-scale";
	internal const string DistortionStrengthKey = "fire-distortion-strength";
	internal const string LifetimeFadeKey = "fire-lifetime-fade";
	internal const string SpriteChannelsKey = "vfx-sprite-channels";
	private readonly SceneCustomObject _renderer;
	private readonly Material _material;
	private readonly bool _alignToVelocity;
	private readonly bool _varyNoiseScale;
	private readonly bool _varyDistortion;
	private readonly bool _useEmberProjection;
	private readonly Vector2? _niagaraPivot;
	private readonly float _cameraOffset;
	private int _previewSteps;
	private float _previewTime = -1f;

	internal ParticleEffect Effect { get; }
	internal float EmissionIntensity { get; set; }
	internal bool Dark { get; init; }
	internal bool RefractScene { get; init; }
	internal float MinimumScreenWidth { get; init; }
	internal float SpriteUvPadding { get; init; }
	internal Vector3? SpriteColor { get; init; }
	internal Transform? LocalSimulationPose { get; set; }

	internal FireParticleBatch( ParticleEffect effect, Material material, bool alignToVelocity,
		bool varyNoiseScale, float cameraOffset, bool varyDistortion = false, Vector2? niagaraPivot = null )
	{
		Effect = effect;
		_material = material;
		_useEmberProjection = material.GetFeature( "F_EMBER" ) > 0;
		_alignToVelocity = alignToVelocity;
		_varyNoiseScale = varyNoiseScale;
		_varyDistortion = varyDistortion;
		_niagaraPivot = niagaraPivot;
		_cameraOffset = cameraOffset;
		_renderer = new SceneCustomObject( effect.Scene.SceneWorld );
		_renderer.Position = effect.WorldPosition;
		_renderer.LocalBounds = new BBox( -Vector3.One * 512f, Vector3.One * 512f );
		_renderer.Flags.IsOpaque = false;
		_renderer.Flags.IsTranslucent = true;
		_renderer.Flags.CastShadows = false;
		_renderer.RenderOverride = _ => Draw();
	}

	internal void Delete()
	{
		_renderer.Delete();
		if ( Effect.IsValid() )
			Effect.GameObject.Destroy();
	}

	internal void ResetPreview()
	{
		Effect.Clear();
		_previewSteps = 0;
		_previewTime = 0f;
	}

	internal void UpdateBoundsOrigin()
	{
		_renderer.Position = LocalSimulationPose?.Position ?? Effect.WorldPosition;
	}

	internal void AdvancePreview( int steps, float delta )
	{
		if ( steps <= 0 )
			return;

		Effect.Paused = false;
		try
		{
			for ( int i = 0; i < steps; i++ )
				Effect.Step( delta );
		}
		finally
		{
			Effect.Paused = true;
		}

		_previewSteps += steps;
		_previewTime = _previewSteps * delta;
	}

	private void Draw()
	{
		if ( !Effect.IsValid() || Effect.ParticleCount == 0 )
			return;

		// The same scene object can render into multiple views at once.
		var vertices = ArrayPool<Vertex>.Shared.Rent( Effect.MaxParticles * 6 );
		var attributes = VfxRenderAttributePool.Rent();
		try
		{
			var count = BuildVertices( vertices );
			if ( count == 0 )
				return;

			attributes.Set( "ParticleIntensity", EmissionIntensity );
			attributes.Set( "ParticleTime", _previewTime );
			attributes.Set( "ParticleFadeBound", 1f );
			attributes.Set( "ParticleOcclusion", Dark ? 1f : 0f );
			if ( SpriteColor is Vector3 color )
				attributes.Set( "SpriteColor", color );
			if ( RefractScene )
				Graphics.GrabFrameTexture( "SpriteScene", attributes, Graphics.DownsampleMethod.None, 1 );
			Graphics.Draw( vertices.AsSpan( 0, count ), count, _material, attributes, Graphics.PrimitiveType.Triangles );
		}
		finally
		{
			VfxRenderAttributePool.Return( attributes );
			ArrayPool<Vertex>.Shared.Return( vertices );
		}
	}

	private int BuildVertices( Span<Vertex> vertices )
	{
		var count = 0;
		var camera = Graphics.CameraRotation;
		var cameraPosition = Graphics.CameraPosition;
		var localPose = LocalSimulationPose;
		var minimumPixels = _useEmberProjection ? 3f : MinimumScreenWidth;
		var projection = minimumPixels > 0f ? MinimumWidthProjection.FromView( cameraPosition, camera, minimumPixels ) : default;
		foreach ( var particle in Effect.Particles )
		{
			var fade = particle.Get<float>( LifetimeFadeKey );
			if ( fade <= 0f || particle.Alpha <= 0f || particle.Size.x <= 0f || particle.Size.y <= 0f )
				continue;

			var position = particle.Position;
			var velocity = particle.Velocity;
			if ( localPose is Transform pose )
			{
				position = pose.PointToWorld( position );
				velocity = pose.Rotation * (velocity * pose.Scale);
			}

			var toCamera = (cameraPosition - position).Normal;
			var right = Vector3.Cross( Vector3.Up, toCamera ).Normal;
			if ( right.LengthSquared < 0.001f )
				right = camera.Right;
			var up = Vector3.Cross( toCamera, right ).Normal;

			var projectedVelocity = velocity - toCamera * Vector3.Dot( toCamera, velocity );
			if ( _alignToVelocity && projectedVelocity.LengthSquared > 0.001f )
			{
				up = _niagaraPivot.HasValue ? velocity.Normal : projectedVelocity.Normal;
				right = Vector3.Cross( up, toCamera ).Normal;
			}
			else if ( !_niagaraPivot.HasValue && particle.Angles.roll != 0f )
			{
				var rotation = Rotation.FromAxis( toCamera, particle.Angles.roll );
				right = rotation * right;
				up = rotation * up;
			}

			var center = position + toCamera * _cameraOffset;
			if ( _niagaraPivot is Vector2 pivot )
				center += right * (particle.Size.x * (0.5f - pivot.x)) + up * (particle.Size.y * (pivot.y - 0.5f));

			var displayScale = 1f;
			if ( minimumPixels > 0f )
			{
				var depth = Vector3.Dot( center - cameraPosition, camera.Forward );
				displayScale = MathF.Max( 1f, projection.MinimumWidthAt( depth ) / particle.Size.x );
			}
			var padding = SpriteUvPadding;
			var paddedHalfSize = 0.5f + padding;
			right *= particle.Size.x * paddedHalfSize * displayScale;
			up *= particle.Size.y * paddedHalfSize * (_useEmberProjection ? displayScale : 1f);

			var variation = _varyNoiseScale ? particle.Get<float>( NoiseScaleKey ) : 1f;
			var distortion = _varyDistortion ? particle.Get<float>( DistortionStrengthKey ) : 0f;
			var channels = new Vector4( distortion, fade, 0f, particle.Age );
			if ( SpriteColor.HasValue )
			{
				var source = particle.Get<Vector3>( SpriteChannelsKey );
				channels = new Vector4( source.x, fade, source.y, source.z );
			}
			var lo = -padding;
			var hi = 1f + padding;
			var upperLeft = MakeVertex( center - right + up, lo, lo, particle.Alpha, variation, channels );
			var upperRight = MakeVertex( center + right + up, hi, lo, particle.Alpha, variation, channels );
			var lowerLeft = MakeVertex( center - right - up, lo, hi, particle.Alpha, variation, channels );
			var lowerRight = MakeVertex( center + right - up, hi, hi, particle.Alpha, variation, channels );
			if ( count + 6 > vertices.Length )
				break;
			vertices[count++] = upperLeft;
			vertices[count++] = upperRight;
			vertices[count++] = lowerLeft;
			vertices[count++] = lowerLeft;
			vertices[count++] = upperRight;
			vertices[count++] = lowerRight;
		}
		return count;
	}

	private readonly record struct MinimumWidthProjection( float NearDepth, float NearWidth, float WidthPerDepth )
	{
		internal static MinimumWidthProjection FromView( Vector3 cameraPosition, Rotation camera, float minimumPixels )
		{
			var viewportWidth = Graphics.Viewport.Width;
			var frustum = Graphics.Frustum;
			if ( viewportWidth <= 0f
				|| frustum.GetCorner( 0 ) is not Vector3 nearLeft || frustum.GetCorner( 1 ) is not Vector3 nearRight
				|| frustum.GetCorner( 4 ) is not Vector3 farLeft || frustum.GetCorner( 5 ) is not Vector3 farRight )
				return default;

			// The frustum's horizontal width grows with depth in perspective and stays constant in orthographic views.
			var span = Vector3.Dot( farLeft - nearLeft, camera.Forward );
			if ( span <= 0f )
				return default;

			var unitsPerViewport = minimumPixels / viewportWidth;
			var nearWidth = MathF.Abs( Vector3.Dot( nearRight - nearLeft, camera.Right ) ) * unitsPerViewport;
			var farWidth = MathF.Abs( Vector3.Dot( farRight - farLeft, camera.Right ) ) * unitsPerViewport;
			return new MinimumWidthProjection( Vector3.Dot( nearLeft - cameraPosition, camera.Forward ), nearWidth, (farWidth - nearWidth) / span );
		}

		internal float MinimumWidthAt( float depth ) => NearWidth + MathF.Max( 0f, depth - NearDepth ) * WidthPerDepth;
	}

	private static Vertex MakeVertex( Vector3 position, float u, float v, float alpha, float variation, Vector4 channels )
	{
		return new Vertex( position )
		{
			TexCoord0 = new Vector4( u, v, alpha, variation ),
			TexCoord1 = channels
		};
	}
}
