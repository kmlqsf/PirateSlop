using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PirateSlop.World
{
    [DefaultExecutionOrder(1000)]
    public sealed class TestSkyDayNight : MonoBehaviour
    {
        public static TestSkyDayNight Active { get; private set; }
        public UniversalRenderPipelineAsset Pipeline;
        public Volume Environment;
        public Light Sun;
        public Light Moon;
        [Range(0f, 1f)] public float TargetBlend;
        public float DayHazeDistance = 2800f, DuskHazeDistance = 4200f;
        public float CurrentBlend { get; private set; }
        public float Overcast { get; private set; }
        public float Flash { get; private set; }
        StormWeatherController weather;
        StormVolumeController weatherOwner;
        float velocity;
        VolumeProfile runtimeProfile;
        PhysicallyBasedSky sky;
        Fog skyFog;
        WhiteBalance balance;
        ColorAdjustments grade;
        RenderPipelineAsset previousPipeline;
        Material previousSkybox;
        Light previousSun;
        Texture previousReflection;
        DefaultReflectionMode previousReflectionMode;
        AmbientMode previousAmbientMode;
        SphericalHarmonicsL2 previousAmbientProbe;
        Color previousAmbientSky, previousAmbientEquator, previousAmbientGround, previousFogColor;
        float previousAmbientIntensity, previousReflectionIntensity, previousFogDensity;
        bool previousFog, initialized;
        readonly List<Light> disabledLights = new();
        Material waterMaterial;
        Color previousShallowColor, previousDeepColor, previousFoamColor;
        Texture previousWaterReflection;
        float previousUseWaterReflection;

        void OnEnable()
        {
            if (!Application.isPlaying || Pipeline == null || Environment == null || Sun == null || Moon == null) return;
            if (Active != null && Active != this) Active.enabled = false;
            previousPipeline = QualitySettings.renderPipeline;
            previousSkybox = RenderSettings.skybox;
            previousSun = RenderSettings.sun;
            previousReflection = RenderSettings.customReflectionTexture;
            previousReflectionMode = RenderSettings.defaultReflectionMode;
            previousAmbientMode = RenderSettings.ambientMode;
            previousAmbientProbe = RenderSettings.ambientProbe;
            previousAmbientSky = RenderSettings.ambientSkyColor;
            previousAmbientEquator = RenderSettings.ambientEquatorColor;
            previousAmbientGround = RenderSettings.ambientGroundColor;
            previousAmbientIntensity = RenderSettings.ambientIntensity;
            previousReflectionIntensity = RenderSettings.reflectionIntensity;
            previousFog = RenderSettings.fog;
            previousFogColor = RenderSettings.fogColor;
            previousFogDensity = RenderSettings.fogDensity;
            runtimeProfile = Environment.profile;
            runtimeProfile.TryGet(out sky);
            runtimeProfile.TryGet(out skyFog);
            runtimeProfile.TryGet(out balance);
            runtimeProfile.TryGet(out grade);
            if (sky == null) return;
            Environment.enabled = true;
            waterMaterial = OceanSurface.Instance != null ? OceanSurface.Instance.WaterMaterial : null;
            if (waterMaterial != null && waterMaterial.shader.name == "Custom/SimpleWaterURP")
            {
                previousShallowColor = waterMaterial.GetColor("_ShallowColor");
                previousDeepColor = waterMaterial.GetColor("_DeepColor");
                previousFoamColor = waterMaterial.GetColor("_FoamColor");
                previousWaterReflection = waterMaterial.GetTexture("_OceanReflection");
                previousUseWaterReflection = waterMaterial.GetFloat("_UseOceanReflection");
            }
            else waterMaterial = null;
            foreach (var light in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (light.type == LightType.Directional && light != Sun && light != Moon && light.enabled)
                {
                    disabledLights.Add(light);
                    light.enabled = false;
                }
            QualitySettings.renderPipeline = Pipeline;
            RenderSettings.ambientMode = AmbientMode.Skybox;
            RenderSettings.ambientIntensity = 1f;
            CurrentBlend = Mathf.Clamp01(TargetBlend);
            initialized = true;
            Active = this;
            ApplyLighting();
        }

        void LateUpdate()
        {
            if (!initialized) return;
            TargetBlend = Mathf.Clamp01(TargetBlend);
            CurrentBlend = Mathf.SmoothDamp(CurrentBlend, TargetBlend, ref velocity, .35f, Mathf.Infinity, Time.unscaledDeltaTime);
            ApplyLighting();
        }

        public void ApplyLighting()
        {
            if (sky == null) return;
            float t = CurrentBlend;
            float sunset = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.15f, .62f, t));
            float dusk = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.48f, .70f, t));
            float night = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.70f, 1f, t));
            bool moonMain = t >= .70f;
            var storm = StormVolumeController.Instance;
            float daylightStyle = GameSettings.Look.sunlight * .01f * (1f - sunset);
            var sunRotation = Quaternion.Euler(Mathf.Lerp(55f - 16f * daylightStyle, -12f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / .70f))), -35f, 0f);
            bool gameplay = storm != null && storm.TestCloudWall && storm.Ready;
            var viewer = gameplay ? Camera.main : null;
            var world = ProceduralWorld.Instance;
            bool mainSea = gameplay && world != null && world.Layout != null && world.Layout.Points.Count > 0 && world.Layout.Points[0].Tag == MainOceanMap.Marker;
            float clearDay = mainSea ? (1f - sunset) * (1f - Overcast) : 0f;
            float cover = 0f;
            if (viewer != null)
            {
                var anchor = storm.CurrentCenter + Vector3.up * Mathf.Max(6000, storm.CurrentRadius * 1.5f);
                Vector3 position = viewer.transform.position;
                var direction = (anchor - position).normalized;
                var centeredSun = Quaternion.LookRotation(-direction, Vector3.forward);
                sunRotation = Quaternion.Slerp(centeredSun, sunRotation, sunset);
                Vector3 offset = position - storm.CurrentCenter;
                float clearance = storm.CurrentRadius - new Vector2(offset.x, offset.z).magnitude;
                float proximity = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(320f, 0f, clearance));
                float final = Mathf.SmoothStep(0f, .54f, Mathf.InverseLerp(1550f, 500f, storm.CurrentRadius));
                cover = final + (1f - final) * proximity;
            }
            Sun.transform.rotation = sunRotation;
            var daylight = gameplay
                ? Color.Lerp(new Color(1f, .983f, .945f), new Color(1f, .926f, .838f), daylightStyle)
                : Color.Lerp(new Color(1f, .96f, .87f), new Color(1f, .86f, .70f), daylightStyle);
            if (weatherOwner != storm)
            {
                weatherOwner = storm;
                weather = storm != null ? storm.GetComponent<StormWeatherController>() : null;
            }
            Overcast = Mathf.Lerp(Overcast, cover, 1f - Mathf.Exp(-Time.deltaTime * 2.4f));
            float flash = weather != null && weather.isActiveAndEnabled ? weather.SkyFlash * cover : 0f;
            Flash = Mathf.Max(flash, Flash * Mathf.Exp(-Time.deltaTime * 8f));
            daylight = Color.Lerp(daylight, new Color(1f, .925f, .792f), clearDay * .64f);
            Sun.color = Color.Lerp(daylight, new Color(1f, .48f, .22f), sunset);
            Sun.intensity = Mathf.Lerp(3.03f, .8f, sunset) * (1f - dusk);
            Sun.color = Color.Lerp(Sun.color, new Color(.71f, .80f, 1f), Overcast * .89f);
            Sun.color = Color.Lerp(Sun.color, new Color(.85f, .72f, 1f), Flash);
            Sun.intensity *= 1f - .51f * Overcast + .62f * Flash;
            Sun.enabled = !moonMain;
            Moon.transform.rotation = Quaternion.Euler(Mathf.Lerp(18f, 24f, night), -55f, 0f);
            Moon.color = new Color(.88f, .93f, 1f);
            Moon.intensity = .30f * night;
            Moon.enabled = moonMain;
            RenderSettings.sun = moonMain ? Moon : Sun;
            sky.moonBody.Override(moonMain);
            sky.exposure.Override(Mathf.Lerp(gameplay ? .48f * (1f - sunset) : 0f, -3.5f, night) - .38f * Overcast);
            bool gameWeather = storm != null && !storm.IsMenuPreview;
            var horizon = Color.Lerp(gameWeather ? new Color(.94f, .97f, 1f) : Color.white, new Color(1f, .92f, .84f), daylightStyle);
            var zenith = Color.Lerp(gameWeather ? new Color(.46f, .74f, 1f) : Color.white, new Color(.39f, .64f, .95f), daylightStyle);
            if (gameplay)
            {
                horizon = Color.Lerp(new Color(.72f, .9f, 1f), new Color(.93f, .88f, .85f), sunset);
                zenith = Color.Lerp(new Color(.29f, .65f, 1f), zenith, sunset);
            }
            horizon = Color.Lerp(horizon, new Color(.86f, .942f, 1f), clearDay * .72f);
            zenith = Color.Lerp(zenith, new Color(.17f, .54f, .98f), clearDay);
            horizon = Color.Lerp(horizon, new Color(.55f, .65f, .84f), Overcast);
            zenith = Color.Lerp(zenith, new Color(.35f, .41f, .64f), Overcast);
            sky.horizonTint.Override(Color.Lerp(horizon, new Color(.68f, .76f, .92f), night));
            sky.zenithTint.Override(Color.Lerp(zenith, new Color(.55f, .67f, .9f), night));
            if (gameplay)
            {
                float daylightGrade = 1f - sunset;
                balance?.temperature.Override(-6f * daylightGrade + 4f * clearDay - 5f * Overcast);
                grade?.postExposure.Override(.16f * daylightGrade + .09f * Overcast);
            }
            float ambientRise = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.28f, .48f, t));
            float ambientNight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.58f, 1f, t));
            Color ambient = Color.Lerp(new Color(.30f, .29f, .30f).linear, new Color(.25f, .29f, .38f).linear * .5f, ambientNight);
            Color floor = gameplay ? new Color(.047f, .072f, .108f) : new Color(.012f, .020f, .034f) * daylightStyle;
            floor = Color.Lerp(floor, new Color(.049f, .064f, .112f), Overcast);
            floor = Color.Lerp(floor, new Color(.053f, .091f, .146f), clearDay);
            sky.ambientFloor.Override(Color.Lerp(floor, ambient, ambientRise).gamma);
            RenderSettings.reflectionIntensity = Mathf.Lerp(1f, .6f, night);
            if (waterMaterial != null)
            {
                float waterBrightness = Mathf.Lerp(1f, .18f, night);
                waterMaterial.SetColor("_ShallowColor", DimWater(previousShallowColor, waterBrightness));
                waterMaterial.SetColor("_DeepColor", DimWater(previousDeepColor, waterBrightness));
                waterMaterial.SetColor("_FoamColor", DimWater(previousFoamColor, waterBrightness));
                var reflection = RenderSettings.customReflectionTexture;
                bool dynamicReflection = RenderSettings.defaultReflectionMode == DefaultReflectionMode.Custom && reflection != null && reflection.dimension == TextureDimension.Cube;
                if (dynamicReflection) waterMaterial.SetTexture("_OceanReflection", reflection);
                waterMaterial.SetFloat("_UseOceanReflection", dynamicReflection ? 1f : 0f);
            }
            RenderSettings.fog = false;
            if (skyFog != null)
            {
                float fogScale = SeaMistRendererFeature.DensityMultiplier / SeaMistRendererFeature.DefaultDensityMultiplier;
                skyFog.enabled.Override(fogScale > .001f);
                skyFog.meanFreePath.Override(Mathf.Lerp(gameWeather ? Mathf.Max(DayHazeDistance, gameplay ? 4000f : 6500f) : DayHazeDistance, DuskHazeDistance, dusk) / Mathf.Max(.001f, fogScale));
            }
        }

        static Color DimWater(Color color, float brightness)
        {
            return new Color(color.r * brightness, color.g * brightness, color.b * brightness, color.a);
        }

        void OnDisable()
        {
            if (!initialized) return;
            initialized = false;
            if (Active == this) Active = null;
            Sun.enabled = false;
            Moon.enabled = false;
            Environment.enabled = false;
            if (waterMaterial != null)
            {
                waterMaterial.SetColor("_ShallowColor", previousShallowColor);
                waterMaterial.SetColor("_DeepColor", previousDeepColor);
                waterMaterial.SetColor("_FoamColor", previousFoamColor);
                waterMaterial.SetTexture("_OceanReflection", previousWaterReflection);
                waterMaterial.SetFloat("_UseOceanReflection", previousUseWaterReflection);
            }
            QualitySettings.renderPipeline = previousPipeline;
            foreach (var light in disabledLights) if (light != null) light.enabled = true;
            disabledLights.Clear();
            RenderSettings.skybox = previousSkybox;
            RenderSettings.sun = previousSun;
            RenderSettings.defaultReflectionMode = previousReflectionMode;
            RenderSettings.customReflectionTexture = previousReflection;
            RenderSettings.ambientMode = previousAmbientMode;
            RenderSettings.ambientProbe = previousAmbientProbe;
            RenderSettings.ambientSkyColor = previousAmbientSky;
            RenderSettings.ambientEquatorColor = previousAmbientEquator;
            RenderSettings.ambientGroundColor = previousAmbientGround;
            RenderSettings.ambientIntensity = previousAmbientIntensity;
            RenderSettings.reflectionIntensity = previousReflectionIntensity;
            RenderSettings.fog = previousFog;
            RenderSettings.fogColor = previousFogColor;
            RenderSettings.fogDensity = previousFogDensity;
            Shader.DisableKeyword("PHYSICALLY_BASED_SKY");
            Shader.DisableKeyword("VISUAL_ENVIRONMENT_DYNAMIC_SKY");
        }
    }
}
