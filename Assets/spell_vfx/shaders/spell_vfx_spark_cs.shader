// spell_vfx_spark_cs — Borealis GPU Compute Spark Simulation & Camera Compaction (Jalon 1)
//
// Role :
//   Single zero-permutation compute shader (1 Vulkan PSO) driving the Spark particle pool:
//     DispatchMode 0 : ClearAll             (marks all slots dead, resets spawn ring cursor)
//     DispatchMode 1 : Spawn                (reads SpawnRequests[SpawnOffset..+SpawnCount], writes Particles)
//     DispatchMode 2 : Simulate             (advances physics ONCE per simulation step, NOT per camera)
//     DispatchMode 3 : PrepareCamera        (resets IndirectArgs[0] = { 6, 0, 0, 0 })
//     DispatchMode 4 : BuildCameraInstances (culls & builds camera-facing billboards into SparkInstances)
//
// Modes supported (Particle.Extra1.x) :
//   0 = ImpactSpark      (ClientVfxSystem.ApplyImpactSparkStep, isZoneSpark = false)
//   1 = GroundZoneSpark  (ClientVfxSystem.ApplyImpactSparkStep, isZoneSpark = true)
//   2 = FireHitSpark     (ClientVfxSystem.ApplyFireHitSparkStep)
//   3 = FireDashSpark    (ClientVfxSystem.ApplyMovingFireParticleStep, spark = true)
//   4 = FireAuraSpark    (ClientVfxSystem.ApplyAuraParticleStep + ResolveAuraParticlePose)
//
// Invariants :
//   - Struct layouts match ClientVfxSystem.GpuSparks.cs and master_spell_vfx_spark_gpu.shader byte-for-byte.
//   - Simulation executes independently from camera count (1x per Fixed/StepSimulation tick).
//   - Every thread bounds-checks id against MaxSparks / SpawnCount.

#include "sbox/pass.slangh"

Mode( Default );

#include "sbox/system.slangh"

static const float kInchesPerCm = 1.0 / 2.54;
static const float kPi = 3.14159265359;

// Exact ImpactSpark LUTs from ClientVfxSystem.cs
static const float kSparkOpacityLut[60] =
{
	0.000000, 0.159067, 0.325462, 0.494289, 0.660655, 0.819664, 0.966419, 1.096028,
	1.203593, 1.284221, 1.333015, 1.345081, 1.316443, 1.273719, 1.231123, 1.188689,
	1.146452, 1.104446, 1.062704, 1.021261, 0.980150, 0.939407, 0.899065, 0.859158,
	0.819720, 0.780785, 0.742388, 0.704563, 0.667343, 0.630763, 0.594857, 0.559658,
	0.525202, 0.491522, 0.458653, 0.426627, 0.395481, 0.365246, 0.335959, 0.307652,
	0.280360, 0.254117, 0.228958, 0.204915, 0.182024, 0.160318, 0.139831, 0.120599,
	0.102654, 0.086030, 0.070763, 0.056886, 0.044432, 0.033438, 0.023935, 0.015959,
	0.009543, 0.004722, 0.001530, 0.000000
};

static const float kSparkLengthLut[119] =
{
	23.000000, 22.965387, 22.864265, 22.700697, 22.478752, 22.202501, 21.876007, 21.503342,
	21.088570, 20.635761, 20.148983, 19.632301, 19.089788, 18.525507, 17.943527, 17.347918,
	16.742744, 16.132074, 15.519979, 14.910522, 14.307774, 13.715802, 13.138671, 12.580455,
	12.045217, 11.537024, 11.059946, 10.618051, 10.215405, 9.856078, 9.544135, 9.283649,
	9.075695, 8.882163, 8.690323, 8.500188, 8.311771, 8.125086, 7.940147, 7.756968,
	7.575560, 7.395940, 7.218118, 7.042110, 6.867930, 6.695590, 6.525104, 6.356484,
	6.189748, 6.024904, 5.861969, 5.700955, 5.541877, 5.384748, 5.229580, 5.076389,
	4.925187, 4.775988, 4.628806, 4.483653, 4.340543, 4.199491, 4.060510, 3.923613,
	3.788813, 3.656124, 3.525561, 3.397136, 3.270862, 3.146754, 3.024825, 2.905088,
	2.787557, 2.672246, 2.559168, 2.448336, 2.339765, 2.233468, 2.129457, 2.027747,
	1.928352, 1.831284, 1.736558, 1.644187, 1.554184, 1.466563, 1.381338, 1.298522,
	1.218128, 1.140171, 1.064663, 0.991619, 0.921052, 0.852975, 0.787401, 0.724345,
	0.663820, 0.605840, 0.550416, 0.497566, 0.447300, 0.399632, 0.354577, 0.312148,
	0.272358, 0.235220, 0.200749, 0.168959, 0.139861, 0.113470, 0.089800, 0.068864,
	0.050675, 0.035247, 0.022594, 0.012731, 0.005667, 0.001419, 0.000000
};

struct GpuSparkParticle
{
	float4 PositionAndAge;    // xyz = position (or aura-local pos), w = age
	float4 VelocityAndLife;   // xyz = velocity (or aura-local vel), w = life
	float4 OriginAndSeed;     // xyz = burstOrigin, w = noiseSeed
	float4 CurlAndScale;      // xyz = curlOffset, w = scale (or auraIndex in Mode 4)
	float4 SizeAndAlpha;      // x = sizeX, y = sizeY, z = alpha, w = alive (0/1)
	float4 Params;            // x = drag, y = baseSize, z = startTime, w = gravityDown (or buoy-grav)
	float4 Extra;             // x = mode (0..4), y = curlStrength, z = secondaryFlag (0/1), w = auraGeneration
};

struct GpuAuraAnchor
{
	float4 PosePosAndScale;   // xyz = Pose.Position, w = Pose.Scale
	float4 PoseRot;           // xyzw = Pose.Rotation quaternion
	float4 FollowPosAndScale; // xyz = FollowPose.Position, w = FollowPose.Scale
	float4 FollowRot;         // xyzw = FollowPose.Rotation quaternion
	float4 Meta;              // x = visible (0/1), y = generation, z = 0, w = 0
};

struct GpuSparkRenderInstance
{
	float4 CenterAndAlpha; // xyz = worldPos, w = particleAlpha
	float4 RightAndSeed;   // xyz = halfRight, w = noiseSeed
	float4 UpAndUnused;    // xyz = halfUp, w = 0
	float4 ParticleData;   // x = lifetimeFade, y = ageSeconds, z = apparentFraction, w = viewDepth
};

struct IndirectArgs
{
	uint VertexCount;
	uint InstanceCount;
	uint FirstVertex;
	uint FirstInstance;
};

RWStructuredBuffer<GpuSparkParticle> Particles < Attribute( "SparkParticles" ); >;
RWStructuredBuffer<uint> FreeIndices < Attribute( "SparkFreeIndices" ); >;
RWStructuredBuffer<int> FreeCount < Attribute( "SparkFreeCount" ); >;
StructuredBuffer<GpuSparkParticle> SpawnRequests < Attribute( "SparkSpawnRequests" ); >;
StructuredBuffer<GpuAuraAnchor> AuraAnchors < Attribute( "AuraAnchors" ); >;
RWStructuredBuffer<GpuSparkRenderInstance> SparkInstances < Attribute( "SparkInstances" ); >;
RWStructuredBuffer<IndirectArgs> IndirectDrawArgs < Attribute( "SparkIndirectArgs" ); >;

int DispatchMode < Attribute( "DispatchMode" ); >;
int MaxSparks < Attribute( "MaxSparks" ); >;
int SpawnOffset < Attribute( "SpawnOffset" ); >;
int SpawnCount < Attribute( "SpawnCount" ); >;
float StepDt < Attribute( "StepDt" ); >;
float3 CameraPos < Attribute( "CameraPos" ); >;
float3 CameraFwd < Attribute( "CameraFwd" ); >;
float3 CameraRight < Attribute( "CameraRight" ); >;

float SampleOpacityLut( float t )
{
	float scaled = clamp( t, 0.0, 1.0 ) * 59.0;
	int i0 = (int)scaled;
	int i1 = min( i0 + 1, 59 );
	return lerp( kSparkOpacityLut[i0], kSparkOpacityLut[i1], scaled - (float)i0 );
}

float SampleLengthLut( float t )
{
	float scaled = clamp( t, 0.0, 1.0 ) * 118.0;
	int i0 = (int)scaled;
	int i1 = min( i0 + 1, 118 );
	return lerp( kSparkLengthLut[i0], kSparkLengthLut[i1], scaled - (float)i0 );
}

// Analytical divergence-free 3D curl matching SpellVfxCurlField.Sample
float3 SampleCurl( float3 positionCm, float3 seedOffset, float frequency, float3 scroll, float engineTime )
{
	float s = frequency * 0.0012;
	float px = ( positionCm.x + seedOffset.x ) * s - scroll.x * engineTime * 1.15;
	float py = ( positionCm.y + seedOffset.y ) * s - scroll.y * engineTime * 1.15;
	float pz = ( positionCm.z + seedOffset.z ) * s - scroll.z * engineTime * 1.15;

	float c1 = cos( py * 1.17 + pz * 0.73 );
	float c2 = cos( pz * 1.13 + px * 0.79 );
	float c3 = cos( px * 1.09 + py * 0.83 );

	float s1 = sin( py * 2.11 - pz * 1.49 + 1.3 );
	float s2 = sin( pz * 2.03 - px * 1.57 + 2.1 );
	float s3 = sin( px * 2.19 - py * 1.41 + 0.7 );

	float vx = ( c1 * 0.65 + s1 * 0.35 ) - ( c3 * 0.55 - s2 * 0.25 );
	float vy = ( c2 * 0.65 + s2 * 0.35 ) - ( c1 * 0.55 - s3 * 0.25 );
	float vz = ( c3 * 0.65 + s3 * 0.35 ) - ( c2 * 0.55 - s1 * 0.25 );

	return clamp( float3( vx, vy, vz ) * 0.62, -1.0, 1.0 );
}

float3 SampleFireWakeCurl( float3 position, float3 seed, bool secondary, float elapsed )
{
	float3 posCm = float3( position.x, -position.y, position.z ) / kInchesPerCm;
	float3 scroll = secondary ? float3( 0.0, -1.0, 1.0 ) : float3( 1.0, 1.0, 1.0 );
	float3 curl = SampleCurl( posCm, seed, 16.0, scroll, elapsed );
	curl.y = -curl.y;
	return curl;
}

float3 RotateByQuat( float4 q, float3 v )
{
	float3 t = 2.0 * cross( q.xyz, v );
	return v + q.w * t + cross( q.xyz, t );
}

float3 SafeNormalize( float3 v )
{
	float lenSq = dot( v, v );
	return lenSq > 1e-8 ? v * rsqrt( lenSq ) : float3( 0.0, 0.0, 0.0 );
}

void DoSimulate( uint id )
{
	GpuSparkParticle p = Particles[id];
	if ( p.SizeAndAlpha.w < 0.5 )
		return;

	float dt = StepDt;
	float age = p.PositionAndAge.w + dt;
	float life = max( 0.01, p.VelocityAndLife.w );

	if ( age >= life )
	{
		p.SizeAndAlpha.z = 0.0;
		p.SizeAndAlpha.w = 0.0;
		Particles[id] = p;
		int pushIdx;
		InterlockedAdd( FreeCount[0], 1, pushIdx );
		if ( pushIdx >= 0 && pushIdx < MaxSparks )
			FreeIndices[pushIdx] = id;
		return;
	}

	float age01 = clamp( age / life, 0.0, 1.0 );
	float3 pos = p.PositionAndAge.xyz;
	float3 vel = p.VelocityAndLife.xyz;
	int mode = (int)round( p.Extra.x );

	// Match native ParticleEffect.Step order: integrate position with current velocity, then apply forces.
	pos += vel * dt;

	if ( mode == 0 || mode == 1 )
	{
		// ImpactSpark (0) & GroundZoneSpark (1)
		bool isZone = ( mode == 1 );
		if ( dt > 0.0 )
		{
			float drag = p.Params.x;
			float scale = max( 0.01, p.CurlAndScale.w );
			float burstStart = p.Params.z;
			float unitScale = kInchesPerCm * scale;

			float3 localPosCm = ( pos - p.OriginAndSeed.xyz ) / unitScale;
			localPosCm.y = -localPosCm.y;
			float3 curl = SampleCurl( localPosCm, p.CurlAndScale.xyz, 22.0, float3( 1.0, 0.0, 0.0 ), burstStart + age );
			curl.y = -curl.y;

			float3 accel = isZone
				? ( float3( 0.0, 0.0, -160.0 ) + curl * 180.0 )
				: ( float3( 0.0, 0.0, -980.0 ) + curl * 2555.0 ) * unitScale;
			vel = ( vel + accel * dt ) / ( 1.0 + drag * dt );

			if ( isZone && pos.z < 1.0 )
			{
				pos.z = 1.0;
				if ( vel.z < 0.0 )
					vel.z = -vel.z * 0.3;
			}
		}

		float baseSize = p.Params.y;
		float widthFactor = 1.0 - 0.5 * age01;
		float lengthFactor = SampleLengthLut( age01 ) * ( isZone ? 0.45 : 1.0 );
		p.SizeAndAlpha.x = baseSize * widthFactor;
		p.SizeAndAlpha.y = baseSize * lengthFactor;
		p.SizeAndAlpha.z = SampleOpacityLut( age01 ) * 3.2;
	}
	else if ( mode == 2 )
	{
		// FireHitSpark
		if ( dt > 0.0 )
		{
			float scale = max( 0.01, p.CurlAndScale.w );
			float3 localPosCm = ( pos - p.OriginAndSeed.xyz ) / ( kInchesPerCm * scale );
			localPosCm.y = -localPosCm.y;
			float3 curl = SampleCurl( localPosCm, p.CurlAndScale.xyz, 22.0, float3( 1.0, 0.0, 0.0 ), age );
			curl.y = -curl.y;
			float3 accel = float3( 0.0, 0.0, -p.Params.w ) + curl * p.Extra.y;
			vel = ( vel + accel * dt ) / ( 1.0 + p.Params.x * dt );
		}

		float baseSize = p.Params.y;
		p.SizeAndAlpha.x = baseSize * ( 1.0 - 0.5 * age01 );
		p.SizeAndAlpha.y = baseSize * SampleLengthLut( age01 );
		p.SizeAndAlpha.z = SampleOpacityLut( age01 ) * 1.65;
	}
	else if ( mode == 3 )
	{
		// FireDashSpark
		if ( dt > 0.0 )
		{
			float3 accel = float3( 0.0, 0.0, p.Params.w );
			float curlStrength = p.Extra.y;
			if ( curlStrength > 0.0 )
			{
				bool secondary = p.Extra.z >= 0.5;
				float3 seed = secondary ? float3( 860.0, 1920.0, 430.0 ) : float3( 2140.0, 510.0, 1390.0 );
				float diffusion = lerp( 0.24, 1.0, clamp( age / 0.15, 0.0, 1.0 ) );
				accel += SampleFireWakeCurl( pos, seed, secondary, p.Params.z + age ) * ( curlStrength * diffusion );
			}
			vel = ( vel + accel * dt ) / ( 1.0 + p.Params.x * dt );
		}

		float baseSize = p.Params.y;
		float stretch = clamp( length( vel ) / 110.0, 0.7, 2.2 );
		p.SizeAndAlpha.x = baseSize * ( 1.0 - 0.5 * age01 );
		p.SizeAndAlpha.y = baseSize * SampleLengthLut( age01 ) * stretch;
		p.SizeAndAlpha.z = SampleOpacityLut( age01 ) * 1.4;
	}
	else
	{
		// FireAuraSpark (mode == 4, local position & velocity; resolved against AuraAnchors in BuildCameraInstances)
		float baseSize = p.Params.y;
		float width = baseSize * lerp( 1.0, 0.45, age01 );
		float height = width * lerp( 7.0, 3.0, age01 );
		p.SizeAndAlpha.x = width;
		p.SizeAndAlpha.y = height;
		p.SizeAndAlpha.z = min( age01 / 0.18, ( 1.0 - age01 ) / 0.72 ) * 1.15;
	}

	p.PositionAndAge = float4( pos, age );
	p.VelocityAndLife = float4( vel, life );
	Particles[id] = p;
}

void DoBuildCameraInstance( uint id )
{
	GpuSparkParticle p = Particles[id];
	if ( p.SizeAndAlpha.w < 0.5 || p.SizeAndAlpha.z <= 0.0 || p.SizeAndAlpha.x <= 0.0 || p.SizeAndAlpha.y <= 0.0 )
		return;

	float3 pos = p.PositionAndAge.xyz;
	float3 vel = p.VelocityAndLife.xyz;
	float age = p.PositionAndAge.w;
	float life = max( 0.01, p.VelocityAndLife.w );
	int mode = (int)round( p.Extra.x );

	if ( mode == 4 )
	{
		int auraIndex = (int)round( p.CurlAndScale.w );
		if ( auraIndex < 0 || auraIndex >= 32 )
			return;

		GpuAuraAnchor aura = AuraAnchors[auraIndex];
		if ( aura.Meta.x < 0.5 || (int)round( aura.Meta.y ) != (int)round( p.Extra.w ) )
			return;

		float3 localPos = pos;
		float3 worldPos = aura.PosePosAndScale.xyz + RotateByQuat( aura.PoseRot, localPos * aura.PosePosAndScale.w );
		float3 followPos = aura.FollowPosAndScale.xyz + RotateByQuat( aura.FollowRot, localPos * aura.FollowPosAndScale.w );
		float3 lag = followPos - worldPos;
		float lagLenSq = dot( lag, lag );
		if ( lagLenSq > 18.0 * 18.0 )
			lag *= 18.0 * rsqrt( lagLenSq );
		float weight = clamp( age / 0.22, 0.0, 1.0 );
		pos = worldPos + lag * weight;
		vel = RotateByQuat( aura.PoseRot, vel * aura.PosePosAndScale.w );
	}

	float viewDepth = dot( pos - CameraPos, CameraFwd );
	if ( viewDepth <= 0.1 )
		return;

	float3 toCamera = SafeNormalize( CameraPos - pos );
	float3 right = SafeNormalize( cross( float3( 0.0, 0.0, 1.0 ), toCamera ) );
	if ( dot( right, right ) < 0.001 )
		right = CameraRight;
	float3 up = SafeNormalize( cross( toCamera, right ) );

	float3 projectedVel = vel - toCamera * dot( toCamera, vel );
	if ( dot( projectedVel, projectedVel ) > 0.001 )
	{
		up = SafeNormalize( projectedVel );
		right = SafeNormalize( cross( up, toCamera ) );
	}

	right *= p.SizeAndAlpha.x * 0.5;
	up *= p.SizeAndAlpha.y * 0.5;

	float age01 = clamp( age / life, 0.0, 1.0 );
	float lifetimeFade = age01 < 0.85 ? 1.0 : clamp( ( 1.0 - age01 ) / 0.15, 0.0, 1.0 );
	float apparentFraction = max( p.SizeAndAlpha.x, p.SizeAndAlpha.y ) / max( 1.0, viewDepth );

	uint outIdx;
	InterlockedAdd( IndirectDrawArgs[0].InstanceCount, 1, outIdx );
	if ( outIdx >= (uint)MaxSparks )
		return;

	GpuSparkRenderInstance inst;
	inst.CenterAndAlpha = float4( pos, p.SizeAndAlpha.z );
	inst.RightAndSeed = float4( right, p.OriginAndSeed.w );
	inst.UpAndUnused = float4( up, 0.0 );
	inst.ParticleData = float4( lifetimeFade, age, apparentFraction, viewDepth );
	SparkInstances[outIdx] = inst;
}

[numthreads( 64, 1, 1 )]
[shader( "compute" )] void MainCs( uint3 vThreadId : SV_DispatchThreadID )
{
	uint id = vThreadId.x;

	if ( DispatchMode == 0 )
	{
		// ClearAll: mark all slots dead and populate full atomic freelist.
		if ( id < (uint)MaxSparks )
		{
			GpuSparkParticle p = (GpuSparkParticle)0;
			Particles[id] = p;
			FreeIndices[id] = id;
		}
		if ( id == 0 )
		{
			FreeCount[0] = MaxSparks;
		}
	}
	else if ( DispatchMode == 1 )
	{
		// Spawn: pop free slot from atomic freelist; refuse spawn if pool is saturated (never overwrite live sparks).
		if ( id >= (uint)SpawnCount || MaxSparks <= 0 )
			return;

		int prev;
		InterlockedAdd( FreeCount[0], -1, prev );
		if ( prev <= 0 )
		{
			InterlockedAdd( FreeCount[0], 1 );
			return;
		}

		uint slot = FreeIndices[prev - 1];
		if ( slot < (uint)MaxSparks )
			Particles[slot] = SpawnRequests[(uint)SpawnOffset + id];
	}
	else if ( DispatchMode == 2 )
	{
		// Simulate
		if ( id < (uint)MaxSparks )
			DoSimulate( id );
	}
	else if ( DispatchMode == 3 )
	{
		// PrepareCamera
		if ( id == 0 )
		{
			IndirectArgs args;
			args.VertexCount = 6;
			args.InstanceCount = 0;
			args.FirstVertex = 0;
			args.FirstInstance = 0;
			IndirectDrawArgs[0] = args;
		}
	}
	else if ( DispatchMode == 4 )
	{
		// BuildCameraInstances
		if ( id < (uint)MaxSparks )
			DoBuildCameraInstance( id );
	}
}
