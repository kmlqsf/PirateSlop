using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Random = System.Random;

namespace PirateSlop.Editor
{
    public static class TradeWindBaker
    {
        const int W = 512, H = 256;
        const string Folder = "Assets/Resources/MainOcean/";

        [MenuItem("PirateSlop/World/Bake Trade Wind Banks")]
        public static void Bake()
        {
            var pixels = new Color32[W * H * 16];
            System.Threading.Tasks.Parallel.For(0, 16, n => Tile(n, pixels));
            var map = new Texture2D(W*4, H*4, TextureFormat.RGBA32, true, true) { name = "Cumulus", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            map.SetPixels32(pixels);
            map.Apply(true, false);
            EditorUtility.CompressTexture(map, TextureFormat.DXT5, TextureCompressionQuality.Normal);
            map.Apply(false, true);
            var target = AssetDatabase.LoadAssetAtPath<Texture2D>(Folder + "Cumulus.asset");
            if (target == null) { target = map; AssetDatabase.CreateAsset(target, Folder + "Cumulus.asset"); }
            else { EditorUtility.CopySerialized(map, target); UnityEngine.Object.DestroyImmediate(map); }
            EditorUtility.SetDirty(target);
            AssetDatabase.SaveAssetIfDirty(target);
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

        static void Tile(int tile, Color32[] pixels)
        {
            var random = new Random(13567 + tile*1171);
            float R(float min, float max) => min + (max-min) * (float)random.NextDouble();
            float N(float u, float v) => Mathf.PerlinNoise(u+tile*41f, v+19.2f)-.5f;
            float F(float x, float y) => N(x,y) + .43f*N(2.1f*x+5,2.1f*y) + .22f*N(4.2f*x,4.2f*y+11) + .12f*N(8.7f*x,8.7f*y);
            var puffs = new List<Vector4>();
            var relief = new float[W * H];
            float center = R(-.39f, .34f);
            float size = R(.135f,.285f);
            float height = R(.52f,1.07f);
            for (int j = 0; j < 11; j++)
            {
                float x = (j-5)*.148f + R(-.035f,.035f);
                if (Mathf.Abs(center-x) > .47f && R(0,1)<.34f) continue;
                float r = Mathf.Min(.87f-Mathf.Abs(x), .095f + size * Mathf.Exp(-8f*(x-center)*(x-center)) * R(.56f,1));
                float y = .145f + r*height + R(-.028f,.05f);
                puffs.Add(new Vector4(x, y, R(-.08f,.1f), r));
                for (int k = 0; k < 6; k++)
                {
                    float angle = R(-.72f,3.8f);
                    float child = r*R(.25f,.53f);
                    float dx = Mathf.Cos(angle)*r*.82f, dy = Mathf.Sin(angle)*r*.82f;
                    puffs.Add(new Vector4(x+dx, y+dy, R(-.03f,.64f)*r,child));
                }
            }
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float u = (x+.5f)/W, v = (y+.5f)/H;
                float px = u*2-1, py = v;
                float dist = F(px*6,py*6);
                float sx = px + .064f*F(px*7+6,py*7+4);
                float sy = py + .071f*dist;
                float body = -1, light = 0;
                foreach (var p in puffs)
                {
                    float dy = sy-p.y, dx = sx-p.x;
                    float q = p.w*p.w-dx*dx-dy*dy;
                    if (q < -.04f*p.w) continue;
                    float depth = Mathf.Sqrt(Mathf.Max(0,q));
                    float surface = depth+p.z - Mathf.Max(0,-q)*12;
                    float value = .4f + .35f*(dy-.35f*dx)/p.w + .15f*depth/p.w;
                    float f = Mathf.Clamp01(.5f+(surface-body)*12f);
                    light = Mathf.Lerp(light, value, f);
                    body = Mathf.Lerp(body, surface, f) + .032f*f*(1-f);
                }
                relief[x + y*W] = Mathf.Max(0,body);
                float edge = Mathf.Min(.956f-Mathf.Abs(px), Mathf.Min(.958f-v, sy-.105f));
                float alpha = Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.002f,.077f,Mathf.Min(body,edge)));
                float cap = Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.10f,.58f,sy));
                pixels[(tile % 4)*W+x+((tile/4)*H+y)*W*4] =
                    new Color(Mathf.Clamp01(light*.88f + cap*.29f + dist*.18f), cap, 0, alpha);
            }
            for (int y = 1; y < H-1; y++)
            for (int x = 1; x < W-1; x++)
            {
                int index = (tile % 4)*W+x+((tile/4)*H+y)*W*4;
                if (pixels[index].a == 0) continue;
                Color sample = pixels[index];
                int k = x + y*W;
                float z = relief[k];
                float slope = (relief[k-W]-relief[k+W]+.48f*(relief[k+1]-relief[k-1]))*52f;
                float occlusion = 0;
                for (int step = 5; step <= 80 && y+step < H && x >= step/2; step *= 2)
                {
                    float blocker = relief[k+step*W-step/2] - z;
                    occlusion = Mathf.Max(occlusion, Mathf.Clamp01(blocker*H/step-.19f));
                }
                float rim = (1-Mathf.SmoothStep(0,1,z*6f))*(1-occlusion);
                sample.r = Mathf.Clamp01(sample.r*.84f + .12f + Mathf.Clamp(slope,-1,1)*.14f - .32f*occlusion);
                sample.b = rim;
                pixels[index] = sample;
            }
        }
    }
}
