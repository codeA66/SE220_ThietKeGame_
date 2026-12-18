# Unity 6.3 LTS — Rendering Module Reference (URP 17 RenderGraph & GPU Resident Drawer)

**Last verified:** 2026-12-05 | **Engine:** Unity 6.3 LTS (`6000.3`)

## URP 17+ RenderGraph Standard (Breaking Change from Unity 2022)
- **RenderGraph Mandatory for New Passes**: Custom `ScriptableRenderPass` implementations MUST override `RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)` using `AddRasterRenderPass` / `AddBlitPass` and `TextureHandle` (`UniversalResourceData`, `UniversalCameraData`). Legacy `Execute(ScriptableRenderContext, ref RenderingData)` requires Compatibility Mode, which is deprecated in Unity 6.
- **Zero Per-Frame CommandBuffer Allocation**: Use `RasterCommandBuffer` / `Blitter.BlitTexture` inside `SetRenderFunc` static lambdas (`static (PassData data, RasterGraphContext ctx) => ...`) so closures never allocate GC heap memory each frame.

## Current API Patterns

### URP 17 RenderGraph Custom Fullscreen Pass Skeleton
```csharp
public sealed class CustomOutlinePass : ScriptableRenderPass
{
    private sealed class PassData { public TextureHandle Source; public Material Mat; }
    private readonly Material _mat;

    public CustomOutlinePass(Material mat) => _mat = mat;

    public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
    {
        var resources = frameData.Get<UniversalResourceData>();
        if (resources.isActiveTargetBackBuffer) return;

        var desc = renderGraph.GetTextureDesc(resources.activeColorTexture);
        desc.name = "_CustomOutlineTemp";
        desc.clearBuffer = false;
        TextureHandle dst = renderGraph.CreateTexture(desc);

        using var builder = renderGraph.AddRasterRenderPass<PassData>("CustomOutline", out var data);
        data.Source = resources.activeColorTexture;
        data.Mat = _mat;
        builder.UseTexture(data.Source, AccessFlags.Read);
        builder.SetRenderAttachment(dst, 0, AccessFlags.Write);
        builder.SetRenderFunc(static (PassData d, RasterGraphContext ctx) =>
            Blitter.BlitTexture(ctx.cmd, d.Source, new Vector4(1, 1, 0, 0), d.Mat, 0));

        resources.cameraColor = dst;
    }
}
```

## GPU Resident Drawer, Forward+/Deferred+, STP & PSO Warmup
- **SRP Batcher & GPU Resident Drawer**: Declare ALL per-material uniforms inside `CBUFFER_START(UnityPerMaterial)` in custom HLSL shaders (matching exact layout across passes) and avoid `MaterialPropertyBlock` on GPU-Resident-Drawer meshes (use `DOTS Instancing` / `UNITY_INSTANCING_BUFFER` instead).
- **Rendering Path Choice**: Enable **Forward+** (or **Deferred+** in Unity 6.1+) in URP Renderer Asset when scenes exceed 8 realtime lights per object; pair with **Adaptive Probe Volumes (APV)** for smooth baked GI transitions.
- **Spatial-Temporal Post-Processing (STP)**: Unity 6's built-in cross-platform upscaler works across PC, console, and mobile alongside DLSS/FSR without vendor lock-in.
- **Shader Variants & PSO Warmup**: Prefer `#pragma shader_feature_local` over global `multi_compile`; strip unused URP variants via `IPreprocessShaders` and warm `GraphicsStateCollection` (Unity 6 PSO recorder) during loading screens so DX12/Vulkan/Metal combat VFX never hitch.

## Budgets & Pipeline Targets
| Target | Draw Calls / SetPass | Shadow / Post Budgets |
|---|---|---|
| PC / Console (`60fps`) | `<= 1,500` batches (lower with GPU Resident Drawer) | 3–4 shadow cascades, `bloom_threshold >= 1.0`, AgX/ACES tonemapper |
| Mobile / Steam Deck (`60fps`) | `<= 250–500` batches, `half` shader precision | 1–2 shadow cascades, disable opaque/depth texture when unused |
| 2D Pixel Art | URP 2D Renderer + `PixelPerfectCamera` | `tonemapper: None` (`LINEAR`) + `Point` filter clamp on sprites |

## Common Mistakes & Gotchas
- Leaving `Depth Texture` or `Opaque Texture` enabled in URP Asset when no shader samples them (wastes full-screen copy bandwidth every frame, especially on mobile tile GPUs).
- Instantiating `renderer.material` instead of reading `renderer.sharedMaterial` (silently clones materials, leaks VRAM, and breaks SRP Batcher).
- Breaking SRP Batcher compatibility by placing a single float uniform outside `CBUFFER_START(UnityPerMaterial)`.
- Capturing `this` inside `builder.SetRenderFunc(...)` instead of using a `static` lambda (allocates a delegate closure every frame).

**Sources:** https://docs.unity3d.com/6000.0/Documentation/Manual/urp/render-graph.html
