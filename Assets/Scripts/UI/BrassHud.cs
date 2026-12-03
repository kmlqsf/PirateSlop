using UnityEngine;

namespace PirateSlop
{
    public static class BrassHud
    {
        public static readonly Color Ivory = new(1f, .936f, .797f);
        public static readonly Color Brass = new(.83f, .69f, .44f);
        public static readonly Color Shade = new(.025f, .038f, .043f, .9f);
        public static readonly Color Danger = new(1f, .50f, .38f);
        static GUIStyle text;
        static Texture2D round, outline, shot, hull, hullBorder;
        static readonly Texture2D[] sails = new Texture2D[2];
        static readonly Vector2[] hullShape =
        {
            new(0, 0), new(.14f, .24f), new(.85f, .24f), new(.9f, .1f), new(1, .07f),
            new(.94f, .48f), new(.91f, .79f), new(.87f, .95f), new(.82f, 1), new(.26f, 1),
            new(.2f, .95f), new(.15f, .8f), new(.10f, .59f), new(.06f, .34f)
        };
        static readonly Vector2[] course =
        {
            new(.13f, .02f), new(.50f, .08f), new(.87f, .02f), new(.93f, .47f),
            new(1, 1), new(.50f, .91f), new(0, 1), new(.07f, .47f)
        };
        static readonly Vector2[] mizzen = { new(.96f, 0), new(1, 1), new(0, 1), new(.45f, .59f) };
        static readonly float[] waveHeights = { .15f, .75f, 1f, .48f, .11f, .68f, 1f, .40f, .05f };

        public static float Scale => Mathf.Clamp(Screen.height / 1080f, .68f, 2.4f);

        public static void Label(Rect rect, string value, Color color, int size, FontStyle weight = FontStyle.Normal)
        {
            text ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, wordWrap = false, clipping = TextClipping.Clip };
            text.fontSize = size;
            text.fontStyle = weight;
            Color shadow = Shade;
            shadow.a *= color.a;
            text.normal.textColor = shadow;
            GUI.Label(new Rect(rect.x + 1, rect.y + 1, rect.width, rect.height), value, text);
            text.normal.textColor = color;
            GUI.Label(rect, value, text);
        }

        public static void Line(Vector2 from, Vector2 to, Color color, float thickness)
        {
            var delta = to - from;
            var matrix = GUI.matrix;
            GUIUtility.RotateAroundPivot(Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg, from);
            PirateHudStyle.Fill(new Rect(from.x, from.y - thickness / 2, delta.magnitude, thickness), color);
            GUI.matrix = matrix;
        }

        public static void Rule(Rect rect, float fill, Color color)
        {
            PirateHudStyle.Fill(new Rect(rect.x - 1, rect.y - 1, rect.width + 2, rect.height + 2), Shade);
            PirateHudStyle.Fill(rect, new Color(.81f, .69f, .49f, .36f));
            PirateHudStyle.Fill(new Rect(rect.x, rect.y, rect.width * Mathf.Clamp01(fill), rect.height), color);
        }

        public static void HollowDiamond(Vector2 center, float radius, Color color)
        {
            Vector2 top = center + Vector2.up * radius, bottom = center + Vector2.down * radius;
            Vector2 left = center + Vector2.left * radius, right = center + Vector2.right * radius;
            float stroke = Mathf.Max(1, radius * .18f);
            Line(top, left, color, stroke);
            Line(left, bottom, color, stroke);
            Line(bottom, right, color, stroke);
            Line(right, top, color, stroke);
        }

        public static void Reticle(Vector2 center, float scale)
        {
            round ??= Circle(false, false);
            outline ??= Circle(true, false);
            float radius = 8 * scale;
            var border = new Rect(center.x - radius - 1, center.y - radius - 1, 2 * radius + 2, 2 * radius + 2);
            Tint(border, outline, Shade);
            Tint(new Rect(center.x - radius, center.y - radius, 2 * radius, 2 * radius), outline, Ivory);
            for (int i = 0; i < 4; i++)
            {
                Vector2 direction = i switch { 0 => Vector2.up, 1 => Vector2.right, 2 => Vector2.down, _ => Vector2.left };
                Line(center + direction * (11 * scale), center + direction * (19 * scale), Ivory, scale);
            }
        }

        public static void MouseLeft(Rect rect)
        {
            GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, Shade, 0, rect.width * .47f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, Brass, 1, rect.width * .47f);
            PirateHudStyle.Fill(new Rect(rect.x + rect.width * .13f, rect.y + rect.height * .15f, rect.width * .34f, rect.height * .29f), Brass);
        }

        public static void Socket(Rect rect, bool filled, bool alert)
        {
            round ??= Circle(false, false);
            outline ??= Circle(true, false);
            Tint(rect, round, Shade);
            Tint(rect, outline, alert ? Danger : Brass);
            if (filled) IronBall(new Rect(rect.x + rect.width * .15f, rect.y + rect.height * .15f, rect.width * .7f, rect.height * .7f));
        }

        public static void IronBall(Rect rect)
        {
            shot ??= Circle(false, true);
            Tint(rect, shot, Color.white);
        }

        public static void Ship(Rect rect, SailSystem rig, float water, float death)
        {
            hull ??= Polygon(hullShape, 160, 36);
            hullBorder ??= Polygon(hullShape, 160, 36, true);
            sails[0] ??= Polygon(course, 48, 32);
            sails[1] ??= Polygon(mizzen, 48, 42);
            float x = rect.x, y = rect.y, unit = rect.width / 160f;
            Vector2 P(float px, float py) => new(x + px * unit, y + py * unit);
            Rect R(float px, float py, float w, float h) => new(x + px * unit, y + py * unit, w * unit, h * unit);
            for (int i = 0; i < 3; i++)
            {
                float mast = i == 0 ? 51 : i == 1 ? 104 : 132;
                float top = i == 0 ? 5 : i == 1 ? 16 : 31;
                Line(P(mast, top), P(mast, 70), Shade, 3.5f * unit);
                Line(P(mast, top), P(mast, 70), Brass, 1.6f * unit);
                PirateHudStyle.Diamond(P(mast, top), 2.8f * unit, Ivory);
            }
            for (int i = 0; i < 5; i++)
            {
                float deploy = rig == null ? 0 : rig.RopeCount == 0 ? rig.DeployPercentage : rig.Tension(i);
                float condition = rig == null || rig.RopeCount == 0 ? 1 : rig.Efficiency(i);
                Rect cloth = i switch { 0 => R(84, 39, 40, 22), 1 => R(88, 23, 32, 13), 2 => R(29, 36, 44, 24), 3 => R(34, 16, 34, 17), _ => R(132, 34, 17, 24) };
                if (condition <= 0) continue;
                Line(new Vector2(cloth.x, cloth.y), new Vector2(cloth.xMax, cloth.y), Brass, 1.4f * unit);
                if (deploy <= .03f) continue;
                cloth.height *= Mathf.Max(.18f, deploy);
                Tint(new Rect(cloth.x - unit, cloth.y, cloth.width + 2 * unit, cloth.height + unit), sails[i == 4 ? 1 : 0], Shade);
                Tint(cloth, sails[i == 4 ? 1 : 0], Color.Lerp(Danger, Ivory, condition));
            }
            var body = R(12, 62, 136, 24);
            Tint(new Rect(body.x - 2 * unit, body.y - unit, body.width + 4 * unit, body.height + 4 * unit), hull, Shade);
            Tint(body, hull, Shade);
            DrawFill(body, death > 0 ? 1 : water, new Color(.27f, .62f, .76f), true);
            DrawFill(body, death, Danger, false);
            Tint(body, hullBorder, Ivory);
            Line(P(3, 57), P(13, 63), Ivory, 1.7f * unit);
            Line(P(145, 64), P(155, 57), Ivory, 1.7f * unit);
        }

        static void DrawFill(Rect rect, float fraction, Color color, bool water)
        {
            fraction = Mathf.Clamp01(fraction);
            if (fraction <= 0) return;
            float h = rect.height * fraction;
            var old = GUI.color;
            GUI.color = color;
            GUI.DrawTextureWithTexCoords(new Rect(rect.x, rect.yMax - h, rect.width, h), hull, new Rect(0, 0, 1, fraction));
            if (water && fraction < .96f)
            {
                float width = 1f / waveHeights.Length;
                float height = Mathf.Min(1 - fraction, Mathf.Min(.08f, fraction * .4f));
                for (int i = 0; i < waveHeights.Length; i++)
                {
                    float band = height * waveHeights[i];
                    GUI.DrawTextureWithTexCoords(
                        new Rect(rect.x + rect.width * i * width, rect.yMax - h - band * rect.height, rect.width * width, band * rect.height),
                        hull, new Rect(i * width, fraction, width, band));
                }
            }
            GUI.color = old;
        }

        static void Tint(Rect rect, Texture2D texture, Color color)
        {
            var old = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, texture);
            GUI.color = old;
        }

        static Texture2D Circle(bool ring, bool iron)
        {
            const int size = 48;
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2((x + .5f) / size * 2 - 1, (y + .5f) / size * 2 - 1);
                    float radius = p.magnitude;
                    float alpha = Mathf.Clamp01((.94f - radius) * size * .5f);
                    if (ring) alpha *= Mathf.Clamp01((radius - .79f) * size * .5f);
                    float light = iron ? .15f + .65f * Mathf.Exp(-7f * (p - new Vector2(-.28f, .33f)).sqrMagnitude) + .10f * radius : 1;
                    pixels[y * size + x] = new Color(light, light * (iron ? .94f : 1), light * (iron ? .84f : 1), alpha);
                }
            return Create(pixels, size, size);
        }

        static Texture2D Polygon(Vector2[] points, int width, int height, bool outlineOnly = false)
        {
            var pixels = new Color[width * height];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    int coverage = 0;
                    for (int sample = 0; sample < 4; sample++)
                    {
                        float px = (x + (sample % 2 == 0 ? .25f : .75f)) / width, py = 1 - (y + (sample < 2 ? .25f : .75f)) / height;
                        bool inside = false;
                        for (int i = 0, j = points.Length - 1; i < points.Length; j = i++)
                        {
                            var a = points[j];
                            var b = points[i];
                            if ((a.y > py) != (b.y > py) && px < (b.x - a.x) * (py - a.y) / (b.y - a.y) + a.x) inside = !inside;
                        }
                        if (inside) coverage++;
                    }
                    pixels[y * width + x] = new Color(1, 1, 1, coverage * .25f);
                }
            if (!outlineOnly) return Create(pixels, width, height);
            var border = new Color[pixels.Length];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    int index = y * width + x;
                    float inner = x < 2 || x >= width - 2 || y < 2 || y >= height - 2 ? 0 :
                        Mathf.Min(Mathf.Min(pixels[index - 2].a, pixels[index + 2].a),
                            Mathf.Min(pixels[index - width * 2].a, pixels[index + width * 2].a));
                    border[index] = new Color(1, 1, 1, Mathf.Max(0, pixels[index].a - inner));
                }
            return Create(border, width, height);
        }

        static Texture2D Create(Color[] pixels, int width, int height)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            texture.SetPixels(pixels);
            texture.Apply(false, true);
            return texture;
        }
    }
}
