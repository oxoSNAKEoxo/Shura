# s&box Borealis — Slang Shader Authoring Guide

One worked example per hook, the legacy `.shader` story, other shader types and known engine issues. Exact
signatures, fields and attributes are in `sbox-surface-api.md`; the rules and the validation checklist are in
`SKILL.md`. The examples below were written for this guide from the documented API: treat them as patterns, and
confirm anything against the engine source if your build behaves differently.

## Contents

1. Working style

2. Basic surface and helpers

3. Normal maps

4. Vertex processing: `Vertex`, `Displace`, `BuildVertex`

5. Custom lighting: `Light`, `SunLight`, `Composite`, `ShadowOpacity`

6. Full lighting control: `Shade`, `ShadeLayers`

7. Legacy `.shader` files and "Upgrade to Slang"

8. Other shader types

9. Known engine issues (Dec 2026)

## 1. Working style

1. **Start from the surface.** `public struct X : ISurface`, properties as fields, `Evaluate` fills `SurfaceOutput`.
   The engine does lighting, shadows, fog and every pass.

2. **Prefer the engine's lighting to custom hooks.** Reach for `Light`/`SunLight`/`Composite`/`Shade` only when the
   standard model cannot express the effect.

3. **Read material textures through the input** (`i.Sample`, `i.SampleGrad`, `i.SampleLevel`). Engine- and
   attribute-bound textures are sampled directly.

4. **Use the engine's helpers** (`i.NormalFromMap`, `i.ToWorld`, `lighting.LightMaterial`, `lighting.ApplyDecals`,
   `lighting.Environment`, `lighting.ScreenReflection`, `SurfaceOutput.FromCommonInputs`) instead of re-deriving
   them: they carry the engine's conventions (normal-map flips, decals, probes, screen-space reflections).

5. **Match the repo.** Before inventing a pattern, find how an engine shader does it in the `sbox-public`
   repository (`game/core/shaders/`, addon `Assets/shaders/`). Names reported for working examples: `standard`,
   `glass`, `water_surface`, `terrain_surface_layers.slang`, `citizen_eye_iris.slang`. Check they exist in the
   user's build before pointing at them.

6. **Keep it compilable.** Bindings are generated per shader; keep `Varyings` consistent between writer and reader
   hooks, and never use a member you have not looked up.

## 2. Basic surface and helpers

```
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

`o` arrives already initialised (defaults, geometric `Normal`, the material's alpha cutoff). Set only what the
material controls.

Common-inputs shortcut (colour + normal map + roughness/metalness/occlusion/transmission in one call, per the API
reference):

```
[Group("Color"), Opacity] Texture2D Color;
[Group("Color"), Color] float3 Tint = 1;
[Group("Surface")] Texture2D Normal;   // normal map: plain Texture2D field, identified by name (see standard.shader)
[Group("Surface")] Rma Rma;            // packed roughness/metalness/alpha: the Rma field type

public void Evaluate(SurfaceInput i, inout SurfaceOutput o)
{
    o = SurfaceOutput.FromCommonInputs(i, Color, Normal, Rma, Tint);
}

```

`Color` and `Normal` are declared as `Texture2D`; the RMA texture is declared as the `Rma` field type. The engine
rewrites all three to `MaterialTexture2D` before Slang compilation, so passing them to `FromCommonInputs` (whose
parameters are typed `MaterialTexture2D`) is type-consistent — you never write `MaterialTexture2D` in the struct. A
standard normal map is a plain `Texture2D Normal;` field (the engine identifies it by name and type — see `standard.shader`);
no packing attribute is needed for the common case. `Rma` is a special field type the engine rewrites to
`MaterialTexture2D` and applies packing to; `Texture2D Rma;` is also accepted but `Rma Rma;` is the canonical form.

For non-standard packing (anisotropic roughness, a specific normal format, an input default, or a secondary/custom-named normal map) use `Pack`/`Channel`/
`Process`/`InputDefault`/`Suffix`/`Input`/`TextureAttribute` as `standard.shader` does for its `NormalDetail` field.

## 3. Normal maps

```
[Group("Normal")] Texture2D Normal;
[Group("Normal"), Range(0, 2)] float NormalStrength = 1;

// in Evaluate:
float3 mapped = i.NormalFromMap(i.Sample(Normal, i.Uv).rgb);
o.Normal = normalize(lerp(i.Normal, mapped, NormalStrength));

```

Naming the field `Texture2D Normal;` lets the engine automatically treat it as a standard normal map (as in `standard.shader`), without extra packing attributes. If you use a different field name or custom channel layout, declare explicit normal packing attributes (`[TextureAttribute("Normal")]`, `[Pack(...)]`, etc. — confirm exact usage in `standard.shader`).

`NormalFromMap` decodes the texel and takes it to **world** space using the mesh's tangent frame (it includes the
engine's y-flip). Blending with the geometric normal must be renormalised: a plain
`mapped * k + i.Normal * (1 - k)` is not unit length.

## 4. Vertex processing

### `Vertex` — move vertices in world space and pass data to the pixel stage

```
import sbox.surface.v1;

public struct WobbleVaryings
{
    public float Height;
};

public struct Wobble : ISurface
{
    public typealias Varyings = WobbleVaryings;

    [Group("Wobble"), Range(0, 1)] float Amplitude = 0.1;
    [Group("Wobble"), Range(0, 20)] float Frequency = 4;

    // World space, after the engine's transform and skinning. v.Time is in seconds.
    public void Vertex(inout WorldVertexInput v, inout Varyings values)
    {
        float wave = sin(v.Position.x * Frequency + v.Time);
        v.Position += v.Normal * wave * Amplitude;
        values.Height = wave * 0.5 + 0.5;
    }

    public void Evaluate(SurfaceInput<Varyings> i, inout SurfaceOutput o)
    {
        o.Albedo = lerp(float3(0.10, 0.20, 0.40), float3(0.90, 0.90, 1.00), i.Varyings.Height);
        o.Roughness = 0.5;
    }
}

```

Notes: declare varyings as a `public struct` with `public` fields and name them with `public typealias Varyings`
*inside* the surface struct. `WorldVertexInput` is the vertex after the engine moved it to world space and skinned
it; you may move `Position` and turn `Normal` and the tangents, the engine re-derives the rest. Because a custom
`Varyings` exists, any other hook that takes a `SurfaceInput` must take `SurfaceInput<Varyings>`.

### `Displace` — object space, returns an offset

```
public float3 Displace(VertexSurfaceInput v)
{
    return v.Normal * sin(v.Position.x * Frequency + v.Time) * Amplitude;   // object space
}

```

`VertexSurfaceInput` is the mesh vertex in **object space**, before the engine transforms or skins it. The return
value is added to `Position`.

### `BuildVertex` — full control (advanced, skeleton only)

```
public SurfaceVertex BuildVertex(VertexInput v, VertexStageInput s, out Varyings varyings)
{
    SurfaceVertex o;   // field list and defaults: API reference §7
    // o.Position must be in WORLD space: take the object-space position from `v` and transform it
    //   with s.ObjectToWorld (a float3x4).
    // Fill o.Normal, o.TangentU, o.TangentV, o.Uv, o.Uv2, o.VertexTint from the members of `v`.
    // Write every field of `varyings` (an out parameter must be fully written).
    return o;
}

```

This is a skeleton, not compilable as written: first define the vertex data you need as
`public typealias VertexInput = MyVertex;` with the register assignments you want (API reference §7 lists the
default vertex input and the full vertex-input semantics), then fill the `SurfaceVertex` fields. Prefer `Vertex` /
`Displace` whenever they are enough. The engine projects `Position` itself.

## 5. Custom lighting

`LightSample.Direction` points **towards** the light; `Color` already includes modulators; `Attenuation` is distance
and cone falloff; `Visibility` is the shadow term (1 = unshadowed). A custom contribution is *added* to the
standard lighting, so return only the extra light.

### `Light` — called for every light

```
// Rim light, respects distance, cone and shadows.
public float3 Light(SurfaceOutput o, SurfaceInput<Varyings> i, LightSample light)
{
    float rim = pow(1 - saturate(dot(o.Normal, i.View)), 3);
    return o.Albedo * light.Color * rim * light.Attenuation * light.Visibility * 0.5;
}

```

(Use plain `SurfaceInput i` when the surface has no varyings.)

### `SunLight` — sun / directional light only

```
[Group("Leaf"), Range(0, 1)] float Translucency = 0.5;

// Light shining through from behind, e.g. leaves or paper.
public float3 SunLight(SurfaceOutput m, SurfaceInput i, LightSample light)
{
    float back = saturate(-dot(m.Normal, light.Direction));
    return m.Albedo * light.Color * back * light.Visibility * Translucency;
}

```

Front-lit diffuse would be `saturate(dot(normal, light.Direction))`. Note the sign: `Direction` is towards the
light, so `-light.Direction` is the direction the light *travels*.

### `Composite` — work on the lit colour

```
public float4 Composite(float4 shaded, SurfaceOutput m, SurfaceInput i)
{
    return shaded * i.VertexTint.a;   // e.g. per-instance fade (VertexTint is the draw's tint/alpha)
}

```

### `ShadowOpacity` — translucent shadow casters

```
public float ShadowOpacity(SurfaceInput i)
{
    return i.Sample(Color, i.Uv).a;   // how much of the shadow ray this surface blocks
}

```

## 6. Full lighting control

### `Shade` — do all the lighting yourself, return the final colour

```
public float4 Shade<L : ISurfaceLighting>(SurfaceInput<Varyings> i, L lighting, inout SurfaceOutput o)
{
    SurfaceOutput lit = lighting.ApplyDecals(o);        // decals before lighting
    SurfaceLight light = lighting.LightMaterial(lit);   // every light + environment + probes, standard model
    float3 color = light.Color(lit);                    // sum of the terms + emission, before fog
    if (lighting.FogEnabled())
        color = lighting.Fog(color);
    return float4(color, lit.Opacity);
}

```

Use `Shade` for non-standard materials (water, glass, the eye). `ISurfaceLighting` also offers
`LightMaterialWithSpecular(o, specularColor)`, `ScreenReflection(roughness)` /
`ScreenReflection(uv, roughness)`, `Environment(normal, roughness)`, `VolumetricFog`, `ViewportUv()`,
`ProjectPosition`/`ProjectDirection`, `WorldToView`/`ViewToWorld`, `ScenePosition(pixel)`.

`Shade` is responsible for fog: `light.Color(o)` returns the lit colour *before* fog, so apply it yourself with
`lighting.Fog(color)` (and `lighting.VolumetricFog(...)` for volume) guarded by `lighting.FogEnabled()`, as the engine's
`water_surface.shader` does.

### `ShadeLayers` — light your own layers through the engine's light loop

```
public float3 ShadeLayers<L : ILayerLighting>(SurfaceInput<Varyings> i, L lighting, inout SurfaceOutput o)
{
    // The request is a LightLayer; the answer is a LayerLight. Slang has no named arguments: set fields.
    LightLayer layer;
    layer.Normal = i.Normal;
    layer.DiffuseNormal = i.Normal;
    layer.Roughness = o.Roughness;          // float2 in the API reference; the scalar broadcasts
    layer.SpecularColor = 0;
    layer.DiffuseWrap = 0;
    layer.DiffuseWrapExponent = 1;
    layer.Offset = 0;
    layer.GeometricRoughness = true;
    layer.Direct = true;
    layer.Indirect = true;

    LayerLight l = lighting.Light(layer);   // each call is a full light-loop traversal: keep calls few
    float3 color = (l.Diffuse + l.IndirectDiffuse) * o.Albedo;   // direct + indirect diffuse, times albedo
    color += l.Specular;
    color += l.IndirectSpecular;
    return color;
}

```

This is the combination the engine's own `eyeball_surface.shader` uses: direct + indirect diffuse multiplied by the
albedo, plus specular and indirect specular. The occlusion terms (`DiffuseOcclusion`, `SpecularOcclusion`) are provided
by the `LayerLight` but **not** applied by the author.

## 7. Legacy `.shader` files and "Upgrade to Slang"

What Facepunch's announcement says, plus what the editor API documents:

* **Old `.shader` files still work**: they are converted when loaded.

* **"Upgrade to Slang"** (right-click the file in the asset browser, or accept the editor's prompt when opening a
  project with old shaders) makes the conversion permanent. The original is kept as `name.shader.legacy`; nothing
  compiles that file, and renaming it back undoes the upgrade. If the converted module does not compile, the VFX
  source is put back and nothing else is left behind.

* **The result is a standalone pass module, not an `ISurface`.** The converter keeps the VFX code as it is,
  declares its modes, and drops a geometry or tessellation stage with a `// compat:` note. Complicated shaders may
  need manual fixes.

* **The extension stays `.shader`.** Slang shaders are `.shader` files too, and materials keep drawing them under
  the same name. The format is told apart by content (VFX has top-level `HEADER`, `MODES`, `VS`, `PS`, … blocks),
  not by extension. Do not rename a Slang surface to `.slang` on your own initiative.

So there are two different things:

| You want | Do | 
| ----- | ----- | 
| The old shader to keep working | Nothing, or "Upgrade to Slang" (pass module). | 
| A real surface (`ISurface`) | Rewrite by hand. | 

Hand-port recipe: material inputs (`Texture2D` + attributes, `float` parameters, features) become fields with the
editor attributes of the API reference §8; the pixel-shader body becomes `Evaluate` writing `SurfaceOutput`; vertex
tweaks become `Vertex` or `Displace`; custom lighting becomes `Light`/`SunLight`/`Composite`, or `Shade` if you
replaced the lighting model. Features and static combos map to `[Feature]`, `[Options]`, `[ShowIf]`. Keep the
original as `name.shader.legacy` while you work. The packed-texture attributes (`[Pack]`, `[Channel]`, `[Input]`,
`[InputDefault]`, `[Process]`, `[Suffix]`, `[TextureAttribute]`) are the legacy spelling that carried over;
confirm their use in an engine shader.

## 8. Other shader types

This skill covers **material surfaces**. Post-process, compute and converted VFX shaders are standalone pass
modules, a different system: the engine's pass headers (`#include "sbox/pass.slangh"`, `sbox/vertex.slangh`,
`sbox/pixel.slangh`) and entry points named `MainVs` / `MainPs` / `MainGs` / `MainCs`. That format is not documented
in this skill. Do not guess it and do not mix it into a surface. Tell the user it is out of scope and point to the
engine's own post-process/compute shaders. `GpuDrivenVariant(...)` is engine-internal and is refused in user
shaders.

## 9. Known engine issues (Dec 2026)

Borealis is days old. As of the 8 Dec 2026 announcement, open reports in `sbox-public` include:

* `foliage.shader`: as of this snapshot it **is** a complete Slang `ISurface` (Evaluate + `SunLight` + `Displace`,
  using a `Rma` field and a packed normal map), so the earlier report that it "is not yet converted to Slang"
  (issue #12643) may be stale or refer to a specific feature — verify against the current `sbox-public` before
  stating it fails to compile.

* Model compilation (ModelDoc) picks vertex data from the semantics of a shader's vertex input struct and misses
  them when that struct lives inside a module (issue #12542): custom vertex layouts may lose UVs or colours.

* A standalone export may not ship the engine's shader sources, so core shaders recompile and fail at runtime
  (issue #12559).

If a user hits something odd, check the issue tracker before debugging their shader for an hour.