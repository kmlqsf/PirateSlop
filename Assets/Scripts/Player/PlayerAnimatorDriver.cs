using UnityEngine;

namespace PirateSlop
{
    [RequireComponent(typeof(AdvancedPlayerController))]
    public sealed class PlayerAnimatorDriver : MonoBehaviour
    {
        static readonly int Speed = Animator.StringToHash("Speed");
        static readonly int StepX = Animator.StringToHash("StepX");
        static readonly int StepZ = Animator.StringToHash("StepZ");
        [SerializeField] SkinnedMeshRenderer pirate;
        [SerializeField] Material[] outfits;
        Networking.NetworkPlayer player;
        int pickupLayer;
        float pickupTime;
        float stepAngle;
        float climbDirection = 1;
        static readonly int Crouched = Animator.StringToHash("Crouched");
        static readonly int Sliding = Animator.StringToHash("Sliding");
        static readonly int Grounded = Animator.StringToHash("Grounded");
        static readonly int ClimbSpeed = Animator.StringToHash("ClimbSpeed");
        static readonly int ClimbMotionSpeed = Animator.StringToHash("ClimbMotionSpeed");
        static readonly int VerticalSpeed = Animator.StringToHash("VerticalSpeed");

        AdvancedPlayerController motor;
        Animator animator;
        float airborneTime;
        bool wasSwimming;
        bool wasClimbing;
        string swimState;

        void Awake()
        {
            motor = GetComponent<AdvancedPlayerController>();
            animator = GetComponentInChildren<Animator>(true);
            player = GetComponent<Networking.NetworkPlayer>();
            pickupLayer = animator != null ? animator.GetLayerIndex("GroundPickup") : -1;
        }

        public void ApplyAppearance(int participant)
        {
            if (pirate == null || outfits == null || outfits.Length == 0) return;
            var material = outfits[Mathf.Max(0, participant - 1) % outfits.Length];
            if (material != null) pirate.sharedMaterial = material;
        }

        public void PlayPickup()
        {
            if (pickupLayer < 0 || !animator.isActiveAndEnabled || motor.IsDead || !motor.IsGrounded ||
                motor.IsSliding || motor.IsClimbing || motor.IsSwimming || motor.LocomotionLocked) return;
            pickupTime = .52f;
            animator.Play("GroundPickup.Pickup", pickupLayer, 0f);
        }

        void LateUpdate()
        {
            if (animator == null || !animator.enabled || animator.runtimeAnimatorController == null) return;
            if (pickupTime > 0)
            {
                pickupTime = Mathf.Max(0, pickupTime - Time.deltaTime);
                if (motor.IsDead || !motor.IsGrounded || motor.IsClimbing || motor.IsSwimming || motor.IsSliding || motor.LocomotionLocked) pickupTime = 0;
                float envelope = Mathf.Clamp01(Mathf.Min(.52f - pickupTime, pickupTime) / .09f);
                animator.SetLayerWeight(pickupLayer, envelope * Mathf.Lerp(1f, .22f, motor.PlanarSpeed / 4f));
            }
            if (motor.IsClimbing)
            {
                if (!wasClimbing) animator.CrossFadeInFixedTime("LadderClimb", .15f);
                float moveSpeed = Mathf.Max(Mathf.Abs(motor.ClimbVelocity), motor.PlanarSpeed);
                if (player != null && !player.IsOwner && !player.IsServerInitialized) climbDirection = player.ObservedClimbDirection;
                else if (Mathf.Abs(motor.ClimbVelocity) > .05f) climbDirection = Mathf.Sign(motor.ClimbVelocity);
                animator.SetFloat(ClimbSpeed, climbDirection);
                float playbackSpeed = moveSpeed > 0.05f ? Mathf.Clamp(moveSpeed / 1.1f, 0.6f, 1.8f) : 0f;
                animator.SetFloat(ClimbMotionSpeed, playbackSpeed);
                wasClimbing = true;
                wasSwimming = false;
                airborneTime = 0;
                return;
            }
            if (wasClimbing)
            {
                animator.CrossFadeInFixedTime(motor.IsSwimming ? "TreadWater" : "Locomotion", .15f);
                wasClimbing = false;
            }
            if (motor.IsSwimming)
            {
                var state = motor.PlanarSpeed > .3f ? "Swim" : "TreadWater";
                if (!wasSwimming || state != swimState) animator.CrossFadeInFixedTime(state, .2f);
                swimState = state; wasSwimming = true;
                return;
            }
            if (wasSwimming) { animator.CrossFadeInFixedTime("Locomotion", .15f); wasSwimming = false; }
            animator.SetFloat(Speed, motor.PlanarSpeed, 0.08f, Time.deltaTime);
            if (motor.PlanarSpeed > .05f && motor.AnimationVelocity.sqrMagnitude > .0025f)
            {
                var v = transform.InverseTransformDirection(motor.AnimationVelocity);
                float target = Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;
                stepAngle = animator.GetFloat(Speed) < .3f ? target : Mathf.MoveTowardsAngle(stepAngle, target, 1440f * Time.deltaTime);
                animator.SetFloat(StepX, Mathf.Sin(stepAngle * Mathf.Deg2Rad));
                animator.SetFloat(StepZ, Mathf.Cos(stepAngle * Mathf.Deg2Rad));
            }
            animator.SetBool(Crouched, motor.IsCrouched);
            animator.SetBool(Sliding, motor.IsSliding);
            airborneTime = motor.IsGrounded || motor.LocomotionLocked ? 0 : airborneTime + Time.deltaTime;
            animator.SetBool(Grounded, motor.IsGrounded || motor.LocomotionLocked || (motor.VerticalSpeed <= 0 && airborneTime < .08f));
            animator.SetFloat(VerticalSpeed, motor.VerticalSpeed);
        }
    }
}
