using UnityEngine;
using PirateSlop;

[DefaultExecutionOrder(-100)]
public class HelmInteraction : MonoBehaviour
{
    public static readonly System.Collections.Generic.List<HelmInteraction> Active = new();
    void OnEnable() { Active.Add(this); }
    [SerializeField] float interactionRadius = 2.8f;
    [SerializeField, Min(1f)] float wheelTurnsToFullSteer = 2f;
    [SerializeField, Min(.01f)] float centeringSpeed = .35f;
    [SerializeField] Transform wheelMesh;
    [SerializeField] bool fixedWheelCenter;
    AdvancedPlayerController player;
    Quaternion wheelRest;
    Vector3 wheelRestPosition;
    float rudder, lastGrip, monkeyGripUntil, visualRudder;
    public bool Networked { get; set; }
    public bool StructurallyAvailable { get; set; } = true;
#if UNITY_EDITOR || PIRATESLOP_UPPER_DESTRUCTION_V2
    public float UpperResponse { get; set; } = 1f;
    AdvancedPlayerController upperGripDriver;
    public void DragAtUpperGrip(AdvancedPlayerController candidate, float degrees, bool holding, Vector3 point)
    {
        if (holding && !IsControlledBy(candidate) && GetComponentInParent<PirateSlop.Experimental.UpperDestructionV2>() is { } upper && !upper.CanGrabHelmAt(candidate, point)) return;
        upperGripDriver = candidate;
        try { Drag(candidate, degrees, holding); }
        finally { upperGripDriver = null; }
    }
#endif
    public float CurrentRudderNormalized => rudder;
    public float LastHumanControlTime { get; private set; } = float.NegativeInfinity;
    float UpgradeResponse => player != null && player.GetComponent<PirateSlop.Networking.NetworkPlayer>() is { } owner && owner.HasUpgrade(UpgradeEffect.Helmsman) ? RoguelikeTuning.Current.helmMultiplier : 1f;
    public float DragToRudder(float target) => (rudder - Mathf.Clamp(target, -1f, 1f)) * 360f * wheelTurnsToFullSteer / UpgradeResponse;
    public bool IsControlling { get; private set; }
    public AdvancedPlayerController Driver => IsControlling ? player : null;
    public Transform Wheel => wheelMesh;
    public bool IsControlledBy(AdvancedPlayerController candidate) => IsControlling && player == candidate;
    public void Configure(Transform wheel, bool fixCenter = false) { wheelMesh = wheel; fixedWheelCenter = fixCenter; if (wheelMesh != null) { wheelRest = wheelMesh.localRotation; wheelRestPosition = wheelMesh.localPosition; } }
    public void Bind(AdvancedPlayerController value) { player = value; }
    void Awake() { if (wheelMesh != null) { wheelRest = wheelMesh.localRotation; wheelRestPosition = wheelMesh.localPosition; } }
    public bool InRange(AdvancedPlayerController candidate) => StructurallyAvailable && candidate != null && Vector3.Distance(transform.position, candidate.transform.position + Vector3.up) <= interactionRadius;
    public bool TryTakeControl(AdvancedPlayerController candidate)
    {
        ValidateGrip();
        if (candidate != null && !candidate.IsDead && !candidate.IsFrozen && InRange(candidate) && IsControlling && player != candidate)
        {
            var incoming = candidate.GetComponent<PirateSlop.Networking.NetworkPlayer>();
            var current = player.GetComponent<PirateSlop.Networking.NetworkPlayer>();
            if (incoming != null && incoming.IsServerInitialized && !incoming.IsBot.Value && current != null && current.IsBot.Value && incoming.TeamId.Value == current.TeamId.Value)
            {
                player.SetLocomotionLocked(false);
                ReleaseControl();
            }
        }
        if (candidate == null || candidate.IsDead || candidate.IsFrozen || !InRange(candidate) || (IsControlling && player != candidate)) return false;
#if UNITY_EDITOR || PIRATESLOP_UPPER_DESTRUCTION_V2
        if (!IsControlledBy(candidate) && upperGripDriver != candidate && GetComponentInParent<PirateSlop.Experimental.UpperDestructionV2>() is { } upper && !upper.CanGrabHelm(candidate)) return false;
#endif
        player = candidate; IsControlling = true; lastGrip = Time.time;
        candidate.AnimatedHelm = this;
        var participant = candidate.GetComponent<PirateSlop.Networking.NetworkPlayer>();
        if (participant != null && participant.IsServerInitialized && !participant.IsBot.Value) LastHumanControlTime = Time.time;
        return true;
    }
    public void Drag(AdvancedPlayerController candidate, float degrees, bool holding)
    {
        if (!holding) { if (IsControlledBy(candidate)) ReleaseControl(); return; }
        if (!float.IsFinite(degrees) || !TryTakeControl(candidate)) return;
#if UNITY_EDITOR || PIRATESLOP_UPPER_DESTRUCTION_V2
        degrees *= UpperResponse;
#endif
        rudder = Mathf.Clamp(rudder - Mathf.Clamp(degrees, -180f, 180f) * UpgradeResponse / (360f * wheelTurnsToFullSteer), -1f, 1f);
    }
    public void ReleaseControl()
    {
        if (player != null && player.AnimatedHelm == this) player.AnimatedHelm = null;
        IsControlling = false;
        player = null;
    }
    public bool MonkeyAdjust(float delta)
    {
        var ship = GetComponentInParent<PirateSlop.Networking.NetworkShip>();
        if (ship == null || !ship.IsServerInitialized || ship.IsSinking || IsControlling || !StructurallyAvailable || !float.IsFinite(delta)) return false;
#if UNITY_EDITOR || PIRATESLOP_UPPER_DESTRUCTION_V2
        delta *= UpperResponse;
#endif
        rudder = Mathf.Clamp(rudder + Mathf.Clamp(delta, -.1f, .1f), -1f, 1f);
        monkeyGripUntil = Time.time + .2f;
        UpdateWheel(); return true;
    }
    public void Restore(float value, bool controlling, AdvancedPlayerController driver)
    {
        if (player != null && player.AnimatedHelm == this && (!controlling || player != driver)) player.AnimatedHelm = null;
        rudder = value; player = driver; IsControlling = controlling;
        if (controlling && driver != null) driver.AnimatedHelm = this;
    }
    public void ValidateGrip()
    {
        if (IsControlling && (player == null || player.IsDead || player.IsFrozen || !InRange(player) || Time.time - lastGrip > .75f)) ReleaseControl();
    }
    void OnDisable() { Active.Remove(this); ReleaseControl(); }
    public void Simulate(PlayerCommand command, AdvancedPlayerController candidate, float dt)
    {
        ValidateGrip();
        if (!IsControlling && Time.time >= monkeyGripUntil) rudder = Mathf.MoveTowards(rudder, 0f, centeringSpeed * dt);
    }
    void UpdateWheel()
    {
        if (wheelMesh == null) return;
        if (fixedWheelCenter) wheelMesh.localPosition = wheelRestPosition;
        wheelMesh.localRotation = wheelRest * Quaternion.AngleAxis(-visualRudder * 360f * wheelTurnsToFullSteer, Vector3.forward);
    }
    void Update() { if (!Networked) Simulate(default, null, Time.deltaTime); }
    void LateUpdate()
    {
        visualRudder = Mathf.Lerp(visualRudder, rudder, 1f - Mathf.Exp(-22f * Time.deltaTime));
        UpdateWheel();
    }
}
