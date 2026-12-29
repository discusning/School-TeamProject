using System;
using System.IO;
using UnityEngine;

namespace ProtocolSeoul
{
    // 세이브 (4차 회의 261124 A2·안건 4). 저장 시점은 기획에 없어 자동 저장 (가정):
    //   일차 시작 안내 화면이 뜰 때 + 방문자 1명 처리를 마치고 다음으로 넘어갈 때.
    // 방문자는 seed·일차·진00 처분으로 다시 만들면 똑같이 나옴 → 방문자 대신 seed와 판정 기록만 저장.
    [Serializable]
    public class SaveData
    {
        public const int CurrentVersion = 1;
        public int Version = CurrentVersion;
        public string SavedAt;         // 저장한 시각 (표시용)
        public int DayIndex;           // 0 = 1일차
        public bool InDay;             // false = 일차 시작 안내 화면, true = 근무 중
        public int VisitorIndex;       // 근무 중: 다음에 볼 방문자 번호 (0부터). 방문자 수와 같으면 정산 화면
        public int VisitorCount;       // 표시용
        public int Seed;
        // 방문자를 뽑는 방식 (C293). 0 = 정밀 · 심층 도장 위조를 넣기 전 (예전 저장 파일엔 없음 → 0), 1 = 지금. 근무 중에 저장한 날은 저장할 때의 방식으로 다시 뽑아야 같은 방문자가 나옴
        public const int CurrentDraw = 1;
        public int Draw;
        public int RunTotal;           // 누적 배급 (이 일차 정산 전)
        public string JinChoice = "";  // 진00 처분 ("" = 아직 없음)
        public string DayJinChoice = ""; // 이 일차 방문자를 만들 때의 진00 처분
        public int KangChoice = -1;    // 4일차 강00 처분 (-1 = 없음)
        public bool KangSuicide;
        public int[] Chosen = Array.Empty<int>(); // 방문자 번호별 판정 (Verdict 값, -1 = 판정 없음)
        public Week2State Week2 = new();   // 2주차 스토리 선택 · 식량 · 엔딩 조건 (C147). 예전 저장 파일엔 없음 → 기본값
        public AiUse Ai = new();   // 날마다 임시통행증 AI 검사 사용 기록 (C277, 12일차~). 예전 저장 파일엔 없음 → 빈 기록

        public static string DefaultPath => Path.Combine(Application.persistentDataPath, "save.json");

        public string ToJson() => JsonUtility.ToJson(this, true);

        // 읽을 수 없거나 버전이 다르면 null (새 게임으로 시작)
        public static SaveData FromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            try
            {
                var s = JsonUtility.FromJson<SaveData>(json);
                return s != null && s.Version == CurrentVersion ? s : null;
            }
            catch (ArgumentException) { return null; }
        }

        public static SaveData Load(string path) => path != null && File.Exists(path) ? FromJson(File.ReadAllText(path)) : null;

        public void Write(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, ToJson());
            if (File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
        }
    }
}
