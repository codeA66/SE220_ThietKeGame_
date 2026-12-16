# Unity 6.3 LTS — Rendering Module Reference (URP 17 RenderGraph & GPU Resident Drawer)

**Last verified:** 2026-12-05

## URP 17+ RenderGraph Standard
- Custom `ScriptableRenderPass` classes MUST implement `RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)` using `AddRasterRenderPass` / `TextureHandle` (`UniversalResourceData`, `UniversalCameraData`). Legacy `Execute(ScriptableRenderContext, ref RenderingData)` is deprecated Compatibility Mode.

## GPU Resident Drawer, STP & PSO Warmup
- **SRP Batcher & GPU Resident Drawer**: Keep all per-material uniforms inside `CBUFFER_START(UnityPerMaterial)` in custom HLSL shaders; enable Forward+ rendering when dynamic light counts scale up.
- **Spatial-Temporal Post-Processing (STP)**: Preferred cross-platform upscaler in Unity 6 URP/HDRP alongside DLSS/FSR.
- **Shader Stripping & PSO Warmup**: Use `shader_feature_local` instead of global `multi_compile`; pre-warm `ShaderVariantCollection` / `GraphicsStateCollection` (Unity 6 PSO tracing) on loading screens to eliminate first-hit combat stutter.

**Sources:** https://docs.unity3d.com/6000.0/Documentation/Manual/urp/render-graph.html
