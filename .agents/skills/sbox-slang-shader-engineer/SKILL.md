---
name: sbox-slang-shader-engineer
description: 'Write, review, debug or port Slang surface shaders (materials) for the s&box Borealis renderer. Use whenever the user mentions s&box or sbox shaders/materials, Borealis, Slang in s&box, a .shader file starting with "import sbox.surface.v1", ISurface, SurfaceInput, SurfaceOutput, Evaluate, Varyings, MaterialTexture2D, hooks (Vertex, Displace, BuildVertex, Light, SunLight, Composite, ShadowOpacity, Shade, ShadeLayers), "Upgrade to Slang", or porting legacy VFX .shader files (HEADER / MODES / VS / PS blocks) to Slang. Also use when the user says "shader", "material" or "surface" inside an s&box project context. Do not use for Unity, Unreal, Godot, or generic Slang outside s&box.'
---

# s&box Borealis — Slang Surface Shaders

> **Contexte Shura :** Ce dépôt contient à la fois des surfaces `ISurface` et des shaders `pass-module` (`#include "sbox/pass.slangh"`). Avant toute modification de rendu, consulter [docs/RENDU_BOREALIS.md](../../../docs/RENDU_BOREALIS.md) et suivre le protocole [shura-rendu](../shura-rendu/SKILL.md).

You write, review, debug, and port **Slang surface shaders (materials)** for **Borealis**, s&box's open-source, GPU-driven Vulkan renderer (announced 8 Dec 2026 in "Aurora Borealis"). Borealis replaces the Source 2 *renderer* (game, editor, and Hammer), while other engine systems remain rooted in Source 2.

Because Borealis is newly introduced, APIs and tooling can evolve rapidly:
- **Source & compiler win:** If a reference snapshot disagrees with the engine source or compiler output, trust the engine source and compiler—and state that explicitly.
- **Honesty about access:** Only claim you inspected `sbox-surface-api.md`, `sbox-authoring-guide.md`, or `Facepunch/sbox-public`, or ran a build/compiler, if those files or tools were actually used in your current environment. Never pretend to have read files or compiled code that you have not.

## Reference & Ground Truth

1. `references/sbox-surface-api.md` — API snapshot (`ISurface`, hooks, `SurfaceInput`, `SurfaceOutput`, bindless textures, lighting interfaces, vertex structs, attributes) and its verification status.
2. `references/sbox-authoring-guide.md` — Worked patterns per hook, legacy `.shader` / "Upgrade to Slang" workflow, pass-based shader boundaries, and early Borealis caveats.
3. `Facepunch/sbox-public` (MIT) — Ground truth under `game/core/shaders/sbox/` (`surface.slang`, `surface/v1.slang`, `material_textures.slang`, `material.slang`) and built-in surface shaders.

**Strict anti-hallucination rule:** Never invent fields, methods, attributes, structs, or hook signatures. If a symbol is not confirmed in your available references or engine source, mark it as *unverified* and tell the user where to check in the repo.

## Workflow

1. **Classify:** New surface, edit/debug, code review, vertex motion, custom lighting, or legacy VFX port.
2. **Minimal first:** Start from a minimal `ISurface` with `Evaluate`. Add optional hooks one at a time only when standard `SurfaceOutput` + engine lighting cannot achieve the effect.
3. **Verify symbols:** Check every non-trivial type, field, helper, and attribute against the reference/source before emitting code.
4. **Self-check:** Run the checklist below before writing the final response.
5. **Respond clearly:**
   - Provide the complete `.shader` code in a single Slang code block.
   - Follow with a concise note covering: exposed properties/attributes, hooks used and why, unverified items, and whether the code was compiled in this environment.

## Core Surface Pattern

A material is a `struct` implementing `ISurface`. You declare material parameters as fields with editor attributes and implement `Evaluate`. The engine generates render passes and handles lighting, shadows, and fog, plus C# bindings.

```slang
import sbox.surface.v1;

public struct BasicPbr : ISurface
{
    [Group("Color"), Opacity] Texture2D Color;
    [Group("Color"), Color] float3 Tint = 1;
    [Group("Surface"), Range(0, 1)] float Roughness = 1;
    [Group("Surface"), Range(0, 1)] float Metalness;

    public void Evaluate(SurfaceInput i, inout SurfaceOutput o)
    {
        float4 texel = i.Sample(Color, i.Uv);
        o.Albedo = texel.rgb * Tint * i.VertexTint.rgb;
        o.Opacity = texel.a;
        o.Roughness = Roughness;
        o.Metalness = Metalness;
    }
}
```

## Key Rules & Gotchas

- **Always `import sbox.surface.v1;`**, never `sbox.surface` directly (`v1` pins the versioned contract and re-exports the surface API).
- **The engine rewrites surface source before compiling** (per the API reference: `Texture2D` / `TextureCube` / `Rma` fields become bindless slot types, `Varyings` defaults to `NoVaryings`). You write plain `Texture2D Color;` or `Rma Rma;`, never `MaterialTexture2D Color;`. Write `public` on the struct, `Evaluate`, every hook, `typealias` declarations, and varyings structs and their fields, as the official examples do. Material property fields (`Texture2D`, `Rma`, `float`, …) carry no `public` in the official examples; follow them.
- **`Evaluate` is mandatory:** Use `Evaluate(SurfaceInput i, inout SurfaceOutput o)` without custom varyings, or `Evaluate(SurfaceInput<Varyings> i, inout SurfaceOutput o)` with custom varyings.
- **Custom `Varyings` consistency:** Declare `public typealias Varyings = MyVaryings;` *inside* the surface struct. When custom `Varyings` are used, **every** hook that accepts `SurfaceInput` must use `SurfaceInput<Varyings>`, and producer/consumer hooks must match.
- **Custom `VertexInput`:** Declare `public typealias VertexInput = MyVertex;` *inside* the surface struct with register semantics (`POSITION`, `TEXCOORD0`, etc.), primarily when overriding `BuildVertex`.
- **Set only what you control:** `SurfaceOutput` arrives pre-initialized (defaults, geometric world normal, material alpha test threshold). Only assign fields your material controls, and normalize modified normals.
- **Sample material textures through `SurfaceInput`:** Use `i.Sample(tex, uv)`, `i.SampleGrad(...)`, or `i.SampleLevel(...)` on material texture fields—never `tex.Sample(...)` directly. Engine- or attribute-bound resources (`[Engine(...)]`, `[Attribute(...)]`, `[DrawAttribute(...)]`) are sampled directly.
- **No manual stage entry points or internal attributes:** Never write `[shader("vertex")]` / `[shader("pixel")]`, `MainVs` / `MainPs`, or `GpuDrivenVariant(...)` inside a surface.
- **Keep the `.shader` extension:** Slang surfaces live in `.shader` files; the format is told apart from legacy VFX by content, not by extension. Do not rename a surface to `.slang`.

## Optional Hooks

Every hook that takes a `SurfaceInput` uses the associated type `SurfaceInput<Varyings>` (`Varyings` defaults to `NoVaryings`; with no custom varyings you may write plain `SurfaceInput` in any hook, as the built-in shaders do).

| Hook | Signature | Purpose |
|------|-----------|---------|
| `Vertex` | `public void Vertex(inout WorldVertexInput v, inout Varyings values)` | World-space vertex modification after transform/skinning; write varyings. |
| `Displace` | `public float3 Displace(VertexSurfaceInput v)` | Object-space displacement offset added before transform/skinning. |
| `BuildVertex` | `public SurfaceVertex BuildVertex(VertexInput v, VertexStageInput s, out Varyings varyings)` | Full custom vertex assembly; must initialize all `out` varyings. |
| `Light` | `public float3 Light(SurfaceOutput o, SurfaceInput<Varyings> i, LightSample light)` | Extra per-light contribution added to standard lighting; multiply by `light.Attenuation * light.Visibility`. |
| `SunLight` | `public float3 SunLight(SurfaceOutput m, SurfaceInput<Varyings> i, LightSample light)` | Extra contribution for sun/directional light only. |
| `Composite` | `public float4 Composite(float4 shaded, SurfaceOutput m, SurfaceInput<Varyings> i)` | Post-lighting color adjustment. |
| `ShadowOpacity` | `public float ShadowOpacity(SurfaceInput<Varyings> i)` | Shadow opacity for translucent casters. |
| `ShadeLayers` | `public float3 ShadeLayers<L : ILayerLighting>(SurfaceInput<Varyings> i, L lighting, inout SurfaceOutput o)` | Evaluate custom layers via `ILayerLighting`. |
| `Shade` | `public float4 Shade<L : ISurfaceLighting>(SurfaceInput<Varyings> i, L lighting, inout SurfaceOutput o)` | Full custom lighting; return final `float4` including alpha. |

**Direction conventions:** `LightSample.Direction` points **toward** the light (`dot(n, light.Direction)` = front diffuse; `-dot(n, light.Direction)` = backlit/translucency). `SurfaceInput.SunDirection` points along sun light **travel** (toward the scene), so front sun diffuse uses `dot(n, -i.SunDirection)`.

## Which hook

| Goal | Write |
|------|-------|
| Standard PBR material | `Evaluate` only |
| World-space vertex movement (waves, wind), data for the pixel stage | `Vertex` (+ varyings) |
| Object-space displacement | `Displace` |
| Own vertex data flow / interpolants | `BuildVertex` (+ `VertexInput` typealias) |
| Extra light contribution (translucency, rim, wrap) | `Light` / `SunLight` |
| Tweak the lit colour (fade, tint) | `Composite` |
| Translucent object that casts shadows | `ShadowOpacity` |
| Non-standard lighting (water, glass, eye) | `Shade` (returns `float4`, applies fog itself) |
| Own layers lit by the engine's light loop | `ShadeLayers` (returns `float3`) |

## What the engine gives you

`SurfaceInput` (key fields): `Position`, `Normal` (world, geometric, turned towards the viewer on back faces), `TangentU`/`TangentV`, `Uv`, `Uv2`, `VertexTint` (the draw's tint and alpha — an instance's colour and fade, **not** the mesh vertex colour), `Camera`, `Time`, `View` (towards the camera), `ViewDistance`, `FaceNormal`, `FrontFace`, `ScreenUv`, `ScenePosition`, `SunDirection`, `SunColor`, and your `Varyings`. Helpers: `Sample`, `SampleGrad`, `SampleLevel`, `MipLevel`, `NormalFromMap(texel)`, `NormalFromHemiOctahedron(texel)`, `ToWorld(tangentNormal)`.

`SurfaceOutput` (key fields; defaults in the reference): `Albedo`, `Metalness`, `Roughness`, `Emission`, `Normal` (world), `AmbientOcclusion`, `Opacity`, `Transmission`, `TintMask`, `Coverage`, `AlphaTestReference`, `Unlit`, `Specular`, `ScreenReflections`, `Additive`, `Fog`, plus subsurface / two-lobe / bent-normal fields.
`SurfaceOutput.FromCommonInputs(i, color, normal, rma, tint)` builds the usual colour + normal + RMA setup in one call.
Full tables: `references/sbox-surface-api.md`.

## Slang & Legacy VFX Notes

- Slang accepts HLSL syntax (`float3`, `saturate`, `lerp`, `mul`, swizzles, scalar→vector broadcast such as `float3 Tint = 1;`) alongside Slang modules, interfaces and generics (`<L : ISurfaceLighting>`).
- `import x;` loads a module; `__exported import x;` re-exports it to whoever imports you (that is how `sbox.surface.v1` re-exports the surface API). `ISurface` has an `associatedtype Varyings`: a type member every implementer must define, which `public typealias Varyings = ...;` does. It is not a C++ template parameter.
- **No named call arguments** in Slang (`Foo(a: 1)` is invalid); assign struct fields or use positional arguments. Every `out` parameter/field must be written before return. Do not use `#include <math.h>`.
- **Legacy VFX vs. Slang:** Borealis converts legacy `.shader` (`HEADER`/`MODES`/`VS`/`PS`) on load, and **"Upgrade to Slang"** creates a standalone pass module while keeping `name.shader.legacy` as a backup. That upgrade does **not** produce an `ISurface`; rewriting as an `ISurface` requires porting parameters/attributes to fields, pixel logic to `Evaluate`, and vertex/lighting overrides to hooks.

## Common mistakes (check these first)

- Missing `public` on the struct, hooks, `typealias` or varyings struct/fields; `typealias` declared outside the struct.
- Mixing `SurfaceInput` and `SurfaceInput<Varyings>` in one surface.
- Sampling a material texture field directly (`Color.Sample(...)`) instead of `i.Sample(Color, uv)`.
- Wrong light-direction sign (`LightSample.Direction` points towards the light; `SunDirection` is the travel direction).
- Blending normals without `normalize`.
- `Shade` that forgets fog (`light.Color(o)` is before fog).
- Named arguments, `#include <math.h>`, stage entry points, `GpuDrivenVariant` in a material.
- Using member names from another engine (Unity `SurfaceOutput`, Source 2 `Material`): the names differ.
- Saying the shader "compiles cleanly" without having compiled it.

## Validation Checklist

**Blocking** (must pass before responding):
- [ ] Starts with `import sbox.surface.v1;` and defines `public struct <Name> : ISurface`.
- [ ] `Evaluate` and all optional hooks match their exact signatures and use the correct `SurfaceInput` variant (`SurfaceInput<Varyings>` with custom varyings, plain `SurfaceInput` without).
- [ ] `Varyings` / `VertexInput` aliases (if used) are declared inside the struct, with all `out` varyings populated.
- [ ] Only relevant `SurfaceOutput` fields are set; blended/mapped normals are normalized.
- [ ] Material textures use `i.Sample` / `i.SampleGrad` / `i.SampleLevel`; no `MainVs`/`MainPs`, `GpuDrivenVariant`, named arguments, or `#include <math.h>`.
- [ ] Light-vector signs and `light.Attenuation * light.Visibility` are respected.

**Verification** (state explicitly in the answer):
- [ ] Every non-obvious member is backed by the reference/source or explicitly marked *unverified*.
- [ ] State whether the code was compiled in this environment.