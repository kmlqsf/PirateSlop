using UnityEngine;

namespace PirateSlop.World
{
    public sealed class StormZone : MonoBehaviour
    {
        float elapsed, receivedAt, duration = Networking.SessionController.DefaultStormDuration, startRadius;
        public const float FinalRadius = OceanSurface.CentralWhirlpoolRadius;
        public static StormZone Instance { get; private set; }
        Networking.NetworkPlayer localPlayer;
        public Networking.NetworkShip LocalShip => localPlayer != null ? localPlayer.Ship : null;
        public float DistanceInside(Vector3 point) => Radius - new Vector2(point.x, point.z).magnitude;
        void Awake() { Instance = this; }
        public bool Paused { get; private set; }
        public float Progress => Mathf.Clamp01((elapsed + (Paused ? 0 : Time.time - receivedAt)) / duration);
        public float Radius => Mathf.Lerp(startRadius, FinalRadius, Progress);

        public void Synchronize(float time, float length, float radius, bool paused = false)
        {
            Paused = paused;
            elapsed = time;
            receivedAt = Time.time;
            duration = Mathf.Max(1, length);
            startRadius = radius;
        }

        public Vector3 Center => Vector3.zero;
        public Vector3 TargetCenter => Vector3.zero;
        public float TargetRadius => FinalRadius;
        public float PhaseStartTime => receivedAt - elapsed;
        public float PhaseEndTime => PhaseStartTime + duration;

        void Start()
        {
            var prefab = Resources.Load<GameObject>("BRZoneVisual");
            if (prefab != null) Instantiate(prefab, transform);
            else Debug.LogError("BRZoneVisual prefab is missing.");
            
        }

        void Update()
        {
            if (localPlayer == null)
                foreach (var player in Networking.NetworkPlayer.Active)
                    if (player.IsOwner) { localPlayer = player; break; }
            if (OceanSurface.Instance != null)
            {
                OceanSurface.Instance.WaveScale = Mathf.Lerp(.06f, 0.08f, Progress);
            }
        }
        void OnGUI()
        {
            if (PirateSlop.GameVersionOverlay.InterfaceHidden) return;
            if (Event.current.type != EventType.Repaint) return;
            var camera = Camera.main;
            if (camera == null || !camera.enabled || Networking.SessionController.MenuOpen) return;
            if (Paused) return;
            float distance = DistanceInside(localPlayer != null ? localPlayer.transform.position : camera.transform.position);
            bool shipOutside = LocalShip != null && DistanceInside(LocalShip.transform.position) <= 0;
            if (distance > 0 && !shipOutside) return;
            float scale = BrassHud.Scale;
            string warning = distance <= 0 ? Localization.F("До зоны {0:0} м", Mathf.Abs(distance)) :
                Localization.T("Корабль в шторме");
            BrassHud.Label(new Rect(30 * scale, 27 * scale, 220 * scale, 24 * scale), warning, BrassHud.Danger, Mathf.RoundToInt(16 * scale));
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;


            if (OceanSurface.Instance != null) OceanSurface.Instance.WaveScale = .06f;
        }
    }
}




