// master_spell_vfx_spark_gpu — Borealis GPU-Driven Vertex-Pulling Spark Shader (Jalon 1)
//
// Role :
//   Zero-permutation additive shader (1 Vulkan PSO) drawing Spark quads via
//   CommandList.DrawInstancedIndirect using SV_VertexID + SV_InstanceID vertex pulling.
//   Shares the EXACT pixel shader (spell_vfx_spark_ps.slangh) with master_spell_vfx_spark.shader.
//
// Passes :
//   Forward only (translucent=true, DoNotCastShadows=true, CullMode=NONE,
//   DepthFunc=GREATER_EQUAL Reverse-Z, DepthWriteEnable=false, SrcBlend=ONE, DstBlend=INV_SRC_ALPHA).
//   Zero [Feature], zero StaticCombo, zero GrabPass, zero Scene.RenderAttributes.Set.
//
// Buffers read :
//   SparkInstances : StructuredBuffer<GpuSparkRenderInstance> (64 bytes, 16-byte aligned).
//
// Invariants :
//   - Layout of GpuSparkRenderInstance must match ClientVfxSystem.GpuSparks.cs and spell_vfx_spark_cs.shader.
//   - Quad winding matches ClientVfxSystem.DrawSparks (ul, ur, ll, ll, ur, lr).
//   - Pixel math lives exclusively in spell_vfx_spark_ps.slangh.

#include "sbox/pass.slangh"

Mode( Forward );

#define CUSTOM_MATERIAL_INPUTS
#include "sbox/shared.slangh"

struct GpuSparkRenderInstance
{
	float4 CenterAndAlpha; // xyz = worldPos, w = particleAlpha
	float4 RightAndSeed;   // xyz = halfRight, w = noiseSeed
	float4 UpAndUnused;    // xyz = halfUp, w = 0
	float4 ParticleData;   // x = lifetimeFade, y = ageSeconds, z = apparentFraction, w = viewDepth
};

struct PixelInput
{
	float4 UvAndSeed : TEXCOORD0;
	float4 ParticleData : TEXCOORD1;
	float4 Position : SV_Position;
};

#if ( PROGRAM == VFX_PROGRAM_VS )

StructuredBuffer<GpuSparkRenderInstance> SparkInstances < Attribute( "SparkInstances" ); >;

[shader( "vertex" )] PixelInput MainVs( uint vertexId : SV_VertexID, uint instanceId : SV_InstanceID )
{
	static const float2 kCorners[6] =
	{
		float2( -1.0,  1.0 ),
		float2(  1.0,  1.0 ),
		float2( -1.0, -1.0 ),
		float2( -1.0, -1.0 ),
		float2(  1.0,  1.0 ),
		float2(  1.0, -1.0 )
	};
	static const float2 kUvs[6] =
	{
		float2( 0.0, 0.0 ),
		float2( 1.0, 0.0 ),
		float2( 0.0, 1.0 ),
		float2( 0.0, 1.0 ),
		float2( 1.0, 0.0 ),
		float2( 1.0, 1.0 )
	};

	uint v = vertexId % 6;
	GpuSparkRenderInstance inst = SparkInstances[instanceId];
	float2 corner = kCorners[v];
	float2 uv = kUvs[v];

	float3 worldPos = inst.CenterAndAlpha.xyz + inst.RightAndSeed.xyz * corner.x + inst.UpAndUnused.xyz * corner.y;

	PixelInput output;
	output.Position = Position3WsToPs( worldPos );
	output.UvAndSeed = float4( uv.x, uv.y, inst.CenterAndAlpha.w, inst.RightAndSeed.w );
	output.ParticleData = inst.ParticleData;
	return output;
}
#endif // VS

#if ( PROGRAM == VFX_PROGRAM_PS )
#include "spell_vfx_spark_ps.slangh"
#endif // PS
