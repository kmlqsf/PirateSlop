using FishNet.Object;
using FishNet.Object.Prediction;
using FishNet.Object.Synchronizing;
using FishNet.Transporting;
using UnityEngine;
namespace PirateSlop.Networking
{
    public struct CaptainInput : IReplicateData
    {
        public PlayerCommand Command;
        uint tick;
        public uint GetTick() => tick;
        public void SetTick(uint value) => tick = value;
        public void Dispose() { }
    }
    public struct CaptainState : IReconcileData
    {
        public ShipState Ship;
        public PlayerState Player;
        public NetworkObject ActiveShip;
        public NetworkObject Platform;
        public Vector3 RelativePosition;
        public uint TeleportRevision;
        uint tick;
        public uint GetTick() => tick;
        public void SetTick(uint value) => tick = value;
        public void Dispose() { }
    }
    [DefaultExecutionOrder(-10)]
    public sealed partial class NetworkPlayer : NetworkBehaviour
    {
        static readonly System.Collections.Generic.List<NetworkPlayer> active = new();
        public static System.Collections.Generic.IReadOnlyList<NetworkPlayer> Active => active;
        void OnEnable() => active.Add(this);
        void OnDisable() { active.Remove(this); LagCompensation.Forget(this); }

        public readonly SyncVar<NetworkObject> ShipObject = new();
        public readonly SyncVar<int> ParticipantId = new();
        public readonly SyncVar<int> HomeShipId = new();
        public readonly SyncVar<int> TeamId = new();
        public readonly SyncVar<bool> IsBot = new();
        public readonly SyncVar<bool> Eliminated = new();
        public int BotNumber => IsBot.Value ? ParticipantId.Value : 0;
        BotActionExecutor botActions;
        public float NextBotRecovery { get; set; }
        public bool IsTrainingDummy { get; set; }
        public bool IsLoadTestParticipant { get; set; }
        Vector3 loadTestOrigin;
        public string BotStatus => !IsBot.Value ? "Human controlled" : botActions?.Status ?? "Ожидание задачи";
        AdvancedPlayerController motor;
        ShipDeckPassenger passenger;
        bool bound;
        CaptainState observerState;
        bool hasObserverState;
        public float ObservedClimbDirection { get; private set; }
        Vector3 visualLocalPosition;
        Rigidbody visualPlatform;
        Transform graphicsRoot;
        Vector3 renderedPosition;
        Rigidbody renderedPlatform;
        bool renderInitialized;
        PlayerCommand lastServerCommand;
        int missingServerInputs;
        Vector3 observerLocalPosition;
        NetworkObject observerPlatform;
        int autoTicks;
        int receivedSnapshots;
        float nextDiagnostic;
        public AdvancedPlayerController Motor => motor;
        public Vector3 RenderPosition => graphicsRoot != null ? graphicsRoot.position : transform.position;
        public ShipDeckPassenger Passenger => passenger;
        readonly SyncVar<bool> developerNoclip = new();
        public bool DeveloperNoclip => developerNoclip.Value;
        internal void SetDeveloperNoclip(bool enabled)
        {
            if (!IsServerInitialized) return;
            developerNoclip.Value = enabled && !motor.IsDead;
            motor.SetDeveloperNoclip(developerNoclip.Value);
        }
        NetworkShip resolvedShip;
        public NetworkShip Ship
        {
            get
            {
                if (ShipObject.Value != null)
                {
                    if (resolvedShip == null || resolvedShip.NetworkObject != ShipObject.Value)
                        resolvedShip = ShipObject.Value.GetComponent<NetworkShip>();
                    return resolvedShip;
                }
                if (resolvedShip != null) return resolvedShip;
                // A late observer can receive the player before its ship spawn.
                // FishNet resolves that initial object reference to null; it does
                // not resend an unchanged SyncVar after the ship becomes visible.
                if (ParticipantId.Value <= 0) return null;
                foreach (var candidate in NetworkShip.ActiveShips)
                    if (candidate != null && candidate.ParticipantId.Value == HomeShipId.Value) return resolvedShip = candidate;
                return null;
            }
        }
        NetworkShip ActiveShip
        {
            get
            {
                foreach (var candidate in NetworkShip.ActiveShips)
                    if (candidate != null && candidate.Helm != null && candidate.Helm.IsControlledBy(motor)) return candidate;
                return Ship;
            }
        }
        void Awake()
        {
            motor = GetComponent<AdvancedPlayerController>(); motor.ConfigureNetwork(false);
            developerNoclip.OnChange += (_, next, asServer) => motor.SetDeveloperNoclip(next);
            if (GetComponent<PlayerKickVisual>() == null) gameObject.AddComponent<PlayerKickVisual>();
            InitializeUpgradeEffects();
            if (GetComponent<GunnersEyeView>() == null) gameObject.AddComponent<GunnersEyeView>();
            passenger = GetComponent<ShipDeckPassenger>(); passenger.Networked = true;
            graphicsRoot = transform.Find("PlayerGraphics");
            if (GetComponent<CrewPresentation>() == null) gameObject.AddComponent<CrewPresentation>();
            if (GetComponent<BotDebugPanel>() == null) gameObject.AddComponent<BotDebugPanel>();
            if (GetComponent<FirstPersonFeedback>() == null) gameObject.AddComponent<FirstPersonFeedback>();
            if (GetComponent<RoguelikeUpgradeUI>() == null) gameObject.AddComponent<RoguelikeUpgradeUI>();
        }
        public override void OnStartNetwork()
        {
            DeveloperTeleportRevision = 0;
            TimeManager.OnTick += Tick;
            TimeManager.OnPostTick += PostTick;
            TryBind();
        }
        public override void OnStartClient()
        {
            GetComponent<PlayerAnimatorDriver>().ApplyAppearance(ParticipantId.Value);
            if (!string.IsNullOrEmpty(effectConfig.Value)) RoguelikeTuning.Receive(effectConfig.Value);
            motor.ConfigureNetwork(IsOwner && !SessionController.Instance.Automated);
            if (IsOwner)
            {
                SessionController.Instance.PlayerReady(this);
            }
            StartVoice();
            TryBind();
        }
        public override void OnStartServer()
        {
            if (!voicePlayers.Contains(this)) voicePlayers.Add(this);
            if (IsLoadTestParticipant)
            {
                loadTestOrigin = Ship != null ? Ship.transform.InverseTransformPoint(transform.position) : Vector3.zero;
                return;
            }
            if (IsBot.Value) SessionController.Instance.RegisterBotDiagnostics(this);
            if (IsBot.Value) botActions = new BotActionExecutor(this);
            if (IsBot.Value)
            {
                var cc = GetComponent<CharacterController>();
                if (cc != null && SessionController.Instance != null)
                {
                    foreach (var other in SessionController.Instance.AllPlayers)
                    {
                        if (other != null && other != this && other.IsBot.Value)
                        {
                            var otherCc = other.GetComponent<CharacterController>();
                            if (otherCc != null) Physics.IgnoreCollision(cc, otherCc, true);
                        }
                    }
                }
            }
        }
        public override void OnStopNetwork()
        {
            foreach (var ship in NetworkShip.ActiveShips)
                if (ship != null) ship.GetComponent<SailSystem>()?.ReleasePlayer(motor);
            StopVoice();
            TargetMarks = System.Array.Empty<TargetMarkState>();
            ReleaseServerInteractions();
            TimeManager.OnTick -= Tick; TimeManager.OnPostTick -= PostTick;
            var active = ActiveShip;
            if (active != null && active.Helm != null && active.Helm.IsControlledBy(motor)) active.Helm.ReleaseControl();
        }
        public void ReleaseServerInteractions()
        {
            if (!IsServerInitialized) return;
            botActions?.Cancel("Освобождение взаимодействий персонажа");
            foreach (var ship in NetworkShip.ActiveShips)
            {
                if (ship == null) continue;
                if (ship.Helm != null && ship.Helm.IsControlledBy(motor)) ship.Helm.ReleaseControl();
                ship.GetComponent<SailSystem>()?.ReleasePlayer(motor);
            }
            if (motor.ActiveCannon != null && motor.ActiveCannon.Operator == motor) motor.ActiveCannon.ReleaseControl();
            var inventory = GetComponent<NetworkWeapon>();
            inventory?.CancelLootWork();
            if (inventory != null && inventory.CarriedLoot != null) inventory.CarriedLoot.Drop();
            motor.SetLocomotionLocked(false);
        }
        bool TryBind()
        {
            if (bound) return true;
            if (Ship == null) return true;
            passenger.Attach(Ship.Body); bound = true; return true;
        }
        void Tick()
        {
            using var timing = PirateSlop.Performance.PerformanceCpuTimings.Measure(PirateSlop.Performance.PerformanceCpuSection.PlayerTick);
            // State-forwarding may invoke prediction on observers.  Only the owner
            // and the server are allowed to simulate this player.
            if (!IsOwner && !IsServerInitialized) return;
            if (!TryBind()) return;
            if (IsServerInitialized && developerNoclip.Value && motor.IsDead) SetDeveloperNoclip(false);
            if (IsTrainingDummy && IsServerInitialized)
            {
                SimulateCommand(IsLoadTestParticipant ? LoadTestCommand() : new PlayerCommand { Yaw = motor.transform.eulerAngles.y });
                return;
            }
            if (IsBot.Value)
            {
                if (IsServerInitialized)
                {
                    if (!motor.IsDead) passenger.Carry();
                    Physics.SyncTransforms();
                    SimulateCommand(botActions != null ? botActions.Tick((float)TimeManager.TickDelta) : new PlayerCommand { Yaw = motor.transform.eulerAngles.y }, true);
                }
                return;
            }
            var input = default(CaptainInput);
            if (IsOwner)
            {
                input.Command = motor.ConsumeCommand();
                if (SessionController.Instance.Automated) input.Command = AutomatedCommand();
            }
            Move(input);
        }
        PlayerCommand LoadTestCommand()
        {
            var command = new PlayerCommand { Yaw = motor.transform.eulerAngles.y };
            var session = SessionController.Instance;
            var platform = Ship;
            if (session == null || !session.LoadTestMoving || platform == null || motor.IsDead || motor.IsSwimming) return command;
            if (session.PerformanceBenchmarkActive && !session.BenchmarkMotionEnabled) return command;
            float time = (session.PerformanceBenchmarkActive ? session.BenchmarkSimulationTime : (float)TimeManager.Tick * (float)TimeManager.TickDelta) + ParticipantId.Value * 1.7f;
            Vector3 target = loadTestOrigin + new Vector3(Mathf.Sin(time * .7f) * .55f, 0f, Mathf.Cos(time * .7f) * .55f);
            Vector3 local = platform.transform.InverseTransformPoint(transform.position);
            Vector3 direction = target - local;
            command.Yaw = platform.transform.eulerAngles.y;
            command.Move = Vector2.ClampMagnitude(new Vector2(direction.x, direction.z), .3f);
            command.Crouch = Mathf.Repeat(time, 18f) < 3f;
            if (session.BenchmarkCombatActive) session.AimCombatParticipant(this, ref command);
            return command;
        }
        PlayerCommand AutomatedCommand()
        {
            autoTicks++;
            var result = new PlayerCommand { Yaw = motor.transform.eulerAngles.y };
            // Approach only when necessary; authored ship spawns may be on either side of the helm.
            if (autoTicks < 30 && Ship != null && !Ship.Helm.InRange(motor))
            {
                Vector3 toward = Ship.Helm.transform.position - motor.transform.position;
                toward.y = 0;
                Vector3 local = motor.transform.InverseTransformDirection(toward.normalized);
                result.Move = new Vector2(local.x, local.z);
            }
            result.Use = result.Climb = autoTicks >= 30 && autoTicks % 30 == 0 && !motor.LocomotionLocked;
            if (autoTicks > 30) result.Move = new Vector2(Mathf.Sin(autoTicks / 180f) * .35f, autoTicks < 150 ? 1 : 0);
            return result;
        }
        void PostTick()
        {
            using var timing = PirateSlop.Performance.PerformanceCpuTimings.Measure(PirateSlop.Performance.PerformanceCpuSection.PlayerPublish);
            PublishTargetMarks();
            if (!TryBind()) return;
            if (!IsBot.Value && (IsOwner || IsServerInitialized)) CreateReconcile();
            if (IsServerInitialized) { SendObserverState(BuildState()); if (!motor.IsDead) LagCompensation.Record(this, Time.timeAsDouble); }
        }
        [Replicate]
        void Move(CaptainInput input, ReplicateState state = ReplicateState.Invalid, Channel channel = Channel.Unreliable)
        {
            if (!IsOwner && !IsServerInitialized) return;
            if (!TryBind()) return;
            if (motor.IsDead) return;
            var command = input.Command;
            if (!command.IsValid) command = default;
            // Only extrapolate live server input for a bounded interval. Prediction replay
            // must use its own historical command, not a cache from a later tick.
            if (IsServerInitialized && !state.ContainsReplayed())
            {
                if (state.ContainsCreated()) { lastServerCommand = command; missingServerInputs = 0; }
                else
                {
                    missingServerInputs++;
                    command = missingServerInputs <= 3 ? lastServerCommand : new PlayerCommand { Yaw = motor.transform.eulerAngles.y };
                }
            }
            if (!state.ContainsCreated())
            {
                command.Jump = command.Slide = command.Use = command.Climb = command.Release = false;
            }
            SimulateCommand(command);
        }
        void SimulateCommand(PlayerCommand command, bool carried = false)
        {
            if (motor.IsDead) return;
            float dt = (float)TimeManager.TickDelta;
            using (PirateSlop.Performance.PerformanceCpuTimings.Measure(PirateSlop.Performance.PerformanceCpuSection.PlayerCarry))
                if (!carried) passenger.Carry();
            using (PirateSlop.Performance.PerformanceCpuTimings.Measure(PirateSlop.Performance.PerformanceCpuSection.PlayerSyncTransforms)) Physics.SyncTransforms();
            using (PirateSlop.Performance.PerformanceCpuTimings.Measure(PirateSlop.Performance.PerformanceCpuSection.PlayerMotor)) motor.Simulate(command, dt);
            using (PirateSlop.Performance.PerformanceCpuTimings.Measure(PirateSlop.Performance.PerformanceCpuSection.PlayerSupport)) passenger.Detect();
            CaptureVisualAnchor();
            float homeHeight = Ship != null ? Ship.transform.position.y : GetComponent<CombatHealth>().SpawnPosition.y;
            if (!IsBot.Value && !motor.DeveloperNoclip && !motor.IsSwimming && motor.transform.position.y < homeHeight - 30) ReturnHome();
        }
        public override void CreateReconcile()
        {
            Reconcile(BuildState());
        }
        CaptainState BuildState()
        {
            var activeShip = ActiveShip ?? Ship;
            var state = new CaptainState { Ship = activeShip != null ? activeShip.Motor.Capture() : default, Player = motor.Capture(), ActiveShip = activeShip != null ? activeShip.NetworkObject : null, TeleportRevision = DeveloperTeleportRevision };
            if (passenger.Support != null)
            {
                state.Platform = passenger.PlatformObject;
                state.RelativePosition = passenger.Support.transform.InverseTransformPoint(motor.transform.position);
            }
            return state;
        }
        [ObserversRpc(BufferLast = true, ExcludeOwner = true, RunLocally = true)]
        void SendObserverState(CaptainState state)
        {
            // The server already owns the authoritative transforms; the owning
            // client receives prediction reconciliation instead.
            if (IsOwner || IsServerInitialized || state.TeleportRevision < DeveloperTeleportRevision) return;
            if (state.TeleportRevision > DeveloperTeleportRevision) ApplyDeveloperTeleport(state.Player, state.Platform, state.TeleportRevision);
            if (state.Player.Climbing && hasObserverState && observerState.Player.Climbing && state.Platform == observerState.Platform)
            {
                float dy = state.Platform != null ? state.RelativePosition.y - observerState.RelativePosition.y : state.Player.Position.y - observerState.Player.Position.y;
                if (Mathf.Abs(dy) > .002f) ObservedClimbDirection = Mathf.Sign(dy);
            }
            else ObservedClimbDirection = 1f;
            observerState = state;
            hasObserverState = true;
            receivedSnapshots++;
        }
        void Update()
        {
            UpdateSeagullMarkInput();
            TickIdentity();
            TickUpgradeEffects();
            UpdateKick();
            if (DeveloperMenu.NetworkDiagnosticsRequested && Time.unscaledTime >= nextDiagnostic)
            {
                nextDiagnostic = Time.unscaledTime + 2f;
                var graphics = transform.Find("PlayerGraphics");
                Debug.Log($"NET_VISUAL participant={ParticipantId.Value} position={(graphics == null ? transform.position : graphics.position):F3} forwarding={NetworkObject.EnableStateForwarding}");
                Debug.Log($"NET_STATE participant={ParticipantId.Value} owner={IsOwner} server={IsServerInitialized} bound={bound} received={receivedSnapshots} player={transform.position:F3} ship={(Ship == null ? Vector3.zero : Ship.transform.position):F3} targetPlayer={observerState.Player.Position:F3} targetShip={observerState.Ship.Position:F3}");
            }
            if (!hasObserverState || IsOwner || IsServerInitialized || motor.IsDead) return;
            motor.ApplyAnimationState(observerState.Player);
            float blend = 1f - Mathf.Exp(-16f * Time.deltaTime);
            var activeShip = observerState.ActiveShip == null ? Ship : observerState.ActiveShip.GetComponent<NetworkShip>();
            // NetworkShip is the only writer of ship state on every client.
            var position = observerState.Player.Position;
            if (observerState.Platform != null)
            {
                var platform = ResolvePlatform(observerState.Platform);
                if (observerPlatform != observerState.Platform)
                {
                    observerPlatform = observerState.Platform;
                    observerLocalPosition = observerState.RelativePosition;
                }
                observerLocalPosition = Vector3.Lerp(observerLocalPosition, observerState.RelativePosition, blend);
                if (platform != null) position = platform.transform.TransformPoint(observerLocalPosition);
                passenger.Attach(platform);
                motor.ApplyRemoteState(position, observerState.Player.Yaw, 1f);
            }
            else
            {
                observerPlatform = null;
                passenger.Attach(null);
                motor.ApplyRemoteState(position, observerState.Player.Yaw, blend);
            }
            CaptureVisualAnchor();
        }
        void CaptureVisualAnchor()
        {
            visualPlatform = passenger.PresentationSupport;
            var grapple = GetComponent<NetworkWeapon>();
            if (visualPlatform == null && grapple != null && grapple.GrappleActive)
                visualPlatform = grapple.GrappleBody;
            if (visualPlatform != null) visualLocalPosition = visualPlatform.transform.InverseTransformPoint(motor.transform.position);
        }
        void LateUpdate()
        {
            // Keep a render position independent of the controller and FishNet's graphical
            // transform writes. Tick/reconcile/replay may move the controller several times
            // in one frame; only the final target is consumed here.
            if (graphicsRoot == null) return;
            Vector3 target = visualPlatform != null ? visualLocalPosition : motor.transform.position;
            if (!renderInitialized)
            {
                renderedPosition = target; renderedPlatform = visualPlatform; renderInitialized = true;
            }
            else if (renderedPlatform != visualPlatform)
            {
                Vector3 world = renderedPlatform != null ? renderedPlatform.transform.TransformPoint(renderedPosition) : renderedPosition;
                renderedPosition = visualPlatform != null ? visualPlatform.transform.InverseTransformPoint(world) : world;
                renderedPlatform = visualPlatform;
            }
            if ((renderedPosition - target).sqrMagnitude > 16f) renderedPosition = target;
            else renderedPosition = Vector3.Lerp(renderedPosition, target, 1f - Mathf.Exp(-22f * Time.deltaTime));
            graphicsRoot.position = visualPlatform != null ? visualPlatform.transform.TransformPoint(renderedPosition) : renderedPosition;
            graphicsRoot.rotation = motor.transform.rotation;
        }
        [Reconcile]
        void Reconcile(CaptainState state, Channel channel = Channel.Unreliable)
        {
            if (motor.IsDead) return;
            if (state.TeleportRevision < DeveloperTeleportRevision) return;
            if (state.TeleportRevision > DeveloperTeleportRevision) { ApplyDeveloperTeleport(state.Player, state.Platform, state.TeleportRevision); return; }
            // Observers are driven exclusively by snapshots, never prediction replay.
            if (!IsOwner && !IsServerInitialized) return;
            if (!TryBind()) return;
            var activeShip = state.ActiveShip == null ? Ship : state.ActiveShip.GetComponent<NetworkShip>();
            // Player reconciliation must never rewind a shared ship.
            var platform = ResolvePlatform(state.Platform);
            if (platform != null) state.Player.Position = platform.transform.TransformPoint(state.RelativePosition);
            motor.Restore(state.Player);
            passenger.Attach(platform);
            CaptureVisualAnchor();
            Physics.SyncTransforms();
        }
        static Rigidbody ResolvePlatform(NetworkObject platform)
        {
            if (platform == null) return null;
            var chest = platform.GetComponent<NetworkLootChest>();
            return chest != null && chest.Kind == SeaLootKind.Raft ? chest.RaftBody : platform.GetComponent<Rigidbody>();
        }
        public void ReturnHome()
        {
            if (motor.IsDead) return;
            renderInitialized = false;
            var active = ActiveShip;
            if (active != null && active.Helm.IsControlledBy(motor)) active.Helm.ReleaseControl();
            var health = GetComponent<CombatHealth>();
            var state = new PlayerState { Position = Ship != null ? Ship.transform.TransformPoint(SessionController.Instance.Config.PlayerLocalSpawn) : health.SpawnPosition, Yaw = Ship != null ? Ship.transform.eulerAngles.y : health.SpawnYaw };
            motor.Restore(state); passenger.Attach(Ship != null ? Ship.Body : null);
        }
        public void Teleport(PlayerState state)
        {
            motor.Restore(state);
            motor.ConsumeCommand();
            passenger.Attach(null);
            lastServerCommand = default; missingServerInputs = 0;
            hasObserverState = false; observerPlatform = null;
            renderInitialized = false;
            CaptureVisualAnchor();
        }
    }
}
