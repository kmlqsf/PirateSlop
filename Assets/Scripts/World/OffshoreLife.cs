using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PirateSlop.World
{
    public sealed class OffshoreLife : MonoBehaviour
    {
        sealed class Reef
        {
            public Transform Root;
            public float Radius;
            public int Seed;
            public bool Flock, Wreck, Plant;
            public readonly List<Matrix4x4> Bushes = new List<Matrix4x4>();
            public readonly List<Matrix4x4> Ferns = new List<Matrix4x4>();
        }

        readonly List<Reef> reefs = new List<Reef>();
        readonly Matrix4x4[] bushes = new Matrix4x4[512], ferns = new Matrix4x4[512];
        readonly SeagullVisual[] flock = new SeagullVisual[5];
        MainOceanScenery catalog;
        Reef colony;
        float visibility;
        Camera viewer;

        public void Register(MainOceanScenery scenery, Transform root, string key, float radius)
        {
            catalog = scenery;
            int seed = Mathf.RoundToInt(root.position.x * 17f + root.position.z * 137f);
            bool wreck = key == "Reef_Prow" || key == "Reef_Graveyard" || key == "Reef_Castaway";
            bool flockSite = wreck || key == "Reef_Light" || key == "Reef_Watch" ||
                (key == "Reef_SplitCrown" || key == "Reef_Spires_B" || key == "Reef_JaggedBack") && (seed & 3) == 0;
            bool plant = key == "Reef_SplitCrown" || key == "Reef_LeaningTwins" || key == "Reef_JaggedBack" ||
                key == "Reef_Sailfin" && (seed & 1) == 0 || key == "Reef_Spires_A" && (seed & 3) != 0;
            if (plant || flockSite) reefs.Add(new Reef { Root = root, Radius = radius, Seed = seed, Wreck = wreck, Flock = flockSite, Plant = plant });
        }

        static void Grow(Reef reef)
        {
            reef.Plant = false;
            var rock = reef.Root.GetComponentInChildren<CoastalRockVisual>();
            if (rock == null || rock.transform.parent == null) return;
            var shape = rock.transform.parent.Find("CoastalCollision");
            if (shape == null || !shape.TryGetComponent<MeshCollider>(out var surface)) return;
            var random = new System.Random(reef.Seed);
            float Range(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());
            var bounds = surface.bounds;
            bool Surface(Vector3 p, out RaycastHit hit)
            {
                p.y = bounds.max.y + 2f;
                return surface.Raycast(new Ray(p, Vector3.down), out hit, bounds.size.y + 3f) &&
                    hit.point.y > reef.Root.position.y + 3.2f && hit.normal.y > .59f;
            }
            int patches = random.Next(2, 5);
            for (int attempt = 0; attempt < 36 && patches > 0; attempt++)
            {
                var sample = reef.Root.TransformPoint(new Vector3(Range(-.56f,.56f), 0, Range(-.16f,.16f)) * (reef.Radius / reef.Root.lossyScale.x));
                if (!Surface(sample, out var center)) continue;
                if (reef.Bushes.Exists(m => (m.MultiplyPoint3x4(Vector3.zero) - center.point).sqrMagnitude < 20f)) continue;
                patches--;
                float canopy = Range(1.1f, 2.15f);
                for (int i = 0; i < 17; i++)
                {
                    float d = Mathf.Sqrt(i) * 1.24f;
                    var point = center.point + new Vector3(Mathf.Cos(i * 2.4f), 0, Mathf.Sin(i * 2.4f)) * d;
                    if (!Surface(point, out var hit) || Mathf.Abs(hit.point.y - center.point.y) > 3.5f) continue;
                    bool fern = i > 2 && random.Next(3) == 0;
                    var turn = Quaternion.FromToRotation(Vector3.up, Vector3.Lerp(Vector3.up, hit.normal, .6f)) * Quaternion.Euler(0, Range(0, 360), 0);
                    float size = canopy * Range(.78f, 1.3f) * (1f - d * .09f);
                    var matrix = Matrix4x4.TRS(hit.point - Vector3.up * (.13f * size), turn, new Vector3(-size, size, size));
                    (fern ? reef.Ferns : reef.Bushes).Add(matrix);
                }
            }
        }

        static void Gather(List<Matrix4x4> source, Matrix4x4[] batch, ref int count, float fade)
        {
            var shrink = Matrix4x4.Scale(Vector3.one * fade);
            for (int i = 0; i < source.Count && count < batch.Length; i++)
                batch[count++] = source[i] * shrink;
        }

        void LateUpdate()
        {
            var world = ProceduralWorld.Instance;
            var ocean = OceanSurface.Instance;
            if (world == null || !world.Ready || ocean == null) return;
            if (viewer == null || !viewer.isActiveAndEnabled) viewer = Camera.main;
            if (viewer == null) return;
            Vector3 eye = viewer.transform.position;
            Reef closest = null;
            float best = 620f;
            int bushCount = 0, fernCount = 0;
            bool planted = false;
            foreach (var reef in reefs)
            {
                if (reef.Root == null) continue;
                float distance = (reef.Root.position - eye).sqrMagnitude;
                if (distance > 620f * 620f) continue;
                distance = Mathf.Sqrt(distance);
                if (reef.Flock && distance < best)
                {
                    best = distance;
                    closest = reef;
                }
                if (reef.Wreck && distance < 180f) Drift(reef, ocean, distance);
                if (!planted && reef.Plant && distance < 540f)
                {
                    Grow(reef);
                    planted = true;
                }
                if (distance >= 425f) continue;
                float fade = Mathf.SmoothStep(1, 0, Mathf.InverseLerp(320, 425, distance));
                Gather(reef.Bushes, bushes, ref bushCount, fade);
                Gather(reef.Ferns, ferns, ref fernCount, fade);
            }
            if (bushCount > 0) Graphics.DrawMeshInstanced(catalog.Bush, 0, catalog.Greenery, bushes, bushCount, null, ShadowCastingMode.On, true, 0, viewer, LightProbeUsage.Off);
            if (fernCount > 0) Graphics.DrawMeshInstanced(catalog.Fern, 0, catalog.Greenery, ferns, fernCount, null, ShadowCastingMode.Off, true, 0, viewer, LightProbeUsage.Off);
            Fly(closest, best, ocean.WaveTime);
        }

        void Fly(Reef closest, float distance, float time)
        {
            if (visibility <= 0) colony = closest;
            float target = colony == closest ? Mathf.InverseLerp(610, 470, distance) : 0;
            visibility = Mathf.MoveTowards(visibility, target, Time.deltaTime * .85f);
            if (visibility <= 0 || colony == null || colony.Root == null)
            {
                if (flock[0] != null && flock[0].gameObject.activeSelf)
                    foreach (var bird in flock) bird.gameObject.SetActive(false);
                return;
            }
            for (int i = 0; i < flock.Length; i++)
            {
                int seed = 59 + 137 * i;
                if (flock[i] == null) flock[i] = SeagullVisual.CreateScenic(transform, seed);
                var bird = flock[i];
                if (!bird.gameObject.activeSelf) bird.gameObject.SetActive(true);
                float radius = colony.Radius + 5f + 3.7f * i;
                float phase = time * (8.5f + .46f * i) / radius + i * .89f + (colony.Seed & 31);
                float c = Mathf.Cos(phase), s = Mathf.Sin(phase);
                float height = 17 + 3.2f * i + 3.8f * Mathf.Sin(time * .31f + i);
                var position = colony.Root.position + new Vector3(radius * c, height, radius * s);
                var facing = Quaternion.LookRotation(new Vector3(-s, .12f * Mathf.Cos(time * .31f + i), c));
                bird.transform.SetPositionAndRotation(position, facing * Quaternion.Euler(0, 0, 14f + 6f * Mathf.Sin(phase)));
                bird.transform.localScale = Vector3.one * (visibility * 1.19f);
                bird.Animate(time, SeagullVisual.FlightPower(time, seed), 0, 0);
            }
        }

        void Drift(Reef reef, OceanSurface ocean, float distance)
        {
            float fade = Mathf.InverseLerp(180, 130, distance);
            for (int i = 0; i < 5; i++)
            {
                float phase = (reef.Seed & 127) + i * 2.39f;
                float t = ocean.WaveTime * .27f + phase;
                var p = reef.Root.TransformPoint(new Vector3(i * 2.8f - 6 + Mathf.Sin(t), 0, reef.Radius * .72f + 4f * Mathf.Cos(phase) + 1.4f * Mathf.Cos(t)));
                float size = 1.7f + .74f * Mathf.Sin(phase);
                var axis = new Vector3(Mathf.Cos(phase + .16f * Mathf.Sin(t)), 0, Mathf.Sin(phase + .16f * Mathf.Sin(t)));
                var a = p - axis * (size * .5f);
                var b = p + axis * (size * .5f);
                a.y = ocean.Height(a);
                b.y = ocean.Height(b);
                var rotation = Quaternion.LookRotation(Vector3.Cross(b - a, Vector3.up), Vector3.Cross(Vector3.Cross(b - a, Vector3.up), b - a));
                var matrix = Matrix4x4.TRS((a + b) * .5f + Vector3.up * .035f, rotation, new Vector3(size, 2f, 1.42f) * fade);
                Graphics.DrawMesh(catalog.Plank, matrix, catalog.Driftwood, 0, viewer, 0, null, ShadowCastingMode.Off, true, null, LightProbeUsage.Off);
            }
        }
    }
}
