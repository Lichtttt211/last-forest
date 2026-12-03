using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Map1Environment
{
    public sealed class WildernessColorGradeFeature : FullScreenPassRendererFeature
    {
        [SerializeField] private string sceneName = "Map1_Showcase";
        [SerializeField] private bool gameCamerasOnly;

        public bool GameCamerasOnly
        {
            get => gameCamerasOnly;
            set => gameCamerasOnly = value;
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            Camera camera = renderingData.cameraData.camera;
            if (gameCamerasOnly && (camera.cameraType != CameraType.Game ||
                renderingData.cameraData.renderType != CameraRenderType.Base ||
                !renderingData.cameraData.postProcessEnabled))
                return;

            Scene scene = (camera.cameraType == CameraType.SceneView || camera.gameObject.scene.name == "DontDestroyOnLoad")
                ? SceneManager.GetActiveScene()
                : camera.gameObject.scene;
            if (scene.name == sceneName || (sceneName == "Map1_Showcase" && scene.name == "MainMenu"))
                base.AddRenderPasses(renderer, ref renderingData);
        }
    }
}