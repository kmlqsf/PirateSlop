using UnityEngine;
using UnityEngine.InputSystem;
using PirateSlop.Networking;

namespace PirateSlop
{
    [DefaultExecutionOrder(10)]
    public sealed partial class PlayerInventory : MonoBehaviour
    {
        public const int AmmoSlot = 6, SlotCount = 9, AmmoCapacity = 2;
        public const int PlankCapacity = 5;
        readonly int[] stackCounts = new int[NormalSlotStorage];
        public void SetStackCount(int slot, int count) => stackCounts[slot] = count;
        public int StackSlot(InventoryItem item)
        {
            if (item == InventoryItem.Lantern) return EmptySlot();
            for (int i = 0; i < NormalSlotStorage; i++)
                if (IsNormalSlot(i) && ItemAt(i) == item && ItemCount(i) < (item == InventoryItem.Plank ? PlankCapacity : int.MaxValue)) return i;
            return EmptySlot();
        }
        public InventoryIcons Icons;
        public int SabreSlots { get; set; } = 1 << 2;
        public bool HasSabre(int slot) => IsNormalSlot(slot) && (SabreSlots & (1 << slot)) != 0;
        public bool SabreSelected => HasSabre(SelectedSlot) && !HandsOccupied;
        static PlayerInventory lootOwner;
        public static bool LootWindowOpen => lootOwner != null && lootOwner.lootWindow;
        bool lootWindow;
        NetworkLootChest sunkenWorkChest;
        float sunkenWorkStartedAt;
        float selectionShownAt;
        string actionMessage;
        float messageUntil;
        public void ShowMessage(string message) { ammoRejectUntil = 0; actionMessage = message; messageUntil = Time.unscaledTime + 3f; }
        NetworkLootChest openChest;
        float nextLootInput;
        Cannonball aimedBall;
        SimpleCannon aimedCannon;
        PirateSlop.Harpoon.HarpoonGun aimedHarpoon;
        int harpoonExitFrame = -1;
        public void ConsumeHarpoonExitInput()
        {
            harpoonExitFrame = Time.frameCount;
            InteractionUsed = true;
        }
        readonly int[] ballCounts = new int[SlotCount];
        readonly InventoryItem[] ballItems = new InventoryItem[SlotCount];
        public InventoryItem BallItem(int slot) => BallCount(slot) > 0 ? ballItems[slot] : InventoryItem.Cannonball;
        public int BallCount(int slot) => IsAmmoSlot(slot) ? ballCounts[slot] : 0;
        public void SetBallCount(int slot, int count, InventoryItem item = InventoryItem.Cannonball) { ballCounts[slot] = count; ballItems[slot] = item; }
        public bool BallSelected => BallCount(SelectedSlot) > 0;
        readonly int[] plankCounts = new int[NormalSlotStorage];
        readonly int[] rumCounts = new int[NormalSlotStorage];
        readonly InventoryItem[] equipment = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Repeat(InventoryItem.None, NormalSlotStorage));
        public InventoryItem EquipmentAt(int slot) => IsNormalSlot(slot) ? equipment[slot] : InventoryItem.None;
        public void SetEquipment(int slot, InventoryItem item) => equipment[slot] = item;
        RumShelf aimedRumShelf;
        public int RumCount(int slot) => IsNormalSlot(slot) ? rumCounts[slot] : 0;
        public void SetRumCount(int slot, int count) => rumCounts[slot] = count;
        int malletSlots;
        public int PlankCount(int slot) => IsNormalSlot(slot) ? plankCounts[slot] : 0;
        public bool HasMallet(int slot) => IsNormalSlot(slot) && (malletSlots & (1 << slot)) != 0;
        public bool MalletSelected => HasMallet(SelectedSlot);
        public bool PlankSelected => PlankCount(SelectedSlot) > 0;
        public int TotalPlanks { get { int total = 0; foreach (int count in plankCounts) total += count; return total; } }
        public void SetRepairItems(int mallets, int slot, int count) { malletSlots = mallets; plankCounts[slot] = count; }
        public InventoryItem ItemAt(int slot) => EquipmentAt(slot) != InventoryItem.None ? EquipmentAt(slot) : HasSabre(slot) ? InventoryItem.Sabre : PistolAt(slot) ? InventoryItem.Pistol : RodAt(slot) ? InventoryItem.Rod : HasCannon(slot) ? InventoryItem.Cannon : FishCount(slot) > 0 ? InventoryItem.Fish : BallCount(slot) > 0 ? BallItem(slot) : HasMallet(slot) ? InventoryItem.Mallet : PlankCount(slot) > 0 ? InventoryItem.Plank : RumCount(slot) > 0 ? InventoryItem.Rum : InventoryItem.None;
        public bool CanFitItem(InventoryItem item)
        {
            if (item < InventoryItem.Fish || item > InventoryItem.MortarKit) return false;
            if (CannonAmmo.IsBall(item)) return FindAmmoSlot(item) >= 0;
            return StackSlot(item) >= 0;
        }
        float ammoRejectUntil;
        int rejectedAmmoSlot;
        public bool SelectionHintVisible => Time.unscaledTime - selectionShownAt < 2.5f;
        public string FullInventoryHint => Localization.T("Инвентарь заполнен");
        public string CannotFitHint(InventoryItem item)
        {
            if (!CannonAmmo.IsBall(item)) return FullInventoryHint;
            int capacity = IsAmmoSlot(ExtraAmmoSlot) ? AmmoCapacity * 2 : AmmoCapacity;
            int count = BallCount(AmmoSlot) + BallCount(ExtraAmmoSlot);
            return count == capacity ? Localization.F("Ядра {0}/{1}", count, capacity) : Localization.T("В слоте ядра другого типа");
        }
        public void RejectPickup(InventoryItem item)
        {
            ShowMessage(CannotFitHint(item));
            if (!CannonAmmo.IsBall(item)) return;
            rejectedAmmoSlot = IsAmmoSlot(SelectedSlot) ? SelectedSlot : AmmoSlot;
            ammoRejectUntil = messageUntil;
        }
        public bool CanSwapItem(InventoryItem incoming)
        {
            if (CanFitItem(incoming) || incoming < InventoryItem.Fish || incoming > InventoryItem.IceStaff) return false;
            if (CannonAmmo.IsBall(incoming)) return IsAmmoSlot(SelectedSlot) && BallCount(SelectedSlot) > 0 && BallItem(SelectedSlot) != incoming;
            return IsNormalSlot(SelectedSlot) && ItemAt(SelectedSlot) != InventoryItem.None;
        }
        public int ItemCount(int slot)
        {
            var item = ItemAt(slot);
            if (item == InventoryItem.None) return 0;
            if (CannonAmmo.IsBall(item)) return BallCount(slot);
            if (item == InventoryItem.Fish) return FishCount(slot);
            if (item == InventoryItem.Rum) return RumCount(slot);
            if (item == InventoryItem.Plank) return PlankCount(slot);
            return Mathf.Max(1, stackCounts[slot]);
        }
        public string SwapHint(InventoryItem incoming) => Localization.F("Взять: {0} • На палубу: {1} ×{2} • Shift+{3} — обменять",
            Localization.T(InventoryIcons.ItemName(incoming)), Localization.T(InventoryIcons.ItemName(ItemAt(SelectedSlot))), ItemCount(SelectedSlot), KeyBindings.Label(GameAction.Use));
        public void OpenLoot(NetworkLootChest target)
        {
            if (target == null || !target.Available || !network.IsOwner || motor.IsDead || motor.IsFrozen || network.LootHandsBusy || Vector3.Distance(transform.position, target.transform.position) > 5f) return;
            if (!lootWindow) GameAudio.Play(SoundCue.ChestOpen, target.transform.position);
            openChest = target; lootWindow = true; lootOwner = this;
            AdvancedPlayerController.SetCursor(false);
        }
        void CloseLoot(bool restoreCursor)
        {
            if (!lootWindow) return;
            if (openChest != null) GameAudio.Play(SoundCue.ChestClose, openChest.transform.position);
            lootWindow = false; openChest = null;
            if (lootOwner == this) lootOwner = null;
            if (restoreCursor) AdvancedPlayerController.SetCursor(true);
        }
        public void CloseLootForUpgrades() => CloseLoot(false);
        public SimpleCannon CannonPrefab;
        public SimpleCannon MortarPrefab;
        public Material PreviewMaterial;
        public int SelectedSlot { get; private set; }
        public int CannonSlots { get; private set; }
        public NetworkFishing Fishing { get; private set; }
        public bool HandsOccupied => (Fishing != null && Fishing.HasFish) || (network != null && network.LootHandsBusy);
        public int PistolSlots { get; set; } = 1;
        public int RodSlots { get; set; } = 2;
        public bool HasPistol => PistolSlots != 0;
        public bool HasRod => RodSlots != 0;
        public bool PistolAt(int slot) => IsNormalSlot(slot) && (PistolSlots & (1 << slot)) != 0;
        public bool RodAt(int slot) => IsNormalSlot(slot) && (RodSlots & (1 << slot)) != 0;
        readonly int[] fishCounts = new int[NormalSlotStorage];
        public int FishCount(int slot) => IsNormalSlot(slot) ? fishCounts[slot] : 0;
        public void SetFishCount(int slot, int count) => fishCounts[slot] = count;
        public bool FishSelected => FishCount(SelectedSlot) > 0;
        public bool RodSelected => RodAt(SelectedSlot);
        public bool PistolSelected => PistolAt(SelectedSlot) && !HandsOccupied;
        public bool Placing => HasCannon(SelectedSlot) || MortarSelected || BarricadeSelected;
        public bool MortarSelected => ItemAt(SelectedSlot) == InventoryItem.MortarKit;
        public bool PlacementActive => Placing && !cancelled && !HandsOccupied && !ControlFocused && !lootWindow;
        public bool InteractionUsed { get; private set; }
        public bool ControlFocused => GetComponent<DirectShipControls>()?.BlocksPrimary ?? false;
        public bool ControlItemHidden => GetComponent<DirectShipControls>()?.ItemHidden ?? false;
        AdvancedPlayerController motor;
        NetworkWeapon network;
        CannonHands hands;
        GameObject preview;
        Material previewMaterial;
        CannonPickup pickup;
        NetworkLootChest chest;
        float rotation, tilt, roll;
        bool cancelled;
        bool valid;
        bool placementPending;
        bool Networked => network != null && (network.IsClientInitialized || network.IsServerInitialized);
        public bool HasCannon(int slot) => IsNormalSlot(slot) && (CannonSlots & (1 << slot)) != 0;
        public int EmptySlot() { for (int i = 0; i < NormalSlotStorage; i++) if (IsNormalSlot(i) && ItemAt(i) == InventoryItem.None) return i; return -1; }
        public void SetContents(int mask) => CannonSlots = mask;
        public void SetSelection(int slot) { if (!SlotAvailable(slot)) return; SelectedSlot = slot; cancelled = false; selectionShownAt = Time.unscaledTime; }
        public bool AimingAtPickup()
        {
            if (motor == null || motor.PlayerCamera == null) return false;
            var camera = motor.PlayerCamera;
            Collider nearest = null;
            float distance = 5f;
            foreach (var hit in PirateSlop.PhysicsQuery.RaycastAll(camera.transform.position, camera.transform.forward, distance, ~0, QueryTriggerInteraction.Ignore))
                if (!hit.transform.IsChildOf(transform) && hit.distance < distance) { nearest = hit.collider; distance = hit.distance; }
            if (nearest == null) return false;
            var loot = nearest.GetComponentInParent<NetworkLootChest>();
            return nearest.GetComponentInParent<CannonPickup>() != null || loot != null && loot.Kind == SeaLootKind.Rigging;
        }

        void Awake()
        {
            motor = GetComponent<AdvancedPlayerController>();
            network = GetComponent<NetworkWeapon>();
            hands = GetComponent<CannonHands>();
            Fishing = GetComponent<NetworkFishing>();
            if (GetComponent<PlayerPresentation>() == null) gameObject.AddComponent<PlayerPresentation>();
            if (GetComponent<PlayerHud>() == null) gameObject.AddComponent<PlayerHud>();
        }

        void Update()
        {
            BeginBarricadeFrame();
            placementPending = false;
            InteractionUsed = false; pickup = null; chest = null; aimedBall = null; aimedCannon = null; aimedHarpoon = null; valid = false;
            aimedRumShelf = null;
            if (preview != null) preview.SetActive(false);
            if (PirateSlop.WhalePlayerInteraction.InputCaptured && motor.IsLocal) { InteractionUsed = true; return; }
            if (GetComponent<PirateSlop.ClamPlayerInteraction>()?.ConsumedInput == true) { InteractionUsed = true; return; }
            if (GetComponent<RiggingPlayerInteraction>()?.ConsumedInput == true) { InteractionUsed = true; return; }
            if (GetComponent<SternCargoPlayerInteraction>()?.ConsumedInput == true) { InteractionUsed = true; return; }
            var balanceInput = GetComponent<BalanceStonePlayer>();
            if (balanceInput != null && (balanceInput.ConsumedInput || balanceInput.BlocksInventory)) { if (lootWindow) CloseLoot(false); InteractionUsed = true; return; }
            if (RoguelikeUpgradeUI.BlocksInput) { InteractionUsed = true; return; }
            if (harpoonExitFrame == Time.frameCount)
            {
                InteractionUsed = true;
                return;
            }
            var slotInteraction = GetComponent<PirateSlop.Ships.ShipSlotMachinePlayer>();
            var pumpInteraction = GetComponent<PirateSlop.Ships.ShipBilgePumpPlayer>();
            if (pumpInteraction != null && pumpInteraction.ConsumedInput) { InteractionUsed = true; return; }
            if (slotInteraction != null && slotInteraction.ConsumedInput) { InteractionUsed = true; return; }
            if (lootWindow)
            {
                InteractionUsed = true;
                if (openChest == null || !openChest.Available || motor.IsDead || motor.IsFrozen || !Networked || network.LootHandsBusy || Vector3.Distance(transform.position, openChest.transform.position) > 5f)
                    CloseLoot(Networked && network.IsOwner && !motor.IsDead);
                else if (Keyboard.current != null && (Keyboard.current.escapeKey.wasPressedThisFrame || Keyboard.current[KeyBindings.Use].wasPressedThisFrame)) CloseLoot(true);
                return;
            }
#if UNITY_EDITOR || PIRATESLOP_UPPER_DESTRUCTION_V2
            if (DeveloperMenu.CannonFireActive && motor.IsLocal) { InteractionUsed = true; return; }
#endif
            if (HandleSeaLoot()) return;
            if (!motor.InputActive || motor.LocomotionLocked || (motor.IsSwimming || motor.IsClimbing)) return;
            var shipInteraction = GetComponent<PirateSlop.Ships.ShipV3PlayerInteraction>();
            if (shipInteraction != null && shipInteraction.ConsumedInput) { InteractionUsed = true; return; }
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            if (keyboard == null || mouse == null) return;
            for (int i = 0; i < SlotCount; i++)
                if (SlotAvailable(i) && keyboard[(Key)((int)Key.Digit1 + i)].wasPressedThisFrame)
                {
                    SetSelection(i); rotation = tilt = roll = 0;
                    if (Networked) network.SelectSlot(i);
                }
            if (keyboard[KeyBindings.Drop].wasPressedThisFrame && Networked && (Fishing == null || !Fishing.CarryingCatch))
            { network.DropSelected(); InteractionUsed = true; return; }
            if (hands != null && hands.HasHeldBall)
            {
                var loose = hands.HeldBall.GetComponent<NetworkLooseCannonball>();
                if (keyboard[KeyBindings.Use].wasPressedThisFrame && Networked && loose != null) loose.Store();
                else if (keyboard[KeyBindings.Use].wasPressedThisFrame && Networked && hands.HeldBall.Network != null)
                    network.StoreBall(hands.HeldBall.Network.NetworkObject);
                return;
            }
            if (HandsOccupied) return;
            var camera = motor.PlayerCamera;
            RaycastHit nearest = default;
            float distance = 5f;
            foreach (var hit in PirateSlop.PhysicsQuery.RaycastAll(camera.transform.position, camera.transform.forward, distance, ~0, QueryTriggerInteraction.Ignore))
                if (!hit.transform.IsChildOf(transform) && hit.distance < distance) { nearest = hit; distance = hit.distance; }
            if (nearest.collider != null)
            {
                aimedBall = nearest.collider.GetComponent<Cannonball>();
                aimedCannon = nearest.collider.GetComponentInParent<SimpleCannon>();
                aimedHarpoon = nearest.collider.GetComponentInParent<PirateSlop.Harpoon.HarpoonGun>();
                pickup = nearest.collider.GetComponentInParent<CannonPickup>();
                aimedRumShelf = nearest.collider.GetComponentInParent<RumShelf>();
            }
            if (HandleBarricadeInteraction(nearest)) return;
            if (keyboard[KeyBindings.Use].wasPressedThisFrame && aimedHarpoon != null && motor.ActiveHarpoon == null)
            {
                InteractionUsed = true;
                if (aimedHarpoon.IsBroken)
                {
                    ShowMessage("Гарпунная пушка сломана! Используйте молоток для починки.");
                    return;
                }
                if (aimedHarpoon.IsOccupied && aimedHarpoon.Operator != motor)
                {
                    ShowMessage("Гарпунная пушка занята.");
                    return;
                }
                if (Networked && aimedHarpoon.NetworkShip != null && aimedHarpoon.MountIndex >= 0)
                {
                    aimedHarpoon.NetworkShip.RequestHarpoonControl(aimedHarpoon.MountIndex);
                }
                else
                {
                    aimedHarpoon.TakeControl(motor);
                }
                return;
            }
            if (Networked && !BallSelected && aimedCannon != null && aimedCannon.Network != null && aimedCannon.Network.HasBoarding(aimedCannon.Index) && mouse.scroll.ReadValue().y != 0)
            {
                InteractionUsed = true;
                aimedCannon.Network.Winch(aimedCannon.Index, Mathf.Sign(mouse.scroll.ReadValue().y));
                return;
            }
            if (aimedRumShelf != null && Networked)
            {
                if (keyboard[KeyBindings.Use].wasPressedThisFrame)
                {
                    InteractionUsed = true;
                    network.DepositRum(aimedRumShelf.GetComponentInParent<NetworkShip>().NetworkObject, SelectedSlot, nearest.point);
                }
                return;
            }
            if (Networked && aimedBall != null && !aimedBall.Loaded && aimedBall.Network != null && aimedBall.Network.Crate != null && aimedBall.Network.Crate.Supply == aimedBall &&
                (keyboard[KeyBindings.Use].wasPressedThisFrame || mouse.leftButton.wasPressedThisFrame))
            {
                InteractionUsed = true;
                if (CanFitItem(InventoryItem.Cannonball)) network.StoreBall(aimedBall.Network.NetworkObject);
                else RejectPickup(InventoryItem.Cannonball);
                return;
            }
            if (keyboard[KeyBindings.Use].wasPressedThisFrame && aimedCannon != null && !keyboard.leftShiftKey.isPressed && !keyboard.rightShiftKey.isPressed)
            {
                InteractionUsed = true;
                hands.UseCannon(aimedCannon);
                return;
            }
            if (nearest.collider != null) chest = nearest.collider.GetComponentInParent<NetworkLootChest>();
            if (chest != null && Networked && (Fishing == null || (!Fishing.IsFishing && !Fishing.IsEating)))
            {
                if (keyboard[KeyBindings.Use].wasPressedThisFrame)
                {
                    InteractionUsed = true;
                    network.UseChest(chest.NetworkObject);
                }
                return;
            }
            if (pickup != null && pickup.Crate.KitAvailable && keyboard[KeyBindings.Use].wasPressedThisFrame)
            {
                InteractionUsed = true;
                int slot = EmptySlot();
                if (slot >= 0)
                {
                    if (Networked) network.TakeCannon(pickup.Crate.Network.NetworkObject);
                    else { pickup.Crate.Kit.SetActive(false); CannonSlots |= 1 << slot; }
                }
                else RejectPickup(InventoryItem.Cannon);
                return;
            }
            placementPending = Placing && aimedCannon == null;
        }

        void RotatePlacement(Mouse mouse)
        {
            float scroll = mouse.scroll.ReadValue().y;
            if (InputSystem.settings.scrollDeltaBehavior == InputSettings.ScrollDeltaBehavior.KeepPlatformSpecificInputRange)
            {
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
                scroll /= 120f;
#endif
            }
            rotation = Mathf.Repeat(rotation + scroll * 5f, 360f);
        }

        public void PresentPlacement()
        {
            if (BarricadeSelected) { PresentBarricadePlacement(); return; }
            if (!placementPending || !Placing || !motor.InputActive || motor.LocomotionLocked || motor.IsSwimming || motor.IsClimbing) return;
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            var camera = motor.PlayerCamera;
            if (keyboard == null || mouse == null || camera == null) return;
            RaycastHit nearest = default;
            float distance = 5f;
            foreach (var hit in PirateSlop.PhysicsQuery.RaycastAll(camera.transform.position, camera.transform.forward, distance, ~0, QueryTriggerInteraction.Ignore))
                if (!hit.transform.IsChildOf(transform) && hit.distance < distance) { nearest = hit; distance = hit.distance; }
            if (nearest.collider != null && nearest.collider.GetComponentInParent<SimpleCannon>() != null) return;
            if (mouse.rightButton.wasPressedThisFrame) cancelled = true;
            if (cancelled) return;
            RotatePlacement(mouse);
            float lean = ((keyboard[KeyBindings.Use].isPressed ? 1f : 0f) - (keyboard[KeyBindings.Cancel].isPressed ? 1f : 0f)) * 60f * Time.deltaTime;
            if (keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed) roll += lean;
            else tilt += lean;
            var ship = nearest.collider != null ? nearest.collider.GetComponentInParent<ShipController>() : null;
            var crate = ship != null ? ship.GetComponentInChildren<CannonballCrate>() : null;
            Quaternion orientation = ship != null ? Quaternion.FromToRotation(ship.transform.up, nearest.normal) * ship.transform.rotation * Quaternion.Euler(tilt, rotation, roll) : Quaternion.Euler(tilt, camera.transform.eulerAngles.y + rotation, roll);
            Vector3 position = nearest.collider != null ? nearest.point + nearest.normal * .03f : camera.transform.position + camera.transform.forward * 4f;
            Quaternion localRotation = ship != null ? Quaternion.Inverse(ship.transform.rotation) * orientation : orientation;
            if (crate != null)
                valid = CanPlace(crate, ship.transform.InverseTransformPoint(position), localRotation, motor);
            if (preview != null && previewIsMortar != MortarSelected) { Destroy(preview); Destroy(previewMaterial); preview = null; }
            if (preview == null) CreatePreview();
            preview.SetActive(true);
            preview.transform.SetPositionAndRotation(position, orientation);
            previewMaterial.SetColor("_BaseColor", valid ? new Color(.15f, .9f, .45f, .55f) : new Color(1f, .2f, .15f, .55f));
            if (!valid || !mouse.leftButton.wasPressedThisFrame) return;
            Vector3 localPosition = ship.transform.InverseTransformPoint(position);
            if (Networked) network.PlaceCannon(crate.Network.NetworkObject, SelectedSlot, localPosition, localRotation);
            else
            {
                crate.AddCannon(localPosition, localRotation, MortarSelected);
                stackCounts[SelectedSlot] = Mathf.Max(0, ItemCount(SelectedSlot) - 1);
                if (stackCounts[SelectedSlot] == 0) CannonSlots &= ~(1 << SelectedSlot);
            }
        }

        bool HandleSeaLoot()
        {
            if (!Networked || !network.IsOwner) return false;
            var keyboard = Keyboard.current;
            if (keyboard == null) return network.LootHandsBusy;
            var working = network.WorkingLoot;
            if (working != null)
            {
                InteractionUsed = true;
                if (working.Kind == SeaLootKind.Raft) return HandleRaftLockpick(working);
                if (sunkenWorkChest != working) { sunkenWorkChest = working; sunkenWorkStartedAt = Time.unscaledTime; }
                bool active = motor.InputActive && !keyboard[KeyBindings.Cancel].wasPressedThisFrame && !keyboard.escapeKey.wasPressedThisFrame;
                active &= !(Time.unscaledTime - sunkenWorkStartedAt > .25f && keyboard[KeyBindings.Use].wasPressedThisFrame);
                if (!active || Time.unscaledTime >= nextLootInput)
                {
                    network.LootInput(active);
                    nextLootInput = Time.unscaledTime + .2f;
                }
                return true;
            }
            lockpickChest = null;
            sunkenWorkChest = null;
            if (network.CarriedLoot != null)
            {
                InteractionUsed = true;
                if (motor.InputActive && keyboard[KeyBindings.Drop].wasPressedThisFrame) network.DropLoot();
                return true;
            }
            if (!motor.InputActive || motor.LocomotionLocked || motor.IsClimbing || HandsOccupied || (hands != null && hands.HasHeldBall)) return false;
            if (Fishing != null && (Fishing.IsFishing || Fishing.IsEating)) return false;
            var camera = motor.PlayerCamera;
            if (camera == null) return false;
            RaycastHit nearest = default;
            float distance = 5;
            foreach (var hit in PirateSlop.PhysicsQuery.RaycastAll(camera.transform.position, camera.transform.forward, distance, ~0, QueryTriggerInteraction.Collide))
                if (!hit.transform.IsChildOf(transform) && (!hit.collider.isTrigger || hit.collider.GetComponentInParent<PirateSlop.World.PlatformingLeverTarget>() != null || hit.collider.GetComponentInParent<PirateSlop.World.SeagullKeyTarget>() != null || hit.collider.GetComponentInParent<NetworkLootChest>() is { Kind: SeaLootKind.Sunken }) && hit.distance < distance) { nearest = hit; distance = hit.distance; }
            var lever = nearest.collider != null ? nearest.collider.GetComponentInParent<PirateSlop.World.PlatformingLeverTarget>() : null;
            if (lever != null && lever.Owner != null)
            {
                InteractionUsed = true;
                ContextPrompt.Offer(lever.Owner.Released ? "Замок снят — трасса рушится!" : "E — потянуть рычаг · освободить сундук", 45);
                if (keyboard[KeyBindings.Use].wasPressedThisFrame && !lever.Owner.Released) network.PullPlatformingLever(lever.Owner.NetworkObject);
                return true;
            }
            var key = nearest.collider != null ? nearest.collider.GetComponentInParent<PirateSlop.World.SeagullKeyTarget>() : null;
            if (key != null && key.Event != null && key.Event.KeyDropped)
            {
                InteractionUsed = true;
                ContextPrompt.OfferAt(key.transform, key.transform.position, Localization.T("Подобрать ключ"), KeyBindings.Label(GameAction.Use), priority: 45);
                if (keyboard[KeyBindings.Use].wasPressedThisFrame) network.PickupSeagullKey(key.Event.NetworkObject);
                return true;
            }
            chest = nearest.collider != null ? nearest.collider.GetComponentInParent<NetworkLootChest>() : null;
            if (chest == null || chest.Kind == SeaLootKind.None) return false;
            InteractionUsed = true;
            if (keyboard[KeyBindings.Carry].wasPressedThisFrame && chest.Available) network.CarryLoot(chest.NetworkObject);
            else if (keyboard[KeyBindings.Use].wasPressedThisFrame)
            {
                if (chest.Available || chest.InSeagullWreck) network.UseChest(chest.NetworkObject);
                else network.StartLootWork(chest.NetworkObject);
            }
            return true;
        }

        bool previewIsMortar;
        void CreatePreview()
        {
            previewIsMortar = MortarSelected;
            preview = Instantiate((previewIsMortar ? MortarPrefab : CannonPrefab).gameObject);
            if (previewIsMortar) preview.GetComponent<SimpleCannon>().SetAim(45f, 0f);
            preview.name = "CannonPlacementPreview";
            foreach (var collider in preview.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            foreach (var behaviour in preview.GetComponentsInChildren<MonoBehaviour>(true)) behaviour.enabled = false;
            previewMaterial = new Material(PreviewMaterial);
            foreach (var renderer in preview.GetComponentsInChildren<Renderer>(true))
            {
                var materials = new Material[renderer.sharedMaterials.Length];
                for (int i = 0; i < materials.Length; i++) materials[i] = previewMaterial;
                renderer.sharedMaterials = materials;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        public static bool CanPlace(CannonballCrate crate, Vector3 localPosition, Quaternion rotation, AdvancedPlayerController player)
        {
            float length = Quaternion.Dot(rotation, rotation);
            if (crate == null || player == null || player.IsDead || player.LocomotionLocked || !float.IsFinite(localPosition.sqrMagnitude) || !float.IsFinite(length) || length < .5f || length > 1.5f) return false;
            var ship = crate.Ship;
            Vector3 position = ship.transform.TransformPoint(localPosition);
            if (Vector3.Distance(player.transform.position, position) > 6f) return false;
            var body = ship.GetComponent<Rigidbody>();
            foreach (var collider in PirateSlop.PhysicsQuery.OverlapSphere(position, .12f, ~0, QueryTriggerInteraction.Ignore))
                if (collider.attachedRigidbody == body) return true;
            return false;
        }

        void OnDisable() { CloseLoot(false); if (preview != null) preview.SetActive(false); CancelBarricadeWork(); }
        void OnDestroy() { if (preview != null) Destroy(preview); if (previewMaterial != null) Destroy(previewMaterial); DestroyBarricadePreview(); }
        void OnGUI()
        {
            if (PirateSlop.GameVersionOverlay.InterfaceHidden) return;
            if (motor == null || motor.PlayerCamera == null || !motor.PlayerCamera.enabled || SessionController.MenuOpen) return;
            if (motor.IsDead || ShipSpyglassView.IsViewing) return;
            DrawBarricadeWork();
            if (network != null && network.IsOwner && network.WorkingLoot != null && network.WorkingLoot.Kind == SeaLootKind.Raft)
            {
                DrawRaftLockpick(network.WorkingLoot);
                return;
            }
            if (Time.unscaledTime < messageUntil && !lootWindow && Time.unscaledTime >= ammoRejectUntil) ContextPrompt.Offer(actionMessage, 90);
            if (network != null && network.WorkingLoot != null)
            {
                string workHint = network.WorkingLoot.WorkHint;
                ContextPrompt.Offer(workHint, 65);
            }
            else if (network != null && network.CarriedLoot != null)
                ContextPrompt.Offer("Несёте ящик · G — положить", 40);
            using var layout = new HudLayout.Scope(true);
            Color old = GUI.color;
            int visibleSlots = 0;
            for (int i = 0; i < SlotCount; i++) if (SlotAvailable(i)) visibleSlots++;
            float hotbarScale = Mathf.Min(1.36f * BrassHud.Scale, (HudLayout.Width - 42f) / (56f * visibleSlots + 7f * (visibleSlots - 1) + 42f));
            float slotSize = 56f * hotbarScale, slotGap = 7f * hotbarScale;
            float ammoGap = 42f * hotbarScale;
            float hotbarWidth = slotSize * visibleSlots + slotGap * (visibleSlots - 1) + ammoGap;
            float beltX = Mathf.Min((HudLayout.Width - hotbarWidth) * .5f + 15 * hotbarScale, HudLayout.Width - hotbarWidth - 18);
            int visualSlot = 0;
            for (int i = 0; i < SlotCount; i++)
            {
                int slot = i == AmmoSlot ? ExtraPocketSlot : i == ExtraPocketSlot ? AmmoSlot : i;
                if (!SlotAvailable(slot)) continue;
                GUI.color = Color.white;
                var rect = new Rect(beltX + (slotSize + slotGap) * visualSlot++ + (IsAmmoSlot(slot) ? ammoGap : 0f), HudLayout.Height - slotSize - 26f * BrassHud.Scale, slotSize, slotSize);
                bool rejected = slot == rejectedAmmoSlot && Time.unscaledTime < ammoRejectUntil;
                if (Icons != null && IsAmmoSlot(slot)) Icons.DrawAmmoPair(rect, BallItem(slot), BallCount(slot), (slot + 1).ToString(), slot == SelectedSlot, rejected);
                else if (Icons != null) Icons.DrawHotbarSlot(rect, ItemAt(slot), ItemCount(slot), (slot + 1).ToString(), slot == SelectedSlot);
                else PirateHudStyle.Panel(rect, (slot + 1) + "\n" + Localization.T(InventoryIcons.ItemName(ItemAt(slot))));
                if (!lootWindow && rejected && Event.current.type == EventType.Repaint)
                {
                    var notice = new Rect(Mathf.Clamp(rect.center.x - 118, 8, Screen.width - 244), rect.y - 34, 236, 29);
                    BrassHud.Label(notice, BallCount(slot) >= AmmoCapacity ? Localization.T("Нет места") : actionMessage,
                        BrassHud.Ivory, Mathf.RoundToInt(16 * hotbarScale));
                    BrassHud.Line(new Vector2(rect.center.x - 3, rect.y - 5), new Vector2(rect.center.x, rect.y - 2), BrassHud.Brass, 1);
                    BrassHud.Line(new Vector2(rect.center.x, rect.y - 2), new Vector2(rect.center.x + 3, rect.y - 5), BrassHud.Brass, 1);
                }
            }
            GUI.color = old;
            if (lootWindow && openChest != null)
            {
                int slots = openChest.SlotCount, columns = Mathf.Clamp(slots, 1, 6);
                int rows = Mathf.Max(1, Mathf.CeilToInt(slots / (float)columns));
                float cell = Mathf.Min(76, (HudLayout.Width - 64) / columns);
                float panelWidth = Mathf.Max(220, cell * columns + 32), panelHeight = 52 + rows * cell;
                var panel = new Rect((HudLayout.Width - panelWidth) * .5f, (HudLayout.Height - panelHeight) * .5f, panelWidth, panelHeight);
                PirateHudStyle.Fill(new Rect(0, 0, HudLayout.Width, HudLayout.Height), new Color(.015f, .023f, .027f, .26f));
                PirateHudStyle.Brush(new Rect(panel.x - 22, panel.y - 15, panel.width + 44, panel.height + 38), new Color(.008f, .014f, .016f, .85f));
                PirateHudStyle.Fill(panel, new Color(.043f, .066f, .068f, .97f));
                var accent = new Color(.83f, .69f, .44f, .50f);
                BrassHud.Line(new Vector2(panel.x + 14, panel.y), new Vector2(panel.xMax - 14, panel.y), accent, 1);
                BrassHud.Line(new Vector2(panel.x + 14, panel.yMax), new Vector2(panel.xMax - 14, panel.yMax), accent, 1);
                PirateHudStyle.Label(new Rect(panel.x + 18, panel.y + 8, panel.width - 116, 27), Localization.T("Сундук"), BrassHud.Ivory, false, TextAnchor.MiddleLeft);
                var close = new Rect(panel.xMax - 91, panel.y + 8, 76, 27);
                BrassHud.Label(close, Localization.T("Закрыть"), close.Contains(Event.current.mousePosition) ? BrassHud.Ivory : BrassHud.Brass, 14);
                if (GUI.Button(close, GUIContent.none, GUIStyle.none)) { CloseLoot(true); return; }
                string lootHint = "";
                string lootDetail = "";
                bool blocked = false;
                float hoverX = panel.center.x;
                for (int i = 0; i < slots; i++)
                {
                    var item = openChest.ItemAt(i);
                    int itemsInRow = Mathf.Min(columns, slots - i / columns * columns);
                    var rect = new Rect(panel.center.x - itemsInRow * cell * .5f + i % columns * cell,
                        panel.y + 36 + i / columns * cell, cell, cell);
                    bool fits = CanFitItem(item);
                    bool swap = CanSwapItem(item);
                    if (item != InventoryItem.None && rect.Contains(Event.current.mousePosition))
                    {
                        hoverX = rect.center.x;
                        blocked = !fits && !swap;
                        lootHint = blocked ? CannotFitHint(item) : Localization.T(InventoryIcons.ItemName(item));
                        if (fits) lootDetail = Localization.T("Клик — взять");
                        else if (swap) lootDetail = Localization.F("На палубу: {0} ×{1} · Shift+клик", Localization.T(InventoryIcons.ItemName(ItemAt(SelectedSlot))), ItemCount(SelectedSlot));
                    }
                    GUI.enabled = item != InventoryItem.None && (fits || swap);
                    bool take = Icons != null ? Icons.DrawLootSlot(rect, item, openChest.CountAt(i)) : GUI.Button(rect, Localization.T(InventoryIcons.ItemName(item)) + " ×" + openChest.CountAt(i));
                    if (take)
                    {
                        if (!fits && !Event.current.shift) RejectPickup(item);
                        else network.UseChest(openChest.NetworkObject, i, Event.current.shift);
                    }
                    else if (item != InventoryItem.None && !fits && !swap && rect.Contains(Event.current.mousePosition) && Event.current.rawType == EventType.MouseDown)
                        RejectPickup(item);
                }
                GUI.enabled = true;
                bool rejected = Time.unscaledTime < messageUntil;
                if (rejected || lootHint.Length > 0)
                {
                    float width = Mathf.Min(lootDetail.Length > 20 ? 390 : 238, HudLayout.Width - 24);
                    var detail = new Rect(Mathf.Clamp(hoverX - width * .5f, 12, HudLayout.Width - width - 12),
                        panel.yMax + 8, width, lootDetail.Length > 0 ? 50 : 31);
                    PirateHudStyle.Fill(detail, BrassHud.Shade);
                    BrassHud.Label(new Rect(detail.x + 8, detail.y + 3, detail.width - 16, 25), rejected ? actionMessage : lootHint,
                        rejected || blocked ? BrassHud.Danger : BrassHud.Ivory, 16);
                    if (lootDetail.Length > 0)
                        BrassHud.Label(new Rect(detail.x + 8, detail.y + 26, detail.width - 16, 21), lootDetail, BrassHud.Brass, 13);
                }
                return;
            }
            if (SelectionHintVisible && Time.unscaledTime >= ammoRejectUntil && ItemAt(SelectedSlot) != InventoryItem.None)
                PirateHudStyle.Label(new Rect(HudLayout.Width * .5f - 180, HudLayout.Height - slotSize - 56, 360, 26), BallSelected ? Localization.F("{0} · колесо — ближе / дальше", Localization.T(InventoryIcons.ItemName(ItemAt(SelectedSlot)))) : Localization.T(InventoryIcons.ItemName(ItemAt(SelectedSlot))), PirateHudStyle.Paper);
            foreach (var wreck in NetworkSeagullEvent.Active)
                if (network != null && wreck != null && wreck.IsSpawned && wreck.KeyHolder == network.NetworkObject)
                { PirateHudStyle.Label(new Rect(HudLayout.Width * .5f - 240, HudLayout.Height - slotSize - 84, 480, 26), "Ключ от сундука · Чайка с ключом", PirateHudStyle.Paper); break; }
            if (aimedBall != null && !aimedBall.Loaded && aimedBall.Network != null && CanFitItem(InventoryItem.Cannonball))
                ContextPrompt.OfferAt(aimedBall.transform, aimedBall.transform.position, Localization.T("Взять ядро"), "ЛКМ", priority: 41);
            string hint = aimedCannon != null && aimedCannon.Network != null && aimedCannon.Network.HasBoarding(aimedCannon.Index) ? "Колесо вверх — натянуть · вниз — ослабить канат"
                : chest != null ? chest.Hint(this)
                : pickup != null ? (EmptySlot() >= 0 ? Localization.F("{0} — взять разобранную пушку", KeyBindings.Label(GameAction.Use)) : Localization.T("Инвентарь заполнен"))
                : Placing && !cancelled ? "ЛКМ — поставить · Колёсико ↕ — поворот · Q/E — наклон\nShift+Q/E — крен · ПКМ — отменить" : "";
            if (BarricadeSelected) hint = "";
            if (hint.Length > 0) ContextPrompt.Offer(hint, 40);
            if (aimedRumShelf != null) ContextPrompt.Offer(aimedRumShelf.Hint, 40);
            if (aimedHarpoon != null)
            {
                var mount = aimedHarpoon.transform;
                if (aimedHarpoon.IsBroken) ContextPrompt.OfferAt(mount, mount.position, Localization.T("Гарпун сломан"));
                else if (!aimedHarpoon.IsOccupied) ContextPrompt.OfferAt(mount, mount.position, Localization.T("Встать за гарпун"), KeyBindings.Label(GameAction.Use));
            }
        }
    }
}

