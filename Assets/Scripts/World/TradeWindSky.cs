using UnityEngine;
using UnityEngine.Rendering;

namespace PirateSlop.World
{
    [DefaultExecutionOrder(1100)]
    public sealed class TradeWindSky : MonoBehaviour
    {
        static readonly int Weather = Shader.PropertyToID("_Weather");
        static readonly int Sunward = Shader.PropertyToID("_Sunward");
        static readonly int Surf = Shader.PropertyToID("_MainOceanSurf");
        Material material;
        Mesh mesh;

        public static void Create(Transform parent, int seed)
        {
            var template = Resources.Load<Material>("MainOcean/TradeWind");
            if (template == null || Application.isBatchMode && SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            var go = new GameObject("TradeWindClouds");
            go.transform.SetParent(parent, false);
            var sky = go.AddComponent<TradeWindSky>();
            sky.material = new Material(template);
            sky.mesh = Banks(seed);
        }

        void OnEnable() => RenderPipelineManager.beginCameraRendering += Draw;

        void Draw(ScriptableRenderContext context, Camera camera)
        {
            if (mesh == null || material == null || camera.cameraType != CameraType.Game && camera.cameraType != CameraType.SceneView) return;
            Graphics.DrawMesh(mesh, Matrix4x4.Translate(camera.transform.position), material, 0, camera, 0, null,
                ShadowCastingMode.Off, false, null, LightProbeUsage.Off);
        }

        static Mesh Banks(int seed)
        {
            var random = new MapRandom(unchecked((uint)seed ^ 0x259ae137u));
            const int count = 40;
            var vertices = new Vector3[count * 4];
            var uv = new Vector2[vertices.Length];
            var scale = new Vector2[vertices.Length];
            var indices = new int[count * 6];
            for (int i = 0; i < count; i++)
            {
                bool near = i >= 24, high = i >= 34;
                float angle = (high ? (i - 34) / 6f + .065f : near ? (i - 24) / 10f : i / 24f) * Mathf.PI * 2f + random.Range(-.095f, .095f);
                int tile = (i * 7 + (int)(random.Next() % 3)) % 16;
                bool flip = (random.Next() & 1) != 0;
                float width = high ? random.Range(.9f, 1.62f) : near ? random.Range(.45f, 1.03f) : random.Range(.17f, .55f);
                float height = width * (i % 5 == 0 ? .19f : near ? random.Range(.43f, .67f) : random.Range(.28f, .52f));
                float elevation = high ? random.Range(.66f, 1.45f) : near ? random.Range(.04f, .5f) : random.Range(-.043f, .108f);
                var dir = new Vector3(Mathf.Sin(angle), 0, Mathf.Cos(angle));
                var side = new Vector3(dir.z, 0, -dir.x);
                float depth = high ? 4600f : near ? 7500f : 17600f;
                for (int j = 0; j < 4; j++)
                {
                    float x = j & 1, y = j >> 1;
                    int k = i * 4 + j;
                    vertices[k] = (dir + side * ((x - .5f) * width) + Vector3.up * (elevation + y * height)) * depth;
                    uv[k] = new Vector2(tile % 4 + (flip ? 1f - x : x), tile / 4 + y) * .25f;
                    scale[k] = new Vector2(near ? 1f : 0f, i * 2.419f);
                }
                int t = i * 6, v = i * 4;
                indices[t] = v; indices[t + 1] = v + 2; indices[t + 2] = v + 1;
                indices[t + 3] = v + 2; indices[t + 4] = v + 3; indices[t + 5] = v + 1;
            }
            var result = new Mesh { name = "TradeWindBanks", vertices = vertices, uv = uv, uv2 = scale, triangles = indices };
            result.bounds = new Bounds(Vector3.zero, Vector3.one * 32);
            result.UploadMeshData(true);
            return result;
        }

        void LateUpdate()
        {
            var sky = TestSkyDayNight.Active;
            if (sky == null || material == null) return;
            float clock = OceanSurface.Instance != null ? OceanSurface.Instance.WaveTime : Time.time;
            material.SetVector(Weather, new Vector4(clock, sky.CurrentBlend, sky.Overcast, sky.Flash));
            material.SetVector(Sunward, -sky.Sun.transform.forward);
            Shader.SetGlobalVector(Surf, new Vector4(1f, sky.Overcast, (1f - sky.Overcast) * (1f - Mathf.SmoothStep(0, 1, sky.CurrentBlend * 2f)), clock));
        }

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= Draw;
            Shader.SetGlobalVector(Surf, Vector4.zero);
        }

        void OnDestroy()
        {
            if (mesh != null) Destroy(mesh);
            if (material != null) Destroy(material);
        }
    }
}
