using UnityEngine;

namespace PirateSlop
{
    public sealed class DamageFeedback : MonoBehaviour
    {
        AdvancedPlayerController motor;
        PirateSlop.Networking.NetworkPlayer player;
        Texture2D vignette;
        float flash, nextHurtSound, nextHitSound;
        float confirmedUntil;
        Vector3 incoming;
        bool Local => player != null ? player.IsOwner : motor != null && motor.InputActive;

        void Awake() { motor = GetComponent<AdvancedPlayerController>(); player = GetComponent<PirateSlop.Networking.NetworkPlayer>(); }

        public void ReceiveDamage(float amount, bool dead, bool drowning = false, Vector3 direction = default)
        {
            if (!Local) return;
            incoming = direction;
            GameAudio.LastDamageTime = Time.time;
            FirstPersonFeedback.Kick(transform.position, -transform.forward, Mathf.Clamp(amount / 1500f, .008f, .04f));
            flash = Mathf.Clamp01(flash + Mathf.Lerp(.35f, 1f, Mathf.Clamp01(amount / 50f)));
            if (dead || Time.unscaledTime >= nextHurtSound)
            {
                drowning &= !dead;
                nextHurtSound = Time.unscaledTime + (drowning ? .8f : .15f);
                var cue = dead ? SoundCue.Death : drowning ? GameAudio.ResolveCue(SoundCue.DrownDamage, SoundCue.Hurt) : SoundCue.Hurt;
                GameAudio.Play(cue, transform.position, drowning ? .6f : 1.5f, true);
            }
        }

        public void ConfirmHit()
        {
            if(Local) 
            {
                confirmedUntil = Time.unscaledTime + .16f;
                GameAudio.LastDamageTime = Time.time;
            }
            if (!Local || Time.unscaledTime < nextHitSound) return;
            nextHitSound = Time.unscaledTime + .06f;
            GameAudio.Play(SoundCue.HitConfirm, transform.position, 1f, true);
        }

        void Update() { flash = Mathf.MoveTowards(flash, 0f, Time.unscaledDeltaTime * 1.8f); }

        void OnGUI()
        {
            if (PirateSlop.GameVersionOverlay.InterfaceHidden) return;
            if (Event.current.type != EventType.Repaint || !Local) return;
            if(Time.unscaledTime<confirmedUntil && GameSettings.Hitmarkers)
            {
                var matrix=GUI.matrix;var color=GUI.color;int oldDepth=GUI.depth;GUI.depth=-75;
                var center=new Vector2(Screen.width*.5f,Screen.height*.5f);
                GUI.color=new Color(1,.86f,.55f,Mathf.Clamp01((confirmedUntil-Time.unscaledTime)/.08f));
                GUIUtility.RotateAroundPivot(45,center);
                GUI.DrawTexture(new Rect(center.x-13,center.y-1,8,2),Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(center.x+5,center.y-1,8,2),Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(center.x-1,center.y-13,2,8),Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(center.x-1,center.y+5,2,8),Texture2D.whiteTexture);
                GUI.matrix=matrix;GUI.color=color;GUI.depth=oldDepth;
            }
            if (flash <= 0f || !GameSettings.DamageIndicators) return;
            var view = motor != null ? motor.PlayerCamera : null;
            if (incoming.sqrMagnitude > .1f && view != null)
            {
                Vector3 local = view.transform.InverseTransformDirection(incoming);
                Vector2 toward = new(local.x, -local.y);
                if (local.z < 0 && Mathf.Abs(local.x) < .18f) toward.y = Mathf.Max(toward.y, .4f);
                if (toward.sqrMagnitude < .03f) toward = Vector2.down;
                toward.Normalize();
                Vector2 across = new(-toward.y, toward.x);
                float scale = BrassHud.Scale;
                Vector2 center = new Vector2(Screen.width * .5f, Screen.height * .5f) + toward * (49 * scale);
                Vector2 tip = center - toward * (4 * scale);
                Color ink = BrassHud.Danger;
                ink.a = flash;
                BrassHud.Line(tip, center + (toward + across) * (4 * scale), ink, 2 * scale);
                BrassHud.Line(tip, center + (toward - across) * (4 * scale), ink, 2 * scale);
                return;
            }
            if (vignette == null)
            {
                const int size = 64;
                vignette = new Texture2D(size, size, TextureFormat.RGBA32, false);
                vignette.wrapMode = TextureWrapMode.Clamp;
                var pixels = new Color[size * size];
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        float edge = Mathf.Max(Mathf.Abs(x / (size - 1f) * 2f - 1f), Mathf.Abs(y / (size - 1f) * 2f - 1f));
                        pixels[y * size + x] = new Color(.85f, .015f, .01f, .01f + .24f * Mathf.Pow(edge, 4f));
                    }
                vignette.SetPixels(pixels); vignette.Apply(false, true);
            }
            Color previous = GUI.color;
            int depth = GUI.depth;
            GUI.depth = -100;
            GUI.color = new Color(1f, 1f, 1f, flash);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), vignette);
            GUI.color = previous; GUI.depth = depth;
        }

        void OnDestroy() { if (vignette != null) Destroy(vignette); }
    }
}
