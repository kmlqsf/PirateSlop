using UnityEngine;
using UnityEngine.InputSystem;
using PirateSlop.Networking;

namespace PirateSlop
{
    [DefaultExecutionOrder(-5)]
    public sealed class DirectShipControls : MonoBehaviour
    {
        AdvancedPlayerController motor;
        PlayerInventory inventory;
        CannonHands hands;
        ShipControlHandle hovered, grabbed;
        Vector2 pointer;
        float wheelFieldOfView;
        float pendingDrag, nextSend;
        float cameraDrag;
#if UNITY_EDITOR || PIRATESLOP_UPPER_DESTRUCTION_V2
        Vector3 upperHelmGrip;
#endif
        float grabStarted, savedUntil;
        SailSystem savedSails;
        int savedRope;
        bool ropeLockOwned;
        int Participant => GetComponent<NetworkPlayer>() != null ? GetComponent<NetworkPlayer>().ParticipantId.Value : -1;
        public bool IsDragging => grabbed != null;
        public HelmInteraction TurningHelm => grabbed != null ? grabbed.Helm : null;
        static readonly RaycastHit[] rayBuffer = new RaycastHit[16];
        static readonly RaycastHit[] sphereBuffer = new RaycastHit[16];
        static readonly RaycastHit[] obstacleBuffer = new RaycastHit[16];
        const float HoverRadius = .14f;
        float focusStarted, focusLostAt = -10f, lowerAmount;
        bool awaitPrimaryRelease;
        public bool BlocksPrimary => grabbed != null || hovered != null || awaitPrimaryRelease
#if UNITY_EDITOR || PIRATESLOP_UPPER_DESTRUCTION_V2
            || motor != null && motor.IsLocal && DeveloperMenu.CannonFireActive
#endif
            ;
        public float LowerAmount => Mathf.SmoothStep(0f, 1f, lowerAmount);
        public bool ItemHidden => lowerAmount >= .999f;

        void Awake()
        {
            motor = GetComponent<AdvancedPlayerController>();
            inventory = GetComponent<PlayerInventory>();
            hands = GetComponent<CannonHands>();
        }
        void Hover(ShipControlHandle handle)
        {
            if (hovered == handle) return;
            if (hovered != null) hovered.Highlight(false);
            hovered = handle;
            if (hovered != null) focusStarted = Time.unscaledTime;
            else focusLostAt = Time.unscaledTime;
            if (hovered != null) hovered.Highlight(true);
        }
        void LateUpdate()
        {
            bool lower = grabbed != null || hovered != null && Time.unscaledTime - focusStarted >= .18f;
            if (hovered == null && Time.unscaledTime - focusLostAt < .16f) lower = lowerAmount > 0f;
            lowerAmount = Mathf.MoveTowards(lowerAmount, lower ? 1f : 0f, Time.unscaledDeltaTime / .24f);
        }
        bool InRange(ShipControlHandle handle)
        {
            if (handle == null) return false;
            if (handle.Sails != null) return handle.Sails.InRange(motor, handle.RopeIndex);
            if (handle.Helm != null) return handle.Helm.InRange(motor);
            if (handle.Capstan != null) return handle.Capstan.InRange(motor);
            return handle.Cannon != null && handle.Cannon.InBreechRange(motor);
        }
        void Update()
        {
#if UNITY_EDITOR || PIRATESLOP_UPPER_DESTRUCTION_V2
            if (DeveloperMenu.CannonFireActive && motor.IsLocal) { Release(); Hover(null); return; }
#endif
            if (Mouse.current == null || !Mouse.current.leftButton.isPressed) awaitPrimaryRelease = false;
            if ((hovered != null || grabbed != null) && Mouse.current != null && Mouse.current.leftButton.isPressed) awaitPrimaryRelease = true;
            if (grabbed == null && ropeLockOwned) Release();
            if (inventory != null && (inventory.HandsOccupied || (inventory.Fishing != null && inventory.Fishing.IsFishing))) { Release(); Hover(null); return; }
            var mouse = Mouse.current;
            if (!motor.InputActive || motor.OtherLocomotionLocked || motor.IsKnockedBack || (motor.IsSwimming || motor.IsClimbing) || mouse == null || (inventory != null && inventory.Placing) || (hands != null && hands.HasHeldBall))
            { Release(); Hover(null); return; }
            if (grabbed != null)
            {
                var kb = Keyboard.current;
                if (!mouse.leftButton.isPressed || !InRange(grabbed) || kb != null && (kb[KeyBindings.Cancel].wasPressedThisFrame || kb[KeyBindings.Use].wasPressedThisFrame || kb.escapeKey.wasPressedThisFrame)) { Release(); Hover(null); return; }
                if (grabbed.Sails != null)
                {
                    int owner = grabbed.Sails.Owner(grabbed.RopeIndex);
                    if (owner != 0 && owner != Participant || owner == 0 && Time.unscaledTime - grabStarted > 1.5f) { Release(); Hover(null); return; }
                }
                if (grabbed.Capstan != null) { motor.LookAtPoint(grabbed.Capstan.transform.position + Vector3.up * 0.75f); grabbed.Capstan.UpdatePush(motor, grabbed.SpokeIndex); return; }
                Vector2 delta = mouse.delta.ReadValue();
                if (grabbed.Helm != null)
                {
                    var wheel = grabbed.Helm.Wheel;
                    Vector3 before = WheelDirection(wheel, pointer);
                    pointer += delta;
                    pointer.x = Mathf.Clamp(pointer.x, 0, Screen.width); pointer.y = Mathf.Clamp(pointer.y, 0, Screen.height);
                    Vector3 after = WheelDirection(wheel, pointer);
                    if (before.sqrMagnitude > .0025f && after.sqrMagnitude > .0025f) pendingDrag += Vector3.SignedAngle(before, after, wheel.forward);
                    else pendingDrag += delta.x * .3f;
                }
                else
                {
                    if(grabbed.Sails!=null) pendingDrag-=delta.y/420f;
                    else pendingDrag+=delta.y*.12f;
                    cameraDrag=Mathf.Clamp(cameraDrag-delta.y*.0015f,-1f,1f);
                    motor.SetInteractionCameraPull(cameraDrag);
                }
                if (Time.unscaledTime >= nextSend) Send(true);
                return;
            }
            var camera = motor.PlayerCamera;
            RaycastHit nearest = default;
            float distance = 3f;
            int rayCount = Physics.RaycastNonAlloc(camera.transform.position, camera.transform.forward, rayBuffer, distance, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < rayCount; i++)
            {
                var hit = rayBuffer[i];
                if (!hit.transform.IsChildOf(transform) && hit.distance < distance) { nearest = hit; distance = hit.distance; }
            }
            var handle = nearest.collider != null ? nearest.collider.GetComponentInParent<ShipControlHandle>() : null;
            if (handle == null && nearest.collider != null)
            {
                var cannon = nearest.collider.GetComponentInParent<SimpleCannon>();
                if (cannon != null && cannon.Breech != null && cannon.BarrelPivot != null)
                {
                    handle = cannon.Breech.GetComponent<ShipControlHandle>();
                }
            }
            if (handle == null)
            {
                float best = 3f;
                int sphereCount = Physics.SphereCastNonAlloc(camera.transform.position, HoverRadius, camera.transform.forward, sphereBuffer, 3f, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < sphereCount; i++)
                {
                    var hit = sphereBuffer[i];
                    var candidate = hit.collider.GetComponentInParent<ShipControlHandle>();
                    if (candidate == null || candidate.Cannon != null || hit.distance >= best || !InRange(candidate)) continue;
                    if (nearest.collider != null && nearest.collider.GetComponentInParent<ShipControlHandle>() != candidate && nearest.distance + HoverRadius < hit.distance) continue;
                    Vector3 aimed = camera.transform.position + camera.transform.forward * (hit.distance + HoverRadius);
                    Vector3 target = hit.collider is MeshCollider ? hit.collider.bounds.ClosestPoint(aimed) : hit.collider.ClosestPoint(aimed);
                    bool blocked = false;
                    Vector3 delta = target - camera.transform.position;
                    int obsCount = Physics.RaycastNonAlloc(camera.transform.position, delta.normalized, obstacleBuffer, delta.magnitude, ~0, QueryTriggerInteraction.Ignore);
                    for (int j = 0; j < obsCount; j++)
                    {
                        var obstacle = obstacleBuffer[j];
                        if (!obstacle.transform.IsChildOf(transform) && obstacle.collider.GetComponentInParent<ShipControlHandle>() != candidate) { blocked = true; break; }
                    }
                    if (blocked) continue;
                    handle = candidate; best = hit.distance;
                }
            }
            if (handle == null)
            {
                float best = float.MaxValue;
                foreach (var candidate in ShipControlHandle.Active)
                {
                    if (candidate == null || candidate.Sails == null || !InRange(candidate)) continue;
                    if (!ShipGripAim.CanAim(camera.transform, transform, candidate.transform, .38f, out float score) || score >= best) continue;
                    handle = candidate; best = score;
                }
            }
            Hover(handle != null && handle.Cannon == null && InRange(handle) ? handle : null);
            if (hovered != null && mouse.leftButton.wasPressedThisFrame)
            {
#if UNITY_EDITOR || PIRATESLOP_UPPER_DESTRUCTION_V2
                if (hovered.Helm != null && hovered.Helm.GetComponentInParent<PirateSlop.Experimental.UpperDestructionV2>() is { } upper)
                {
                    var collider = hovered.GetComponent<Collider>();
                    if (collider == null || !collider.Raycast(new Ray(camera.transform.position, camera.transform.forward), out var gripHit, 3.5f)) return;
                    upperHelmGrip = upper.transform.InverseTransformPoint(gripHit.point);
                }
#endif
                awaitPrimaryRelease = true;
                if (hovered.Sails != null && hovered.Sails.Owner(hovered.RopeIndex) != 0 && hovered.Sails.Owner(hovered.RopeIndex) != Participant) return;
                grabbed = hovered; pointer = new Vector2(Screen.width * .5f, Screen.height * .5f); pendingDrag = 0;
                cameraDrag=0;
                if (grabbed.Helm != null)
                {
                    var firearm = GetComponent<FirearmHandling>();
                    wheelFieldOfView = firearm != null ? firearm.UnzoomedFieldOfView : motor.PlayerCamera.fieldOfView;
                }
                grabStarted = Time.unscaledTime;
                if (grabbed.Sails != null) { ropeLockOwned = true; motor.SailPullLocked = true; }
                if (grabbed.Capstan != null)
                {
                    if (!grabbed.Capstan.IsAnchored && grabbed.Capstan.Progress >= 1f)
                    {
                        grabbed = null;
                        return;
                    }
                    grabbed.Capstan.BeginPush(motor, grabbed.SpokeIndex);
                    return;
                }
                Send(true); return;
            }

        }
        Vector3 WheelDirection(Transform wheel, Vector2 screenPoint)
        {
            var camera = motor.PlayerCamera;
            var viewport = camera.pixelRect;
            float slope = Mathf.Tan(wheelFieldOfView * Mathf.Deg2Rad * .5f);
            var direction = new Vector3(((screenPoint.x - viewport.x) / viewport.width * 2f - 1f) * camera.aspect * slope, ((screenPoint.y - viewport.y) / viewport.height * 2f - 1f) * slope, 1f);
            var ray = new Ray(camera.transform.position, camera.transform.TransformDirection(direction).normalized);
            var plane = new Plane(wheel.forward, wheel.position);
            return plane.Raycast(ray, out float distance) ? ray.GetPoint(distance) - wheel.position : Vector3.zero;
        }
        void Send(bool holding)
        {
            if (grabbed == null) return;
            if (grabbed.Sails != null)
            {
                var network = grabbed.Sails.GetComponent<NetworkShip>();
                if (network != null) network.DragSailRope(grabbed.RopeIndex, pendingDrag, holding);
                else grabbed.Sails.Drag(grabbed.RopeIndex, motor, pendingDrag, holding);
            }
            else if (grabbed.Helm != null)
            {
                var network = grabbed.Helm.GetComponentInParent<NetworkShip>();
                if (network != null)
                {
#if UNITY_EDITOR || PIRATESLOP_UPPER_DESTRUCTION_V2
                    if (network.GetComponent<PirateSlop.Experimental.UpperDestructionV2>() != null) network.DragUpperWheel(pendingDrag, holding, upperHelmGrip);
                    else
#endif
                        network.DragWheel(pendingDrag, holding);
                }
                else grabbed.Helm.Drag(motor, pendingDrag, holding);
            }
            else if (grabbed.Cannon != null)
            {
                var cannon = grabbed.Cannon;
                if (cannon.Network != null) cannon.Network.DragBreech(cannon.Index, pendingDrag, holding);
                else cannon.DragBreech(motor, pendingDrag, holding);
            }
            pendingDrag = 0; nextSend = Time.unscaledTime + .05f;
        }
        void Release()
        {
            if (ropeLockOwned && motor != null) motor.SailPullLocked = false;
            ropeLockOwned = false;
            if (grabbed != null && grabbed.Sails != null)
            {
                if (grabbed.Sails.Owner(grabbed.RopeIndex) == Participant)
                { savedSails = grabbed.Sails; savedRope = grabbed.RopeIndex; savedUntil = Time.unscaledTime + 1.2f; }
                motor.SailPullLocked = false;
            }
            if (grabbed != null) { Send(false); grabbed.Highlight(false); }
            grabbed = null; pendingDrag = 0;
        }
        void OnDisable() { Release(); Hover(null); lowerAmount = 0f; awaitPrimaryRelease = false; }
        void OnGUI()
        {
            if (PirateSlop.GameVersionOverlay.InterfaceHidden) return;
            if (motor == null || !motor.InputActive) return;
            var handle = grabbed != null ? grabbed : hovered;
            if (handle != null && handle.Sails == null && InRange(handle))
                OfferStation(handle);
            if (handle != null && handle.Sails != null && InRange(handle))
            {
                var sails = handle.Sails;
                int rope = handle.RopeIndex;
                string name = Localization.T(sails.RopeName(rope));
                if (grabbed != null)
                    ContextPrompt.OfferAt(handle.transform, handle.transform.position, Localization.T("↓ Расправить   ↑ Собрать"), fraction: sails.Tension(rope));
                else if (sails == savedSails && rope == savedRope && Time.unscaledTime < savedUntil)
                    ShowSecured();
                else if (sails.Owner(rope) != 0 && sails.Owner(rope) != Participant)
                    ContextPrompt.Offer(Localization.F("{0} · Канат занят", name), 40);
                else
                    ContextPrompt.OfferAt(handle.transform, handle.transform.position, Localization.T("Взять канат"), "ЛКМ");
            }
            else if (savedSails != null && Time.unscaledTime < savedUntil) ShowSecured();
        }

        void OfferStation(ShipControlHandle handle)
        {
            var target = handle.transform;
            if (handle.Helm != null)
            {
                if (grabbed == null)
                    ContextPrompt.OfferAt(target, target.position, Localization.T("Взять штурвал"), "ЛКМ", priority: 35);
                else
                {
                    float rudder = handle.Helm.CurrentRudderNormalized;
                    string direction = Mathf.Abs(rudder) < .008f ? Localization.T("Руль прямо") :
                        Localization.F(rudder < 0 ? "Руль влево {0}%" : "Руль вправо {0}%", Mathf.RoundToInt(Mathf.Abs(rudder) * 100));
                    ContextPrompt.OfferAt(target, target.position, direction, priority: 35);
                    PirateHudStyle.Diamond(new Vector2(pointer.x, Screen.height - pointer.y), 8, BrassHud.Brass);
                }
                return;
            }
            if (handle.Capstan == null)
            {
                ContextPrompt.OfferAt(target, target.position, Localization.T("Наклонить ствол"),
                    grabbed == null ? "ЛКМ" : "↕", priority: 35);
                return;
            }
            var capstan = handle.Capstan;
            if (!capstan.StructurallyAvailable)
                ContextPrompt.OfferAt(target, target.position, Localization.T("Шпиль сломан"), priority: 35);
            else if (capstan.IsAnchored || capstan.Progress < 1f)
                ContextPrompt.OfferAt(target, target.position, Localization.T(grabbed == null ? "Поднять якорь" : "Идите по кругу"),
                    grabbed == null ? "ЛКМ" : null, grabbed == null ? -1 : capstan.Progress, 35);
            else
                ContextPrompt.OfferAt(target, target.position, Localization.T("Держать · Сбросить якорь"),
                    KeyBindings.Label(GameAction.Use), priority: 35);
        }

        void ShowSecured()
        {
            if (savedSails.RopeHandles == null || savedRope < 0 || savedRope >= savedSails.RopeHandles.Length) return;
            var handle = savedSails.RopeHandles[savedRope];
            if (handle == null || !InRange(handle)) return;
            float tension = savedSails.Tension(savedRope);
            ContextPrompt.OfferAt(handle.transform, handle.transform.position,
                Localization.F("Закреплён {0}%", Mathf.RoundToInt(tension * 100)), fraction: tension);
        }

    }
}
