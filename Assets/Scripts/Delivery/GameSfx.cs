// 효과음 (소리 파일 없이 코드로 만든 소리).
// 실행하면 자동으로 켜져서 씬에 따로 배치할 필요가 없습니다.
//  1. 차량 운전: 운전석에 타면 엔진 공회전 소리, 속도에 따라 소리가 높아지고 커짐 (후진 포함)
//  2. 버튼음: 빨간 버튼(상자 소환) / 파란 버튼(물건 소환)을 누르면 "딸깍 + 삑"
//  3. 컨베이어: 벨트 위 상자가 움직이는 동안 모터 웅웅 + 롤러 덜컥덜컥 소리
//  4. 알림음: 시작할 때 / AI 안경 안내가 바뀔 때 "띵동" (소리 확인용으로도 사용)
using System.Collections.Generic;
using UnityEngine;

public class GameSfx : MonoBehaviour
{
    [Header("볼륨")]
    [Range(0f, 1f)] public float engineVolume = 0.55f;
    [Range(0f, 1f)] public float buttonVolume = 0.8f;
    [Range(0f, 1f)] public float conveyorVolume = 0.6f;
    [Range(0f, 1f)] public float chimeVolume = 0.6f;

    static GameSfx instance;
    static AudioClip engineClip, conveyorClip, buttonClip, chimeClip;

    class CarAudio { public CarDrive car; public CarSeat seat; public AudioSource src; }
    class BeltAudio { public BoxConveyor belt; public AudioSource src; }
    readonly List<CarAudio> cars = new List<CarAudio>();
    readonly List<BeltAudio> belts = new List<BeltAudio>();
    float nextScan;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (instance != null) return;
        var go = new GameObject("GameSfx");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<GameSfx>();
    }

    void Awake()
    {
        if (engineClip == null) engineClip = MakeEngine();
        if (conveyorClip == null) conveyorClip = MakeConveyor();
        if (buttonClip == null) buttonClip = MakeButton();
        if (chimeClip == null) chimeClip = MakeChime();
    }

    void Start()
    {
        if (FindFirstObjectByType<AudioListener>() == null)
            Debug.LogWarning("[GameSfx] 씬에 AudioListener 가 없어서 소리가 안 들려요. Main Camera 에 Audio Listener 를 붙이세요.");
        Debug.Log("[GameSfx] 효과음 시작 (출력 장치: " + AudioSettings.driverCapabilities + ", 샘플레이트 " + AudioSettings.outputSampleRate + ")");
        PlayChime(); // 시작 알림음 = 소리 나오는지 확인용
    }

    // 2D 알림음 (어디서든 같은 크기로 들림)
    public static void PlayChime()
    {
        if (instance == null) Boot();
        if (chimeClip == null) chimeClip = MakeChime();
        var go = new GameObject("ChimeSfx");
        var s = go.AddComponent<AudioSource>();
        s.clip = chimeClip;
        s.volume = instance.chimeVolume;
        s.spatialBlend = 0f;
        s.Play();
        Destroy(go, chimeClip.length + 0.1f);
    }

    // 버튼에서 호출
    public static void PlayButton(Vector3 pos)
    {
        if (instance == null) Boot();
        if (buttonClip == null) buttonClip = MakeButton();
        var go = new GameObject("ButtonSfx");
        go.transform.position = pos;
        var s = go.AddComponent<AudioSource>();
        s.clip = buttonClip;
        s.volume = instance.buttonVolume;
        s.spatialBlend = 0.6f;   // 너무 작게 들리지 않도록 반은 2D
        s.minDistance = 2f;
        s.maxDistance = 25f;
        s.pitch = Random.Range(0.97f, 1.03f);
        s.Play();
        Destroy(go, buttonClip.length + 0.1f);
    }

    void Update()
    {
        // 새로 생긴 차/컨베이어 찾기 (가끔만)
        if (Time.time >= nextScan)
        {
            // 차/컨베이어를 다 찾으면 거의 다시 찾지 않음 (씬 전체 검색이 주기적인 끊김 원인)
            nextScan = Time.time + (cars.Count > 0 && belts.Count > 0 ? 30f : 2f);
            foreach (var c in FindObjectsByType<CarDrive>(FindObjectsSortMode.None))
                if (!cars.Exists(x => x.car == c))
                {
                    cars.Add(new CarAudio { car = c, seat = c.seat, src = MakeLoop(c.gameObject, engineClip, 3f, 40f) });
                    Debug.Log("[GameSfx] 엔진 소리 연결: " + c.name);
                }
            foreach (var b in FindObjectsByType<BoxConveyor>(FindObjectsSortMode.None))
                if (!belts.Exists(x => x.belt == b))
                {
                    belts.Add(new BeltAudio { belt = b, src = MakeLoop(b.gameObject, conveyorClip, 3f, 20f) });
                    Debug.Log("[GameSfx] 컨베이어 소리 연결: " + b.name);
                }
        }

        float dt = Time.deltaTime;
        foreach (var c in cars)
        {
            if (c.car == null || c.src == null) continue;
            bool on = c.seat != null ? c.seat.IsSeated : Mathf.Abs(c.car.speed) > 0.05f;
            float k = c.car.maxSpeed > 0f ? Mathf.Clamp01(Mathf.Abs(c.car.speed) / c.car.maxSpeed) : 0f;
            float targetVol = on ? engineVolume * (0.45f + 0.55f * k) : 0f;
            float targetPitch = 0.75f + 1.1f * k;
            c.src.volume = Mathf.MoveTowards(c.src.volume, targetVol, dt * 1.5f);
            c.src.pitch = Mathf.Lerp(c.src.pitch, targetPitch, 1f - Mathf.Exp(-4f * dt));
        }
        foreach (var b in belts)
        {
            if (b.belt == null || b.src == null) continue;
            float targetVol = b.belt.BeltMoving ? conveyorVolume : 0f;
            b.src.volume = Mathf.MoveTowards(b.src.volume, targetVol, dt * 2.5f);
        }
    }

    static AudioSource MakeLoop(GameObject host, AudioClip clip, float minDist, float maxDist)
    {
        var s = host.AddComponent<AudioSource>();
        s.clip = clip;
        s.loop = true;
        s.volume = 0f;
        s.spatialBlend = 0.7f;
        s.rolloffMode = AudioRolloffMode.Linear;
        s.minDistance = minDist;
        s.maxDistance = maxDist;
        s.dopplerLevel = 0f;
        s.playOnAwake = false;
        s.Play();
        return s;
    }

    // ---------- 소리 만들기 ----------
    const int Rate = 44100;

    // 엔진: 낮은 웅- 소리 + 실린더 폭발 주기의 울림 (1초 길이, 끊김 없이 반복되도록 정수 주파수)
    static AudioClip MakeEngine()
    {
        int n = Rate;
        var d = new float[n];
        var rnd = new System.Random(1);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / Rate;
            float baseF = 40f;
            // 실린더 펄스 (4기통 느낌: 기본 주파수의 2배로 팡팡)
            float ph = (t * baseF * 2f) % 1f;
            float pulse = Mathf.Exp(-ph * 7f);
            float hum = 0.5f * Mathf.Sin(2 * Mathf.PI * baseF * t)
                      + 0.3f * Mathf.Sin(2 * Mathf.PI * baseF * 2 * t + 0.5f)
                      + 0.15f * Mathf.Sin(2 * Mathf.PI * baseF * 3 * t + 1.1f)
                      + 0.08f * Mathf.Sin(2 * Mathf.PI * baseF * 6 * t);
            float noise = (float)(rnd.NextDouble() * 2 - 1);
            lp += (noise - lp) * 0.08f; // 낮은 소리만 남긴 잡음
            d[i] = Mathf.Clamp(hum * (0.55f + 0.45f * pulse) + lp * 0.5f * pulse, -1f, 1f) * 0.8f;
        }
        var c = AudioClip.Create("Sfx_Engine", n, 1, Rate, false);
        c.SetData(d, 0);
        return c;
    }

    // 컨베이어: 모터 윙- 소리 + 롤러가 덜컥거리는 소리 (1초 반복)
    static AudioClip MakeConveyor()
    {
        int n = Rate;
        var d = new float[n];
        var rnd = new System.Random(2);
        float lp = 0f, bp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / Rate;
            float motor = 0.35f * Mathf.Sin(2 * Mathf.PI * 120f * t) + 0.15f * Mathf.Sin(2 * Mathf.PI * 240f * t)
                        + 0.06f * Mathf.Sin(2 * Mathf.PI * 360f * t);
            float noise = (float)(rnd.NextDouble() * 2 - 1);
            lp += (noise - lp) * 0.05f;
            bp += (noise - bp) * 0.35f;
            // 롤러 덜컥: 초당 6번, 살짝 불규칙
            float ph = (t * 6f) % 1f;
            float clack = Mathf.Exp(-ph * 60f) * (bp - lp) * 2.2f;
            float rumble = lp * 0.6f;
            d[i] = Mathf.Clamp((motor * 0.7f + rumble + clack) * 0.75f, -1f, 1f);
        }
        var c = AudioClip.Create("Sfx_Conveyor", n, 1, Rate, false);
        c.SetData(d, 0);
        return c;
    }

    // 알림음: 띵-동 (두 음)
    static AudioClip MakeChime()
    {
        int n = (int)(Rate * 0.7f);
        var d = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / Rate;
            float a = Mathf.Exp(-t * 7f) * (Mathf.Sin(2 * Mathf.PI * 1046.5f * t) + 0.3f * Mathf.Sin(2 * Mathf.PI * 2093f * t));
            float t2 = t - 0.16f;
            float b = t2 < 0f ? 0f : Mathf.Exp(-t2 * 5f) * Mathf.Clamp01(t2 / 0.004f) * (Mathf.Sin(2 * Mathf.PI * 784f * t2) + 0.3f * Mathf.Sin(2 * Mathf.PI * 1568f * t2));
            d[i] = Mathf.Clamp((a * Mathf.Clamp01(t / 0.004f) + b) * 0.4f, -1f, 1f);
        }
        var c = AudioClip.Create("Sfx_Chime", n, 1, Rate, false);
        c.SetData(d, 0);
        return c;
    }

    // 버튼: 딸깍(기계음) + 삑(전자음)
    static AudioClip MakeButton()
    {
        int n = (int)(Rate * 0.25f);
        var d = new float[n];
        var rnd = new System.Random(3);
        float hp = 0f, prev = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / Rate;
            float noise = (float)(rnd.NextDouble() * 2 - 1);
            hp = 0.6f * (hp + noise - prev); prev = noise;
            float click = hp * Mathf.Exp(-t * 400f) * 0.9f;
            float beepEnv = t < 0.02f ? 0f : Mathf.Clamp01((t - 0.02f) / 0.005f) * Mathf.Exp(-(t - 0.02f) * 18f);
            float beep = (Mathf.Sin(2 * Mathf.PI * 1320f * t) * 0.6f + Mathf.Sin(2 * Mathf.PI * 2640f * t) * 0.15f) * beepEnv * 0.5f;
            d[i] = Mathf.Clamp(click + beep, -1f, 1f);
        }
        var c = AudioClip.Create("Sfx_Button", n, 1, Rate, false);
        c.SetData(d, 0);
        return c;
    }
}
