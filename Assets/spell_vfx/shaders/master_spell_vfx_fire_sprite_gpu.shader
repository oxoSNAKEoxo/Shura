// master_spell_vfx_fire_sprite_gpu — Borealis GPU-Driven Vertex-Pulling Octagon Shader (Step D)
//
// Role :
//   Zero-permutation shader (1 Vulkan PSO) drawing 18-vertex tight octagons via
//   CommandList.DrawInstancedIndirect using SV_VertexID + SV_InstanceID vertex pulling.
//   Reduces CPU vertex build & upload by 21x (1 instance = 64 B vs 18 Vertex = 1368 B).
//   Shares the EXACT pixel shader (spell_vfx_fire_sprite_ps.slangh) with master_spell_vfx_fire_sprite.shader.
//
// Invariants :
//   - OctagonOffsets & OctagonUvs match ClientVfxSystem.cs verbatim (fan of 6 triangles from vertex 0).
//   - Order inside each bucket is strictly deterministic (no atomic compaction).
//   - Struct GpuOctagonInstance matches ClientVfxSystem.GpuGeometry.cs byte-for-byte (64 bytes).

#include "sbox/pass.slangh"

Mode( Forward );

#define CUSTOM_MATERIAL_INPUTS
#include "sbox/shared.slangh"

struct GpuOctagonInstance
{
	float4 CenterAndAlpha; // xyz = worldPos, w = particleAlpha
	float4 RightAndFrame;  // xyz = halfRight, w = frameCursor
	float4 UpAndUnused;    // xyz = halfUp, w = 0
	float4 ParticleData;   // x = intensityScale, y = heatBias, z = apparentFraction, w = viewDepth
};

struct PixelInput
{
	float4 UvAlphaFrame : TEXCOORD0;
	float4 ParticleData : TEXCOORD1;
	float4 Position : SV_Position;
};

#if ( PROGRAM == VFX_PROGRAM_VS )

StructuredBuffer<GpuOctagonInstance> OctagonInstances < Attribute( "OctagonInstances" ); >;
int InstanceOffset < Attribute( "InstanceOffset" ); >;

[shader( "vertex" )] PixelInput MainVs( uint vertexId : SV_VertexID, uint instanceId : SV_InstanceID )
{
	static const float2 kOffsets[8] =
	{
		float2( -0.41421,  1.0 ),
		float2(  0.41421,  1.0 ),
		float2(  1.0,      0.41421 ),
		float2(  1.0,     -0.41421 ),
		float2(  0.41421, -1.0 ),
		float2( -0.41421, -1.0 ),
		float2( -1.0,     -0.41421 ),
		float2( -1.0,      0.41421 )
	};
	static const float2 kUvs[8] =
	{
		float2( 0.29289, 0.0 ),
		float2( 0.70711, 0.0 ),
		float2( 1.0,     0.29289 ),
		float2( 1.0,     0.70711 ),
		float2( 0.70711, 1.0 ),
		float2( 0.29289, 1.0 ),
		float2( 0.0,     0.70711 ),
		float2( 0.0,     0.29289 )
	};

	uint v = vertexId % 18;
	uint tri = v / 3;
	uint cornerIdx = v % 3;
	uint octIdx = cornerIdx == 0 ? 0 : ( cornerIdx == 1 ? tri + 1 : tri + 2 );

	GpuOctagonInstance inst = OctagonInstances[(uint)InstanceOffset + instanceId];
	float2 offset = kOffsets[octIdx];
	float2 uv = kUvs[octIdx];

	float3 worldPos = inst.CenterAndAlpha.xyz + inst.RightAndFrame.xyz * offset.x + inst.UpAndUnused.xyz * offset.y;

	PixelInput output;
	output.Position = Position3WsToPs( worldPos );
	output.UvAlphaFrame = float4( uv.x, uv.y, inst.CenterAndAlpha.w, inst.RightAndFrame.w );
	output.ParticleData = inst.ParticleData;
	return output;
}
#endif // VS

#if ( PROGRAM == VFX_PROGRAM_PS )
#include "spell_vfx_fire_sprite_ps.slangh"
#endif // PS
