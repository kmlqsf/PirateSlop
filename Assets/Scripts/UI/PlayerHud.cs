using UnityEngine;
using PirateSlop.Networking;

namespace PirateSlop
{
    public sealed class PlayerHud : MonoBehaviour
    {
        AdvancedPlayerController motor;
        CombatHealth health;
        PlayerInventory inventory;
        PirateWeapon weapon;
        NetworkPlayer network;
        FirearmHandling handling;
        NetworkEquipment equipment;
        NetworkCrewBell crewBell;
        float trailingHealth;
        NetworkShip hudShip;
        SailSystem hudSails;
        ShipFlooding hudFlooding;
        void Awake()
        {
            motor = GetComponent<AdvancedPlayerController>(); health = GetComponent<CombatHealth>();
            inventory = GetComponent<PlayerInventory>(); weapon = GetComponent<PirateWeapon>();
            network = GetComponent<NetworkPlayer>(); trailingHealth = health.MaxHealth;
            handling=GetComponent<FirearmHandling>();equipment=GetComponent<NetworkEquipment>();
            crewBell = GetComponent<NetworkCrewBell>();
        }
        readonly CannonRangeHud cannonRange = new();
        void Update()
        {
            trailingHealth = Mathf.MoveTowards(trailingHealth, health.Current, Time.deltaTime * 22);
            if (network == null || network.IsOwner) cannonRange.Update(motor.ActiveCannon);
        }
        public static float CompassWidth => Mathf.Min(1020f * BrassHud.Scale, Screen.width * .58f);
        static readonly string[] CompassRussian = { "С", "СВ", "В", "ЮВ", "Ю", "ЮЗ", "З", "СЗ" };
        static readonly string[] CompassEnglish = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
        public static void DrawCompass(Camera view)
        {
            if (view == null || !view.enabled || SessionController.MenuOpen) return;
            float scale = BrassHud.Scale;
            float width = CompassWidth;
            float center = Screen.width * .5f;
            float top = 12f * scale;
            float heading = Mathf.Repeat(view.transform.eulerAngles.y, 360f);
            var directions = Localization.Current == GameLanguage.English ? CompassEnglish : CompassRussian;
            float rail = top + 42f * scale;
            Vector2 left = new(center - 41 * scale, rail), right = new(center + 41 * scale, rail);
            Vector2 insetLeft = new(center - 24 * scale, rail + 21 * scale), insetRight = new(center + 24 * scale, rail + 21 * scale);
            BrassHud.Line(new Vector2(center - width * .5f, rail), left, BrassHud.Brass, scale);
            BrassHud.Line(left, insetLeft, BrassHud.Brass, scale);
            BrassHud.Line(insetLeft, insetRight, BrassHud.Brass, scale);
            BrassHud.Line(insetRight, right, BrassHud.Brass, scale);
            BrassHud.Line(right, new Vector2(center + width * .5f, rail), BrassHud.Brass, scale);
            float pixelsPerDegree = width / 120f;
            int first = Mathf.FloorToInt((heading - 60f) / 5f) * 5;
            for (int angle = first; angle <= heading + 60f; angle += 5)
            {
                float offset = (angle - heading) * pixelsPerDegree;
                float fade = Mathf.Clamp01((width * .5f - Mathf.Abs(offset)) / (width * .12f));
                if (fade <= 0f || Mathf.Abs(offset) < 32 * scale) continue;
                int degrees = (angle % 360 + 360) % 360;
                bool cardinal = degrees % 45 == 0;
                bool numbered = degrees % 15 == 0;
                float x = center + offset;
                Color tint = cardinal ? BrassHud.Ivory : BrassHud.Brass;
                tint.a = fade;
                float height = (cardinal ? 12f : numbered ? 8f : 4f) * scale;
                PirateHudStyle.Fill(new Rect(x - scale * .5f, top + 44f * scale - height, scale, height), tint);
                if (!numbered) continue;
                var numeral = BrassHud.Ivory;
                numeral.a = fade;
                BrassHud.Label(new Rect(x - 24f * scale, top + 15f * scale, 48f * scale, 19f * scale),
                    degrees.ToString("000"), numeral, Mathf.RoundToInt(14 * scale));
                if (cardinal)
                    BrassHud.Label(new Rect(x - 25f * scale, top - 5f * scale, 50f * scale, 23f * scale),
                        directions[degrees / 45], tint, Mathf.RoundToInt(17 * scale), FontStyle.Bold);
            }
            BrassHud.Label(new Rect(center - 34 * scale, rail - 8 * scale, 68 * scale, 30 * scale),
                (Mathf.RoundToInt(heading) % 360).ToString("000"), BrassHud.Ivory, Mathf.RoundToInt(19 * scale), FontStyle.Bold);
            PirateHudStyle.Diamond(new Vector2(center, top + 7 * scale), 7 * scale, BrassHud.Brass);
        }
        void OnGUI()
        {
            if (PirateSlop.GameVersionOverlay.InterfaceHidden) return;
            if (Event.current.type != EventType.Repaint) return;
            if (motor.PlayerCamera == null || !motor.PlayerCamera.enabled || (network != null && !network.IsOwner) || SessionController.MenuOpen) return;
            if (ShipSpyglassView.IsViewing) return;
            if (GameSettings.Compass) DrawCompass(motor.PlayerCamera);
            TargetMarkHud.Draw(network, motor.PlayerCamera);
            cannonRange.Draw(motor.ActiveCannon);
            float scale = BrassHud.Scale;
            float sideY = Screen.width < 1100 ? Screen.height - 138 * scale : Screen.height - 57 * scale;
            float hpX = Mathf.Min(Screen.width * .12f, 260 * scale);
            float hpWidth = Mathf.Min(Screen.width * .125f, 260 * scale);
            var bar = new Rect(hpX + 31 * scale, sideY + 13 * scale, hpWidth, 5 * scale);
            Color healthColor = health.Current < 30 ? BrassHud.Danger : BrassHud.Ivory;
            if (health.IsDead)
            {
                float deathWidth = Mathf.Min(660f, Screen.width - 40f);
                float deathX = (Screen.width - deathWidth) * .5f;
                float deathY = Screen.height - 205f;
                float textWidth = deathWidth - 30f;
                PirateHudStyle.Brush(new Rect(deathX - 38, deathY - 32, deathWidth + 76, 240), new Color(.013f, .024f, .029f, .96f));
                float center = Screen.width * .5f;
                BrassHud.HollowDiamond(new Vector2(center, deathY - 3), 4 * scale, BrassHud.Brass);
                BrassHud.Line(new(center - 88 * scale, deathY - 3), new(center - 11 * scale, deathY - 3), BrassHud.Brass, scale);
                BrassHud.Line(new(center + 11 * scale, deathY - 3), new(center + 88 * scale, deathY - 3), BrassHud.Brass, scale);
                bool eliminated = network != null && network.Eliminated.Value;
                BrassHud.Label(new Rect(deathX + 15, deathY + 5, textWidth, 30), Localization.T(eliminated ? "Корабль потерян" : "Вы пали в бою"), BrassHud.Ivory, Mathf.RoundToInt(25 * scale), FontStyle.Bold);
                if (!health.CanRespawn)
                    PirateHudStyle.Label(new Rect(deathX + 15, deathY + 40, textWidth, 36), Localization.T("Возрождение недоступно"), PirateHudStyle.Paper);
                else
                {
                    PirateHudStyle.Label(new Rect(deathX + 15, deathY + 35, textWidth, 25), Localization.F("Возрождение через {0:0} с", Mathf.CeilToInt(health.RespawnRemaining)), PirateHudStyle.Paper);
                    BrassHud.Rule(new Rect(deathX + deathWidth * .25f, deathY + 65, deathWidth * .5f, 3), health.RespawnRemaining / CombatHealth.RespawnDelay, BrassHud.Brass);
                    if (crewBell != null)
                    {
                        string rescue = crewBell.RescueRequested ? Localization.T("Просьба отправлена · 3 звонка и 1 ром") :
                            Localization.F("{0} — попросить о помощи · 3 звонка и 1 ром", KeyBindings.Label(GameAction.Reload));
                        PirateHudStyle.Label(new Rect(deathX + 15, deathY + 77, textWidth, 27), rescue, BrassHud.Brass);
                    }
                    if (network != null && network.PactSeconds > 0f)
                        PirateHudStyle.Label(new Rect(deathX + 15, deathY + 102, textWidth, 23), Localization.F("Договор с морем · {0:0} с", Mathf.CeilToInt(network.PactSeconds)), BrassHud.Ivory);
                }
                
                if (motor.SpectatorTarget != null && motor.SpectatorTarget.Motor != null && !motor.SpectatorTarget.Motor.IsDead)
                {
                    PirateHudStyle.Label(new Rect(deathX + 15, deathY + 130, textWidth, 25), Localization.F("Наблюдение: {0}", motor.SpectatorTarget.DisplayName), PirateHudStyle.Gold, false, TextAnchor.MiddleCenter);
                    PirateHudStyle.Label(new Rect(deathX + 15, deathY + 155, textWidth, 25), Localization.T("ЛКМ — следующий союзник · мышь — обзор"), PirateHudStyle.Muted, false, TextAnchor.MiddleCenter);
                }
                else if (motor.FreeSpectating)
                {
                    PirateHudStyle.Label(new Rect(deathX + 15, deathY + 130, textWidth, 25), Localization.T("Свободное наблюдение"), PirateHudStyle.Gold);
                    PirateHudStyle.Label(new Rect(deathX + 15, deathY + 155, textWidth, 25), Localization.T("WASD · пробел / Ctrl — вверх / вниз · Shift — быстрее"), PirateHudStyle.Muted);
                }
                else if (network != null && !eliminated)
                {
                    PirateHudStyle.Label(new Rect(deathX + 15, deathY + 130, textWidth, 25), Localization.T("Подключение к наблюдению за союзниками…"), PirateHudStyle.Muted, false, TextAnchor.MiddleCenter);
                }
                return;
            }
            BrassHud.Label(new Rect(hpX, sideY, 24 * scale, 30 * scale), "♥", healthColor, Mathf.RoundToInt(23 * scale));
            BrassHud.Rule(bar, trailingHealth / health.MaxHealth, BrassHud.Brass);
            PirateHudStyle.Fill(new Rect(bar.x, bar.y, bar.width * Mathf.Clamp01(health.Current / health.MaxHealth), bar.height), healthColor);
            BrassHud.Label(new Rect(bar.xMax + 7 * scale, sideY, 34 * scale, 30 * scale), health.Current.ToString("0"), healthColor, Mathf.RoundToInt(17 * scale));
            if (motor.BreathFraction < .99f)
            {
                bool lowAir = motor.IsSwimming && motor.BreathFraction < .25f;
                Color airColor = lowAir ? BrassHud.Danger : new Color(.55f, .83f, .95f);
                BrassHud.Label(new Rect(bar.x, sideY - 26 * scale, bar.width, 22 * scale),
                    lowAir ? Localization.F("Мало воздуха · {0}", KeyBindings.Label(GameAction.Jump)) : Localization.T("Воздух"),
                    lowAir ? airColor : BrassHud.Ivory, Mathf.RoundToInt(14 * scale));
                BrassHud.Rule(new Rect(bar.x, sideY - 2 * scale, bar.width, 3 * scale), motor.BreathFraction, airColor);
            }
            if (network != null && network.Ship != null)
            {
                if (health.Current < health.MaxHealth || inventory.SelectionHintVisible && inventory.ItemAt(inventory.SelectedSlot) == InventoryItem.Rum)
                    PirateHudStyle.Label(new Rect(24, sideY - 65, 330, 24), Localization.F("Ром корабля: {0} быстрых возрождений", network.Ship.RumCount), network.Ship.RumCount > 0 ? PirateHudStyle.Paper : PirateHudStyle.Gold);
                if (hudShip != network.Ship)
                {
                    hudShip = network.Ship;
                    hudSails = hudShip.GetComponent<SailSystem>();
                    hudFlooding = hudShip.GetComponent<ShipFlooding>();
                }
                float water = hudFlooding != null ? hudFlooding.Level : 0;
                BrassHud.Ship(new Rect(Screen.width - 215 * scale, 32 * scale, 164 * scale, 88 * scale), hudSails,
                    hudShip.IsSinking ? 1 : water, hudShip.FloodDeathProgress);
            }
            if (inventory.PistolSelected || (equipment!=null && equipment.Active && (equipment.Firearm || equipment.HandMortar)))
            {
                int count=inventory.PistolSelected ? (weapon.Loaded?1:0) : equipment.LoadedRounds;
                bool reload=inventory.PistolSelected ? weapon.Reloading : equipment.IsReloading;
                var ammo = new Rect(Screen.width - 185 * scale, sideY, 139 * scale, 30 * scale);
                string label = reload ? Localization.T("Перезарядка…") : count == 0
                    ? Localization.F("{0} — зарядить", KeyBindings.Label(GameAction.Reload)) : count.ToString() + " / ∞";
                BrassHud.Label(ammo, label, BrassHud.Ivory, Mathf.RoundToInt(17 * scale));
                if (reload)
                    BrassHud.Rule(new Rect(ammo.x + 20 * scale, ammo.yMax, ammo.width - 40 * scale, 3 * scale),
                        inventory.PistolSelected ? weapon.ReloadProgress : equipment.ReloadProgress, BrassHud.Brass);
            }
            if (motor.InputActive && motor.ActiveHarpoon == null && !ShipSpyglassView.IsViewing)
            {
                if(equipment!=null && equipment.Scoped && !inventory.ControlFocused) return;
                float x = Screen.width / 2f, y = Screen.height / 2f;
                if (motor.ActiveCannon != null && !motor.ActiveCannon.IsMortar && motor.ActiveCannon.Muzzle != null)
                {
                    Vector3 sight = motor.PlayerCamera.WorldToScreenPoint(motor.CannonSightPoint);
                    if (sight.z <= 0f) return;
                    x = sight.x;
                    y = Screen.height - sight.y;
                    PirateHudStyle.Fill(new Rect(x - 9, y - 1, 5, 2), PirateHudStyle.Paper);
                    PirateHudStyle.Fill(new Rect(x + 4, y - 1, 5, 2), PirateHudStyle.Paper);
                    PirateHudStyle.Fill(new Rect(x - 1, y - 9, 2, 5), PirateHudStyle.Paper);
                }
                if (motor.ActiveCannon == null && !inventory.PistolSelected && (handling == null || !handling.Available))
                    BrassHud.Reticle(new Vector2(x, y), scale);
                else PirateHudStyle.Fill(new Rect(x - 1, y - 1, 2, 2), BrassHud.Ivory);
                if (motor.ActiveCannon != null) return;
                if (inventory.ControlFocused) return;
                if (inventory.PistolSelected)
                {
                    PirateHudStyle.Fill(new Rect(x - 10, y - 1, 7, 2), PirateHudStyle.Paper);
                    PirateHudStyle.Fill(new Rect(x + 3, y - 1, 7, 2), PirateHudStyle.Paper);
                    PirateHudStyle.Fill(new Rect(x - 1, y - 10, 2, 7), PirateHudStyle.Paper);
                    PirateHudStyle.Fill(new Rect(x - 1, y + 3, 2, 7), PirateHudStyle.Paper);
                }
                else if (handling!=null && handling.Available && !handling.Aiming)
                {
                    float radius=handling.ReticleRadius;
                    PirateHudStyle.Fill(new Rect(x-radius-5,y,5,1),PirateHudStyle.Paper);
                    PirateHudStyle.Fill(new Rect(x+radius,y,5,1),PirateHudStyle.Paper);
                    PirateHudStyle.Fill(new Rect(x,y-radius-5,1,5),PirateHudStyle.Paper);
                    PirateHudStyle.Fill(new Rect(x,y+radius,1,5),PirateHudStyle.Paper);
                }
            }
        }
    }
}
