using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace ProtocolSeoul
{
    // 하루 설정 — 기획 팀원이 코드 없이 숫자를 바꿀 수 있게 에셋으로 둔다 (보고서 8장 설계 원칙).
    // 에셋 위치: Assets/_Project/Resources/Days/Day1.asset ... (Unity 메뉴 Protocol Seoul > Setup Project가 처음 한 번 만듦)
    [CreateAssetMenu(menuName = "Protocol Seoul/Day Config", fileName = "Day")]
    public class DayConfig : ScriptableObject
    {
        [Tooltip("몇 일차")] public int Day = 1;
        [Tooltip("게임 속 날짜 (yyyy-MM-dd)")] public string Date = "2050-03-01";
        [Tooltip("하루 방문자 수 (5~9)")] [Range(1, 15)] public int VisitorCount = 6;
        [Tooltip("방문자 1명에게 오류를 심을 확률")] [Range(0f, 1f)] public float ErrorRate = 0.4f;
        [Tooltip("이날 켜진 규칙 (= 심을 수 있는 오류)")] public List<ErrorKind> Rules = new();
        [Tooltip("하루 시작 때 보여 줄 오늘의 지시")] [TextArea(2, 5)] public string Briefing = "";
        [Tooltip("위쪽에 짧게 보일 오늘의 규칙")] public string RuleShort = "";
        [Tooltip("대본 인물 자리 (스토리 확정 뒤 사용, 지금은 비움)")] public List<string> ScriptedVisitors = new();
        // 도구 (2주차 원문 261130, C146): 온도계 7일차~, 청진기 10일차~
        [Tooltip("온도계: 체온 37.1~40일 때 다시 재기 (7일차~)")] public bool Thermometer;
        [Tooltip("청진기: 폐잡음이 애매할 때 다시 듣기 (10일차~)")] public bool Stethoscope;

        // 날짜 글자는 PC 지역 설정과 상관없이 같은 값으로 읽음 (C060)
        public DateTime Today => DateTime.ParseExact(Date, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        public bool Has(ErrorKind k) => Rules.Contains(k);

        // 화면 왼쪽 위 날짜 = 임시통행증 정상 발급일 (C060, 사용자 2026-11-23 "2일차-2050.03.02" 형식)
        // C191 (4차 회의 261201 안건 2): 일차 표기 "N주차 N일" → "2주차 5일-2050.03.10"
        public string DayLabel => $"{Fmt.DayName(Day)}-{Fmt.Date(Today)}";
        public string DayName => Fmt.DayName(Day);
        // 화면에 내는 안내 글 · 규칙 글: 원문 속 "N일차"를 "N주차 N일"로 (Briefing · RuleShort 원문은 그대로 둠, C191)
        public string BriefingText => Fmt.Days(Briefing);
        public string RuleText => Fmt.Days(RuleShort);

        // 이날 나오는 자료 (C058 항목 3 표. 검역 소견서는 3차 회의록 "2일차부터 추가"를 따름, C060)
        // 주민등록 DB: 2일차~ (1일차 DB 없음)
        public bool HasDatabase => Has(ErrorKind.NotInDatabase) || Has(ErrorKind.IdDigitMismatch) || Has(ErrorKind.AddressMismatch) || Has(ErrorKind.BirthMismatch);
        // 검역 소견서: 2일차~
        public bool HasCert => Has(ErrorKind.QuarantineMissing) || Has(ErrorKind.QuarantineExpired);
        // 입성 사유서: 3일차~
        public bool HasPermit => Has(ErrorKind.EntryMissing) || Has(ErrorKind.EntryNameMismatch) || Has(ErrorKind.EntryReasonDenied) || Has(ErrorKind.EntryDestMismatch);
        // 위조 판별: 5일차~
        public bool HasForgery => Has(ErrorKind.ForgedStamp) || Has(ErrorKind.CertStampForged);
        // 2주차 (C146) — 검역소견서(간이) 체온 · 맥박 · 혈압 칸: 6일차~
        public bool HasVitals => Has(ErrorKind.TempFever) || Has(ErrorKind.TempKill) || Has(ErrorKind.PulseDeny) || Has(ErrorKind.PulseKill) || Has(ErrorKind.BpDeny) || Has(ErrorKind.BpKill);
        // 검역소견서 검사날짜가 오늘이어야 함: 2일차~ (회신 261202, C178)
        public bool CertToday => Has(ErrorKind.CertNotToday);
        // 범죄DB (죄명 · 처분 결과 표시, 폭력 → 사살): 9일차~
        public bool HasCrimeDb => Has(ErrorKind.CriminalViolent);
        // 정밀 검역소견서 (서울지역 외 사람): 10일차~
        public bool HasDetail => Has(ErrorKind.DetailMissing) || Has(ErrorKind.DetailNameMismatch) || Has(ErrorKind.DetailNotToday) || Has(ErrorKind.LungNoise);

        // 임시통행증 글줄. 생년월일은 모든 일차 (C060 가정: 2일차~ 목록에 없는 것을 뺀 근거로 보지 않음). 범죄기록은 2일차~ (스토리 261122)
        public Field[] PassFields => HasDatabase
            ? new[] { Field.Name, Field.ResidentId, Field.BirthDate, Field.Address, Field.CriminalRecord, Field.IssueDate }
            : new[] { Field.Name, Field.ResidentId, Field.BirthDate, Field.Address, Field.IssueDate };

        // 기본 5일 (에셋이 없을 때·테스트용). 규칙이 하루에 하나씩 늘어남 (페이퍼 플리즈 방식, 보고서 "날짜별 규칙 추가")
        // 5일차 안내 글: 스토리 261122 5일차 글머리 그대로 + 마지막 줄은 3·4일차와 같은 가정 줄
        public const string Day5Briefing = "위조서류를 발견한 정부는 DB에 위조문서 규칙을 추가\n신고 버튼 활성화 (문서위조는 범죄)\n임시통행증 (이름, 얼굴, 주민번호, 주소, 범죄기록)\n입성 사유서 (이름, 사유)\n3일차 입성사유 허용 : 공격적이지 않으면 허용\n위조문서 판별\n검역 소견서 필수 (이름이 DB와 일치 · 검사일 오늘) · DB에 범죄 이력이 있으면 거부";

        public static List<DayConfig> Defaults()
        {
            // Resources/Days/Day1~5.asset과 같은 규칙 (1주차 스토리 261122 "일차별 확인 항목과 판정")
            var d1 = new[] { ErrorKind.OutsiderAppearance, ErrorKind.PassMissing, ErrorKind.PassDateWrong, ErrorKind.AgeMismatch, ErrorKind.PhotoMismatch, ErrorKind.SpokenNameMismatch, ErrorKind.NotSeoul };
            // 검역 소견서는 2일차부터 (3차 회의록 261117 "2일차부터 검역 소견서 추가", C060)
            // 1주차 검역 소견서는 서류 확인만: 있는가 · 이름이 DB와 같은가 · 검사날짜가 오늘인가 (윤신재 회신 261202, C178. 전에는 검사일 3일 이내)
            var d2 = new List<ErrorKind> { ErrorKind.NotInDatabase, ErrorKind.IdDigitMismatch, ErrorKind.AddressMismatch, ErrorKind.OutsiderAppearance, ErrorKind.PassMissing, ErrorKind.PassDateWrong, ErrorKind.QuarantineMissing, ErrorKind.CertNameMismatch, ErrorKind.CertNotToday };
            var d3 = new List<ErrorKind>(d2) { ErrorKind.CriminalRecord, ErrorKind.EntryMissing, ErrorKind.EntryNameMismatch, ErrorKind.EntryReasonDenied, ErrorKind.EntryDestMismatch };
            var d5 = new List<ErrorKind>(d3) { ErrorKind.ForgedStamp, ErrorKind.CertStampForged };
            var days = new List<DayConfig>
            {
                Make(1, 6, 0.4f, "얼굴 · 임시통행증 확인 (주민등록 DB 없음)",
                    "통과, 거부, 사살 버튼 활성화\n주민등록 DB 없음\n얼굴과 임시통행증을 보고 판단", d1),
                Make(2, 7, 0.45f, "+ DB 대조 (주민번호 · 이름 · 주소) · 모든 도시 사람 · 검역 소견서",
                    "주민등록 DB 복구\n임시통행증 (이름, 얼굴, 주민번호, 주소, 범죄기록)\nDB복구로 모든 도시 사람 받을 수 있음.\n검역 소견서 필수 (이름이 DB와 일치 · 검사일 오늘)", d2.ToArray()),
                Make(3, 8, 0.5f, "+ 입성 사유서 · 범죄 이력 거부",
                    "주민등록 DB 정상 가동\n임시통행증 (이름, 얼굴, 주민번호, 주소, 범죄기록)\n입성 사유서 (이름, 사유)\n3일차 입성사유 허용 : 공격적이지 않으면 허용\n검역 소견서 필수 (이름이 DB와 일치 · 검사일 오늘) · DB에 범죄 이력이 있으면 거부", d3.ToArray()),
                // 4일차: 확인 항목은 3일차와 같음 (스토리 261122 "일차별 확인 항목과 판정" 표 4일차 열). 인원·오류 비율은 3일차와 같게 (가정)
                Make(4, 8, 0.5f, "3일차와 같음 (입성 사유서 · 범죄 이력 거부)",
                    "주민등록 DB 정상 가동\n임시통행증 (이름, 얼굴, 주민번호, 주소, 범죄기록)\n입성 사유서 (이름, 사유)\n3일차 입성사유 허용 : 공격적이지 않으면 허용\n검역 소견서 필수 (이름이 DB와 일치 · 검사일 오늘) · DB에 범죄 이력이 있으면 거부", d3.ToArray()),
                // 5일차: 4일차 + 위조문서 판별 (선별소 도장 · 검역소견서 도장 → 신고), 신고 버튼 활성화 (스토리 261122 5일차 · 위조문서 판별 표). 인원·오류 비율은 4일차와 같게 (가정)
                Make(5, 8, 0.5f, "+ 위조문서 판별 (선별소 · 검역소견서 도장) → 신고",
                    Day5Briefing, d5.ToArray()),
            };
            days[2].ScriptedVisitors = new List<string> { "kang", "jin" };
            days[3].ScriptedVisitors = new List<string> { VisitorGenerator.KangForged };
            days.AddRange(Week2(d5));
            return days;
        }

        // 2주차 6~10일차 (2주차 기획 원문 261130, C145 1절 규칙표, C146). 인원 · 오류 비율은 Week2Temp (임시값)
        // 6일차: 5일차 + 검역소견서(간이) 이름 · 검사날짜 오늘 · 체온. 검사일 "3일 이내"는 원문 "오늘"로 바뀜 (QuarantineExpired 뺌)
        // 7·8일차: + 온도계 / 9일차: + 범죄DB (폭력 → 사살) / 10일차: 9일차와 같음, 방문자 10명 (정밀 검역소견서 · 청진기는 3주차 이후, C188)
        // 범죄이력 거부(3일차~)는 6~8일차에도 그대로 둠 (원문 6~8일차에 범죄 항목 없음 — 9일차 "모든 시민 거부"와 같은 판정이라 이어 둠, C145 X9 가정)
        public const string Day6Briefing = "임시통행증 (이름, 얼굴, 주민번호, 주소, 범죄기록)\n입성 사유서 (이름, 사유)\n3일차 입성사유 허용 : 공격적이지 않으면 허용\n검역소견서 (간이) — 이름이 DB와 일치하는가? · 검사날짜가 오늘인가?\n체온: 36.0 ~ 37.0 통과 · 35.0 ~ 35.9, 37.1 ~ 39.9 거부 · 34.9 이하, 40.0 이상 사살\n맥박: 60 ~ 100 통과 · 40 ~ 59, 101 ~ 140 거부 · 39 이하, 141 이상 사살\n혈압 (앞 숫자): 90 ~ 139 통과 · 70 ~ 89, 140 ~ 179 거부 · 69 이하, 180 이상 사살\n사살이 하나라도 있으면 사살 · 거부가 하나라도 있으면 거부";
        public const string Day7Briefing = "임시통행증 · 입성 사유서 · 검역소견서 (간이): 6일차와 같음\n온도계 (방문자 1명당 1회)\n체온이 37.1 ~ 39.9도 일때만 다시 검사하여 판별 가능.\n다시 검사하는 경우 정상온도로 되거나 - 통과 / 그대로이거나 - 거부 / 40.0 이상 - 사살";
        public const string Day9Briefing = "임시통행증 (이름, 얼굴, 주민번호, 주소, 범죄기록)\n범죄DB 추가\n죄명과 처분 결과 표시 · 범죄이력이 있는 모든 시민 거부\n만약 폭력적인 행동을 할 경우 - 사살\n입성 사유서 · 검역소견서 (간이) · 온도계: 7일차와 같음";
        // C188 (4차 회의 261201 버그 6): 정밀 검역소견서 · 청진기는 10일차에 넣지 않음 (윤신재 회신 261202 "정밀 · 심층 검사는 3주차 이후"). 정밀 서류 코드는 남겨 둠 (3주차에 규칙만 켬)
        public const string Day10Briefing = "임시통행증 (범죄DB 포함) · 입성 사유서 · 검역소견서 (간이) · 온도계: 9일차와 같음";

        static List<DayConfig> Week2(List<ErrorKind> d5)
        {
            // 6일차: 간이 검사 체온 · 맥박 · 혈압 (회신 261202 "2주차 1일차", C178). 소견서 이름 · 검사날짜 오늘은 2일차부터 이미 있음
            var d6 = new List<ErrorKind>(d5) { ErrorKind.TempFever, ErrorKind.TempKill, ErrorKind.PulseDeny, ErrorKind.PulseKill, ErrorKind.BpDeny, ErrorKind.BpKill };
            var d9 = new List<ErrorKind>(d6) { ErrorKind.CriminalViolent };
            var d10 = new List<ErrorKind>(d9); // C188: 정밀 검역소견서 규칙 4개(DetailMissing · DetailNameMismatch · DetailNotToday · LungNoise)는 3주차 이후
            int N(int day) => Week2Temp.VisitorCount[day - 6];
            float R(int day) => Week2Temp.ErrorRate[day - 6];
            var list = new List<DayConfig>
            {
                Make(6, N(6), R(6), "+ 검역소견서(간이): 체온 · 맥박 · 혈압", Day6Briefing, d6.ToArray()),
                Make(7, N(7), R(7), "+ 온도계: 체온 37.1~39.9 다시 재기 (1명당 1회)", Day7Briefing, d6.ToArray()),
                Make(8, N(8), R(8), "7일차와 같음 (온도계)", Day7Briefing, d6.ToArray()),
                Make(9, N(9), R(9), "+ 범죄DB: 죄명 · 처분 결과, 범죄이력 거부, 폭력 → 사살", Day9Briefing, d9.ToArray()),
                Make(10, N(10), R(10), "9일차와 같음", Day10Briefing, d10.ToArray()),
            };
            for (int i = 1; i < list.Count; i++) list[i].Thermometer = true; // 7일차~
            // 청진기: 정밀 검역소견서와 함께 3주차 이후 (C188). 전에는 10일차~
            // 스토리 인물 (C147): 6 한00 · 7 김00 · 8 박00 · 9 한00 · 10 정부여자
            for (int i = 0; i < list.Count; i++) list[i].ScriptedVisitors = new List<string> { Week2Story.Ids[i] };
            return list;
        }

        public static DayConfig Make(int day, int count, float rate, string ruleShort, string briefing, params ErrorKind[] rules)
        {
            var c = CreateInstance<DayConfig>();
            c.name = $"Day{day}";
            c.Day = day;
            c.Date = $"2050-03-{day:00}";
            c.VisitorCount = count;
            c.ErrorRate = rate;
            c.Rules = new List<ErrorKind>(rules);
            c.RuleShort = ruleShort;
            c.Briefing = briefing;
            return c;
        }
    }
}
