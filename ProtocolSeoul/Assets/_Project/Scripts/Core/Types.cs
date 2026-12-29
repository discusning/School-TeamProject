using System;

namespace ProtocolSeoul
{
    // 판정. 신고(Report)는 5일차부터 (문서위조는 범죄 → 신고, 1주차 스토리 261122 5일차). 사살(Kill, 화면 글자 "사살", C177)은 1일차부터 (1주차 스토리 261122).
    public enum Verdict { Pass, Deny, Report, Kill }

    // 심을 수 있는 오류 = 그날 켜진 규칙. 보고서 8장 "오류 종류" 그대로.
    public enum ErrorKind
    {
        None,
        NotInDatabase,      // DB에 없는 이름
        IdDigitMismatch,    // 주민번호 한 자리 다름
        BirthMismatch,      // 생년월일 불일치
        AddressMismatch,    // 주소 불일치
        ForgedStamp,        // 선별소 도장 위조
        OutsiderAppearance, // 얼굴에 이상한 부분 (반전·늘림) = 외부인 → 제거
        CriminalRecord,     // 범죄 이력 있음
        QuarantineMissing,  // 검역 소견서 없음
        QuarantineExpired,  // 검역 소견서 검사일 지남
        // 1주차 스토리 261122 "일차별 확인 항목과 판정" (에셋에 숫자로 저장되므로 뒤에만 붙임)
        PassMissing,        // 임시통행증이 없음
        PassDateWrong,      // 임시통행증 날짜가 오늘이 아님 (받은 날만 입성 가능)
        AgeMismatch,        // 말한 나이 ≠ 통행증 나이 (1일차)
        PhotoMismatch,      // 실제 얼굴 ≠ 통행증 사진 (1일차)
        SpokenNameMismatch, // 말한 이름 ≠ 통행증 이름 (1일차)
        NotSeoul,           // 서울 사람이 아님 (1일차)
        EntryMissing,       // 입성 사유서 없음 (3일차~)
        EntryNameMismatch,  // 사유서 이름 ≠ DB
        EntryReasonDenied,  // 허용되지 않는 입성 사유
        EntryDestMismatch,  // 사유서 목적지 ≠ 말한 목적지 (대화 로그)
        CertStampForged,    // 검역 소견서 도장 위조 (모양이 다르거나 없음, 5일차~ → 신고)
        // 2주차 기획 원문 261130 (C145 1절). 6~10일차
        CertNameMismatch,   // 검역 소견서(간이) 이름 ≠ DB (6일차~ 거부)
        CertNotToday,       // 검역 소견서(간이) 검사날짜가 오늘이 아님 (6일차~ 거부. 1주차의 "3일 이내" 대신)
        TempFever,          // 체온 35.0~35.9 · 37.1~39.9 (6일차~ 거부. 7일차~ 37.1~39.9는 온도계로 다시 재서 정상이면 통과, 40.0 이상이면 사살)
        TempKill,           // 체온 34.9 이하 · 40.0 이상 (6일차~ 사살)
        CriminalViolent,    // 범죄DB: 폭력적인 행동을 함 (9일차~ 사살)
        DetailMissing,      // 정밀 검역 소견서 없음 (11일차~ 거부, C276)
        DetailNameMismatch, // 정밀 검역 소견서 이름 ≠ DB (11일차~ 거부)
        DetailNotToday,     // 정밀 검역 소견서 검사날짜가 오늘이 아님 (11일차~ 거부)
        LungNoise,          // 정밀 검역 소견서 폐잡음 애매 (10일차~ 청진기로 다시 검사, 정상이면 통과 · 그대로면 거부)
        // 윤신재 회신 261202 "검역 소견서 판정 기준" 간이 검사 (C178). 6일차~
        PulseDeny,          // 맥박 40~59 · 101~140 (서맥 · 빈맥) → 거부
        PulseKill,          // 맥박 39 이하 · 141 이상 (맥박 없음 포함) → 사살
        BpDeny,             // 혈압 수축기 70~89 · 140~179 (저혈압 · 고혈압) → 거부
        BpKill,             // 혈압 수축기 69 이하 · 180 이상 (측정 불가 포함) → 사살
        TempRecheckKill,    // 온도계로 다시 잰 체온 40.0 이상 → 사살 (심는 오류 아님. TempFever 방문자의 다시 잰 결과)
        // 3주차 원문 (C271 · C276): 심층 검역 소견서, 13일차~ 서울지역 외 사람. 정밀(DetailMissing 등)은 11일차~
        DeepMissing,        // 심층 검역 소견서 없음 → 거부
        DeepNameMismatch,   // 심층 검역 소견서 이름 ≠ DB → 거부
        DeepNotToday,       // 심층 검역 소견서 검사날짜가 오늘이 아님 → 거부
        // C293 (3주차 원문 "검역소견서 도장이 위조되지 않았는가? (도장의 모양이 다르다, 도장이 없다) - 신고"가 소견서 종류를 안 가림)
        DetailStampForged,  // 정밀 검역 소견서 도장 위조 (11일차~ → 신고)
        DeepStampForged,    // 심층 검역 소견서 도장 위조 (13일차~ → 신고)
    }

    // 화면에서 고를 수 있는 칸. 서류 칸과 DB 칸에 같은 종류가 붙어 있어야 비교됨 (보고서 9-6).
    // 2주차 (C146): 체온 · 맥박 · 혈압 (간이), 채혈 · 폐활량 (정밀), 처분 결과 (범죄DB)
    // Today = 위쪽 날짜 칸의 오늘 날짜 (C235: 검사 모드에서 서류 날짜와 대조)
    public enum Field { Name, ResidentId, BirthDate, Address, Photo, Stamp, IssueDate, TestDate, TestResult, CriminalRecord, Reason, Destination, Temp, Pulse, BloodPressure, Blood, Lung, Disposition, Today }

    // 칸이 어디에 있는지
    // Log = 대화 로그의 방문자 말풍선 (말한 이름 · 나이 · 목적지, C061)
    // QuarantineDetail = 정밀 검역 소견서 (10일차~, C146)
    // TopDate = 위쪽 날짜 칸 (C235)
    // QuarantineDeep = 심층 검역 소견서 (13일차~, C276)
    public enum Source { TravelPass, Quarantine, Database, Booth, EntryPermit, Log, QuarantineDetail, TopDate, QuarantineDeep }

    public enum CompareResult { Match, Mismatch, Unrelated }

    // 얼굴. Portrait = 초상 그림 번호 (1~30, Portraits.cs). 0이면 도형 얼굴.
    // 외부인은 같은 초상을 좌우 반전(EyeOffset ≠ 0)하거나 세로로 늘림(Neck = 1) (That's Not My Neighbor 방식).
    [Serializable]
    public struct Face : IEquatable<Face>
    {
        public int Skin, Hair, EyeOffset, Neck, Portrait;
        public Face(int skin, int hair, int eyeOffset = 0, int neck = 0, int portrait = 0) { Skin = skin; Hair = hair; EyeOffset = eyeOffset; Neck = neck; Portrait = portrait; }
        public bool Equals(Face o) => Skin == o.Skin && Hair == o.Hair && EyeOffset == o.EyeOffset && Neck == o.Neck && Portrait == o.Portrait;
        public override bool Equals(object obj) => obj is Face f && Equals(f);
        public override int GetHashCode() => (Skin, Hair, EyeOffset, Neck, Portrait).GetHashCode();
        public override string ToString() => $"F{Skin}{Hair}{EyeOffset}{Neck}P{Portrait}";
    }

    // 게임 속 달력 (C264, 2026-12-25 사용자): 5일 일하고 주말 이틀은 쉼 → 주마다 7일 간격. 1주차 3/1~3/5, 2주차 3/8~3/12, 3주차 3/15~
    //   날짜는 모두 여기서 일차로 계산함 (저장 파일 · 일차 에셋에는 날짜가 없음). 시작일을 바꾸려면 Start 한 줄만. 실제 달력의 요일은 따지지 않음
    public static class GameCalendar
    {
        public static readonly DateTime Start = new(2050, 3, 1); // 1주차 1일
        public const int WorkDays = 5, WeekDays = 7;              // 한 주에 일하는 날 · 다음 주까지 간격
        public static DateTime DateOf(int day) => Start.AddDays((day - 1) / WorkDays * WeekDays + (day - 1) % WorkDays);
    }

    public static class Fmt
    {
        // 지역 설정(달력·구분 기호)과 상관없이 같은 글자 (C060)
        public static string Date(DateTime d) => d.ToString("yyyy.MM.dd", System.Globalization.CultureInfo.InvariantCulture);
        // 화면의 일차 표기 (C191, 4차 회의 261201 안건 2): "10일차" 대신 "2주차 5일". 5일 단위로 주가 넘어감
        public const int DaysPerWeek = GameCalendar.WorkDays;
        public static string DayName(int day) => day < 1 ? $"{day}일차" : $"{(day - 1) / DaysPerWeek + 1}주차 {(day - 1) % DaysPerWeek + 1}일";
        static readonly System.Text.RegularExpressions.Regex DayWord = new(@"(\d+)일차(와|는|를|가)?");
        // 글 속 "N일차"를 모두 "N주차 N일"로 (일차 설정 파일의 안내 글 · 규칙 글처럼 기획 원문 그대로 둔 글을 화면에 낼 때).
        //   "일차" 뒤 조사는 받침에 맞춤 (9일차와 → 2주차 4일과)
        public static string Days(string text) => string.IsNullOrEmpty(text) ? text : DayWord.Replace(text, m =>
            DayName(int.Parse(m.Groups[1].Value)) + (m.Groups[2].Value switch { "와" => "과", "는" => "은", "를" => "을", "가" => "이", _ => "" }));
        public static string FieldName(Field f) => f switch
        {
            Field.Name => "이름", Field.ResidentId => "주민번호", Field.BirthDate => "생년월일", Field.Address => "주소",
            Field.Photo => "사진", Field.Stamp => "도장", Field.IssueDate => "발급일", Field.TestDate => "검사일",
            Field.TestResult => "검사 결과", Field.CriminalRecord => "범죄기록", Field.Reason => "사유", Field.Destination => "목적지",
            Field.Temp => "체온", Field.Pulse => "맥박", Field.BloodPressure => "혈압", Field.Blood => "채혈", Field.Lung => "폐활량", Field.Disposition => "처분 결과", Field.Today => "오늘 날짜", _ => f.ToString(),
        };
        // 체온 (0.1도 단위 정수 → "37.8도". 글꼴에 ℃ 글자가 없을 수 있어 "도")
        public static string Temp(int x10) => $"{x10 / 10}.{x10 % 10}도";
        // 맥박 0 = 맥박 없음, 혈압 수축기 0 = 측정 불가 (윤신재 회신 261202, C178)
        public static string Pulse(int p) => p <= 0 ? "없음" : p + "회/분"; // C226 (받은 QA 261222): 맥박 단위 (체온 "도"처럼)
        public static string Bp(int sys, int dia) => sys <= 0 ? "측정 불가" : $"{sys}/{dia}";
        public static string ErrorText(ErrorKind e) => e switch
        {
            ErrorKind.None => "문제 없음",
            ErrorKind.NotInDatabase => "주민등록 DB에 없는 사람",
            ErrorKind.IdDigitMismatch => "주민번호가 DB와 다름",
            ErrorKind.BirthMismatch => "생년월일이 DB와 다름",
            ErrorKind.AddressMismatch => "주소가 DB와 다름",
            ErrorKind.ForgedStamp => "선별소 도장이 위조됨",
            ErrorKind.CertStampForged => "검역 소견서 도장이 위조됨",
            ErrorKind.OutsiderAppearance => "얼굴에 이상한 부분이 있음 · 외부인",
            ErrorKind.CriminalRecord => "범죄 이력이 있음",
            ErrorKind.QuarantineMissing => "검역 소견서가 없음",
            ErrorKind.QuarantineExpired => "검역 소견서 검사일이 지남",
            ErrorKind.PassMissing => "임시통행증이 없음",
            ErrorKind.PassDateWrong => "임시통행증의 날짜가 잘못됨 · 받은 날만 입성 가능",
            ErrorKind.AgeMismatch => "말한 나이가 임시통행증의 나이와 다름",
            ErrorKind.PhotoMismatch => "실제 얼굴이 임시통행증의 사진과 다름",
            ErrorKind.SpokenNameMismatch => "말한 이름이 임시통행증의 이름과 다름",
            ErrorKind.NotSeoul => "서울 사람이 아님",
            ErrorKind.EntryMissing => "입성 사유서가 없음",
            ErrorKind.EntryNameMismatch => "사유서의 이름이 DB와 다름",
            ErrorKind.EntryReasonDenied => "허용되지 않는 입성 사유",
            ErrorKind.EntryDestMismatch => "사유서의 목적지가 말한 목적지와 다름",
            ErrorKind.CertNameMismatch => "검역 소견서의 이름이 DB와 다름",
            ErrorKind.CertNotToday => "검역 소견서의 검사날짜가 오늘이 아님",
            ErrorKind.TempFever => "체온 이상 (저체온·발열)",
            ErrorKind.TempKill => "체온 위험 (사살 구간)",
            ErrorKind.PulseDeny => "맥박 이상 (서맥 · 빈맥)",
            ErrorKind.PulseKill => "맥박 위험 (사살 구간)",
            ErrorKind.BpDeny => "혈압 이상 (저·고혈압)",
            ErrorKind.BpKill => "혈압 위험 (사살 구간)",
            ErrorKind.TempRecheckKill => "다시 잰 체온 40.0 이상",
            ErrorKind.CriminalViolent => "폭력적인 행동을 함",
            ErrorKind.DetailMissing => "정밀 검역 소견서가 없음",
            ErrorKind.DetailNameMismatch => "정밀 검역 소견서의 이름이 DB와 다름",
            ErrorKind.DetailNotToday => "정밀 검역 소견서의 검사날짜가 오늘이 아님",
            ErrorKind.DeepMissing => "심층 검역 소견서가 없음",
            ErrorKind.DeepNameMismatch => "심층 검역 소견서의 이름이 DB와 다름",
            ErrorKind.DeepNotToday => "심층 검역 소견서의 검사날짜가 오늘이 아님",
            ErrorKind.DetailStampForged => "정밀 검역 소견서 도장이 위조됨",
            ErrorKind.DeepStampForged => "심층 검역 소견서 도장이 위조됨",
            ErrorKind.LungNoise => "폐잡음 (청진기로 다시 들어도 그대로)",
            _ => e.ToString(),
        };
    }
}
