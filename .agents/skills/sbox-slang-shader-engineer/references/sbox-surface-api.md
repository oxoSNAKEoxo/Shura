# s&box Borealis — Slang Surface API Reference

The API a surface shader may rely on, as extracted from the engine's own sources (reported locations:
`game/core/shaders/sbox/surface.slang`, `material_textures.slang`, `surface/v1.slang`, `material.slang` in the
`Facepunch/sbox-public` repository). The engine's own source is the authority: where this snapshot and the source
differ, trust the source, and where the compiler rejects something listed here, trust the compiler.

## Verification status of this reference

This reference was produced with **direct access to the engine source** (a clone of `Facepunch/sbox-public`), so the
entries below are verified against the actual code, not just the announcement:

- **Verified from source** (`game/core/shaders/sbox/*.slang`, `game/core/shaders/*.shader`, and
  `engine/Borealis.Slang`): the `ISurface` interface and its required `Evaluate` member; the `SurfaceInput` and
  `SurfaceOutput` fields and defaults (including `LerpBase`, `For`, `FromCommonInputs`); the bindless texture types
  (`MaterialTexture2D`/`MaterialTextureCube`); the lighting interfaces (`ISurfaceLighting`, `ILayerLighting`) and the
  `LightSample`/`LayerLight`/`SurfaceLight` fields; the hook signatures (`Evaluate`, `Vertex`, `Displace`,
  `BuildVertex`, `Light`, `SunLight`, `Composite`, `ShadowOpacity`, `Shade`, `ShadeLayers`); the vertex input/return
  structs (`WorldVertexInput`, `VertexSurfaceInput`, `VertexStageInput`, `SurfaceVertex`); the engine's source
  rewriting of surface structs; the `Rma` texture-field type (rewritten to `MaterialTexture2D`); the four global-binding
  attributes (`Engine`, `Attribute`, `Sampler`, `DrawAttribute`); and the compile target SPIR-V 1.5 for Vulkan 1.3
  (`SlangRequest.cs` → `-target spirv -profile spirv_1_5`, and the 26.08.05 release notes raising the minimum Vulkan to 1.3).
- **Confirmed by Facepunch's "Aurora Borealis" announcement (8 Dec 2026)** and consistent with the source: the
  `import sbox.surface.v1;` contract, `struct : ISurface`, `i.Sample(texture, uv)`, the optional hooks and their
  purposes, the `typealias Varyings`/`typealias VertexInput` mechanism, generated C# bindings per shader,
  `Upgrade to Slang` and `.shader.legacy`.
- **From the engine's developer docs** (sbox.game/dev/doc): the vertex-input semantics list and the default vertex
  input struct (Section 7).
- **Still take from the source when in doubt:** the exact attribute spellings a custom-packed normal-map or RMA texture field needs,
  and any field the engine adds in a future contract level. Where this snapshot and the source differ, trust the
  source; where the compiler rejects something listed here, trust the compiler.

Do not write raw `[shader("vertex")]` / `[shader("pixel")]` entry points, `MainVs`/`MainPs`, or
`GpuDrivenVariant(...)` for a material: the engine generates the passes around your surface, and
`GpuDrivenVariant` is engine-internal.

**Contents:** 1 contract import · 2 `ISurface` and the hooks · 3 `SurfaceInput` · 4 `SurfaceOutput` · 5 texture types ·
6 lighting interfaces · 7 vertex structs · 8 attributes

---

## 1. The contract import (always)

```slang
import sbox.surface.v1;
```

`sbox.surface.v1` is `module v1; __exported import sbox.surface;`. It is the **versioned contract level**:
importing it tells the engine which contract your surface was written against and re-exports the whole surface
API (`ISurface`, `SurfaceInput`, `SurfaceOutput`, the vertex input structs, `LightSample`, the lighting
interfaces, the texture helpers). A later contract level is a *beside* module (`sbox.surface.v2`, …) and v1 keeps
its meaning. **Import the `vN` module, not `sbox.surface` directly.**

Optional additional import:

```slang
import sbox.material;   // bindless table by slot, for surfaces that read engine-written buffer slots
```

`material` exports: `BindlessTexture2D(uint slot)`, `BindlessTextureCube(uint slot)`, `BindlessSampler(uint slot)`,
`LoadMaterial<T>(uint offset)` / `LoadMaterial<T>()`, `DrawMaterialOffset()`, `PixelMaterialOffset(uint)`, and the
bindless sampler array `g_MaterialSamplers[2048] : register(s15, space4)`.

---

## 2. The ISurface interface

```slang
public interface ISurface
{
    associatedtype Varyings;
    void Evaluate( SurfaceInput<Varyings> i, inout SurfaceOutput o );
}
```

- `Evaluate` is the **only required member**.
- If the struct names its own varyings — `public typealias Varyings = MyVaryings;` declared **inside** the struct,
  with `MyVaryings` a `public struct` with `public` fields — use `SurfaceInput<Varyings>`.
  Otherwise the default is `NoVaryings` and the signature is `Evaluate(SurfaceInput i, inout SurfaceOutput o)`.
- **Every** hook that takes a `SurfaceInput` uses `SurfaceInput<Varyings>` (the associated type). With no custom
  varyings, `Varyings` is `NoVaryings` (the engine inserts `typealias Varyings = NoVaryings;`), so you may write plain
  `SurfaceInput` in any hook. Do not mix plain and generic forms in one surface.
- The engine finds the optional hooks **by name** on the struct and checks each against its signature.

### Optional hooks (exact signatures)

Every hook that takes a `SurfaceInput` uses the associated type `SurfaceInput<Varyings>` (the C# signature check uses
`SurfaceInput<Varyings>` for all of them — `Light`, `SunLight`, `Composite`, `ShadowOpacity`, `Shade`, `ShadeLayers`
— with no exceptions). `Varyings` defaults to `NoVaryings` (the engine inserts `typealias Varyings = NoVaryings;` when
you declare none), so with no custom varyings you may write plain `SurfaceInput` in any hook.

| Hook | Signature | Purpose |
|------|-----------|---------|
| `Vertex` | `public void Vertex(inout WorldVertexInput v, inout Varyings values)` | Move vertices in **world** space (after engine transform/skinning); set varyings. |
| `Displace` | `public float3 Displace(VertexSurfaceInput v)` | Object-space vertex displacement (return the displacement to add). |
| `BuildVertex` | `public SurfaceVertex BuildVertex(VertexInput v, VertexStageInput s, out Varyings varyings)` | Full vertex control; return where the vertex is + the engine interpolants. |
| `Light` | `public float3 Light(SurfaceOutput o, SurfaceInput<Varyings> i, LightSample light)` | Add your own light, on top of normal lighting, **for every light** (return the extra contribution only; multiply by `light.Attenuation * light.Visibility`). |
| `SunLight` | `public float3 SunLight(SurfaceOutput m, SurfaceInput<Varyings> i, LightSample light)` | Add your own **sun/directional** light only. |
| `Composite` | `public float4 Composite(float4 shaded, SurfaceOutput m, SurfaceInput<Varyings> i)` | Work on the lit colour after lighting. |
| `ShadowOpacity` | `public float ShadowOpacity(SurfaceInput<Varyings> i)` | Let translucent things cast shadows (returns shadow opacity). |
| `ShadeLayers` | `public float3 ShadeLayers<L : ILayerLighting>(SurfaceInput<Varyings> i, L lighting, inout SurfaceOutput o)` | Light the surface's own layers via the engine's layer-lighting service. |
| `Shade` | `public float4 Shade<L : ISurfaceLighting>(SurfaceInput<Varyings> i, L lighting, inout SurfaceOutput o)` | Do **all** the lighting yourself; return the final colour. |

Notes:
- `Light`/`SunLight` are called per-light in a loop; derivatives are captured before branching so they can run inside branches.
- `Shade`/`ShadeLayers` are generic over a lighting interface. Use `ISurfaceLighting` for the full service (`Shade`) or `ILayerLighting` for per-layer lighting (`ShadeLayers`).
- If you define `Vertex` or `Displace` or `BuildVertex`, the engine knows the vertex stage moves (the `keepsVertices` flag).

---

## 3. SurfaceInput (what Evaluate is evaluated at)

`public struct SurfaceInput<V = NoVaryings>` — the engine builds this from interpolants. Read textures through
`Sample`, `SampleGrad`, `SampleLevel` so divergent light loops can supply gradients.

Fields (all `public`):

| Field | Type | Meaning |
|-------|------|---------|
| `Position` | `float3` | world |
| `Normal` | `float3` | world, geometric; turned to the viewer on a back face (tangents aren't) |
| `TangentU` | `float3` | world |
| `TangentV` | `float3` | world |
| `Uv` | `float2` | |
| `Uv2` | `float2` | second uv set where streamed; else zero |
| `VertexTint` | `float4` | the draw's tint and alpha (an instance's colour and fade), not the mesh's vertex colour |
| `Camera` | `float3` | camera world position |
| `Time` | `float` | view time, seconds |
| `ScreenPosition` | `float4` | SV_Position |
| `ScreenUv` | `float2` | ScreenPosition.xy over the viewport: 0..1 across the view |
| `View` | `float3` | world, towards the camera |
| `ViewDistance` | `float` | to the main view's camera (in its shadow views too, so distance fades agree) |
| `FaceNormal` | `float3` | world, the triangle's own (flat), from derivatives |
| `AlphaReference` | `float` | the alpha test's cutoff (the material's) |
| `UvDdx` / `UvDdy` | `float2` | Uv's screen gradients, taken in uniform control flow |
| `Gradients` | `bool` | no hardware derivatives here (Light's loop): Sample reads Uv with UvDdx/UvDdy |
| `Varyings` | `V` | the surface's own interpolants (its Varyings) |
| `VaryingsDdx` / `VaryingsDdy` | `V` | their screen gradients in uniform control flow (zero for integer fields) |
| `FrontFace` | `bool` | the pixel is on a front face (only two-sided materials draw back faces) |
| `PositionFromOrigin` | `float3` | world, from the lighting origin (main-view camera, in shadow views too); ViewDistance is its length |
| `CameraDirection` | `float3` | world, the camera's forward |
| `Orthographic` | `bool` | the view's projection is orthographic: view rays are parallel, along CameraDirection |
| `WorldToProjection` | `float4x4` | world to clip space; a direction (w 0) relative to the camera projects as a point relative to it |
| `ScenePosition` | `float3` | world: where the view ray through the pixel meets the opaque scene behind it (depth buffer) |
| `FrameBufferUvScale` | `float2` | ScreenUv to the frame-buffer copy's uv (it may be larger than the view) |
| `Skybox` | `bool` | True in the 3D skybox view, where world reprojection does not apply |
| `ToneMapScale` | `float` | the view's tone map scalar (what the frame's exposure multiplies by) |
| `ViewportSize` | `float2` | the view's size in pixels |
| `ViewportOffset` | `float2` | where the view starts in its render target, in pixels |
| `DepthRange` | `float2` | the viewport's depth range (min and max) |
| `NearPlane` / `FarPlane` | `float` | the view's near and far planes, in world units |
| `ProjectionToView` | `float4x4` | clip space to view space (the inverse projection) |
| `SunDirection` | `float3` | world: the way the sun's light travels (towards the scene) |
| `SunColor` | `float3` | the sun's colour, black where the view has no sun |

Methods on `SurfaceInput`:
- `float4 Sample(MaterialTexture2D texture, float2 uv)` — texture at uv (uses `g_MaterialFiltering`; in no-hardware-derivative contexts reads with UvDdx/UvDdy).
- `float4 Sample(MaterialTexture2D texture, float2 uv, SamplerState filtering)`
- `float4 Sample(MaterialTextureCube texture, float3 direction)` / `(…, SamplerState)`
- `float4 SampleGrad(MaterialTexture2D texture, float2 uv, float2 ddx, float2 ddy)` / `(+ SamplerState)`
- `float4 SampleGrad(MaterialTextureCube texture, float3 direction, float3 ddx, float3 ddy)` / `(+ SamplerState)`
- `float4 SampleLevel(MaterialTexture2D texture, float2 uv, float level)` / `(+ SamplerState)` — a blurred read (e.g. skin's diffuse normal).
- `float4 SampleLevel(MaterialTextureCube texture, float3 direction, float level)` / `(+ SamplerState)`
- `float MipLevel(MaterialTexture2D texture)` — the mip level a texture is read at, at the mesh's uv.
- `float3 ToWorld(float3 tangentNormal)` — tangent-space normal to world space.
- `float3 NormalFromMap(float3 texel)` — normal map texel to world space (DecodeNormal + y-flip TransformNormal).
- `float3 NormalFromHemiOctahedron(float2 texel)` — decode a hemi-octahedral normal and transform to world space.

---

## 4. SurfaceOutput (what Evaluate fills)

The engine initialises it before `Evaluate` runs: the defaults below, `Normal` = the geometric normal,
`AlphaTestReference` = the material's cutoff. Set only the fields your material controls.

Fields (all `public`), with the engine's defaults:

| Field | Type | Default | Meaning |
|-------|------|---------|---------|
| `Albedo` | `float3` | `1` | |
| `Metalness` | `float` | `0` | |
| `Roughness` | `float` | `1` | |
| `Emission` | `float3` | `0` | |
| `Normal` | `float3` | `(0,0,1)` (raw struct default; the engine overwrites it with the geometric world normal before `Evaluate`) | world space |
| `AmbientOcclusion` | `float` | `1` | |
| `Opacity` | `float` | `1` | |
| `Transmission` | `float3` | `0` | |
| `TintMask` | `float` | `1` | |
| `Coverage` | `float` | `1` | alpha-tested MSAA passes use it for fractional sample coverage; other passes clip below 0.5 |
| `AmbientOcclusionDirectDiffuse` | `float` | `0` | how much occlusion darkens direct diffuse light |
| `AmbientOcclusionDirectSpecular` | `float` | `1` | how much occlusion darkens direct specular light |
| `AlphaTestReference` | `float` | `0.5` | alpha test's cutoff and edge strength |
| `AntiAliasedEdgeStrength` | `float` | `1` | |
| `OpacityUvScale` | `float2` | `1` | scale of the uv the [Opacity] texture is sampled at (for alpha-to-coverage mip compensation) |
| `BackfaceTransmission` | `bool` | `false` | whether lights behind the surface light its Transmission |
| `DiffuseScale` | `float` | `1` | factor on diffuse colour the lighting uses |
| `SpecularScale` | `float` | `1` | factor on specular colour the lighting uses |
| `Unlit` | `bool` | `false` | drawn as its diffuse colour and emission, unlit |
| `Specular` | `bool` | `true` | disable to remove grazing-angle Fresnel reflections (which persist even with zero specular colour) |
| `ScreenReflections` | `bool` | `true` | off for a surface the depth prepass doesn't hold |
| `Additive` | `bool` | `false` | blended additively: fog thins it, its alpha by the fog's transmittance |
| `Fog` | `bool` | `true` | |
| `OverlayMode` | `int` | `0` | multiplying overlay (static_overlay blend modes 3 mod2x, 5 multiply, 6 mod-then-add; 0 none) |
| `SssNormal` | `float3` | `0` | subsurface scattering normal (lit with) |
| `SssCurvatureScale` | `float` | `1` | |
| `SssMask` | `float` | `1` | |
| `SssFalloff` | `MaterialTexture2D` | — | the lookup the scattering is lit through |
| `TwoLobeSpecularRatio` | `float` | `0` | second specular lobe's share |
| `SecondLobeRoughness` | `float` | `1` | as a factor of Roughness |
| `AmbientOcclusionColorBleed` | `float3` | `1` | |
| `TransmissiveFalloff` | `float3` | `0` | how Transmission falls off |
| `UseBentNormals` | `bool` | `false` | |
| `BentNormal` | `float3` | `(0,0,1)` | |
| `BentDiffuseNormal` | `float3` | `(0,0,1)` | |

Static methods:
- `SurfaceOutput LerpBase(SurfaceOutput a, SurfaceOutput b, float amount)` — blends base properties (albedo, emission, opacity, tint mask, normal renormalized, roughness, metalness, occlusion, transmission); everything else is a's.
- `static SurfaceOutput For<V>(SurfaceInput<V> i)` — the defaults, the geometric normal and the material's alpha cutoff.
- `static SurfaceOutput FromCommonInputs<V>(SurfaceInput<V> i, MaterialTexture2D color, MaterialTexture2D normal, MaterialTexture2D rma, float3 tint)` — the common inputs: albedo and opacity (tinted by tint + vertex tint), normal map with tint mask, roughness/metalness/occlusion/transmission.

---

## 5. Texture types (bindless slots)

In a surface struct you write plain `Texture2D` / `TextureCube` fields; the engine rewrites them to the bindless slot
types `MaterialTexture2D` / `MaterialTextureCube` (a struct of descriptors can't be loaded from a buffer, so a material
record can only hold slots). You therefore write `Texture2D Color;` — not `MaterialTexture2D Color;` — and read it with
`i.Sample(Color, uv)` either way. `sbox.surface` exports this module; the record and slot helpers are in
`sbox.material`.

The engine also accepts a field of type `Rma` — the packed roughness/metalness/alpha texture type (not a standard Slang
struct; the engine rewrites it to `MaterialTexture2D` and applies packing before compilation — e.g. `[Group("Material",
10)] Rma Rma;` in `foliage.shader`, `glass.shader`, `water_simple.shader`). A standard normal map is a plain `Texture2D Normal;`
field; the engine identifies it by its name and type (see `standard.shader`).

- `MaterialTexture2D { public uint Slot; }` with `Get()`, `Sample`, `SampleBias`, `SampleLevel`, `SampleGrad`, `Load`, `Size()`.
- `MaterialTextureCube { public uint Slot; }` with `IsSet()` (`Slot > 1`), `Get()`, `Sample`, `SampleBias`, `SampleLevel`, `SampleGrad`, `Size()`. A field nothing set (slot 0 or 1, which hold the table's 2D default) reads **black** rather than a 2D view as a cube.

Reading material texture fields: use `i.Sample(field, uv)` / `i.SampleGrad` / `i.SampleLevel`.
Engine/attribute-bound textures (`[Engine(...)]` / `[Attribute(...)]` / `[DrawAttribute(...)]`) are real texture handles and can be sampled
directly (`.Sample(...)`, `.SampleLevel(...)`).

---

## 6. Lighting interfaces (for Shade / ShadeLayers)

`public interface ILayerLighting`:
- `LayerLight Light(LightLayer layer)` — light one layer using the surface's lighting capabilities. Derivatives are
  captured before branching, so `Light` can run inside a branch. Each call is a light-loop traversal of its own.
- `float3 ScenePosition(float2 pixel)` — where the opaque scene is at a pixel (from the depth prepass), world space.

`public interface ISurfaceLighting : ILayerLighting` (adds):
- `SurfaceLight LightMaterial(SurfaceOutput o)` — every light, the environment and the probes on an output, as the standard shading model lights it.
- `SurfaceLight LightMaterialWithSpecular(SurfaceOutput o, float3 specularColor)` — same, but with a specular colour of the surface's own instead of the one from albedo and metalness.
- `SurfaceOutput ApplyDecals(SurfaceOutput o)` — apply the pixel's decals to colour, normal, roughness and emission before lighting.
- `float4 ScreenReflection(float roughness)` / `float4 ScreenReflection(float2 uv, float roughness)` — screen-space reflections at the pixel (or a 0..1 viewport uv of its own).
- `float3 Environment(float3 normal, float roughness)` — the environment (probes, sky) reflected about a normal at a roughness, before any specular colour.
- `bool FogEnabled()`; `float3 Fog(float3 color)`; `float3 VolumetricFog(float3 color)`.
- `float4 ProjectPosition(float3 position)`; `float4 ProjectDirection(float3 direction)`; `float3 WorldToView(float3 direction)`; `float3 ViewToWorld(float3 direction)`.
- `float2 ViewportUv()` — the pixel's 0..1 position in the view's viewport.

`LightSample` (what Light/SunLight get):
- `float3 Direction` (towards the light: `dot(normal, Direction) > 0` is front-lit, `-dot` is lit from behind), `float3 Color` (with modulators), `float Attenuation` (distance and cone falloff), `float Visibility` (shadow: 1 unshadowed), `bool Sun`.

`LightLayer` (what ShadeLayers uses to ask the engine to light a layer):
- `float3 Normal`, `float3 DiffuseNormal`, `float2 Roughness`, `float3 SpecularColor`, `float DiffuseWrap = 0`, `float DiffuseWrapExponent = 1`, `float3 Offset = 0`, `bool GeometricRoughness = true`, `bool Direct = true`, `bool Indirect = true`.

`LayerLight` (what a layer receives):
- `float3 Diffuse`, `float3 IndirectDiffuse`, `float3 Specular`, `float3 IndirectSpecular`, `float DiffuseOcclusion`, `float SpecularOcclusion`.

`SurfaceLight` (the engine's lighting at the pixel for an output, standard shading model):
- `float3 Diffuse`, `float3 IndirectDiffuse`, `float3 Specular`, `float3 IndirectSpecular`, `float3 DiffuseOcclusion`, `float3 SpecularOcclusion`, `float DirectDiffuseOcclusion`, `float DirectSpecularOcclusion`, `float3 DiffuseColor`, `float3 SpecularColor`, `float2 Roughness`.
- `float3 Color(SurfaceOutput o)` — the standard shading model's sum of these with the output's emission, before fog.

---

## 7. Vertex input/return structs

`VertexInput` (the first parameter of `BuildVertex`) is declared **inside the surface struct** as
`public typealias VertexInput = MyVertex;`, where `MyVertex` is a struct with register assignments. The engine's
`ModelDoc` compiles vertex data into those registers/semantics, so a custom `VertexInput` only makes sense when you
override `BuildVertex`. In the Slang surface format you use register assignments (no `< Semantic(...) >`):

```slang
public typealias VertexInput = MyVertex;
struct MyVertex {
    float3 Position : POSITION;   // object-space position
    float2 Cell : TEXCOORD0;      // UV0
}
```

The **default vertex input** (what a standard model provides, from the engine's docs; legacy HLSL form shown):

```cpp
struct VertexInput
{
    float3 vPositionOs : POSITION < Semantic( PosXyz ); >;
    float2 vTexCoord : TEXCOORD0 < Semantic( LowPrecisionUv ); >;
    float2 vTexCoord2 : TEXCOORD1 < Semantic( LowPrecisionUv1 ); >;
    float4 vNormalOs : NORMAL < Semantic( OptionallyCompressedTangentFrame ); >;
    uint nInstanceTransformID : TEXCOORD13 < Semantic( InstanceTransformUv ); >;
    uint nBoneIndex : BLENDINDICES < Semantic( BlendIndices ); >;
    // conditional: vTangentUOs (TANGENT, if tangent basis); vLightmapUV (TEXCOORD3, if baked lighting);
    //   vBlendWeight/vMorphIndex (skinned); vSSSCurvature (TEXCOORD2, if per-vertex curvature)
}
```

**Vertex-input semantics** (a field's semantic tells the model/map compiler which data stream to pack into that
register). UV0/UV1 are available by default; UV2/UV3 must be added as custom fields (e.g.
`float2 vTexCoord3 : TEXCOORD4 < Semantic( LowPrecisionUv2 ); >;`):

| Semantic | Purpose |
|---|---|
| `PosXyz` | Object-space vertex position |
| `Normal` | Plain mesh normals (not used by the standard vertex input struct) |
| `OptionallyCompressedTangentFrame` | Compressed normal + tangent (used by the standard vertex input struct) |
| `LowPrecisionUv` / `LowPrecisionUv1` / `LowPrecisionUv2` / `LowPrecisionUv3` | UV0/UV1/UV2/UV3 channels of the mesh |
| `TangentU_SignV` | Tangent basis (only if the model uses uncompressed vertices) |
| `Color` | Vertex color |
| `BlendWeight` / `BlendIndices` | Skinned meshes |
| `VertexPaintBlendParams` / `VertexPaintTintColor` | Blendable shader (assigned by the scene map editor/Hammer) |
| `PerVertexLighting` | Baked per-vertex lighting (mutually exclusive with LightmapUV) |
| `Curvature` | Per-vertex curvature (if enabled in ModelDoc) |
| `InstanceTransformUv` | Instance ID of this mesh |
| `MorphIndex` | Morph data ID (skinned meshes) |

`VertexSurfaceInput` (what Displace gets — mesh vertex in object space, before the engine transforms/skins it):
- `float3 Position` (object space), `float3 Normal` (object space), `float4 MeshColor` (COLOR0; (0,0,0,1) when none), `float3 ObjectOrigin` (world), `float3 Wind` (world: view's wind direction × strength), `float Time`.

`WorldVertexInput` (what Vertex gets — the vertex after the engine moved it to world space and skinned it; Vertex may move Position and turn Normal and the tangents):
- `float3 Position` (world), `float3 Normal` (world), `float2 Uv` (the mesh's first uv), `float3 ObjectOrigin` (world), `float3 Camera` (world), `float3 Wind` (world), `float Time`, `MaterialTexture2D BlueNoise` (the view's blue noise texture), `float3 ObjectPosition` (object space, before skinning), `float3 TangentU` (world), `float3 TangentV` (world), `float3 ObjectNormal` (object space, the mesh's), `float4 ObjectTangent` (object space, the mesh's: tangent U, and V's sign in w).

`VertexStageInput` (what BuildVertex gets besides its own vertex input):
- `uint VertexId` (SV_VertexID), `uint InstanceId` (the instance within the draw; 0 for the first), `uint Instance` (its transform's slot; the instance in the draw is InstanceId), `float3x4 ObjectToWorld` (the draw's object transform), `float3 Camera`, `float3 CameraDirection`, `float3 Wind`, `float Time`.

`SurfaceVertex` (what BuildVertex returns — where the vertex is, and the engine interpolants the pixel stage builds SurfaceInput from; the engine projects Position itself):
- `float3 Position` (world), `float3 Normal = (0,0,1)` (world: SurfaceInput.Normal), `float3 TangentU = (1,0,0)`, `float3 TangentV = (0,1,0)`, `float2 Uv = 0`, `float2 Uv2 = 0`, `float4 VertexTint = 1`, `float4 ClipDistance = 1` (with `[ClipDistances(n)]` on the struct, the first n are clip distances).

---

## 8. Attribute reference

### Field attributes (material properties exposed in the editor)
- `[Group("Name")]` / `[Group("Name", groupOrder, itemOrder)]` — editor group and ordering.
- `[Subgroup("Name")]` / `[Subgroup("Name", order)]`
- `[Order(n)]` — item ordering.
- `[Range(min, max)]` — numeric range.
- `[Color]` — colour field.
- `[Srgb]` / `[Srgb(false)]` — sRGB read (false: read as stored).
- `[Opacity]` — the alpha/opacity channel of a texture.
- `[Specialize]` — specialize the shader for this field's value.
- `[Feature("name")]` — for bool/int fields; feature gating (the argument is the feature name). As a module-level
  statement, `Feature( F_NAME, 0..N, "Group" );` declares a feature with a range and editor group (see `depth_only.shader`).
- `[Options("a | b | c")]` — editor option list.
- `[ShowIf("condition")]` / `[When("condition")]` — conditional visibility/compilation.
- `[AlphaTest]` / `[TwoSided]` / `[Translucent]` / `[DepthWrite]` — render-state flags (on bool/int/float fields; the value is the state).
- `[Default value]`
- Legacy/packed (from converted `.shader`): `[Pack(TextureFormat.X)]`, `[Channel(...)]`, `[TextureAttribute("...")]`, `[Source("...")]`, `[BlendMap(...)]`, `[Input(...)]`, `[InputDefault(...)]`, `[Process(...)]`, `[Suffix(...)]`.

### Global attributes (on values the engine binds)
- `[Engine(EngineResource.X)]` — bind an engine resource (e.g. `EngineResource.FrameBufferCopy`, `EngineResource.BrdfLookup`).
- `[Attribute("name")]` — bind an object attribute (e.g. `[Attribute("Origin")]`, `[Attribute("eye_color")]`).
- `[Sampler(Filter.X, Address.Y)]` / `[Sampler(Filter.X, Address.Y, anisotropy)]` — a `SamplerState` for the surface's own (anisotropy 1..16, only for `Filter.Anisotropic`).
- `[DrawAttribute("name")]` — bind a draw attribute (recognized by the engine; not used in the built-in surfaces).
- `[Srgb]` — `SrgbRead(true)`; `[Specialized]` — `SpecializedConstant()`.

### Struct-level attributes
- `[Features(FeatureSet.Sbox)]` — the feature set.
- `[VertexLayout(VertexLayout.Standard)]` — vertex layout.
- `[Stream(Stream.X)]` / `[StreamWhen(Stream.X, Field)]` — stream mesh vertex data.
- `[AttributeExpression("Name", "F_NAME")]` — map to a material feature flag.
- `[ShaderFlag("name")]` / `[ShaderFlagOf("name", "expression")]` / `[ShaderFlagIf("name", condition)]`.
- `[AlphaTest]`, `[TwoSided]`, `[Translucent]`, `[DepthWrite]`, `[NoDepthWrite]`, `[NoDepthTest]`, `[DepthBias]`, `[Blend(BlendMode.X)]`.
- `[Subsurface]`, `[TwoLobeSpecular]`, `[Transmissive]`, `[AmbientOcclusionColorBleed]`, `[DiffuseTwoSided]` — lighting capabilities.
- `[ClipDistances(n)]` — the first n clip distances on the returned `SurfaceVertex`.
- `public typealias Varyings = MyVaryings;` — name the surface's own varyings; declared **inside** the surface struct.