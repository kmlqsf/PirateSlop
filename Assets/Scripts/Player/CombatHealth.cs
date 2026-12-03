using UnityEngine;
using PirateSlop.Networking;
namespace PirateSlop
{
    public sealed class CombatHealth : MonoBehaviour, IWeaponTarget
    {
        static readonly System.Collections.Generic.List<CombatHealth> active = new();
        public static System.Collections.Generic.IReadOnlyList<CombatHealth> Active => active;
        void OnEnable() => active.Add(this);
        void OnDisable() => active.Remove(this);

        public float MaxHealth = 100f;
        public float BarHeight = 2.2f;
        public const float RespawnDelay = 25f;
        public float Current { get; private set; }
        public bool IsDead => Current <= 0f;
        NetworkHealth network;
        CharacterController controller;
        Renderer[] hiddenRenderers;
        Collider[] disabledColliders;
        Vector3 spawnPosition;
        float spawnYaw;
        Vector3 localSpawnPosition;
        float localSpawnYaw;
        Transform spawnPlatform;
        float respawnAt;
        static readonly System.Random deathRandom = new();
        public float RespawnRemaining => network != null && network.HasRespawnTimer ? network.RespawnSeconds : Mathf.Max(0, respawnAt - Time.time);
        public bool CanRespawn
        {
            get
            {
                var player = GetComponent<NetworkPlayer>();
                return player != null && !player.Eliminated.Value && player.Ship != null && player.Ship.IsSpawned && !player.Ship.IsSinking;
            }
        }
        void Awake() { Current = MaxHealth; network = GetComponent<NetworkHealth>(); controller = GetComponent<CharacterController>(); if (controller != null && GetComponent<DamageFeedback>() == null) gameObject.AddComponent<DamageFeedback>(); }
        void Start()
        {
            spawnPosition = transform.position; spawnYaw = transform.eulerAngles.y;
            var passenger = GetComponent<ShipDeckPassenger>();
            if (passenger != null && passenger.Ship != null)
            {
                spawnPlatform = passenger.Ship.transform;
                localSpawnPosition = spawnPlatform.InverseTransformPoint(spawnPosition);
                localSpawnYaw = spawnYaw - spawnPlatform.eulerAngles.y;
            }
        }
        public Vector3 SpawnPosition => spawnPlatform != null && spawnPlatform.gameObject.activeInHierarchy ? spawnPlatform.TransformPoint(localSpawnPosition) : spawnPosition;
        public float SpawnYaw => spawnPlatform != null && spawnPlatform.gameObject.activeInHierarchy ? spawnPlatform.eulerAngles.y + localSpawnYaw : spawnYaw;
        public void ApplySnapshot(float value, bool playAudio = true)
        {
            bool wasDead = IsDead;
            float previous = Current;
            Current = Mathf.Clamp(value, 0, MaxHealth);
            if (playAudio && Current < previous) GameAudio.Play(IsDead ? SoundCue.Death : SoundCue.Hurt, transform.position);
            if (wasDead == IsDead) return;
            if (IsDead)
            {
                GetComponent<PlayerKnockdown>()?.Stop();
                GetComponent<AdvancedPlayerController>()?.ClearKnockdown();
                respawnAt = Time.time + RespawnDelay;
                var motor = GetComponent<AdvancedPlayerController>();
                foreach (var helm in HelmInteraction.Active)
                    if (motor != null && helm.IsControlledBy(motor)) helm.ReleaseControl();
                GetComponent<ShipDeckPassenger>()?.Attach(null);
                hiddenRenderers = System.Array.FindAll(GetComponentsInChildren<Renderer>(true), r => r.enabled);
                disabledColliders = System.Array.FindAll(GetComponentsInChildren<Collider>(true), c => c.enabled);
                foreach (var renderer in hiddenRenderers) renderer.enabled = false;
                foreach (var collider in disabledColliders) collider.enabled = false;
            }
            else
            {
                if (hiddenRenderers != null) foreach (var renderer in hiddenRenderers) if (renderer != null) renderer.enabled = true;
                if (disabledColliders != null) foreach (var collider in disabledColliders) if (collider != null) collider.enabled = true;
            }
        }
        public bool RespawnFromBell(NetworkShip ship)
        {
            if (!IsDead || (network != null && !network.IsServerInitialized)) return false;
            var player = GetComponent<NetworkPlayer>();
            if (!CanRespawn || ship == null || player.Ship != ship || !ship.ConsumeRespawnRum()) return false;
            Vector3 position = ship != null ? ship.transform.TransformPoint(SessionController.Instance.Config.PlayerLocalSpawn) : SpawnPosition;
            float yaw = ship != null ? ship.transform.eulerAngles.y : SpawnYaw;
            if (network != null) network.Respawn(position, yaw);
            else Respawn(position, yaw);
            return true;
        }
        public void RespawnAutomatically()
        {
            if (!IsDead || !CanRespawn || network == null || !network.IsServerInitialized) return;
            var ship = GetComponent<NetworkPlayer>().Ship;
            network.Respawn(ship.transform.TransformPoint(SessionController.Instance.Config.PlayerLocalSpawn), ship.transform.eulerAngles.y);
        }
        public void DieWithShip()
        {
            if (network == null || !network.IsServerInitialized || IsDead) return;
            float previous = Current;
            network.LaunchCorpse(transform.position, Vector3.down * 2f, Vector3.zero);
            ApplySnapshot(0f, false);
            network.Extinguish();
            network.DamageFeedback(previous, true, true);
            network.Publish(0f);
        }
        public void Respawn(Vector3 position, float yaw, float healthFraction = 1f)
        {
            ApplySnapshot(MaxHealth * Mathf.Clamp(healthFraction, .01f, 1f));
            var state = new PlayerState { Position = position, Yaw = yaw };
            var player = GetComponent<NetworkPlayer>();
            if (player != null) player.Teleport(state);
            else
            {
                GetComponent<AdvancedPlayerController>()?.Restore(state);
                GetComponent<ShipDeckPassenger>()?.Attach(null);
            }
            GameAudio.Play(SoundCue.Respawn, position);
            if (player == null || (player.IsClientInitialized && !player.IsOwner))
                CombatVfx.Respawn(position, player != null && player.Ship != null ? player.Ship.transform : null);
        }
        public void SetMaximum(float maximum)
        {
            float difference = maximum - MaxHealth;
            MaxHealth = Mathf.Max(1f, maximum);
            if (!IsDead) ApplySnapshot(Current + Mathf.Max(0, difference), false);
            network?.PublishMaximum(MaxHealth);
            network?.Publish(Current);
        }
        public void Heal(float amount)
        {
            if (network != null && !network.IsServerInitialized) return;
            if (IsDead || !float.IsFinite(amount) || amount <= 0) return;
            ApplySnapshot(Current + amount, false);
            if (network != null) network.Publish(Current);
        }
        static readonly Unity.Profiling.ProfilerMarker performanceDamage = new("Performance.PlayerDamage");
        public void Damage(float amount, GameObject attacker = null, bool environmental = false, bool drowning = false)
        {
            using var performanceSample = performanceDamage.Auto();
            if (network != null && (!network.IsServerInitialized || network.DeveloperInvulnerable)) return;
            if (!environmental && attacker != null && attacker != gameObject)
            {
                var source = attacker.GetComponent<NetworkPlayer>();
                var target = GetComponent<NetworkPlayer>();
                if (!SessionController.FriendlyFire && source != null && target != null && source.TeamId.Value > 0 && source.TeamId.Value == target.TeamId.Value) return;
            }
            if (IsDead || amount <= 0 || float.IsNaN(amount) || float.IsInfinity(amount)) return;
            if (GetComponent<NetworkPlayer>()?.Ship is { IsSinking: true }) return;
            amount = GetComponent<NetworkPlayer>()?.FilterUpgradeDamage(amount) ?? amount;
            if (amount <= 0f) return;
            float dealt = Mathf.Min(Current, amount);
            PirateSlop.Performance.PerformanceCapture.Event("PlayerDamage", this, transform.position, dealt);
            GetComponent<NetworkWeapon>()?.CancelLootWork();
            if (amount >= Current && controller != null)
            {
                PirateSlop.Performance.PerformanceCapture.Event("PlayerDeath", this, transform.position);
                Vector3 direction = attacker != null ? transform.position - attacker.transform.position : -transform.forward;
                direction = Vector3.ProjectOnPlane(direction, Vector3.up);
                if (direction.sqrMagnitude < .01f) direction = -transform.forward;
                direction.Normalize();
                float Sample(float min, float max) => Mathf.Lerp(min, max, (float)deathRandom.NextDouble());
                direction = Quaternion.AngleAxis(Sample(-65f, 65f), Vector3.up) * direction;
                float impact = Mathf.InverseLerp(100f, 220f, amount);
                float strength = Sample(.25f, 1.6f) + impact * Sample(1.5f, 3.5f);
                var platform = GetComponent<ShipDeckPassenger>()?.Ship;
                var ship = platform != null ? platform.GetComponent<ShipController>() : null;
                Vector3 inherited = ship != null ? ship.CannonPointVelocity(transform.position) : Vector3.zero;
                Vector3 velocity = Vector3.ClampMagnitude(inherited, 18f) + direction * strength + Vector3.up * Sample(-.5f, .2f + impact);
                Vector3 spin = Vector3.Cross(Vector3.up, direction) * Sample(1.2f, 3.8f)
                    + direction * Sample(-2.5f, 2.5f) + Vector3.up * Sample(-1.5f, 1.5f);
                if (network != null) network.LaunchCorpse(transform.position, velocity, spin);
                else DeathRagdoll.Spawn(transform, transform.position, velocity, spin);
            }
            ApplySnapshot(Current - amount, false);
            Vector3 damageDirection = attacker != null && attacker != gameObject && !environmental
                ? (attacker.transform.position - transform.position).normalized : Vector3.zero;
            if (network != null) network.DamageFeedback(dealt, IsDead, drowning, damageDirection);
            else GetComponent<DamageFeedback>()?.ReceiveDamage(dealt, IsDead, drowning, damageDirection);
            if (attacker != null && attacker != gameObject)
            {
                var source = attacker.GetComponent<NetworkHealth>();
                if (source != null) source.ConfirmHit();
                else attacker.GetComponent<DamageFeedback>()?.ConfirmHit();
                var p = GetComponent<PirateSlop.Networking.NetworkPlayer>();
                if (p != null && p.Ship != null)
                    PirateSlop.Networking.SessionController.Instance?.NotifyCombatDamage(p.Ship, attacker);
            }
            if (network != null) network.Publish(Current);
        }
        public void ReceiveWeaponHit(float damage, GameObject attacker)
        {
            var inv = GetComponent<PlayerInventory>();
            if (inv != null && inv.SabreSelected && Random.value < .45f)
            {
                GameAudio.Play(SoundCue.SwordEquip, transform.position);
                Damage(damage * .25f, attacker);
                return;
            }
            Damage(damage, attacker);
        }
        public void ReceiveFirearmHit(float distance, Vector3 point, GameObject attacker, FirearmSettings settings)
        {

            bool head = controller != null && transform.InverseTransformPoint(point).y >= controller.center.y + controller.height * .5f - .3f;
            Damage(Mathf.Lerp(head ? settings.NearHeadDamage : settings.NearDamage,
                head ? settings.FarHeadDamage : settings.FarDamage,
                Mathf.InverseLerp(settings.FalloffStart, settings.FalloffEnd, distance)), attacker);
        }
        string cachedHealthLabel; float cachedHealthValue = -1;
        void OnGUI()
        {
            if (PirateSlop.GameVersionOverlay.InterfaceHidden) return;
            if (Event.current.type != EventType.Repaint) return;
            var owner = GetComponent<NetworkPlayer>();
            if (owner != null && owner.IsOwner) return;
            if (IsDead) return;
            var camera = Camera.main;
            if (camera == null || !camera.isActiveAndEnabled) return;
            Vector3 screen = camera.WorldToScreenPoint(transform.position + Vector3.up * (controller != null ? controller.center.y + controller.height * .5f + .3f : BarHeight));
            if (screen.z <= 0) return;
            float width = 80f;
            Rect bar = new Rect(screen.x - width / 2, Screen.height - screen.y, width, 10);
            if (bar.xMax < 0f || bar.x > Screen.width || bar.yMax < 0f || bar.y - 21f > Screen.height) return;
            Color old = GUI.color;
            GUI.color = Color.black; GUI.DrawTexture(bar, Texture2D.whiteTexture);
            var viewer = camera.GetComponentInParent<NetworkPlayer>();
            bool ally = viewer != null && owner != null && viewer.TeamId.Value > 0 && viewer.TeamId.Value == owner.TeamId.Value;
            GUI.color = ally ? Color.green : Color.red;
            GUI.DrawTexture(new Rect(bar.x + 1, bar.y + 1, (width - 2) * Current / MaxHealth, 8), Texture2D.whiteTexture);
            GUI.color = Color.white;
            if (Current != cachedHealthValue)
            {
                cachedHealthValue = Current;
                cachedHealthLabel = Mathf.CeilToInt(Current) + " / " + Mathf.CeilToInt(MaxHealth);
            }
            GUI.Label(new Rect(bar.x, bar.y - 21, width, 22), cachedHealthLabel);
            GUI.color = old;
        }
    }
}
