using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace NpcSystem.Editor
{
    public static class NPCSetup
    {
        public const string PrefabFolder = "Assets/NPCSystem/Prefabs";
        private const string AnimationFolder = "Assets/NPCSystem/Animations";
        private const string StarterFolder = "Assets/Synty/SidekickCharacters/Characters/Starter";

        [MenuItem("Tools/NPC System/Setup NPCs")]
        public static void Setup()
        {
            EnsureFolder(PrefabFolder);
            EnsureFolder(AnimationFolder);
            var preview = EditorSceneManager.NewPreviewScene();
            try
            {
                CreatePrefab(preview, NPCType.Static, "Starter_01");
                CreatePrefab(preview, NPCType.Walking, "Starter_02");
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(preview);
            }
            AssetDatabase.SaveAssets();
            Debug.Log("NPC System: prefabs available in " + PrefabFolder);
        }

        private static void CreatePrefab(Scene preview, NPCType type, string defaultModel)
        {
            string name = "NPC_" + type;
            string path = PrefabFolder + "/" + name + ".prefab";
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (existing)
            {
                if (existing.TryGetComponent<CapsuleCollider>(out var capsule) && !capsule.isTrigger)
                {
                    var contents = PrefabUtility.LoadPrefabContents(path);
                    try
                    {
                        contents.GetComponent<CapsuleCollider>().isTrigger = true;
                        PrefabUtility.SaveAsPrefabAsset(contents, path);
                    }
                    finally
                    {
                        PrefabUtility.UnloadPrefabContents(contents);
                    }
                }
                return;
            }

            var source = AssetDatabase.LoadAssetAtPath<GameObject>($"{StarterFolder}/{defaultModel}/{defaultModel}.prefab");
            if (!source)
                throw new InvalidOperationException("Missing Synty Sidekick character " + defaultModel);

            var root = EditorUtility.CreateGameObjectWithHideFlags(name, HideFlags.HideAndDontSave);
            SceneManager.MoveGameObjectToScene(root, preview);
            root.hideFlags = HideFlags.None;
            var character = (GameObject)PrefabUtility.InstantiatePrefab(source, preview);
            character.transform.SetParent(root.transform, false);
            // Bone GameObjects need to allow adding physics components.
            PrefabUtility.UnpackPrefabInstance(character, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            var animator = character.GetComponentInChildren<Animator>();
            if (!animator || !animator.avatar || !animator.avatar.isHuman || !animator.avatar.isValid)
                throw new InvalidOperationException(source.name + " requires a valid Humanoid avatar.");
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.runtimeAnimatorController = GetController(name);

            var standing = root.AddComponent<CapsuleCollider>();
            standing.center = new Vector3(0f, 0.89f, 0f);
            standing.height = 1.74f;
            standing.radius = 0.25f;
            standing.isTrigger = true;
            var rootBody = root.AddComponent<Rigidbody>();
            rootBody.isKinematic = true;
            rootBody.useGravity = false;
            rootBody.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

            var controller = root.AddComponent<NPCController>();
            var move = root.GetComponent<NPCMovement>();
            var collision = root.GetComponent<NPCVehicleCollision>();
            var ragdoll = root.GetComponent<NPCRagdoll>();
            var controllerSettings = new SerializedObject(controller);
            controllerSettings.FindProperty("npcType").enumValueIndex = (int)type;
            controllerSettings.FindProperty("animator").objectReferenceValue = animator;
            controllerSettings.ApplyModifiedPropertiesWithoutUndo();
            SetReference(collision, "standingCollider", standing);

            if (type == NPCType.Walking)
            {
                var agent = root.AddComponent<NavMeshAgent>();
                agent.updateRotation = false;
                agent.radius = 0.27f;
                agent.height = 1.74f;
                agent.speed = 1.5f;
                agent.acceleration = 14f;
                agent.stoppingDistance = 0.12f;
                agent.autoBraking = true;
                SetReference(move, "agent", agent);
            }

            BuildRagdoll(animator, ragdoll);
            PrefabUtility.SaveAsPrefabAsset(root, path, out bool saved);
            if (!saved)
                throw new InvalidOperationException("Could not save " + path);
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
                return;
            int slash = path.LastIndexOf('/');
            var parent = path.Substring(0, slash);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, path.Substring(slash + 1));
        }

        private static void SetReference(UnityEngine.Object target, string field, UnityEngine.Object value)
        {
            var serialized = new SerializedObject(target);
            serialized.FindProperty(field).objectReferenceValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static AnimatorController GetController(string name)
        {
            string path = AnimationFolder + "/" + name + ".controller";
            var existing = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
            if (existing)
                return existing;

            var idle = GetClip(name, false);
            var walk = GetClip(name, true);
            var controller = AnimatorController.CreateAnimatorControllerAtPath(path);
            controller.AddParameter("Walking", AnimatorControllerParameterType.Bool);
            var machine = controller.layers[0].stateMachine;
            var idleState = machine.AddState("Idle");
            idleState.motion = idle;
            machine.defaultState = idleState;
            var walkState = machine.AddState("Walk");
            walkState.motion = walk;
            Link(idleState, walkState, AnimatorConditionMode.If);
            Link(walkState, idleState, AnimatorConditionMode.IfNot);
            return controller;
        }

        private static void Link(AnimatorState from, AnimatorState to, AnimatorConditionMode condition)
        {
            var transition = from.AddTransition(to);
            transition.hasExitTime = false;
            transition.hasFixedDuration = true;
            transition.duration = 0.08f;
            transition.AddCondition(condition, 0f, "Walking");
        }

        private static AnimationClip GetClip(string name, bool walk)
        {
            string state = walk ? "Walk" : "Idle";
            string path = AnimationFolder + "/" + name + "_" + state + ".anim";
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (clip)
                return clip;
            clip = new AnimationClip { frameRate = 30, wrapMode = WrapMode.Loop };

            float period = walk ? 1f : 2.4f;
            AddMuscle(clip, "Spine Front-Back", period, 0f, 0f, walk ? 0.09f : 0.055f);
            AddMuscle(clip, "Head Nod Down-Up", period, 0.15f, 0f, 0.025f);
            AddMuscle(clip, "Left Arm Down-Up", period, 0f, -0.72f, 0.02f);
            AddMuscle(clip, "Right Arm Down-Up", period, 0.5f, -0.72f, 0.02f);
            AddMuscle(clip, "Left Arm Front-Back", period, 0.5f, 0f, walk ? 0.31f : 0.025f);
            AddMuscle(clip, "Right Arm Front-Back", period, 0f, 0f, walk ? 0.31f : 0.025f);
            AddMuscle(clip, "Left Forearm Stretch", period, 0.5f, 0.1f, walk ? 0.08f : 0.018f);
            AddMuscle(clip, "Right Forearm Stretch", period, 0f, 0.1f, walk ? 0.08f : 0.018f);
            AddMuscle(clip, "Left Upper Leg Front-Back", period, 0f, 0f, walk ? 0.29f : 0f);
            AddMuscle(clip, "Right Upper Leg Front-Back", period, 0.5f, 0f, walk ? 0.29f : 0f);
            AddMuscle(clip, "Left Lower Leg Stretch", period, 0.22f, -0.12f, walk ? 0.14f : 0f);
            AddMuscle(clip, "Right Lower Leg Stretch", period, 0.72f, -0.12f, walk ? 0.14f : 0f);
            AddMuscle(clip, "Left Foot Up-Down", period, 0.15f, 0f, walk ? 0.17f : 0f);
            AddMuscle(clip, "Right Foot Up-Down", period, 0.65f, 0f, walk ? 0.17f : 0f);

            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = true;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            AssetDatabase.CreateAsset(clip, path);
            return clip;
        }

        private static void AddMuscle(AnimationClip clip, string muscle, float period,
            float phase, float offset, float amplitude)
        {
            var keys = new Keyframe[17];
            for (int i = 0; i < keys.Length; i++)
            {
                float fraction = i / 16f;
                float value = offset + amplitude * Mathf.Sin((fraction + phase) * Mathf.PI * 2f);
                keys[i] = new Keyframe(period * fraction, value);
            }
            var curve = new AnimationCurve(keys);
            for (int i = 0; i < curve.length; i++)
                curve.SmoothTangents(i, 0f);
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(string.Empty, typeof(Animator), muscle), curve);
        }

        private static void BuildRagdoll(Animator animator, NPCRagdoll ragdoll)
        {
            var parts = new List<(Rigidbody body, Collider collider)>();
            var hips = AddBone(animator, parts, HumanBodyBones.Hips, HumanBodyBones.Spine, 0.115f, 7f, null, 25f);
            var chest = AddBone(animator, parts, HumanBodyBones.Spine, HumanBodyBones.Neck, 0.125f, 7f, hips, 25f);
            AddBone(animator, parts, HumanBodyBones.Head, HumanBodyBones.LastBone, 0.105f, 2.8f, chest, 26f);
            AddLimb(animator, parts, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, hips, 0.077f, 3.5f);
            AddLimb(animator, parts, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, hips, 0.077f, 3.5f);
            AddLimb(animator, parts, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, chest, 0.055f, 1.6f);
            AddLimb(animator, parts, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, chest, 0.055f, 1.6f);

            var serialized = new SerializedObject(ragdoll);
            serialized.FindProperty("hips").objectReferenceValue = hips;
            var bodies = serialized.FindProperty("bodies");
            var colliders = serialized.FindProperty("boneColliders");
            bodies.arraySize = colliders.arraySize = parts.Count;
            for (int i = 0; i < parts.Count; i++)
            {
                bodies.GetArrayElementAtIndex(i).objectReferenceValue = parts[i].body;
                colliders.GetArrayElementAtIndex(i).objectReferenceValue = parts[i].collider;
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void AddLimb(Animator animator, List<(Rigidbody, Collider)> parts, HumanBodyBones upper,
            HumanBodyBones lower, HumanBodyBones end, Rigidbody parent, float radius, float mass)
        {
            var upperBody = AddBone(animator, parts, upper, lower, radius, mass, parent, 48f);
            AddBone(animator, parts, lower, end, radius * 0.82f, mass * 0.65f, upperBody, 37f);
        }

        private static Rigidbody AddBone(Animator animator, List<(Rigidbody, Collider)> parts, HumanBodyBones name,
            HumanBodyBones end, float radius, float mass, Rigidbody parent, float limit)
        {
            var bone = animator.GetBoneTransform(name);
            if (!bone)
                throw new InvalidOperationException($"{animator.name} is missing {name}.");
            var boneEnd = end == HumanBodyBones.LastBone ? null : animator.GetBoneTransform(end);
            var segment = boneEnd ? bone.InverseTransformPoint(boneEnd.position) : bone.InverseTransformVector(animator.transform.up * 0.16f);
            var body = bone.gameObject.AddComponent<Rigidbody>();
            body.mass = mass;
            body.isKinematic = true;
            body.linearDamping = 0.2f;
            body.angularDamping = 0.75f;
            body.maxAngularVelocity = 9f;
            body.maxDepenetrationVelocity = 2.5f;
            body.solverIterations = 12;
            body.solverVelocityIterations = 4;
            body.interpolation = RigidbodyInterpolation.None;

            var capsule = bone.gameObject.AddComponent<CapsuleCollider>();
            var sizes = new[] { Mathf.Abs(segment.x), Mathf.Abs(segment.y), Mathf.Abs(segment.z) };
            capsule.direction = Array.IndexOf(sizes, sizes.Max());
            capsule.center = segment * 0.48f;
            float scale = Mathf.Max(0.001f, Mathf.Abs(bone.lossyScale.x));
            capsule.radius = radius / scale;
            capsule.height = Mathf.Max(2f * capsule.radius, segment.magnitude * 0.90f);
            capsule.enabled = false;

            if (parent)
            {
                var joint = bone.gameObject.AddComponent<CharacterJoint>();
                joint.connectedBody = parent;
                joint.enableCollision = false;
                joint.enablePreprocessing = false;
                joint.enableProjection = true;
                joint.projectionDistance = 0.06f;
                joint.projectionAngle = 18f;
                // Use the same frame convention for mirrored limbs.
                joint.axis = bone.InverseTransformDirection(animator.transform.right);
                joint.swingAxis = bone.InverseTransformDirection(animator.transform.forward);
                joint.lowTwistLimit = new SoftJointLimit { limit = -limit };
                joint.highTwistLimit = new SoftJointLimit { limit = limit };
                joint.swing1Limit = new SoftJointLimit { limit = limit };
                joint.swing2Limit = new SoftJointLimit { limit = limit };
            }
            parts.Add((body, capsule));
            return body;
        }
    }
}
