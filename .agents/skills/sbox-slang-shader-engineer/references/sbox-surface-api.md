# s&box Borealis — Slang Shader API Reference

API reference for Borealis Slang shaders, anchored on direct inspection of `Facepunch/sbox-public` (`game/core/shaders/sbox/*.slang`, `game/core/shaders/*.shader`, `engine/Borealis.Slang`) and updated with official s&box Borealis documentation (Dec 2026).

**Authority rule:** Where this snapshot and the local engine source differ, trust the engine source. Where the compiler rejects something listed here, trust the compiler.

## Verification Status

- **Verified from engine source (`Facepunch/sbox-public`):** `ISurface`, `Evaluate`, `SurfaceInput<V>`, `SurfaceOutput` fields/defaults and static helpers (`LerpBase`, `For`, `FromCommonInputs`), bindless `MaterialTexture2D`/`MaterialTextureCube`, `Rma` field rewrite, `ISurfaceLighting`/`ILayerLighting`, `LightSample`/`LayerLight`/`SurfaceLight`, all hook signatures, `WorldVertexInput`/`VertexSurfaceInput`/`VertexStageInput`/`SurfaceVertex`, global binding attributes (`Engine`, `Attribute`, `Sampler`, `DrawAttribute`), and Vulkan 1.3 / SPIR-V 1.5 target (`SlangRequest.cs`).
- **Confirmed by official Borealis docs & release notes (Dec 2026):** `sbox.surface.v1`, `sbox.pass.v1`, `sbox.post.v1`, `sbox.compute.v1`, hook mutual exclusions, `[ParameterKey]` (`g_` prefix forbidden), `[Feature]` vs `[Specialize]` behavior, built-in sampler names, `Bindless::Get*` wave-uniformity rules, C# `Sandbox.Surfaces.<Struct>`, `Graphics.DrawModelInstancedIndirect`, `CommandList` stages, and vertex-input semantics.
- **Check local source when in doubt:** Exact custom packing attribute spellings (`[Pack]`, `[Channel]`, `[Process]`, `[TextureAttribute]`), render-state struct attributes on `ISurface`, and any additions beyond `v1`.

**Contents:** 1 Contract imports · 2 `ISurface` & hooks · 3 `SurfaceInput` · 4 `SurfaceOutput` · 5 Texture & bindless types · 6 Lighting interfaces · 7 Vertex structs · 8 Attributes · 9 Pass / Post / Compute / Shader Graph APIs · 10 Samplers, Bindless Uniformity & C# Interop

---

## 1. Versioned Contract Imports

```slang
import sbox.surface.v1;   // Materials (3D geometry, standard PBR & unlit)
import sbox.pass.v1;      // Explicit graphics passes & UI shaders
import sbox.post.v1;      // Fullscreen post-process effects
import sbox.compute.v1;   // Compute shaders
```

`sbox.surface.v1` is `module v1; __exported import sbox.surface;`. Always import the versioned `v1` module, never `sbox.surface` directly.

Optional bindless table import for surfaces reading engine-written buffer slots:

```slang
import sbox.material;
```

Exports: `BindlessTexture2D(uint slot)`, `BindlessTextureCube(uint slot)`, `BindlessSampler(uint slot)`, `LoadMaterial<T>(uint offset)` / `LoadMaterial<T>()`, `DrawMaterialOffset()`, `PixelMaterialOffset(uint)`, and `g_MaterialSamplers[2048] : register(s15, space4)`.

Shared helper modules: place `.slang` files alongside `.shader` files (e.g. `Assets/shaders/glow.slang` exporting `public` helpers) and import via `import glow;` beneath the `v1` import.

---

## 2. The `ISurface` Interface & Optional Hooks

```slang
public interface ISurface
{
    associatedtype Varyings;
    void Evaluate( SurfaceInput<Varyings> i, inout SurfaceOutput o );
}
```

- `Evaluate` is the **only required member**.
- Custom varyings: declare `public typealias Varyings = MyVaryings;` **inside** the surface struct (`MyVaryings` must be a `public struct` with `public` fields). Fields without semantics initialize to `0`; fields with explicit semantics (e.g. `public float4 Paint : COLOR0;`) pull mesh vertex streams.
- Without custom varyings, the engine inserts `typealias Varyings = NoVaryings;`, so plain `SurfaceInput` is valid in any hook. Never mix `SurfaceInput` and `SurfaceInput<Varyings>` in the same struct.
- Optional hooks are discovered by name and validated against their exact C# signatures.

### Optional Hook Signatures & Rules

| Hook | Exact Signature | Execution & Constraints |
|---|---|---|
| `Displace` | `public float3 Displace(VertexSurfaceInput v)` | Object space, **before** skinning/transform. Returns offset added to `Position` *(per engine source; some web docs phrase it as local position—confirm in `surface.slang` if behavior diverges)*. Forbidden with `BuildVertex`. |
| `Vertex` | `public void Vertex(inout WorldVertexInput v, inout Varyings values)` | World space, **after** transform/skinning (and after `Displace`). Modifies `Position`, `Normal`, tangents; writes `Varyings`. Forbidden with `BuildVertex`. |
| `BuildVertex` | `public SurfaceVertex BuildVertex(VertexInput v, VertexStageInput s, out Varyings varyings)` | Replaces standard vertex stage (`typealias VertexInput`). Must write every `out` field. **Forbids `Displace`, `Vertex`, and `ShadowOpacity`.** |
| `ShadowOpacity` | `public float ShadowOpacity(SurfaceInput<Varyings> i)` | Shadow passes only; returns opacity blocking shadow rays for translucent casters. Forbidden with `BuildVertex`. |
| `Light` | `public float3 Light(SurfaceOutput o, SurfaceInput<Varyings> i, LightSample light)` | Per-light additive contribution (**includes sun**). Multiply by `light.Attenuation * light.Visibility`. **Forbids `SunLight`, `Shade`, `ShadeLayers`.** |
| `SunLight` | `public float3 SunLight(SurfaceOutput m, SurfaceInput<Varyings> i, LightSample light)` | Additive contribution for directional sun only. **Forbids `Light`, `Shade`, `ShadeLayers`.** |
| `Composite` | `public float4 Composite(float4 shaded, SurfaceOutput m, SurfaceInput<Varyings> i)` | Forward pass after lighting; returns final RGBA (ignored in depth passes). **Forbids `Shade`, `ShadeLayers`.** |
| `Shade` | `public float4 Shade<L : ISurfaceLighting>(SurfaceInput<Varyings> i, L lighting, inout SurfaceOutput o)` | Replaces forward lighting; must apply fog itself. Call/rely on `Evaluate` for depth pass parity. **Forbids `Light`, `SunLight`, `Composite`, `ShadeLayers`.** |
| `ShadeLayers` | `public float3 ShadeLayers<L : ILayerLighting>(SurfaceInput<Varyings> i, L lighting, inout SurfaceOutput o)` | Replaces forward lighting via `lighting.Light(layer)`; engine applies fog. Each `Light(layer)` runs a full light loop. **Forbids `Light`, `SunLight`, `Composite`, `Shade`.** |

---

## 3. `SurfaceInput<V = NoVaryings>`

All fields are `public`. Built by the engine from interpolants.

| Field | Type | Meaning |
|---|---|---|
| `Position` | `float3` | World space |
| `Normal` | `float3` | World space, geometric; flipped toward viewer on back faces (tangents are not) |
| `TangentU` / `TangentV` | `float3` | World space tangent basis |
| `Uv` / `Uv2` | `float2` | Primary UV; secondary UV (`0` if not streamed) |
| `VertexTint` | `float4` | Per-draw tint and alpha (instance color/fade), **not** mesh vertex color |
| `Camera` | `float3` | Camera world position |
| `Time` | `float` | View time in seconds |
| `ScreenPosition` | `float4` | `SV_Position` (pixel coordinates) |
| `ScreenUv` | `float2` | Normalized viewport UV (`0..1`) |
| `View` | `float3` | World unit vector pointing **toward the camera** |
| `ViewDistance` | `float` | Distance to main-view camera (consistent in shadow views for distance fades) |
| `FaceNormal` | `float3` | Flat triangle normal in world space (from derivatives) |
| `AlphaReference` | `float` | Material alpha-test cutoff |
| `UvDdx` / `UvDdy` | `float2` | `Uv` screen gradients captured in uniform control flow |
| `Gradients` | `bool` | True where hardware derivatives are unavailable (inside light loops): `Sample` falls back to `UvDdx`/`UvDdy` |
| `Varyings` | `V` | Surface's custom interpolants |
| `VaryingsDdx` / `VaryingsDdy` | `V` | Screen gradients of `Varyings` in uniform control flow (`0` for integer fields) |
| `FrontFace` | `bool` | True on front faces (relevant for `[TwoSided]` materials) |
| `PositionFromOrigin` | `float3` | World offset from lighting origin (main-view camera, even in shadow views) |
| `CameraDirection` | `float3` | Camera forward vector (world) |
| `Orthographic` | `bool` | True if view projection is orthographic (parallel rays along `CameraDirection`) |
| `WorldToProjection` | `float4x4` | World-to-clip matrix |
| `ScenePosition` | `float3` | World position where view ray hits opaque scene behind pixel (from depth buffer) |
| `FrameBufferUvScale` | `float2` | Maps `ScreenUv` to frame-buffer copy UV |
| `Skybox` | `bool` | True inside 3D skybox view (world reprojection disabled) |
| `ToneMapScale` | `float` | Current exposure multiplier |
| `ViewportSize` / `ViewportOffset` | `float2` | Viewport size and origin in render-target pixels |
| `DepthRange` | `float2` | Viewport depth min/max |
| `NearPlane` / `FarPlane` | `float` | Clip planes in world units (inches) |
| `ProjectionToView` | `float4x4` | Inverse projection matrix |
| `SunDirection` | `float3` | World direction the sun's light **travels** (toward scene; front diffuse = `dot(n, -i.SunDirection)`) |
| `SunColor` | `float3` | Sun color (`0` when view has no sun) |

### `SurfaceInput` Methods
- `float4 Sample(MaterialTexture2D tex, float2 uv [, SamplerState s])`
- `float4 Sample(MaterialTextureCube tex, float3 dir [, SamplerState s])`
- `float4 SampleGrad(MaterialTexture2D tex, float2 uv, float2 ddx, float2 ddy [, SamplerState s])`
- `float4 SampleGrad(MaterialTextureCube tex, float3 dir, float3 ddx, float3 ddy [, SamplerState s])`
- `float4 SampleLevel(MaterialTexture2D tex, float2 uv, float level [, SamplerState s])`
- `float4 SampleLevel(MaterialTextureCube tex, float3 dir, float level [, SamplerState s])`
- `float MipLevel(MaterialTexture2D tex)`
- `float3 ToWorld(float3 tangentNormal)`
- `float3 NormalFromMap(float3 texel)` — decodes OpenGL `+Y` normal map texel and transforms to world space.
- `float3 NormalFromHemiOctahedron(float2 texel)` — decodes hemi-octahedral normal to world space.

---

## 4. `SurfaceOutput`

Pre-initialized before `Evaluate` with the defaults below, `Normal = i.Normal`, and `AlphaTestReference = i.AlphaReference`. Assign only what your material controls.

| Field | Type | Default | Meaning |
|---|---|---|---|
| `Albedo` | `float3` | `1` | Linear RGB base color |
| `Metalness` | `float` | `0` | `0` dielectric, `1` bare metal |
| `Roughness` | `float` | `1` | `0` mirror-smooth, `1` fully rough |
| `Emission` | `float3` | `0` | Self-illumination (values above `1.0` drive HDR bloom) |
| `Normal` | `float3` | `i.Normal` | World-space unit normal (struct raw default `(0,0,1)` overwritten before `Evaluate`) |
| `AmbientOcclusion` | `float` | `1` | Cavity darkening (`0..1`) |
| `Opacity` | `float` | `1` | Cutout / translucency alpha |
| `Transmission` | `float3` | `0` | Transmissive tint |
| `TintMask` | `float` | `1` | Mask controlling tint application |
| `Coverage` | `float` | `1` | Alpha-tested MSAA fractional sample coverage (other passes clip below `0.5`) |
| `AmbientOcclusionDirectDiffuse` | `float` | `0` | AO impact on direct diffuse |
| `AmbientOcclusionDirectSpecular` | `float` | `1` | AO impact on direct specular |
| `AlphaTestReference` | `float` | `0.5` | Alpha test cutoff |
| `AntiAliasedEdgeStrength` | `float` | `1` | Alpha-to-coverage edge sharpening |
| `OpacityUvScale` | `float2` | `1` | UV scale of `[Opacity]` texture for alpha-to-coverage mip compensation |
| `BackfaceTransmission` | `bool` | `false` | Allow rear lights to illuminate `Transmission` |
| `DiffuseScale` / `SpecularScale` | `float` | `1` | Multipliers on diffuse / specular response |
| `Unlit` | `bool` | `false` | Skip lighting; render albedo + emission directly |
| `Specular` | `bool` | `true` | Disable to kill grazing-angle Fresnel reflections |
| `ScreenReflections` | `bool` | `true` | Disable for surfaces absent from depth prepass |
| `Additive` | `bool` | `false` | Additive blending (fog attenuates via transmittance) |
| `Fog` | `bool` | `true` | Enable/disable scene fog |
| `OverlayMode` | `int` | `0` | Multiplying overlay (`0` none, `3` mod2x, `5` multiply, `6` mod-then-add) |
| `SssNormal` | `float3` | `0` | Subsurface scattering normal |
| `SssCurvatureScale` / `SssMask` | `float` | `1` | SSS curvature & mask |
| `SssFalloff` | `MaterialTexture2D` | — | SSS LUT texture |
| `TwoLobeSpecularRatio` | `float` | `0` | Share of secondary specular lobe (e.g. clearcoat) |
| `SecondLobeRoughness` | `float` | `1` | Secondary roughness factor relative to `Roughness` |
| `AmbientOcclusionColorBleed` | `float3` | `1` | Colored AO tint |
| `TransmissiveFalloff` | `float3` | `0` | Transmission falloff |
| `UseBentNormals` | `bool` | `false` | Enable bent normal fields |
| `BentNormal` / `BentDiffuseNormal` | `float3` | `(0,0,1)` | World-space bent normals |

### Static Helpers
- `SurfaceOutput.For<V>(SurfaceInput<V> i)` — creates a fresh `SurfaceOutput` initialized with defaults, geometric normal, and alpha cutoff (ideal for multi-layer blending).
- `SurfaceOutput.LerpBase(SurfaceOutput a, SurfaceOutput b, float amount)` — blends albedo, emission, opacity, tint mask, renormalized normal, roughness, metalness, occlusion, and transmission; flags (`Unlit`, etc.) come from `a`.
- `SurfaceOutput.FromCommonInputs<V>(SurfaceInput<V> i, MaterialTexture2D color, MaterialTexture2D normal, MaterialTexture2D rma, float3 tint)` — standard color + normal + RMA setup in one call.

---

## 5. Material Texture Types (Bindless Slots)

Declare plain `Texture2D`, `TextureCube`, or `Rma` fields on `ISurface`; the engine rewrites them to bindless slot handles (`MaterialTexture2D` / `MaterialTextureCube`) before Slang compilation. Never write `MaterialTexture2D` in your struct fields.

- `Texture2D Normal;` — recognized automatically as a standard linear normal map by name/type (as in `standard.shader`).
- `Rma Rma;` — canonical packed PBR texture type (`R` = Roughness, `G` = Metalness, `B` = AO; `A` optional), rewritten to `MaterialTexture2D` with packing applied.
- `MaterialTexture2D { public uint Slot; }` — methods: `Get()`, `Sample`, `SampleBias`, `SampleLevel`, `SampleGrad`, `Load`, `Size()`.
- `MaterialTextureCube { public uint Slot; }` — adds `IsSet()` (`Slot > 1`; unset slots 0/1 read black rather than sampling a 2D default as cube).
- Always sample material texture fields through `i.Sample*`. Sample `[Engine]` / `[Attribute]` / `[DrawAttribute]` textures directly via `.Sample(...)` / `.SampleLevel(...)`.

---

## 6. Lighting Interfaces (`Shade` / `ShadeLayers`)

### `ILayerLighting`
- `LayerLight Light(LightLayer layer)` — runs a full light-loop traversal for one layer (derivatives captured beforehand so safe inside branches).
- `float3 ScenePosition(float2 pixel)` — world position from depth prepass at pixel.

### `ISurfaceLighting : ILayerLighting`
- `SurfaceLight LightMaterial(SurfaceOutput o)`
- `SurfaceLight LightMaterialWithSpecular(SurfaceOutput o, float3 specularColor)`
- `SurfaceOutput ApplyDecals(SurfaceOutput o)`
- `float4 ScreenReflection(float roughness)` / `float4 ScreenReflection(float2 uv, float roughness)`
- `float3 Environment(float3 normal, float roughness)`
- `bool FogEnabled()`, `float3 Fog(float3 color)`, `float3 VolumetricFog(float3 color)`
- `float4 ProjectPosition(float3 pos)`, `float4 ProjectDirection(float3 dir)`
- `float3 WorldToView(float3 dir)`, `float3 ViewToWorld(float3 dir)`
- `float2 ViewportUv()`

### Lighting Data Structs
- `LightSample`: `float3 Direction` (**toward light**), `float3 Color`, `float Attenuation`, `float Visibility` (`1` = unshadowed), `bool Sun`.
- `LightLayer`: `float3 Normal`, `float3 DiffuseNormal`, `float2 Roughness`, `float3 SpecularColor`, `float DiffuseWrap = 0`, `float DiffuseWrapExponent = 1`, `float3 Offset = 0`, `bool GeometricRoughness = true`, `bool Direct = true`, `bool Indirect = true`.
- `LayerLight`: `float3 Diffuse`, `float3 IndirectDiffuse`, `float3 Specular`, `float3 IndirectSpecular`, `float DiffuseOcclusion`, `float SpecularOcclusion`.
- `SurfaceLight`: same 6 fields + `float DirectDiffuseOcclusion`, `float DirectSpecularOcclusion`, `float3 DiffuseColor`, `float3 SpecularColor`, `float2 Roughness`, and `float3 Color(SurfaceOutput o)` (sum + emission, **before fog**).

---

## 7. Vertex Structs & Semantics

- **`VertexSurfaceInput` (`Displace`, object space before skinning/transform):** `float3 Position`, `float3 Normal`, `float4 MeshColor` (`COLOR0`, defaults `(0,0,0,1)`), `float3 ObjectOrigin` (world), `float3 Wind` (world dir * strength), `float Time`.
- **`WorldVertexInput` (`Vertex`, world space after transform/skinning):** `float3 Position`, `float3 Normal`, `float2 Uv`, `float3 ObjectOrigin`, `float3 Camera`, `float3 Wind`, `float Time`, `MaterialTexture2D BlueNoise`, `float3 ObjectPosition` (pre-skinning object space), `float3 TangentU`, `float3 TangentV`, `float3 ObjectNormal`, `float4 ObjectTangent` (`xyz` = U, `w` = V sign).
- **`VertexStageInput` (`BuildVertex`):** `uint VertexId`, `uint InstanceId`, `uint Instance` (transform slot), `float3x4 ObjectToWorld`, `float3 Camera`, `float3 CameraDirection`, `float3 Wind`, `float Time`.
- **`SurfaceVertex` (`BuildVertex` return; engine projects `Position`):** `float3 Position` (world), `float3 Normal = (0,0,1)`, `float3 TangentU = (1,0,0)`, `float3 TangentV = (0,1,0)`, `float2 Uv = 0`, `float2 Uv2 = 0`, `float4 VertexTint = 1`, `float4 ClipDistance = 1` (use `[ClipDistances(n)]` on struct).

### Custom `VertexInput` (`BuildVertex` only)
Declared inside the surface struct as `public typealias VertexInput = MyVertex;` using standard HLSL register semantics (`POSITION`, `TEXCOORD0`, `COLOR0`, etc.). Key ModelDoc / map compiler semantics (from engine docs): `PosXyz`, `Normal`, `OptionallyCompressedTangentFrame`, `LowPrecisionUv`..`LowPrecisionUv3`, `TangentU_SignV`, `Color`, `BlendWeight`, `BlendIndices`, `VertexPaintBlendParams`, `VertexPaintTintColor`, `PerVertexLighting`, `Curvature`, `InstanceTransformUv`, `MorphIndex`.

---

## 8. Attributes Reference

### Field Attributes (Material Inspector & Compilation)
- `[Group("Name")]` / `[Group("Name", groupOrder, itemOrder)]` — **required to expose a field in the Inspector** (fields without `[Group]` stay hidden).
- `[Subgroup("Name")]` / `[Subgroup("Name", order)]`, `[Order(n)]`
- `[Range(min, max)]` — UI slider bounds only; still `clamp`/`saturate` in shader math if overflow is possible.
- `[Color]`, `[Default value]`, `[Options("a | b | c")]`
- `[Srgb]` / `[Srgb(false)]`, `[Opacity]`
- `[Feature]` / `[Feature("name")]` — bool/int toggle (`UseDetail` serializes as `F_USE_DETAIL`). **Dynamic branch in `sbox.surface.v1`; static pipeline variant in `sbox.pass.v1`.** Module-level form: `Feature(F_NAME, 0..N, "Group");`.
- `[Specialize]` — forces Vulkan Specialization Constant variant in `ISurface`; reserve for heavy branches only.
- `[ShowIf(Field)]` / `[When(Field)]` — conditional UI visibility (`ShowIf`) and conditional texture/input inclusion (`When`).
- `[ParameterKey("SavedName")]` — preserves serialized `.vmat` key across field renames. **NEVER prefix with `g_`** (rejected by compiler, PR #12694).
- Render-state field flags: `[AlphaTest]`, `[TwoSided]`, `[Translucent]`, `[DepthWrite]`.
- Legacy/custom texture packing (verify exact usage in `standard.shader`): `[Pack(TextureFormat.X)]`, `[Channel(...)]`, `[TextureAttribute("...")]`, `[Source("...")]`, `[BlendMap(...)]`, `[Input(...)]`, `[InputDefault(...)]`, `[Process(...)]`, `[Suffix(...)]`.

### Global / Module-Level Attributes (Outside `ISurface`)
- `[Engine(EngineResource.X)]` — e.g. `EngineResource.FrameBufferCopy`, `EngineResource.BrdfLookup`.
- `[Attribute("Name")]` — runtime per-draw/renderer attribute set in C# via `renderer.Attributes.Set("Name", val)`.
- `[DrawAttribute("Name")]` — draw attribute binding (recognized by engine; rarely used in built-ins).
- `[Sampler(Filter.X, Address.Y [, anisotropy])]` — custom `SamplerState` (anisotropy `1..16` for `Filter.Anisotropic` only).
- `[Specialized]` (`SpecializedConstant()`).

### Struct-Level Attributes (`ISurface`)
- `[Features(FeatureSet.Sbox)]`, `[VertexLayout(VertexLayout.Standard)]`, `[Stream(Stream.X)]`, `[StreamWhen(Stream.X, Field)]`
- `[AttributeExpression("Name", "F_NAME")]`, `[ShaderFlag("name")]`, `[ShaderFlagOf("name", "expr")]`, `[ShaderFlagIf("name", cond)]`
- `[AlphaTest]`, `[TwoSided]`, `[Translucent]`, `[DepthWrite]`, `[NoDepthWrite]`, `[NoDepthTest]`, `[DepthBias]`, `[Blend(BlendMode.X)]`
- `[Subsurface]`, `[TwoLobeSpecular]`, `[Transmissive]`, `[AmbientOcclusionColorBleed]`, `[DiffuseTwoSided]`
- `[ClipDistances(n)]`

---

## 9. Other Official Borealis Slang v1 APIs *(Docs Dec 2026)*

### Graphics Pass Shader (`import sbox.pass.v1;`)
- Mesh pass: implement `MainVs` (call `ProcessVertex`, transform, call `FinalizeVertex`) and `MainPs` (declare render states on `MainPs`).
- Pass custom interpolants at module scope via `extension PixelInput { float3 GridPosition : TEXCOORD8; }`.
- Opaque depth-writing mesh passes automatically get a depth pass; blended passes route to forward.
- UI pass: omit `MainVs` and accept `UiInput` in `MainPs`.
- *(Note: Legacy-converted shaders and existing Shura pass-modules may use `#include "sbox/pass.slangh"` / `vertex.slangh` / `pixel.slangh`; inspect local headers before editing those.)*

### Post-Process Shader (`import sbox.post.v1;`)
- Implement `public struct MyPost : IPostProcess` with `public float4 Shade(PostInput i)`.
- `PostInput` members: `i.Uv`, `i.Position.xy`, `i.Scene(uv)`, `i.SceneColor(uv)` (clamped bilinear RGB), `i.Depth(uv)` (world units), `i.WorldPosition(uv)`.
- C# component rules: blend camera/volumes with `GetWeighted`, re-assign shader fields every `Render` (attributes clear each frame), early-out without blitting/copying when intensity is `0`, use `WithBackbuffer` when sampling scene or `BlitMode.Simple` when not.

### Compute Shader (`import sbox.compute.v1;`)
- Entry point: `[numthreads(8, 8, 1)] [shader("compute")] void MainCs(uint3 id : SV_DispatchThreadID)`.
- **Mandatory bounds check:** `ComputeShader.Dispatch(w, h, 1)` rounds up to whole thread groups -> call `Result.GetDimensions(w, h); if (id.x >= w || id.y >= h) return;`.
- C# UAV textures require `.WithUAVBinding()`.
- GPU-driven dispatch: `DispatchIndirect` with `GpuBuffer.UsageFlags.IndirectDrawArguments` storing `GpuBuffer.IndirectDispatchArguments` (**group counts**, not thread counts).

### Shader Graph Custom Slang Node
- Single Slang function, no `#define`/`#if` preprocessor directives, parameters and return types restricted to `float`, `float2`, `float3`, `float4`.

---

## 10. Samplers, Bindless Uniformity & C# Interop

### Built-In Samplers (Respect 16-Sampler Hardware Cap)
Reuse engine samplers instead of declaring per-texture `SamplerState`s:
- `g_sAniso` (anisotropic, max 8x)
- `g_sTrilinearWrap`, `g_sTrilinearClamp`
- `g_sBilinearWrap`, `g_sBilinearClamp`
- `g_sPointWrap`, `g_sPointClamp`

### Bindless Uniformity Rules (Slang Wave Validation)
- `Bindless::GetTexture2D(idx)` / `Bindless::GetTexture2DSrgb(idx)`: non-uniform indices handled automatically at all stages.
- `Bindless::GetSampler(idx)`: **uniform wave indices only**. For divergent indices across a wave, you MUST use `Bindless::GetSamplerNonUniform(idx)` (or `NonUniform()`).
- `Bindless::GetRWTexture2D/3D/2DArray(idx)`: compute indices MUST be `dynamic_uniform`.

### C# Bindings, Instancing & CommandList Stages
- **Generated surface wrapper:** `new <ProjectNamespace>.Surfaces.<StructName> { Color = tex, Roughness = 0.2f }` converts to `Material` (`renderer.MaterialOverride = mat;`).
- **Per-instance runtime attribute:** `renderer.Attributes.Set("Flash", 1.0f);` (runtime only, not saved in `.vmat`, reapply if renderer is recreated).
- **GPU-driven instancing:** `Graphics.DrawModelInstanced(model, transforms, attributes)` or `Graphics.DrawModelInstancedIndirect(model, transformBuffer, indirectArgs)` using `Sandbox.Rendering.GpuInstanceTransform` + `DrawIndexedInstancedArguments` (`GpuBuffer.UsageFlags.IndirectDrawArguments`) — feeds standard `GetTransformMatrix()` automatically.
- **`CommandList` stages (pick earliest/minimal):** `AfterDepthPrepass`, `AfterOpaque`, `AfterSkybox`, `AfterTransparent`, `AfterViewmodel`, `BeforePostProcess`, `Tonemapping`, `AfterPostProcess`, `UI`, `AfterUI`. Avoid `EarlyUI` (adds HDR init + composite pass). Only call `Reset()` when commands actually change. Instrument with `commands.ProfileScope(sampler)`.