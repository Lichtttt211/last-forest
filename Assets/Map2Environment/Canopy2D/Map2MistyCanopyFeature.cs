using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Map1Environment
{
    public sealed class Map2MistyCanopyFeature : ScriptableRendererFeature
    {
        [SerializeField] private string sceneName = "Map2_Showcase";

        private MistyCanopyPass pass;

        public override void Create()
        {
            pass = new MistyCanopyPass();
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (pass == null)
                return;

            Camera camera = renderingData.cameraData.camera;
            if (camera.cameraType == CameraType.Preview || camera.cameraType == CameraType.Reflection)
                return;

            Scene scene = (camera.cameraType == CameraType.SceneView || camera.gameObject.scene.name == "DontDestroyOnLoad")
                ? SceneManager.GetActiveScene()
                : camera.gameObject.scene;

            if (scene.name != sceneName)
                return;

            bool fogActive = camera.cameraType == CameraType.Game
                && renderingData.cameraData.renderType == CameraRenderType.Base
                && renderingData.cameraData.postProcessEnabled;

            pass.Setup(fogActive ? 1.0f : 0.0f);
            renderer.EnqueuePass(pass);
        }

        private sealed class MistyCanopyPass : ScriptableRenderPass
        {
            private const string PassName = "Map2 Soft Misty Canopy";
            private static readonly ShaderTagId MistyCanopyTag = new ShaderTagId("Map2MistyCanopy");
            private static readonly int MistyFogActiveId = Shader.PropertyToID("_Map2MistyFogActive");

            private float fogActiveValue;

            public MistyCanopyPass()
            {
                // Runs right after Map2 Wilderness Color Grade (both at BeforeRenderingPostProcessing, ordered in renderer list)
                renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
                ConfigureInput(ScriptableRenderPassInput.Depth);
            }

            public void Setup(float fogActive)
            {
                fogActiveValue = fogActive;
            }

            private class PassData
            {
                public RendererListHandle rendererList;
                public float fogActive;
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                UniversalRenderingData renderingData = frameData.Get<UniversalRenderingData>();
                UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();
                UniversalLightData lightData = frameData.Get<UniversalLightData>();
                UniversalResourceData resources = frameData.Get<UniversalResourceData>();

                if (!resources.activeColorTexture.IsValid() || !resources.activeDepthTexture.IsValid())
                    return;

                DrawingSettings drawSettings = RenderingUtils.CreateDrawingSettings(
                    MistyCanopyTag, renderingData, cameraData, lightData, SortingCriteria.CommonTransparent);
                FilteringSettings filterSettings = new FilteringSettings(RenderQueueRange.all);
                RendererListParams rlParams = new RendererListParams(renderingData.cullResults, drawSettings, filterSettings);
                RendererListHandle rlHandle = renderGraph.CreateRendererList(rlParams);

                using (IRasterRenderGraphBuilder builder = renderGraph.AddRasterRenderPass<PassData>(PassName, out PassData passData))
                {
                    passData.rendererList = rlHandle;
                    passData.fogActive = fogActiveValue;

                    builder.UseRendererList(rlHandle);
                    builder.SetRenderAttachment(resources.activeColorTexture, 0, AccessFlags.ReadWrite);
                    builder.SetRenderAttachmentDepth(resources.activeDepthTexture, AccessFlags.Read);
                    builder.AllowGlobalStateModification(true);

                    builder.SetRenderFunc((PassData data, RasterGraphContext context) =>
                    {
                        context.cmd.SetGlobalFloat(MistyFogActiveId, data.fogActive);
                        context.cmd.DrawRendererList(data.rendererList);
                    });
                }
            }
        }
    }
}
