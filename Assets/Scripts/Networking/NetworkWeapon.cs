using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;

namespace PirateSlop.Networking
{
    public sealed partial class NetworkWeapon : NetworkBehaviour
    {
        readonly SyncVar<bool> loaded = new(true);
        readonly SyncVar<bool> reloading = new(false);
        readonly SyncVar<int> cannonSlots = new(0);
        readonly SyncVar<int> sabreSlots = new(1 << 2);
        readonly SyncVar<int> selectedSlot = new(0);
        readonly SyncVar<int> pistolSlots = new(1), rodSlots = new(2);
        readonly SyncList<int> fishCounts = new();
        readonly SyncList<int> ballCounts = new();
        readonly SyncList<InventoryItem> ballItems = new();
        readonly SyncVar<int> malletSlots = new(1 << 3);
        readonly SyncList<int> plankCounts = new();
        readonly SyncList<int> rumCounts = new();
        readonly SyncList<InventoryItem> equipmentItems = new();
        readonly SyncList<int> stackCounts = new();
        internal bool HasRepairMallet => malletSlots.Value != 0;
        public NetworkFish[] DropPrefabs;
        PlayerInventory inventory;
        PirateWeapon weapon;
        void Awake() { weapon = GetComponent<PirateWeapon>(); inventory = GetComponent<PlayerInventory>(); if (GetComponent<WhalePlayerInteraction>() == null) gameObject.AddComponent<WhalePlayerInteraction>(); if (GetComponent<ClamPlayerInteraction>() == null) gameObject.AddComponent<ClamPlayerInteraction>(); if (GetComponent<RiggingPlayerInteraction>() == null) gameObject.AddComponent<RiggingPlayerInteraction>(); if (GetComponent<SternCargoPlayerInteraction>() == null) gameObject.AddComponent<SternCargoPlayerInteraction>(); }
        public override void OnStartServer()
        {
            base.OnStartServer();
            bool tutorial = SessionController.Instance != null && SessionController.Instance.TutorialActive;
            if (tutorial) pistolSlots.Value = rodSlots.Value = sabreSlots.Value = malletSlots.Value = 0;
            if (fishCounts.Count == 0) for (int i = 0; i < PlayerInventory.NormalSlotStorage; i++) fishCounts.Add(0);
            if (ballItems.Count == 0) for (int i = 0; i < PlayerInventory.SlotCount; i++) ballItems.Add(InventoryItem.Cannonball);
            if (ballCounts.Count == 0) for (int i = 0; i < PlayerInventory.SlotCount; i++) ballCounts.Add(0);
            if (plankCounts.Count == 0) for (int i = 0; i < PlayerInventory.NormalSlotStorage; i++) plankCounts.Add(0);
            if (rumCounts.Count == 0) for (int i = 0; i < PlayerInventory.NormalSlotStorage; i++) rumCounts.Add(0);
            if (equipmentItems.Count == 0) for (int i = 0; i < PlayerInventory.NormalSlotStorage; i++) equipmentItems.Add(InventoryItem.None);
            if (stackCounts.Count == 0) for (int i = 0; i < PlayerInventory.NormalSlotStorage; i++) stackCounts.Add(!tutorial && i < 4 ? 1 : 0);
            ApplyInventory();
            if (!tutorial && PirateSlop.World.MainOceanMap.IsMain(PirateSlop.World.ProceduralWorld.Instance != null ? PirateSlop.World.ProceduralWorld.Instance.Layout : null)) AddItem(InventoryItem.Fish);
        }
        void ApplyInventory()
        {
            for (int i = 0; i < PlayerInventory.NormalSlotStorage; i++) inventory.SetEquipment(i, i < equipmentItems.Count ? equipmentItems[i] : InventoryItem.None);
            inventory.SabreSlots = sabreSlots.Value;
            for (int i = 0; i < PlayerInventory.NormalSlotStorage; i++) inventory.SetRumCount(i, i < rumCounts.Count ? rumCounts[i] : 0);
            for (int i = 0; i < PlayerInventory.NormalSlotStorage; i++) inventory.SetRepairItems(malletSlots.Value, i, i < plankCounts.Count ? plankCounts[i] : 0);
            inventory.SetContents(cannonSlots.Value); inventory.PistolSlots = pistolSlots.Value; inventory.RodSlots = rodSlots.Value;
            for (int i = 0; i < PlayerInventory.NormalSlotStorage; i++) inventory.SetFishCount(i, i < fishCounts.Count ? fishCounts[i] : 0);
            for (int i = 0; i < PlayerInventory.SlotCount; i++) inventory.SetBallCount(i, i < ballCounts.Count ? ballCounts[i] : 0, i < ballItems.Count ? ballItems[i] : InventoryItem.Cannonball);
            for (int i = 0; i < PlayerInventory.NormalSlotStorage; i++) inventory.SetStackCount(i, i < stackCounts.Count ? stackCounts[i] : 0);
        }
        public bool CanAddItem(InventoryItem item)
        {
            if (!IsServerInitialized || item < InventoryItem.Fish || item > InventoryItem.MortarKit) return false;
            if (CannonAmmo.IsBall(item))
                return inventory.FindAmmoSlot(item) >= 0;
            return inventory.CanFitItem(item);
        }
        public bool AddItem(InventoryItem item)
        {
            if (!CanAddItem(item)) return false;
            {
                int slot = CannonAmmo.IsBall(item) ? inventory.FindAmmoSlot(item) : inventory.StackSlot(item);
                bool fresh = inventory.ItemAt(slot) == InventoryItem.None;
#if UNITY_EDITOR || PIRATESLOP_UPPER_DESTRUCTION_V2
                RecordUpperItem(slot, item);
#endif
                if (!CannonAmmo.IsBall(item) && item != InventoryItem.Fish && item != InventoryItem.Rum && item != InventoryItem.Plank)
                    stackCounts[slot] = fresh ? 1 : inventory.ItemCount(slot) + 1;
                if (item >= InventoryItem.Wine && !CannonAmmo.IsBall(item)) { equipmentItems[slot] = item; if (fresh) GetComponent<NetworkEquipment>()?.ResetSlot(slot, item); }
                else if (item == InventoryItem.Pistol) pistolSlots.Value |= 1 << slot;
                else if (item == InventoryItem.Rum)
                {
                    rumCounts[slot]++;
                }
                else if (item == InventoryItem.Rod) rodSlots.Value |= 1 << slot;
                else if (item == InventoryItem.Fish)
                {
                    fishCounts[slot]++;
                }
                else if (CannonAmmo.IsBall(item))
                {
                    slot = inventory.FindAmmoSlot(item);
                    ballItems[slot] = item; ballCounts[slot]++;
                }
                else if (item == InventoryItem.Plank)
                {
                    plankCounts[slot]++;
                }
                else if (item == InventoryItem.Mallet) malletSlots.Value |= 1 << slot;
                else if (item == InventoryItem.Sabre) sabreSlots.Value |= 1 << slot;
                else cannonSlots.Value |= 1 << slot;
            }
            ApplyInventory(); return true;
        }
        public bool EatSelectedFish(float healing)
        {
            if (!IsServerInitialized) return false;
            int slot = selectedSlot.Value;
            var health = GetComponent<CombatHealth>();
            if (slot >= fishCounts.Count || fishCounts[slot] <= 0 || health.IsDead) return false;
            fishCounts[slot]--; ApplyInventory(); GetComponent<NetworkPlayer>().HealFromFish(healing); return true;
        }
        public bool AddSupplyBalls(InventoryItem item, int count)
        {
            if (!IsServerInitialized || count < 1 || !CanAddItem(item) || !CannonAmmo.IsBall(item)) return false;
            int slot = inventory.FindAmmoSlot(item);
            count = Mathf.Min(count, PlayerInventory.AmmoCapacity - ballCounts[slot]);
            ballItems[slot] = item; ballCounts[slot] += count;
            ApplyInventory();
            EquipStoredAmmo(slot);
            return true;
        }
        internal void EquipStoredAmmo(int slot)
        {
            if (!IsServerInitialized || !inventory.IsAmmoSlot(slot) || inventory.BallCount(slot) == 0) return;
            selectedSlot.Value = slot;
            inventory.SetSelection(slot);
            if (Owner != null && Owner.IsActive) SelectSupplyTargetRpc(Owner, slot);
        }
        [TargetRpc]
        void SelectSupplyTargetRpc(FishNet.Connection.NetworkConnection connection, int slot) => inventory.SetSelection(slot);
        public void DropSelected() => DropSelectedServerRpc();
        public bool PrepareSwap(InventoryItem incoming, int slot, InventoryItem expected, int expectedCount)
        {
            if (!IsServerInitialized) return false;
            if (selectedSlot.Value != slot || inventory.ItemAt(slot) != expected || inventory.ItemCount(slot) != expectedCount || !inventory.CanSwapItem(incoming))
            {
                SwapRejectedTargetRpc(Owner, "Обмен отменён: выбранный предмет или количество изменились");
                return false;
            }
            if (DropSelectedAuthority(true)) return true;
            SwapRejectedTargetRpc(Owner, "Обмен не выполнен · Освободите место для выкладки всего стека");
            return false;
        }
        [TargetRpc]
        void SwapRejectedTargetRpc(FishNet.Connection.NetworkConnection connection, string message) => inventory.ShowMessage(message);
        [ServerRpc]
        void DropSelectedServerRpc()
        {
            DropSelectedAuthority();
        }
        bool DropSelectedAuthority(bool wholeSlot = false)
        {
            if (GetComponent<AdvancedPlayerController>().IsFrozen) return false;
            var grenade = GetComponent<NetworkHolyGrenadeHands>();
            if (grenade != null && grenade.Primed) return grenade.DropPrimed();
            var motor = GetComponent<AdvancedPlayerController>();
            if (LootHandsBusy || motor.IsDead || motor.IsSwimming || motor.IsClimbing || motor.LocomotionLocked || GetComponent<CannonHands>().HasHeldBall || inventory.Fishing.CarryingCatch || inventory.Fishing.IsEating) return false;
            int slot = selectedSlot.Value;
            InventoryItem item;
            if (inventory.EquipmentAt(slot) != InventoryItem.None) item = inventory.EquipmentAt(slot);
            else if (inventory.PistolAt(slot)) item = InventoryItem.Pistol;
            else if (inventory.RodAt(slot)) item = InventoryItem.Rod;
            else if (inventory.HasCannon(slot)) item = InventoryItem.Cannon;
            else if (inventory.HasMallet(slot)) item = InventoryItem.Mallet;
            else if (inventory.HasSabre(slot)) item = InventoryItem.Sabre;
            else if (inventory.PlankCount(slot) > 0) item = InventoryItem.Plank;
            else if (inventory.RumCount(slot) > 0) item = InventoryItem.Rum;
            else if (inventory.BallCount(slot) > 0) item = inventory.BallItem(slot);
            else if (slot < fishCounts.Count && fishCounts[slot] > 0) item = InventoryItem.Fish;
            else return false;
            int prefabIndex = CannonAmmo.IsBall(item) ? (int)InventoryItem.Cannonball : (int)item;
            if (DropPrefabs == null || prefabIndex >= DropPrefabs.Length || DropPrefabs[prefabIndex] == null) return false;
            var prefab = DropPrefabs[prefabIndex];
            int amount = wholeSlot ? inventory.ItemCount(slot) : 1;
            var reserved = new System.Collections.Generic.List<Bounds>();
            var placements = new System.Collections.Generic.List<(Vector3 point, Quaternion rotation, NetworkShip support)>();
            for (int i = 0; i < amount; i++)
            {
                if (!LootPlacement.Find(transform, prefab, item, out var point, out var orientation, out var support, reserved)) return false;
                placements.Add((point, orientation, support));
            }
            var spawned = new System.Collections.Generic.List<NetworkFish>();
            try
            {
                foreach (var placement in placements)
                {
                    var dropped = Instantiate(prefab, placement.point, placement.rotation);
                    spawned.Add(dropped);
#if UNITY_EDITOR || PIRATESLOP_UPPER_DESTRUCTION_V2
                    dropped.UpperDisabledUntil = UpperDeadline(slot, spawned.Count - 1);
#endif
                    if (CannonAmmo.IsBall(item)) dropped.SetAmmoItem(item);
                    if (item == InventoryItem.Lantern) dropped.GetComponent<NetworkLantern>()?.SetLit(GetComponent<NetworkEquipment>().LanternLit(slot));
                    UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(dropped.gameObject, gameObject.scene);
                    dropped.Place(placement.support != null ? placement.support.NetworkObject : null, placement.point, placement.rotation);
                    ServerManager.Spawn(dropped.NetworkObject);
                    if (CannonAmmo.IsBall(item) && placement.support != null) dropped.GetComponent<Cannonball>()?.RollOnPlatform(placement.support.GetComponent<Rigidbody>());
                }
            }
            catch (System.Exception exception)
            {
                foreach (var dropped in spawned)
                    if (dropped != null) { if (dropped.IsSpawned) ServerManager.Despawn(dropped.NetworkObject); else Destroy(dropped.gameObject); }
                Debug.LogException(exception, this);
                return false;
            }
            if (CannonAmmo.IsBall(item)) ballCounts[slot] -= amount;
            else if (item == InventoryItem.Plank) plankCounts[slot] -= amount;
            else if (item == InventoryItem.Rum) rumCounts[slot] -= amount;
            else if (item == InventoryItem.Fish) fishCounts[slot] -= amount;
            else RemoveStackedItem(slot, amount);
            ApplyInventory(); DropSoundObserversRpc(placements[0].point); return true;
        }
        [ObserversRpc(RunLocally = true)] void DropSoundObserversRpc(Vector3 point) => GameAudio.Play(SoundCue.Place, point);
        public void SelectSlot(int slot) => SelectSlotServerRpc(slot);
        public bool ConsumeEquipment(int slot, InventoryItem item)
        {
            if (!IsServerInitialized || slot < 0 || slot >= equipmentItems.Count || equipmentItems[slot] != item) return false;
            RemoveStackedItem(slot, 1); ApplyInventory(); return true;
        }
        public bool ConsumePlank(int slot)
        {
            if (!IsServerInitialized || slot != selectedSlot.Value || slot < 0 || slot >= plankCounts.Count || plankCounts[slot] <= 0) return false;
            plankCounts[slot]--; ApplyInventory(); return true;
        }
        void RemoveStackedItem(int slot, int amount)
        {
#if UNITY_EDITOR || PIRATESLOP_UPPER_DESTRUCTION_V2
            ConsumeUpperItem(slot, amount);
#endif
            stackCounts[slot] = Mathf.Max(0, inventory.ItemCount(slot) - amount);
            if (stackCounts[slot] > 0) return;
            equipmentItems[slot] = InventoryItem.None;
            int mask = ~(1 << slot);
            pistolSlots.Value &= mask;
            rodSlots.Value &= mask;
            cannonSlots.Value &= mask;
            malletSlots.Value &= mask;
            sabreSlots.Value &= mask;
        }
        [ServerRpc]
        void SelectSlotServerRpc(int slot)
        {
            if (inventory == null || CarryingBalanceStone || GetComponent<AdvancedPlayerController>().IsFrozen || !inventory.SlotAvailable(slot)) return;
            selectedSlot.Value = slot; inventory.SetSelection(slot);
        }
        public void UseChest(NetworkObject target, int slot = -1, bool swap = false) => UseChestServerRpc(target, slot, swap, inventory.SelectedSlot, inventory.ItemAt(inventory.SelectedSlot), inventory.ItemCount(inventory.SelectedSlot));
        [ServerRpc]
        void UseChestServerRpc(NetworkObject target, int slot, bool swap, int selected, InventoryItem expected, int expectedCount)
            => TryUseChest(target, slot, swap, selected, expected, expectedCount);
        public bool TryUseChest(NetworkObject target, int slot = -1, bool swap = false, int selected = -1, InventoryItem expected = InventoryItem.None, int expectedCount = 0)
        {
            var motor = GetComponent<AdvancedPlayerController>();
            var fishing = inventory.Fishing;
            if (!IsServerInitialized || target == null || LootHandsBusy || motor.IsDead || motor.IsClimbing || motor.LocomotionLocked || GetComponent<CannonHands>().HasHeldBall) return false;
            if (fishing != null && (fishing.CarryingCatch || fishing.IsFishing || fishing.IsEating)) return false;
            var chest = target.GetComponent<NetworkLootChest>();
            if (chest == null || !chest.IsSpawned || !chest.Available && !(slot < 0 && chest.InSeagullWreck)) return false;
            if(chest.OnWhale)
            {
                if(!chest.CanReachWhaleChest(this)) return false;
            }
            else
            {
                if(Vector3.Distance(transform.position,target.transform.position)>5f) return false;
                Vector3 origin = transform.position + Vector3.up * 1.5f;
                Vector3 delta = target.transform.position + Vector3.up * .4f - origin;
                foreach (var hit in PirateSlop.PhysicsQuery.RaycastAll(origin, delta.normalized, Mathf.Max(0f, delta.magnitude - .03f), ~0, QueryTriggerInteraction.Ignore))
                    if (!hit.transform.IsChildOf(transform) && !hit.transform.IsChildOf(target.transform)) return false;
            }
            if (slot < 0)
            {
                if (!chest.TryUnlockSeagullKey(this, out bool justUnlocked)) return false;
                if (justUnlocked) return true;
                if (!chest.Available) return false;
                chest.Open(this);
                if (chest.IsSpawned && Owner != null && Owner.IsActive) OpenChestTargetRpc(Owner, target);
                return true;
            }
            var before = chest.ItemAt(slot);
            int beforeCount = chest.CountAt(slot);
            chest.Take(this, slot, swap, selected, expected, expectedCount);
            return before != InventoryItem.None && (chest == null || !chest.IsSpawned || chest.CountAt(slot) < beforeCount);
        }
        [TargetRpc]
        void OpenChestTargetRpc(FishNet.Connection.NetworkConnection connection, NetworkObject target)
        {
            if (target != null) inventory.OpenLoot(target.GetComponent<NetworkLootChest>());
        }
        public void StoreBall(NetworkObject ship) => StoreBallServerRpc(ship);
        [ServerRpc]
        void StoreBallServerRpc(NetworkObject ship) => TryStoreBall(ship);
        public bool TryStoreBall(NetworkObject ship)
        {
            if (!IsServerInitialized || ship == null || !CanHandleBall()) return false;
            var cannon = ship.GetComponent<NetworkCannon>();
            return cannon != null && cannon.StoreBall(this);
        }
        public void LoadBall(SimpleCannon cannon, Vector3 point)
        {
            var ship = cannon.Network;
            LoadBallServerRpc(ship.NetworkObject, cannon.Index, inventory.SelectedSlot, inventory.BallItem(inventory.SelectedSlot), ship.transform.InverseTransformPoint(point));
        }
        [ServerRpc]
        void LoadBallServerRpc(NetworkObject ship, int index, int slot, InventoryItem ammo, Vector3 localPoint)
        {
            bool accepted = ship != null && float.IsFinite(localPoint.sqrMagnitude) && selectedSlot.Value == slot &&
                inventory.IsAmmoSlot(slot) && inventory.BallItem(slot) == ammo && TryLoadBall(ship, index, ship.transform.TransformPoint(localPoint));
            if (Owner != null && Owner.IsActive) LoadResultTargetRpc(Owner, ship, index, accepted);
        }
        [TargetRpc]
        void LoadResultTargetRpc(FishNet.Connection.NetworkConnection connection, NetworkObject ship, int index, bool accepted)
        {
            GetComponent<CannonHands>().FinishMuzzleRequest(ship, index, accepted);
        }
        public bool TryLoadBall(NetworkObject ship, int index, Vector3? contact = null)
        {
            int slot = selectedSlot.Value;
            if (!IsServerInitialized || ship == null || !CanHandleBall() || GetComponent<CannonHands>().HasHeldBall || inventory.BallCount(slot) <= 0) return false;
            var cannon = ship.GetComponent<NetworkCannon>();
            if (cannon == null || !cannon.LoadInventoryBall(this, index, ballItems[slot], contact)) return false;
            ballCounts[slot]--;
            ApplyInventory();
            return true;
        }
        bool CanHandleBall()
        {
            var motor = GetComponent<AdvancedPlayerController>();
            var fishing = inventory.Fishing;
            return !LootHandsBusy && !motor.IsDead && !motor.IsSwimming && !motor.IsClimbing && !motor.LocomotionLocked &&
                (fishing == null || (!fishing.CarryingCatch && !fishing.IsFishing && !fishing.IsEating));
        }
        public bool CanReach(Vector3 point, Transform target)
        {
            if (GetComponent<AdvancedPlayerController>().IsFrozen) return false;
            if (Vector3.Distance(transform.position, point) > 5f) return false;
            Vector3 origin = transform.position + Vector3.up * 1.5f, delta = point - origin;
            foreach (var hit in PirateSlop.PhysicsQuery.RaycastAll(origin, delta.normalized, delta.magnitude, ~0, QueryTriggerInteraction.Ignore))
                if (!hit.transform.IsChildOf(transform) && !hit.transform.IsChildOf(target) &&
                    hit.collider.GetComponentInParent<AdvancedPlayerController>() == null && hit.collider.GetComponentInParent<Cannonball>() == null) return false;
            return true;
        }
        public bool CanReachCannon(SimpleCannon cannon)
        {
            if (cannon == null || !cannon.gameObject.activeInHierarchy) return false;
            Vector3 origin = transform.position + Vector3.up * 1.5f;
            foreach (var collider in cannon.GetComponentsInChildren<Collider>())
                if (collider.enabled && !collider.isTrigger && CanReach(collider.ClosestPoint(origin), cannon.transform)) return true;
            return CanReach(cannon.Muzzle.position, cannon.transform);
        }
        public void TakeCannon(NetworkObject ship) => TakeCannonServerRpc(ship);
        [ServerRpc]
        void TakeCannonServerRpc(NetworkObject ship)
            => TryTakeCannon(ship);

        public bool TryTakeCannon(NetworkObject ship)
        {
            if (!IsServerInitialized || inventory == null || ship == null) return false;
            var cannon = ship.GetComponent<NetworkCannon>();
            if (!CanHandleBall() || GetComponent<CannonHands>().HasHeldBall || !CanAddItem(InventoryItem.Cannon) || cannon == null || cannon.Crate == null ||
                cannon.Crate.Kit == null || Vector3.Distance(transform.position, cannon.Crate.Kit.transform.position) > 6f) return false;
            if (!cannon.TakeKit()) return false;
            return AddItem(InventoryItem.Cannon);
        }
        public void PlaceCannon(NetworkObject ship, int slot, Vector3 localPosition, Quaternion rotation) => PlaceCannonServerRpc(ship, slot, localPosition, rotation);
        [ServerRpc]
        void PlaceCannonServerRpc(NetworkObject ship, int slot, Vector3 localPosition, Quaternion rotation)
            => TryPlaceCannon(ship, slot, localPosition, rotation);

        public bool TryPlaceCannon(NetworkObject ship, int slot, Vector3 localPosition, Quaternion rotation)
        {
            if (!IsServerInitialized || inventory == null || ship == null || selectedSlot.Value != slot || (!inventory.HasCannon(slot) && inventory.ItemAt(slot) != InventoryItem.MortarKit) ||
                !CanHandleBall() || GetComponent<CannonHands>().HasHeldBall) return false;
            var cannon = ship.GetComponent<NetworkCannon>();
            if (cannon == null || !PlayerInventory.CanPlace(cannon.Crate, localPosition, rotation, GetComponent<AdvancedPlayerController>())) return false;
            bool mortar = inventory.ItemAt(slot) == InventoryItem.MortarKit;
            if (mortar && cannon.Crate.MortarPrefab == null) return false;
#if UNITY_EDITOR || PIRATESLOP_UPPER_DESTRUCTION_V2
            double upperDeadline = UpperDeadline(slot);
            int upperIndex = cannon.Crate.Cannons.Count;
#endif
            cannon.Place(localPosition, rotation, mortar);
#if UNITY_EDITOR || PIRATESLOP_UPPER_DESTRUCTION_V2
            cannon.GetComponent<PirateSlop.Experimental.UpperDestructionV2>()?.RestoreWeaponDeadline(upperIndex, upperDeadline);
#endif
            RemoveStackedItem(slot, 1);
            ApplyInventory();
            return true;
        }
        public bool SelectServerSlot(int slot)
        {
            if (!IsServerInitialized || inventory == null || GetComponent<AdvancedPlayerController>().IsFrozen || !inventory.SlotAvailable(slot)) return false;
            selectedSlot.Value = slot; inventory.SetSelection(slot); return true;
        }
        public void Request(byte action, Vector3 direction, Vector3 eyeOffset,bool aimed=false,int seed=0) => ActionServerRpc(action,direction,eyeOffset,aimed,seed,LagCompensation.ClientViewTick(TimeManager,IsServerInitialized));
        [ServerRpc] void ActionServerRpc(byte action, Vector3 direction, Vector3 eyeOffset,bool aimed,int seed,uint viewTick)
            => TryAct(action, direction, eyeOffset, aimed, seed, LagCompensation.Delay(TimeManager, viewTick));
        public bool TryAct(byte action, Vector3 direction, Vector3 eyeOffset, bool aimed = false, int seed = -1, float lagDelay = 0f)
        {
            if (!IsServerInitialized) return false;
#if UNITY_EDITOR || PIRATESLOP_UPPER_DESTRUCTION_V2
            if (action == 3) return TryDeveloperCannonFire(direction, eyeOffset);
#endif
            if (GetComponent<AdvancedPlayerController>().IsDowned)
            {
                if (action == 0 && Owner != null && Owner.IsActive) RejectShotTargetRpc(Owner);
                return false;
            }
            weapon.TickAuthority();
            bool accepted = weapon.Act(action, direction, eyeOffset,aimed,seed,lagDelay);
            if (action == 0 && !accepted && Owner != null && Owner.IsActive) RejectShotTargetRpc(Owner);
            loaded.Value = weapon.Loaded; reloading.Value = weapon.Reloading;
            return accepted;
        }
        [TargetRpc]
        void RejectShotTargetRpc(FishNet.Connection.NetworkConnection connection) => weapon.RejectPredictedShot();
        void Update()
        {
            UpdateShipComparison();
            UpdateGrapple();
            if (inventory != null && IsClientInitialized && !IsServerInitialized)
            {
                ApplyInventory();
                if (!IsOwner && inventory.SelectedSlot != selectedSlot.Value) inventory.SetSelection(selectedSlot.Value);
            }
            if (IsServerInitialized) { weapon.TickAuthority(); loaded.Value = weapon.Loaded; reloading.Value = weapon.Reloading; }
            else if (IsClientInitialized) weapon.SetState(loaded.Value,reloading.Value);
        }
        public void PublishSabreFlesh(Vector3 point) { if (IsServerInitialized) SabreFleshObserversRpc(point); }
        [ObserversRpc(RunLocally = true)] void SabreFleshObserversRpc(Vector3 point) => GameAudio.Play(SoundCue.SabreFlesh, point);
        public void PublishAttack(byte action,Vector3 end) => AttackObserversRpc(action,end);
        public void PublishShot(FirearmShot shot) => ShotObserversRpc(shot);
        public void PublishWaterImpact(FirearmShot shot) => WaterImpactObserversRpc(shot);
        [ObserversRpc] void WaterImpactObserversRpc(FirearmShot shot)
        { if (!IsServerInitialized) PistolBullet.ResolveWaterImpact(shot); }
        [ObserversRpc] void ShotObserversRpc(FirearmShot shot)
        { if(!IsServerInitialized)weapon.ShowShot(shot); }
        [ObserversRpc] void AttackObserversRpc(byte action,Vector3 end) => weapon.ShowAttack(action,end);
    }
}
