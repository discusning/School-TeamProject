using System.Collections.Generic;
using System.Linq;

namespace ProtocolSeoul
{
    // 대조 상호작용 (4차 회의 261201 안건 3 "대조 상호작용 (필수)", C190):
    //   매뉴얼 항목 하나를 누르고 테이블(서류 검토 칸)을 누르면, 그 항목에 걸리는 것을 로그에 "~가 없다" · "~가 다르다"로 적음.
    //   걸리는 것이 없으면 "이상 없다". 대화 기능 없이 모든 거부 사유를 대조할 수 있게 함.
    // 판정은 Rules.Judge를 "그 항목의 규칙만 켠 날"로 불러 계산 (판정 기준은 Rules 한 곳, 보고서 8장 설계 원칙)
    public static class Contrast
    {
        // 매뉴얼 "필수 제출 서류" 항목이 보는 규칙 (서류가 없음). 임시통행증 없음은 규칙과 상관없이 Judge가 먼저 봄
        public static readonly ErrorKind[] DocKinds = { ErrorKind.PassMissing, ErrorKind.QuarantineMissing, ErrorKind.EntryMissing, ErrorKind.DetailMissing, ErrorKind.DeepMissing };

        public struct Result
        {
            public bool Found;       // 그 항목에 걸림 (거부 · 사살 · 신고 사유)
            public ErrorKind Reason; // 걸린 이유 (없으면 None)
            public string Text;      // 로그 문구 ("~가 없다" · "~가 다르다" · "이상 없다")
        }

        // thermoUsed · stethoUsed: 플레이어가 그 방문자에게 온도계 · 청진기를 썼는지.
        //   안 썼으면 다시 잰 결과를 모르는 것으로 보고 도구 없이 판정 (체온 37.1~39.9 → "다르다" + 다시 잴 수 있다는 안내)
        public static Result Check(Visitor v, DayConfig day, ResidentDatabase db, IEnumerable<ErrorKind> kinds, bool thermoUsed, bool stethoUsed)
        {
            var want = new HashSet<ErrorKind>(kinds);
            var one = UnityEngine.ScriptableObject.CreateInstance<DayConfig>();
            one.Day = day.Day;
            one.Thermometer = day.Thermometer && thermoUsed;
            one.Stethoscope = day.Stethoscope && stethoUsed;
            one.DetailSeoul = day.DetailSeoul;
            one.Rules = day.Rules.Where(want.Contains).ToList();
            try
            {
                var (verdict, reason) = Rules.Judge(v, one, db);
                if (verdict == Verdict.Pass) return new Result { Found = false, Reason = ErrorKind.None, Text = "이상 없다" };
                string text = Say(v, reason);
                // 다시 잴 수 있는데 아직 안 잼: 도구 안내를 붙임
                if (reason == ErrorKind.TempFever && day.Thermometer && !thermoUsed && Rules.ThermometerUsable(v, day)) text += " (온도계로 다시 잴 수 있다)";
                if (reason == ErrorKind.LungNoise && day.Stethoscope && !stethoUsed) text += " (청진기로 다시 들을 수 있다)";
                return new Result { Found = true, Reason = reason, Text = text };
            }
            finally { UnityEngine.Object.DestroyImmediate(one); }
        }

        // 이유마다 로그 문구. 서류가 없으면 "~가 없다", 값이 맞지 않으면 "~가 다르다"
        //   체온 · 맥박 · 혈압은 거부 · 사살 구간을 문구로 알려 주지 않음 (매뉴얼 기준표로 플레이어가 판단)
        public static string Say(Visitor v, ErrorKind e) => e switch
        {
            ErrorKind.PassMissing => "임시통행증이 없다",
            ErrorKind.QuarantineMissing => "검역 소견서가 없다",
            ErrorKind.EntryMissing => "입성 사유서가 없다",
            ErrorKind.DetailMissing => "정밀 검역 소견서가 없다",
            ErrorKind.NotInDatabase => "주민등록 DB에 이름이 없다",
            ErrorKind.IdDigitMismatch => "주민번호가 DB와 다르다",
            ErrorKind.BirthMismatch => "생년월일이 DB와 다르다",
            ErrorKind.AddressMismatch => "주소가 DB와 다르다",
            ErrorKind.ForgedStamp => string.IsNullOrEmpty(v.Pass?.Stamp) ? "선별소 도장이 없다" : "선별소 도장이 진짜와 다르다",
            ErrorKind.CertStampForged => string.IsNullOrEmpty(v.Cert?.Stamp) ? "검역 소견서 도장이 없다" : "검역 소견서 도장이 진짜와 다르다",
            ErrorKind.OutsiderAppearance => "얼굴이 정상과 다르다",
            ErrorKind.PhotoMismatch => "얼굴이 임시통행증 사진과 다르다",
            ErrorKind.PassDateWrong => "임시통행증 발급일이 오늘과 다르다",
            ErrorKind.AgeMismatch => "말한 나이가 임시통행증과 다르다",
            ErrorKind.SpokenNameMismatch => "말한 이름이 임시통행증과 다르다",
            ErrorKind.NotSeoul => "주소가 서울과 다르다",
            ErrorKind.CriminalRecord => "DB에 범죄 기록이 있다",
            ErrorKind.CriminalViolent => "방문자가 위협하는 말을 했다",
            ErrorKind.QuarantineExpired => "검역 소견서 검사일이 지났다",
            ErrorKind.CertNameMismatch => "검역 소견서 이름이 DB와 다르다",
            ErrorKind.CertNotToday => "검역 소견서 검사일이 오늘과 다르다",
            ErrorKind.TempFever or ErrorKind.TempKill => "체온이 정상 범위와 다르다",
            ErrorKind.TempRecheckKill => "다시 잰 체온이 정상 범위와 다르다",
            ErrorKind.PulseDeny or ErrorKind.PulseKill => "맥박이 정상 범위와 다르다",
            ErrorKind.BpDeny or ErrorKind.BpKill => "혈압이 정상 범위와 다르다",
            ErrorKind.DetailNameMismatch => "정밀 검역 소견서 이름이 DB와 다르다",
            ErrorKind.DetailNotToday => "정밀 검역 소견서 검사일이 오늘과 다르다",
            ErrorKind.DeepMissing => "심층 검역 소견서가 없다",
            ErrorKind.DeepNameMismatch => "심층 검역 소견서 이름이 DB와 다르다",
            ErrorKind.DeepNotToday => "심층 검역 소견서 검사일이 오늘과 다르다",
            ErrorKind.DetailStampForged => string.IsNullOrEmpty(v.Detail?.Stamp) ? "정밀 검역 소견서 도장이 없다" : "정밀 검역 소견서 도장이 진짜와 다르다",
            ErrorKind.DeepStampForged => string.IsNullOrEmpty(v.Deep?.Stamp) ? "심층 검역 소견서 도장이 없다" : "심층 검역 소견서 도장이 진짜와 다르다",
            ErrorKind.LungNoise => "폐 소리가 정상과 다르다",
            ErrorKind.EntryNameMismatch => "입성 사유서 이름이 DB와 다르다",
            ErrorKind.EntryReasonDenied => "입성 사유가 허용 사유와 다르다",
            ErrorKind.EntryDestMismatch => "사유서 목적지가 말한 목적지와 다르다",
            _ => Fmt.ErrorText(e),
        };

        // 그날 규칙 중 어느 매뉴얼 항목에도 없는 것 (대조 불가 사유). 임시통행증 없음은 늘 봄
        public static List<ErrorKind> Uncovered(DayConfig day, IEnumerable<IEnumerable<ErrorKind>> items)
        {
            var all = new HashSet<ErrorKind>(items.SelectMany(x => x));
            return day.Rules.Append(ErrorKind.PassMissing).Distinct().Where(k => !all.Contains(k)).ToList();
        }
    }
}
