using UnityEngine;
using PirateSlop.Networking;
namespace PirateSlop
{
    public sealed class SimpleCannon : MonoBehaviour
    {
        static readonly System.Collections.Generic.List<SimpleCannon> active = new();
        public static System.Collections.Generic.IReadOnlyList<SimpleCannon> Active => active;
        void OnEnable() => active.Add(this);

        public Transform Muzzle;
        [SerializeField] Cannonball cannonballPrefab;
#if UNITY_EDITOR || PIRATESLOP_UPPER_DESTRUCTION_V2
        public Cannonball ProjectilePrefab => cannonballPrefab;
#endif
        [SerializeField] GameObject fusePrefab;
        public bool IsMortar;
        public bool AcceptsAmmo(InventoryItem ammo) => CannonAmmo.IsBall(ammo);
        public float LaunchSpeed = 30f;
        public float MortarRangeMultiplier = 2f;
        public float LoadSeconds => IsMortar ? 8f : .45f;
        public float ReloadSeconds => IsMortar ? 24f : 6f;
        public Transform BarrelPivot, Breech;
        public Transform TraversePivot;
        public float MinElevation = -10f, MaxElevation = 25f;
        public float Elevation { get; private set; } = 3f;
        public float MaxTraverse = 15f;
        public bool FullTraverse => IsMortar && MaxTraverse >= 180f;
        public float ClampTraverse(float value) => FullTraverse ? Mathf.Repeat(value + 180f, 360f) - 180f : Mathf.Clamp(value, -MaxTraverse, MaxTraverse);
        public float Traverse { get; private set; }
        public AdvancedPlayerController Operator { get; private set; }
        float lastControl;
        public float LastHumanControlTime { get; private set; } = -1000f;
        Quaternion barrelRest, traverseRest;
        AdvancedPlayerController grip;
        float lastGrip;
        public NetworkCannon Network { get; set; }
        public CannonballCrate Crate { get; set; }
        public int Index { get; set; }
#if UNITY_EDITOR || PIRATESLOP_UPPER_DESTRUCTION_V2
        public PirateSlop.Experimental.UpperDestructionV2 UpperController { get; set; }
        public bool UpperDisabled => UpperController != null && UpperController.WeaponDisabled(Index);
        public void CancelUpperFire()
        {
            ignitionTime = visibleFuse = -1f;
            firingPlayer = null; IsFireQueued = false;
            ShowFuse(-1f); ReleaseControl();
            Network?.NotifyUpperCancelled(Index);
        }
#endif
        public const float LoadRadius = 3f;
        public Vector3 ShotPosition => Muzzle.position + Muzzle.forward * .35f;
        public Vector3 ShotVelocity => UpgradeShotVelocity(Operator != null ? Operator.GetComponent<NetworkPlayer>() : null);
        public Vector3 UpgradeShotVelocity(NetworkPlayer player, float angle = 0f)
        {
            float multiplier = player != null && player.HasUpgrade(UpgradeEffect.LongRangeCharge) ? RoguelikeTuning.Current.cannonSpeedMultiplier : 1f;
            Vector3 forward = Quaternion.AngleAxis(angle, transform.up) * Muzzle.forward;
            float speed = LaunchSpeed * 1.15f * multiplier;
            if (IsMortar && MortarRangeMultiplier > 1f)
            {
                float water = OceanSurface.Instance != null ? OceanSurface.Instance.Height(ShotPosition) : 0f;
                float height = Mathf.Max(.01f, ShotPosition.y - water - ProjectileRadius);
                float target = MortarRange(speed, forward.y, height) * MortarRangeMultiplier;
                float low = speed, high = speed * MortarRangeMultiplier;
                for (int i = 0; i < 12; i++)
                {
                    float middle = (low + high) * .5f;
                    if (MortarRange(middle, forward.y, height) < target) low = middle; else high = middle;
                }
                speed = (low + high) * .5f;
            }
            return forward * speed + GetComponentInParent<ShipController>().CannonPointVelocity(Muzzle.position);
        }
        static float MortarRange(float speed, float vertical, float height)
        {
            float dt = Mathf.Max(.005f, Time.fixedDeltaTime), decay = Mathf.Exp(-.015f * dt);
            float vx = speed * Mathf.Sqrt(Mathf.Max(0f, 1f - vertical * vertical)), vy = speed * vertical;
            float x = 0f, y = height;
            for (float time = 0f; time < 20f; time += dt)
            {
                float nextX = vx * decay, nextY = (vy + Physics.gravity.y * dt) * decay;
                float dx = (vx + nextX) * (.5f * dt), dy = (vy + nextY) * (.5f * dt);
                if (y + dy <= 0f) return x + dx * Mathf.Clamp01(y / -dy);
                x += dx; y += dy; vx = nextX; vy = nextY;
            }
            return x;
        }
        Cannonball loaded;
        float loadStarted = -1f;
        Vector3 loadStart;
        public float ProjectileRadius => supply != null ? supply.GetComponent<SphereCollider>().radius * Mathf.Max(supply.transform.lossyScale.x, supply.transform.lossyScale.y, supply.transform.lossyScale.z) : .12f;
        public bool IsLoading => loadStarted >= 0f;
        public float LoadProgress => IsLoading ? Mathf.Clamp01((Time.time - loadStarted) / LoadSeconds) : IsLoaded ? 1f : 0f;
        public bool RemoteOccupied { get; set; }
        public string StatusLabel => IsIgnited ? "ФИТИЛЬ ГОРИТ" : IsLoading ? "ЗАРЯЖАЕТСЯ" : Network != null && Network.HasBoarding(Index) ? "ТРОС ЗАКРЕПЛЁН" : CooldownRemaining > 0f ? "ПОДГОТОВКА " + CooldownRemaining.ToString("F1") + " с" : IsLoaded ? "ГОТОВА К ВЫСТРЕЛУ" : "НЕ ЗАРЯЖЕНА";
        public void SetLoadOrigin(Vector3 world)
        {
            if (!IsLoading || loaded == null) return;
            loadStart = Muzzle.InverseTransformPoint(world);
            loaded.transform.localPosition = loadStart;
        }

        public bool AtMuzzle(Vector3 point)
        {
            if (Muzzle == null) return false;
            Vector3 offset = point - Muzzle.position;
            float depth = Vector3.Dot(offset, Muzzle.forward);
            return depth >= -.12f && depth <= .85f && (offset - depth * Muzzle.forward).sqrMagnitude <= .42f * .42f;
        }

        public bool CanLoadFrom(Vector3 point)
        {
            if (Muzzle == null || Vector3.Distance(point, Muzzle.position) > LoadRadius) return false;
            Vector3 delta = Muzzle.position - point;
            foreach (var hit in PirateSlop.PhysicsQuery.RaycastAll(point, delta.normalized, delta.magnitude, ~0, QueryTriggerInteraction.Ignore))
                if (!hit.transform.IsChildOf(transform) && hit.collider.GetComponentInParent<Cannonball>() == null && hit.collider.GetComponentInParent<AdvancedPlayerController>() == null) return false;
            return true;
        }
        GameObject firingPlayer;
        Cannonball supply;
        Rigidbody supplyPlatform;
        Vector3 supplyPosition;
        Quaternion supplyRotation;
        float nextFireTime;
        float remoteCooldown = -1f;
        public float CooldownRemaining => Mathf.Max(0f, nextFireTime - Time.time);
        public void ShowCooldown(float remaining)
        {
            if (remoteCooldown == remaining) return;
            remoteCooldown = remaining;
            nextFireTime = Time.time + Mathf.Max(0f, remaining);
        }
        public string Readiness => !IsLoaded ? "Empty" : IsLoading ? "Loading" : IsIgnited ? "Fuse burning" : Network != null && Network.HasBoarding(Index) ? "Boarding line attached" : Time.time < nextFireTime ? "Cooldown " + (nextFireTime - Time.time).ToString("F1") + "s" : "Ready";
        public bool IsFireQueued { get; private set; }
        public void ShowFireQueued(bool value) { IsFireQueued = value; }
        [SerializeField] float fuseDuration = 1.4f;
        public float FuseSeconds => fuseDuration;
        float ignitionTime = -1f;
        float visibleFuse = -1f;
        AudioSource fuseAudio;
        LineRenderer fuse;
        Transform ember;
        ParticleSystem sparks;
        Light fuseLight;
        Material ropeMaterial, emberMaterial;
        Vector3 fuseBase, fuseTip;
        public bool IsIgnited => ignitionTime >= 0f || visibleFuse >= 0f;
        public float FuseProgress => ignitionTime < 0f ? 0f : Mathf.Clamp01((Time.time - ignitionTime) / Mathf.Max(.1f, fuseDuration));
        void Awake() { if (BarrelPivot != null) barrelRest = BarrelPivot.localRotation; if (TraversePivot != null) traverseRest = TraversePivot.localRotation; }
        public bool InBreechRange(AdvancedPlayerController player) => player != null && !player.IsDead && !player.IsFrozen && BarrelPivot != null && Vector3.Distance(player.transform.position + Vector3.up, BarrelPivot.position) <= 4f;
        public void SetElevation(float value)
        {
            Elevation = Mathf.Clamp(value, MinElevation, MaxElevation);
            if (TraversePivot != null)
            {
                TraversePivot.localRotation = Quaternion.AngleAxis(Traverse, TraversePivot.parent.InverseTransformDirection(transform.up)) * traverseRest;
                if (BarrelPivot != null) BarrelPivot.localRotation = Quaternion.AngleAxis(3f - Elevation, Vector3.right) * barrelRest;
                return;
            }
            if (BarrelPivot != null) BarrelPivot.localRotation = Quaternion.AngleAxis(Traverse, BarrelPivot.parent.InverseTransformDirection(transform.up)) * Quaternion.AngleAxis(3f - Elevation, BarrelPivot.parent.InverseTransformDirection(transform.right)) * barrelRest;
        }
        public void SetAim(float elevation, float traverse)
        {
            Traverse = ClampTraverse(traverse);
            SetElevation(elevation);
        }
        public bool TakeControl(AdvancedPlayerController player)
        {
#if UNITY_EDITOR || PIRATESLOP_UPPER_DESTRUCTION_V2
            if (UpperDisabled) return false;
#endif
            if (InBreechRange(player) && !player.IsSwimming && !player.IsClimbing && !player.IsKnockedBack && !player.LocomotionLocked && Operator != null && Operator != player)
            {
                var incoming = player.GetComponent<NetworkPlayer>();
                var current = Operator.GetComponent<NetworkPlayer>();
                if (incoming != null && incoming.IsServerInitialized && !incoming.IsBot.Value && current != null && current.IsBot.Value && incoming.TeamId.Value == current.TeamId.Value) ReleaseControl();
            }
            if (!InBreechRange(player) || player.IsSwimming || player.IsClimbing || player.IsKnockedBack ||
                (player.LocomotionLocked && player.ActiveCannon != this) || (Operator != null && Operator != player)) return false;
            Operator = player;
            var controllerPlayer = player.GetComponent<NetworkPlayer>();
            if (controllerPlayer == null || !controllerPlayer.IsBot.Value) LastHumanControlTime = Time.time;
            player.ActiveCannon = this;
            lastControl = Time.time;
            return true;
        }
        public bool Aim(AdvancedPlayerController player, float elevation, float traverse)
        {
            if (Operator != player || !float.IsFinite(elevation) || !float.IsFinite(traverse) || !TakeControl(player)) return false;
            SetAim(elevation, traverse);
            return true;
        }
        public void ReleaseControl()
        {
            IsFireQueued = false;
            var previous = Operator;
            Operator = null;
            if (previous != null && previous.ActiveCannon == this) previous.ActiveCannon = null;
            if (previous != null && Network != null && Network.IsServerInitialized) Network.NotifyControlEnded(previous);
        }
        public bool DragBreech(AdvancedPlayerController player, float degrees, bool holding)
        {
#if UNITY_EDITOR || PIRATESLOP_UPPER_DESTRUCTION_V2
            if (UpperDisabled) return false;
#endif
            if (Operator != null) return false;
            if (grip != null && (!InBreechRange(grip) || Time.time - lastGrip > .75f)) grip = null;
            if (!holding) { if (grip == player) grip = null; return false; }
            if (!float.IsFinite(degrees) || !InBreechRange(player) || (grip != null && grip != player)) return false;
            grip = player; lastGrip = Time.time;
            SetElevation(Elevation + Mathf.Clamp(degrees, -15f, 15f)); return true;
        }
        void Start()
        {
            if (supply != null) return;
            var ship = GetComponentInParent<ShipController>();
            if (ship != null) InitializeSupply(ship.GetComponentInChildren<Cannonball>(true));
        }
        public void InitializeSupply(Cannonball ball)
        {
            if (supply != null || ball == null) return;
            supply = ball; supplyPlatform = GetComponentInParent<Rigidbody>();
            var anchor = Crate != null ? Crate.SpawnPoint : ball.transform;
            supplyPosition = supplyPlatform.transform.InverseTransformPoint(anchor.position);
            supplyRotation = Quaternion.Inverse(supplyPlatform.rotation) * anchor.rotation;
        }
        public void ResetSupply()
        {
            if (loaded != null && loaded != supply) Destroy(loaded.gameObject);
            loaded = null; loadStarted = -1f; firingPlayer = null; ignitionTime = -1f; IsFireQueued = false; ShowFuse(-1f);
            if (Crate != null) return;
            if (supply == null) return;
            supply.Loaded = supply.Held = false;
            supply.Body.isKinematic = true;
            supply.transform.SetParent(supplyPlatform.transform, false);
            supply.transform.localPosition = supplyPosition; supply.transform.localRotation = supplyRotation;
            supply.GetComponent<Collider>().enabled = true;
            supply.AttachToPlatform(supplyPlatform); supply.gameObject.SetActive(true);
        }
        public void SpawnShot(Vector3 position, Vector3 velocity, bool authoritative, InventoryItem ammo = InventoryItem.Cannonball, int boardingShot = 0)
        {
            var prefabToUse = cannonballPrefab != null ? cannonballPrefab : supply;
            if (prefabToUse == null) return;
            GameAudio.Play(SoundCue.Cannon, position);
            CombatVfx.Fire(Muzzle.position, velocity.normalized, true);
            if (ammo == InventoryItem.BoardingHook)
            {
                var flight = new GameObject("BoardingHarpoonPair");
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(flight, gameObject.scene);
                flight.AddComponent<BoardingShotFlight>().Initialize(this, position, velocity, authoritative, boardingShot);
                return;
            }
            var shot = Instantiate(prefabToUse, position, Quaternion.identity);
            shot.Ammo = ammo;
            shot.name = "FiredCannonball"; shot.Network = null; shot.Loaded = shot.Held = false;
            shot.gameObject.SetActive(true);
            shot.RefreshVisual();
            shot.transform.SetParent(null, true);
            shot.AttachToPlatform(null);
            var col = shot.GetComponent<Collider>();
            if (col != null) col.enabled = false;
            shot.Body.isKinematic = true; shot.Body.useGravity = false;
            var projectile = shot.GetComponent<CannonShotDamage>();
            if (projectile == null) projectile = shot.gameObject.AddComponent<CannonShotDamage>();
            projectile.Authoritative = authoritative; projectile.Source = GetComponentInParent<ShipController>().transform;
            projectile.Velocity = velocity; projectile.Ammo = ammo;
            projectile.SourceCannonIndex = Index; projectile.MortarShot = IsMortar;
            projectile.Attacker = authoritative ? firingPlayer : null;
            projectile.Radius = shot.GetComponent<SphereCollider>().radius * Mathf.Max(shot.transform.lossyScale.x, shot.transform.lossyScale.y, shot.transform.lossyScale.z);
            var trail = shot.GetComponent<TrailRenderer>();
            if (trail != null) trail.enabled = false;

        }
        public bool IsLoaded => loaded != null;
        public InventoryItem LoadedAmmo => loaded != null ? loaded.Ammo : InventoryItem.Cannonball;
        public bool LoadAmmo(InventoryItem ammo)
        {
            if (IsLoaded || supply == null || !AcceptsAmmo(ammo)) return false;
            var round = Instantiate(supply, Muzzle.position, Muzzle.rotation);
            round.Network = null; round.Loaded = round.Held = false; round.Ammo = ammo;
            if (TryLoad(round)) return true;
            Destroy(round.gameObject);
            return false;
        }
        public bool TryLoad(Cannonball ball)
        {
            if (IsLoaded || ball == null || ball.Loaded || !AcceptsAmmo(ball.Ammo) || !CanLoadFrom(ball.transform.position)) return false;
            loaded = ball; ball.Loaded = true; ball.Held = false; ball.GetComponent<Collider>().enabled = false;
            ball.Body.isKinematic = true;
            ball.AttachToPlatform(GetComponentInParent<Rigidbody>());
            ball.transform.SetParent(Muzzle, true);
            loadStart = ball.transform.localPosition;
            if (loadStart.magnitude < .35f) loadStart = Vector3.forward * .6f;
            ball.transform.localPosition = loadStart;
            loadStarted = Time.time;
            ball.RefreshVisual();
            ball.gameObject.SetActive(true);
            return true;
        }
        public void Fire(GameObject attacker = null)
        {
#if UNITY_EDITOR || PIRATESLOP_UPPER_DESTRUCTION_V2
            if (UpperDisabled) { CancelUpperFire(); return; }
#endif
            if (Network != null && Network.HasBoarding(Index)) return;
            if (Network != null && Network.IsClientInitialized && !Network.IsServerInitialized) { Network.RequestFire(Index); return; }
            if (!IsLoaded || IsIgnited) return;
            firingPlayer = attacker;
            if (IsLoading || Time.time < nextFireTime) { IsFireQueued = true; return; }
            IsFireQueued = false;
            ignitionTime = Time.time;
            ShowFuse(0f);
            if (Network != null && Network.IsServerInitialized) Network.NotifyIgnited(Index);
        }
        void Update()
        {
#if UNITY_EDITOR || PIRATESLOP_UPPER_DESTRUCTION_V2
            if (UpperDisabled && (IsIgnited || IsFireQueued || Operator != null)) CancelUpperFire();
#endif
            if (Operator != null && (!gameObject.activeInHierarchy || !InBreechRange(Operator) || Operator.IsSwimming || Operator.IsClimbing || Operator.IsKnockedBack || Time.time - lastControl > 2f)) ReleaseControl();
            if (IsLoading && loaded != null)
            {
                float t = Mathf.Clamp01((Time.time - loadStarted) / LoadSeconds);
                float approach = Mathf.SmoothStep(0f, 1f, t);
                Vector3 lip = Vector3.forward * .23f;
                loaded.transform.localPosition = Vector3.Lerp(Vector3.Lerp(loadStart, lip, approach),
                    Vector3.Lerp(lip, Vector3.back * .5f, approach), approach);
#if UNITY_EDITOR || PIRATESLOP_UPPER_DESTRUCTION_V2
                if (UpperController != null) loaded.transform.position = Vector3.Lerp(loaded.transform.position, UpperController.WeaponVisualPoint(Index, loaded.transform.position), approach);
#endif
                if (t >= 1f)
                {
                    loaded.gameObject.SetActive(false);
                    loadStarted = -1f;
                    GameAudio.Play(SoundCue.Load, Muzzle.position);
                }
            }
            if (IsFireQueued && (Network == null || Network.IsServerInitialized))
            {
                if (!IsLoaded || (Network != null && (Operator == null || firingPlayer != Operator.gameObject || !InBreechRange(Operator)))) IsFireQueued = false;
                else if (!IsLoading && Time.time >= nextFireTime) Fire(firingPlayer);
            }
            if (ignitionTime >= 0f && (Network == null || Network.IsServerInitialized))
            {
                ShowFuse(FuseProgress);
                if (FuseProgress >= 1f) Shoot();
            }
        }
        void Shoot()
        {
            ignitionTime = -1f;
            ShowFuse(-1f);
            if (!IsLoaded) return;
            nextFireTime = Time.time + ReloadSeconds;
            InitializeSupply(loaded);
            Vector3 position = ShotPosition;
            var shooter = firingPlayer != null ? firingPlayer.GetComponent<NetworkPlayer>() : null;
            bool split = shooter != null && shooter.HasUpgrade(UpgradeEffect.SplitVolley) && loaded.Ammo != InventoryItem.BoardingHook;
            Vector3 velocity = UpgradeShotVelocity(shooter, split ? -RoguelikeTuning.Current.splitAngle : 0f);
            Vector3 secondVelocity = split ? UpgradeShotVelocity(shooter, RoguelikeTuning.Current.splitAngle) : Vector3.zero;
            var ammo = loaded.Ammo;
            int boardingShot = ammo == InventoryItem.BoardingHook && Network != null ? Network.BeginBoardingShot(Index) : 0;
            SpawnShot(position, velocity, true, ammo, boardingShot);
            if (split) SpawnShot(position, secondVelocity, true, ammo);
            var motor=GetComponentInParent<ShipController>();
            motor.ApplyCannonImpulse(Muzzle.position,-Muzzle.forward,4.95f);
            GetComponent<CannonCarriage>()?.Recoil();
            ResetSupply();
            if (Network != null && Network.IsServerInitialized)
            {
                Network.NotifyFired(Index, position, velocity, ammo, boardingShot);
                if (split) Network.NotifyFired(Index, position, secondVelocity, ammo);
            }
        }
        void CreateFuse()
        {
            if (fuse != null || BarrelPivot == null) return;
            GameObject root;
            if (fusePrefab != null)
            {
                root = Instantiate(fusePrefab, BarrelPivot);
                root.transform.localPosition = Vector3.zero;
                root.transform.localRotation = Quaternion.identity;
                fuse = root.GetComponent<LineRenderer>();
                var emberTransform = root.transform.Find("FuseEmber");
                if (emberTransform != null) ember = emberTransform;
                fuseLight = root.GetComponentInChildren<Light>();
                sparks = root.GetComponentInChildren<ParticleSystem>();
            }
            else
            {
                if (ropeMaterial == null)
                {
                    var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
                    ropeMaterial = new Material(shader) { color = new Color(.28f, .19f, .08f) };
                    emberMaterial = new Material(shader) { color = new Color(1f, .32f, .025f) };
                }
                root = new GameObject("CannonFuse");
                root.transform.SetParent(BarrelPivot, false);
                fuse = root.AddComponent<LineRenderer>();
                fuse.useWorldSpace = false; fuse.positionCount = 3;
                fuse.startWidth = fuse.endWidth = .025f;
                fuse.numCapVertices = 3; fuse.numCornerVertices = 3;
                fuse.sharedMaterial = ropeMaterial;
                var glow = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                glow.name = "FuseEmber"; Destroy(glow.GetComponent<Collider>());
                ember = glow.transform; ember.SetParent(root.transform, false); ember.localScale = Vector3.one * .055f;
                glow.GetComponent<Renderer>().sharedMaterial = emberMaterial;
                fuseLight = glow.AddComponent<Light>();
                fuseLight.color = new Color(1f, .35f, .05f); fuseLight.range = 1.4f; fuseLight.intensity = 1.5f;
                var sparkObject = new GameObject("FuseSparks");
                sparkObject.transform.SetParent(root.transform, false);
                sparks = sparkObject.AddComponent<ParticleSystem>();
                sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = sparks.main;
                main.playOnAwake = false; main.loop = true; main.startLifetime = .25f;
                main.startSpeed = .55f; main.startSize = .018f;
                main.startColor = new Color(1f, .65f, .12f); main.maxParticles = 24;
                main.simulationSpace = ParticleSystemSimulationSpace.Local;
                var emission = sparks.emission; emission.rateOverTime = 28f;
                var shape = sparks.shape; shape.shapeType = ParticleSystemShapeType.Sphere; shape.radius = .025f;
                sparks.GetComponent<ParticleSystemRenderer>().sharedMaterial = emberMaterial;
            }
            Vector3 origin = Breech != null ? Breech.position : BarrelPivot.position;
            fuseBase = BarrelPivot.InverseTransformPoint(origin + transform.up * .16f);
            fuseTip = BarrelPivot.InverseTransformPoint(origin + transform.up * .42f - transform.forward * .2f);
        }
        public void ShowFuse(float progress)
        {
            bool wasBurning = visibleFuse >= 0f;
            visibleFuse = progress;
            if (progress >= 0f && !wasBurning) GameAudio.Attached(ref fuseAudio, SoundCue.CannonFuse, Breech != null ? Breech : transform);
            if (progress < 0f && fuseAudio != null) fuseAudio.Stop();
            if (fuse == null && progress < 0f) return;
            CreateFuse();
            if (fuse == null) return;
            bool burning = progress >= 0f;
            fuse.gameObject.SetActive(burning);
            if (!burning) { sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); return; }
            Vector3 tip = Vector3.Lerp(fuseTip, fuseBase, Mathf.Clamp01(progress));
            fuse.SetPosition(0, fuseBase);
            fuse.SetPosition(1, Vector3.Lerp(fuseBase, tip, .5f) + Vector3.right * .025f * (1f - progress));
            fuse.SetPosition(2, tip);
            ember.localPosition = tip;
            sparks.transform.localPosition = tip;
            fuseLight.intensity = 1.4f + Mathf.Sin(Time.time * 47f) * .4f;
            if (!sparks.isPlaying) sparks.Play();
        }
        void OnDisable() { if (fuseAudio != null) fuseAudio.Stop(); active.Remove(this); ReleaseControl(); }
        void OnDestroy()
        {
            if (ropeMaterial != null) Destroy(ropeMaterial);
            if (emberMaterial != null) Destroy(emberMaterial);
        }
    }
}
