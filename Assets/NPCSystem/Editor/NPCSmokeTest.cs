using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

namespace NpcSystem.Editor
{
    [InitializeOnLoad]
    internal static class NPCSmokeTest
    {
        private const string SessionKey = "NPCSystem.SmokeTest";
        private static IEnumerator<Action> steps;
        private static float nextStep;
        private static NPCController standing;
        private static NPCController walker;
        private static NPCController otherWalker;
        private static NPCController movingImpactWalker;
        private static Rigidbody car;
        private static NPCPlayerVehicle driver;
        private static GameObject testRoot;
        private static NavMeshDataInstance navMesh;
        private static NavMeshData navData;
        private static Vector3 firstPosition;
        private static Vector3 stationaryPosition;
        private static Quaternion idlePose;
        private static Quaternion walkPose;
        private static float lastCarX;
        private static readonly Vector3 Origin = new(180f, 0f, 180f);

        static NPCSmokeTest() => EditorApplication.playModeStateChanged += PlayModeChanged;

        [MenuItem("Tools/NPC System/Run NPC Smoke Test", true)]
        private static bool CanRun() => !EditorApplication.isPlayingOrWillChangePlaymode;

        [MenuItem("Tools/NPC System/Run NPC Smoke Test")]
        private static void Run()
        {
            NPCSetup.Setup();
            SessionState.SetBool(SessionKey, true);
            EditorApplication.isPlaying = true;
        }

        private static void PlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(SessionKey, false))
            {
                steps = Scenario().GetEnumerator();
                nextStep = Time.time;
                EditorApplication.update += UpdateTest;
            }
            if (state == PlayModeStateChange.ExitingPlayMode)
            {
                EditorApplication.update -= UpdateTest;
                SessionState.EraseBool(SessionKey);
                if (navMesh.valid)
                    navMesh.Remove();
                if (navData)
                    UnityEngine.Object.Destroy(navData);
                if (testRoot)
                    UnityEngine.Object.Destroy(testRoot);
            }
        }

        private static void UpdateTest()
        {
            if (Time.time < nextStep)
                return;
            try
            {
                if (steps.MoveNext())
                {
                    steps.Current();
                    return;
                }
                Debug.Log("NPC smoke test PASSED.");
            }
            catch (Exception error)
            {
                Debug.LogError("NPC smoke test FAILED: " + error.Message);
            }
            EditorApplication.update -= UpdateTest;
            EditorApplication.isPlaying = false;
        }

        private static IEnumerable<Action> Scenario()
        {
            yield return () =>
            {
                testRoot = new GameObject("NPC Test (temporary)");
                var floor = Box("Road", Origin + Vector3.down * 0.25f, new Vector3(24f, 0.5f, 24f));
                var source = new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.Box,
                    size = floor.size,
                    transform = floor.transform.localToWorldMatrix,
                    area = 0
                };
                navData = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByID(0),
                    new List<NavMeshBuildSource> { source }, new Bounds(Vector3.zero, new Vector3(25f, 5f, 25f)),
                    Origin, Quaternion.identity);
                Check(navData, "NavMesh build");
                navMesh = NavMesh.AddNavMeshData(navData);
                Check(NavMesh.SamplePosition(Origin, out _, 1f, NavMesh.AllAreas), "test road is navigable");
                standing = Spawn("Static", new Vector3(0f, 0f, -4f));
                walker = Spawn("Walking", Vector3.zero, new Vector3(0, 0, 8), new Vector3(0, 0, -1));
                otherWalker = Spawn("Walking", new Vector3(6f, 0f, 0f),
                    new Vector3(6, 0, 8), new Vector3(6, 0, -1));
                firstPosition = walker.transform.position;
                var chassis = Box("Test vehicle chassis", Origin + new Vector3(-8f, 0.55f, 0f), new Vector3(2f, 0.9f, 1.7f));
                car = chassis.gameObject.AddComponent<Rigidbody>();
                car.mass = 1200f;
                car.constraints = RigidbodyConstraints.FreezeRotation;
                car.useGravity = false;
                car.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                driver = car.gameObject.AddComponent<NPCPlayerVehicle>();
                driver.SetPlayerControlled(false);
                After(0.8f);
            };
            yield return () =>
            {
                Check(standing.State == NPCState.Idle && IsAnimation(standing, "Idle") &&
                    (standing.transform.position - (Origin + new Vector3(0f, 0f, -4f))).sqrMagnitude < 0.001f, "static NPC stands in Idle");
                Check(walker.State == NPCState.Walking && IsAnimation(walker, "Walk") &&
                    walker.transform.position.z > firstPosition.z + 0.2f, "walking NPC follows NavMesh and plays Walk");
                idlePose = Bone(standing, HumanBodyBones.Spine).localRotation;
                walkPose = Bone(walker, HumanBodyBones.LeftUpperLeg).localRotation;
                After(0.24f);
            };
            yield return () =>
            {
                float idleAngle = Quaternion.Angle(idlePose, Bone(standing, HumanBodyBones.Spine).localRotation);
                float walkAngle = Quaternion.Angle(walkPose, Bone(walker, HumanBodyBones.LeftUpperLeg).localRotation);
                Check(idleAngle > 0.15f, $"Idle clip changes the rig pose ({idleAngle:F2} degrees)");
                Check(walkAngle > 2f, $"Walk clip changes the rig pose ({walkAngle:F2} degrees)");
                SetCar(walker.transform.position + new Vector3(-2.92f, 0.55f, 0f));
                After(0.15f);
            };
            yield return () =>
            {
                Check(walker.State == NPCState.Walking, "unmarked vehicle does not stop NPC");
                SetCar(standing.transform.position + Vector3.up * 0.55f);
                After(0.1f);
            };
            yield return () =>
            {
                Check(standing.State == NPCState.Idle && !standing.GetComponent<NPCRagdoll>().Active,
                    "unmarked vehicle contact does not trigger ragdoll");
                driver.SetPlayerControlled(true);
                SetCar(walker.transform.position + new Vector3(-2.95f, 0.55f, 0f));
                After(0.25f);
            };
            yield return () =>
            {
                Check(walker.State == NPCState.VehicleDetected && IsAnimation(walker, "Idle"), "NPC stops at 1.95 m from the collider");
                Check(otherWalker.State == NPCState.Walking && standing.State == NPCState.Idle, "NPC instances react independently");
                stationaryPosition = walker.transform.position;
                SetCar(walker.transform.position + new Vector3(-3.15f, 0.55f, 0f));
                After(0.3f);
            };
            yield return () =>
            {
                Check(walker.State == NPCState.VehicleDetected && Vector3.Distance(stationaryPosition, walker.transform.position) < 0.02f,
                    "NPC holds position in 2.15 m hysteresis band");
                Check(!walker.GetComponent<NPCRagdoll>().Active, "proximity alone does not trigger ragdoll");
                SetCar(walker.transform.position + new Vector3(-3.35f, 0.55f, 0f));
                After(0.55f);
            };
            yield return () =>
            {
                Check(walker.State == NPCState.Walking && walker.transform.position.z > stationaryPosition.z + 0.2f,
                    "NPC resumes its existing route outside 2.3 m");
                Strike(standing);
                After(1.35f);
            };
            yield return () =>
            {
                CheckFallen(standing);
                Check(car.position.x > lastCarX + 4.5f && Mathf.Abs(car.position.y - 0.55f) < 0.35f,
                    $"test vehicle passes static ragdoll (travel {car.position.x - lastCarX:F2} m, height {car.position.y:F2} m)");
                Check(walker.State != NPCState.Fallen && otherWalker.State != NPCState.Fallen,
                    "collision does not change the other NPC instances");
                SetCar(walker.transform.position + new Vector3(-2.9f, 0.55f, 0f));
                After(0.2f);
            };
            yield return () =>
            {
                Check(walker.State == NPCState.VehicleDetected, "walking NPC waits before bumper impact");
                Strike(walker);
                After(1.35f);
            };
            yield return () =>
            {
                CheckFallen(walker);
                Check(car.position.x > lastCarX + 4.5f && Mathf.Abs(car.position.y - 0.55f) < 0.35f,
                    $"test vehicle passes walking ragdoll (travel {car.position.x - lastCarX:F2} m, height {car.position.y:F2} m)");
                SetCar(Origin + new Vector3(-8f, 0.55f, -8f));
                After(2.3f);
            };
            yield return () =>
            {
                CheckFallen(standing);
                CheckFallen(walker);
                foreach (var npc in new[] { standing, walker })
                {
                    var hip = Bone(npc, HumanBodyBones.Hips);
                    Check(hip.position.y > -0.1f && hip.position.y < 0.65f &&
                        Vector3.Distance(hip.position, npc.transform.position) < 5f,
                        npc.name + " stays down above the road and close to impact");
                }
                Check(otherWalker.State == NPCState.Walking && otherWalker.transform.forward.z < -0.8f,
                    "other walking NPC reaches the first waypoint, turns, and returns");
                movingImpactWalker = Spawn("Walking", new Vector3(0f, 0f, -8f), new Vector3(0, 0, -2));
                movingImpactWalker.GetComponent<NPCVehicleDetector>().enabled = false;
                After(0.45f);
            };
            yield return () =>
            {
                Check(movingImpactWalker.State == NPCState.Walking, "NPC is walking before the moving-impact test");
                Strike(movingImpactWalker);
                After(1.35f);
            };
            yield return () =>
            {
                CheckFallen(movingImpactWalker);
                Check(car.position.x > lastCarX + 4.5f, "test vehicle also passes the NPC struck while walking");
                After(4f);
            };
            yield return () =>
            {
                Check(otherWalker.State == NPCState.Walking && otherWalker.transform.forward.z > 0.8f,
                    "looping waypoint route starts another lap");
            };
            yield return () =>
            {
                standing = Spawn("Static", new Vector3(8f, 0f, -6f));
                firstPosition = standing.transform.position;
                SetCar(Origin + new Vector3(8f, 0.55f, -8.7f));
                After(1.5f);
            };
            yield return () =>
            {
                stationaryPosition = standing.transform.position;
                Check(standing.State == NPCState.VehicleDetected && IsAnimation(standing, "Idle") &&
                    stationaryPosition.z < firstPosition.z - 0.3f &&
                    Mathf.Abs(stationaryPosition.z - (Origin.z - 6.65f)) <= 0.25f,
                    "static NPC walks to the front of the occupied vehicle and stops");
                SetCar(car.position + Vector3.left * 1.5f);
                After(2f);
            };
            yield return () =>
            {
                Check(standing.State == NPCState.VehicleDetected && IsAnimation(standing, "Idle") &&
                    standing.transform.position.x < stationaryPosition.x - 1.2f &&
                    Mathf.Abs(standing.transform.position.x - car.position.x) <= 0.25f,
                    $"static NPC follows the vehicle's new front after it moves sideways (NPC {standing.transform.position}, car {car.position}, state {standing.State}, idle {IsAnimation(standing, "Idle")})");
                driver.SetPlayerControlled(false);
                stationaryPosition = standing.transform.position;
                SetCar(car.position + Vector3.left);
                After(0.5f);
            };
            yield return () =>
            {
                Check(standing.State == NPCState.Idle && Vector3.Distance(stationaryPosition, standing.transform.position) < 0.02f,
                    "static NPC stops tracking after the player exits");
            };
        }

        private static void After(float seconds) => nextStep = Time.time + seconds;
        private static Animator AnimatorOf(NPCController npc) => npc.GetComponentInChildren<Animator>();
        private static Transform Bone(NPCController npc, HumanBodyBones bone) => AnimatorOf(npc).GetBoneTransform(bone);
        private static bool IsAnimation(NPCController npc, string name) => AnimatorOf(npc).GetCurrentAnimatorStateInfo(0).IsName(name);

        private static void CheckFallen(NPCController npc)
        {
            Check(npc && npc.State == NPCState.Fallen && npc.GetComponent<NPCRagdoll>().Active &&
                !AnimatorOf(npc).enabled && !npc.GetComponent<CapsuleCollider>().enabled &&
                (!npc.TryGetComponent<NavMeshAgent>(out var agent) || !agent.enabled) &&
                npc.GetComponentsInChildren<CharacterJoint>().Length == 10 &&
                npc.GetComponentsInChildren<Rigidbody>().Count(body => !body.isKinematic) == 11,
                npc.name + " ragdoll is active, navigation and Animator are off");
        }

        private static void SetCar(Vector3 position)
        {
            car.position = position;
            car.linearVelocity = Vector3.zero;
        }

        private static void Strike(NPCController npc)
        {
            SetCar(npc.transform.position + new Vector3(-3f, 0.55f, 0f));
            lastCarX = car.position.x;
            car.linearVelocity = Vector3.right * 6f;
        }

        private static NPCController Spawn(string type, Vector3 offset, params Vector3[] points)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>($"{NPCSetup.PrefabFolder}/NPC_{type}.prefab");
            var npc = UnityEngine.Object.Instantiate(asset, Origin + offset, Quaternion.identity, testRoot.transform);
            var movement = new SerializedObject(npc.GetComponent<NPCMovement>());
            var waypoints = movement.FindProperty("waypoints");
            waypoints.arraySize = points.Length;
            for (int i = 0; i < points.Length; i++)
            {
                var waypoint = new GameObject($"Waypoint {i}").transform;
                waypoint.SetParent(testRoot.transform);
                waypoint.position = Origin + points[i];
                waypoints.GetArrayElementAtIndex(i).objectReferenceValue = waypoint;
            }
            movement.ApplyModifiedPropertiesWithoutUndo();
            return npc.GetComponent<NPCController>();
        }

        private static BoxCollider Box(string name, Vector3 position, Vector3 size)
        {
            var box = new GameObject(name).AddComponent<BoxCollider>();
            box.transform.SetParent(testRoot.transform);
            box.transform.position = position;
            box.size = size;
            return box;
        }

        private static void Check(bool condition, string name)
        {
            if (!condition)
                throw new InvalidOperationException(name);
            Debug.Log("NPC smoke: " + name);
        }
    }
}
