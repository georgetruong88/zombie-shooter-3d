using UnityEngine;
using UnityEngine.Rendering.PostProcessing;

namespace ZombieShooter
{
    /// <summary>
    /// Cinematic post-processing (Post Processing Stack v2): ACES tonemapping with a cold night grade,
    /// bloom on lamps/fire/muzzle flashes, ambient occlusion, vignette, subtle chromatic aberration and film grain.
    /// Also tightens the vignette when the player is hurt (tunnel vision).
    /// </summary>
    public static class PostFX
    {
        static Vignette _vignette;
        static ColorGrading _grading;
        static float _baseVignette;
        const float BaseExposure = 0.55f;

        public static void Setup(Camera cam, Transform parent, bool low, float temperature = -14f)
        {
            var refs = Resources.Load<GameRefs>("GameRefs");
            if (refs == null || refs.PostProcessResources == null)
            {
                Debug.LogWarning("[PostFX] GameRefs/PostProcessResources missing - post-processing disabled");
                return;
            }

            // Add the layer while the camera is inactive so it never enables without its resources.
            bool wasActive = cam.gameObject.activeSelf;
            cam.gameObject.SetActive(false);
            var layer = cam.gameObject.AddComponent<PostProcessLayer>();
            layer.Init(refs.PostProcessResources);
            layer.volumeTrigger = cam.transform;
            layer.volumeLayer = ~0;
            layer.antialiasingMode = PostProcessLayer.Antialiasing.FastApproximateAntialiasing;
            layer.fastApproximateAntialiasing.fastMode = low;
            cam.gameObject.SetActive(wasActive);

            var profile = ScriptableObject.CreateInstance<PostProcessProfile>();

            var grading = profile.AddSettings<ColorGrading>();
            grading.gradingMode.Override(GradingMode.HighDefinitionRange);
            grading.tonemapper.Override(Tonemapper.ACES);
            grading.postExposure.Override(BaseExposure + Settings.Brightness);   // Settings > Brightness offsets it
            _grading = grading;
            grading.temperature.Override(temperature);   // per map: cold moonlight, colder hospital, warm dawn
            grading.tint.Override(4f);
            grading.saturation.Override(-18f);      // bleak, desaturated
            grading.contrast.Override(18f);
            grading.lift.Override(new Vector4(0.96f, 1f, 1.04f, -0.02f));   // blue-ish crushed shadows
            grading.gain.Override(new Vector4(1.04f, 1f, 0.95f, 0f));       // warm highlights (sodium lamps)

            var bloom = profile.AddSettings<Bloom>();
            bloom.intensity.Override(low ? 1.5f : 2.6f);
            bloom.threshold.Override(1.05f);
            bloom.softKnee.Override(0.6f);
            bloom.diffusion.Override(7.5f);
            bloom.color.Override(new Color(1f, 0.9f, 0.8f));
            bloom.fastMode.Override(low);

            if (!low)
            {
                var ao = profile.AddSettings<AmbientOcclusion>();
                ao.mode.Override(AmbientOcclusionMode.MultiScaleVolumetricObscurance);
                ao.intensity.Override(0.85f);
                ao.thicknessModifier.Override(1.4f);
                ao.color.Override(Color.black);

                var ca = profile.AddSettings<ChromaticAberration>();
                ca.intensity.Override(0.07f);
            }

            _vignette = profile.AddSettings<Vignette>();
            _baseVignette = 0.38f;
            _vignette.intensity.Override(_baseVignette);
            _vignette.smoothness.Override(0.45f);
            _vignette.roundness.Override(0.9f);
            _vignette.color.Override(Color.black);

            var grain = profile.AddSettings<Grain>();
            grain.intensity.Override(0.22f);
            grain.size.Override(0.75f);
            grain.colored.Override(false);
            grain.lumContrib.Override(0.7f);

            var go = new GameObject("PostFX Volume");
            go.transform.SetParent(parent, false);
            var volume = go.AddComponent<PostProcessVolume>();
            volume.isGlobal = true;
            volume.priority = 10f;
            volume.sharedProfile = profile;
        }

        /// <summary>Settings > Brightness: exposure offset (-1..+1 stops) on top of the per-map grade.</summary>
        public static void SetBrightness(float offset)
        {
            if (_grading != null) _grading.postExposure.value = BaseExposure + offset;
        }

        /// <summary>Tightens the (black) vignette as the player takes damage (0..1); the HUD adds the red tint.</summary>
        public static void SetPain(float amount)
        {
            if (_vignette == null) return;
            amount = Mathf.Clamp01(amount);
            _vignette.intensity.value = Mathf.Lerp(_baseVignette, 0.5f, amount);
        }
    }
}
