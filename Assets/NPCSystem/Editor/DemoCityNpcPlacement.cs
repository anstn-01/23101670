using System;
using System.Collections.Generic;
using System.Linq;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace NpcSystem.Editor
{
    public static class DemoCityNpcPlacement
    {
        private const string ScenePath = "Assets/메쉬/도시/Demo City By Versatile Studio/Scenes/demo_city_night.unity";
        private const string GroupName = "NPCs - Sidewalks";
        private const string PlayCheckKey = "NPCSystem.DemoCityPlayCheck";
        private static NPCController[] walkers;
        private static Vector3[] walkingStarts;
        private static NPCController impactTarget;
        private static float checkAt;
        private static int playStep;
        private const float MinimumSpacing = 35f;
        private static List<Triangle> roadSurfaces;

        [MenuItem("Tools/NPC System/Redistribute Demo City NPCs")]
        public static void Place()
        {
            var scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath || EditorApplication.isPlaying || scene.isDirty)
                throw new InvalidOperationException("Open the saved demo_city_night scene in Edit Mode.");

            var group = scene.GetRootGameObjects().Single(obj => obj.name == GroupName);
            var sceneNpcs = group.GetComponentsInChildren<NPCController>();
            var staticNpcs = sceneNpcs.Where(npc => npc.Type == NPCType.Static).ToArray();
            var walkingNpcs = sceneNpcs.Where(npc => npc.Type == NPCType.Walking).ToArray();
            var surfaces = walkingNpcs.Select(npc => npc.transform.parent.GetComponent<NavMeshSurface>()).ToArray();
            if (staticNpcs.Length != 3 || surfaces.Length != 3 || surfaces.Any(surface => !surface || !surface.navMeshData))
                throw new InvalidOperationException("Expected three stationary NPCs and three existing sidewalk NavMeshes.");

            var delivery = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<DeliveryManager>()).Single();
            var navigator = delivery.GetComponent<DeliveryNavigator>();
            if (!delivery.factory || delivery.destinations.Length < 5 || !navigator || !navigator.navData)
                throw new InvalidOperationException("The live delivery destinations or road NavMesh are missing.");

            var sidewalks = ReadSidewalks(scene);
            roadSurfaces = ReadSidewalks(scene, roads: true);
            var standingZones = new[] { delivery.factory, delivery.destinations[1], delivery.destinations[4] };
            var walkingZones = new[] { delivery.destinations[0], delivery.destinations[2], delivery.destinations[3] };
            var standing = new Vector3[3];
            var facing = new Vector3[3];
            var patrols = new Route[3];
            var used = new List<Vector3>();
            bool planned = false;
            foreach (var surface in surfaces)
                surface.RemoveData();
            var deliveryMesh = NavMesh.AddNavMeshData(navigator.navData);
            try
            {
                Physics.SyncTransforms();
                var origin = FindPlayableRoadOrigin(delivery);
                for (int i = 1; i < standing.Length; i++)
                {
                    var zone = standingZones[i];
                    standing[i] = PickStanding(sidewalks, zone.transform.position, zone.DisplayName, origin, used, out facing[i]);
                    used.Add(standing[i]);
                    Debug.Log($"CITY NPC SITE: stationary at {zone.DisplayName}, {standing[i]}.");
                }
                for (int i = 0; i < patrols.Length; i++)
                {
                    var zone = walkingZones[i];
                    patrols[i] = PickRoute(sidewalks, zone, origin, used);
                    used.Add(patrols[i].Start);
                    Debug.Log($"CITY NPC SITE: walker at {zone.DisplayName}, {patrols[i].Start}.");
                }
                standing[0] = PickDeliveryApproach(sidewalks, origin, delivery.destinations, used, out facing[0]);
                Debug.Log($"CITY NPC SITE: stationary at Delivery route approach, {standing[0]}.");
                planned = true;
            }
            finally
            {
                deliveryMesh.Remove();
                foreach (var surface in surfaces)
                    surface.AddData();
                if (!planned)
                    foreach (var patrol in patrols)
                        if (patrol != null && patrol.Nav)
                            UnityEngine.Object.DestroyImmediate(patrol.Nav);
            }

            // Keep the existing instances, vehicle integration, and NavMesh asset GUIDs.
            for (int i = 0; i < standing.Length; i++)
            {
                var npc = staticNpcs[i];
                npc.transform.SetParent(group.transform, true);
                npc.name = standingZones[i].kind == DeliveryZone.Kind.Factory ? "NPC_Static - Delivery Route"
                    : $"NPC_Static - Delivery {standingZones[i].number}";
                npc.transform.SetPositionAndRotation(standing[i], Quaternion.LookRotation(facing[i]));
            }
            for (int i = 0; i < patrols.Length; i++)
            {
                var npc = walkingNpcs[i];
                var route = patrols[i];
                var surface = surfaces[i];
                var district = surface.transform;
                surface.RemoveData();
                var storedNav = surface.navMeshData;
                var name = storedNav.name;
                EditorUtility.CopySerialized(route.Nav, storedNav);
                storedNav.name = name;
                EditorUtility.SetDirty(storedNav);
                UnityEngine.Object.DestroyImmediate(route.Nav);
                district.name = $"Sidewalk - Delivery {walkingZones[i].number}";
                district.position = route.NavPosition;
                npc.transform.SetPositionAndRotation(route.Start,
                    Quaternion.LookRotation(Vector3.ProjectOnPlane(route.End - route.Start, Vector3.up)));
                district.Find("Waypoint A").position = route.Start;
                district.Find("Waypoint B").position = route.End;
                surface.AddData();
            }

            Validate();
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
                throw new InvalidOperationException("Could not save Demo City.");
            AssetDatabase.SaveAssets();
            Selection.activeGameObject = staticNpcs[0].gameObject;
            SceneView.lastActiveSceneView?.LookAt(standing[0] + Vector3.up * 0.85f,
                Quaternion.LookRotation(-facing[0] + Vector3.down * 0.24f), 6f, false, true);
            Debug.Log("CITY NPC REDISTRIBUTED: six sidewalks with clear access to the delivery roads.");
        }

        [MenuItem("Tools/NPC System/Validate Demo City NPCs")]
        public static void Validate()
        {
            var scene = SceneManager.GetActiveScene();
            var group = scene.GetRootGameObjects().Single(obj => obj.name == GroupName);
            var sidewalks = ReadSidewalks(scene);
            var npcs = group.GetComponentsInChildren<NPCController>();
            if (npcs.Length != 6 || npcs.Count(npc => npc.Type == NPCType.Walking) != 3)
                throw new InvalidOperationException("Expected six NPCs, three of them walking.");
            var verified = new List<Vector3>();
            float closest = float.PositiveInfinity;
            foreach (var npc in npcs)
            {
                var position = npc.transform.position;
                if (!TryGround(sidewalks, position, out var ground) || Mathf.Abs(position.y - ground.y) > 0.3f ||
                    npc.GetComponentsInChildren<SkinnedMeshRenderer>().Any(r => !r.sharedMesh ||
                        r.sharedMaterials.Any(mat => !mat || !mat.shader || mat.shader.name == "Hidden/InternalErrorShader")))
                    throw new InvalidOperationException("NPC ground, mesh or material validation failed: " + npc.name);
                foreach (var other in verified)
                    closest = Mathf.Min(closest, PlanarDistance(position, other));
                verified.Add(position);
                if (npc.Type != NPCType.Walking)
                    continue;
                var area = npc.transform.parent;
                var surface = area.GetComponent<NavMeshSurface>();
                if (!surface || !surface.navMeshData)
                    throw new InvalidOperationException("Missing sidewalk NavMesh: " + area.name);
                var a = area.Find("Waypoint A").position;
                var b = area.Find("Waypoint B").position;
                CheckRoute(sidewalks, a, b);
                Debug.Log($"CITY NPC VERIFIED: {area.name} {a} to {b}, {Vector3.Distance(a, b):F1} m on sidewalk.");
            }
            if (closest < MinimumSpacing)
                throw new InvalidOperationException($"NPC positions are too close together ({closest:F1} m).");
            Debug.Log($"CITY NPC SPACING: nearest pair {closest:F1} m apart.");
        }

        [MenuItem("Tools/NPC System/Play Check Demo City NPCs")]
        private static void RunPlayCheck()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                return;
            Validate();
            SessionState.SetBool(PlayCheckKey, true);
            EditorApplication.isPlaying = true;
        }

        [InitializeOnLoadMethod]
        private static void RegisterPlayCheck()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(PlayCheckKey, false))
                {
                    playStep = 0;
                    checkAt = Time.time + 0.75f;
                    EditorApplication.update += PlayCheck;
                }
                if (state == PlayModeStateChange.ExitingPlayMode)
                {
                    SessionState.EraseBool(PlayCheckKey);
                    EditorApplication.update -= PlayCheck;
                }
            };
        }

        private static void PlayCheck()
        {
            if (Time.time < checkAt)
                return;
            try
            {
                var scene = SceneManager.GetActiveScene();
                var group = scene.GetRootGameObjects().Single(obj => obj.name == GroupName);
                if (playStep == 0)
                {
                    var npcs = group.GetComponentsInChildren<NPCController>();
                    walkers = npcs.Where(npc => npc.Type == NPCType.Walking).ToArray();
                    if (walkers.Length != 3 || npcs.Where(npc => npc.Type == NPCType.Static).Any(npc => npc.State != NPCState.Idle))
                        throw new InvalidOperationException("Unexpected city NPC startup states.");
                    walkingStarts = walkers.Select(npc => npc.transform.position).ToArray();
                    checkAt = Time.time + 2f;
                    playStep++;
                    return;
                }
                if (playStep == 1)
                {
                    for (int i = 0; i < walkers.Length; i++)
                    {
                        var npc = walkers[i];
                        if (npc.State != NPCState.Walking || !npc.GetComponent<NavMeshAgent>().isOnNavMesh ||
                            Vector3.Distance(walkingStarts[i], npc.transform.position) < 1.4f)
                            throw new InvalidOperationException("A city NPC did not patrol on the baked NavMesh.");
                    }
                    Debug.Log("CITY NPC PLAY: all three NPCs advance on the saved sidewalk NavMesh.");
                    var link = scene.GetRootGameObjects().SelectMany(obj => obj.GetComponentsInChildren<NPCDemoCityVehicle>()).Single();
                    var drive = link.GetComponent<CarDrive>();
                    var marker = link.GetComponent<NPCPlayerVehicle>();
                    var proxy = link.transform.Find("NPC Chassis Contact").GetComponent<BoxCollider>();
                    if (!drive || !drive.enabled || !marker || !proxy.isTrigger)
                        throw new InvalidOperationException("The pickup did not initialize with its NPC link.");
                    impactTarget = group.GetComponentsInChildren<NPCController>()
                        .Where(npc => npc.Type == NPCType.Static)
                        .OrderBy(npc => PlanarDistance(npc.transform.position, link.transform.position)).First();
                    // Place the existing pickup's contact shape on the test NPC only during Play Mode.
                    drive.enabled = false;
                    marker.SetPlayerControlled(true);
                    var body = link.GetComponent<Rigidbody>();
                    body.position += impactTarget.transform.position + Vector3.up * 0.75f - proxy.bounds.center;
                    Physics.SyncTransforms();
                    checkAt = Time.time + 0.7f;
                    playStep++;
                    return;
                }
                if (impactTarget.State != NPCState.Fallen || !impactTarget.GetComponent<NPCRagdoll>().Active)
                    throw new InvalidOperationException("The pickup contact shape did not trigger the city's NPC ragdoll.");
                Debug.Log("CITY NPC PLAY PASSED: sidewalk patrol and real pickup contact shape.");
            }
            catch (Exception error)
            {
                Debug.LogError("CITY NPC PLAY FAILED: " + error.Message);
            }
            EditorApplication.update -= PlayCheck;
            EditorApplication.isPlaying = false;
        }

        private static List<Triangle> ReadSidewalks(Scene scene, bool roads = false)
        {
            var triangles = new List<Triangle>();
            foreach (var root in scene.GetRootGameObjects())
            foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>())
            {
                if (!renderer.name.StartsWith("city_part_demo_main", StringComparison.Ordinal))
                    continue;
                var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                var vertices = mesh.vertices;
                var materials = renderer.sharedMaterials;
                for (int materialIndex = 0; materialIndex < Mathf.Min(materials.Length, mesh.subMeshCount); materialIndex++)
                {
                    if (!materials[materialIndex])
                        continue;
                    string materialName = materials[materialIndex].name;
                    if (roads ? !materialName.StartsWith("asphalt_", StringComparison.Ordinal) : materialName != "sideway_tile")
                        continue;
                    var indices = mesh.GetTriangles(materialIndex);
                    for (int i = 0; i < indices.Length; i += 3)
                    {
                        var a = renderer.transform.TransformPoint(vertices[indices[i]]);
                        var b = renderer.transform.TransformPoint(vertices[indices[i + 1]]);
                        var c = renderer.transform.TransformPoint(vertices[indices[i + 2]]);
                        if (Vector3.Cross(b - a, c - a).normalized.y > 0.92f)
                            triangles.Add(new Triangle(a, b, c));
                    }
                }
            }
            if (triangles.Count == 0)
                throw new InvalidOperationException(roads ? "No asphalt triangles found." : "No sidewalk triangles found.");
            return triangles;
        }

        private static Vector3 PickStanding(List<Triangle> sidewalks, Vector3 anchor, string label,
            Vector3 origin, List<Vector3> used, out Vector3 facing)
        {
            if (TryPickStanding(sidewalks, anchor, origin, used, out var position, out facing))
                return position;
            throw new InvalidOperationException("No reachable sidewalk near " + label);
        }

        private static bool TryPickStanding(List<Triangle> sidewalks, Vector3 anchor, Vector3 origin,
            List<Vector3> used, out Vector3 position, out Vector3 facing)
        {
            var roadPath = new NavMeshPath();
            foreach (var candidate in Nearby(anchor))
            {
                if (used.Any(other => PlanarDistance(candidate, other) < MinimumSpacing) ||
                    !ClearPoint(sidewalks, candidate, out var ground) ||
                    !FindRoadAccess(ground, origin, roadPath, out var road))
                    continue;
                facing = Vector3.ProjectOnPlane(road - ground, Vector3.up).normalized;
                if (facing.sqrMagnitude < 0.1f)
                    facing = Vector3.forward;
                position = ground;
                return true;
            }
            position = facing = default;
            return false;
        }

        private static Route PickRoute(List<Triangle> sidewalks, DeliveryZone zone, Vector3 origin, List<Vector3> used)
        {
            var roadPath = new NavMeshPath();
            foreach (var center in Nearby(zone.transform.position))
            {
                if (used.Any(other => PlanarDistance(center, other) < MinimumSpacing + 8f) ||
                    !ClearPoint(sidewalks, center, out var ground) ||
                    !FindRoadAccess(ground, origin, roadPath, out _))
                    continue;
                foreach (int length in new[] { 14, 10, 8 })
                for (int angle = 0; angle < 180; angle += 10)
                {
                    var forward = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
                    var side = Vector3.Cross(Vector3.up, forward);
                    var route = new Route(length * 2 + 1);
                    bool valid = true;
                    for (int step = 0; step < route.Center.Length; step++)
                    {
                        var point = center + forward * ((step - length) * 0.5f);
                        if (!ClearPoint(sidewalks, point, out route.Center[step]) ||
                            !ClearPoint(sidewalks, point - side * 0.95f, out route.Left[step]) ||
                            !ClearPoint(sidewalks, point + side * 0.95f, out route.Right[step]) ||
                            (step > 0 && Mathf.Abs(route.Center[step].y - route.Center[step - 1].y) > 0.14f))
                        {
                            valid = false;
                            break;
                        }
                    }
                    if (valid && FindRoadAccess(route.Center[3], origin, roadPath, out _) &&
                        FindRoadAccess(route.Center[^4], origin, roadPath, out _) && BakeRoute(sidewalks, route))
                        return route;
                }
            }
            throw new InvalidOperationException("No reachable sidewalk patrol near " + zone.DisplayName);
        }

        private static IEnumerable<Vector3> Nearby(Vector3 center)
        {
            var points = new List<Vector3>();
            for (int x = -23; x <= 23; x++)
            for (int z = -23; z <= 23; z++)
                points.Add(center + new Vector3(x * 1.5f, 0f, z * 1.5f));
            return points.OrderBy(point => (point - center).sqrMagnitude);
        }

        private static bool FindRoadAccess(Vector3 ground, Vector3 origin, NavMeshPath path, out Vector3 road)
        {
            foreach (float distance in new[] { 2f, 4f, 7f, 10f, 13f })
            for (int angle = 0; angle < 360; angle += 45)
            {
                var probe = ground + Quaternion.Euler(0f, angle, 0f) * Vector3.forward * distance;
                if (!NavMesh.SamplePosition(probe, out var hit, 1.75f, NavMesh.AllAreas) ||
                    Mathf.Abs(hit.position.y - ground.y) > 0.65f ||
                    PlanarDistance(hit.position, ground) < 1.5f || PlanarDistance(hit.position, ground) > 14f ||
                    !TryGround(roadSurfaces, hit.position, out var asphalt) || Mathf.Abs(asphalt.y - hit.position.y) > 0.4f ||
                    Physics.Linecast(ground + Vector3.up * 0.9f, hit.position + Vector3.up * 0.9f,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                    !NavMesh.CalculatePath(origin, hit.position, NavMesh.AllAreas, path) ||
                    path.status != NavMeshPathStatus.PathComplete)
                    continue;
                road = hit.position;
                return true;
            }
            road = default;
            return false;
        }

        private static float PlanarDistance(Vector3 a, Vector3 b)
        {
            var delta = a - b;
            return Mathf.Sqrt(delta.x * delta.x + delta.z * delta.z);
        }

        private static Vector3 FindPlayableRoadOrigin(DeliveryManager delivery)
        {
            var points = new[] { delivery.factory }.Concat(delivery.destinations)
                .Where(zone => zone)
                .Select(zone => (zone, found: NavMesh.SamplePosition(zone.transform.position, out var hit, 12f, NavMesh.AllAreas),
                    position: hit.position))
                .Where(value => value.found).ToArray();
            var path = new NavMeshPath();
            int bestCount = 0;
            Vector3 origin = default;
            foreach (var candidate in points)
            {
                int count = points.Count(target => NavMesh.CalculatePath(candidate.position, target.position,
                    NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete);
                Debug.Log($"CITY NPC ROAD: {candidate.zone.DisplayName} connects to {count} of {points.Length} delivery points.");
                if (count <= bestCount)
                    continue;
                bestCount = count;
                origin = candidate.position;
            }
            if (bestCount < 2)
                throw new InvalidOperationException("The delivery road NavMesh has no connected delivery points.");
            return origin;
        }

        private static Vector3 PickDeliveryApproach(List<Triangle> sidewalks, Vector3 origin,
            DeliveryZone[] destinations, List<Vector3> used, out Vector3 facing)
        {
            var path = new NavMeshPath();
            foreach (var destination in destinations.OrderBy(zone => PlanarDistance(zone.transform.position, origin)))
            {
                if (!NavMesh.SamplePosition(destination.transform.position, out var goal, 12f, NavMesh.AllAreas) ||
                    !NavMesh.CalculatePath(origin, goal.position, NavMesh.AllAreas, path))
                    continue;
                float remaining = 70f;
                var corners = path.corners;
                for (int i = 1; i < corners.Length; i++)
                {
                    float length = Vector3.Distance(corners[i - 1], corners[i]);
                    while (length >= remaining)
                    {
                        var anchor = Vector3.Lerp(corners[i - 1], corners[i], remaining / length);
                        if (TryPickStanding(sidewalks, anchor, origin, used, out var point, out facing))
                            return point;
                        remaining += 40f;
                    }
                    remaining -= length;
                }
            }
            throw new InvalidOperationException("The delivery road NavMesh has no suitable approach along a delivery route.");
        }

        private static bool ClearPoint(List<Triangle> sidewalks, Vector3 position, out Vector3 ground)
        {
            if (!TryGround(sidewalks, position, out ground))
                return false;
            if (!Physics.Raycast(ground + Vector3.up * 2.1f, Vector3.down, out var hit, 2.35f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || Mathf.Abs(hit.point.y - ground.y) > 0.17f)
                return false;
            if (Physics.CheckCapsule(ground + Vector3.up * 0.5f, ground + Vector3.up * 1.45f,
                0.29f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                return false;
            ground.y = hit.point.y + 0.025f;
            return true;
        }

        private static bool TryGround(List<Triangle> sidewalks, Vector3 point, out Vector3 ground)
        {
            ground = point;
            float highest = float.NegativeInfinity;
            foreach (var triangle in sidewalks)
                if (triangle.GetHeight(point, out float height))
                    highest = Mathf.Max(highest, height);
            ground.y = highest;
            return !float.IsNegativeInfinity(highest);
        }

        private static bool BakeRoute(List<Triangle> sidewalks, Route route)
        {
            route.NavPosition = route.Center[route.Center.Length / 2];
            var vertices = new List<Vector3>();
            var indices = new List<int>();
            for (int i = 0; i < route.Center.Length; i++)
            {
                vertices.Add(route.Left[i] - route.NavPosition);
                vertices.Add(route.Right[i] - route.NavPosition);
                if (i == 0)
                    continue;
                int previous = (i - 1) * 2;
                indices.AddRange(new[] { previous, previous + 2, previous + 1, previous + 1, previous + 2, previous + 3 });
            }
            var mesh = new Mesh { name = "Verified sidewalk strips" };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateBounds();
            var bounds = mesh.bounds;
            bounds.Expand(new Vector3(2f, 5f, 2f));
            var settings = NavMesh.GetSettingsByID(0);
            settings.agentRadius = 0.33f;
            settings.agentHeight = 1.78f;
            settings.agentClimb = 0.18f;
            settings.agentSlope = 18f;
            settings.overrideVoxelSize = true;
            settings.voxelSize = 0.1f;
            var data = NavMeshBuilder.BuildNavMeshData(settings, new List<NavMeshBuildSource>
            {
                new() { shape = NavMeshBuildSourceShape.Mesh, sourceObject = mesh,
                    transform = Matrix4x4.Translate(route.NavPosition), area = 0 }
            }, bounds, route.NavPosition, Quaternion.identity);
            UnityEngine.Object.DestroyImmediate(mesh);
            if (!data)
                return false;
            var preview = NavMesh.AddNavMeshData(data);
            try
            {
                if (!NavMesh.SamplePosition(route.Center[3], out var start, 0.45f, NavMesh.AllAreas) ||
                    !NavMesh.SamplePosition(route.Center[^4], out var end, 0.45f, NavMesh.AllAreas))
                    return false;
                CheckRoute(sidewalks, start.position, end.position);
                route.Start = start.position;
                route.End = end.position;
                route.Nav = data;
                return true;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
            finally
            {
                preview.Remove();
                if (!route.Nav)
                    UnityEngine.Object.DestroyImmediate(data);
            }
        }

        private static void CheckRoute(List<Triangle> sidewalks, Vector3 start, Vector3 end)
        {
            var path = new NavMeshPath();
            if (!NavMesh.CalculatePath(start, end, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete)
                throw new InvalidOperationException("Disconnected sidewalk patrol from " + start + " to " + end);
            var corners = path.corners;
            for (int i = 1; i < corners.Length; i++)
            {
                int samples = Mathf.CeilToInt(Vector3.Distance(corners[i - 1], corners[i]) / 0.25f);
                for (int j = 0; j <= samples; j++)
                {
                    var point = Vector3.Lerp(corners[i - 1], corners[i], (float)j / Mathf.Max(1, samples));
                    if (!TryGround(sidewalks, point, out var ground) || Mathf.Abs(point.y - ground.y) > 0.3f)
                        throw new InvalidOperationException("Patrol leaves the sidewalk near " + point);
                }
            }
        }


        private sealed class Route
        {
            public readonly Vector3[] Center;
            public readonly Vector3[] Left;
            public readonly Vector3[] Right;
            public Vector3 NavPosition, Start, End;
            public NavMeshData Nav;

            public Route(int samples)
            {
                Center = new Vector3[samples];
                Left = new Vector3[samples];
                Right = new Vector3[samples];
            }
        }

        private readonly struct Triangle
        {
            private readonly Vector3 a, b, c;
            private readonly float minX, maxX, minZ, maxZ, denominator;

            public Triangle(Vector3 a, Vector3 b, Vector3 c)
            {
                this.a = a;
                this.b = b;
                this.c = c;
                minX = Mathf.Min(a.x, Mathf.Min(b.x, c.x));
                maxX = Mathf.Max(a.x, Mathf.Max(b.x, c.x));
                minZ = Mathf.Min(a.z, Mathf.Min(b.z, c.z));
                maxZ = Mathf.Max(a.z, Mathf.Max(b.z, c.z));
                denominator = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
            }

            public bool GetHeight(Vector3 point, out float height)
            {
                height = 0f;
                if (point.x < minX || point.x > maxX || point.z < minZ || point.z > maxZ ||
                    Mathf.Abs(denominator) < 0.00001f)
                    return false;
                float s = ((b.z - c.z) * (point.x - c.x) + (c.x - b.x) * (point.z - c.z)) / denominator;
                float t = ((c.z - a.z) * (point.x - c.x) + (a.x - c.x) * (point.z - c.z)) / denominator;
                float u = 1f - s - t;
                if (s < -0.0001f || t < -0.0001f || u < -0.0001f)
                    return false;
                height = s * a.y + t * b.y + u * c.y;
                return true;
            }
        }
    }
}
