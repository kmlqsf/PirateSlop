using UnityEngine;

namespace PirateSlop
{
    [DefaultExecutionOrder(10000)]
    public sealed class ContextPrompt : MonoBehaviour
    {
        struct Prompt
        {
            public string Text, Input;
            public Transform Anchor;
            public Vector3 LocalPoint;
            public float Progress;
            public int Priority;
            public bool Anchored, WhileWorking;
        }

        static Prompt collecting, visible;
        static int frame = -1;
        AdvancedPlayerController motor;
        void Awake() => motor = GetComponent<AdvancedPlayerController>();

        static void AdvanceFrame()
        {
            int now = Time.frameCount;
            if (frame == now) return;
            visible = frame == now - 1 ? collecting : default;
            collecting = default;
            frame = now;
        }

        static bool Accept(string value, int priority)
        {
            AdvanceFrame();
            return !string.IsNullOrWhiteSpace(value) && (collecting.Text == null || priority >= collecting.Priority);
        }

        public static void Offer(string value, int priority = 0)
        {
            if (Accept(value, priority))
                collecting = new Prompt { Text = value, Priority = priority };
        }

        public static void OfferAt(Transform target, Vector3 point, string value, string input = null, float fraction = -1, int priority = 40, bool whileWorking = false)
        {
            if (target == null || !Accept(value, priority)) return;
            collecting = new Prompt
            {
                Text = value,
                Input = input,
                Anchor = target,
                LocalPoint = target.InverseTransformPoint(point),
                Progress = fraction,
                Priority = priority,
                Anchored = true,
                WhileWorking = whileWorking
            };
        }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || GameVersionOverlay.InterfaceHidden || PlayerInventory.LootWindowOpen || !motor.IsLocal) return;
            AdvanceFrame();
            if (visible.Text == null) return;
            if (!motor.InputActive && !(visible.WhileWorking && motor.ShipActivityLocked && !motor.IsDead &&
                !PirateSlop.Networking.SessionController.MenuOpen && !RoguelikeUpgradeUI.WindowOpen)) return;
            if (visible.Anchored)
            {
                if (visible.Anchor != null && visible.Anchor.gameObject.activeInHierarchy) DrawAt(visible);
                return;
            }
            Draw(visible.Text);
        }

        void DrawAt(Prompt prompt)
        {
            var camera = motor.PlayerCamera;
            if (camera == null || !camera.enabled) return;
            Vector3 point = camera.WorldToScreenPoint(prompt.Anchor.TransformPoint(prompt.LocalPoint));
            if (point.z <= 0 || point.x <= 0 || point.x >= Screen.width || point.y <= 0 || point.y >= Screen.height) return;
            float scale = BrassHud.Scale;
            spatialFont ??= new GUIStyle(GUI.skin.label) { wordWrap = false, fontStyle = FontStyle.Normal };
            spatialFont.fontSize = Mathf.RoundToInt(21 * scale);
            measure.text = prompt.Input;
            float glyphWidth = string.IsNullOrEmpty(prompt.Input) ? 0 : Mathf.Max(26 * scale, spatialFont.CalcSize(measure).x + 10 * scale);
            measure.text = prompt.Text;
            float labelWidth = Mathf.Min(spatialFont.CalcSize(measure).x + 7 * scale, Screen.width - glyphWidth - 28 * scale);
            float width = labelWidth + glyphWidth;
            Vector2 pin = new(point.x, Screen.height - point.y);
            bool extendRight = pin.x + width + 48 * scale <= Screen.width - 12 * scale;
            float x = Mathf.Clamp(extendRight ? pin.x + 38 * scale : pin.x - width - 38 * scale, 10 * scale, Screen.width - width - 10 * scale);
            float baseline = Mathf.Clamp(pin.y - 13 * scale, 102 * scale, Screen.height - 112 * scale);
            Vector2 end = new(extendRight ? x : x + width, baseline);
            Vector2 elbow = end + Vector2.right * (extendRight ? -13 * scale : 13 * scale);
            BrassHud.HollowDiamond(pin, 4 * scale, BrassHud.Brass);
            BrassHud.Line(pin, elbow, BrassHud.Shade, 3 * scale);
            BrassHud.Line(pin, elbow, BrassHud.Brass, scale);
            BrassHud.Line(elbow, end, BrassHud.Brass, scale);
            if (prompt.Input == "ЛКМ")
                BrassHud.MouseLeft(new Rect(x + 4 * scale, baseline - 23 * scale, 13 * scale, 19 * scale));
            else if (glyphWidth > 0)
                BrassHud.Label(new Rect(x, baseline - 25 * scale, glyphWidth, 24 * scale), prompt.Input, BrassHud.Brass, Mathf.RoundToInt(14 * scale));
            BrassHud.Label(new Rect(x + glyphWidth, baseline - 34 * scale, labelWidth, 32 * scale), prompt.Text, BrassHud.Ivory, spatialFont.fontSize);
            if (prompt.Progress >= 0) BrassHud.Rule(new Rect(x + glyphWidth, baseline, labelWidth, 2 * scale), prompt.Progress, BrassHud.Brass);
            else BrassHud.Line(end, new Vector2(extendRight ? x + width * .82f : x + width * .18f, baseline), BrassHud.Brass, scale);
        }

        static GUIStyle spatialFont;
        static readonly GUIContent measure = new();
        static readonly string[] separators = { " · ", " • ", "\n" };
        static string cachedText;
        struct Row
        {
            public GUIContent key, label;
            public float keyWidth, height;
        }
        static Row[] rows;
        static float available, width, height;
        static GUIStyle promptFont;
        static void Measure(string text, float availableWidth)
        {
            if (cachedText == text && available == availableWidth) return;
            cachedText = text;
            available = availableWidth;
            var lines = text.Split(separators, System.StringSplitOptions.RemoveEmptyEntries);
            if (rows == null || rows.Length != lines.Length) rows = new Row[lines.Length];
            width = 165;
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                int split = line.IndexOf(" — ", System.StringComparison.Ordinal);
                ref Row row = ref rows[i];
                row.key = split > 0 && split <= 18 ? new GUIContent(line.Substring(0, split)) : null;
                row.label = new GUIContent(row.key == null ? line : line.Substring(split + 3));
                row.keyWidth = row.key == null ? 0 : promptFont.CalcSize(row.key).x + 12;
                width = Mathf.Max(width, row.keyWidth + promptFont.CalcSize(row.label).x + 38);
            }
            width = Mathf.Min(width, Mathf.Min(680, availableWidth));
            height = 16;
            for (int i = 0; i < rows.Length; i++)
            {
                ref Row row = ref rows[i];
                row.height = Mathf.Max(29, promptFont.CalcHeight(row.label, Mathf.Max(24, width - 36 - row.keyWidth)));
                height += row.height;
            }
        }
        public static void Draw(string text)
        {
            if (Event.current.type != EventType.Repaint || string.IsNullOrEmpty(text)) return;
            float scale = Mathf.Clamp(Screen.height / 1080f, .65f, 1.25f);
            var matrix = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(Vector3.one * scale);
            promptFont ??= new GUIStyle(GUI.skin.label) { fontSize = 17, wordWrap = true, alignment = TextAnchor.MiddleLeft };
            Measure(text, Screen.width / scale - 32);
            var panel = new Rect((Screen.width / scale - width) * .5f, Screen.height / scale - 156f - height, width, height);

            float y = panel.y + 8;
            for (int i = 0; i < rows.Length; i++)
            {
                var line = rows[i];
                var row = new Rect(panel.x + 14, y, width - 28, line.height);
                y += line.height;
                if (line.key != null)
                {
                    float keyWidth = line.keyWidth;
                    BrassHud.Line(new Vector2(row.x + 3, row.y + 23), new Vector2(row.x + keyWidth - 3, row.y + 23), BrassHud.Brass, 1);
                    promptFont.alignment = TextAnchor.MiddleCenter;
                    promptFont.normal.textColor = PirateHudStyle.Gold;
                    GUI.Label(new Rect(row.x, row.y + 2, keyWidth, 25), line.key, promptFont);
                    promptFont.alignment = TextAnchor.MiddleLeft;
                    promptFont.normal.textColor = PirateHudStyle.Paper;
                    var labelRect = new Rect(row.x + keyWidth + 8, row.y, row.width - keyWidth - 8, row.height);
                    DrawText(labelRect, line.label, BrassHud.Ivory);
                }
                else
                {
                    DrawText(row, line.label, i == 0 ? BrassHud.Ivory : PirateHudStyle.Paper);
                }
            }
            GUI.matrix = matrix;
        }
        static void DrawText(Rect rect, GUIContent content, Color color)
        {
            promptFont.normal.textColor = BrassHud.Shade;
            GUI.Label(new Rect(rect.x + 1, rect.y + 1, rect.width, rect.height), content, promptFont);
            promptFont.normal.textColor = color;
            GUI.Label(rect, content, promptFont);
        }
    }
}
