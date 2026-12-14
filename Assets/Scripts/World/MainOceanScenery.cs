using System;
using System.Collections.Generic;
using UnityEngine;

namespace PirateSlop.World
{
    public sealed class MainOceanScenery : MonoBehaviour
    {
        [Serializable]
        public sealed class Asset
        {
            public string Key;
            public GameObject Prefab;
            public Mesh HorizonMesh;
            public float Radius, MinScale = 1f, MaxScale = 1f;
        }

        public const string ResourcePath = "MainOcean/Scenery";
        public const string Tag = "main_ocean_scenery";
        public GameObject BalanceIsland;
        public Mesh Bush, Fern, Plank;
        public Material Greenery, Driftwood;
        public string Revision;
        public Asset[] Assets = Array.Empty<Asset>();
        public static string CatalogVersion => Resources.Load<MainOceanScenery>(ResourcePath)?.Revision ?? "missing";

        public Asset Find(string key)
        {
            foreach (var asset in Assets) if (asset.Key == key) return asset;
            throw new InvalidOperationException("Missing main ocean scenery: " + key);
        }

        public static float Scale(WorldPoint point) => point.Rule * .001f;

        public void Spawn(WorldPoint point, Transform parent)
        {
            var asset = Find(point.TypeId);
            float scale = Scale(point);
            if (asset.Prefab == null || scale < asset.MinScale - .001f || scale > asset.MaxScale + .001f)
                throw new InvalidOperationException("Invalid main ocean scenery: " + point.Id);
            var instance = Instantiate(asset.Prefab, parent);
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;
            instance.transform.localScale = Vector3.one * scale;
            var root = parent.parent != null ? parent.parent : parent;
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                var life = root.GetComponent<OffshoreLife>() ?? root.gameObject.AddComponent<OffshoreLife>();
                life.Register(this, instance.transform, point.TypeId, asset.Radius * scale);
            }
            DistantSceneryRenderer horizon = null;
            if (asset.HorizonMesh != null)
            {
                horizon = root.GetComponent<DistantSceneryRenderer>() ?? root.gameObject.AddComponent<DistantSceneryRenderer>();
                horizon.Add(asset.HorizonMesh, instance.transform.localToWorldMatrix);
            }
            foreach (var visual in instance.GetComponentsInChildren<CoastalRockVisual>(true))
            {
                var group = visual.GetComponent<LODGroup>();
                if (group == null || visual.Contours == null || visual.Contours.Length == 0) continue;
                var levels = group.GetLODs();
                if (levels.Length == 0) continue;
                group.fadeMode = LODFadeMode.CrossFade;
                group.animateCrossFading = false;
                for (int i = 0; i < levels.Length - 1; i++)
                    levels[i].fadeTransitionWidth = i == 0 ? .085f : .14f;
                levels[levels.Length - 1].screenRelativeTransitionHeight = 0f;
                group.SetLODs(levels);
                if (horizon != null) foreach (var level in levels) foreach (var renderer in level.renderers) horizon.UseNearFade(renderer);
            }
        }

        public static void AddPoints(WorldLayout layout, float offset)
        {
            var catalog = Resources.Load<MainOceanScenery>(ResourcePath);
            if (catalog == null || catalog.BalanceIsland == null || catalog.Assets.Length == 0 || string.IsNullOrEmpty(catalog.Revision))
                throw new InvalidOperationException("The main ocean scenery catalog is missing.");
            new Builder(layout, catalog, offset).Build();
        }

        public static List<WorldRoute> SailingLanes(WorldLayout layout)
        {
            var result = new List<WorldRoute>();
            foreach (var from in layout.Points)
            {
                string ring = from.Tag == "ship_spawn" ? "A" : from.Tag == MainOceanEvents.Tag && from.Id.StartsWith("main_event/A", StringComparison.Ordinal) ? "B" :
                    from.Tag == MainOceanEvents.Tag && from.Id.StartsWith("main_event/B", StringComparison.Ordinal) ? "C" :
                    from.Tag == MainOceanEvents.Tag && from.Id.StartsWith("main_event/C", StringComparison.Ordinal) ? "D" : null;
                if (ring == null) continue;
                WorldPoint first = null, second = null;
                float best = float.PositiveInfinity, next = float.PositiveInfinity;
                foreach (var to in layout.Points)
                {
                    if (to.Tag != MainOceanEvents.Tag || !to.Id.StartsWith("main_event/" + ring, StringComparison.Ordinal)) continue;
                    float distance = (to.Position - from.Position).sqrMagnitude;
                    if (distance < best) { second = first; next = best; first = to; best = distance; }
                    else if (distance < next) { second = to; next = distance; }
                }
                AddLane(result, from, first);
                if (from.Tag != "ship_spawn") AddLane(result, from, second);
            }
            return result;
        }

        static void AddLane(List<WorldRoute> result, WorldPoint from, WorldPoint to)
        {
            if (to != null) result.Add(new WorldRoute { Id = from.Id + "/to/" + to.Id, FromId = from.Id, ToId = to.Id,
                Waypoints = new List<Vector3> { from.Position, to.Position } });
        }

        public static float LaneClearance(WorldRoute route) => route.FromId.StartsWith("ship_", StringComparison.Ordinal) ? 80f :
            route.FromId.StartsWith("main_event/A", StringComparison.Ordinal) ? 85f : route.FromId.StartsWith("main_event/B", StringComparison.Ordinal) ? 95f : 110f;

        public static float EventClearance(WorldPoint point)
        {
            switch ((MainOceanEventKind)point.Rule)
            {
                case MainOceanEventKind.Whale: return 380f;
                case MainOceanEventKind.Kamikaze: return 310f;
                case MainOceanEventKind.CannonBreach: return 270f;
                case MainOceanEventKind.Platforming: case MainOceanEventKind.Rigging: return 260f;
                case MainOceanEventKind.Skull: return 240f;
                case MainOceanEventKind.Capture: case MainOceanEventKind.SeagullKey: return 230f;
                case MainOceanEventKind.Balance: case MainOceanEventKind.SternCargo: return 220f;
                case MainOceanEventKind.Clam: return 200f;
                default: return 140f;
            }
        }

        public static float SegmentDistance(Vector3 point, Vector3 a, Vector3 b)
        {
            point.y = a.y = b.y = 0f;
            var direction = b - a;
            float along = Mathf.Clamp01(Vector3.Dot(point - a, direction) / Mathf.Max(.001f, direction.sqrMagnitude));
            return Vector3.Distance(point, a + direction * along);
        }

        sealed class Builder
        {
            readonly WorldLayout layout;
            readonly MainOceanScenery catalog;
            readonly List<WorldRoute> lanes;
            readonly List<WorldPoint> placed = new();
            readonly List<float> radii = new();
            readonly float offset;
            MapRandom random;
            int sequence;

            public Builder(WorldLayout layout, MainOceanScenery catalog, float offset)
            {
                this.layout = layout; this.catalog = catalog; this.offset = offset;
                lanes = SailingLanes(layout);
                random = new MapRandom(unchecked((uint)layout.Seed ^ 0x974c3a21u));
            }

            Vector3 Polar(float angle, float radius)
            {
                float radians = (angle + offset) * Mathf.Deg2Rad;
                return new Vector3(Mathf.Sin(radians) * radius * layout.Radius, layout.SeaLevel, Mathf.Cos(radians) * radius * layout.Radius);
            }

            public void Build()
            {
                Landmark("arch", "SeaArch_Huge_A", 0f, .48f, 61f);
                Landmark("lagoon", "Sea_Lagoon_Cave", 253f, .47f, 40f);
                Landmark("gate", "Reef_BrokenGate", 148f, .43f, 132f);
                Landmark("beacon", "Reef_Light", 338f, .635f, 37f);
                Landmark("watch", "Reef_Watch", 94f, .62f, 112f);
                Landmark("graveyard", "Reef_Graveyard", 201f, .66f, 51f);
                Landmark("castaway", "Reef_Castaway", 54f, .80f, 108f);
                Landmark("bow", "Reef_Prow", 280f, .76f, 27f);
                Landmark("idol", "Reef_Moai_A", 105f, .36f, 24f);

                for (int i = 0; i < 16; i++)
                    Ridge("outer_" + i, 22.5f * i + random.Range(-6f, 6f), random.Range(.83f, .92f), 4 + (int)(random.Next() % 3), i);
                for (int i = 0; i < 11; i++)
                    Ridge("middle_" + i, 32.73f * i + random.Range(-9f, 9f), random.Range(.55f, .74f), 3 + (int)(random.Next() % 3), i + 2);
                for (int i = 0; i < 6; i++)
                    Ridge("inner_" + i, 60f * i + random.Range(3f, 26f), random.Range(.33f, .49f), 3, i + 1);
                Ridge("final_east", 57f, .28f, 2, 1);
                Ridge("final_west", 190f, .27f, 2, 3);
            }

            void Landmark(string group, string key, float angle, float radius, float yaw)
            {
                var origin = Polar(angle, radius);
                for (int attempt = 0; attempt < 100; attempt++)
                {
                    var point = origin + Quaternion.Euler(0, offset + attempt * 137.5f, 0) * Vector3.forward * (attempt == 0 ? 0f : 45f + attempt * 4.5f);
                    if (TryPlace(group, key, point, yaw + offset + random.Range(-8f, 8f))) return;
                }
                throw new InvalidOperationException("No safe position for main ocean landmark: " + group);
            }

            static readonly string[][] Profiles =
            {
                new[] { "Reef_Sailfin", "Reef_ShallowField_A", "Reef_JaggedBack", "Reef_Spires_A", "Reef_LeaningTwins", "Reef_ShallowField_A" },
                new[] { "Reef_LeaningTwins", "Reef_JaggedBack", "Reef_ShallowField_A", "Reef_Spires_B", "Reef_Sailfin", "Reef_Spires_A" },
                new[] { "Reef_SplitCrown", "Reef_Spires_A", "Reef_ShallowField_A", "Reef_JaggedBack", "Reef_Spires_B", "Reef_ShallowField_A" },
                new[] { "Reef_JaggedBack", "Reef_ShallowField_A", "Reef_Spires_B", "Reef_LeaningTwins", "Reef_ShallowField_A", "Reef_Spires_A" },
                new[] { "Reef_Spires_C", "Reef_JaggedBack", "Reef_ShallowField_A", "Reef_Spires_A", "Reef_LeaningTwins", "Reef_ShallowField_A" }
            };

            void Ridge(string group, float angle, float radius, int count, int style)
            {
                var origin = Polar(angle, radius);
                float yaw = angle + offset + random.Range(-54f, 54f);
                var turn = Quaternion.Euler(0, yaw, 0);
                var forms = Profiles[style % (radius > .55f ? 4 : 5)];
                for (int i = 0; i < count; i++)
                {
                    for (int attempt = 0; attempt < 24; attempt++)
                    {
                        float spread = i == 0 ? 0f : ((i + 1) / 2) * random.Range(98f, 146f) * (i % 2 == 0 ? -1 : 1);
                        var local = new Vector3(spread, 0, random.Range(-54f, 54f));
                        if (attempt > 5) local += new Vector3(random.Range(-112f, 112f), 0, random.Range(-146f, 146f));
                        if (TryPlace(group, forms[i], origin + turn * local, yaw + random.Range(-66f, 66f))) break;
                    }
                }
            }

            bool TryPlace(string group, string key, Vector3 position, float yaw)
            {
                var asset = catalog.Find(key);
                float scale = Mathf.Round(random.Range(asset.MinScale, asset.MaxScale) * 1000f) * .001f;
                float radius = asset.Radius * scale;
                float distance = new Vector2(position.x, position.z).magnitude;
                if (distance - radius < 720f || distance + radius > layout.Radius - 220f) return false;
                if ((key == "Sea_Lagoon_Cave" || key == "SeaArch_Huge_A" || key == "TwoLandingIsland" || key == "Reef_Spires_C") && distance + radius > layout.Radius * .61f) return false;
                foreach (var point in layout.Points)
                {
                    float clearance = point.Tag == "ship_spawn" ? 180f : point.Tag == MainOceanEvents.Tag ? EventClearance(point) : 0f;
                    if (clearance > 0f && Vector3.Distance(position, point.Position) < radius + clearance) return false;
                }
                foreach (var lane in lanes)
                    if (SegmentDistance(position, lane.Waypoints[0], lane.Waypoints[1]) < radius + LaneClearance(lane)) return false;
                string prefix = "scenery/" + group + "/";
                for (int i = 0; i < placed.Count; i++)
                {
                    float gap = placed[i].Id.StartsWith(prefix, StringComparison.Ordinal) ? 18f : 100f;
                    if (Vector3.Distance(position, placed[i].Position) < radius + radii[i] + gap) return false;
                }
                var result = new WorldPoint { Id = prefix + sequence++, Tag = Tag, TypeId = key, Position = position, Yaw = yaw, Rule = Mathf.RoundToInt(scale * 1000f) };
                layout.Points.Add(result); placed.Add(result); radii.Add(radius);
                return true;
            }
        }
    }
}
