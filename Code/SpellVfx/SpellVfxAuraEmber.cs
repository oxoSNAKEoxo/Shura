using System;
using System.Buffers;
using System.Collections.Concurrent;
using Sandbox;

namespace SpellVfx;

/// <summary>
/// Isolated exact copy of Shura's Aura Ember (FireAuraEmberEmitter / ember_Black_stv)
/// for side-by-side visual reference inside SpellVfx.
/// Zero dependency on the Shura namespace.
/// </summary>
[Title( "Spell VFX Aura Ember (Copy)" ), Category( "Spell VFX" )]
public sealed class SpellVfxAuraEmber : Component
{
	public const string DefaultMaterialPath = "spell_vfx/materials/m_spell_fire_core.vmat";

	[Property] public Material EmberMaterial { get; set; }
	[Property] public float EmissionIntensity { get; set; } = 218f;
	[Property] public float EmissionDuration { get; set; } = 0.5f;
	[Property] public float Radius { get; set; } = 155f;
	[Property] public Vector3 SpawnOffsetCm { get; set; }
	[Property] public float RingThicknessCm { get; set; } = 10f;
	[Property] public Vector3 InitialVelocityCm { get; set; }
	[Property] public float EmberRate { get; set; } = 1026.8749f;
	[Property] public float EmberLifetime { get; set; } = 1f;
	[Property] public float EmberLifetimeMinimumScale { get; set; } = 0.6f;
	[Property] public float EmberLifetimeMaximumSeconds { get; set; } = 0.309091f;
	[Property] public Vector2 EmberSize { get; set; } = new( 3.803399f, 15.783455f );
	[Property] public float EmberMinimumSizeScale { get; set; } = 0.55f;
	[Property] public float NoiseFrequency { get; set; } = 14.263348f;
	[Property] public float NoiseStrength { get; set; } = 1900.2395f;
	[Property] public float EmberOpacity { get; set; } = 15f;
	[Property] public Vector2 VortexStrengthRange { get; set; } = new( 112.277f, 1559.44f );
	[Property] public float InwardAccelerationCm { get; set; } = 600.372f;
	[Property] public bool Loop { get; set; } = true;
	[Property] public float LoopPauseSeconds { get; set; } = 0.35f;

	public int ActiveParticleCount => _batch?.Effect.IsValid() == true ? _batch.Effect.ParticleCount : 0;
	public int CycleCount { get; private set; }

	private const float InchesPerCentimeter = 1f / 2.54f;
	private const int StepsPerSecond = 60;
	private const float StepDuration = 1f / StepsPerSecond;
	private const string InitialSizeKey = "spell-aura-initial-size";
	private const string LifetimeKey = "spell-aura-lifetime";
	private const string VortexStrengthKey = "spell-aura-vortex-strength";
	private const string PreviousAgeKey = "spell-aura-previous-age";

	private static readonly float[] RadiusLut =
	[
		0.000000f, 0.146322f, 0.283311f, 0.405707f, 0.508245f, 0.585662f, 0.633967f, 0.671825f,
		0.707109f, 0.739902f, 0.770286f, 0.798345f, 0.824161f, 0.847818f, 0.869398f, 0.888985f,
		0.906662f, 0.922512f, 0.936617f, 0.949061f, 0.959927f, 0.969297f, 0.977256f, 0.983885f,
		0.989268f, 0.993488f, 0.996628f, 0.998771f, 1.000000f,
	];

	private static readonly Curve RadiusOverEmission = BuildCurve( RadiusLut );
	private static readonly Curve EndOfLifeCurve = new(
		new Curve.Frame( 0f, 1f ),
		new Curve.Frame( 0.75f, 1f ),
		new Curve.Frame( 1f, 0f ) );

	private SpellVfxAuraEmberBatch _batch;
	private Random _random = new( 1337 );
	private Vector3 _curlOffset;
	private float _startTime;
	private int _seed = 1337;
	private int _step;
	private int _emitted;
	private float _frameRemainder;
	private float _pauseTimer;

	private float MaxEmberLifetime => MathF.Max( EmberLifetimeMinimumScale * EmberLifetime, EmberLifetimeMaximumSeconds );
	private float Duration => MathF.Max( 0f, EmissionDuration ) + MathF.Max( 0.01f, MaxEmberLifetime ) + 0.1f;

	protected override void OnEnabled()
	{
		if ( Application.IsHeadless ) return;

		Material mat = EmberMaterial ?? Material.Load( DefaultMaterialPath );
		if ( mat is null )
		{
			Log.Warning( "SpellVfxAuraEmber: missing aura-ember material." );
			Enabled = false;
			return;
		}

		var root = new GameObject( GameObject, false, "AuraEmberParticles" );
		var effect = root.Components.Create<ParticleEffect>();
		effect.MaxParticles = Math.Clamp( (int)MathF.Ceiling( MathF.Max( 0f, EmberRate ) * Duration ) + 1, 1, 8192 );
		float maxLife = MathF.Max( 0.01f, MaxEmberLifetime );
		effect.Lifetime = new ParticleFloat( maxLife, maxLife );
		effect.ApplyShape = false;
		effect.ApplyColor = false;
		effect.ApplyAlpha = false;
		effect.LocalSpace = 0f;
		effect.Paused = true;
		effect.OnStep = ( particle, _ ) => UpdateParticle( particle );
		root.Enabled = true;

		_batch = new SpellVfxAuraEmberBatch( effect, mat, EmissionIntensity );
		Restart();
	}

	protected override void OnDisabled()
	{
		if ( Application.IsHeadless ) return;

		_batch?.Delete();
		_batch = null;
	}

	protected override void OnUpdate()
	{
		if ( Application.IsHeadless || _batch is null )
			return;

		_batch.UpdateBoundsOrigin();

		if ( _pauseTimer > 0f )
		{
			_pauseTimer -= Time.Delta;
			if ( _pauseTimer <= 0f )
			{
				Restart();
			}
			return;
		}

		_frameRemainder += Time.Delta * StepsPerSecond;
		int steps = (int)_frameRemainder;
		_frameRemainder -= steps;
		int endStep = Math.Max( 1, (int)MathF.Ceiling( Duration * StepsPerSecond ) );
		AdvanceTo( Math.Min( _step + steps, endStep ) );

		if ( _step * StepDuration >= Duration )
		{
			if ( Loop )
			{
				_pauseTimer = MathF.Max( 0f, LoopPauseSeconds );
			}
			else
			{
				Enabled = false;
			}
		}
	}

	public void Restart()
	{
		if ( _batch is null )
			return;

		_seed = unchecked( _seed * 1664525 + 1013904223 );
		_startTime = Time.Now;
		_step = 0;
		_emitted = 0;
		_frameRemainder = 0f;
		_pauseTimer = 0f;
		_batch.ResetPreview();
		_batch.EmissionIntensity = EmissionIntensity;
		_random = new Random( _seed );
		_curlOffset = new Vector3( 0.65f, 0.125f, 0.37f ) * (4096f * _random.NextSingle());
		CycleCount++;
	}

	private void AdvanceTo( int target )
	{
		while ( _step < target )
		{
			_step++;
			_batch.AdvancePreview( 1, StepDuration );
			float elapsed = MathF.Min( _step * StepDuration, EmissionDuration );
			int expected = (int)(elapsed * MathF.Max( 0f, EmberRate ));
			while ( _emitted < expected )
			{
				_emitted++;
				if ( _batch.Effect.ParticleCount < _batch.Effect.MaxParticles )
				{
					Emit( _emitted / MathF.Max( 0.001f, EmberRate ) );
				}
			}
		}
	}

	private void Emit( float birthTime )
	{
		float age = Math.Clamp( birthTime / MathF.Max( 0.001f, EmissionDuration ), 0f, 1f );
		float radius = Radius * RadiusOverEmission.Evaluate( age );
		float u = _random.NextSingle() * MathF.Tau;
		float v = _random.NextSingle() * MathF.Tau;
		float tube = MathF.Max( 0f, RingThicknessCm ) * 0.5f * MathF.Sqrt( _random.NextSingle() );
		float ring = radius + tube * MathF.Cos( v );
		Vector3 offset = new( ring * MathF.Cos( u ), -ring * MathF.Sin( u ), tube * MathF.Sin( v ) );

		ParticleEffect effect = _batch.Effect;
		Particle particle = effect.Emit( effect.WorldTransform.PointToWorld( (offset + SpawnOffsetCm) * InchesPerCentimeter ), 0f );
		if ( particle is null )
			return;

		Vector2 lifetime = new( EmberLifetimeMinimumScale * EmberLifetime, EmberLifetimeMaximumSeconds );
		Vector2 minSize = Vector2.One * (EmberSize.x * EmberMinimumSizeScale);
		Vector2 maxSize = EmberSize;
		Vector2 size = minSize + (maxSize - minSize) * new Vector2( _random.NextSingle(), _random.NextSingle() );

		particle.Velocity = effect.WorldRotation * (InitialVelocityCm * InchesPerCentimeter);
		particle.Set( InitialSizeKey, size * InchesPerCentimeter );
		particle.Set( LifetimeKey, MathF.Max( 0.01f, lifetime.x + (lifetime.y - lifetime.x) * _random.NextSingle() ) );
		particle.Set( PreviousAgeKey, 0f );
		particle.Angles = new Angles( 0f, 0f, 360f * _random.NextSingle() );
		particle.Set( VortexStrengthKey, VortexStrengthRange.x + (VortexStrengthRange.y - VortexStrengthRange.x) * _random.NextSingle() );

		UpdateParticle( particle );
	}

	private void UpdateParticle( Particle particle )
	{
		float lifetime = particle.Get<float>( LifetimeKey );
		if ( particle.Age >= lifetime )
		{
			particle.Alpha = 0f;
			particle.Velocity = Vector3.Zero;
			return;
		}

		float age = Math.Clamp( particle.Age / lifetime, 0f, 1f );
		particle.Set( SpellVfxAuraEmberBatch.LifetimeFadeKey, EndOfLifeCurve.Evaluate( age ) );
		Vector2 size = particle.Get<Vector2>( InitialSizeKey );
		particle.Alpha = EmberOpacity;

		float delta = particle.Age - particle.Get<float>( PreviousAgeKey );
		particle.Set( PreviousAgeKey, particle.Age );
		if ( delta > 0f )
		{
			UpdateEmberVelocity( particle, delta );
		}

		particle.Size = new Vector3( size.x, size.y, 0f );
	}

	private void UpdateEmberVelocity( Particle particle, float delta )
	{
		ParticleEffect effect = _batch.Effect;
		Vector3 scale = effect.WorldScale;
		scale = new Vector3( MathF.Max( 0.0001f, scale.x ), MathF.Max( 0.0001f, scale.y ), MathF.Max( 0.0001f, scale.z ) );
		Vector3 position = particle.Position / scale / InchesPerCentimeter;
		position.y = -position.y;
		Vector3 scroll = new( 0.594406f, 1f, 1f );
		Vector3 curl = SpellVfxCurlField.Sample( position, _curlOffset, NoiseFrequency, scroll, _startTime + _step * StepDuration );
		curl.y = -curl.y;
		Vector3 center = effect.WorldTransform.PointToWorld( SpawnOffsetCm * InchesPerCentimeter );
		Vector3 towardOrigin = (center - particle.Position).Normal;
		Vector3 inward = new( towardOrigin.x, towardOrigin.y, 0f );
		Vector3 tangent = Vector3.Cross( Vector3.Up, towardOrigin );
		Vector3 force = curl * NoiseStrength + tangent * particle.Get<float>( VortexStrengthKey ) + inward * InwardAccelerationCm;
		particle.Velocity += force * (InchesPerCentimeter * delta);
	}

	private static Curve BuildCurve( float[] samples )
	{
		var frames = new Curve.Frame[samples.Length];
		float step = samples.Length > 1 ? 1f / (samples.Length - 1) : 1f;
		for ( int i = 0; i < samples.Length; i++ )
		{
			frames[i] = new Curve.Frame( i * step, samples[i] );
		}
		return new Curve( frames );
	}
}

internal sealed class SpellVfxAuraEmberBatch
{
	internal const string LifetimeFadeKey = "spell-aura-lifetime-fade";

	private static readonly ConcurrentQueue<RenderAttributes> AttributePool = new();

	private readonly SceneCustomObject _renderer;
	private readonly Material _material;
	private int _previewSteps;
	private float _previewTime;

	internal ParticleEffect Effect { get; }
	internal float EmissionIntensity { get; set; }

	internal SpellVfxAuraEmberBatch( ParticleEffect effect, Material material, float intensity )
	{
		Effect = effect;
		_material = material;
		EmissionIntensity = intensity;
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
		{
			Effect.GameObject.Destroy();
		}
	}

	internal void ResetPreview()
	{
		Effect.Clear();
		_previewSteps = 0;
		_previewTime = 0f;
	}

	internal void UpdateBoundsOrigin()
	{
		_renderer.Position = Effect.WorldPosition;
	}

	internal void AdvancePreview( int steps, float delta )
	{
		if ( steps <= 0 )
			return;

		Effect.Paused = false;
		try
		{
			for ( int i = 0; i < steps; i++ )
			{
				Effect.Step( delta );
			}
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

		Vertex[] vertices = ArrayPool<Vertex>.Shared.Rent( Effect.MaxParticles * 6 );
		RenderAttributes attributes = AttributePool.TryDequeue( out RenderAttributes pooled ) ? pooled : new RenderAttributes();
		try
		{
			int count = BuildVertices( vertices );
			if ( count == 0 )
				return;

			attributes.Set( "ParticleIntensity", EmissionIntensity );
			attributes.Set( "ParticleTime", _previewTime );
			attributes.Set( "ParticleFadeBound", 1f );
			attributes.Set( "ParticleOcclusion", 0f );
			Graphics.Draw( vertices.AsSpan( 0, count ), count, _material, attributes, Graphics.PrimitiveType.Triangles );
		}
		finally
		{
			attributes.Clear();
			AttributePool.Enqueue( attributes );
			ArrayPool<Vertex>.Shared.Return( vertices );
		}
	}

	private int BuildVertices( Span<Vertex> vertices )
	{
		int count = 0;
		Rotation camera = Graphics.CameraRotation;
		Vector3 cameraPosition = Graphics.CameraPosition;

		foreach ( Particle particle in Effect.Particles )
		{
			float fade = particle.Get<float>( LifetimeFadeKey );
			if ( fade <= 0f || particle.Alpha <= 0f || particle.Size.x <= 0f || particle.Size.y <= 0f )
				continue;

			Vector3 position = particle.Position;
			Vector3 velocity = particle.Velocity;
			Vector3 toCamera = (cameraPosition - position).Normal;
			Vector3 right = Vector3.Cross( Vector3.Up, toCamera ).Normal;
			if ( right.LengthSquared < 0.001f )
			{
				right = camera.Right;
			}
			Vector3 up = Vector3.Cross( toCamera, right ).Normal;

			Vector3 projectedVelocity = velocity - toCamera * Vector3.Dot( toCamera, velocity );
			if ( projectedVelocity.LengthSquared > 0.001f )
			{
				up = projectedVelocity.Normal;
				right = Vector3.Cross( up, toCamera ).Normal;
			}
			else if ( particle.Angles.roll != 0f )
			{
				Rotation rotation = Rotation.FromAxis( toCamera, particle.Angles.roll );
				right = rotation * right;
				up = rotation * up;
			}

			right *= particle.Size.x * 0.5f;
			up *= particle.Size.y * 0.5f;
			Vector4 channels = new( 0f, fade, 0f, particle.Age );

			if ( count + 6 > vertices.Length )
				break;

			Vertex ul = MakeVertex( position - right + up, 0f, 0f, particle.Alpha, channels );
			Vertex ur = MakeVertex( position + right + up, 1f, 0f, particle.Alpha, channels );
			Vertex ll = MakeVertex( position - right - up, 0f, 1f, particle.Alpha, channels );
			Vertex lr = MakeVertex( position + right - up, 1f, 1f, particle.Alpha, channels );
			vertices[count++] = ul;
			vertices[count++] = ur;
			vertices[count++] = ll;
			vertices[count++] = ll;
			vertices[count++] = ur;
			vertices[count++] = lr;
		}

		return count;
	}

	private static Vertex MakeVertex( Vector3 position, float u, float v, float alpha, Vector4 channels ) => new( position )
	{
		TexCoord0 = new Vector4( u, v, alpha, 1f ),
		TexCoord1 = channels
	};
}
