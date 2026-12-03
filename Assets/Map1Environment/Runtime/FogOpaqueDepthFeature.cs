using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;
using UnityEngine.Rendering.Universal.Internal;
using UnityEngine.SceneManagement;

namespace Map1Environment
{
    public sealed class FogOpaqueDepthFeature : ScriptableRendererFeature
    {
        [SerializeField] private Shader copyDepthShader;
        [SerializeField] private string sceneName = "Map1_Showcase";

        private RefreshDepthPass pass;

        public override void Create()
        {
            pass?.Dispose();
            pass = copyDepthShader ? new RefreshDepthPass(copyDepthShader) : null;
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
            if (scene.name == sceneName || (sceneName == "Map1_Showcase" && scene.name == "MainMenu"))
                renderer.EnqueuePass(pass);
        }

        protected override void Dispose(bool disposing)
        {
            pass?.Dispose();
            pass = null;
        }

        private sealed class RefreshDepthPass : ScriptableRenderPass
        {
            private const string PassName = "Refresh Opaque Depth for Fog";
            private readonly CopyDepthPass copy;

            public RefreshDepthPass(Shader shader)
            {
                renderPassEvent = RenderPassEvent.BeforeRenderingTransparents;
                ConfigureInput(ScriptableRenderPassInput.Depth);
                copy = new CopyDepthPass(renderPassEvent, shader, customPassName: PassName);
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                UniversalResourceData resources = frameData.Get<UniversalResourceData>();
                TextureHandle source = resources.activeDepthTexture;
                TextureHandle destination = resources.cameraDepthTexture;
                if (!source.IsValid() || !destination.IsValid() || source.Equals(destination))
                    return;

                // SSAO can request a prepass snapshot. Fog needs the completed opaque depth,
                // including grass drawn as GPU instances in the forward pass.
                copy.Render(renderGraph, frameData, destination, source, bindAsCameraDepth: true, passName: PassName);
            }

            public void Dispose()
            {
                copy.Dispose();
            }
        }
    }
}