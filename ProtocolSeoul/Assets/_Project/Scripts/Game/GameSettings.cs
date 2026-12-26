using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ProtocolSeoul.Game
{
    // ESC 설정 창 값 (C214, 사용자 12/20 요청): 음량 3종 · 말풍선 속도 · 화면 모드 · 해상도. PlayerPrefs에 둬서 껐다 켜도 남음
    //   전체 음량 = AudioListener.volume, 효과음 = 효과음 AudioSource.volume, 배경음 = 배경음 소리가 생기면 그 AudioSource에 Bgm을 씀 (지금 배경음 없음)
    //   말풍선 속도 = 스토리 대사 한 줄이 떠 있는 시간 배율 (느림 1.5배 · 보통 1배 · 빠름 0.6배, 가정)
    // C229 (받은 QA 261213 김도경 4): Unity 6.7 경고 UAL0010 · UAL0013 없앰. 정적 값은 지금처럼 남김 (자동 정리 안 함, 동작 그대로)
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class GameSettings
    {
        // 확인 실행은 -settingskey <앞말>로 다른 키를 씀 (실제 플레이 설정을 건드리지 않음)
        public static string Prefix = "settings.";

        public static float Master = 1f, Bgm = 1f, Sfx = 1f;
        public static bool Mute;          // C229: 테스트 실행 소리 끔 (CheckpointGame.Awake에서 정함, 저장 안 함)
        public static bool MuteKeepsVolume; // C246: 소리를 끄되 음량 숫자는 실제 값으로 둠 (-settingscheck가 숫자를 확인함)
        public static int TalkSpeed = 1; // 0 느림 · 1 보통 · 2 빠름
        public static bool Fullscreen = true;
        public static int ResW, ResH;    // 0이면 모니터 크기

        public static readonly string[] TalkNames = { "느림", "보통", "빠름" };
        static readonly float[] TalkScales = { 1.5f, 1f, 0.6f };
        public static float TalkScale => TalkScales[Mathf.Clamp(TalkSpeed, 0, TalkScales.Length - 1)];

        public static void Load()
        {
            Master = PlayerPrefs.GetFloat(Prefix + "master", 1f);
            Bgm = PlayerPrefs.GetFloat(Prefix + "bgm", 1f);
            Sfx = PlayerPrefs.GetFloat(Prefix + "sfx", 1f);
            TalkSpeed = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "talk", 1), 0, TalkScales.Length - 1);
            Fullscreen = PlayerPrefs.GetInt(Prefix + "fullscreen", 1) != 0;
            ResW = PlayerPrefs.GetInt(Prefix + "resw", 0);
            ResH = PlayerPrefs.GetInt(Prefix + "resh", 0);
        }

        public static void Save()
        {
            PlayerPrefs.SetFloat(Prefix + "master", Master);
            PlayerPrefs.SetFloat(Prefix + "bgm", Bgm);
            PlayerPrefs.SetFloat(Prefix + "sfx", Sfx);
            PlayerPrefs.SetInt(Prefix + "talk", TalkSpeed);
            PlayerPrefs.SetInt(Prefix + "fullscreen", Fullscreen ? 1 : 0);
            PlayerPrefs.SetInt(Prefix + "resw", ResW);
            PlayerPrefs.SetInt(Prefix + "resh", ResH);
            PlayerPrefs.Save();
        }

        // 확인 실행 끝에 그 앞말의 키만 지움
        public static void ClearKeys()
        {
            foreach (var k in new[] { "master", "bgm", "sfx", "talk", "fullscreen", "resw", "resh" }) PlayerPrefs.DeleteKey(Prefix + k);
            PlayerPrefs.Save();
        }

        // 해상도 고르기 목록: 16:9 크기 중 모니터 안에 드는 것 + 모니터 크기 (작은 것부터)
        public static List<Vector2Int> Resolutions()
        {
            int sw = Display.main.systemWidth, sh = Display.main.systemHeight;
            var list = new[] { new Vector2Int(1280, 720), new Vector2Int(1600, 900), new Vector2Int(1920, 1080), new Vector2Int(2560, 1440), new Vector2Int(3840, 2160) }
                .Where(r => r.x <= sw && r.y <= sh).ToList();
            var native = new Vector2Int(sw, sh);
            if (!list.Contains(native)) list.Add(native);
            return list.OrderBy(r => r.x * r.y).ToList();
        }

        // 지금 고른 해상도 (저장 값이 없거나 목록에 없으면 모니터 크기)
        public static Vector2Int Resolution
        {
            get
            {
                var list = Resolutions();
                var want = new Vector2Int(ResW, ResH);
                return list.Contains(want) ? want : list[list.Count - 1];
            }
        }

        public static void ApplyAudio(AudioSource sfx)
        {
            // 테스트 실행(-mute · 확인 실행) 소리 끔은 여기 한 곳. AudioListener에 걸어서 AudioSource가 늘어도 모두 꺼짐. 저장값 Master는 그대로
            //   보통: 전체 음량 0 (C229) / -settingscheck: 음량 숫자는 그대로 두고 전체 재생을 멈춤 (C246)
            AudioListener.volume = Mute && !MuteKeepsVolume ? 0f : Mathf.Clamp01(Master);
            AudioListener.pause = Mute && MuteKeepsVolume;
            if (sfx != null) { sfx.volume = Mathf.Clamp01(Sfx); sfx.mute = Mute; }
        }

        // 전체 화면 = 테두리 없는 전체 창 (예전 시작 화면과 같음). 창 = 고른 해상도 창. 모니터 크기와 같으면 창은 모니터의 80% (예전 F11 창과 같음)
        public static void ApplyScreen()
        {
            int sw = Display.main.systemWidth, sh = Display.main.systemHeight;
            var r = Resolution;
            if (Fullscreen) { Screen.SetResolution(r.x, r.y, FullScreenMode.FullScreenWindow); return; }
            if (r.x >= sw || r.y >= sh)
            {
                int ww = Mathf.RoundToInt(Mathf.Min(sw * 0.8f, sh * 0.8f * 16f / 9f));
                r = new Vector2Int(ww, Mathf.RoundToInt(ww * 9f / 16f));
            }
            Screen.SetResolution(r.x, r.y, FullScreenMode.Windowed);
        }
    }
}
