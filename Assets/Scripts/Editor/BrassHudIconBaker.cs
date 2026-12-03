using System.Collections.Generic;
using System.IO;
using PirateSlop.Networking;
using UnityEditor;
using UnityEngine;

namespace PirateSlop
{
    public static class BrassHudIconBaker
    {
        const int Cell = 128, Columns = 8;
        const string Output = "Assets/Resources/BrassHudItems.png";

        sealed class Part
        {
            public Vector3[] Vertices;
            public int[] Triangles;
        }

        [MenuItem("PirateSlop/UI/Bake brass HUD item icons")]
        public static string Bake()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Networking/NetworkPlayer.prefab");
            var source = prefab.GetComponent<NetworkWeapon>().DropPrefabs;
            int rows = Mathf.CeilToInt(source.Length / (float)Columns);
            var atlas = new Texture2D(Columns * Cell, rows * Cell, TextureFormat.RGBA32, false);
            atlas.SetPixels32(new Color32[atlas.width * atlas.height]);
            int baked = 0;
            for (int i = 0; i < source.Length; i++)
            {
                var item = (InventoryItem)i;
                if (source[i] == null || CannonAmmo.IsBall(item)) continue;
                Color32[] pixels = Render(source[i], item);
                if (pixels == null) continue;
                atlas.SetPixels32(i % Columns * Cell, atlas.height - (i / Columns + 1) * Cell, Cell, Cell, pixels);
                baked++;
            }
            if (baked == 0)
            {
                Object.DestroyImmediate(atlas);
                throw new System.InvalidOperationException("No inventory meshes were rendered.");
            }
            atlas.Apply();
            File.WriteAllBytes(Output, atlas.EncodeToPNG());
            Object.DestroyImmediate(atlas);
            AssetDatabase.ImportAsset(Output);
            var importer = (TextureImporter)AssetImporter.GetAtPath(Output);
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.SaveAndReimport();
            return $"Baked {baked} item models";
        }

        static Color32[] Render(NetworkFish source, InventoryItem item)
        {
            var parts = new List<Part>();
            var bounds = new Bounds();
            bool first = true;
            foreach (var filter in source.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = filter.sharedMesh;
                if (!VisibleInPrefab(filter.transform, source.transform) || mesh == null || !filter.TryGetComponent(out MeshRenderer renderer) || !renderer.enabled) continue;
                var vertices = mesh.vertices;
                var matrix = source.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                for (int i = 0; i < vertices.Length; i++)
                {
                    vertices[i] = matrix.MultiplyPoint3x4(vertices[i]);
                    if (first) { bounds = new Bounds(vertices[i], Vector3.zero); first = false; }
                    else bounds.Encapsulate(vertices[i]);
                }
                parts.Add(new Part { Vertices = vertices, Triangles = mesh.triangles });
            }
            if (first || bounds.size.sqrMagnitude < .000001f) return null;
            var size = bounds.size;
            Vector3 view = size.x < size.y && size.x < size.z ? Vector3.right : size.z < size.y ? Vector3.forward : Vector3.up;
            Vector3 up = view == Vector3.up ? Vector3.forward : Vector3.up;
            Vector3 horizontal = Vector3.Cross(up, view).normalized;
            bool longItem = item == InventoryItem.Rod || item == InventoryItem.Sabre || item == InventoryItem.Mallet ||
                item == InventoryItem.Musket || item == InventoryItem.Pistol || item == InventoryItem.DoubleBarrel ||
                item == InventoryItem.Spyglass || item == InventoryItem.Swordfish || item == InventoryItem.Plank;
            if (longItem)
            {
                float tilt = Mathf.Abs(Vector3.Dot(size, horizontal)) >= Mathf.Abs(Vector3.Dot(size, up)) ? 20 : -56;
                var rotate = Quaternion.AngleAxis(tilt, view);
                horizontal = rotate * horizontal;
                up = rotate * up;
            }
            if (item == InventoryItem.Pistol || item == InventoryItem.Rod || item == InventoryItem.Sabre || item == InventoryItem.Mallet ||
                item == InventoryItem.Musket || item == InventoryItem.DoubleBarrel || item == InventoryItem.HandMortar)
                horizontal = -horizontal;
            Vector2 min = new(float.PositiveInfinity, float.PositiveInfinity), max = -min;
            foreach (var part in parts)
                for (int i = 0; i < part.Vertices.Length; i++)
                {
                    Vector3 point = part.Vertices[i] - bounds.center;
                    Vector3 projected = new(Vector3.Dot(point, horizontal), Vector3.Dot(point, up), Vector3.Dot(point, view));
                    part.Vertices[i] = projected;
                    min = Vector2.Min(min, projected);
                    max = Vector2.Max(max, projected);
                }
            float scale = (Cell - 14f) / Mathf.Max(max.x - min.x, max.y - min.y);
            Vector2 center = (min + max) * .5f;
            var pixels = new Color32[Cell * Cell];
            var depth = new float[pixels.Length];
            for (int i = 0; i < depth.Length; i++) depth[i] = float.NegativeInfinity;
            foreach (var part in parts)
            {
                for (int i = 0; i < part.Vertices.Length; i++)
                {
                    Vector3 p = part.Vertices[i];
                    part.Vertices[i] = new Vector3((p.x - center.x) * scale + Cell * .5f, (p.y - center.y) * scale + Cell * .5f, p.z * scale);
                }
                for (int i = 0; i + 2 < part.Triangles.Length; i += 3)
                    Triangle(part.Vertices[part.Triangles[i]], part.Vertices[part.Triangles[i + 1]], part.Vertices[part.Triangles[i + 2]], depth, pixels);
            }
            if (item == InventoryItem.FogBottle || item == InventoryItem.VortexBottle)
                EngraveBottle(pixels, item == InventoryItem.VortexBottle);
            return pixels;
        }

        static void EngraveBottle(Color32[] pixels, bool vortex)
        {
            var mark = new List<Vector2>();
            int strokes = vortex ? 1 : 3;
            for (int stroke = 0; stroke < strokes; stroke++)
            {
                mark.Clear();
                for (int step = 0; step <= 32; step++)
                {
                    float t = step / 32f;
                    if (vortex)
                    {
                        float angle = t * 8.8f - .8f;
                        float radius = Mathf.Lerp(18f, 2f, t);
                        mark.Add(new Vector2(64 + Mathf.Cos(angle) * radius, 48 + Mathf.Sin(angle) * radius));
                    }
                    else
                        mark.Add(new Vector2(Mathf.Lerp(48 + stroke * 3, 80 - stroke, t), 39 + stroke * 9 + Mathf.Sin(t * Mathf.PI * 2) * 1.8f));
                }
                for (int y = 25; y < 70; y++)
                    for (int x = 43; x < 86; x++)
                    {
                        int index = x + y * Cell;
                        if (pixels[index].a == 0) continue;
                        var point = new Vector2(x + .5f, y + .5f);
                        float distance = float.PositiveInfinity;
                        foreach (var sample in mark) distance = Mathf.Min(distance, (point - sample).sqrMagnitude);
                        float opacity = Mathf.Clamp01(2.9f - Mathf.Sqrt(distance));
                        pixels[index] = Color.Lerp(pixels[index], new Color(.24f, .16f, .09f), opacity);
                    }
            }
        }

        static bool VisibleInPrefab(Transform node, Transform root)
        {
            for (; node != null && node != root; node = node.parent)
                if (!node.gameObject.activeSelf) return false;
            return true;
        }

        static void Triangle(Vector3 a, Vector3 b, Vector3 c, float[] depth, Color32[] pixels)
        {
            Vector3 normal = Vector3.Cross(b - a, c - a);
            if (Mathf.Abs(normal.z) < .0001f) return;
            if (normal.z < 0) normal = -normal;
            float lighting = Mathf.Clamp01(Vector3.Dot(normal.normalized, new Vector3(-.42f, .55f, .72f)));
            Color32 color = Color.Lerp(new Color(.40f,.30f,.18f), BrassHud.Ivory, Mathf.Lerp(.29f, 1f, lighting));
            int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x))));
            int x1 = Mathf.Min(Cell - 1, Mathf.CeilToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x))));
            int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, Mathf.Min(b.y, c.y))));
            int y1 = Mathf.Min(Cell - 1, Mathf.CeilToInt(Mathf.Max(a.y, Mathf.Max(b.y, c.y))));
            float area = Edge(a, b, c.x, c.y);
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float u = Edge(b, c, x + .5f, y + .5f) / area;
                    float v = Edge(c, a, x + .5f, y + .5f) / area;
                    float w = 1 - u - v;
                    if (u < 0 || v < 0 || w < 0) continue;
                    int index = x + y * Cell;
                    float z = u * a.z + v * b.z + w * c.z;
                    if (z <= depth[index]) continue;
                    depth[index] = z;
                    pixels[index] = color;
                }
        }

        static float Edge(Vector3 a, Vector3 b, float x, float y) => (b.x - a.x) * (y - a.y) - (b.y - a.y) * (x - a.x);
    }
}
