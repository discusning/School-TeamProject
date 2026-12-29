using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ProtocolSeoul
{
    // 하루 설정 — 기획 팀원이 코드 없이 숫자를 바꿀 수 있게 에셋으로 둔다 (보고서 8장 설계 원칙).
    // 에셋 위치: Assets/_Project/Resources/Days/Day1.asset ... (Unity 메뉴 Protocol Seoul > Setup Project가 처음 한 번 만듦)
    [CreateAssetMenu(menuName = "Protocol Seoul/Day Config", fileName = "Day")]
    public class DayConfig : ScriptableObject
    {
        [Tooltip("몇 일차")] public int Day = 1;
        [Tooltip("하루 방문자 수 (5~9)")] [Range(1, 15)] public int VisitorCount = 6;
        [Tooltip("방문자 1명에게 오류를 심을 확률")] [Range(0f, 1f)] public float ErrorRate = 0.4f;
        [Tooltip("이날 켜진 규칙 (= 심을 수 있는 오류)")] public List<ErrorKind> Rules = new();
        [Tooltip("하루 시작 때 보여 줄 오늘의 지시")] [TextArea(2, 5)] public string Briefing = "";
        [Tooltip("위쪽에 짧게 보일 오늘의 규칙")] public string RuleShort = "";
        [Tooltip("대본 인물 자리 (스토리 확정 뒤 사용, 지금은 비움)")] public List<string> ScriptedVisitors = new();
        // 도구 (2주차 원문 261130, C146): 온도계 7일차~, 청진기 10일차~
        [Tooltip("온도계: 체온 37.1~40일 때 다시 재기 (7일차~)")] public bool Thermometer;
        [Tooltip("청진기: 폐잡음이 애매할 때 다시 듣기 (10일차~)")] public bool Stethoscope;

        // 3주차 (C276): 정밀 검역 소견서를 내는 사람. 11 · 12일차 서울지역 외 사람 → 13일차~ 서울사람 (서울지역 외 사람은 심층)
        [Tooltip("정밀 검역 소견서를 내는 사람: 끄면 서울지역 외 사람 (11 · 12일차), 켜면 서울사람 (13일차~)")] public bool DetailSeoul;
        // 3주차 2일~ (C277): 펼친 임시통행증의 AI 검사 버튼
        [Tooltip("임시통행증 AI 검사 버튼 (12일차~)")] public bool PassAi;

        // 게임 속 날짜: 일차에서 계산 (C264, 주말 이틀 건너뜀). 에셋에 따로 적지 않음
        public DateTime Today => GameCalendar.DateOf(Day);
        public bool Has(ErrorKind k) => Rules.Contains(k);

        // 화면 왼쪽 위 날짜 = 임시통행증 정상 발급일 (C060, 사용자 2026-11-23 "2일차-2050.03.02" 형식)
        // C191 (4차 회의 261201 안건 2): 일차 표기 "N주차 N일" → "2주차 5일-2050.03.12"
        // C226 (받은 QA 261222): 하이픈 대신 " · " → "1주차 1일 · 2050.03.01" (하루 시작 창 · 위쪽 날짜 같은 글)
        public string DayLabel => $"{Fmt.DayName(Day)} · {Fmt.Date(Today)}";
        public string DayName => Fmt.DayName(Day);
        // 화면에 내는 안내 글 · 규칙 글: 원문 속 "N일차"를 "N주차 N일"로 (Briefing · RuleShort 원문은 그대로 둠, C191)
        public string BriefingText => Fmt.Days(Briefing);
        public string RuleText => Fmt.Days(RuleShort);
        // 위쪽 바 · 하루 시작 창 · 매뉴얼 머리 칸의 한 줄. C255 (12/24 사용자 "'오늘의 규칙: + 혈압'이 무슨 말인지 모르겠음"): "+" 대신 그날 추가된 규칙임을 글로 (1일차는 추가가 아니라 전부)
        public string RuleLine => (Day <= 1 || SameRules ? "오늘의 규칙: " : "오늘 추가된 규칙: ") + RuleText;

        // 추가된 규칙이 없는 날 (C276 12 · 14 · 15일차): 규칙 한 줄이 "N일차와 같음"으로 끝남
        public bool SameRules => SameAs.IsMatch(RuleShort ?? "");

        // C229 (받은 QA 261213 김도경 6): 일차 선택으로 바로 들어오면 "…: N일차와 같음" 줄만으로는 그날 규칙을 모름 →
        //   그 줄 대신 N일차 안내 글 전체를 붙임 (N일차 안내에도 "같음" 줄이 있으면 또 펼침). 그날 새 줄이 먼저, 펼친 줄은 뒤. 같은 줄은 한 번만.
        //   Briefing 원문은 그대로 (이어서 하는 날은 지금처럼 BriefingText)
        static readonly System.Text.RegularExpressions.Regex SameAs = new(@"(\d+)일차[와과] 같음\s*$");
        public bool RefersEarlier => (Briefing ?? "").Split('\n').Any(l => SameAs.IsMatch(l));

        public static List<string> FullBriefingLines(IList<DayConfig> days, int index)
        {
            var outLines = new List<string>();
            void Add(int i, int depth)
            {
                if (i < 0 || i >= days.Count || depth > days.Count) return;
                var refs = new List<int>();
                foreach (var raw in (days[i].Briefing ?? "").Split('\n'))
                {
                    string line = raw.TrimEnd('\r');
                    var m = SameAs.Match(line);
                    if (m.Success)
                    {
                        int k = -1, n = int.Parse(m.Groups[1].Value);
                        for (int j = 0; j < days.Count; j++) if (days[j].Day == n) k = j;
                        if (k >= 0 && k != i) { refs.Add(k); continue; }
                    }
                    if (line.Trim().Length > 0 && !outLines.Contains(line)) outLines.Add(line);
                }
                foreach (int k in refs) Add(k, depth + 1);
            }
            Add(index, 0);
            return outLines;
        }

        public static string FullBriefingText(IList<DayConfig> days, int index) => Fmt.Days(string.Join("\n", FullBriefingLines(days, index)));

        // 이날 나오는 자료 (C058 항목 3 표. 검역 소견서는 3차 회의록 "2일차부터 추가"를 따름, C060)
        // 주민등록 DB: 2일차~ (1일차 DB 없음)
        public bool HasDatabase => Has(ErrorKind.NotInDatabase) || Has(ErrorKind.IdDigitMismatch) || Has(ErrorKind.AddressMismatch) || Has(ErrorKind.BirthMismatch);
        // 검역 소견서: 2일차~
        public bool HasCert => Has(ErrorKind.QuarantineMissing) || Has(ErrorKind.QuarantineExpired);
        // 입성 사유서: 3일차~
        public bool HasPermit => Has(ErrorKind.EntryMissing) || Has(ErrorKind.EntryNameMismatch) || Has(ErrorKind.EntryReasonDenied) || Has(ErrorKind.EntryDestMismatch);
        // 위조 판별: 5일차~
        public bool HasForgery => Has(ErrorKind.ForgedStamp) || Has(ErrorKind.CertStampForged);
        // 2주차 — 검역 소견서(간이) 검사. C207 (윤신재 확정 초안 6-1): 체온 7일차~ · 맥박 9일차~ · 혈압 10일차~ (전에는 6일차에 셋 다)
        public bool HasTemp => Has(ErrorKind.TempFever) || Has(ErrorKind.TempKill);
        public bool HasPulse => Has(ErrorKind.PulseDeny) || Has(ErrorKind.PulseKill);
        public bool HasBp => Has(ErrorKind.BpDeny) || Has(ErrorKind.BpKill);
        // 간이 검사 칸이 열린 날 (체온 · 맥박 · 혈압 중 하나라도)
        public bool HasVitals => HasTemp || HasPulse || HasBp;
        // 검역 소견서 검사날짜가 오늘이어야 함: 2일차~ (회신 261202, C178)
        public bool CertToday => Has(ErrorKind.CertNotToday);
        // 범죄DB (죄명 · 처분 결과 표시, 폭력 → 사살): 9일차~
        public bool HasCrimeDb => Has(ErrorKind.CriminalViolent);
        // 정밀 검역 소견서: 11일차~ (3주차 원문, C276. 내는 사람은 DetailSeoul)
        public bool HasDetail => Has(ErrorKind.DetailMissing) || Has(ErrorKind.DetailNameMismatch) || Has(ErrorKind.DetailNotToday) || Has(ErrorKind.DetailStampForged) || Has(ErrorKind.LungNoise);

        // 심층 검역 소견서 (서울지역 외 사람): 13일차~ (3주차 원문, C276)
        public bool HasDeep => Has(ErrorKind.DeepMissing) || Has(ErrorKind.DeepNameMismatch) || Has(ErrorKind.DeepNotToday) || Has(ErrorKind.DeepStampForged);

        // 임시통행증 글줄. 생년월일은 모든 일차 (C060 가정: 2일차~ 목록에 없는 것을 뺀 근거로 보지 않음).
        // 범죄기록은 범죄 이력 거부가 켜진 날~ (C207 초안 6-1 "4일 범죄 이력 거부 (DB 범죄기록 칸)". 전에는 2일차~, 스토리 261122)
        public Field[] PassFields => Has(ErrorKind.CriminalRecord)
            ? new[] { Field.Name, Field.ResidentId, Field.BirthDate, Field.Address, Field.CriminalRecord, Field.IssueDate }
            : new[] { Field.Name, Field.ResidentId, Field.BirthDate, Field.Address, Field.IssueDate };

        // 기본 15일 (Resources/Days/Day1~15.asset이 없을 때 · ProjectSetup.ResetDays가 에셋에 다시 씀). 규칙이 하루에 하나씩 늘어남 (페이퍼 플리즈 방식)
        // C207: 윤신재 확정 초안 4차 과제 6-1 "요소 분배" (2026-12-19, 12/02 답 · 전 빌드 규칙보다 우선)
        //   1주차 1일 임시통행증 · 얼굴, 서울 사람만 / 2일 주민등록 DB, 모든 도시 / 3일 입성 사유서 / 4일 범죄 이력 거부 / 5일 위조문서 · 신고
        //   2주차 1일 검역 소견서 서류 확인 (있는가 · 이름 · 검사일) / 2일 체온 / 3일 온도계 / 4일 맥박 / 5일 혈압
        // 입성 사유 허용 5개 (초안 6-2)
        public const string ReasonLine = "입성 사유 허용: 가족 합류 · 의료 치료 · 배정 근무 · 거주지 귀환 · 배급품 수령";
        // 검역 소견서 일차 안내 (초안 6-3 "일차 안내" 수정 문구). C221: 하루 시작 창 일차 안내 글 괄호 없음 (사용자 2026-12-20) — 괄호 안 설명은 ":" · " · "로 이음
        public const string CertBriefLine = "검역 소견서 필수: 오늘 검사한 것만";
        // 체온 기준 (초안 6-3 "규칙 및 매뉴얼" 수정 문구 그대로. 저체온 구간은 초안에 없어 방문자에게 심지 않음, C207 가정)
        public const string TempLine = "체온 36.0 ~ 37.0 통과 / 37.1 ~ 39.9 거부 / 40.0 이상 사살";
        public const string PulseLine = "맥박: 60 ~ 100 통과 · 40 ~ 59, 101 ~ 140 거부 · 39 이하, 141 이상 사살";
        public const string BpLine = "혈압 앞 숫자: 90 ~ 139 통과 · 70 ~ 89, 140 ~ 179 거부 · 69 이하, 180 이상 사살";
        // C213: 매뉴얼 표 줄 (부분 · 설명 · 판단 중 설명 칸). 위 기준 줄 값 그대로, 괄호 없이 거부 줄 · 사살 줄로 나눔
        public const string TempDenyRow = "체온 37.1 ~ 39.9", TempKillRow = "체온 40.0 이상";
        public const string PulseDenyRow = "맥박 40 ~ 59, 101 ~ 140", PulseKillRow = "맥박 39 이하, 141 이상";
        public const string BpDenyRow = "혈압 앞 숫자 70 ~ 89, 140 ~ 179", BpKillRow = "혈압 앞 숫자 69 이하, 180 이상";
        // 5일차 안내 글: 스토리 261122 5일차 글머리 + 초안 6-1 분배 (검역 소견서는 2주차 1일~ 이라 뺌)
        public const string Day5Briefing = "위조서류를 발견한 정부는 DB에 위조문서 규칙을 추가\n신고 버튼 활성화 · 문서위조는 범죄\n임시통행증: 이름, 얼굴, 주민번호, 주소, 범죄기록\n입성 사유서: 이름, 사유\n" + ReasonLine + "\n위조문서 판별: 선별소 도장\nDB에 범죄 이력이 있으면 거부";

        public static List<DayConfig> Defaults()
        {
            var d1 = new[] { ErrorKind.OutsiderAppearance, ErrorKind.PassMissing, ErrorKind.PassDateWrong, ErrorKind.AgeMismatch, ErrorKind.PhotoMismatch, ErrorKind.SpokenNameMismatch, ErrorKind.NotSeoul };
            // 2일차: DB 복구 · 모든 도시. 검역 소견서는 2주차 1일(6일차)로 옮김 (C207. 전에는 2일차~, 3차 회의록 261117)
            var d2 = new List<ErrorKind> { ErrorKind.NotInDatabase, ErrorKind.IdDigitMismatch, ErrorKind.AddressMismatch, ErrorKind.OutsiderAppearance, ErrorKind.PassMissing, ErrorKind.PassDateWrong };
            var d3 = new List<ErrorKind>(d2) { ErrorKind.EntryMissing, ErrorKind.EntryNameMismatch, ErrorKind.EntryReasonDenied, ErrorKind.EntryDestMismatch };
            // 4일차: 범죄 이력 거부 (C207. 전에는 3일차~)
            var d4 = new List<ErrorKind>(d3) { ErrorKind.CriminalRecord };
            // 5일차: 위조문서 판별은 선별소 도장만 (검역 소견서가 아직 없음). 검역 소견서 도장 위조는 소견서가 나오는 6일차~ (C207 가정)
            var d5 = new List<ErrorKind>(d4) { ErrorKind.ForgedStamp };
            var days = new List<DayConfig>
            {
                Make(1, 6, 0.4f, "서울 사람이고 얼굴과 통행증에 이상이 없으면 통과",
                    "통과, 거부, 사살 버튼 활성화\n주민등록 DB 없음\n얼굴과 임시통행증을 보고 판단", d1),
                Make(2, 7, 0.45f, "통행증이 주민등록 DB와 다르면 거부, DB에 없으면 사살 · 모든 도시 사람 입성 가능",
                    "주민등록 DB 복구\n임시통행증: 이름, 얼굴, 주민번호, 주소\nDB복구로 모든 도시 사람 받을 수 있음.", d2.ToArray()),
                Make(3, 8, 0.5f, "입성 사유서가 없거나 이름 · 사유 · 목적지가 맞지 않으면 거부",
                    "주민등록 DB 정상 가동\n임시통행증: 이름, 얼굴, 주민번호, 주소\n입성 사유서: 이름, 사유\n" + ReasonLine, d3.ToArray()),
                Make(4, 8, 0.5f, "범죄 DB에 범죄 이력이 있으면 거부",
                    "주민등록 DB 정상 가동\n임시통행증: 이름, 얼굴, 주민번호, 주소, 범죄기록\n입성 사유서: 이름, 사유\n" + ReasonLine + "\nDB에 범죄 이력이 있으면 거부", d4.ToArray()),
                Make(5, 8, 0.5f, "통행증의 선별소 도장이 없거나 위조됐으면 신고",
                    Day5Briefing, d5.ToArray()),
            };
            days[2].ScriptedVisitors = new List<string> { "kang", "jin" };
            days[3].ScriptedVisitors = new List<string> { VisitorGenerator.KangForged };
            days.AddRange(Week2(d5));
            days.AddRange(Week3(days[9].Rules));
            return days;
        }

        // 2주차 6~10일차 (C207 초안 6-1). 인원 · 오류 비율은 Week2Temp (임시값)
        // 6일차: 검역 소견서 서류 확인 (있는가 · 이름이 DB와 같은가 · 검사일 오늘) + 검역 소견서 도장 위조 / 7일차: + 체온 / 8일차: + 온도계
        // 9일차: + 맥박 · 범죄DB (폭력 → 사살, 초안에 없어 전 규칙 그대로 둠) / 10일차: + 혈압 (정밀 검역 소견서 · 청진기는 3주차 이후, C188)
        public const string Day6Briefing = "임시통행증 · 입성 사유서: 5일차와 같음\n" + CertBriefLine + "\n검역 소견서 이름이 DB와 일치하는가?\n위조문서 판별에 검역 소견서 도장 추가";
        public const string Day7Briefing = "임시통행증 · 입성 사유서 · 검역 소견서: 6일차와 같음\n검역 소견서 간이 검사: 체온 확인\n" + TempLine;
        public const string Day8Briefing = "임시통행증 · 입성 사유서 · 검역 소견서 · 체온: 7일차와 같음\n온도계: 방문자 1명당 1회\n체온이 37.1 ~ 39.9도일 때만 다시 검사하여 판별 가능\n다시 재서 정상이면 통과 · 그대로면 거부 · 40.0 이상 사살";
        public const string Day9Briefing = "검역 소견서 간이 검사: 맥박 확인\n" + PulseLine + "\n범죄DB에 처분 결과 칸 추가 · 범죄 이력이 있는 모든 시민 거부\n만약 폭력적인 행동을 할 경우 - 사살\n입성 사유서 · 검역 소견서 · 체온 · 온도계: 8일차와 같음";
        // C188 (4차 회의 261201 버그 6): 정밀 검역 소견서 · 청진기는 10일차에 넣지 않음 (윤신재 회신 261202 "정밀 · 심층 검사는 3주차 이후"). 정밀 서류 코드는 남겨 둠 (3주차에 규칙만 켬)
        public const string Day10Briefing = "검역 소견서 간이 검사: 혈압 확인\n" + BpLine + "\n임시통행증 · 범죄DB · 입성 사유서 · 검역 소견서 · 체온 · 온도계 · 맥박: 9일차와 같음";

        static List<DayConfig> Week2(List<ErrorKind> d5)
        {
            var d6 = new List<ErrorKind>(d5) { ErrorKind.QuarantineMissing, ErrorKind.CertNameMismatch, ErrorKind.CertNotToday, ErrorKind.CertStampForged };
            var d7 = new List<ErrorKind>(d6) { ErrorKind.TempFever, ErrorKind.TempKill };
            var d8 = new List<ErrorKind>(d7);
            var d9 = new List<ErrorKind>(d8) { ErrorKind.PulseDeny, ErrorKind.PulseKill, ErrorKind.CriminalViolent };
            var d10 = new List<ErrorKind>(d9) { ErrorKind.BpDeny, ErrorKind.BpKill }; // C188: 정밀 검역 소견서 규칙 4개(DetailMissing · DetailNameMismatch · DetailNotToday · LungNoise)는 3주차 이후
            int N(int day) => Week2Temp.VisitorCount[day - 6];
            float R(int day) => Week2Temp.ErrorRate[day - 6];
            var list = new List<DayConfig>
            {
                Make(6, N(6), R(6), "검역 소견서가 없거나 이름 · 검사일이 틀리면 거부, 도장이 없거나 위조됐으면 신고", Day6Briefing, d6.ToArray()),
                Make(7, N(7), R(7), "검역 소견서의 체온이 37.1 ~ 39.9면 거부, 40.0 이상이면 사살", Day7Briefing, d7.ToArray()),
                Make(8, N(8), R(8), "체온 37.1 ~ 39.9면 온도계로 다시 재기: 정상 통과, 그대로 거부, 40.0 이상 사살", Day8Briefing, d8.ToArray()),
                Make(9, N(9), R(9), "검역 소견서의 맥박이 60 ~ 100일 때만 통과 · 위협하는 말을 하는 방문자는 사살", Day9Briefing, d9.ToArray()),
                Make(10, N(10), R(10), "검역 소견서에 적힌 혈압의 앞 숫자가 90 ~ 139일 때만 통과", Day10Briefing, d10.ToArray()),
            };
            for (int i = 2; i < list.Count; i++) list[i].Thermometer = true; // 온도계: 8일차~ (C207. 전에는 7일차~)
            // 청진기: 정밀 검역 소견서와 함께 3주차 이후 (C188). 전에는 10일차~
            // 스토리 인물 (C147, 초안 6-1 스토리 열과 같음): 6 한00 · 7 김00 · 8 박00 · 9 한00 · 10 정부여자
            for (int i = 0; i < list.Count; i++) list[i].ScriptedVisitors = new List<string> { Week2Story.Ids[i] };
            return list;
        }

        // 3주차 11~15일차 (C276, 받은 기획 3주차 원문 "검역소견서". 3주차 1~5일 = 11~15일차는 가정). 나머지 규칙은 10일차를 이어받음
        //   11 · 12일차: 서울사람 간이 / 서울지역 외 사람 간이, 정밀    13~15일차: 서울사람 간이, 정밀 / 서울지역 외 사람 간이, 심층
        //   정밀 · 심층 판정은 있는가 · 이름 · 검사날짜 · 도장 위조(C293, 신고) 넷만 (채혈 · 폐활량 · PCR · X-ray · 청진기는 회의 대기)
        const string Same10 = "임시통행증 · 범죄DB · 입성 사유서 · 검역 소견서 · 체온 · 온도계 · 맥박 · 혈압: 10일차와 같음";
        const string DetailBriefLine = "정밀 검역 소견서: 이름이 DB와 일치하는가? 검사날짜가 오늘인가?";
        const string DeepBriefLine = "심층 검역 소견서: 이름이 DB와 일치하는가? 검사날짜가 오늘인가?";
        const string Need11 = "서울사람은 간이 검역 소견서 필요\n서울지역 외 사람은 간이, 정밀 검역 소견서 필요\n" + DetailBriefLine + "\n정밀 검역 소견서: 도장이 없거나 위조됐으면 신고"; // C303: 도장 확인 줄 (3주차 원문 25줄)
        const string Need13 = "서울사람은 간이, 정밀 검역 소견서 필요\n서울지역 외 사람은 간이, 심층 검역 소견서 필요\n" + DetailBriefLine + "\n" + DeepBriefLine + "\n정밀 · 심층 검역 소견서: 도장이 없거나 위조됐으면 신고";
        public const string Day11Briefing = Need11 + "\n" + Same10;
        public const string Day12Briefing = Need11 + "\n나머지 규칙: 11일차와 같음";
        public const string Day13Briefing = Need13 + "\n" + Same10;
        public const string Day14Briefing = Need13 + "\n나머지 규칙: 13일차와 같음";
        const string Rule11 = "서울지역 외 사람은 간이, 정밀 검역 소견서 필요", Rule13 = "서울사람은 간이, 정밀 · 서울지역 외 사람은 간이, 심층 검역 소견서 필요";

        static List<DayConfig> Week3(List<ErrorKind> d10)
        {
            var d11 = new List<ErrorKind>(d10) { ErrorKind.DetailMissing, ErrorKind.DetailNameMismatch, ErrorKind.DetailNotToday, ErrorKind.DetailStampForged };
            var d13 = new List<ErrorKind>(d11) { ErrorKind.DeepMissing, ErrorKind.DeepNameMismatch, ErrorKind.DeepNotToday, ErrorKind.DeepStampForged };
            int n = Week2Temp.Week3VisitorCount;
            float r = Week2Temp.Week3ErrorRate;
            var list = new List<DayConfig>
            {
                Make(11, n, r, Rule11, Day11Briefing, d11.ToArray()),
                Make(12, n, r, Rule11 + " · 11일차와 같음", Day12Briefing, d11.ToArray()),
                Make(13, n, r, Rule13, Day13Briefing, d13.ToArray()),
                Make(14, n, r, Rule13 + " · 13일차와 같음", Day14Briefing, d13.ToArray()),
                Make(15, n, r, Rule13 + " · 13일차와 같음", Day14Briefing, d13.ToArray()),
            };
            foreach (var d in list) { d.Thermometer = true; d.DetailSeoul = d.Day >= 13; d.PassAi = d.Day >= 12; }
            return list; // 스토리 인물 없음 (3주차 스토리는 회의 뒤)
        }

        public static DayConfig Make(int day, int count, float rate, string ruleShort, string briefing, params ErrorKind[] rules)
        {
            var c = CreateInstance<DayConfig>();
            c.name = $"Day{day}";
            c.Day = day;
            c.VisitorCount = count;
            c.ErrorRate = rate;
            c.Rules = new List<ErrorKind>(rules);
            c.RuleShort = ruleShort;
            c.Briefing = briefing;
            return c;
        }
    }
}
