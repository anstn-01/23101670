// 메뉴: Tools > XR > Play in Game View (VR 끄기) / Play in VR (VR 켜기)
// 에디터 Play(PC/Standalone)에서 시작할 때 VR(OpenXR)을 켤지 정합니다.
//   - VR 끄기: VR 기기 없이 유니티 Game 창에서 바로 보임 (키보드/마우스로 테스트)
//   - VR 켜기: 원래대로 VR 기기에서 실행
// 퀘스트(Android) 빌드 설정은 건드리지 않습니다.
// (Recordings/xr_off_on.txt 가 있으면 컴파일 후 한 번 자동으로 "VR 끄기")
#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.XR.Management;
using UnityEngine;

[InitializeOnLoad]
static class XRStartupToggle
{
    static string Flag => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Recordings", "xr_off_on.txt"));

    static XRStartupToggle()
    {
        if (!File.Exists(Flag)) return;
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || !File.Exists(Flag)) return;
            File.Delete(Flag);
            Set(false);
        };
    }

    [MenuItem("Tools/XR/Play in Game View (VR 끄기)")]
    static void Off() => Set(false);

    [MenuItem("Tools/XR/Play in VR (VR 켜기)")]
    static void On() => Set(true);

    static void Set(bool vr)
    {
        var s = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Standalone);
        if (s == null) { Debug.LogWarning("[XR] PC(Standalone) XR 설정을 못 찾았어요."); return; }
        s.InitManagerOnStart = vr;
        EditorUtility.SetDirty(s);
        AssetDatabase.SaveAssets();
        Debug.Log(vr ? "[XR] Play 하면 VR 기기에서 시작해요." : "[XR] Play 하면 VR 없이 유니티 Game 창에서 시작해요.");
    }
}
#endif
