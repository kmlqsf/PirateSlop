using FishNet.Object;
using FishNet.Object.Synchronizing;
using FishNet.Connection;
using System.Collections.Generic;
using UnityEngine;

namespace PirateSlop.Networking
{
    public struct CannonPlacement
    {
        public Vector3 Position, LoadOrigin;
        public bool HasLoadOrigin, Occupied;
        public Quaternion Rotation;
        public float Elevation;
        public float Traverse;
        public bool Removed;
        public bool Mortar;
        public bool Loaded;
        public bool FireQueued;
        public InventoryItem Ammo;
        public float Fuse;
        public float Cooldown;
    }

    public sealed partial class NetworkCannon : NetworkBehaviour
    {
        readonly SyncVar<bool> kitTaken = new(false);
        readonly SyncList<CannonPlacement> placements = new(new SyncTypeSettings(.05f));
        readonly List<RemoteCarriagePose> remoteCarriages = new();
        public CannonballCrate Crate { get; private set; }
        Cannonball ball;
        Rigidbody shipBody;
        int holder = -1;
        float nextSync;
        bool upgradeMortarIssued;
        Vector3 remoteBallPosition;
        Quaternion remoteBallRotation;
        bool remoteBallReady;

        sealed class RemoteCarriagePose
        {
            CannonPlacement from, target;
            float receivedAt, duration = .05f;
            bool ready;
            public CannonPlacement Update(CannonPlacement value)
            {
                float time = Time.unscaledTime;
                if (!ready) { from = target = value; receivedAt = time; ready = true; return value; }
                if ((value.Position - target.Position).sqrMagnitude > .00000001f || Mathf.Abs(Quaternion.Dot(value.Rotation, target.Rotation)) < .999999f ||
                    !Mathf.Approximately(value.Elevation, target.Elevation) || !Mathf.Approximately(value.Traverse, target.Traverse))
                {
                    from = Sample(time);
                    duration = Mathf.Clamp(time - receivedAt, .033f, .12f);
                    target = value;
                    receivedAt = time;
                }
                return Sample(time);
            }
            CannonPlacement Sample(float time)
            {
                float blend = Mathf.Clamp01((time - receivedAt) / duration);
                var result = target;
                result.Position = Vector3.Lerp(from.Position, target.Position, blend);
                result.Rotation = Quaternion.Slerp(from.Rotation, target.Rotation, blend);
                result.Elevation = Mathf.Lerp(from.Elevation, target.Elevation, blend);
                result.Traverse = target.Mortar ? Mathf.LerpAngle(from.Traverse, target.Traverse, blend) : Mathf.Lerp(from.Traverse, target.Traverse, blend);
                return result;
            }
        }

        void Awake()
        {
            Crate = GetComponentInChildren<CannonballCrate>(true);
            shipBody = GetComponent<Rigidbody>();
            if (Crate != null) { ball = Crate.Supply; ball.Network = this; }
        }
        public override void OnStartServer() { base.OnStartServer(); if (Crate != null) Crate.ResetSupply(); }
        public bool AddUpgradeMortar()
        {
            if (!IsServerInitialized || !IsSpawned || Crate == null || Crate.MortarKitPrefab == null) return false;
            if (upgradeMortarIssued) return true;
            foreach (var offset in new[] { new Vector3(1.6f, 0, 0), new Vector3(-1.6f, 0, 0), new Vector3(0, 0, 2), new Vector3(0, 0, -2) })
            {
                RaycastHit deckHit = default;
                float nearest = 40f;
                foreach (var hit in PirateSlop.PhysicsQuery.RaycastAll(transform.TransformPoint(offset + Vector3.up * 25f), -transform.up, nearest, ~0, QueryTriggerInteraction.Ignore))
                    if (hit.collider.attachedRigidbody == shipBody && hit.normal.y > .7f && hit.collider.GetComponentInParent<SimpleCannon>() == null && hit.distance < nearest)
                    { deckHit = hit; nearest = hit.distance; }
                if (deckHit.collider == null) continue;
                var kit = Instantiate(Crate.MortarKitPrefab, deckHit.point + deckHit.normal * .03f, transform.rotation);
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(kit.gameObject, gameObject.scene);
                kit.Place(NetworkObject, kit.transform.position, transform.rotation);
                ServerManager.Spawn(kit.NetworkObject);
                upgradeMortarIssued = true;
                return true;
            }
            return false;
        }
        public override void OnStopServer() { if (Crate != null) Crate.ClearSpecialSupply(); base.OnStopServer(); }
        public override void OnStartClient() { base.OnStartClient(); ApplyState(); }
        public override void OnStopClient() { remoteCarriages.Clear(); remoteBallReady = false; base.OnStopClient(); }
        public bool TakeKit()
        {
            if (!IsServerInitialized || Crate == null || kitTaken.Value || !Crate.KitAvailable) return false;
            kitTaken.Value = true; Crate.Kit.SetActive(false); return true;
        }
        public void Place(Vector3 position, Quaternion rotation, bool mortar = false)
        {
            if (!IsServerInitialized) return;
            placements.Add(new CannonPlacement { Position = position, Rotation = rotation.normalized, Elevation = mortar ? 45f : 3f, Fuse = -1f, Mortar = mortar });
            ApplyState();
        }
        public bool RemoveCannon(NetworkWeapon player, int index)
        {
            var cannon = Cannon(index);
            var item = cannon != null && cannon.IsMortar ? InventoryItem.MortarKit : InventoryItem.Cannon;
            if (!IsServerInitialized || cannon == null || cannon.Operator != null || HasBoarding(index) || cannon.IsIgnited || cannon.IsLoading || !player.CanAddItem(item)) return false;
            if (cannon.IsLoaded)
            {
                if (Crate.SpecialSupplyPrefab == null) return false;
                var dropped = Instantiate(Crate.SpecialSupplyPrefab, cannon.Muzzle.position + cannon.Muzzle.forward * .6f, Quaternion.identity);
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(dropped.gameObject, gameObject.scene);
                dropped.SetAmmoItem(cannon.LoadedAmmo);
                dropped.Place(NetworkObject, dropped.transform.position, dropped.transform.rotation);
                ServerManager.Spawn(dropped.NetworkObject);
                cannon.ResetSupply();
            }
#if UNITY_EDITOR || PIRATESLOP_UPPER_DESTRUCTION_V2
            var upper = GetComponent<PirateSlop.Experimental.UpperDestructionV2>();
            if (!player.AddUpperItem(item, upper != null ? upper.Weapon(index).DisabledUntil : 0d)) return false;
#else
            if (!player.AddItem(item)) return false;
#endif
            var placement = placements[index]; placement.Removed = true; placements[index] = placement;
            cannon.gameObject.SetActive(false);
            return true;
        }
        public bool StoreBall(NetworkWeapon player)
        {
            if (!IsServerInitialized || player == null || ball == null || ball.Loaded ||
                (holder != -1 && (player.Owner == null || !player.Owner.IsActive || holder != player.Owner.ClientId)) ||
                !player.CanReach(ball.transform.position, ball.transform)) return false;
            if (!player.AddSupplyBalls(InventoryItem.Cannonball, PlayerInventory.AmmoCapacity)) return false;
            holder = -1; Crate.ResetSupply(); ResetStoredBallObserversRpc();
            return true;
        }
        [ObserversRpc]
        void ResetStoredBallObserversRpc()
        {
            if (!IsServerInitialized && Crate != null) Crate.ResetSupply();
        }
        public bool LoadInventoryBall(NetworkWeapon player, int index, InventoryItem ammo = InventoryItem.Cannonball, Vector3? contact = null)
        {
            var cannon = Cannon(index);
            if (!IsServerInitialized || cannon == null || HasBoarding(index) || cannon.IsLoaded || !CannonAmmo.IsBall(ammo) || !player.CanReachCannon(cannon)) return false;
            Vector3 origin = contact ?? player.transform.TransformPoint(new Vector3(.22f, 1.2f, .55f));
            if (contact.HasValue && (!cannon.AtMuzzle(origin) || !player.CanReach(origin, cannon.transform) || !cannon.CanLoadFrom(origin))) return false;
            if (!cannon.LoadAmmo(ammo)) return false;
            cannon.SetLoadOrigin(origin);
            var placement = placements[index]; placement.Loaded = true; placement.Ammo = ammo; placement.Fuse = -1f;
            placement.LoadOrigin = transform.InverseTransformPoint(origin); placement.HasLoadOrigin = true; placements[index] = placement;
            return true;
        }
        public void MoveCarriage(int index,Vector3 position,Quaternion rotation)
        {
            if(!IsServerInitialized || index<0 || index>=placements.Count)return;
            var placement=placements[index];placement.Position=position;placement.Rotation=rotation;placements[index]=placement;
        }
        void ApplyState()
        {
            if (Crate == null) return;
            Crate.Kit.SetActive(!Crate.DispenserManaged && !kitTaken.Value);
            while (Crate.Cannons.Count < placements.Count)
            {
                var placement = placements[Crate.Cannons.Count];
                Crate.AddCannon(placement.Position, placement.Rotation, placement.Mortar);
            }
            for (int i = 0; i < placements.Count; i++)
            {
                var cannon=Crate.Cannons[i];
                cannon.gameObject.SetActive(!placements[i].Removed);
                if (placements[i].Removed) continue;
                var pose = placements[i];
                if (!IsServerInitialized)
                {
                    while (remoteCarriages.Count <= i) remoteCarriages.Add(new RemoteCarriagePose());
                    pose = remoteCarriages[i].Update(pose);
                }
                cannon.RemoteOccupied = placements[i].Occupied;
                if (cannon.Operator == null || IsServerInitialized)
                    cannon.SetAim(pose.Elevation, pose.Traverse);
                if (!IsServerInitialized)
                {
                    if (placements[i].Loaded && !cannon.IsLoaded)
                    {
                        cannon.LoadAmmo(placements[i].Ammo);
                        if (placements[i].HasLoadOrigin) cannon.SetLoadOrigin(transform.TransformPoint(placements[i].LoadOrigin));
                    }
                    else if (!placements[i].Loaded && cannon.IsLoaded) cannon.ResetSupply();
                    cannon.ShowFuse(placements[i].Fuse);
                    cannon.ShowFireQueued(placements[i].FireQueued);
                    cannon.ShowCooldown(placements[i].Cooldown);
                }
                if(!IsServerInitialized)
                {
                    cannon.transform.SetLocalPositionAndRotation(pose.Position, pose.Rotation);
                }
            }
        }
        void Update()
        {
            UpdateBoarding();
            if (IsServerInitialized)
            {
                for (int i = 0; i < placements.Count; i++)
                {
                    var cannon = Cannon(i);
                    if (cannon == null) continue;
                    var placement = placements[i];
                    float cooldown = Mathf.Ceil(cannon.CooldownRemaining * 10f) * .1f;
                    if (!cannon.IsIgnited && placement.FireQueued == cannon.IsFireQueued && placement.Occupied == (cannon.Operator != null) && placement.Cooldown == cooldown) continue;
                    placement.Cooldown = cooldown;
                    placement.Occupied = cannon.Operator != null;
                    placement.FireQueued = cannon.IsFireQueued;
                    placement.Fuse = cannon.IsIgnited ? cannon.FuseProgress : -1f;
                    placements[i] = placement;
                }
            }
            if (IsClientInitialized || IsServerInitialized) ApplyState();
            if (!IsServerInitialized && remoteBallReady && ball != null && !ball.Loaded && !ball.Held)
            {
                float blend = 1f - Mathf.Exp(-18f * Time.deltaTime);
                ball.transform.SetLocalPositionAndRotation(Vector3.Lerp(ball.transform.localPosition, remoteBallPosition, blend),
                    Quaternion.Slerp(ball.transform.localRotation, remoteBallRotation, blend));
            }
        }
        public void NotifyIgnited(int index) { var placement = placements[index]; placement.Fuse = 0f; placements[index] = placement; }
        SimpleCannon Cannon(int index) => Crate != null && index >= 0 && index < Crate.Cannons.Count && index < placements.Count && !placements[index].Removed ? Crate.Cannons[index] : null;
        bool CanUse(NetworkConnection sender, Vector3 point)
        {
            var player = sender != null ? SessionController.Instance.GetPlayer(sender.ClientId) : null;
            return player != null && !player.Motor.IsDead && !player.Motor.LocomotionLocked && float.IsFinite(point.sqrMagnitude) && Vector3.Distance(player.transform.position, point) <= 6f;
        }
        public void NotifyFired(int index, Vector3 position, Vector3 velocity, InventoryItem ammo, int boardingShot = 0)
        {
            if (ammo != InventoryItem.BoardingHook) boardingFlights.Remove(index);
            var placement = placements[index]; placement.Loaded = false; placement.FireQueued = false; placement.Fuse = -1f; placement.Cooldown = Cannon(index).CooldownRemaining; placements[index] = placement;
            ShotObserversRpc(index, position, velocity, ammo, boardingShot);
        }
        [ObserversRpc]
        void ShotObserversRpc(int index, Vector3 position, Vector3 velocity, InventoryItem ammo, int boardingShot)
        {
            if (IsServerInitialized) return;
            ApplyState();
            var cannon = Cannon(index);
            if (cannon != null) { cannon.SpawnShot(position, velocity, false, ammo, boardingShot); cannon.ResetSupply(); }
        }
        public void RequestBall(bool holding, Vector3 position) => BallServerRpc(holding, transform.InverseTransformPoint(position));
        [ServerRpc(RequireOwnership = false)]
        void BallServerRpc(bool holding, Vector3 position, NetworkConnection sender = null)
        {
            if (ball == null || sender == null) return;
            Vector3 world = transform.TransformPoint(position);
            if (ball.Loaded || (holder != -1 && holder != sender.ClientId) || (holding && (!CanUse(sender, world) || (holder == -1 && Vector3.Distance(world, ball.transform.position) > 1f)))) { RejectHoldTargetRpc(sender); return; }
            if (!holding && holder != sender.ClientId) return;
            if (!holding && !CanUse(sender, world)) world = ball.transform.position;
            holder = holding ? sender.ClientId : -1;
            ball.Held = holding; ball.AttachToPlatform(null); ball.transform.SetParent(null, true);
            ball.Body.isKinematic = true; ball.Body.position = world;
            ball.GetComponent<Collider>().enabled = !holding;
            if (!holding) { ball.Release(); }
        }
        [TargetRpc]
        void RejectHoldTargetRpc(NetworkConnection connection)
        { if (ball != null) { ball.Held = false; ball.GetComponent<Collider>().enabled = !ball.Loaded; } }
        public void RequestFire(int index) => FireServerRpc(index);
        public void PublishBotAim(SimpleCannon cannon)
        {
            if (!IsServerInitialized || cannon == null || Cannon(cannon.Index) != cannon) return;
            var placement = placements[cannon.Index];
            placement.Elevation = cannon.Elevation; placement.Traverse = cannon.Traverse;
            placements[cannon.Index] = placement;
        }
        public void RequestControl(int index, bool active) => ControlServerRpc(index, active);
        public void RequestAim(int index, float elevation, float traverse) => AimServerRpc(index, elevation, traverse);
        public void NotifyControlEnded(AdvancedPlayerController motor)
        {
            var player = motor.GetComponent<NetworkPlayer>();
            if (player != null && player.Owner != null && player.Owner.IsActive) ControlTargetRpc(player.Owner, player.NetworkObject, -1);
        }
        [ServerRpc(RequireOwnership = false)]
        void ControlServerRpc(int index, bool active, NetworkConnection sender = null)
        {
            var player = sender != null ? SessionController.Instance.GetPlayer(sender.ClientId) : null;
            var cannon = Cannon(index);
            if (player == null) return;
            if (!active)
            {
                if (cannon != null && cannon.Operator == player.Motor) cannon.ReleaseControl();
                return;
            }
            if (cannon == null || !CanUse(sender, cannon.transform.position) || !cannon.TakeControl(player.Motor)) return;
            ControlTargetRpc(sender, player.NetworkObject, index);
        }
        [TargetRpc]
        void ControlTargetRpc(NetworkConnection connection, NetworkObject player, int index)
        {
            if (player != null) player.GetComponent<CannonHands>().SetCannonView(Cannon(index));
        }
        [ServerRpc(RequireOwnership = false)]
        void AimServerRpc(int index, float elevation, float traverse, NetworkConnection sender = null)
        {
            var cannon = Cannon(index);
            var player = sender != null ? SessionController.Instance.GetPlayer(sender.ClientId) : null;
            if (cannon == null || player == null || !cannon.Aim(player.Motor, elevation, traverse)) return;
            var placement = placements[index];
            placement.Elevation = cannon.Elevation; placement.Traverse = cannon.Traverse;
            placements[index] = placement;
        }
        public void DragBreech(int index, float degrees, bool holding) => DragBreechServerRpc(index, degrees, holding);
        [ServerRpc(RequireOwnership = false)]
        void DragBreechServerRpc(int index, float degrees, bool holding, NetworkConnection sender = null)
        {
            var cannon = Cannon(index);
            var player = sender != null ? SessionController.Instance.GetPlayer(sender.ClientId) : null;
            if (cannon == null || player == null || !cannon.DragBreech(player.Motor, degrees, holding)) return;
            var placement = placements[index]; placement.Elevation = cannon.Elevation; placements[index] = placement;
        }
        [ServerRpc(RequireOwnership = false)]
        void FireServerRpc(int index, NetworkConnection sender = null)
        {
            var player = sender != null ? SessionController.Instance.GetPlayer(sender.ClientId) : null;
            TryFire(player, index);
        }
        public bool TryFire(NetworkPlayer player, int index)
        {
            var cannon = Cannon(index);
            if (!IsServerInitialized || cannon == null || player == null || player.Motor.IsDead || player.Motor.IsFrozen || player.Motor.IsSwimming ||
                player.Motor.IsClimbing || cannon.Operator != player.Motor || !cannon.InBreechRange(player.Motor)) return false;
            cannon.Fire(player.gameObject);
            return cannon.IsIgnited || cannon.IsFireQueued;
        }
        public void RequestLoad(int index, Vector3 localPosition) => LoadServerRpc(index, localPosition);
        [ServerRpc(RequireOwnership = false)]
        void LoadServerRpc(int index, Vector3 localPosition, NetworkConnection sender = null)
        {
            var cannon = Cannon(index);
            if (ball == null || cannon == null || cannon.IsLoaded || ball.Loaded || sender == null || holder != sender.ClientId || !CanUse(sender, cannon.Muzzle.position)) return;
            Vector3 position = transform.TransformPoint(localPosition);
            if (!float.IsFinite(position.sqrMagnitude) || !cannon.CanLoadFrom(position)) return;
            ball.transform.position = position;
            var player = SessionController.Instance.GetPlayer(sender.ClientId);
            if (player != null && LoadInventoryBall(player.GetComponent<NetworkWeapon>(), index, ball.Ammo))
            { holder = -1; Crate.ResetSupply(); ResetStoredBallObserversRpc(); }
        }
        void FixedUpdate()
        {
            if (!IsServerInitialized || ball == null || ball.Loaded || Time.time < nextSync) return;
            var player = holder >= 0 ? SessionController.Instance.GetPlayer(holder) : null;
            if (holder >= 0 && (player == null || player.Motor.IsDead))
            { holder = -1; ball.Held = false; ball.GetComponent<Collider>().enabled = true; ball.Release(); }
            nextSync = Time.time + .05f;
            SyncBallObserversRpc(shipBody.transform.InverseTransformPoint(ball.transform.position), Quaternion.Inverse(shipBody.rotation) * ball.transform.rotation);
        }
        [ObserversRpc]
        void SyncBallObserversRpc(Vector3 localPosition, Quaternion localRotation)
        {
            if (IsServerInitialized || ball == null || ball.Loaded || ball.Held) return;
            ball.transform.SetParent(shipBody.transform, false);
            remoteBallPosition = localPosition;
            remoteBallRotation = localRotation;
            if (!remoteBallReady) ball.transform.SetLocalPositionAndRotation(localPosition, localRotation);
            remoteBallReady = true;
            ball.Body.isKinematic = true;
            ball.AttachToPlatform(shipBody);
        }
    }
}
