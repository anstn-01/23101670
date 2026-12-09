// 테스트 영상 녹화 도우미 (에디터 전용, 빌드에는 들어가지 않음)
// 프로젝트 폴더의 Recordings/capture_on.txt 첫 줄이 "on" 일 때만 플레이 시작과 함께 작동합니다.
// 게임 화면을 1080p 이상으로 렌더링해서 Recordings/capture_<시간>.mjpeg 한 파일에 프레임을 이어 붙입니다.
// Time.captureFramerate 로 게임 시간을 고정하므로 컴퓨터가 느려도 영상은 끊기지 않습니다.
// 끄려면 capture_on.txt 첫 줄을 "off" 로 바꾸거나 파일을 지우면 됩니다.
#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using UnityEngine;

public class TestVideoCapture : MonoBehaviour
{
    public int fps = 30;
    public float maxSeconds = 90f;
    public int targetHeight = 1080;
    public int jpgQuality = 92;

    static string RecDir => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Recordings"));

    FileStream stream;
    int frames;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        string flag = Path.Combine(RecDir, "capture_on.txt");
        if (!File.Exists(flag)) return;
        var lines = File.ReadAllLines(flag);
        if (lines.Length == 0 || !lines[0].Trim().Equals("on", StringComparison.OrdinalIgnoreCase)) return;
        if (FindFirstObjectByType<TestVideoCapture>() != null) return;
        var go = new GameObject("TestVideoCapture");
        DontDestroyOnLoad(go);
        go.AddComponent<TestVideoCapture>();
    }

    IEnumerator Start()
    {
        Directory.CreateDirectory(RecDir);
        string path = Path.Combine(RecDir, "capture_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".mjpeg");
        stream = new FileStream(path, FileMode.Create, FileAccess.Write);
        Time.captureFramerate = fps;
        Debug.Log("[TestVideoCapture] 녹화 시작: " + path);

        var eof = new WaitForEndOfFrame();
        int maxFrames = Mathf.RoundToInt(maxSeconds * fps);
        while (frames < maxFrames)
        {
            yield return eof;
            if (!Application.isPlaying || !UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode || stream == null) break;   // 플레이를 멈추는 중이면 캡처하지 않음
            int super = Mathf.Max(1, Mathf.CeilToInt(targetHeight / (float)Mathf.Max(1, Screen.height)));
            var tex = ScreenCapture.CaptureScreenshotAsTexture(super);
            if (tex == null) break;
            byte[] jpg = tex.EncodeToJPG(jpgQuality);
            Destroy(tex);
            stream.Write(jpg, 0, jpg.Length);
            frames++;
        }
        Finish();
    }

    void Finish()
    {
        if (stream == null) return;
        stream.Flush();
        stream.Dispose();
        stream = null;
        Time.captureFramerate = 0;
        Debug.Log("[TestVideoCapture] 녹화 끝: " + frames + "프레임");
    }

    void OnDestroy() { Finish(); }
    void OnApplicationQuit() { Finish(); }
}
#endif
