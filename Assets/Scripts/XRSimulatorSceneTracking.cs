#if UNITY_EDITOR
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem.XR;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Inputs;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;

internal static class XRSimulatorSceneTracking
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Register()
    {
        SceneManager.sceneLoaded -= RebindSimulator;
        SceneManager.sceneLoaded += RebindSimulator;
    }

    private static void RebindSimulator(Scene scene, LoadSceneMode mode)
    {
        var simulator = XRInteractionSimulator.instance;
        if (mode != LoadSceneMode.Single || simulator == null)
            return;

        // The simulator persists across scenes, but each scene owns a different XR Origin.
        foreach (var root in scene.GetRootGameObjects())
        {
            var origin = root.GetComponentInChildren<XROrigin>();
            if (origin == null || origin.Camera == null ||
                !origin.TryGetComponent<XRInputModalityManager>(out var input))
                continue;

            simulator.cameraTransform = origin.Camera.transform;
            simulator.leftControllerTransform = FindTrackedPose(input.leftController);
            simulator.rightControllerTransform = FindTrackedPose(input.rightController);
            return;
        }
    }

    private static Transform FindTrackedPose(GameObject controller)
    {
        if (controller == null)
            return null;

        var pose = controller.GetComponentInChildren<TrackedPoseDriver>(true);
        return pose != null ? pose.transform : controller.transform;
    }
}
#endif
