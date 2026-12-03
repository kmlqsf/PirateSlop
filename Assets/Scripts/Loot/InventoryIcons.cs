using PirateSlop.Networking;
using UnityEngine;

namespace PirateSlop
{
    [CreateAssetMenu(menuName = "PirateSlop/Inventory Icons")]
    public sealed class InventoryIcons : ScriptableObject
    {
        public Texture2D[] Icons;
        public Texture2D ChestIcon;
        public Texture2D HotbarBase, HotbarSelected;
        static Material sharedHudMaterial;
        static Texture2D brassItems;
        static bool brassItemsLoaded;
        static readonly string[] numberStrings = new string[100];

        static InventoryIcons()
        {
            for (int i = 0; i < 100; i++) numberStrings[i] = i.ToString();
        }
        static string Num(int n) => n >= 0 && n < 100 ? numberStrings[n] : n.ToString();

        static Material HudMaterial
        {
            get
            {
                if (sharedHudMaterial == null)
                {
                    var shader = Resources.Load<Shader>("HudIcon");
                    if (shader != null) sharedHudMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                }
                return sharedHudMaterial;
            }
        }

        public void DrawHotbarSlot(Rect rect, InventoryItem item, int count, string key, bool selected)
        {
            if (Event.current.type != EventType.Repaint) return;
            float scale = rect.height / 56f;
            float baseY = rect.yMax - 7f * scale;
            Color line = selected ? BrassHud.Ivory : new Color(.83f, .69f, .44f, .67f);
            float keyGap = 8 * scale;
            BrassHud.Line(new(rect.x + 1, baseY), new(rect.center.x - keyGap, baseY), line, selected ? 2 * scale : scale);
            BrassHud.Line(new(rect.center.x + keyGap, baseY), new(rect.xMax - 1, baseY), line, selected ? 2 * scale : scale);
            Color keyTint = selected ? BrassHud.Ivory : Color.Lerp(BrassHud.Brass, BrassHud.Ivory, .45f);
            BrassHud.Label(new Rect(rect.center.x - 10 * scale, baseY - 10 * scale, 20 * scale, 20 * scale), key, keyTint, Mathf.RoundToInt(15 * scale));
            int index = (int)item;
            if (item != InventoryItem.None && index >= 0 && Icons != null && index < Icons.Length && Icons[index] != null)
            {
                var icon = Icons[index];
                Rect picture = new(rect.x + 2 * scale, rect.y + scale, rect.width - 4 * scale, rect.height - 13 * scale);
                float fit = Mathf.Min(picture.width / icon.width, picture.height / icon.height);
                var target = new Rect(picture.center.x - icon.width * fit * .5f, picture.center.y - icon.height * fit * .5f, icon.width * fit, icon.height * fit);
                if (!DrawModelIcon(picture, item))
                {
                    if (HudMaterial is Material material)
                    {
                        material.SetFloat("_Edge", 1f);
                        material.SetFloat("_Brass", 1f);
                        Graphics.DrawTexture(target, icon, new Rect(0, 0, 1, 1), 0, 0, 0, 0, Color.white, material);
                        material.SetFloat("_Brass", 0f);
                        material.SetFloat("_Edge", 0f);
                    }
                    else GUI.DrawTexture(target, icon, ScaleMode.ScaleToFit, true);
                }
            }
            else BrassHud.HollowDiamond(new Vector2(rect.center.x, rect.y + rect.height * .40f), 5 * scale, line);
            if (count > 1)
                BrassHud.Label(new Rect(rect.xMax - 20 * scale, rect.y + 2 * scale, 20 * scale, 18 * scale), Num(count), BrassHud.Ivory, Mathf.RoundToInt(13 * scale));
        }

        static bool DrawModelIcon(Rect picture, InventoryItem item)
        {
            if (item < InventoryItem.Fish || item > InventoryItem.MortarKit || CannonAmmo.IsBall(item)) return false;
            if (!brassItemsLoaded)
            {
                brassItems = Resources.Load<Texture2D>("BrassHudItems");
                brassItemsLoaded = true;
            }
            if (brassItems == null) return false;
            const float columns = 8;
            float rows = brassItems.height / 128f;
            int index = (int)item;
            float size = Mathf.Min(picture.width, picture.height);
            var cell = new Rect(index % 8 / columns, 1 - (index / 8 + 1) / rows, 1 / columns, 1 / rows);
            var square = new Rect(picture.center.x - size * .5f, picture.center.y - size * .5f, size, size);
            var old = GUI.color;
            GUI.color = new Color(.08f, .06f, .045f, .6f);
            GUI.DrawTextureWithTexCoords(new Rect(square.x + 1, square.y + 1, size, size), brassItems, cell);
            GUI.color = Color.white;
            GUI.DrawTextureWithTexCoords(square, brassItems, cell);
            GUI.color = old;
            return true;
        }

        public void DrawAmmoPair(Rect rect, InventoryItem item, int count, string key, bool selected, bool rejected)
        {
            if (Event.current.type != EventType.Repaint) return;
            float scale = rect.height / 56f, diameter = 17 * scale;
            Color line = rejected ? BrassHud.Danger : selected ? BrassHud.Ivory : BrassHud.Brass;
            for (int socket = 0; socket < PlayerInventory.AmmoCapacity; socket++)
            {
                var well = new Rect(rect.center.x + (socket - 1) * (diameter + 4 * scale) + 2 * scale, rect.y + 17 * scale, diameter, diameter);
                bool filled = socket < count;
                bool hasIcon = Icons != null && (int)item >= 0 && (int)item < Icons.Length && Icons[(int)item] != null;
                BrassHud.Socket(well, filled && (item == InventoryItem.Cannonball || !hasIcon), rejected);
                int index = (int)item;
                if (filled && item != InventoryItem.Cannonball && index >= 0 && Icons != null && index < Icons.Length && Icons[index] != null)
                {
                    float inset = 2 * scale;
                    GUI.DrawTexture(new Rect(well.x + inset, well.y + inset, well.width - 2 * inset, well.height - 2 * inset), Icons[index], ScaleMode.ScaleToFit);
                }
            }
            float baseY = rect.yMax - 7 * scale;
            BrassHud.Line(new(rect.center.x - 23 * scale, baseY), new(rect.center.x - 8 * scale, baseY), line, scale);
            BrassHud.Line(new(rect.center.x + 8 * scale, baseY), new(rect.center.x + 23 * scale, baseY), line, scale);
            Color keyTint = rejected || selected ? line : Color.Lerp(BrassHud.Brass, BrassHud.Ivory, .45f);
            BrassHud.Label(new Rect(rect.center.x - 10 * scale, baseY - 10 * scale, 20 * scale, 20 * scale), key, keyTint, Mathf.RoundToInt(15 * scale));
        }

        public static string ItemName(InventoryItem item) => item switch
        {
            InventoryItem.Fish => "Рыба",
            InventoryItem.Pufferfish => "Иглобрюх",
            InventoryItem.Swordfish => "Рыба-меч",
            InventoryItem.Wine => "Jesus Whine",
            InventoryItem.Musket => "Мушкет",
            InventoryItem.DoubleBarrel => "Двустволка",
            InventoryItem.BombParrot => "Попугай",
            InventoryItem.HolyGrenade => "Святая граната",
            InventoryItem.Spyglass => "Подзорная труба",
            InventoryItem.VortexBottle => "Бутылка вихря",
            InventoryItem.FogBottle => "Бутылка тумана",
            InventoryItem.Barricade => "Баррикада",
            InventoryItem.Lantern => "Ручной фонарь",
            InventoryItem.HandMortar => "Ручная мортира",
            InventoryItem.ExplosiveBall => "Взрывное ядро",
            InventoryItem.FireStaff => "Посох огня",
            InventoryItem.LightningStaff => "Посох молнии",
            InventoryItem.IceStaff => "Посох льда",
            InventoryItem.MortarKit => "Разобранная мортира",
            InventoryItem.GrapplingHook => "Крюк-кошка",
            InventoryItem.BoardingHook => "Абордажный крюк",
            InventoryItem.Pistol => "Пистолет",
            InventoryItem.Rod => "Удочка",
            InventoryItem.Cannon => "Пушка",
            InventoryItem.Cannonball => "Ядро",
            InventoryItem.FireCannonball => "Огненное",
            InventoryItem.IceCannonball => "Ледяное",
            InventoryItem.PushCannonball => "Толчковое",
            InventoryItem.BoomerangCannonball => "Бумеранг",
            InventoryItem.Mallet => "Киянка",
            InventoryItem.Plank => "Доска",
            InventoryItem.Sabre => "Сабля",
            InventoryItem.Rum => "Ром",
            _ => ""
        };
        public bool DrawLootSlot(Rect rect, InventoryItem item, int count)
        {
            bool hover = item != InventoryItem.None && rect.Contains(Event.current.mousePosition);
            bool clicked = GUI.Button(rect, GUIContent.none, GUIStyle.none);
            if (Event.current.type != EventType.Repaint) return clicked;

            if (item == InventoryItem.None)
            {
                BrassHud.HollowDiamond(rect.center, 3, new Color(.83f, .69f, .44f, .30f));
                return clicked;
            }
            if (hover)
            {
                PirateHudStyle.Brush(new Rect(rect.x - 4, rect.y - 3, rect.width + 8, rect.height + 6), new Color(.35f, .26f, .15f, .52f));
                BrassHud.Line(new Vector2(rect.x + 13, rect.yMax - 3), new Vector2(rect.xMax - 13, rect.yMax - 3),
                    GUI.enabled ? BrassHud.Brass : BrassHud.Danger, 1);
            }
            var picture = new Rect(rect.x + 8, rect.y + 4, rect.width - 16, rect.height - 10);
            int index = (int)item;
            bool hasIcon = Icons != null && index >= 0 && index < Icons.Length && Icons[index] != null;
            if (CannonAmmo.IsBall(item))
            {
                if (item != InventoryItem.Cannonball && hasIcon)
                {
                    bool roundPreview = item is InventoryItem.FireCannonball or InventoryItem.IceCannonball or InventoryItem.PushCannonball;
                    if ((roundPreview || item == InventoryItem.BoardingHook) && HudMaterial is Material material)
                    {
                        var source = roundPreview ? new Rect(.203125f, .203125f, .59375f, .59375f) : new Rect(0, 0, 1, 1);
                        float size = Mathf.Min(picture.width, picture.height);
                        var iconRect = new Rect(picture.center.x - size * .5f, picture.center.y - size * .5f, size, size);
                        material.SetFloat("_CutBlack", 1f);
                        Graphics.DrawTexture(iconRect, Icons[index], source, 0, 0, 0, 0, Color.white, material);
                        material.SetFloat("_CutBlack", 0f);
                    }
                    else GUI.DrawTexture(picture, Icons[index], ScaleMode.ScaleToFit);
                }
                else
                {
                    float diameter = Mathf.Min(picture.width, picture.height) * .84f;
                    BrassHud.IronBall(new Rect(picture.center.x - diameter / 2, picture.center.y - diameter / 2, diameter, diameter));
                }
            }
            else if (!DrawModelIcon(picture, item) && hasIcon)
                GUI.DrawTexture(picture, Icons[index], ScaleMode.ScaleToFit);
            if (count > 1)
                BrassHud.Label(new Rect(rect.xMax - 23, rect.yMax - 24, 20, 18), Num(count), BrassHud.Ivory, 13);
            return clicked;
        }
    }
}
