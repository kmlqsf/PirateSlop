using UnityEngine;
using UnityEngine.InputSystem;
namespace PirateSlop
{
    [RequireComponent(typeof(AdvancedPlayerController))]
    [DefaultExecutionOrder(20)]
    public sealed class CannonHands : MonoBehaviour
    {
        AdvancedPlayerController player;
        PlayerInventory inventory;
        DirectShipControls controls;
        PirateSlop.Networking.NetworkWeapon inventoryNetwork;
        Cannonball held;
        SimpleCannon aimed;
        SimpleCannon controlled;
        bool previousThirdPerson;
        bool viewing;
        int enteredFrame;
        float nextAimSend;
        float elevation, traverse;
        [SerializeField] float aimSensitivity = .12f;
        public void UseCannon(SimpleCannon cannon)
        {
            if (cannon == null || !cannon.InBreechRange(player)) return;
            if (cannon.Network != null && cannon.Network.IsClientInitialized) cannon.Network.RequestControl(cannon.Index, true);
            else if (cannon.TakeControl(player)) SetCannonView(cannon);
        }
        public void SetCannonView(SimpleCannon cannon)
        {
            if (controlled == cannon && cannon != null) return;
            if (viewing)
            {
                if (controlled != null && controlled.Operator == player && (controlled.Network == null || !controlled.Network.IsServerInitialized)) controlled.ReleaseControl();
                player.SetThirdPerson(previousThirdPerson);
            }
            controlled = cannon;
            viewing = cannon != null;
            player.ActiveCannon = cannon;
            if (cannon == null) return;
            Drop();
            previousThirdPerson = player.IsThirdPerson;
            player.SetThirdPerson(false);
            elevation = cannon.Elevation; traverse = cannon.Traverse;
            if (cannon.Network == null || !cannon.Network.IsServerInitialized) cannon.TakeControl(player);
            nextAimSend = 0f;
            enteredFrame = Time.frameCount;
        }
        void LeaveCannon()
        {
            var cannon = controlled;
            if (cannon != null && cannon.Network != null && cannon.Network.IsClientInitialized) cannon.Network.RequestControl(cannon.Index, false);
            else if (cannon != null) cannon.ReleaseControl();
            SetCannonView(null);
        }
        void Update()
        {
#if UNITY_EDITOR || PIRATESLOP_UPPER_DESTRUCTION_V2
            if (DeveloperMenu.CannonFireActive && player.IsLocal) { if (controlled != null) LeaveCannon(); return; }
#endif
            if (controlled == null)
            {
                if (viewing) SetCannonView(null);
                return;
            }
            if (Time.frameCount == enteredFrame) return;
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            if (!player.InputActive || !controlled.gameObject.activeInHierarchy || !controlled.InBreechRange(player) || player.IsKnockedBack ||
                player.ActiveCannon != controlled || keyboard == null || mouse == null || keyboard[KeyBindings.Use].wasPressedThisFrame || keyboard[KeyBindings.Cancel].wasPressedThisFrame)
            { LeaveCannon(); return; }
            var delta = mouse.delta.ReadValue() * aimSensitivity;
            bool limit = delta.y > .01f && elevation >= controlled.MaxElevation - .01f || delta.y < -.01f && elevation <= controlled.MinElevation + .01f
                || !controlled.FullTraverse && (delta.x > .01f && traverse >= controlled.MaxTraverse - .01f || delta.x < -.01f && traverse <= -controlled.MaxTraverse + .01f);
            if (limit)
            {
                limitUntil = Time.unscaledTime + .35f;
                if (Time.unscaledTime >= nextLimitSound) { GameAudio.Play(SoundCue.Barrel, controlled.transform.position, .45f, true); nextLimitSound = Time.unscaledTime + .7f; }
            }
            elevation = Mathf.Clamp(elevation + delta.y, controlled.MinElevation, controlled.MaxElevation);
            traverse = controlled.ClampTraverse(traverse + delta.x);
            controlled.Aim(player, elevation, traverse);
            if (Time.unscaledTime >= nextAimSend || mouse.leftButton.wasPressedThisFrame)
            {
                nextAimSend = Time.unscaledTime + .05f;
                if (controlled.Network != null && controlled.Network.IsClientInitialized) controlled.Network.RequestAim(controlled.Index, elevation, traverse);
            }
            if (mouse.leftButton.wasPressedThisFrame)
            {
                if (controlled.Network != null && controlled.Network.IsClientInitialized) controlled.Network.RequestFire(controlled.Index);
                else controlled.Fire(gameObject);
            }
        }
        float distance;
        float nextHeldSync, nextLoadRequest;
        float carryDistance = 1.25f, nextMuzzleScan;
        SimpleCannon nearMuzzle, submittedMuzzle;
        bool muzzleRejected, insertionAccepted;
        GameObject selectedVisual;
        PirateSlop.Networking.InventoryItem visibleItem = PirateSlop.Networking.InventoryItem.None;
        AudioSource heldAmmoAudio;
        GameAudioBank heldAudioBank;
        SoundCue heldAudioCue = (SoundCue)(-1);
        public bool HasHeldBall => held != null;
        public Cannonball HeldBall => held;
        public static Vector3 HeldPoint(Ray ray, float holdDistance, float obstacleDistance)
            => ray.GetPoint(Mathf.Min(holdDistance, Mathf.Max(.2f, obstacleDistance - .26f)));
        public bool CanPickUpBall()
        {
            if (player == null || player.PlayerCamera == null) return false;
            RaycastHit nearest = default; float distance = 4f;
            var camera = player.PlayerCamera;
            foreach(var hit in PirateSlop.PhysicsQuery.RaycastAll(camera.transform.position,camera.transform.forward,4f,~0,QueryTriggerInteraction.Ignore))
                if(!hit.transform.IsChildOf(transform) && hit.distance < distance) { nearest = hit; distance = hit.distance; }
            var ball = nearest.collider != null ? nearest.collider.GetComponent<Cannonball>() : null;
            return ball != null && !ball.Loaded;
        }
        void Awake() { if (GetComponent<CannonDismantle>() == null) gameObject.AddComponent<CannonDismantle>(); inventoryNetwork = GetComponent<PirateSlop.Networking.NetworkWeapon>(); player = GetComponent<AdvancedPlayerController>(); inventory = GetComponent<PlayerInventory>(); controls = GetComponent<DirectShipControls>(); }
        void OnDisable() { LeaveCannon(); Drop(); if (selectedVisual != null) selectedVisual.SetActive(false); if (heldAmmoAudio != null) heldAmmoAudio.Stop(); heldAudioCue = (SoundCue)(-1); }
        void UpdateHeldAmmoAudio()
        {
            var item = held != null ? held.CurrentAmmo : selectedVisual != null && selectedVisual.activeSelf && inventory != null ? inventory.BallItem(inventory.SelectedSlot) : PirateSlop.Networking.InventoryItem.None;
            SoundCue cue = item == PirateSlop.Networking.InventoryItem.FireCannonball ? SoundCue.FireCannonballHeld :
                item == PirateSlop.Networking.InventoryItem.IceCannonball ? SoundCue.IceCannonballHeld :
                item == PirateSlop.Networking.InventoryItem.PushCannonball ? SoundCue.PushCannonballHeld : (SoundCue)(-1);
            if (cue != heldAudioCue)
            {
                heldAudioCue = cue;
                if (heldAmmoAudio != null) heldAmmoAudio.Stop();
                if ((int)cue < 0) return;
                if (heldAudioBank == null) heldAudioBank = Resources.Load<GameAudioBank>("GameAudioBank");
                if (heldAudioBank == null || heldAudioBank.Entries == null) return;
                foreach (var entry in heldAudioBank.Entries)
                {
                    if (entry == null || entry.Cue != cue || entry.Clips == null || entry.Clips.Length == 0 || entry.Clips[0] == null) continue;
                    if (heldAmmoAudio == null) { heldAmmoAudio = gameObject.AddComponent<AudioSource>(); heldAmmoAudio.playOnAwake = false; heldAmmoAudio.loop = true; heldAmmoAudio.spatialBlend = 0f; }
                    heldAmmoAudio.clip = entry.Clips[0];
                    heldAmmoAudio.volume = entry.Volume * heldAudioBank.Master * heldAudioBank.Effects;
                    heldAmmoAudio.Play();
                    return;
                }
            }
        }
        void OnDestroy() { if (selectedVisual != null) Destroy(selectedVisual); }
        void UpdateSelectedVisual()
        {
            bool show = inventory != null && inventory.BallSelected && !inventory.HandsOccupied && held == null &&
                !player.IsDead && !player.IsSwimming && !player.IsClimbing && !player.LocomotionLocked && (controls == null || !controls.IsDragging);
            if (!show)
            {
                if (selectedVisual != null) selectedVisual.SetActive(false);
                nearMuzzle = submittedMuzzle = null;
                insertionAccepted = muzzleRejected = false;
                return;
            }
            var item = inventory.BallItem(inventory.SelectedSlot);
            if (selectedVisual == null || visibleItem != item)
            {
                if (selectedVisual != null) Destroy(selectedVisual);
                var network = GetComponent<PirateSlop.Networking.NetworkWeapon>();
                int prefabIndex = (int)PirateSlop.Networking.InventoryItem.Cannonball;
                if (network == null || network.DropPrefabs == null || network.DropPrefabs.Length <= prefabIndex || network.DropPrefabs[prefabIndex] == null) return;
                var template = network.DropPrefabs[prefabIndex].GetComponent<Cannonball>();
                int index = item == PirateSlop.Networking.InventoryItem.Cannonball ? 0 : item == PirateSlop.Networking.InventoryItem.BoardingHook ? 5 : (int)item - 7;
                if (template == null || template.AmmoModels == null || index < 0 || index >= template.AmmoModels.Length || template.AmmoModels[index] == null) return;
                selectedVisual = Instantiate(template.AmmoModels[index]);
                selectedVisual.name = "SelectedCannonball";
                player.ViewMotion.Register(selectedVisual.transform);
                foreach (var collider in selectedVisual.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
                visibleItem = item;
            }
            if (!selectedVisual.activeSelf && !insertionAccepted) selectedVisual.SetActive(true);
            var camera = player.PlayerCamera;
            if (player.InputActive && camera != null)
                selectedVisual.transform.SetPositionAndRotation(CarryRay(camera).GetPoint(carryDistance), camera.transform.rotation);
            else
            {
                var graphics = transform.Find("PlayerGraphics");
                var origin = graphics != null ? graphics : transform;
                selectedVisual.transform.SetPositionAndRotation(origin.TransformPoint(new Vector3(.22f, 1.05f, .45f)), origin.rotation);
            }
        }
        Ray CarryRay(Camera camera)
        {
            var view = camera.transform;
            Vector3 eye = player.IsThirdPerson ? transform.position + Vector3.up * 1.5f : view.position;
            return new Ray(eye + view.right * .13f - view.up * .14f, view.forward);
        }

        public void FinishMuzzleRequest(FishNet.Object.NetworkObject ship, int index, bool accepted)
        {
            if (submittedMuzzle == null || submittedMuzzle.Network == null || submittedMuzzle.Network.NetworkObject != ship || submittedMuzzle.Index != index) return;
            insertionAccepted = accepted;
            if (!accepted) submittedMuzzle = null;
        }

        void PresentInventoryBall(Camera camera, Mouse mouse)
        {
            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > .001f) carryDistance = Mathf.Clamp(carryDistance + Mathf.Sign(scroll) * .25f, .65f, 3.5f);
            var ray = CarryRay(camera);
            float clearance = carryDistance + .2f;
            Collider obstacle = null;
            foreach (var hit in PhysicsQuery.RaycastAll(ray, Mathf.Max(4f, clearance), ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.transform.IsChildOf(transform) || hit.distance >= clearance && obstacle != null) continue;
                clearance = hit.distance;
                obstacle = hit.collider;
            }
            if (obstacle != null) aimed = obstacle.GetComponentInParent<SimpleCannon>();
            if (aimed == null)
                aimed = FindMuzzleHint(camera, Mathf.Min(4f, clearance + .22f));
            Vector3 point = ray.GetPoint(Mathf.Clamp(clearance - .18f, .12f, carryDistance));
            selectedVisual.transform.position = point;
            if (nearMuzzle == null || !nearMuzzle.isActiveAndEnabled || !nearMuzzle.AtMuzzle(point))
            {
                nearMuzzle = submittedMuzzle = null;
                insertionAccepted = muzzleRejected = false;
                if (Time.unscaledTime < nextMuzzleScan) return;
                nextMuzzleScan = Time.unscaledTime + .08f;
                float closest = float.PositiveInfinity;
                foreach (var shape in PhysicsQuery.OverlapSphere(point, 1.25f, ~0, QueryTriggerInteraction.Ignore))
                {
                    var cannon = shape.GetComponentInParent<SimpleCannon>();
                    if (cannon == null || cannon.Network == null || !cannon.Network.IsClientInitialized || !cannon.AtMuzzle(point)) continue;
                    float separation = (cannon.Muzzle.position - point).sqrMagnitude;
                    if (separation >= closest) continue;
                    nearMuzzle = cannon;
                    closest = separation;
                }
            }
            if (nearMuzzle == null)
            {
                selectedVisual.SetActive(true);
                return;
            }
            if (insertionAccepted && submittedMuzzle == nearMuzzle)
            {
                selectedVisual.SetActive(false);
                return;
            }
            if (submittedMuzzle == nearMuzzle) return;
            if (nearMuzzle.IsLoaded || nearMuzzle.Network.HasBoarding(nearMuzzle.Index) || !nearMuzzle.AcceptsAmmo(inventory.BallItem(inventory.SelectedSlot)))
            {
                if (!muzzleRejected)
                    inventory.ShowMessage(Localization.T(nearMuzzle.IsLoaded ? "Уже заряжено" : nearMuzzle.Network.HasBoarding(nearMuzzle.Index) ? "Трос закреплён" : "Не подходит к этой пушке"));
                muzzleRejected = true;
                return;
            }
            if (Time.unscaledTime < nextLoadRequest || !nearMuzzle.CanLoadFrom(point)) return;
            submittedMuzzle = nearMuzzle;
            nextLoadRequest = Time.unscaledTime + .55f;
            inventoryNetwork.LoadBall(nearMuzzle, point);
        }

        SimpleCannon FindMuzzleHint(Camera camera, float distance)
        {
            var view = camera.transform;
            var ray = new Ray(view.position, view.forward);
            SimpleCannon best = null;
            float nearest = float.PositiveInfinity;
            foreach (var hit in PhysicsQuery.SphereCastAll(ray, .24f, distance, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.distance >= nearest) continue;
                var cannon = hit.collider.GetComponentInParent<SimpleCannon>();
                if (cannon == null || cannon.Muzzle == null || cannon.IsLoaded) continue;
                var muzzle = cannon.Muzzle;
                if (Vector3.Dot(view.position - muzzle.position, muzzle.forward) <= 0 || !cannon.CanLoadFrom(view.position)) continue;
                best = cannon;
                nearest = hit.distance;
            }
            return best;
        }

        void Drop()
        {
            if (held != null)
            {
                held.ArmManualDropAudio();
                held.Held = false;
                held.GetComponent<Collider>().enabled = true;
                var loose = held.GetComponent<PirateSlop.Networking.NetworkLooseCannonball>();
                if (loose != null) loose.RequestHold(false, held.transform.position);
                else if (held.Network != null && held.Network.IsClientInitialized)
                    held.Network.RequestBall(false, held.transform.position);
                else
                {
                    held.Release();

                }
            }
            held = null;
        }
        public void PresentHands()
        {
            UpdateSelectedVisual();
            UpdateHeldAmmoAudio();
            aimed = null;
            if (inventory != null && (inventory.RodSelected || inventory.HandsOccupied)) { Drop(); return; }
            if (held != null && !held.Held) held = null;
            var mouse = Mouse.current;
            if (!player.InputActive || (player.IsSwimming || player.IsClimbing) || player.LocomotionLocked || mouse == null || (controls != null && controls.IsDragging) || (inventory != null && (inventory.Placing || inventory.InteractionUsed))) { Drop(); return; }
            var camera = player.PlayerCamera;
            if (held == null && inventory != null && inventory.BallSelected && selectedVisual != null)
            {
                PresentInventoryBall(camera, mouse);
                return;
            }
            var ray = new Ray(camera.transform.position, camera.transform.forward);
            // Ignore the local player's body, including when using F1.
            RaycastHit nearest = default;
            float best = 4f;
            foreach (var hit in PirateSlop.PhysicsQuery.RaycastAll(ray, 4f, ~0, QueryTriggerInteraction.Ignore))
                if (!hit.transform.IsChildOf(transform) && (held == null || !hit.transform.IsChildOf(held.transform)) && hit.distance < best)
                { nearest = hit; best = hit.distance; }
            if (nearest.collider != null) aimed = nearest.collider.GetComponentInParent<SimpleCannon>();
            if (held == null && mouse.leftButton.wasPressedThisFrame && nearest.collider != null)
            {
                var ball = nearest.collider.GetComponent<Cannonball>();
                if (ball != null && !ball.Loaded)
                {
                    if (inventoryNetwork != null && inventoryNetwork.IsSpawned || ball.GetComponent<PirateSlop.Networking.NetworkFish>() != null) return;
                    held = ball; distance = Mathf.Clamp(best, .6f, 3f);
                    if (!ball.Body.isKinematic)
                    {
                        ball.Body.linearVelocity = Vector3.zero;
                        ball.Body.angularVelocity = Vector3.zero;
                    }
                    ball.Body.isKinematic = true;
                    ball.Held = true; ball.AttachToPlatform(null);
                    ball.GetComponent<Collider>().enabled = false;
                    ball.transform.SetParent(null, true);
                    var loose = ball.GetComponent<PirateSlop.Networking.NetworkLooseCannonball>();
                    if (loose != null) loose.RequestHold(true, ball.transform.position);
                    else if (ball.Network != null && ball.Network.IsClientInitialized) ball.Network.RequestBall(true, ball.transform.position);
                }
            }
            if (held != null)
            {
                if (!mouse.leftButton.isPressed) { Drop(); return; }
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > .001f) distance = Mathf.Clamp(distance + Mathf.Sign(scroll) * .3f, .7f, 4f);
                held.transform.position = HeldPoint(ray, distance, best);
                if (held.Network != null && held.Network.IsClientInitialized && Time.unscaledTime >= nextHeldSync)
                { nextHeldSync = Time.unscaledTime + .05f; held.Network.RequestBall(true, held.transform.position); }
                var loose = held.GetComponent<PirateSlop.Networking.NetworkLooseCannonball>();
                if (loose != null && Time.unscaledTime >= nextHeldSync)
                { nextHeldSync = Time.unscaledTime + .05f; loose.RequestHold(true, held.transform.position); }
                foreach (var cannon in SimpleCannon.Active)
                    if (Time.unscaledTime >= nextLoadRequest && cannon.AcceptsAmmo(held.Ammo) && cannon.CanLoadFrom(held.transform.position) && !cannon.IsLoaded)
                    {
                        var network = cannon.GetComponentInParent<PirateSlop.Networking.NetworkCannon>();
                        if (network != null && network.IsClientInitialized)
                        {
                            if (loose != null) { nextLoadRequest = Time.unscaledTime + .25f; loose.Load(network.NetworkObject, cannon.Index); break; }
                            if (held.Network != network) continue;
                            nextLoadRequest = Time.unscaledTime + .25f;
                            network.RequestLoad(cannon.Index, network.transform.InverseTransformPoint(held.transform.position));
                            break;
                        }
                        else if (!cannon.TryLoad(held)) continue;
                        held = null; break;
                    }
            }
            
        }
        float nextLimitSound, limitUntil;
        void OnGUI()
        {
            if (PirateSlop.GameVersionOverlay.InterfaceHidden) return;
            if (controlled != null && player.InputActive)
            {
                string status = Time.unscaledTime < limitUntil ? Localization.T("Предел наведения") : Localization.T(controlled.StatusLabel);
                if (Event.current.type == EventType.Repaint)
                {
                    float scale = BrassHud.Scale;
                    var label = new Rect(Screen.width * .5f - 100f * scale, Screen.height * .5f + 67f * scale, 200f * scale, 29f * scale);
                    BrassHud.Label(label, status, BrassHud.Ivory, Mathf.RoundToInt(16 * scale));
                    if (controlled.IsLoading)
                        BrassHud.Rule(new Rect(label.x + 30f * scale, label.yMax, 140f * scale, 3f * scale), controlled.LoadProgress, BrassHud.Brass);
                }
                if (controlled.IsLoaded && !controlled.IsLoading && !controlled.IsIgnited && !controlled.IsFireQueued)
                    ContextPrompt.Offer(Localization.T("ЛКМ — поджечь фитиль"), 40);
                else if (controlled.IsFireQueued)
                    ContextPrompt.Offer(Localization.F("{0} — отменить", KeyBindings.Label(GameAction.Use)), 40);
                return;
            }
            if (player == null || !player.InputActive || player.LocomotionLocked || (controls != null && controls.IsDragging) || (inventory != null && inventory.Placing)) return;

            if (inventory != null && inventory.BallSelected && selectedVisual != null && selectedVisual.activeSelf)
            {
                var cannon = nearMuzzle != null ? nearMuzzle : aimed;
                if (cannon != null && cannon.Muzzle != null && !cannon.IsLoaded && cannon.AcceptsAmmo(inventory.BallItem(inventory.SelectedSlot)))
                {
                    var muzzle = cannon.Muzzle;
                    if (Vector3.Dot(player.PlayerCamera.transform.position - muzzle.position, muzzle.forward) > 0)
                        ContextPrompt.OfferAt(muzzle, muzzle.position, Localization.T("Поднести к дулу"), priority: 50);
                }
                return;
            }
            if (held == null && aimed == null) return;
            if (held != null) ContextPrompt.Offer(Localization.T("Поднесите ядро к дулу"), 40);
            else if (aimed.InBreechRange(player))
                ContextPrompt.Offer(Localization.F("{0} — прицелиться", KeyBindings.Label(GameAction.Use)), 35);
        }
    }
}
