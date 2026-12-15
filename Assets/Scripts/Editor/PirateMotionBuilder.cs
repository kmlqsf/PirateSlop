using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace PirateSlop.EditorTools
{
    public sealed class PirateMotionBuilder
    {
        const string Folder = "Assets/Animations/Player/";
        readonly GameObject model;
        readonly Dictionary<string, Transform> bones;
        readonly AnimatorController controller;
        readonly AnimatorStateMachine root;

        PirateMotionBuilder(GameObject visual, AnimatorController target)
        {
            model = visual;
            bones = visual.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("mixamorig:")).ToDictionary(t => t.name.Substring(10));
            controller = target;
            root = target.layers[0].stateMachine;
        }

        [MenuItem("PirateSlop/Rebuild Pirate Movement")]
        public static void Rebuild()
        {
            var target = AssetDatabase.LoadAssetAtPath<AnimatorController>(Folder + "PiratePlayer.controller");
            var player = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Networking/NetworkPlayer.prefab");
            var scene = UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
            try
            {
                var visual = (GameObject)UnityEngine.Object.Instantiate(player.GetComponentInChildren<Animator>(true).gameObject, scene);
                visual.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                new PirateMotionBuilder(visual, target).Build();
                AssetDatabase.SaveAssetIfDirty(target);
            }
            finally { UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene); }
        }

        static AnimationClip Clip(string name) => AssetDatabase.LoadAssetAtPath<AnimationClip>(Folder + name + ".anim");
        AnimatorState State(string name) => root.states.First(s => s.state.name == name).state;

        void Build()
        {
            foreach (string key in new[] { "StepX", "StepZ" })
                if (!controller.parameters.Any(p => p.name == key))
                    controller.AddParameter(new AnimatorControllerParameter { name = key, type = AnimatorControllerParameterType.Float, defaultFloat = key == "StepZ" ? 1 : 0 });
            Directions("Locomotion", 1, "New_Walking");
            Directions("Locomotion", 2, "New_Running");
            Directions("Crouch", 1, "New_CrouchedWalking");

            var climb = State("LadderClimb");
            var ladder = climb.motion as BlendTree;
            if (ladder == null || !EditorUtility.IsPersistent(ladder))
                ladder = AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(controller))
                    .OfType<BlendTree>().FirstOrDefault(t => t.name == "LadderClimbTree");
            if (ladder == null)
            {
                ladder = new BlendTree { name = "LadderClimbTree", hideFlags = HideFlags.HideInHierarchy };
                AssetDatabase.AddObjectToAsset(ladder, controller);
            }
            ladder.blendType = BlendTreeType.Simple1D;
            ladder.blendParameter = "ClimbSpeed";
            ladder.useAutomaticThresholds = false;
            var ascent = Clip("New_LadderClimbUp");
            ladder.children = new[]
            {
                new ChildMotion { motion = ascent, threshold = -1, timeScale = -1 },
                new ChildMotion { motion = ascent, threshold = 1, timeScale = 1 }
            };
            climb.motion = ladder;
            EditorUtility.SetDirty(climb);
            EditorUtility.SetDirty(ladder);

            var slide = State("Slide");
            slide.motion = Action("PirateSlide", 1.2f, true);
            slide.speed = 1;
            EditorUtility.SetDirty(slide);
            var pickup = controller.layers.First(l => l.name == "GroundPickup").stateMachine.states.First(s => s.state.name == "Pickup").state;
            pickup.motion = Action("PiratePickup", .52f, false);
            pickup.speed = 1;
            EditorUtility.SetDirty(pickup);
            EditorUtility.SetDirty(controller);
        }

        void Directions(string state, int index, string name)
        {
            var tree = (BlendTree)State(state).motion;
            var children = tree.children;
            var directional = children[index].motion as BlendTree;
            if (directional == null)
            {
                directional = new BlendTree { name = name + "Directions", hideFlags = HideFlags.HideInHierarchy };
                AssetDatabase.AddObjectToAsset(directional, controller);
            }
            directional.blendType = BlendTreeType.SimpleDirectional2D;
            directional.blendParameter = "StepX";
            directional.blendParameterY = "StepZ";
            var source = Clip(name);
            directional.children = new[]
            {
                new ChildMotion { motion = source, position = Vector2.up, timeScale = 1 },
                new ChildMotion { motion = Strafe(source, 1), position = Vector2.right, timeScale = 1 },
                new ChildMotion { motion = source, position = Vector2.down, timeScale = -1 },
                new ChildMotion { motion = Strafe(source, -1), position = Vector2.left, timeScale = 1 }
            };
            children[index].motion = directional;
            tree.children = children;
            EditorUtility.SetDirty(tree);
            EditorUtility.SetDirty(directional);
        }

        AnimationClip Strafe(AnimationClip source, int direction)
        {
            bool low = source.name.Contains("Crouch");
            return Bake(source.name + (direction > 0 ? "Right" : "Left"), source.length, source, t =>
            {
                source.SampleAnimation(model, t * source.length);
                foreach (int side in new[] { -1, 1 })
                {
                    string leg = side > 0 ? "Right" : "Left";
                    var foot = bones[leg + "Foot"];
                    var position = foot.position;
                    float stride = (position.z - bones["Hips"].position.z) * direction;
                    float width = Mathf.Clamp((low ? .27f : .22f) + stride * side * .56f, .075f, low ? .49f : .53f);
                    var target = new Vector3(side * width, position.y, position.z * .2f + side * .065f);
                    var rotation = Quaternion.Euler(0, side * 12, 0) * foot.rotation;
                    Bend(leg, target, Vector3.forward + Vector3.right * (side * (low ? .95f : .35f)));
                    foot.rotation = rotation;
                }
            });
        }

        void Bend(string side, Vector3 target, Vector3 pole)
        {
            var thigh = bones[side + "UpLeg"];
            var knee = bones[side + "Leg"];
            var foot = bones[side + "Foot"];
            var delta = target - thigh.position;
            float a = Vector3.Distance(thigh.position, knee.position);
            float b = Vector3.Distance(knee.position, foot.position);
            float length = Mathf.Clamp(delta.magnitude, Mathf.Abs(a - b) + .001f, a + b - .001f);
            float along = (a * a + length * length - b * b) / (2 * length);
            var bend = Vector3.ProjectOnPlane(pole, delta).normalized;
            var offset = delta.normalized * along + bend * Mathf.Sqrt(Mathf.Max(0, a * a - along * along));
            thigh.rotation = Quaternion.FromToRotation(knee.position - thigh.position, offset) * thigh.rotation;
            knee.rotation = Quaternion.FromToRotation(foot.position - knee.position, target - knee.position) * knee.rotation;
        }

        AnimationClip Action(string name, float duration, bool sliding)
        {
            var idle = Clip("New_Idle");
            var low = Clip("New_CrouchIdle");
            var parts = bones.Values.ToArray();
            idle.SampleAnimation(model, 0);
            var rest = parts.Select(t => t.localRotation).ToArray();
            var hips = bones["Hips"];
            var start = hips.localPosition;
            var restFoot = bones["LeftFoot"].rotation;
            var rightFoot = bones["RightFoot"].rotation;
            return Bake(name, duration, null, t =>
            {
                float amount = Mathf.SmoothStep(0, 1, Mathf.Min(t / (sliding ? .22f : .46f), (1 - t) / (sliding ? .28f : .47f)));
                low.SampleAnimation(model, t * duration);
                if (sliding)
                {
                    hips.position = new Vector3(0, .28f + .035f * t, -.14f);
                    var spine = bones["Spine"];
                    spine.rotation = Quaternion.AngleAxis(-76 + 10 * t, Vector3.right) * spine.rotation;
                    Bend("Left", new Vector3(-.2f, .11f, .7f), Vector3.up);
                    Bend("Right", new Vector3(.26f, .11f, .22f), new Vector3(.8f, 1, 0));
                    bones["LeftFoot"].rotation = Quaternion.Euler(-60, -8, 0) * restFoot;
                    bones["RightFoot"].rotation = rightFoot;
                    Reach("Left", new Vector3(-.44f, .07f, -.34f));
                    Reach("Right", new Vector3(.36f, .58f, .36f));
                }
                else
                {
                    Reach("Right", new Vector3(.13f, .13f, .48f));
                    Reach("Left", new Vector3(-.38f, .42f, .36f));
                }
                hips.localPosition = Vector3.Lerp(start, hips.localPosition, amount);
                for (int i = 0; i < parts.Length; i++)
                    parts[i].localRotation = Quaternion.Slerp(rest[i], parts[i].localRotation, amount);
            });
        }

        void Reach(string side, Vector3 point)
        {
            var arm = bones[side + "Arm"];
            var fore = bones[side + "ForeArm"];
            var hand = bones[side + "Hand"];
            arm.rotation = Quaternion.FromToRotation(hand.position - arm.position, point - arm.position) * arm.rotation;
            fore.rotation = Quaternion.FromToRotation(hand.position - fore.position, point - fore.position) * fore.rotation;
        }

        AnimationClip Bake(string name, float duration, AnimationClip stride, Action<float> sample)
        {
            var path = Folder + name + ".anim";
            var clip = Clip(name);
            if (clip == null)
            {
                clip = new AnimationClip { name = name };
                AssetDatabase.CreateAsset(clip, path);
            }
            clip.ClearCurves();
            clip.frameRate = 30;
            bool loop = stride != null;
            var curves = new Dictionary<EditorCurveBinding, AnimationCurve>();
            int count = Mathf.RoundToInt(duration * 30);
            var skin = model.GetComponentInChildren<SkinnedMeshRenderer>(true);
            var vertices = new List<Vector3>();
            var pose = loop ? null : new Mesh();
            var paths = bones.Values.ToDictionary(t => t, t => AnimationUtility.CalculateTransformPath(t, model.transform));
            if (stride != null)
            {
                var legs = new HashSet<Transform>();
                foreach (string side in new[] { "Left", "Right" })
                    foreach (string part in new[] { "UpLeg", "Leg", "Foot" }) legs.Add(bones[side + part]);
                paths = paths.Where(pair => legs.Contains(pair.Key)).ToDictionary(pair => pair.Key, pair => pair.Value);
                foreach (var binding in AnimationUtility.GetCurveBindings(stride))
                {
                    if (binding.propertyName.StartsWith("m_LocalRotation") && paths.ContainsValue(binding.path)) continue;
                    clip.SetCurve(binding.path, binding.type, binding.propertyName, AnimationUtility.GetEditorCurve(stride, binding));
                }
            }
            for (int i = 0; i <= count; i++)
            {
                float t = (float)i / count;
                sample(loop && i == count ? 0 : t);
                if (pose != null)
                {
                    skin.BakeMesh(pose);
                    pose.GetVertices(vertices);
                    float floor = float.MaxValue;
                    foreach (var vertex in vertices) floor = Mathf.Min(floor, vertex.y);
                    bones["Hips"].position -= Vector3.up * floor;
                }
                foreach (var pair in paths)
                {
                    var q = pair.Key.localRotation;
                    for (int k = 0; k < 4; k++)
                        Add(pair.Value, "m_LocalRotation." + "xyzw"[k], q[k]);
                    if (pair.Key == bones["Hips"])
                        for (int k = 0; k < 3; k++)
                            Add(pair.Value, "m_LocalPosition." + "xyz"[k], pair.Key.localPosition[k]);
                }
                void Add(string bone, string property, float value)
                {
                    var binding = EditorCurveBinding.FloatCurve(bone, typeof(Transform), property);
                    if (!curves.TryGetValue(binding, out var curve)) curves[binding] = curve = new AnimationCurve();
                    curve.AddKey(t * duration, value);
                }
            }
            if (pose != null) UnityEngine.Object.DestroyImmediate(pose);
            foreach (var pair in curves)
            {
                var binding = pair.Key;
                var keys = pair.Value.keys;
                var curve = keys.All(k => Mathf.Abs(k.value - keys[0].value) < .00001f)
                    ? AnimationCurve.Constant(0, duration, keys[0].value) : pair.Value;
                clip.SetCurve(binding.path, binding.type, binding.propertyName, curve);
            }
            clip.EnsureQuaternionContinuity();
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = loop;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            EditorUtility.SetDirty(clip);
            AssetDatabase.SaveAssetIfDirty(clip);
            return clip;
        }
    }
}
