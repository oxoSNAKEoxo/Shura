# s&box Borealis — Shader Authoring, Optimization & Visual Playbook

Worked patterns, GPU-driven performance discipline, PBR visual recipes, legacy migration, and known Borealis pitfalls (updated Dec 2026). Exact signatures and field tables live in `sbox-surface-api.md`; hard rules and checklist live in `SKILL.md`.

## Contents

1. Core `ISurface` Patterns (Basic, Common Inputs, Normals & RNM, Multi-Layer)
2. Vertex Hooks (`Displace`, `Vertex`, `BuildVertex`)
3. Custom Lighting Hooks (`Light`, `SunLight`, `Composite`, `ShadowOpacity`, `Shade`, `ShadeLayers`)
4. Other APIs (`sbox.pass.v1`, `sbox.post.v1`, `sbox.compute.v1`, Shared `.slang` Modules)
5. Borealis GPU-Driven Performance & Profiling Playbook
6. Visual Fidelity & PBR Recipes (Z-Up, Foliage, Translucency, HDR/AgX, UI)
7. Legacy `.shader` Files & "Upgrade to Slang"
8. Known Borealis Issues & Workarounds (Dec 2026)

---

## 1. Core `ISurface` Patterns

### Common-Inputs PBR Shortcut

```slang
import sbox.surface.v1;

public struct StandardStyle : ISurface
{
    [Group("Color"), Opacity] Texture2D Color;
    [Group("Color"), Color] float3 Tint = 1;
    [Group("Surface")] Texture2D Normal; // plain Texture2D named Normal -> auto normal map
    [Group("Surface")] Rma Rma;          // packed R=Roughness, G=Metalness, B=AO

    public void Evaluate(SurfaceInput i, inout SurfaceOutput o)
    {
        o = SurfaceOutput.FromCommonInputs(i, Color, Normal, Rma, Tint);
    }
}
```

### Normal Maps & Reoriented Normal Mapping (RNM)

Never average normal maps with naive linear math without renormalizing; for detail normal blending, use Reoriented Normal Mapping (RNM) in tangent space before transforming to world space with `i.ToWorld(...)`, or blend world normals and renormalize:

```slang
[Group("Normal")] Texture2D Normal;
[Group("Normal"), Range(0, 2)] float NormalStrength = 1;

// Inside Evaluate:
float3 mapped = i.NormalFromMap(i.Sample(Normal, i.Uv).rgb);
o.Normal = normalize(lerp(i.Normal, mapped, NormalStrength));
```

```slang
// Helper for combining base + detail tangent-space normals (OpenGL +Y, unpacked to -1..1)
float3 BlendNormalsRNM(float3 baseN, float3 detailN)
{
    float3 t = baseN + float3(0, 0, 1);
    float3 u = detailN * float3(-1, -1, 1);
    return normalize(t * dot(t, u) - u * t.z);
}
```

### Multi-Layer Surfaces (Shared Mask + `LerpBase`)

Build layers with `SurfaceOutput.For(i)` and consume them sequentially with `SurfaceOutput.LerpBase` to keep VGPR live ranges short:

```slang
// Inside Evaluate (Z-up slope mask for snow/moss):
float slopeMask = smoothstep(0.55, 0.85, saturate(i.Normal.z) + noise * 0.2);

SurfaceOutput baseLayer = SurfaceOutput.For(i);
baseLayer.Albedo = rockAlbedo;
baseLayer.Roughness = 0.85;

SurfaceOutput topLayer = SurfaceOutput.For(i);
topLayer.Albedo = float3(0.82, 0.86, 0.90);
topLayer.Roughness = 0.35;

o = SurfaceOutput.LerpBase(baseLayer, topLayer, slopeMask);
```

---

## 2. Vertex Hooks

All vertex deformation must run in `ISurface` vertex hooks so Visibility Buffer, shadows, Motion Vectors, and forward shading stay 100% consistent.

### `Displace` (Object Space, Pre-Skinning/Transform)

Ideal for mesh-anchored deformation using painted vertex colors (`v.MeshColor`). Per engine source, return the displacement **offset** to add to `v.Position` *(verify in local `sbox/surface.slang` if your build expects absolute local position instead)*:

```slang
public float3 Displace(VertexSurfaceInput v)
{
    float pin = v.MeshColor.r; // painted mask: 0 = pinned, 1 = free
    return v.Normal * sin(v.Position.x * Frequency + v.Time) * Amplitude * pin;
}
```

### `Vertex` (World Space, Post-Skinning/Transform) + `Varyings`

Use `v.ObjectPosition` for object-locked patterns or `v.Position` for seamless world-aligned waves across neighboring meshes. **Update `v.Normal` (and tangents if normal-mapped) whenever displacement alters surface slope.**

```slang
import sbox.surface.v1;

public struct WaveVaryings
{
    public float Crest;
    public float2 DetailUv;
};

public struct WaveSurface : ISurface
{
    public typealias Varyings = WaveVaryings;

    [Group("Wave"), Range(0, 8)] float Amplitude = 2.0;
    [Group("Wave"), Range(0, 0.5)] float Frequency = 0.1;
    [Group("Color")] Texture2D Detail;

    public void Vertex(inout WorldVertexInput v, inout Varyings values)
    {
        float phase = v.Position.x * Frequency + v.Time;
        float wave = sin(phase);
        float dWaveDx = cos(phase) * Frequency * Amplitude;

        v.Position.z += wave * Amplitude; // Z-up in s&box
        v.Normal = normalize(float3(-dWaveDx, 0, 1));

        values.Crest = wave * 0.5 + 0.5;
        values.DetailUv = v.Position.xy * 0.02;
    }

    public void Evaluate(SurfaceInput<Varyings> i, inout SurfaceOutput o)
    {
        // Use SampleGrad with VaryingsDdx/VaryingsDdy for UV passed via Varyings
        float3 detail = i.SampleGrad(Detail, i.Varyings.DetailUv, i.VaryingsDdx.DetailUv, i.VaryingsDdy.DetailUv).rgb;
        o.Albedo = lerp(float3(0.05, 0.12, 0.18), float3(0.20, 0.50, 0.60), i.Varyings.Crest) * detail;
        o.Roughness = 0.35;
    }
}
```

### `BuildVertex` (Custom Vertex Layouts / Procedural Instancing — Skeleton)

Remember: **`BuildVertex` forbids `Displace`, `Vertex`, and `ShadowOpacity`.** Reference `game/core/shaders/terrain_surface.shader` for a full production example with `s.InstanceId` and `[ClipDistances(1)]`.

```slang
public struct CustomVertex
{
    float3 Position : POSITION;
    float2 Uv : TEXCOORD0;
};

// Inside ISurface struct:
public typealias VertexInput = CustomVertex;
public typealias Varyings = MyVaryings;

public SurfaceVertex BuildVertex(VertexInput v, VertexStageInput s, out Varyings varyings)
{
    SurfaceVertex o;
    o.Position = mul(s.ObjectToWorld, float4(v.Position, 1.0)).xyz; // world space; engine projects it
    o.Uv = v.Uv;
    // Populate o.Normal, o.TangentU, o.TangentV, o.VertexTint and ALL fields of `varyings`.
    return o;
}
```

---

## 3. Custom Lighting Hooks

### `Light` (All Lights, Including Sun)

```slang
// Rim / wrap highlight respecting attenuation and shadows
public float3 Light(SurfaceOutput o, SurfaceInput i, LightSample light)
{
    float rim = pow(1.0 - saturate(dot(o.Normal, i.View)), 3.0);
    return o.Albedo * light.Color * rim * light.Attenuation * light.Visibility * 0.5;
}
```

### `SunLight` (Sun Only — Do Not Combine with `Light`)

```slang
[Group("Foliage"), Range(0, 1)] float Translucency = 0.5;

public float3 SunLight(SurfaceOutput m, SurfaceInput i, LightSample light)
{
    // light.Direction points TOWARD the light -> -dot is backlit
    float back = saturate(-dot(m.Normal, light.Direction));
    return m.Albedo * light.Color * back * light.Visibility * Translucency;
}
```

### `Composite` (Post-Lighting Adjustment) & `ShadowOpacity`

```slang
public float4 Composite(float4 shaded, SurfaceOutput m, SurfaceInput i)
{
    return shaded * i.VertexTint.a;
}

public float ShadowOpacity(SurfaceInput i)
{
    return i.Sample(Color, i.Uv).a;
}
```

### `Shade` (Full Lighting Ownership — Must Apply Fog!)

```slang
public float4 Shade<L : ISurfaceLighting>(SurfaceInput i, L lighting, inout SurfaceOutput o)
{
    SurfaceOutput lit = lighting.ApplyDecals(o);
    SurfaceLight light = lighting.LightMaterial(lit);
    float3 color = light.Color(lit); // before fog
    if (lighting.FogEnabled())
        color = lighting.Fog(color);
    return float4(color, lit.Opacity);
}
```

### `ShadeLayers` (Multi-Layer Engine Lighting — Keep Calls Few)

```slang
public float3 ShadeLayers<L : ILayerLighting>(SurfaceInput i, L lighting, inout SurfaceOutput o)
{
    LightLayer layer;
    layer.Normal = o.Normal;
    layer.DiffuseNormal = o.Normal;
    layer.Roughness = o.Roughness;
    layer.SpecularColor = 0;
    layer.DiffuseWrap = 0;
    layer.DiffuseWrapExponent = 1;
    layer.Offset = 0;
    layer.GeometricRoughness = true;
    layer.Direct = true;
    layer.Indirect = true;

    LayerLight l = lighting.Light(layer); // full light-loop traversal per call
    return (l.Diffuse + l.IndirectDiffuse) * o.Albedo + l.Specular + l.IndirectSpecular;
}
```

---

## 4. Other Borealis APIs (`pass.v1`, `post.v1`, `compute.v1`, Modules)

### Shared Slang Helper Module (`Assets/shaders/math_helpers.slang`)

```slang
public float PulseAmount(float time, float speed)
{
    return 0.5 + 0.5 * sin(time * speed);
}
```

Import in any `.shader` right below `import sbox.surface.v1;`: `import math_helpers;`.

### Post-Process (`sbox.post.v1`)

```slang
import sbox.post.v1;

public struct VignettePost : IPostProcess
{
    [Range(0, 1)] float Intensity = 0.5;

    public float4 Shade(PostInput i)
    {
        float3 col = i.SceneColor(i.Uv);
        float d = length(i.Uv - 0.5);
        col *= saturate(1.0 - d * d * Intensity * 2.0);
        return float4(col, 1.0);
    }
}
```

C# side: combine volumes with `GetWeighted`, re-set attributes every `Render`, skip drawing/backbuffer copy entirely when `Intensity <= 0`, and use `BlitMode.Simple` if the pass does not sample scene color.

### Compute (`sbox.compute.v1`)

```slang
import sbox.compute.v1;

RWTexture2D<float4> Result;

[numthreads(8, 8, 1)]
[shader("compute")]
void MainCs(uint3 id : SV_DispatchThreadID)
{
    uint w, h;
    Result.GetDimensions(w, h);
    if (id.x >= w || id.y >= h)
        return; // mandatory: Dispatch rounds up to whole thread groups

    Result[id.xy] = float4(float2(id.xy) / float2(w, h), 0, 1);
}
```

---

## 5. Borealis GPU-Driven Performance & Profiling Playbook

Because Borealis eliminates opaque overdraw via the Visibility Buffer and Hi-Z culling, runtime performance is governed by **VGPR pressure**, **Vulkan pipeline variants**, **bindless/sampler discipline**, and **C# submission hygiene**:

1. **Minimize VGPRs & Prevent Register Spilling**
   - Facepunch's static shader analysis (Radeon Developer Suite) demonstrated that a single unused LTC area-light branch cost up to **52 VGPRs**, triggered spilling, and slowed 4K Forward+ lit passes by **26%**.
   - Keep `Evaluate` / `Light` / `Shade` compact: delete dead/experimental branches, avoid keeping multiple large `float4` samples alive across long scopes, merge layers incrementally via `LerpBase`, and avoid extra `lighting.Light(layer)` calls in `ShadeLayers` when `Light` or `TwoLobeSpecularRatio` suffices.
2. **Control Vulkan Pipeline Variants**
   - `sbox.surface.v1`: `[Feature]` compiles a dynamic branch (`if (Flag)`) with zero extra pipeline objects. Reserve `[Specialize]` strictly for major switches that remove expensive texture fetches or math loops. Use `[When(Flag)]` so disabled textures aren't compiled/bound.
   - `sbox.pass.v1`: `[Feature]` generates a static variant per value — keep combinations small.
   - Shader Graph: check *Switch combinations* and switch non-critical toggles to *Dynamic*.
3. **Respect Bindless & 16-Sampler Limits**
   - Reuse engine samplers (`g_sAniso`, `g_sTrilinearWrap/Clamp`, `g_sBilinearWrap/Clamp`, `g_sPointWrap/Clamp`).
   - Pack textures: RGBA `[Opacity] Color` + `Rma` (Roughness/Metalness/AO).
   - For manual `Bindless::` access: use `Bindless::GetSamplerNonUniform(idx)` whenever a sampler index diverges within a wave; ensure compute `RWTexture*` indices are `dynamic_uniform`.
4. **Stay on the GPU-Driven C# Fast Path**
   - Never duplicate a `Material` just to flash/tint one instance: expose `[Attribute("Flash")] float Flash = 0;` at module scope and call `renderer.Attributes.Set("Flash", 1f);`.
   - Use `Graphics.DrawModelInstanced` or `Graphics.DrawModelInstancedIndirect` (`GpuInstanceTransform` + `DrawIndexedInstancedArguments`) for crowds/foliage/procedural props.
   - **Avoid `SceneDynamicObject`:** submits on the main thread per view and defaults to infinite bounds (`KeepFixedBounds(infinite: true)`), redrawing in **every shadow cascade** even when empty. If unavoidable, set tight finite bounds and skip empty draws.
5. **Profile Properly**
   - Ignore Shader Graph's *Image samples* count (pre-optimization) and raw Borealis queueing timers for fine tuning.
   - Use the built-in **`F11` profiler** (CPU scopes, GPU timings, GC/allocs; AI-readable captures; `static readonly ProfileScope` in C# and `commands.ProfileScope(sampler)` on `CommandList`).
   - When building from engine source: `bin/managed/borealislab.exe -construct -real` (after warm-up), `dotnet test -c Release engine/Tests/Borealis.Vulkan.Test`, and `borealis-render-tests`.

---

## 6. Visual Fidelity & PBR Recipes

- **Z-Up Inches:** `1 unit = 1 inch`, `+X` forward, `+Y` left, `+Z` up. Slopes, vertical fades, and triplanar top projections use `.z`.
- **Texture Suffixes (Auto-Slot Binding):** `_color`, `_normal`, `_rough`, `_metal`, `_ao`, `_trans`, `_selfillum`, `_mask`, `_blend`, `_height`.
- **Linear PBR & Tonemapping:** Keep `o.Albedo` free of painted shadows/highlights; keep `o.Metalness` near `0` or `1`; tune `o.Emission` > `1.0` for HDR bloom while validating under **AgX** or **ACES** (not only legacy Hable Filmic).
- **Foliage Recipe (`ISurface`):**
  - Hierarchical trunk + leaf wind sway in `Displace`/`Vertex` (pinned via `v.MeshColor`).
  - Backlit transmission in `SunLight`/`Light` (`saturate(-dot(n, light.Direction)) * light.Visibility`).
  - Grazing-angle card fade (`abs(dot(i.Normal, i.View))`) to hide edge-on leaf cards.
  - Distance-compensated alpha cutoff via `i.ViewDistance` so distant canopies don't thin out under mipmapping.
- **Translucent Glass / Water:** Combine `Composite` (or `Shade` with `lighting.ScreenReflection` + `lighting.Environment` + `i.ScenePosition` for depth absorption/contact foam) and `ShadowOpacity` for colored/partial shadows.
- **UI Shaders (`sbox.pass.v1` with `UiInput`):** Use straight (non-premultiplied) alpha to batch text and boxes cleanly, respect sRGB target gamma, and separate SDR anti-aliased edge coverage from HDR interior fill so bloom doesn't harden smooth borders.

---

## 7. Legacy `.shader` Files & "Upgrade to Slang"

- Legacy Source 2 VFX `.shader` files (`HEADER`/`MODES`/`VS`/`PS`) auto-convert on load.
- Right-click **Upgrade to Slang** makes conversion permanent, backing up `name.shader.legacy` (restored automatically if compilation fails).
- **Important:** Automatic upgrade creates a **standalone pass module, NOT an `ISurface`**, and drops geometry/tessellation stages with `// compat:` comments.
- **Hand-porting to `ISurface`:**
  1. Keep `name.shader.legacy` as reference and keep the `.shader` extension.
  2. Convert parameters/textures/combos to struct fields with `[Group]`, `[Feature]`, `[Options]`, `[ShowIf]`, `[When]`.
  3. Move pixel shading into `Evaluate` writing `SurfaceOutput`; move vertex animation into `Displace`/`Vertex`; move custom lighting into `Light`/`SunLight`/`Composite` or `Shade`.

---

## 8. Known Borealis Issues & Workarounds (Dec 2026)

Check `Borealis.Vulkan:` console logs on the unmodified `standard.shader` template first before spending an hour debugging a valid shader.

| Issue / Symptom | Root Cause | Workaround / Rule |
|---|---|---|
| **`PassModule` + `GpuDrivenVariant` reads `$Globals` as `0`** (#12489) | `$Globals` not classified as `MaterialConstants` when `GpuDriven == true`; binds zeroed buffer silently. | Use `sbox.surface.v1`. On standalone `PassModule`, keep `GpuDrivenVariant` off Forward passes that read `$Globals`. |
| **`[ParameterKey("g_...")]` rejected** (PR #12694) | Explicit validation bans `g_` prefix on Slang surface keys. | Never prefix `[ParameterKey]` with `g_` (use `"Tint"`, not `"g_vTint"`). |
| **`Scene.RenderAttributes.Set` ignored in custom shaders** | Incomplete propagation to camera/view attributes (esp. with `CameraComponent.RenderTarget`). | Use typed `Sandbox.Surfaces.<Struct>` properties, `renderer.Attributes.Set`, or a small material texture. |
| **Uploaded mip chain scrambled/striped** | `Texture.Create(...).WithMips().WithData(wholeChain)` without static usage reads smallest mip as mip 0. | Always chain `.WithStaticUsage()` when uploading full mip chains from C#. |
| **Compute cubemap/array mip binding only hits face 0** (#12517) | `GraphicsContext.View(tex, mip)` builds a 1-layer 2D view. | Avoid `Attributes.Set(name, tex, mip)` on cubemaps/arrays until fixed on target build. |
| **In-place `Model.Builder` edits frozen/ignored** (#12500, #12523) | Runtime model copied once into Borealis cache. | Recreate a fresh `Model` for infrequent updates, or use `DrawModelInstancedIndirect` / GPU skinning. |
| **`CameraComponent.RenderTarget` / `CustomSize` > 512×512 glitches** (#12527, #12760) | Secondary view sync regressions (fixes rolling out Dec 2026). | Keep `CustomSize` stable (or <= 512×512 if dynamic) and test `RenderToTexture` fallback. |
| **ModelDoc strips custom vertex streams in modules** (#12542) | ModelDoc misses vertex input semantics declared inside imported modules. | Declare custom `VertexInput` directly in the `.shader` file when targeting ModelDoc. |
| **Standalone export recompiles/fails core shaders** (#12559) | Export may omit engine shader sources. | Verify export packaging on target build. |
| **Black material + `Resource header version 9, expected 12` / Proton `spCreateSession` / Smart App Control** (#12972, #12604, #12719) | Compiler/cache version mismatch, Wine PE forwarder, or unsigned `Borealis.Slang.dll`. | Test untouched `standard.shader` and inspect `Borealis.Vulkan:` console before touching shader code. |