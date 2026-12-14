using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace PirateSlop.Editor
{
    public static class HeadlandBaker
    {
        const string Models = "Assets/Models/World/CoastalEnvironment/";
        const string Prefabs = "Assets/Prefabs/Environment/";
        const string Materials = "Assets/Materials/CoastalEnvironment/";

        [MenuItem("PirateSlop/World/Bake Offshore Landmarks")]
        public static void Bake()
        {
            foreach (var name in new[] { "Beacon", "BrokenTower", "Castaway" })
            {
                var importer = AssetImporter.GetAtPath(Models + name + ".fbx") as ModelImporter;
                if (importer == null) throw new InvalidOperationException("Missing " + name);
                if (!importer.importAnimation && !importer.importCameras && !importer.importLights && !importer.addCollider) continue;
                importer.importAnimation = importer.importCameras = importer.importLights = importer.addCollider = false;
                importer.animationType = ModelImporterAnimationType.None;
                importer.SaveAndReimport();
            }
            var wood = AssetDatabase.LoadAssetAtPath<Material>("Assets/Models/Ships/ShipV3/Materials/V4_Hull_Ship_Art_Hull_Honey_Oak_V3.mat");
            var remap = new Dictionary<string, Material>
            {
                ["Limestone"] = AssetDatabase.LoadAssetAtPath<Material>("Assets/Models/SeaEvents/CannonBreach/FortLimestoneTrim.mat"),
                ["Masonry"] = AssetDatabase.LoadAssetAtPath<Material>("Assets/Models/SeaEvents/CannonBreach/FortWeatheredStone.mat"),
                ["Wood"] = Tint("Driftwood", new Color(.65f,.59f,.51f), wood),
                ["Canvas"] = AssetDatabase.LoadAssetAtPath<Material>("Assets/Models/SeaEvents/Rigging/Torn_Outfit_Warm_Canvas.001.mat"),
                ["DarkMetal"] = Tint("HeadlandIron", new Color(.17f,.20f,.22f)),
                ["OxideRed"] = Tint("BeaconOxide", new Color(.66f,.175f,.074f), wood),
                ["LampGlass"] = Tint("BeaconGlass", new Color(1f,.66f,.22f))
            };
            var prow = Timber("BrokenProw", false);
            var keel = Timber("CapsizedHull", true);
            foreach (string key in MainOceanScenerySetup.Landmarks)
            {
                var scene = UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
                var root = new GameObject(key) { layer = LayerMask.NameToLayer("WorldStatic") };
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, scene);
                try
                {
                    var detail = new GameObject("Relics") { layer = root.layer };
                    detail.transform.SetParent(root.transform, false);
                    void Rock(string shape, float x, float z, float yaw, float scale)
                    {
                        var source = AssetDatabase.LoadAssetAtPath<GameObject>(Prefabs + "Reef_" + shape + ".prefab");
                        var rock = (GameObject)PrefabUtility.InstantiatePrefab(source, root.transform);
                        rock.transform.localPosition = new Vector3(x,0,z);
                        rock.transform.localRotation = Quaternion.Euler(0,yaw,0);
                        rock.transform.localScale = Vector3.one * scale;
                    }
                    void Relic(string name, Vector3 pos, Vector3 rot, float size)
                    {
                        var source = AssetDatabase.LoadAssetAtPath<GameObject>(Models + name + ".fbx");
                        var obj = (GameObject)PrefabUtility.InstantiatePrefab(source, detail.transform);
                        obj.transform.localPosition = pos;
                        obj.transform.localRotation = Quaternion.Euler(rot) * obj.transform.localRotation;
                        obj.transform.localScale *= size;
                        foreach (var node in obj.GetComponentsInChildren<Transform>(true)) node.gameObject.layer = root.layer;
                        foreach (var renderer in obj.GetComponentsInChildren<MeshRenderer>(true))
                        {
                            renderer.sharedMaterials = renderer.sharedMaterials.Select(m => remap[m.name.Split('.')[0]]).ToArray();
                            renderer.gameObject.AddComponent<MeshCollider>().sharedMesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                        }
                    }
                    void Wreck(Mesh mesh, Vector3 pos, Vector3 rot, float size)
                    {
                        var obj = new GameObject(mesh.name) { layer = root.layer };
                        obj.transform.SetParent(detail.transform,false);
                        obj.transform.localPosition = pos;
                        obj.transform.localRotation = Quaternion.Euler(rot);
                        obj.transform.localScale = Vector3.one * size;
                        obj.AddComponent<MeshFilter>().sharedMesh = mesh;
                        obj.AddComponent<MeshRenderer>().sharedMaterial = remap["Wood"];
                        obj.AddComponent<MeshCollider>().sharedMesh = mesh;
                    }
                    switch (key)
                    {
                        case "Reef_Light":
                            Rock("SplitCrown",0,0,0,1.12f);
                            Rock("JaggedBack",39,-5,18,.65f);
                            Relic("Beacon",new Vector3(24f,31f,0), Vector3.zero, 1.34f);
                            break;
                        case "Reef_Watch":
                            Rock("Spires_A", -18,-2,75,.86f);
                            Rock("JaggedBack",12,0,0,1f);
                            Relic("BrokenTower", new Vector3(9,8.6f,0),new Vector3(2,34,-8),1.36f);
                            break;
                        case "Reef_Castaway":
                            Rock("JaggedBack",0,0,0,1f);
                            Relic("Castaway",new Vector3(-12,6,0), new Vector3(5,12,8),1.24f);
                            break;
                        case "Reef_Prow":
                            Rock("LeaningTwins",0,0,0,.92f);
                            Wreck(prow, new Vector3(8,-5,-9), new Vector3(-37,52,29),1.28f);
                            break;
                        case "Reef_Graveyard":
                            Rock("JaggedBack",-21,5,12,1.12f);
                            Rock("Spires_A",27,-3,-35,.86f);
                            Wreck(keel, new Vector3(-16,-3.3f,-13),new Vector3(6,68,164),1.04f);
                            Wreck(prow, new Vector3(10,-6,7), new Vector3(-29,46,-28),1.32f);
                            Relic("Castaway",new Vector3(0,0,-12),new Vector3(20,-25,-23),1.32f);
                            break;
                        case "Reef_BrokenGate":
                            Rock("Sailfin",-77,0,0,1.32f);
                            Rock("SplitCrown",82,5,0,1.22f);
                            break;
                        default: throw new InvalidOperationException(key);
                    }
                    var renderers = detail.GetComponentsInChildren<Renderer>(true);
                    if (renderers.Length == 0) Object.DestroyImmediate(detail);
                    else
                    {
                        var group = detail.AddComponent<LODGroup>();
                        group.SetLODs(new[]{new LOD(.012f, renderers)});
                        group.RecalculateBounds();
                    }
                    if (PrefabUtility.SaveAsPrefabAsset(root, Prefabs + key + ".prefab") == null)
                        throw new InvalidOperationException("Could not save " + key);
                }
                finally { UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene); }
            }
        }

        static Material Tint(string name, Color color, Material source = null)
        {
            string path = Materials + name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = source != null ? new Material(source) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat,path);
            }
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness",name == "HeadlandIron" ? .33f : .14f);
            if (name == "BeaconGlass")
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", new Color(4f,1.65f,.32f));
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssetIfDirty(mat);
            return mat;
        }

        static Mesh Timber(string name, bool hull)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/SeaEvents/RiggingEvent.prefab");
            var vertices = new List<Vector3>();
            var uv = new List<Vector2>();
            var indices = new List<int>();
            var map = new Dictionary<Vector3Int,int>();
            var faces = new HashSet<(int,int,int)>();
            foreach (var r in source.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.transform.parent.name != "RemainingHull") continue;
                var kind = r.sharedMaterial.name;
                if (!kind.StartsWith("V4_Hull",StringComparison.Ordinal) && !(kind.StartsWith("V4_Deck",StringComparison.Ordinal) && !hull) && !kind.StartsWith("V4_RaisedRib",StringComparison.Ordinal)) continue;
                var mesh = r.GetComponent<MeshFilter>().sharedMesh;
                var positions = mesh.vertices; var coords = mesh.uv; var tris = mesh.triangles;
                var matrix = source.transform.worldToLocalMatrix * r.transform.localToWorldMatrix;
                var ids = new int[positions.Length];
                for(int i=0;i<positions.Length;i++)
                {
                    var v = matrix.MultiplyPoint3x4(positions[i]);
                    if (!hull && v.z < 1f + Mathf.Sin(v.y * 3f) + .27f*v.x) { ids[i]=-1; continue; }
                    var cell = Vector3Int.RoundToInt(v*5f);
                    if (!map.TryGetValue(cell, out var index))
                    {
                        index = vertices.Count;
                        map.Add(cell,index);
                        vertices.Add(v);
                        uv.Add(coords.Length>i ? coords[i] : Vector2.zero);
                    }
                    ids[i]=index;
                }
                for(int i=0;i<tris.Length;i+=3)
                {
                    int a=ids[tris[i]], b=ids[tris[i+1]], c=ids[tris[i+2]];
                    if (a<0||b<0||c<0||a==b||b==c||c==a||!faces.Add((a,b,c))) continue;
                    if (Vector3.Cross(vertices[b]-vertices[a],vertices[c]-vertices[a]).sqrMagnitude<.00001f) continue;
                    indices.Add(a); indices.Add(b); indices.Add(c);
                }
            }
            if (indices.Count == 0) throw new InvalidOperationException("Empty shipwreck");
            var path = Models + name + ".asset";
            var target = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (target == null) { target = new Mesh { name=name }; AssetDatabase.CreateAsset(target,path); }
            target.Clear(); target.indexFormat = vertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            target.SetVertices(vertices); target.SetUVs(0,uv); target.SetTriangles(indices,0);
            target.RecalculateNormals(); target.RecalculateTangents(); target.RecalculateBounds();
            EditorUtility.SetDirty(target);
            AssetDatabase.SaveAssetIfDirty(target);
            return target;
        }
    }
}
