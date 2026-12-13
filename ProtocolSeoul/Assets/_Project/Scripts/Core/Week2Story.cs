using System;
using System.Collections.Generic;

namespace ProtocolSeoul
{
    // 2주차 스토리 상태 (C147). 세이브 파일에 그대로 저장됨 (SaveData.Week2) → 다음 일차로 이어짐
    [Serializable]
    public class Week2State
    {
        public int Food = Week2Temp.FoodStart; // 식량 (배급 포인트와 따로, 임시값)
        public int HanTrade = -1;   // 6일차 한00: -1 아직 없음 · 0 교환하지 않음 · 1 교환함
        public int KimAnswer;       // 7일차 김00: 0 아직 없음 · 1~3 선택지 번호
        public int ParkHide = -1;   // 8일차 박00: -1 아직 없음 · 0 숨겨주지 않음 · 1 숨겨줌
        public int HanShare = -1;   // 9일차 한00 (8일차에 숨겨줬을 때): -1 없음 · 0 나눠주지 않음 · 1 나눠줌
        public bool HanReward;      // 9일차 한00 (숨겨주지 않았을 때): 식량 +4 받음
        public bool GovMet;         // 10일차 정부여자 홍보를 들음

        // 엔딩 조건 (원문 그대로). 몇 개가 모여야 엔딩인지는 빈칸 14 → 기록만 함
        public bool AllyCond1 => HanTrade == 1;   // 동맹 엔딩 조건 1 (한00엔딩)
        public bool AllyCond2 => ParkHide == 0;   // 동맹 엔딩 조건 2 (한00엔딩)
        public bool BunkerCond1 => ParkHide == 1; // 벙커 엔딩 조건 1 (박00엔딩)
        public bool HanDead => HanShare == 0;     // 한00 사망 (9일차 나눠주지 않음)

        public string ConditionText
        {
            get
            {
                var c = new List<string>();
                if (AllyCond1) c.Add("동맹 1");
                if (AllyCond2) c.Add("동맹 2");
                if (BunkerCond1) c.Add("벙커 1");
                if (HanDead) c.Add("한00 사망");
                return c.Count == 0 ? "없음" : string.Join(" · ", c);
            }
        }

        public Week2State Clone() => (Week2State)MemberwiseClone();
        public override string ToString() => $"식량 {Food} · 한00교환 {HanTrade} · 김00 {KimAnswer} · 박00숨김 {ParkHide} · 한00나눔 {HanShare} · 보상 {HanReward} · 정부여자 {GovMet} · 조건 [{ConditionText}]";
    }

    // 2주차 스토리 이벤트 (2주차 기획 원문 261130 스토리, C145 2절). 대사는 원문 문장 그대로.
    // 원문에 대사가 없는 장면은 원문 요약을 짧은 대사로 씀 ("대사 임시" 주석). "(" 로 시작하는 줄은 장면 설명
    public static class Week2Story
    {
        public const string Han6 = "han6", Kim7 = "kim7", Park8 = "park8", Han9 = "han9", Gov10 = "gov10";
        public static readonly string[] Ids = { Han6, Kim7, Park8, Han9, Gov10 };
        public static bool Is(string story) => story != null && Array.IndexOf(Ids, story) >= 0;
        public static string Speaker(string id) => id switch { Han6 or Han9 => "한00", Kim7 => "김00", Park8 => "박00", _ => "정부여자" };
        public static int Portrait(string id) => id switch { Han6 or Han9 => Week2Temp.HanPortrait, Kim7 => Week2Temp.KimPortrait, Park8 => Week2Temp.ParkPortrait, _ => Week2Temp.GovPortrait };
        // 6일차에 교환하지 않으면 "다시는 찾아오지 않음" → 9일차 한00은 6일차에 교환했을 때만 옴 (C145 X1·X2·X3 임시 결정)
        public static bool Comes(string id, Week2State s) => id != Han9 || (s != null && s.HanTrade == 1);
        // 선택지 없이 말만 하고 스스로 나가는 인물
        public static bool TalkOnly(string id) => id == Gov10;
        public static bool HiddenPark(Week2State s) => s != null && s.ParkHide == 1;

        public class Event
        {
            public List<(bool player, string text)> Lines = new();
            public string[] Choices = Array.Empty<string>();   // 선택 버튼 글자 (원문)
            public string[] Says = Array.Empty<string>();      // 고른 뒤 대화 로그의 플레이어 말
            public List<(bool player, string text)>[] Replies = Array.Empty<List<(bool, string)>>();
        }

        static List<(bool, string)> L(params string[] npc)
        {
            var l = new List<(bool, string)>();
            foreach (var s in npc) l.Add((false, s));
            return l;
        }

        public static Event Get(string id, Week2State s)
        {
            switch (id)
            {
                case Han6:
                    return new Event
                    {
                        // 원문 "한00이 와서 개인 물자를 요구 (본인 정보와 교환)" — 대사 임시
                        Lines = L("(한00이 와서 개인 물자를 요구함)", "당신 개인 물자를 좀 나눠 주시오. 대신 내가 아는 바깥 정보를 주겠소."),
                        Choices = new[] { "교환한다.", "교환하지 않는다." },
                        Says = new[] { "교환한다.", "교환하지 않는다." },
                        Replies = new[]
                        {
                            // 원문 정보 내용을 한00의 말로 (대사 임시)
                            L("바깥에도 개인 벙커가 있소. 나도 거기서 물자를 구하러 온 거요.",
                              "외부인이라고 마냥 나쁜 게 아니고, 사람이라고 마냥 착하지 않소.",
                              "요즘은 사람이 외부인보다 더 무섭소."),
                            L("(한00은 다시는 찾아오지 않음)"),
                        },
                    };
                case Kim7:
                    return new Event
                    {
                        Lines = L("(김00이 와서 바깥의 상황을 공유함)", "어떤 세상이 되면 좋을것 같아?"),
                        Choices = new[] { "나만 잘 살면 뭐든 상관 없음", "이왕이면 모두 잘 살면 좋겠음", "침묵" },
                        Says = new[] { "나만 잘 살면 뭐든 상관 없음", "이왕이면 모두 잘 살면 좋겠음", "(침묵)" },
                        Replies = new[]
                        {
                            L("바깥에선 서로 살기위해 싸워서 보기 힘들때가 많아", "이젠 사람이어도 피하게 돼"),
                            L("바깥에선 서로 살기위해 싸워서 보기 힘들때가 많아", "이젠 사람이어도 피하게 돼"),
                            L("바깥에선 서로 살기위해 싸워서 보기 힘들때가 많아", "이젠 사람이어도 피하게 돼"),
                        },
                    };
                case Park8:
                    return new Event
                    {
                        // 원문 "문을 닫기 전 다급하게 달려오며 숨겨달라고 하는 박00" — 대사 임시
                        Lines = L("(문을 닫기 전 다급하게 달려오는 박00)", "제발 숨겨 주세요! 잠깐이면 돼요!"),
                        Choices = new[] { "숨겨준다", "숨겨주지 않는다" },
                        Says = new[] { "숨겨준다", "숨겨주지 않는다" },
                        Replies = new[]
                        {
                            L("(박00을 숨기고 잠시후 한00이 두리번거리다 돌아감)", "감사합니다. 후에 꼭 보답하겠습니다."),
                            L("(그대로 도망치는 박00)"),
                        },
                    };
                case Han9:
                    if (HiddenPark(s))
                        return new Event
                        {
                            // 원문 "음식을 나누어줄수 있는지 물어봄 (전과 다르게 낮은 자세)" — 대사 임시
                            Lines = L("(만신창이가 된 한00)", "음식을… 조금만 나눠 줄 수 있겠습니까? 부탁입니다."),
                            Choices = new[] { "나눠준다.", "나눠주지 않는다" },
                            Says = new[] { "나눠준다.", "나눠주지 않는다" },
                            Replies = new[]
                            {
                                L("고맙습니다… 정말 고맙습니다.", "(감사인사 후 나감)"), // 대사 임시
                                L("(한00은 다시는 오지 않음)"),
                            },
                        };
                    // 원문 "전에 나눠준 음식에 대한 보상 · 식량 + 4" — 대사 임시
                    return new Event { Lines = L("전에 나눠 준 음식, 그 보답이오.", "(전에 나눠준 음식에 대한 보상)") };
                default: // Gov10 — 원문 요약 3줄을 대사로 (대사 임시)
                    return new Event
                    {
                        Lines = L("(갑자기 일이 바빠진 검역소에 정부여자가 옴)",
                                  "일이 많이 바빠 보이네요.",
                                  "AI 도구가 있으면 이런 일이 훨씬 편해져요. 서류 대조도 금방이고요.",
                                  "곧 배포될 예정이니 조금만 기다려 주세요."),
                    };
            }
        }

        // 선택 결과를 상태에 적고 기록 글자(제목 · 내용)를 돌려줌 (확인 실행 로그용. 화면에 띠로 띄우지 않음, C159). pick = 0부터, 선택지가 없으면 -1
        public static (string head, string why) Apply(string id, int pick, Week2State s)
        {
            switch (id)
            {
                case Han6:
                    s.HanTrade = pick == 0 ? 1 : 0;
                    if (pick == 0) { s.Food += Week2Temp.HanTradeFood; return ("선택 기록 — 한00 교환함", $"식량 {Week2Temp.HanTradeFood} (식량 {s.Food}) · 동맹 엔딩 조건 1"); }
                    return ("선택 기록 — 한00 교환하지 않음", "다시는 찾아오지 않음");
                case Kim7:
                    s.KimAnswer = pick + 1;
                    return ($"선택 기록 — 김00 선택 {pick + 1}", "결과 없음 (성향 파악 잡담)");
                case Park8:
                    s.ParkHide = pick == 0 ? 1 : 0;
                    return pick == 0 ? ("선택 기록 — 박00 숨겨줌", "벙커 엔딩 조건 1 (박00엔딩)") : ("선택 기록 — 박00 숨겨주지 않음", "동맹 엔딩 조건 2 (한00엔딩)");
                case Han9:
                    if (HiddenPark(s))
                    {
                        s.HanShare = pick == 0 ? 1 : 0;
                        if (pick == 0) { s.Food += Week2Temp.HanShareFood; return ("선택 기록 — 한00에게 나눠줌", $"식량 {Week2Temp.HanShareFood} (식량 {s.Food})"); }
                        return ("선택 기록 — 한00에게 나눠주지 않음", "다시는 오지 않음 (한00 사망)");
                    }
                    if (!s.HanReward) { s.HanReward = true; s.Food += Week2Temp.HanRewardFood; }
                    return ("기록 — 한00의 보상", $"식량 +{Week2Temp.HanRewardFood} (식량 {s.Food})");
                default:
                    s.GovMet = true;
                    return ("기록 — 정부여자", "AI 도구 홍보 후 나감");
            }
        }

        // 정산 화면 한 줄 (그날 이벤트 결과). 없으면 null
        public static string Summary(int day, Week2State s)
        {
            switch (day)
            {
                case 6:
                    return s.HanTrade == 1 ? $"한00 — 교환함: 식량 {Week2Temp.HanTradeFood} · 동맹 엔딩 조건 1"
                        : s.HanTrade == 0 ? "한00 — 교환하지 않음: 다시는 찾아오지 않음" : null;
                case 7:
                    return s.KimAnswer > 0 ? $"김00 — 선택 {s.KimAnswer}) {Get(Kim7, s).Choices[s.KimAnswer - 1]}" : null;
                case 8:
                    return s.ParkHide == 1 ? "박00 — 숨겨줌: 벙커 엔딩 조건 1"
                        : s.ParkHide == 0 ? "박00 — 숨겨주지 않음: 동맹 엔딩 조건 2" : null;
                case 9:
                    if (s.HanTrade != 1) return $"한00 — 오지 않음 ({Fmt.DayName(6)}에 교환하지 않음)";
                    return s.HanShare == 1 ? $"한00 — 나눠줌: 식량 {Week2Temp.HanShareFood}"
                        : s.HanShare == 0 ? "한00 — 나눠주지 않음: 다시는 오지 않음 (한00 사망)"
                        : s.HanReward ? $"한00 — 전에 나눠준 음식에 대한 보상: 식량 +{Week2Temp.HanRewardFood}" : null;
                case 10:
                    return s.GovMet ? "정부여자 — 일이 바빠 보이는 점 언급, AI 도구 홍보 후 나감" : null;
            }
            return null;
        }
    }
}
