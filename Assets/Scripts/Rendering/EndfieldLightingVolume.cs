using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ProjectArtOfAll.Rendering
{
    /// <summary>
    /// Volume-driven atmospheric &amp; contact-shadow profile inspired by Arknights: Endfield
    /// (Plan A: Talos-II crisp alpine / snow-valley daylight).
    /// Inactive by default so scenes without an enabled override incur zero render-pass cost.
    /// </summary>
    [Serializable, VolumeComponentMenu("Project Art of All/Endfield Alpine Lighting")]
    public sealed class EndfieldLightingVolume : VolumeComponent, IPostProcessComponent
    {
        [Header("Master Toggle")]
        public BoolParameter enableEffect = new BoolParameter(false);

        [Header("Screen-Space Contact Shadows (Grounding)")]
        public ClampedFloatParameter contactShadowIntensity = new ClampedFloatParameter(0.56f, 0f, 1f);
        public ClampedFloatParameter contactShadowLength = new ClampedFloatParameter(0.85f, 0.1f, 3.0f);
        public ClampedFloatParameter contactShadowThickness = new ClampedFloatParameter(0.45f, 0.05f, 2.0f);
        public ClampedFloatParameter contactShadowBias = new ClampedFloatParameter(0.035f, 0.005f, 0.25f);
        public ColorParameter contactShadowTint = new ColorParameter(new Color(0.28f, 0.40f, 0.58f, 1f), false, false, true);

        [Header("Sunken Pit & Low-Elevation Glacier Mist")]
        public ClampedFloatParameter pitMistIntensity = new ClampedFloatParameter(0.76f, 0f, 1f);
        public FloatParameter pitMistTopY = new FloatParameter(-0.55f);
        public FloatParameter pitMistBottomY = new FloatParameter(-8.5f);
        public ColorParameter pitMistUpperColor = new ColorParameter(new Color(0.68f, 0.80f, 0.92f, 1f), true, false, true);
        public ColorParameter pitMistDeepColor = new ColorParameter(new Color(0.19f, 0.29f, 0.42f, 1f), true, false, true);

        [Header("Outer Alpine Aerial Perspective")]
        public ClampedFloatParameter radialHazeIntensity = new ClampedFloatParameter(0.28f, 0f, 1f);
        public FloatParameter radialHazeStartRadius = new FloatParameter(36.0f);
        public FloatParameter radialHazeEndRadius = new FloatParameter(78.0f);
        public Vector2Parameter stageCenterXZ = new Vector2Parameter(new Vector2(0.81f, 0.81f));
        public ColorParameter radialHazeColor = new ColorParameter(new Color(0.78f, 0.86f, 0.94f, 1f), true, false, true);

        [Header("Directional Alpine Sunlight Scatter")]
        public ClampedFloatParameter sunScatterIntensity = new ClampedFloatParameter(0.18f, 0f, 1f);
        public ColorParameter sunScatterColor = new ColorParameter(new Color(1.18f, 1.06f, 0.88f, 1f), true, false, true);
        public ClampedFloatParameter sunScatterPower = new ClampedFloatParameter(2.2f, 0.5f, 8.0f);

        [Header("World-Space Volumetric Sun Shafts (Shadow-Clipped)")]
        public ClampedFloatParameter volumetricShaftIntensity = new ClampedFloatParameter(0.0f, 0f, 1.5f);
        public ColorParameter volumetricShaftColor = new ColorParameter(new Color(1.38f, 1.24f, 0.98f, 1f), true, false, true);
        public FloatParameter volumetricShaftMinY = new FloatParameter(-7.5f);
        public FloatParameter volumetricShaftMaxY = new FloatParameter(10.5f);
        public ClampedFloatParameter volumetricShaftBreakStrength = new ClampedFloatParameter(0.72f, 0f, 1f);
        public ClampedFloatParameter volumetricShaftBandScale = new ClampedFloatParameter(0.042f, 0.01f, 0.12f);
        public ClampedFloatParameter volumetricShaftPitBoost = new ClampedFloatParameter(1.65f, 0.5f, 3.0f);
        public ClampedFloatParameter volumetricShaftBoardProtect = new ClampedFloatParameter(0.58f, 0f, 1f);
        public ClampedFloatParameter volumetricShaftPointLightScatter = new ClampedFloatParameter(0.55f, 0f, 2.0f);
        public ClampedFloatParameter volumetricShaftDriftSpeed = new ClampedFloatParameter(0.16f, 0f, 1.0f);

        public bool IsActive()
        {
            if (!active || !enableEffect.value)
            {
                return false;
            }

            return contactShadowIntensity.value > 0.001f ||
                   pitMistIntensity.value > 0.001f ||
                   radialHazeIntensity.value > 0.001f ||
                   sunScatterIntensity.value > 0.001f ||
                   volumetricShaftIntensity.value > 0.001f;
        }

        public bool IsTileCompatible() => false;
    }
}
