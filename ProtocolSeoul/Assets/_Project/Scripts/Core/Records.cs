using System;
using System.Collections.Generic;
using System.Linq;

namespace ProtocolSeoul
{
    // 주민등록 DB 한 줄 (보고서 8장 데이터 구조)
    public class Resident
    {
        public string Name, ResidentId, Address, CriminalRecord; // 범죄 이력 없으면 null
        public string Disposition; // 처분 결과 (범죄DB, 9일차~ 표시. C146 임시값). 범죄 이력 없으면 null
        public DateTime BirthDate;
        public Face Face;
        public int DrawKey; // 방문자 뽑기에서 같은 날 초상 겹침을 거르는 번호 (C280, Portraits.DrawReserved). 화면 초상은 Face.Portrait
    }

    // 임시 통행증 — 1차 선별소 발급. DB 항목 복사본 + 발급일 + 도장
    public class TravelPass
    {
        public string Name, ResidentId, Address, Stamp, CriminalRecord; // 범죄기록 칸 (2일차~, 261122). 없으면 null
        public DateTime BirthDate, IssueDate;
        public Face Photo;
        public TravelPass Clone() => (TravelPass)MemberwiseClone();
    }

    // 방사능/바이러스 검역 소견서 — 검사일·결과·도장부터 (보고서 10장 제안)
    public class QuarantineCert
    {
        public string Name, Result, Stamp;
        public DateTime TestDate;
        // 간이 검사 (6일차~, 2주차 원문 261130): 체온 (0.1도 단위) · 맥박 · 혈압. 판정 기준은 윤신재 회신 261202 (C178, Rules.cs)
        public int TempX10;
        public int Pulse;                   // 0 = 맥박 없음
        public int Systolic, Diastolic;     // 혈압. 판정은 수축기(앞 숫자)만. 수축기 0 = 측정 불가
        public string BloodPressure => Fmt.Bp(Systolic, Diastolic); // 화면은 120/80처럼 두 숫자
    }

    // 정밀 검역 소견서 (11일차~, C276): 이름 · 검사날짜 · 도장 (채혈 · 폐활량 값은 LungNoise 규칙을 켜기 전까지 화면에 없음). 심층 검역 소견서도 같은 칸 (Blood · Lung 없음)
    public class DetailCert
    {
        public string Name, Blood, Lung, Stamp;
        public DateTime TestDate;
    }

    // 입성 사유서 (3일차~, 1주차 스토리 261122): 이름 · 사유 · 목적지
    public class EntryPermit
    {
        public string Name, Reason, Destination;
    }

    public class Visitor
    {
        public bool PassMissing;            // 임시통행증을 안 냄 (Pass는 DB 찾기용으로만 남음)
        public string SaidName;             // 말한 이름 (1일차 대화 로그 대조)
        public int SaidAge = -1;            // 말한 나이 (1일차)
        public string SaidDest;             // 말한 목적지 (3일차 사유서 대조)
        public EntryPermit Permit;          // 입성 사유서 (없을 수 있음)
        public string Story;                // 대본 인물 (kang · jin). 일반 방문자는 null
        public string Line;                 // 말풍선 대사
        public Face Face;                   // 부스에 실제로 보이는 얼굴
        public TravelPass Pass;
        public QuarantineCert Cert;         // 없을 수 있음
        public DetailCert Detail;           // 정밀 검역 소견서 (11일차~, 없을 수 있음. 내는 사람은 DayConfig.DetailSeoul)
        public DetailCert Deep;             // 심층 검역 소견서 (13일차~ 서울지역 외 사람만, 없을 수 있음, C276)
        public int BodyTempX10 = 365;       // 온도계로 다시 잰 체온 (7일차~, C146). 정해진 값 (방문자별). 결과 3갈래: 정상 · 그대로 · 40.0 이상 (C178)
        public bool LungRecheckNormal = true; // 청진기로 다시 들으면 정상인지 (10일차~, C146). 정해진 값 (방문자별)
        public bool Violent;                // 폭력적인 행동 (9일차~ 범죄DB, 대사로 나타남. C146 임시값)
        public ErrorKind Planted;           // 생성기가 심은 오류 (QA용)
        public Verdict Correct;             // 정답 (Judge가 계산)
        public ErrorKind Reason;            // 정답 이유 (Judge가 찾은 오류)
    }

    public class ResidentDatabase
    {
        private readonly Dictionary<string, Resident> _byName = new();
        public IReadOnlyCollection<Resident> All => _byName.Values;
        public void Add(Resident r) => _byName.Add(r.Name, r);
        public bool Contains(string name) => _byName.ContainsKey(name);
        // 단말기는 이름으로 검색 (주민번호 한 자리 오류를 찾을 수 있게)
        public Resident FindByName(string name) => name != null && _byName.TryGetValue(name, out var r) ? r : null;

        static readonly string[] Surnames = { "김", "이", "박", "최", "정", "강", "조", "윤", "장", "임", "한", "오", "서", "신", "권", "황" };
        static readonly string[] Given = { "민준", "서연", "도윤", "하은", "시우", "지유", "예준", "서윤", "하준", "지민", "주원", "수아", "지호", "채원", "건우", "다은", "우진", "소율", "현우", "예린", "선우", "가은", "유찬", "나연" };
        public static readonly string[] Districts = { "강남", "서초", "송파", "용산", "마포", "종로" };
        static readonly string[] Crimes = { "절도 (2047)", "강도 (2048)", "배급품 위조 (2049)", "폭행 (2046)" };

        // 서울 밖 도시 (1일차엔 서울 사람만 받음, 2일차 DB 복구 뒤 모든 도시 사람). 도시 이름은 가정
        static readonly string[] OtherCities = { "인천 부평", "수원 팔달", "대전 유성", "부산 해운대" };
        public const string Seoul = "서울";
        public static bool IsSeoul(string address) => address != null && address.StartsWith(Seoul + " ");

        public static string MakeAddress(Random rng)
        {
            string area = rng.NextDouble() < 0.25 ? OtherCities[rng.Next(OtherCities.Length)] : Seoul + " " + Districts[rng.Next(Districts.Length)];
            return $"{area} {(char)('A' + rng.Next(4))}-{rng.Next(1, 21)} 블록";
        }

        public static string MakeId(DateTime birth, Random rng)
        {
            int gender = rng.Next(2);
            int g = birth.Year >= 2000 ? 3 + gender : 1 + gender;
            return $"{birth:yyMMdd}-{g}{rng.Next(0, 1000000):000000}";
        }

        // 2050년 서울 생존 구역 주민 count명 (같은 seed면 같은 DB)
        public static ResidentDatabase Generate(int seed, int count = 60)
        {
            var rng = new Random(seed);
            var db = new ResidentDatabase();
            var drawReserved = Portraits.DrawReserved(); // C280
            while (db._byName.Count < count)
            {
                string name = Surnames[rng.Next(Surnames.Length)] + Given[rng.Next(Given.Length)];
                if (db.Contains(name)) continue;
                // 출생 1950~2037년 (나이 13~100세). C207: 윤신재 확정 초안 건의 "일반 방문자 13~100세" (전에는 1950~2046년 · 4~100세, C177)
                //   난수는 전처럼 1950~2046에서 뽑고, 2038~2046(12세 이하)만 9년 당겨 2029~2037(13~21세)로 → 13세 이상 주민의 DB 내용은 그대로
                int year = rng.Next(BirthMinYear, OldBirthMaxYear + 1);
                if (year > BirthMaxYear) year -= OldBirthMaxYear - BirthMaxYear;
                var birth = new DateTime(year, rng.Next(1, 13), rng.Next(1, 29));
                var r = new Resident
                {
                    Name = name,
                    BirthDate = birth,
                    ResidentId = MakeId(birth, rng),
                    Address = MakeAddress(rng),
                    Face = new Face(rng.Next(4), rng.Next(4)),
                    CriminalRecord = rng.NextDouble() < 0.2 ? Crimes[rng.Next(Crimes.Length)] : null,
                };
                // 초상: 나이·성별 맞는 그림 중 하나 (난수를 더 뽑지 않아 기존 DB 내용은 그대로)
                r.Face.Portrait = Portraits.Pick(birth, r.ResidentId, r.Face.Skin * 4 + r.Face.Hair + birth.Day + db._byName.Count, reserved: drawReserved, forDraw: true);
                db.Add(r);
            }
            // C177: 초상 30장을 모두 쓰도록. 아직 아무도 안 쓴 일반 초상이 있으면, 그 초상이 나이·성별 후보에 드는 주민 중
            //   지금 초상을 다른 주민과 같이 쓰는 사람 하나를 그 초상으로 옮김 (난수를 안 뽑아 다른 DB 내용은 그대로)
            void UseAll(HashSet<int> reserved)
            {
                for (bool moved = true; moved;)
                {
                    moved = false;
                    var used = db._byName.Values.GroupBy(x => x.Face.Portrait).ToDictionary(g => g.Key, g => g.Count());
                    // C207: 12세 이하 초상(Portraits.IsKid)은 일반 방문자에게 안 씀 → 옮길 대상에서 뺌
                    foreach (var e in Portraits.All.Where(e => !reserved.Contains(e.Id) && !Portraits.IsKid(e.Id) && !used.ContainsKey(e.Id)))
                    {
                        var who = db._byName.Values.FirstOrDefault(x => used[x.Face.Portrait] > 1
                            && Portraits.Candidates(Portraits.Age(x.BirthDate), Portraits.IsMale(x.ResidentId), reserved: reserved, forDraw: true).Any(c => c.Id == e.Id));
                        // C181: 나이·성별이 맞는 주민이 없으면 (예: p24 20대 초반 여성) 초상을 같이 쓰는 주민 중 성별 같고 나이가 가장 가까운 1명의
                        //   출생 연도(·성별)를 그 초상에 맞게 고침. 월·일 · 주민번호 뒷자리 숫자는 그대로, 출생 범위 1950~2046 안 (난수 안 씀)
                        if (who == null)
                        {
                            int lo = Math.Max(e.MinAge, Portraits.GameYear - BirthMaxYear), hi = Math.Min(e.MaxAge, Portraits.GameYear - BirthMinYear);
                            int Dist(Resident x) { int a = Portraits.Age(x.BirthDate); return a < lo ? lo - a : a > hi ? a - hi : 0; }
                            who = db._byName.Values.Where(x => used[x.Face.Portrait] > 1)
                                .OrderBy(x => Portraits.DrawMale(e) is not bool m || Portraits.IsMale(x.ResidentId) == m ? 0 : 1).ThenBy(Dist).FirstOrDefault();
                            if (who == null) continue;
                            int age = Math.Clamp(Portraits.Age(who.BirthDate), lo, hi);
                            bool male = Portraits.DrawMale(e) ?? Portraits.IsMale(who.ResidentId);
                            who.BirthDate = new DateTime(Portraits.GameYear - age, who.BirthDate.Month, who.BirthDate.Day);
                            int g = who.BirthDate.Year >= 2000 ? (male ? 3 : 4) : (male ? 1 : 2);
                            who.ResidentId = $"{who.BirthDate:yyMMdd}-{g}{who.ResidentId.Substring(8)}";
                        }
                        who.Face.Portrait = e.Id;
                        moved = true;
                        break;
                    }
                }
            }
            UseAll(drawReserved);
            // C280: 뽑기용 번호를 적어 둔 뒤, 지금 예약된 초상(한00 · 박00)을 가진 주민은 나이 · 성별이 맞는 다른 초상으로 (가장 적게 쓰인 것). 풀린 초상(p14 · p16)도 쓰이게
            foreach (var x in db._byName.Values) x.DrawKey = x.Face.Portrait;
            foreach (var x in db._byName.Values.Where(x => Portraits.IsReserved(x.Face.Portrait)))
                x.Face.Portrait = Portraits.Candidates(Portraits.Age(x.BirthDate), Portraits.IsMale(x.ResidentId), forDraw: true)
                    .OrderBy(e => db._byName.Values.Count(o => o.Face.Portrait == e.Id)).First().Id;
            UseAll(Portraits.Reserved);
            // C284: 화면 초상만 바꿈 (C282 QA 7명). 뽑기용 번호는 그대로
            foreach (var x in db._byName.Values)
                x.Face.Portrait = Portraits.ScreenFor(x.Face.Portrait, Portraits.Age(x.BirthDate), Portraits.IsMale(x.ResidentId));
            // 처분 결과 (범죄DB 9일차~ 표시, C146 임시값): 난수를 더 뽑지 않고 이름 글자로 고름 (기존 DB 내용 그대로)
            foreach (var x in db._byName.Values.Where(x => x.CriminalRecord != null))
                x.Disposition = Week2Temp.Dispositions[x.Name.Sum(ch => ch) % Week2Temp.Dispositions.Length];
            // 대본 인물 진00 (20대 후반 남). 위조 서류가 완벽해 DB와 맞음 (1주차 스토리 261122 강00 이벤트). 세부 값은 가정
            var jin = new Resident { Name = JinName, BirthDate = JinBirth, ResidentId = JinId, Address = "서울 마포 B-7 블록", Face = new Face(1, 0) };
            jin.Face.Portrait = Portraits.Pick(JinBirth, JinId, 0, allowReserved: true);
            jin.DrawKey = jin.Face.Portrait;
            db.Add(jin);
            // 대본 인물 강00 (56세 남). 4일차에 진00과 같은 방식의 위조 서류로 옴 → DB와 맞음 (1주차 스토리 261122 분기 B·C). 주소는 가정
            var kang = new Resident { Name = KangName, BirthDate = KangBirth, ResidentId = KangId, Address = "서울 용산 C-3 블록", Face = new Face(2, 2) };
            kang.Face.Portrait = Portraits.Pick(KangBirth, KangId, 0, allowReserved: true);
            kang.DrawKey = kang.Face.Portrait;
            db.Add(kang);
            return db;
        }

        public const int BirthMinYear = 1950, BirthMaxYear = 2037; // 방문자(주민 DB) 출생 연도 범위 = 나이 13~100세 (C207. 전에는 2046, C177)
        const int OldBirthMaxYear = 2046;                            // 전 범위 (난수 순서 유지용)
        public const int MinAge = Portraits.GameYear - BirthMaxYear; // 13
        public const string JinName = "진00", KangName = "강00";
        public static readonly DateTime KangBirth = new(1994, 11, 2); // 2050 − 1994 = 56세 (C082)
        public const string KangId = "941102-1530271";
        public static readonly DateTime JinBirth = new(2022, 6, 14); // 진00 (값은 전과 같음. 예약 초상 목록이 씀, C151)
        public const string JinId = "220614-3482915";

        public IEnumerable<Resident> Clean => All.Where(r => r.CriminalRecord == null && r.Name != JinName && r.Name != KangName);
        public IEnumerable<Resident> Criminals => All.Where(r => r.CriminalRecord != null && r.Name != KangName);
    }
}
