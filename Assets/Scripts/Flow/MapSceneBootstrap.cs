using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectArtOfAll.Flow
{
    /// <summary>
    /// Each physical map scene owns one baked board. This component makes opening
    /// Map1 or Map2 directly in the editor behave like entering it from the lobby.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MapSceneBootstrap : MonoBehaviour
    {
        [SerializeField] private string mapId = MapCatalog.SweetRingId;

        public string MapId => mapId;

        private void Awake()
        {
            if (MapCatalog.Get(mapId) == null)
            {
                Debug.LogError(string.Concat(
                    "[Map] Invalid map id on scene '",
                    gameObject.scene.name,
                    "': ",
                    mapId));
                return;
            }

            GameSession.SelectedMapId = mapId;
        }

        private void Start()
        {
            ApplySunAndUpdateEnvironment();
            StartCoroutine(VerifyLightingNextFrame());
        }

        private IEnumerator VerifyLightingNextFrame()
        {
            yield return null;
            ApplySunAndUpdateEnvironment();

            if (RenderSettings.ambientMode == AmbientMode.Skybox)
            {
                Vector3[] directions = { Vector3.up, Vector3.down };
                Color[] results = new Color[2];
                RenderSettings.ambientProbe.Evaluate(directions, results);
                if (results[0].maxColorComponent < 0.05f && results[1].maxColorComponent < 0.05f)
                {
                    RenderSettings.ambientMode = AmbientMode.Trilight;
                    RenderSettings.ambientSkyColor = new Color(0.48f, 0.54f, 0.62f, 1f);
                    RenderSettings.ambientEquatorColor = new Color(0.36f, 0.38f, 0.40f, 1f);
                    RenderSettings.ambientGroundColor = new Color(0.20f, 0.19f, 0.17f, 1f);
                    RenderSettings.ambientIntensity = 1f;
                    DynamicGI.UpdateEnvironment();
                }
            }
        }

        private void ApplySunAndUpdateEnvironment()
        {
            if (RenderSettings.sun == null || RenderSettings.sun.gameObject.scene != gameObject.scene)
            {
                Light[] lights = FindObjectsOfType<Light>();
                for (int index = 0; index < lights.Length; index++)
                {
                    if (lights[index] != null &&
                        lights[index].type == LightType.Directional &&
                        lights[index].gameObject.scene == gameObject.scene)
                    {
                        RenderSettings.sun = lights[index];
                        break;
                    }
                }
            }

            DynamicGI.UpdateEnvironment();
        }

        /// <summary>Editor scene baker only.</summary>
        public void Configure(string id)
        {
            mapId = id;
        }
    }
}
