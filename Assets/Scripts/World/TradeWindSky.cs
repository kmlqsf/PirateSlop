using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PirateSlop.World
{
    [DefaultExecutionOrder(1100)]
    public sealed class TradeWindSky : MonoBehaviour
    {
        static readonly int Weather = Shader.PropertyToID("_Weather");
        static readonly int Sunward = Shader.PropertyToID("_Sunward");
        static readonly int Surf = Shader.PropertyToID("_MainOceanSurf");
        Material material;
        Mesh screen, volumes;
        RenderTexture density;
        CommandBuffer commands;
        int volumePass, maskPass, softenPass;
        const float SunSpan = 12288f;
        RenderTexture mask, shade;
        Light sun;
        UniversalAdditionalLightData sunData;
        Vector2 oldSize, oldOffset;
        float nextShadow;
        Vector3 lastSun;
        Matrix4x4 heading;

        public static void Create(Transform parent, int seed)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            var template = Resources.Load<Material>("MainOcean/TradeWind");
            var banks = Resources.Load<Mesh>("MainOcean/Cumulus");
            if (template == null || banks == null) return;
            var go = new GameObject("TradeWindClouds");
            go.transform.SetParent(parent, false);
            var sky = go.AddComponent<TradeWindSky>();
            sky.material = new Material(template);
            sky.volumes = banks;
            sky.volumePass = sky.material.FindPass("CloudVolume");
            sky.heading = Matrix4x4.Rotate(Quaternion.Euler(0, seed % 360, 0));
            sky.maskPass = sky.material.FindPass("CloudSilhouette");
            sky.softenPass = sky.material.FindPass("SoftSunlight");
            sky.commands = new CommandBuffer { name = "Trade wind cloud lighting" };
            sky.density = new RenderTexture(960, 540, 16, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear)
            {
                name = "Cloud lighting and coverage", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
            };
            sky.density.Create();
            sky.material.SetTexture("_CloudBuffer", sky.density);
            sky.material.SetVector("_CloudPixel", new Vector4(1f / sky.density.width, 1f / sky.density.height, 0, 0));
            sky.screen = new Mesh
            {
                name = "TradeWindScreen",
                vertices = new[] { new Vector3(-1,-1,0), new Vector3(-1,3,0), new Vector3(3,-1,0) },
                triangles = new[] { 0,1,2 },
                bounds = new Bounds(Vector3.zero, Vector3.one * 32)
            };
            sky.screen.UploadMeshData(true);
        }

        void OnEnable() => RenderPipelineManager.beginCameraRendering += Draw;

        void Draw(ScriptableRenderContext context, Camera camera)
        {
            if (material == null || volumePass < 0 || camera.orthographic ||
                camera.cameraType != CameraType.Game && camera.cameraType != CameraType.SceneView) return;
            var sky = TestSkyDayNight.Active;
            if (sky == null) return;
            var storm = StormVolumeController.Instance;
            bool maskClouds = storm != null && storm.Ready && storm.TestCloudWall;
            if (!maskClouds && sky.Overcast >= .995f) return;
            var view = camera.worldToCameraMatrix;
            view.SetColumn(3, new Vector4(0, 0, 0, 1));
            var projection = camera.nonJitteredProjectionMatrix * view;
            var eye = camera.transform.position;
            material.SetMatrix("_CloudProjection", projection);
            material.SetMatrix("_CloudInverse", projection.inverse);
            material.SetVector("_CloudEye", eye);
            material.SetVector("_FrontCircle", maskClouds
                ? new Vector4(storm.CurrentCenter.x, storm.CurrentCenter.z, storm.CurrentRadius, storm.WaterLevel)
                : Vector4.zero);
            if (!density.IsCreated()) density.Create();
            commands.Clear();
            commands.SetRenderTarget(density);
            commands.ClearRenderTarget(true, true, Color.clear);
            if (sky.Overcast < .995f) commands.DrawMesh(volumes, heading, material, 0, volumePass);
            context.ExecuteCommandBuffer(commands);
            Graphics.DrawMesh(screen, Matrix4x4.Translate(eye), material, 0, camera, 0, null,
                ShadowCastingMode.Off, false, null, LightProbeUsage.Off);
        }

        static RenderTexture ShadowTexture(string label)
        {
            var format = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.R8) ? RenderTextureFormat.R8 : RenderTextureFormat.ARGB32;
            var target = new RenderTexture(192, 192, 0, format, RenderTextureReadWrite.Linear)
            {
                name = label, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
            };
            target.Create();
            return target;
        }

        void UpdateSunlight(TestSkyDayNight sky, Vector3 direction, float clock)
        {
            float mist = Mathf.Clamp(SeaMistRendererFeature.DensityMultiplier / SeaMistRendererFeature.DefaultDensityMultiplier, 0f, 1.6f);
            float strength = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.08f,.52f,direction.y)) * (1f - sky.Overcast) * (1f - sky.NightSky);
            material.SetVector("_Atmosphere", new Vector4(strength, mist, 0, 0));
            if (maskPass < 0 || softenPass < 0) return;
            if (sun != sky.Sun)
            {
                ReleaseSunlight();
                if (sky.Sun.cookie != null) return;
                sun = sky.Sun;
                sunData = sun.GetUniversalAdditionalLightData();
                oldSize = sunData.lightCookieSize;
                oldOffset = sunData.lightCookieOffset;
                sunData.lightCookieSize = Vector2.one * SunSpan;
                if (mask == null)
                {
                    mask = ShadowTexture("Cloud projection");
                    shade = ShadowTexture("Filtered cloud shadows");
                    material.SetTexture("_CloudMask", mask);
                    material.SetTexture("_CloudShade", shade);
                }
                nextShadow = -1;
            }
            if (strength < .002f)
            {
                if (sun.cookie == shade) sun.cookie = null;
                nextShadow = -1;
                return;
            }
            if (clock < nextShadow && clock >= nextShadow - .17f && Vector3.Dot(direction,lastSun) > .99999f &&
                mask.IsCreated() && shade.IsCreated()) return;
            nextShadow = clock + .16f;
            lastSun = direction;
            if (!mask.IsCreated()) mask.Create();
            if (!shade.IsCreated()) shade.Create();
            var view = sun.transform.worldToLocalMatrix;
            var camera = Camera.main;
            var eye = camera == null ? Vector3.zero : camera.transform.position;
            sunData.lightCookieOffset = new Vector2(view.m03, view.m13);
            material.SetMatrix("_ToSun", view);
            material.SetVector("_ShadowAnchor", new Vector4(eye.x*.54f, 0, eye.z*.54f, 1f / SunSpan));
            commands.Clear();
            commands.SetRenderTarget(mask);
            commands.ClearRenderTarget(false, true, Color.clear);
            commands.DrawMesh(volumes, heading, material, 0, maskPass);
            commands.SetRenderTarget(shade);
            commands.DrawMesh(screen, Matrix4x4.identity, material, 0, softenPass);
            Graphics.ExecuteCommandBuffer(commands);
            sun.cookie = shade;
        }

        void ReleaseSunlight()
        {
            if (sun != null && sun.cookie == shade) sun.cookie = null;
            if (sunData != null)
            {
                sunData.lightCookieSize = oldSize;
                sunData.lightCookieOffset = oldOffset;
            }
            sun = null;
            sunData = null;
        }

        void LateUpdate()
        {
            var sky = TestSkyDayNight.Active;
            if (sky == null || material == null) return;
            float clock = OceanSurface.Instance != null ? OceanSurface.Instance.WaveTime : Time.time;
            material.SetVector(Weather, new Vector4(clock, sky.Sunset, sky.Overcast, sky.Flash));
            var light = -sky.Sun.transform.forward;
            material.SetVector(Sunward, new Vector4(light.x, light.y, light.z, sky.NightSky));
            UpdateSunlight(sky, light, clock);
            Shader.SetGlobalVector(Surf, new Vector4(1f, sky.Overcast, sky.ClearDay, clock));
        }

        void OnDisable()
        {
            ReleaseSunlight();
            RenderPipelineManager.beginCameraRendering -= Draw;
            Shader.SetGlobalVector(Surf, Vector4.zero);
        }

        void OnDestroy()
        {
            commands?.Release();
            if (mask != null) { mask.Release(); Destroy(mask); }
            if (shade != null) { shade.Release(); Destroy(shade); }
            if (density != null)
            {
                density.Release();
                Destroy(density);
            }
            if (screen != null) Destroy(screen);
            if (material != null) Destroy(material);
        }
    }
}
