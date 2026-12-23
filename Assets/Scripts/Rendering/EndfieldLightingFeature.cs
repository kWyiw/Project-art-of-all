using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ProjectArtOfAll.Rendering
{
    /// <summary>
    /// Zero-copy, MSAA-preserving URP ScriptableRendererFeature for Arknights: Endfield-style
    /// crisp contact shadows and Talos-II alpine atmospheric haze.
    /// Automatically skipped whenever <see cref="EndfieldLightingVolume"/> is inactive in the camera's Volume stack.
    /// </summary>
    public sealed class EndfieldLightingFeature : ScriptableRendererFeature
    {
        [SerializeField] private Shader atmosphereShader;

        private Material passMaterial;
        private ContactShadowPass contactShadowPass;
        private AlpineAtmospherePass atmospherePass;

        private static readonly int ContactShadowParamsId = Shader.PropertyToID("_EndfieldContactParams");
        private static readonly int ContactShadowTintId = Shader.PropertyToID("_EndfieldContactTint");
        private static readonly int PitMistParamsId = Shader.PropertyToID("_EndfieldPitMistParams");
        private static readonly int PitMistUpperColorId = Shader.PropertyToID("_EndfieldPitMistUpperColor");
        private static readonly int PitMistDeepColorId = Shader.PropertyToID("_EndfieldPitMistDeepColor");
        private static readonly int RadialHazeParamsId = Shader.PropertyToID("_EndfieldRadialHazeParams");
        private static readonly int StageCenterXZId = Shader.PropertyToID("_EndfieldStageCenterXZ");
        private static readonly int RadialHazeColorId = Shader.PropertyToID("_EndfieldRadialHazeColor");
        private static readonly int SunScatterColorId = Shader.PropertyToID("_EndfieldSunScatterColor");
        private static readonly int SunScatterParamsId = Shader.PropertyToID("_EndfieldSunScatterParams");
        private static readonly int SunDirWSId = Shader.PropertyToID("_EndfieldSunDirWS");
        private static readonly int BlitScaleBiasId = Shader.PropertyToID("_BlitScaleBias");

        public override void Create()
        {
            if (atmosphereShader == null)
            {
                atmosphereShader = Shader.Find("Hidden/ProjectArtOfAll/EndfieldAtmospherePass");
            }

            if (atmosphereShader != null)
            {
                passMaterial = CoreUtils.CreateEngineMaterial(atmosphereShader);
            }

            contactShadowPass = new ContactShadowPass
            {
                renderPassEvent = RenderPassEvent.BeforeRenderingTransparents
            };

            atmospherePass = new AlpineAtmospherePass
            {
                renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing
            };
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (renderingData.cameraData.isPreviewCamera)
            {
                return;
            }

            if (!renderingData.cameraData.postProcessEnabled)
            {
                return;
            }

            VolumeStack stack = VolumeManager.instance != null ? VolumeManager.instance.stack : null;
            EndfieldLightingVolume volume = stack != null ? stack.GetComponent<EndfieldLightingVolume>() : null;
            if (volume == null || !volume.IsActive())
            {
                return;
            }

            if (passMaterial == null)
            {
                if (atmosphereShader == null)
                {
                    atmosphereShader = Shader.Find("Hidden/ProjectArtOfAll/EndfieldAtmospherePass");
                }

                if (atmosphereShader == null)
                {
                    return;
                }

                passMaterial = CoreUtils.CreateEngineMaterial(atmosphereShader);
            }

            Vector3 sunDirWS = ResolveSunDirection(ref renderingData);

            if (volume.contactShadowIntensity.value > 0.001f)
            {
                contactShadowPass.Setup(passMaterial, volume, sunDirWS);
                renderer.EnqueuePass(contactShadowPass);
            }

            if (volume.pitMistIntensity.value > 0.001f ||
                volume.radialHazeIntensity.value > 0.001f ||
                volume.sunScatterIntensity.value > 0.001f)
            {
                atmospherePass.Setup(passMaterial, volume, sunDirWS);
                renderer.EnqueuePass(atmospherePass);
            }
        }

        protected override void Dispose(bool disposing)
        {
            CoreUtils.Destroy(passMaterial);
            passMaterial = null;
        }

        private static Vector3 ResolveSunDirection(ref RenderingData renderingData)
        {
            int mainLightIndex = renderingData.lightData.mainLightIndex;
            if (mainLightIndex >= 0 && mainLightIndex < renderingData.lightData.visibleLights.Length)
            {
                VisibleLight mainLight = renderingData.lightData.visibleLights[mainLightIndex];
                // Vector pointing TOWARD the directional sun
                return -((Vector3)mainLight.localToWorldMatrix.GetColumn(2)).normalized;
            }

            return new Vector3(-0.27f, 0.47f, -0.84f).normalized;
        }

        private sealed class ContactShadowPass : ScriptableRenderPass
        {
            private static readonly ProfilingSampler Sampler = new ProfilingSampler("Endfield Contact Shadows");
            private static readonly MaterialPropertyBlock Block = new MaterialPropertyBlock();

            private Material material;
            private EndfieldLightingVolume volume;
            private Vector3 sunDirWS;

            public ContactShadowPass()
            {
                ConfigureInput(ScriptableRenderPassInput.Depth);
            }

            public void Setup(Material mat, EndfieldLightingVolume vol, Vector3 sunDir)
            {
                material = mat;
                volume = vol;
                sunDirWS = sunDir;
            }

            public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
            {
                if (material == null || volume == null)
                {
                    return;
                }

                CommandBuffer cmd = CommandBufferPool.Get();
                using (new ProfilingScope(cmd, Sampler))
                {
                    Block.Clear();
                    Block.SetVector(BlitScaleBiasId, new Vector4(1f, 1f, 0f, 0f));
                    Block.SetVector(ContactShadowParamsId, new Vector4(
                        volume.contactShadowIntensity.value,
                        volume.contactShadowLength.value,
                        volume.contactShadowThickness.value,
                        volume.contactShadowBias.value));
                    Block.SetColor(ContactShadowTintId, volume.contactShadowTint.value);
                    Block.SetVector(SunDirWSId, new Vector4(sunDirWS.x, sunDirWS.y, sunDirWS.z, 0f));

                    CoreUtils.SetRenderTarget(cmd, renderingData.cameraData.renderer.cameraColorTargetHandle);
                    cmd.DrawProcedural(Matrix4x4.identity, material, 0, MeshTopology.Triangles, 3, 1, Block);
                }

                context.ExecuteCommandBuffer(cmd);
                CommandBufferPool.Release(cmd);
            }
        }

        private sealed class AlpineAtmospherePass : ScriptableRenderPass
        {
            private static readonly ProfilingSampler Sampler = new ProfilingSampler("Endfield Alpine Atmosphere");
            private static readonly MaterialPropertyBlock Block = new MaterialPropertyBlock();

            private Material material;
            private EndfieldLightingVolume volume;
            private Vector3 sunDirWS;

            public AlpineAtmospherePass()
            {
                ConfigureInput(ScriptableRenderPassInput.Depth);
            }

            public void Setup(Material mat, EndfieldLightingVolume vol, Vector3 sunDir)
            {
                material = mat;
                volume = vol;
                sunDirWS = sunDir;
            }

            public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
            {
                if (material == null || volume == null)
                {
                    return;
                }

                CommandBuffer cmd = CommandBufferPool.Get();
                using (new ProfilingScope(cmd, Sampler))
                {
                    Block.Clear();
                    Block.SetVector(BlitScaleBiasId, new Vector4(1f, 1f, 0f, 0f));
                    Block.SetVector(PitMistParamsId, new Vector4(
                        volume.pitMistIntensity.value,
                        volume.pitMistTopY.value,
                        volume.pitMistBottomY.value,
                        0f));
                    Block.SetColor(PitMistUpperColorId, volume.pitMistUpperColor.value);
                    Block.SetColor(PitMistDeepColorId, volume.pitMistDeepColor.value);
                    Block.SetVector(RadialHazeParamsId, new Vector4(
                        volume.radialHazeIntensity.value,
                        volume.radialHazeStartRadius.value,
                        volume.radialHazeEndRadius.value,
                        0f));
                    Vector2 center = volume.stageCenterXZ.value;
                    Block.SetVector(StageCenterXZId, new Vector4(center.x, center.y, 0f, 0f));
                    Block.SetColor(RadialHazeColorId, volume.radialHazeColor.value);
                    Block.SetColor(SunScatterColorId, volume.sunScatterColor.value);
                    Block.SetVector(SunScatterParamsId, new Vector4(
                        volume.sunScatterIntensity.value,
                        volume.sunScatterPower.value,
                        0f,
                        0f));
                    Block.SetVector(SunDirWSId, new Vector4(sunDirWS.x, sunDirWS.y, sunDirWS.z, 0f));

                    CoreUtils.SetRenderTarget(cmd, renderingData.cameraData.renderer.cameraColorTargetHandle);
                    cmd.DrawProcedural(Matrix4x4.identity, material, 1, MeshTopology.Triangles, 3, 1, Block);
                }

                context.ExecuteCommandBuffer(cmd);
                CommandBufferPool.Release(cmd);
            }
        }
    }
}
