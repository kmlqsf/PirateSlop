using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Random = System.Random;

namespace PirateSlop.Editor
{
    public static class TradeWindBaker
    {
        const string Folder = "Assets/Resources/MainOcean/";

        [MenuItem("PirateSlop/World/Bake Trade Wind Banks")]
        public static void Bake()
        {
            const int size = 256;
            var pixels = new Color32[size*size];
            float Noise(float x, float y, float frequency, float seed)
            {
                float N(float u,float v) => Mathf.PerlinNoise(u*frequency+seed, v*frequency+53);
                return Mathf.Lerp(Mathf.Lerp(N(x,y),N(x-1,y),x),Mathf.Lerp(N(x,y-1),N(x-1,y-1),x),y);
            }
            for (int y=0; y<size; y++)
            for (int x=0; x<size; x++)
            {
                float u = (x+.5f)/size, v = (y+.5f)/size;
                float red = Noise(u,v,8,7)*.63f + Noise(u,v,23,17)*.37f;
                float green = Noise(v,u,9,38)*.65f + Noise(v,u,27,6)*.35f;
                pixels[x+size*y] = new Color(red, green, Noise(u,v,44,55),1);
            }
            var map = new Texture2D(size, size, TextureFormat.RGBA32, true, true) { name = "Cumulus", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear };
            map.SetPixels32(pixels);
            map.Apply(true, true);
            var target = AssetDatabase.LoadAssetAtPath<Texture2D>(Folder + "Cumulus.asset");
            if (target == null) { target = map; AssetDatabase.CreateAsset(target, Folder + "Cumulus.asset"); }
            else { EditorUtility.CopySerialized(map, target); UnityEngine.Object.DestroyImmediate(map); }
            EditorUtility.SetDirty(target);
            AssetDatabase.SaveAssetIfDirty(target);
            Mesh previous = null;
            foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(Folder + "Cumulus.asset"))
                if (asset is Mesh volume && volume.name == "TradeWindVolumes") previous = volume;
            var sky = Sky();
            if (previous == null)
            {
                AssetDatabase.AddObjectToAsset(sky, target);
                previous = sky;
            }
            else
            {
                EditorUtility.CopySerialized(sky, previous);
                UnityEngine.Object.DestroyImmediate(sky);
            }
            EditorUtility.SetDirty(previous);
            AssetDatabase.SaveAssetIfDirty(previous);
            AssetDatabase.ImportAsset(Folder + "Cumulus.asset");
            var shader = Shader.Find("PirateSlop/TradeWind");
            if (shader == null) throw new InvalidOperationException("Missing cloud shader");
            var material = AssetDatabase.LoadAssetAtPath<Material>(Folder + "TradeWind.mat");
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, Folder + "TradeWind.mat");
            }
            material.shader = shader;
            material.mainTexture = target;
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
        }

        struct Puff
        {
            public Vector3 Center, Size;
        }

        sealed class CloudMesh
        {
            public readonly List<Vector3> Points = new List<Vector3>();
            public readonly List<Vector3> Normals = new List<Vector3>();
            public readonly List<Color32> Light = new List<Color32>();
            public readonly List<int> Triangles = new List<int>();
        }

        static Mesh Sky()
        {
            var mesh = new CloudMesh();
            var random = new Random(8143);
            float R(float min, float max) => min + (max-min) * (float)random.NextDouble();
            void Bank(float bearing, float distance, float altitude, float width, float height, float cell)
            {
                var heading = Quaternion.Euler(0, bearing, 0);
                var center = heading * new Vector3(0, altitude, distance);
                var rotation = Quaternion.Euler(0, bearing + R(-32,32), 0);
                Sculpt(mesh, random.Next(), center, rotation, width * .5f, height, cell);
            }
            for (int i = 0; i < 17; i++)
            {
                float width = R(3400, 9800);
                Bank(i * 360f / 17 + R(-9,9), R(16300,22100), R(190,1230), width, R(.31f,.68f), .085f);
            }
            float[] bearings = { 12, 72, 108, 166, 230, 268, 322 };
            for (int i = 0; i < bearings.Length; i++)
            {
                float angle = bearings[i];
                bool tall = i == 0 || i == 3 || i == 5;
                float width = tall ? R(6100,8300) : R(3400,5700);
                Bank(angle, R(8100,10900), R(820,1850), width, tall ? R(.97f,1.22f) : R(.48f,.86f), .048f);
                Bank(angle + R(11,26), R(6600,9700), R(590,1620), R(1500,3300), R(.32f,.59f), .063f);
            }
            for (int i = 0; i < 6; i++)
                Bank(i * 60 + R(-28,28), R(2600,5500), R(2450,3720), R(1950,4800), R(.42f,.83f), .052f);
            Bank(205, 920, 4280, 3900, .51f, .052f);
            var result = new Mesh { name = "TradeWindVolumes", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            result.SetVertices(mesh.Points);
            result.SetNormals(mesh.Normals);
            result.SetColors(mesh.Light);
            result.SetTriangles(mesh.Triangles, 0);
            result.UploadMeshData(false);
            return result;
        }

        static void Sculpt(CloudMesh output, int seed, Vector3 center, Quaternion rotation, float size, float height, float step)
        {
            var random = new Random(seed);
            float R(float min, float max) => min + (max-min) * (float)random.NextDouble();
            float peak = R(-.46f, .46f), phase = R(0,1);
            var puffs = new List<Puff>();
            void PuffAt(Vector3 p, Vector3 radius) => puffs.Add(new Puff { Center = p, Size = radius });
            for (int i = -4; i <= 4; i++)
            {
                float x = i * .193f + R(-.045f,.045f);
                float rise = Mathf.Exp(-7f * (peak-x) * (peak-x));
                float r = R(.13f,.209f) + .136f * rise;
                float y = .095f + .048f * rise + R(-.048f,.045f);
                var basePoint = new Vector3(x,y,R(-.14f,.14f));
                PuffAt(basePoint, new Vector3(r*1.1f, r*.73f, r*1.09f));
                var crown = basePoint + new Vector3(R(-.07f,.07f), (.09f + rise*.39f)*R(.7f,1.1f), R(-.07f,.07f));
                PuffAt(crown, new Vector3(r*.94f, r*1.17f, r));
                for (int j = 0; j < 7; j++)
                {
                    float angle = j*2.4f + phase*5;
                    float t = R(0,1);
                    var pos = Vector3.Lerp(basePoint,crown,t) + new Vector3(Mathf.Cos(angle), R(-.1f,.77f), Mathf.Sin(angle))*r*.88f;
                    PuffAt(pos,Vector3.one * (r*R(.31f,.71f)));
                }
            }
            var origin = new Vector3(-1.45f,-.48f,-.98f);
            int nx = Mathf.CeilToInt(2.9f/step)+1, ny = Mathf.CeilToInt(1.94f/step)+1, nz = Mathf.CeilToInt(1.96f/step)+1;
            int plane = nx*ny;
            var field = new float[plane*nz];
            var ids = new int[field.Length];
            Array.Fill(field,-1f);
            foreach (var puff in puffs)
            {
                var c = (puff.Center-origin)/step;
                var e = (puff.Size+Vector3.one*.13f)/step;
                var inv = new Vector3(step/puff.Size.x,step/puff.Size.y,step/puff.Size.z);
                float scale = Mathf.Min(puff.Size.x,puff.Size.y,puff.Size.z);
                for (int z = Mathf.Max(0,(int)(c.z-e.z)); z <= c.z+e.z && z < nz; z++)
                for (int y = Mathf.Max(0,(int)(c.y-e.y)); y <= c.y+e.y && y < ny; y++)
                for (int x = Mathf.Max(0,(int)(c.x-e.x)); x <= c.x+e.x && x < nx; x++)
                {
                    int k = z*plane+y*nx+x;
                    float d = (1-Vector3.Scale(new Vector3(x,y,z)-c,inv).magnitude)*scale;
                    float blend = Mathf.Max(0,.049f-Mathf.Abs(field[k]-d));
                    field[k] = Mathf.Max(field[k],d) + blend*blend/.196f;
                }
            }
            float noiseSeed = R(0,150);
            for (int z = 1; z < nz-1; z++)
            for (int y = 1; y < ny-1; y++)
            for (int x = 1; x < nx-1; x++)
            {
                int k = x+y*nx+z*plane;
                if (Mathf.Abs(field[k]) > .12f) continue;
                float u = x*step, v = y*step, w = z*step;
                float low = Mathf.PerlinNoise(noiseSeed+u*5+w*2,v*5-w*3);
                float fine = Mathf.PerlinNoise(w*10-v*6,u*10+v*5+noiseSeed);
                field[k] += .084f*(low-.5f)+.034f*(fine-.5f);
            }
            int[] corners = {0,1,nx,nx+1,plane,plane+1,plane+nx,plane+nx+1};
            int[] starts = {0,2,4,6,0,1,4,5,0,1,2,3};
            int[] ends = {1,3,5,7,2,3,6,7,4,5,6,7};
            Vector3 Corner(int n) => new Vector3(n&1, (n>>1)&1, n>>2);
            void Quad(int k, int u, int v)
            {
                int a = ids[k], b = ids[k-u], c = ids[k-u-v], d = ids[k-v];
                if (field[k]<0) (b,d) = (d,b);
                output.Triangles.Add(a); output.Triangles.Add(b); output.Triangles.Add(c);
                output.Triangles.Add(a); output.Triangles.Add(c); output.Triangles.Add(d);
            }
            for (int z = 0; z < nz-1; z++)
            for (int y = 0; y < ny-1; y++)
            for (int x = 0; x < nx-1; x++)
            {
                int k = x+y*nx+z*plane;
                int mask = 0;
                for (int i = 0; i < 8; i++) if (field[k+corners[i]]>=0) mask |= 1<<i;
                if (mask==0 || mask==255) continue;
                Vector3 sum = Vector3.zero, normal = Vector3.zero;
                int n = 0;
                for (int i = 0; i < 12; i++)
                {
                    int a = starts[i], b = ends[i];
                    float fa = field[k+corners[a]], fb = field[k+corners[b]];
                    normal[i/4] += fa-fb;
                    if ((fa<0)==(fb<0)) continue;
                    sum += Vector3.Lerp(Corner(a),Corner(b),fa/(fa-fb));
                    n++;
                }
                var local = origin + (new Vector3(x,y,z) + sum/n)*step;
                float cap = Mathf.InverseLerp(-.09f,.93f,local.y);
                float shadow = 0;
                for (int j = 2; j <= 10 && y+j < ny; j+=2)
                    shadow += Mathf.Clamp01(field[k+j*nx]*11f+.34f)*.2f;
                local.y *= height;
                normal.y /= height;
                ids[k] = output.Points.Count;
                output.Points.Add(center + rotation*local*size);
                output.Normals.Add(rotation*normal.normalized);
                output.Light.Add(new Color(cap,1-shadow,phase,Mathf.Clamp01(size/5000)));
                if (y>0 && z>0 && (field[k]<0)!=(field[k+1]<0)) Quad(k,nx,plane);
                if (x>0 && z>0 && (field[k]<0)!=(field[k+nx]<0)) Quad(k,plane,1);
                if (x>0 && y>0 && (field[k]<0)!=(field[k+plane]<0)) Quad(k,1,nx);
            }
        }
    }
}
