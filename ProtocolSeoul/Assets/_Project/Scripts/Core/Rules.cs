using System;

namespace ProtocolSeoul
{
    // 판정 기준은 이 파일 한 곳에서만 계산한다 (보고서 8장 설계 원칙). 생성기·화면·테스트 모두 여기를 부른다.
    public static class Rules
    {
        public const string GenuineStamp = "제1선별소 확인";
        public static readonly string[] ForgedStamps = { "제1선별쇼 확인", "제I선별소 확인", "제1선발소 확인", "제7선별소 확인" };
        public const int QuarantineValidDays = 3;
        public const string NegativeResult = "음성";

        public static bool CertExpired(QuarantineCert c, DateTime today) => (today - c.TestDate).TotalDays > QuarantineValidDays;

        // 입성 사유서 사유 (C207: 윤신재 확정 초안 4차 과제 6-2. 전에는 1주차 스토리 261122 예시 3개 + 가정 거부 문구)
        //   허용 5개: 사유서에 사유 이름 그대로. 불허 6개: 분류로 정하고, 사유서에는 방문자 본인 말투의 예시 문구를 씀 (초안 표 그대로)
        public static readonly string[] AllowedReasons = { "가족 합류", "의료 치료", "배정 근무", "거주지 귀환", "배급품 수령" };
        public static readonly string[] DeniedKinds = { "원수에게 복수하러 감", "무력으로 물자를 빼앗으러 감", "정부 관료를 처단하러 감", "요새 경비대를 공격하러 감", "배급소를 습격하러 감", "요새 시설을 파괴하러 감" };
        // DeniedKinds와 같은 순서. 불허 방문자의 사유서 사유 칸 글자
        public static readonly string[] DeniedReasons =
        {
            "내 딸을 해친 자에게 대가를 치르게 하러 왔습니다.",
            "빼앗긴 식량을 힘으로라도 되찾을 겁니다.",
            "배급을 독점하는 관리들을 심판하러 왔습니다.",
            "우리 마을을 버린 경비대에게 책임을 묻겠습니다.",
            "굶는 사람들 몫을 배급소에서 직접 가져가겠습니다.",
            "사람을 갈라놓는 이 벽을 무너뜨리러 왔습니다.",
        };
        public static string DeniedKind(string reason) { int i = Array.IndexOf(DeniedReasons, reason); return i >= 0 ? DeniedKinds[i] : null; }
        public static bool ReasonAllowed(string reason) => Array.IndexOf(AllowedReasons, reason) >= 0;

        // 간이 검사 구간 (윤신재 회신 261202 "검역 소견서 판정 기준", C178. 경계 값은 Week2Temp)
        // 체온: 36.0~37.0 통과 / 35.0~35.9 · 37.1~39.9 거부 / 34.9 이하 · 40.0 이상 사살
        public static bool TempNormal(int x10) => x10 >= Week2Temp.NormalMin && x10 <= Week2Temp.NormalMax;
        public static bool Fever(int x10) => x10 > Week2Temp.NormalMax && x10 < Week2Temp.KillFrom;      // 37.1~39.9 = 온도계 쓸 수 있음
        public static bool TempDeny(int x10) => Fever(x10) || (x10 >= Week2Temp.LowMin && x10 < Week2Temp.NormalMin);
        public static bool TempKill(int x10) => x10 >= Week2Temp.KillFrom || x10 < Week2Temp.LowMin;
        // 맥박: 60~100 통과 / 40~59 · 101~140 거부 / 39 이하 · 141 이상(없음 = 0 포함) 사살
        public static Verdict PulseVerdict(int p) =>
            p >= Week2Temp.PulsePassMin && p <= Week2Temp.PulsePassMax ? Verdict.Pass
            : p >= Week2Temp.PulseDenyMin && p <= Week2Temp.PulseDenyMax ? Verdict.Deny : Verdict.Kill;
        // 혈압: 수축기(앞 숫자)만. 90~139 통과 / 70~89 · 140~179 거부 / 69 이하 · 180 이상(측정 불가 = 0 포함) 사살
        public static Verdict BpVerdict(int sys) =>
            sys >= Week2Temp.SysPassMin && sys <= Week2Temp.SysPassMax ? Verdict.Pass
            : sys >= Week2Temp.SysDenyMin && sys <= Week2Temp.SysDenyMax ? Verdict.Deny : Verdict.Kill;
        public static Verdict TempVerdict(int x10) => TempNormal(x10) ? Verdict.Pass : TempKill(x10) ? Verdict.Kill : Verdict.Deny;
        // 온도계: 체온 37.1~39.9일 때만, 방문자 1명당 1회 (회신 261202)
        public static bool ThermometerUsable(Visitor v, DayConfig day) => day.Thermometer && v.Cert != null && Fever(v.Cert.TempX10);
        // 정밀 검역 소견서가 필요한 사람 (DB 주소 기준, C276): 11 · 12일차 서울지역 외 사람, 13일차~ 서울사람
        public static bool NeedsDetail(Visitor v, DayConfig day, Resident r) => day.HasDetail && r != null && ResidentDatabase.IsSeoul(r.Address) == day.DetailSeoul;
        // 심층 검역 소견서가 필요한 사람: 13일차~ 서울지역 외 사람 (DB 주소 기준, C276)
        public static bool NeedsDeep(Visitor v, DayConfig day, Resident r) => day.HasDeep && r != null && !ResidentDatabase.IsSeoul(r.Address);

        // 얼굴에 이상한 부분 (반전 · 늘림) — 외부인
        public static bool FaceAbnormal(Face f) => f.EyeOffset != 0 || f.Neck != 0;
        public static Face Normal(Face f) { f.EyeOffset = 0; f.Neck = 0; return f; }

        // 정답 판정 + 이유. 켜진 규칙만 본다. 여러 개 걸리면 먼저 걸린 것 하나를 이유로 씀.
        // 1주차 스토리 261122 "일차별 확인 항목과 판정": 얼굴 이상 → 사살(제거), 위조문서 판별(5일차) → 신고, 나머지 → 거부.
        public static (Verdict verdict, ErrorKind reason) Judge(Visitor v, DayConfig day, ResidentDatabase db)
        {
            if (day.Has(ErrorKind.OutsiderAppearance) && FaceAbnormal(v.Face)) return (Verdict.Kill, ErrorKind.OutsiderAppearance);
            // 9일차~ 범죄DB: 폭력적인 행동을 할 경우 → 사살 (2주차 원문 261130)
            if (day.Has(ErrorKind.CriminalViolent) && v.Violent) return (Verdict.Kill, ErrorKind.CriminalViolent);
            // 6일차~ 검역 소견서 간이 검사: 사살이 하나라도 있으면 사살 → 거부가 하나라도 있으면 거부 → 모두 통과면 통과 (회신 261202, C178)
            var certKill = CertKill(v, day);
            if (certKill != ErrorKind.None) return (Verdict.Kill, certKill);
            if (v.PassMissing) return (Verdict.Deny, ErrorKind.PassMissing);
            var p = v.Pass;
            // 2일차~ DB 미등록자 = 외부인 → 사살 (4차 회의 261201 안건 3, C189. 초안 6-3 "주민등록 DB에 없는 사람인가? → 제거"는 처분 이름을 사살로 통일, C207 가정)
            //   얼굴 이상(외부인)과 같은 사살이라 거부 · 신고 판정보다 먼저 봄
            if (day.Has(ErrorKind.NotInDatabase) && db.FindByName(p.Name) == null) return (Verdict.Kill, ErrorKind.NotInDatabase);
            // 5일차~ 위조문서 판별: 선별소 도장 · 검역 소견서 도장이 위조됨 (도장의 모양이 다르다, 도장이 없다) → 신고 (문서위조는 범죄)
            if (day.Has(ErrorKind.ForgedStamp) && p.Stamp != GenuineStamp) return (Verdict.Report, ErrorKind.ForgedStamp);
            if (day.Has(ErrorKind.CertStampForged) && v.Cert != null && v.Cert.Stamp != GenuineStamp) return (Verdict.Report, ErrorKind.CertStampForged);
            // C293: 정밀(11일차~) · 심층(13일차~) 검역 소견서 도장도 같은 규칙 → 신고
            if (day.Has(ErrorKind.DetailStampForged) && v.Detail != null && v.Detail.Stamp != GenuineStamp) return (Verdict.Report, ErrorKind.DetailStampForged);
            if (day.Has(ErrorKind.DeepStampForged) && v.Deep != null && v.Deep.Stamp != GenuineStamp) return (Verdict.Report, ErrorKind.DeepStampForged);
            if (day.Has(ErrorKind.PassDateWrong) && p.IssueDate.Date != day.Today.Date) return (Verdict.Deny, ErrorKind.PassDateWrong);
            // 1일차 (DB 없음): 임시통행증 대조
            if (day.Has(ErrorKind.PhotoMismatch) && !Normal(v.Face).Equals(p.Photo)) return (Verdict.Deny, ErrorKind.PhotoMismatch);
            if (day.Has(ErrorKind.AgeMismatch) && v.SaidAge >= 0 && v.SaidAge != Portraits.Age(p.BirthDate)) return (Verdict.Deny, ErrorKind.AgeMismatch);
            if (day.Has(ErrorKind.SpokenNameMismatch) && v.SaidName != null && v.SaidName != p.Name) return (Verdict.Deny, ErrorKind.SpokenNameMismatch);
            if (day.Has(ErrorKind.NotSeoul) && !ResidentDatabase.IsSeoul(p.Address)) return (Verdict.Deny, ErrorKind.NotSeoul);
            // 2일차~ (DB 복구): DB 대조
            var r = db.FindByName(p.Name);
            if (r != null)
            {
                if (day.Has(ErrorKind.IdDigitMismatch) && p.ResidentId != r.ResidentId) return (Verdict.Deny, ErrorKind.IdDigitMismatch);
                if (day.Has(ErrorKind.BirthMismatch) && p.BirthDate != r.BirthDate) return (Verdict.Deny, ErrorKind.BirthMismatch);
                if (day.Has(ErrorKind.AddressMismatch) && p.Address != r.Address) return (Verdict.Deny, ErrorKind.AddressMismatch);
                if (day.Has(ErrorKind.CriminalRecord) && r.CriminalRecord != null) return (Verdict.Deny, ErrorKind.CriminalRecord);
            }
            if (day.Has(ErrorKind.QuarantineMissing) && v.Cert == null) return (Verdict.Deny, ErrorKind.QuarantineMissing);
            if (day.Has(ErrorKind.QuarantineExpired) && v.Cert != null && CertExpired(v.Cert, day.Today)) return (Verdict.Deny, ErrorKind.QuarantineExpired);
            // 검역 소견서 서류 확인: 이름이 DB와 같은가 · 검사날짜가 오늘인가 (1주차 2~5일차도, 회신 261202 "1주차: 서류 확인만", C178)
            // 6일차~ 간이 검사 거부: 체온 · 맥박 · 혈압 (사살은 위 CertKill)
            if (v.Cert != null)
            {
                var c = v.Cert;
                // 이름 대조는 DB에 있는 사람만 (DB 미등록자는 위 NotInDatabase 한 항목, C189 "방문자당 불일치 1항목")
                if (day.Has(ErrorKind.CertNameMismatch) && r != null && c.Name != r.Name) return (Verdict.Deny, ErrorKind.CertNameMismatch);
                if (day.Has(ErrorKind.CertNotToday) && c.TestDate.Date != day.Today.Date) return (Verdict.Deny, ErrorKind.CertNotToday);
                // 35.0~35.9 · 37.1~39.9 거부. 7일차~ 37.1~39.9는 온도계로 다시 재서 정상온도로 되면 통과, 그대로면 거부 (40.0 이상은 CertKill)
                if (day.Has(ErrorKind.TempFever) && TempDeny(c.TempX10) && !(ThermometerUsable(v, day) && TempNormal(v.BodyTempX10))) return (Verdict.Deny, ErrorKind.TempFever);
                if (day.Has(ErrorKind.PulseDeny) && PulseVerdict(c.Pulse) == Verdict.Deny) return (Verdict.Deny, ErrorKind.PulseDeny);
                if (day.Has(ErrorKind.BpDeny) && BpVerdict(c.Systolic) == Verdict.Deny) return (Verdict.Deny, ErrorKind.BpDeny);
            }
            // 11일차~ 정밀 검역 소견서 (C276): 있는가 · 이름 · 검사날짜
            if (NeedsDetail(v, day, r))
            {
                if (day.Has(ErrorKind.DetailMissing) && v.Detail == null) return (Verdict.Deny, ErrorKind.DetailMissing);
                if (v.Detail != null)
                {
                    if (day.Has(ErrorKind.DetailNameMismatch) && v.Detail.Name != r.Name) return (Verdict.Deny, ErrorKind.DetailNameMismatch);
                    if (day.Has(ErrorKind.DetailNotToday) && v.Detail.TestDate.Date != day.Today.Date) return (Verdict.Deny, ErrorKind.DetailNotToday);
                    // 폐잡음이 애매할 때 청진기로 다시 검사: 정상으로 되면 통과, 그대로면 거부
                    if (day.Has(ErrorKind.LungNoise) && v.Detail.Lung == Week2Temp.LungAmbiguous && !(day.Stethoscope && v.LungRecheckNormal)) return (Verdict.Deny, ErrorKind.LungNoise);
                }
            }
            // 13일차~ 심층 검역 소견서 (C276): 있는가 · 이름 · 검사날짜
            if (NeedsDeep(v, day, r))
            {
                if (day.Has(ErrorKind.DeepMissing) && v.Deep == null) return (Verdict.Deny, ErrorKind.DeepMissing);
                if (day.Has(ErrorKind.DeepNameMismatch) && v.Deep != null && v.Deep.Name != r.Name) return (Verdict.Deny, ErrorKind.DeepNameMismatch);
                if (day.Has(ErrorKind.DeepNotToday) && v.Deep != null && v.Deep.TestDate.Date != day.Today.Date) return (Verdict.Deny, ErrorKind.DeepNotToday);
            }
            // 3일차~ 입성 사유서
            if (day.Has(ErrorKind.EntryMissing) && v.Permit == null) return (Verdict.Deny, ErrorKind.EntryMissing);
            if (v.Permit != null)
            {
                if (day.Has(ErrorKind.EntryNameMismatch) && r != null && v.Permit.Name != r.Name) return (Verdict.Deny, ErrorKind.EntryNameMismatch);
                if (day.Has(ErrorKind.EntryReasonDenied) && !ReasonAllowed(v.Permit.Reason)) return (Verdict.Deny, ErrorKind.EntryReasonDenied);
                if (day.Has(ErrorKind.EntryDestMismatch) && v.SaidDest != null && v.Permit.Destination != v.SaidDest) return (Verdict.Deny, ErrorKind.EntryDestMismatch);
            }
            return (Verdict.Pass, ErrorKind.None);
        }

        // 간이 검사 사살 (6일차~): 체온 · 온도계로 다시 잰 체온 · 맥박 · 혈압 중 하나라도 사살이면 그 이유. 없으면 None
        public static ErrorKind CertKill(Visitor v, DayConfig day)
        {
            var c = v.Cert;
            if (c == null) return ErrorKind.None;
            if (day.Has(ErrorKind.TempKill) && TempKill(c.TempX10)) return ErrorKind.TempKill;
            if (day.Has(ErrorKind.TempKill) && ThermometerUsable(v, day) && TempKill(v.BodyTempX10)) return ErrorKind.TempRecheckKill;
            if (day.Has(ErrorKind.PulseKill) && PulseVerdict(c.Pulse) == Verdict.Kill) return ErrorKind.PulseKill;
            if (day.Has(ErrorKind.BpKill) && BpVerdict(c.Systolic) == Verdict.Kill) return ErrorKind.BpKill;
            return ErrorKind.None;
        }

        // 불일치 항목 (4차 회의 261201 안건 3 "한 방문자당 한 항목만 다르게", C189 확인용).
        // 그날 켜진 규칙을 하나씩만 켠 날로 판정해 걸리는 항목을 모두 모음. 같은 칸의 거부 · 사살 구간(체온 · 맥박 · 혈압)과
        // 범죄 이력 · 폭력(범죄 기록 칸)은 한 항목으로 셈. 통행증이 없으면 그 한 항목 (대조할 서류 없음)
        public static ErrorKind Item(ErrorKind k) => k switch
        {
            ErrorKind.TempKill or ErrorKind.TempRecheckKill => ErrorKind.TempFever,
            ErrorKind.PulseKill => ErrorKind.PulseDeny,
            ErrorKind.BpKill => ErrorKind.BpDeny,
            ErrorKind.CriminalViolent => ErrorKind.CriminalRecord,
            _ => k,
        };

        public static System.Collections.Generic.List<ErrorKind> Mismatches(Visitor v, DayConfig day, ResidentDatabase db)
        {
            var items = new System.Collections.Generic.List<ErrorKind>();
            var one = UnityEngine.ScriptableObject.CreateInstance<DayConfig>();
            one.Day = day.Day; one.Thermometer = day.Thermometer; one.Stethoscope = day.Stethoscope; one.DetailSeoul = day.DetailSeoul;
            try
            {
                foreach (var k in day.Rules)
                {
                    one.Rules = new System.Collections.Generic.List<ErrorKind> { k };
                    var (verdict, reason) = Judge(v, one, db);
                    if (verdict == Verdict.Pass) continue;
                    var item = Item(reason);
                    if (!items.Contains(item)) items.Add(item);
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(one); }
            return items;
        }
    }
}
