// master_spell_vfx_slash — Borealis Fixed Zero-Permutation Fire Slash Shader (Ribbon + Flames)
//
// Role :
//   Single zero-permutation premultiplied-alpha shader (1 Vulkan PSO total) faithfully
//   reproducing Shura's fire_slash_ribbon.shader (Mode 0) and fire_particle.shader
//   slash-sprite profile (Mode 1) inside SpellVfx Charter constraints:
//   - Zero [Feature], zero StaticCombo, zero GrabPass/refraction, zero Scene.RenderAttributes.Set.
//   - Mode 0 (g_flMode < 0.5): Slash ribbon using packed 512x512 RGBA
//       R = slash_ribbon_body, G = slash_ribbon_core, B = cloud_dissolve, A = fractal_noise.
//   - Mode 1 (g_flMode >= 0.5): Elongated slash flames using packed 512x512 RGBA
//       R = fire_mask, G = fractal_noise.g, B = fractal_noise.r, A = 255.
//   - Mode 2: procedural Arcane membrane. U across the strip, V along it and TEXCOORD1.y for grazing light.
//   - Mode 3: Corruption liquid strip using the Water height texture and two opposing flows.
//   - All 4 packed channels are decoded sRGB -> linear (pow 2.2) to match Shura's SrgbRead(true).
//   - Core texture is sampled with g_sClamp (matching fire_slash_ribbon.shader:120) so the
//     bright tip streak never wraps onto the opposite blade edge.
//   - Simulated time is passed via TEXCOORD0.w so studio Pause / 0.1x slow-mo freeze distortion.
//
// Passes :
//   Forward only (translucent=true, DoNotCastShadows=true, CullMode=NONE,
//   DepthFunc=GREATER_EQUAL Reverse-Z, DepthWriteEnable=false, SrcBlend=ONE, DstBlend=INV_SRC_ALPHA).
//
// Vertex attributes read (zero C# allocations in OnUpdate / Draw) :
//   POSITION  : world-space corner position
//   TEXCOORD0 : Ribbon = (u, v, fade, simTime) | Flame = (u, v, particleAlpha, simTime)
//   TEXCOORD1 : Ribbon = (intensityScale, 0, apparentSizeFraction, viewDepth)
//               Flame  = (noiseScale, lifetimeFade, apparentSizeFraction, viewDepth)
//
// Invariants :
//   - Protect pow() with max( x, 1e-4 ) to avoid NaN black squares under HDR Bloom.
//   - Interpolate palette endpoints in perceptual sRGB space then convert to linear.
//   - Keep CameraFadeNear, ApparentSizeFade, and soft depth fade (sbox/classes/depth.slangh).
//   - Output float4(radiance, 0.0) (pure additive premultiplied, zero dark halo).

#include "sbox/pass.slangh"

Mode( Forward );

#define CUSTOM_MATERIAL_INPUTS
#include "sbox/shared.slangh"

struct VertexInput
{
	float3 Position : POSITION < Semantic( PosXyz ); >;
	float4 UvFadeVar : TEXCOORD0 < Semantic( LowPrecisionUv ); >;
	float4 ExtraData : TEXCOORD1 < Semantic( LowPrecisionUv1 ); >;
};

struct PixelInput
{
	float4 UvFadeVar : TEXCOORD0;
	float4 ExtraData : TEXCOORD1;
	float4 Position : SV_Position;
};

#if ( PROGRAM == VFX_PROGRAM_VS )
[shader( "vertex" )] PixelInput MainVs( VertexInput input )
{
	PixelInput output;
	output.Position = Position3WsToPs( input.Position );
	output.UvFadeVar = input.UvFadeVar;
	output.ExtraData = input.ExtraData;
	return output;
}
#endif // VS

#if ( PROGRAM == VFX_PROGRAM_PS )
#include "sbox/classes/depth.slangh"

BoolAttribute( translucent, true );
BoolAttribute( DoNotCastShadows, true );
RenderState( CullMode, NONE );
RenderState( DepthEnable, true );
RenderState( DepthFunc, GREATER_EQUAL );
RenderState( DepthWriteEnable, false );
RenderState( BlendEnable, true );
RenderState( SrcBlend, ONE );
RenderState( DstBlend, INV_SRC_ALPHA );

CreateInputTexture2D( TexturePacked, Linear, 8, "", "_packed", "Textures,10/10", Default( 1 ) );
Texture2D g_tPacked < Channel( RGBA, Box( TexturePacked ), Linear ); OutputFormat( BC7 ); SrgbRead( false ); >;
SamplerState g_sWrap < Filter( BILINEAR ); AddressU( WRAP ); AddressV( WRAP ); >;
SamplerState g_sClamp < Filter( BILINEAR ); AddressU( CLAMP ); AddressV( CLAMP ); >;

// 0 = SlashRibbon, 1 = SlashFlame, 2 = ArcaneMembrane (uniform float, zero PSO permutations)
float g_flMode < Default( 0.0 ); Range( 0, 3 ); UiGroup( "Mode,5/10" ); >;

// Shared HDR & emission controls
float g_flEmissionIntensity < Default( 1.0 ); Range( 0, 50 ); UiGroup( "Emission,20/10" ); >;
float g_flHdrKnee < Default( 1.0 ); Range( 0.1, 8.0 ); UiGroup( "Emission,20/20" ); >;
float g_flHdrShoulder < Default( 5.0 ); Range( 0.1, 16.0 ); UiGroup( "Emission,20/30" ); >;
float g_flOpacityGain < Default( 72.0 ); Range( 0, 200 ); UiGroup( "Emission,20/40" ); >;

// Ribbon parameters (Mode 0) — Shura ratios after g_flEmissionScale = 0.02
float g_flCoreIntensity < Default( 26.66 ); Range( 0, 100 ); UiGroup( "Ribbon,25/10" ); >;
float g_flBodyGain < Default( 52.32 ); Range( 0, 100 ); UiGroup( "Ribbon,25/20" ); >;
float2 g_vDistortionTiling < Default2( 4, 2 ); UiGroup( "Ribbon,25/30" ); >;
float2 g_vDistortionSpeed < Default2( 5.825813, 1.0 ); UiGroup( "Ribbon,25/40" ); >;
float2 g_vNoiseScale < Default2( 2, 2 ); UiGroup( "Ribbon,25/50" ); >;

// Shared / Flame parameters (Mode 1)
float g_flDistortion < Default( 0.441333 ); Range( 0, 1 ); UiGroup( "Flame,28/10" ); >;
float g_flScroll < Default( 0.920214 ); Range( 0, 5 ); UiGroup( "Flame,28/20" ); >;
float g_flWrapMask < Default( 1.0 ); Range( 0, 1 ); UiGroup( "Flame,28/30" ); >;
float g_flEmissionMaskPower < Default( 1.0 ); Range( 0.25, 2.5 ); UiGroup( "Flame,28/40" ); >;
float g_flPaletteMaskPower < Default( 0.5 ); Range( 0.125, 1.5 ); UiGroup( "Flame,28/50" ); >;

// Exact Shura linear fire_palette.hlsl endpoints (zero sRGB mismatch)
float3 g_vLowColor < Default3( 1.0, 0.0445, 0.0 ); UiType( Color ); UiGroup( "Palette,30/10" ); >;
float3 g_vCoreColor < Default3( 1.0, 0.905, 0.506 ); UiType( Color ); UiGroup( "Palette,30/20" ); >;
float g_flCoreStart < Default( 0.35 ); Range( 0, 1 ); UiGroup( "Palette,30/30" ); >;
float g_flCoreEnd < Default( 0.9987438 ); Range( 0, 1 ); UiGroup( "Palette,30/40" ); >;

// Camera & depth guardrails (Charter §1)
float g_flCameraFadeNear < Default( 28.0 ); Range( 0, 256 ); UiGroup( "Camera Fade,40/10" ); >;
float g_flApparentSizeFadeMin < Default( 0.45 ); Range( 0.01, 2.0 ); UiGroup( "Camera Fade,40/20" ); >;
float g_flApparentSizeFadeMax < Default( 0.85 ); Range( 0.02, 4.0 ); UiGroup( "Camera Fade,40/30" ); >;
float g_flSoftDepthRangeCm < Default( 35.0 ); Range( 0, 200 ); UiGroup( "Camera Fade,40/40" ); >;

float SrgbToLin( float c )
{
	return pow( max( c, 1e-4 ), 2.2 );
}

float2 SrgbToLin( float2 c )
{
	return pow( max( c, 1e-4 ), 2.2 );
}

float SoftKneeHdr( float energy, float knee, float shoulder )
{
	float excess = max( 0.0, energy - knee );
	return clamp( energy, 0.0, knee ) + shoulder * excess / ( shoulder + excess );
}

float3 PaletteTint( float signal )
{
	float blend = saturate( ( signal - g_flCoreStart ) / max( 1e-4, g_flCoreEnd - g_flCoreStart ) );
	float3 lowSrgb = pow( max( g_vLowColor, 1e-4 ), 1.0 / 2.2 );
	float3 coreSrgb = pow( max( g_vCoreColor, 1e-4 ), 1.0 / 2.2 );
	return pow( max( lerp( lowSrgb, coreSrgb, blend ), 1e-4 ), 2.2 );
}

[shader( "pixel" )] float4 MainPs( PixelInput input ) : SV_Target0
{
	float2 uv = input.UvFadeVar.xy;
	float simTime = input.UvFadeVar.w >= 0.0 ? input.UvFadeVar.w : g_flTime;
	float apparentFraction = input.ExtraData.z;
	float viewDepth = input.ExtraData.w;

	float cameraFade = g_flCameraFadeNear > 0.001
		? smoothstep( g_flCameraFadeNear * 0.25, g_flCameraFadeNear, viewDepth )
		: 1.0;
	float apparentFade = 1.0 - smoothstep(
		g_flApparentSizeFadeMin,
		max( g_flApparentSizeFadeMax, g_flApparentSizeFadeMin + 0.001 ),
		apparentFraction );

	float softDepth = 1.0;
	if ( g_flSoftDepthRangeCm > 0.01 )
	{
		float sceneDepth = Depth::GetNormalized( input.Position.xy );
		if ( sceneDepth > 0.0 )
		{
			float diff = Depth::Linearize( sceneDepth ) - Depth::Linearize( Depth::Normalize( input.Position.z ) );
			softDepth = saturate( diff * 2.54 / g_flSoftDepthRangeCm );
		}
	}

	float guard = cameraFade * apparentFade * softDepth;

	if ( g_flMode > 2.5 )
	{
		float swell = g_tPacked.Sample( g_sWrap, uv * float2( 1.6, 0.48 ) - simTime * float2( 0.055, 0.18 ) ).r;
		float returning = g_tPacked.Sample( g_sWrap, uv * float2( 2.7, 0.87 ) + simTime * float2( 0.09, 0.12 ) ).r;
		float across = abs( uv.x - 0.5 - (swell - returning) * 0.13 );
		float body = 1.0 - smoothstep( 0.24, 0.48, across );
		float surface = swell * 0.68 + returning * 0.32;
		float filterWidth = min( fwidth( surface ), 0.12 );
		float crest = smoothstep( 0.46 - filterWidth, 0.70 + filterWidth, surface );
		float violet = smoothstep( 0.56, 0.76, returning ) * (1.0 - smoothstep( 0.19, 0.37, across ));
		float green = smoothstep( 0.28, 0.38, across ) * (1.0 - smoothstep( 0.39, 0.48, across ));
		green *= smoothstep( 0.37, 0.64, swell );
		float grazing = smoothstep( 0.44, 0.94, input.ExtraData.y );
		float alpha = saturate( body * input.UvFadeVar.z * guard * (0.61 + crest * 0.27) );
		float3 color = PaletteTint( 0.12 + crest * 0.75 );
		color += float3( 0.28, 0.067, 0.37 ) * violet;
		color = lerp( color, float3( 0.23, 0.47, 0.15 ), green * 0.82 );
		return float4( color * (alpha * g_flEmissionIntensity * (0.78 + grazing * crest * 0.62)), alpha );
	}

	if ( g_flMode > 1.5 )
	{
		float phase = uv.y * 5.3 - simTime * 5.8;
		float trace = sin( phase ) * 0.15 + sin( phase * 1.71 + uv.x * 5.0 ) * 0.075;
		float across = uv.x - 0.5;
		float edgeFade = 1.0 - smoothstep( 0.27, 0.50, abs( across ) );
		float ridgeDistance = abs( across - trace );
		float filterWidth = min( fwidth( ridgeDistance ), 0.14 );
		float crest = 1.0 - smoothstep( 0.055, 0.17 + filterWidth, ridgeDistance );
		float sheet = 1.0 - smoothstep( 0.06, 0.39, ridgeDistance );
		float glint = smoothstep( 0.49, 0.97, input.ExtraData.y );
		float pulse = smoothstep( 0.24, 0.94, sin( uv.y * 3.4 - simTime * 9.0 + crest * 0.42 ) );
		float signal = saturate( (0.12 + sheet * 0.32 + crest * 0.48) * edgeFade * input.UvFadeVar.z * guard );
		float energy = signal * g_flEmissionIntensity * (0.62 + sheet * 0.51 + crest * (0.78 + glint * 0.80 + pulse * 1.24));
		float3 color = PaletteTint( max( sheet * 0.55, crest ) );
		return float4( color * SoftKneeHdr( energy, g_flHdrKnee, g_flHdrShoulder ), signal * 0.48 );
	}

	if ( g_flMode < 0.5 )
	{
		// Mode 0: SlashRibbon (exact port of fire_slash_ribbon.shader minus GrabFrameTexture)
		float fade = input.UvFadeVar.z;
		float intensityScale = max( input.ExtraData.x, 0.0 );
		float2 noiseUv = uv * g_vDistortionTiling + simTime * g_vDistortionSpeed;
		float distortion = SrgbToLin( g_tPacked.Sample( g_sWrap, noiseUv ).b );
		float2 distortedUv = uv + distortion * g_flDistortion;
		float body = SrgbToLin( g_tPacked.Sample( g_sClamp, distortedUv ).r );
		float core = SrgbToLin( g_tPacked.Sample( g_sClamp, distortedUv ).g );
		float noise = SrgbToLin( g_tPacked.Sample( g_sWrap, uv * g_vNoiseScale ).a );
		float bodyRoot = sqrt( max( body, 0.0 ) );
		float opacity = saturate( bodyRoot * g_flOpacityGain ) * saturate( fade ) * guard;
		float energy = ( g_flCoreIntensity * core * core + body * body * g_flBodyGain * noise ) * opacity * g_flEmissionIntensity * intensityScale;
		float3 radiance = PaletteTint( bodyRoot ) * SoftKneeHdr( energy, g_flHdrKnee, g_flHdrShoulder );
		return float4( radiance, 0.0 );
	}
	else
	{
		// Mode 1: SlashFlame (exact port of fire_particle.shader slash-sprite profile)
		float particleAlpha = input.UvFadeVar.z;
		float noiseScale = input.ExtraData.x > 0.01 ? input.ExtraData.x : 0.85;
		float lifetimeFade = input.ExtraData.y;
		float2 noiseUv = uv * noiseScale + float2( 0.0, simTime * g_flScroll );
		float2 noise = SrgbToLin( g_tPacked.Sample( g_sWrap, noiseUv ).gb );
		float2 maskUv = uv + noise * g_flDistortion;
		float fire = SrgbToLin( g_flWrapMask > 0.5
			? g_tPacked.Sample( g_sWrap, maskUv ).r
			: g_tPacked.Sample( g_sClamp, maskUv ).r );
		float emissionMask = fire * noise.y;
		float coverage = saturate( emissionMask * particleAlpha * g_flOpacityGain ) * saturate( lifetimeFade ) * guard;
		float paletteSignal = pow( max( fire, 1e-4 ), g_flPaletteMaskPower );
		float energy = pow( max( emissionMask, 1e-4 ), g_flEmissionMaskPower ) * coverage * g_flEmissionIntensity;
		float3 radiance = PaletteTint( paletteSignal ) * SoftKneeHdr( energy, g_flHdrKnee, g_flHdrShoulder );
		return float4( radiance, 0.0 );
	}
}

#endif // PS
