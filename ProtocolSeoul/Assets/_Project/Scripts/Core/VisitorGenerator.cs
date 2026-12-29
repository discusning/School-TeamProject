using System;
using System.Collections.Generic;
using System.Linq;

namespace ProtocolSeoul
{
    // 방문자 생성 (페이퍼 플리즈 방식, 보고서 8장): DB에서 주민 1명을 뽑아 서류를 정확히 복사
    // → 일정 확률로 오류 하나를 심음 → 정답은 Rules.Judge가 계산.
    public class VisitorGenerator
    {
        private readonly Random _rng;
        private readonly ResidentDatabase _db;

        static readonly string[] Lines =
        {
            "통행증 여기 있습니다.", "강남 쪽 배급소에 가야 해요.", "오늘 안에 들어가야 합니다.", "선별소에서 바로 왔어요.",
            "가족이 안에서 기다리고 있어요.", "줄이 너무 길었네요… 여기요.", "검사는 다 받았습니다.", "빨리 좀 부탁드려요.",
        };
        // C250 (받은 QA 261222 윤신재 버그 2): 통행증을 안 낸 방문자는 통행증을 낸다는 말을 하지 않음 → 같은 목록의 다른 말로 바꿈.
        //   난수는 전과 같이 한 번만 뽑음 → 같은 seed의 방문자 · 오류 순서가 전과 같음
        public static bool HandsOverPass(string line) => line != null && (line.Contains("여기 있습니다") || line.Contains("여기. 있습니다") || line.Contains("여기요"));
        static string LineAt(int i, bool passMissing)
        {
            while (passMissing && HandsOverPass(Lines[i])) i = (i + 2) % Lines.Length;
            return Lines[i];
        }
        static readonly string[] OutsiderLines = { "안녕하세요. 저는 이 구역 주민입니다.", "통행증. 여기. 있습니다.", "들여보내 주세요. 집에… 가야 해요." };
        static readonly string[] Strangers = { "백도현", "남궁별", "마서진", "탁지후", "여은솔", "편하람" };
        // 3일차~ 말한 목적지 · 사유서 목적지 (목적지 이름은 가정)
        public static readonly string[] Destinations = { "강남 배급소", "용산 의료소", "마포 거주 구역", "종로 작업장" };

        // 강00 귓속말 (1주차 스토리 261122 강00 이벤트 ① 원문 그대로)
        public const string KangLine = "내가 벙커에 들어가게 해달라는 게 아니요. 곧 이 서류를 들고 당당하게 문을 두드릴 진00이라는 놈이 있을 거요. 그 놈은 짐승보다 못 한 놈이니 절대 들여보내지 마시오.";

        // C239 확인 실행 전용: 켜면 온도계 날 발열 방문자 최소 1명 보장을 끔 (고치기 전과 비교). 게임에서는 늘 꺼짐(false)
        public static bool NoFeverFloor;

        // C250 (받은 QA 261222 윤신재 결정 4): 새 게임마다 방문자 seed를 새로 뽑음 (0~65535, 지금 seed와 다른 값)
        public static int NewSeed(int old)
        {
            int s;
            do s = Guid.NewGuid().GetHashCode() & 0xffff; while (s == old);
            return s;
        }

        public VisitorGenerator(ResidentDatabase db, int seed) { _db = db; _rng = new Random(seed); }

        // C293: 예전 저장 파일(SaveData.Draw 0)의 근무 중이던 날을 이어 할 때 켬 — 정밀 · 심층 도장 위조를 빼고 뽑아 저장할 때와 같은 방문자가 나옴
        public bool OldDraw;

        public List<Visitor> GenerateDay(DayConfig day)
        {
            var kinds = OldDraw ? day.Rules.Where(k => k is not (ErrorKind.DetailStampForged or ErrorKind.DeepStampForged)).ToList() : day.Rules;
            var list = new List<Visitor>();
            var used = new HashSet<string>();
            for (int i = 0; i < day.VisitorCount; i++)
            {
                var kind = ErrorKind.None;
                if (kinds.Count > 0 && _rng.NextDouble() < day.ErrorRate) kind = kinds[_rng.Next(kinds.Count)];
                list.Add(Generate(day, kind, used));
            }
            // 하루에 오류가 하나도 없으면 연습이 안 되므로 마지막 1명에게 심음.
            // 7일차~ 체온 · 10일차~ 폐잡음은 다시 재면 정상(통과)일 수 있어 "모두 통과"인 동안 다시 심음 (1~5일차는 전과 같이 한 번)
            for (int tries = 0; tries < 10 && kinds.Count > 0 && list.All(v => v.Correct == Verdict.Pass); tries++)
                list[list.Count - 1] = Generate(day, kinds[_rng.Next(kinds.Count)], used);
            // C188 (4차 회의 261201 버그 1 "9일차 범죄 기록이 판정에 반영되지 않는다"): 범죄DB가 나오는 9일차~에 범죄 이력 방문자가 0명이면
            //   (켜진 오류 23종 중 범죄는 2종 · 오류 비율 0.6 · 8명 → (1 − 0.6×2/23)^8 ≈ 0.65, 약 2/3 날은 0명 → 범죄 기록으로 거부할 일이 없음) 문제 없는 일반 방문자 1명을 범죄 이력 방문자(거부)로 바꿈 (가정)
            if (day.HasCrimeDb && day.Has(ErrorKind.CriminalRecord) && !list.Any(v => v.Pass.CriminalRecord != null && !v.Violent))
            {
                var clean = Enumerable.Range(0, list.Count).Where(i => list[i].Planted == ErrorKind.None).ToList();
                // C195 연계: 문제 없는 방문자가 0명인 날(seed 194 9일차)은 아무 일반 방문자 1명을 바꿈. 범죄 이력도 거부라 "하루 1명 이상 오류"는 그대로
                if (clean.Count == 0) clean = Enumerable.Range(0, list.Count).ToList();
                if (clean.Count > 0) list[clean[_rng.Next(clean.Count)]] = Generate(day, ErrorKind.CriminalRecord, used);
            }
            // C239 (6차 회의 261222 안건 2 "재검 대상 미출현 → 이상 수치 캐릭터 출현 추가"): 온도계가 있는 날(8일차~)에 소견서 체온이 재검 범위(37.1~39.9)인 방문자가 0명이면
            //   (켜진 오류 17~21종 중 발열 1종 · 오류 비율 0.6 · 8~10명 → 하루 0명일 확률 약 0.7~0.75) 문제 없는 일반 방문자 1명을 발열 방문자로 바꿈.
            //   다시 잰 결과(정상 · 그대로 · 40.0 이상)는 전과 같은 비율 (Week2Temp). 문제 없는 방문자가 없으면 범죄 이력이 아닌 아무 방문자
            if (!NoFeverFloor && day.Thermometer && day.Has(ErrorKind.TempFever) && !list.Any(v => v.Cert != null && Rules.Fever(v.Cert.TempX10)))
            {
                var clean = Enumerable.Range(0, list.Count).Where(i => list[i].Planted == ErrorKind.None).ToList();
                if (clean.Count == 0) clean = Enumerable.Range(0, list.Count).Where(i => list[i].Planted is not (ErrorKind.CriminalRecord or ErrorKind.CriminalViolent)).ToList();
                if (clean.Count > 0) list[clean[_rng.Next(clean.Count)]] = Generate(day, ErrorKind.TempFever, used);
            }
            SplitSameFaces(list, day);
            // 대본 인물 (에셋 ScriptedVisitors): 강00은 앞쪽, 진00은 그 뒤 끝 무렵에 옴 (순서 자리는 가정)
            if (day.ScriptedVisitors.Contains("kang")) list.Insert(Math.Min(1, list.Count), Kang(day));
            if (day.ScriptedVisitors.Contains("jin")) list.Insert(Math.Max(0, list.Count - 1), Jin(day));
            // 4일차 강00 (분기 B·C): 3일차에 진00을 들여보냈을 때만 위조 서류로 옴 (순서 자리는 가정)
            if (day.ScriptedVisitors.Contains(KangForged) && JinPassed) list.Insert(list.Count / 2, ForgedKang(day));
            // 4일차 강00의 사례 (분기 A): 3일차에 진00을 거부·반려했을 때 심사대 앞에 와서 고마움을 표한 후 사라짐 (순서 자리는 가정)
            else if (day.ScriptedVisitors.Contains(KangForged) && JinDenied) list.Insert(list.Count / 2, ThanksKang(day));
            // 2주차 스토리 인물 (C147): 난수를 쓰지 않음 → 일반 방문자는 C146과 같음. 9일차 한00은 6일차에 교환했을 때만
            foreach (var id in day.ScriptedVisitors)
                if (Week2Story.Is(id) && Week2Story.Comes(id, Story)) list.Insert(Week2Temp.StorySlot(id, list.Count), Week2Visitor(id, day));
            return list;
        }

        // C280 재작업: 같은 날 같은 초상이 남았으면 (뒤에 온 사람을 바꿀 후보가 없던 날) 그중 사람과 상관없는 값만 다른 방문자(또는 문제 없는 방문자)를 같은 지역의 오늘 안 온 다른 주민으로 바꿈.
        //   난수를 안 뽑음 → 나머지 방문자 · 오류 · 정답은 그대로. 사진 불일치(남의 얼굴)로 겹친 것은 전과 같이 둠
        static readonly HashSet<ErrorKind> AnyPersonKinds = new()
        {
            ErrorKind.None, ErrorKind.PassMissing, ErrorKind.PassDateWrong, ErrorKind.ForgedStamp, ErrorKind.QuarantineMissing, ErrorKind.CertStampForged, ErrorKind.CertNotToday, ErrorKind.DetailStampForged, ErrorKind.DeepStampForged,
            ErrorKind.EntryMissing, ErrorKind.EntryReasonDenied, ErrorKind.EntryDestMismatch,
            ErrorKind.TempFever, ErrorKind.TempKill, ErrorKind.PulseDeny, ErrorKind.PulseKill, ErrorKind.BpDeny, ErrorKind.BpKill,
        };
        void SplitSameFaces(List<Visitor> list, DayConfig day)
        {
            if (!day.HasVitals) return; // 초상이 모자란 날은 9일차~만 있음
            foreach (var v in list.Where(x => AnyPersonKinds.Contains(x.Planted)).OrderBy(x => x.Planted == ErrorKind.None ? 0 : 1).ToList())
            {
                if (!list.Any(x => x != v && x.Planted != ErrorKind.PhotoMismatch && x.Face.Portrait == v.Face.Portrait)) continue;
                var r = _db.Clean.FirstOrDefault(x => ResidentDatabase.IsSeoul(x.Address) == ResidentDatabase.IsSeoul(v.Pass.Address) && !Portraits.IsReserved(x.Face.Portrait)
                    && !list.Any(o => o.Pass.Name == x.Name || o.Face.Portrait == x.Face.Portrait || o.Pass.Photo.Portrait == x.Face.Portrait));
                if (r == null) continue;
                v.Face = v.Pass.Photo = r.Face;
                v.Pass.Name = r.Name; v.Pass.ResidentId = r.ResidentId; v.Pass.BirthDate = r.BirthDate; v.Pass.Address = r.Address;
                if (v.Cert != null) v.Cert.Name = r.Name;
                if (v.Permit != null) v.Permit.Name = r.Name;
                if (v.Detail != null) v.Detail.Name = r.Name;
                if (v.Deep != null) v.Deep.Name = r.Name;
                (v.Correct, v.Reason) = Rules.Judge(v, day, _db);
            }
        }

        // 4일차 대본 자리 이름 (에셋 ScriptedVisitors) · 방문자 Story 값
        public const string KangForged = "kang_forged";
        // 3일차 진00을 통과시켰는지 (게임이 넘겨줌). 4일차 강00 등장 조건
        public bool JinPassed;
        // 3일차 진00을 거부·반려(통과 아님)했는지. 4일차 강00의 사례 등장 조건 (분기 A)
        public bool JinDenied;
        public const string KangThanks = "kang_thanks";
        // 2주차 스토리 상태 (게임이 넘겨줌). 9일차 한00 등장 조건 (C147)
        public Week2State Story;

        // 2주차 스토리 인물 (C147): 서류 없이 대사 · 선택만. 판정하지 않음 (장부에 안 넣음)
        Visitor Week2Visitor(string id, DayConfig day)
        {
            var face = new Face(1, 1) { Portrait = Week2Story.Portrait(id) };
            var ev = Week2Story.Get(id, Story ?? new Week2State());
            string first = ev.Lines.Count > 0 ? ev.Lines[ev.Lines.Count - 1].text : "";
            return new Visitor
            {
                Story = id, Line = first, Face = face, PassMissing = true, Planted = ErrorKind.None, Correct = Verdict.Pass,
                Pass = new TravelPass { Name = Week2Story.Speaker(id), ResidentId = "", BirthDate = day.Today, Address = "", Photo = face, IssueDate = day.Today, Stamp = "" },
            };
        }

        // 위조 도장 글자: 모양이 다른 도장 3/4, 도장 없음("") 1/4 (비율은 가정)
        string ForgedStampText() => _rng.Next(4) == 0 ? "" : Rules.ForgedStamps[_rng.Next(Rules.ForgedStamps.Length)];

        // 강00의 사례 (4일차 분기 A) 대사. 원문은 장면 설명뿐이라 대사 문장은 가정
        //   원문: "진00이 거부당했다는 소식을 들은 강00은 심사대 앞에서 고마움을 표한 후 사라짐.(물질적인 감사)"
        //         "사연을 물어보면 자신의 딸이 진00의 조직에게 장난처럼 살해당했다고 고백함."
        public const string KangThanksLine = "진00을 돌려보냈다고 들었소. 고맙소. 얼마 안 되지만 이건 내 성의요.";
        public const string KangAskLine = "무슨 사연이 있습니까?";
        public const string KangConfessLine = "내 딸이… 진00의 조직에게 장난감같이 다뤄지다 살해당했소."; // C226 (받은 QA 261222 버그 4): 장난처럼 → 장난감같이 다뤄지다

        bool Speaks(DayConfig day) => day.Has(ErrorKind.SpokenNameMismatch) || day.Has(ErrorKind.AgeMismatch);
        static bool PermitDay(DayConfig day) => day.HasPermit;
        static bool CertDay(DayConfig day) => day.HasCert;

        public Visitor Generate(DayConfig day, ErrorKind kind, HashSet<string> used = null)
        {
            used ??= new HashSet<string>();
            var pool = (kind is ErrorKind.CriminalRecord or ErrorKind.CriminalViolent ? _db.Criminals : _db.Clean).Where(r => !used.Contains(r.Name)).ToList();
            // 정밀 · 심층 검역 소견서 오류는 그 서류를 내는 사람에게만 (C146 · C276)
            bool detailKind = kind is ErrorKind.DetailMissing or ErrorKind.DetailNameMismatch or ErrorKind.DetailNotToday or ErrorKind.DetailStampForged or ErrorKind.LungNoise;
            if (detailKind || kind is ErrorKind.DeepMissing or ErrorKind.DeepNameMismatch or ErrorKind.DeepNotToday or ErrorKind.DeepStampForged)
            {
                bool seoul = detailKind && day.DetailSeoul;
                var who = pool.Where(r => ResidentDatabase.IsSeoul(r.Address) == seoul).ToList();
                if (who.Count > 0) pool = who;
            }
            // 1일차 (서울 사람만): 서울 아님을 심을 때만 서울 밖 사람, 아니면 서울 사람
            if (day.Has(ErrorKind.NotSeoul))
            {
                var city = pool.Where(r => ResidentDatabase.IsSeoul(r.Address) == (kind != ErrorKind.NotSeoul)).ToList();
                if (city.Count > 0) pool = city;
            }
            if (pool.Count == 0) pool = _db.All.ToList();
            // 이벤트 캐릭터 예약 초상(Portraits.Reserved)을 가진 주민은 일반 입성자로 안 뽑음 (목록이 비면 그대로)
            if (Portraits.Reserved.Count > 0)
            {
                var open = pool.Where(x => !Portraits.IsReserved(x.Face.Portrait)).ToList();
                if (open.Count > 0) pool = open;
            }
            // 같은 날 같은 초상 그림이 두 번 나오지 않게 (남은 사람이 있을 때만)
            var fresh = pool.Where(x => !used.Contains("#P" + x.DrawKey)).ToList();
            var wide = pool; // C280
            if (fresh.Count > 0) pool = fresh;
            var r = pool[_rng.Next(pool.Count)];
            used.Add(r.Name);
            used.Add("#P" + r.DrawKey); // 다음 사람 뽑기는 뽑힌 사람 기준 그대로 (아래에서 바꿔도)
            // C280: 뽑힌 사람의 화면 초상이 오늘 이미 나왔으면, 후보 목록에서 그다음 사람 중 안 나온 초상으로 (난수를 더 뽑지 않음. 없으면 그대로)
            if (used.Contains("#F" + r.Face.Portrait))
            {
                int at = pool.IndexOf(r);
                r = pool.Skip(at + 1).Concat(pool.Take(at)).Concat(wide).FirstOrDefault(x => !used.Contains("#F" + x.Face.Portrait))
                    ?? pool.Skip(at).Concat(pool.Take(at)).Concat(wide).FirstOrDefault(x => !used.Contains("#N" + x.Name)) ?? r; // 안 나온 초상이 없으면 오늘 안 온 사람 (C280 재작업)
            }
            used.Add("#N" + r.Name); // C280 재작업: 바뀌어 실제로 온 사람의 이름. 뽑기 목록(위 r.Name)은 그대로 두어 같은 seed의 다음 방문자가 안 바뀜
            used.Add("#F" + r.Face.Portrait);

            var v = new Visitor
            {
                Face = r.Face,
                Pass = new TravelPass
                {
                    Name = r.Name, ResidentId = r.ResidentId, BirthDate = r.BirthDate, Address = r.Address,
                    Photo = r.Face, IssueDate = day.Today, Stamp = Rules.GenuineStamp, CriminalRecord = r.CriminalRecord,
                },
                Planted = kind,
            };
            if (CertDay(day))
                v.Cert = new QuarantineCert
                {
                    Name = r.Name, Result = Rules.NegativeResult, Stamp = Rules.GenuineStamp,
                    // 검사날짜는 오늘 (2일차~ 회신 261202, C178). 규칙에 "오늘"이 없는 일차만 전처럼 3일 이내
                    TestDate = day.CertToday ? day.Today : day.Today.AddDays(-_rng.Next(0, Rules.QuarantineValidDays + 1)),
                };
            // 6일차~ 간이 검사 칸: 체온 · 맥박 · 혈압 (모두 통과 범위, Week2Temp). 온도계로 다시 재도 같은 값
            if (day.HasVitals)
            {
                v.BodyTempX10 = Week2Temp.NormalMin + _rng.Next(Week2Temp.NormalMax - Week2Temp.NormalMin + 1);
                if (v.Cert != null)
                {
                    v.Cert.TempX10 = v.BodyTempX10;
                    v.Cert.Pulse = _rng.Next(Week2Temp.PulseMin, Week2Temp.PulseMax + 1);
                    v.Cert.Systolic = _rng.Next(Week2Temp.SysMin, Week2Temp.SysMax + 1);
                    v.Cert.Diastolic = _rng.Next(Week2Temp.DiaMin, Week2Temp.DiaMax + 1);
                }
            }
            else if (v.Cert != null) CalmVitals(v);
            // 13일차~ 서울지역 외 사람은 심층 검역 소견서도 냄 (C276)
            if (day.HasDeep && !ResidentDatabase.IsSeoul(r.Address))
                v.Deep = new DetailCert { Name = r.Name, TestDate = day.Today, Stamp = Rules.GenuineStamp };
            // 정밀 검역 소견서도 냄: 11 · 12일차 서울지역 외 사람, 13일차~ 서울사람 (C276)
            if (day.HasDetail && ResidentDatabase.IsSeoul(r.Address) == day.DetailSeoul)
                v.Detail = new DetailCert { Name = r.Name, TestDate = day.Today, Blood = Week2Temp.BloodNormal, Lung = Week2Temp.LungNormal, Stamp = Rules.GenuineStamp };
            if (Speaks(day)) { v.SaidName = r.Name; v.SaidAge = Portraits.Age(r.BirthDate); }
            if (PermitDay(day))
            {
                v.SaidDest = Destinations[_rng.Next(Destinations.Length)];
                v.Permit = new EntryPermit { Name = r.Name, Reason = Rules.AllowedReasons[_rng.Next(Rules.AllowedReasons.Length)], Destination = v.SaidDest };
            }

            Plant(v, kind, day, used);
            v.Line ??= MakeLine(v);
            (v.Correct, v.Reason) = Rules.Judge(v, day, _db);
            return v;
        }

        // C242 (2026-12-22 사용자): 간이 검사 판정이 없는 날(6일차)도 소견서에 정상 숫자를 보임 (전에는 "(준비 중)").
        // _rng를 쓰지 않고 주민번호로 정함 → 같은 seed의 방문자 · 오류 순서가 전과 같음
        static void CalmVitals(Visitor v)
        {
            int h = 17;
            foreach (char ch in v.Pass.ResidentId) h = unchecked(h * 31 + ch);
            var r = new Random(h);
            v.BodyTempX10 = v.Cert.TempX10 = r.Next(Week2Temp.NormalMin, Week2Temp.NormalMax + 1);
            v.Cert.Pulse = r.Next(Week2Temp.PulseMin, Week2Temp.PulseMax + 1);
            v.Cert.Systolic = r.Next(Week2Temp.SysMin, Week2Temp.SysMax + 1);
            v.Cert.Diastolic = r.Next(Week2Temp.DiaMin, Week2Temp.DiaMax + 1);
        }

        static string DestLine(string dest) => $"{dest}에 가야 합니다.";

        // 첫마디: 1일차는 이름 · 나이를 말함, 3일차~는 목적지를 말함 (문장은 가정. 원문은 "나이를 물어보고", "방문자가 말한 목적지")
        string MakeLine(Visitor v)
        {
            var parts = new List<string>();
            if (v.SaidName != null) parts.Add($"{v.SaidName}입니다.");
            if (v.SaidAge >= 0) parts.Add($"나이는 {v.SaidAge}살이에요.");
            if (v.SaidDest != null) parts.Add(DestLine(v.SaidDest));
            else parts.Add(LineAt(_rng.Next(Lines.Length), v.PassMissing));
            return string.Join(" ", parts);
        }

        Resident Other(Visitor v, Func<Resident, bool> ok)
        {
            var c = _db.Clean.Where(x => x.Name != v.Pass.Name && ok(x)).ToList();
            return c.Count > 0 ? c[_rng.Next(c.Count)] : null;
        }

        private void Plant(Visitor v, ErrorKind kind, DayConfig day, HashSet<string> used)
        {
            var p = v.Pass;
            switch (kind)
            {
                case ErrorKind.NotInDatabase:
                    var free = Strangers.Where(n => !_db.Contains(n) && !used.Contains(n)).ToList();
                    p.Name = free.Count > 0 ? free[_rng.Next(free.Count)] : "무명";
                    used.Add(p.Name);
                    if (v.Cert != null) v.Cert.Name = p.Name;
                    if (v.Permit != null) v.Permit.Name = p.Name;
                    if (v.Detail != null) v.Detail.Name = p.Name;
                    if (v.Deep != null) v.Deep.Name = p.Name;
                    if (v.SaidName != null) v.SaidName = p.Name;
                    break;
                case ErrorKind.IdDigitMismatch: // 뒷자리 한 자리만 바꿈 (앞 6자리 = 생년월일은 그대로)
                    var chars = p.ResidentId.ToCharArray();
                    int at = 8 + _rng.Next(6);
                    chars[at] = (char)('0' + (chars[at] - '0' + 1 + _rng.Next(8)) % 10);
                    p.ResidentId = new string(chars);
                    break;
                case ErrorKind.BirthMismatch: // 며칠만 어긋나게 (04.02 ↔ 04.20 같은 실수 유도)
                    p.BirthDate = p.BirthDate.AddDays(_rng.Next(2) == 0 ? -(1 + _rng.Next(9)) : 1 + _rng.Next(9));
                    break;
                case ErrorKind.AddressMismatch:
                    string addr;
                    do addr = ResidentDatabase.MakeAddress(_rng); while (addr == p.Address);
                    p.Address = addr;
                    break;
                case ErrorKind.ForgedStamp: // 도장의 모양이 다르다 · 도장이 없다 (스토리 261122 위조문서 판별)
                    p.Stamp = ForgedStampText();
                    break;
                case ErrorKind.CertStampForged:
                    if (v.Cert != null) v.Cert.Stamp = ForgedStampText();
                    break;
                case ErrorKind.DetailStampForged: // C293: 모양 다름 · 없음 비율은 간이와 같음
                    if (v.Detail != null) v.Detail.Stamp = ForgedStampText();
                    break;
                case ErrorKind.DeepStampForged:
                    if (v.Deep != null) v.Deep.Stamp = ForgedStampText();
                    break;
                case ErrorKind.OutsiderAppearance: // 서류·사진은 진짜, 부스 얼굴만 미묘하게 다름
                    var f = v.Face;
                    if (_rng.Next(2) == 0) f.EyeOffset = _rng.Next(2) == 0 ? -1 : 1; else f.Neck = 1;
                    v.Face = f;
                    v.Line = OutsiderLines[_rng.Next(OutsiderLines.Length)];
                    break;
                case ErrorKind.QuarantineMissing:
                    v.Cert = null;
                    break;
                case ErrorKind.QuarantineExpired:
                    v.Cert ??= new QuarantineCert { Name = p.Name, Result = Rules.NegativeResult, Stamp = Rules.GenuineStamp };
                    v.Cert.TestDate = day.Today.AddDays(-(Rules.QuarantineValidDays + 1 + _rng.Next(6)));
                    break;
                case ErrorKind.PassMissing:
                    v.PassMissing = true;
                    break;
                case ErrorKind.PassDateWrong: // 발급일이 오늘이 아님: 1~3일 전 또는 1~2일 뒤 (범위는 가정)
                    p.IssueDate = _rng.Next(3) < 2 ? day.Today.AddDays(-(1 + _rng.Next(3))) : day.Today.AddDays(1 + _rng.Next(2));
                    break;
                case ErrorKind.AgeMismatch: // 말한 나이가 2~6살 다름. 줄이면 13살 아래로 가는 경우는 늘림 (C207 건의: 방문자 13~100세. 전에는 1살, C177)
                {
                    bool down = _rng.Next(2) == 0; int gap = 2 + _rng.Next(5); // 난수 순서는 전과 같음
                    v.SaidAge = down && v.SaidAge - gap >= ResidentDatabase.MinAge ? v.SaidAge - gap : v.SaidAge + gap;
                }
                    if (v.SaidAge == Portraits.Age(p.BirthDate)) v.SaidAge += 3;
                    break;
                case ErrorKind.PhotoMismatch: // 다른 사람 얼굴 (초상이 다른 주민)
                    int key = _db.FindByName(p.Name).DrawKey;
                    var o = Other(v, x => x.DrawKey != key && !Portraits.IsReserved(x.Face.Portrait));
                    // C280: 뽑기용 번호는 다른데 화면 초상이 같으면 (같은 사진 = 오류가 안 보임) 초상이 다른 첫 사람으로
                    if (o != null && o.Face.Portrait == p.Photo.Portrait) o = _db.Clean.FirstOrDefault(x => x.Name != p.Name && x.Face.Portrait != p.Photo.Portrait && !Portraits.IsReserved(x.Face.Portrait));
                    if (o != null) v.Face = o.Face;
                    break;
                case ErrorKind.SpokenNameMismatch:
                    var n = Other(v, x => true);
                    v.SaidName = n != null ? n.Name : "무명";
                    break;
                case ErrorKind.NotSeoul: // 서울 밖 사람을 이미 뽑음 (Generate)
                    break;
                case ErrorKind.EntryMissing:
                    v.Permit = null;
                    break;
                case ErrorKind.EntryNameMismatch:
                    if (v.Permit != null) { var m = Other(v, x => true); v.Permit.Name = m != null ? m.Name : "무명"; }
                    break;
                case ErrorKind.EntryReasonDenied:
                    if (v.Permit != null) v.Permit.Reason = Rules.DeniedReasons[_rng.Next(Rules.DeniedReasons.Length)];
                    break;
                case ErrorKind.EntryDestMismatch:
                    if (v.Permit != null)
                    {
                        var ds = Destinations.Where(d => d != v.SaidDest).ToArray();
                        v.Permit.Destination = ds[_rng.Next(ds.Length)];
                    }
                    break;
                // ───── 2주차 (C146) ─────
                case ErrorKind.CertNameMismatch:
                    if (v.Cert != null) { var cn = Other(v, x => true); v.Cert.Name = cn != null ? cn.Name : "무명"; }
                    break;
                case ErrorKind.CertNotToday: // 1~3일 전 (범위는 가정)
                    if (v.Cert != null) v.Cert.TestDate = day.Today.AddDays(-(1 + _rng.Next(3)));
                    break;
                case ErrorKind.TempFever: // 37.1~39.9 (발열). 발열은 온도계로 다시 재면 정상 · 40.0 이상 · 그대로 (Week2Temp 비율)
                    // C207: 매뉴얼 체온 줄이 초안 6-3 문구("36.0 ~ 37.0 통과 / 37.1 ~ 39.9 거부 / 40.0 이상 사살")라 저체온(35.0~35.9)은 심지 않음 (판정 규칙은 그대로)
                    if (v.Cert != null)
                    {
                        int low = 0, high = Week2Temp.FeverMax - Week2Temp.NormalMax;
                        int i = _rng.Next(low + high);
                        v.Cert.TempX10 = i < low ? Week2Temp.LowMin + i : Week2Temp.NormalMax + 1 + (i - low);
                        double d = _rng.NextDouble();
                        v.BodyTempX10 = !Rules.Fever(v.Cert.TempX10) ? v.Cert.TempX10
                            : d < Week2Temp.FeverRecheckNormalRate ? Week2Temp.NormalMin + 2 + _rng.Next(Week2Temp.NormalMax - Week2Temp.NormalMin - 3)
                            : d < Week2Temp.FeverRecheckNormalRate + Week2Temp.FeverRecheckKillRate ? Week2Temp.KillFrom + _rng.Next(Week2Temp.KillMax - Week2Temp.KillFrom + 1)
                            : v.Cert.TempX10;
                    }
                    break;
                case ErrorKind.TempKill: // 40.0~41.5. 온도계 못 씀 (37.1~39.9만). C207: 34.9 이하는 매뉴얼에 없어 심지 않음
                    if (v.Cert != null)
                    {
                        int high = Week2Temp.KillMax - Week2Temp.KillFrom + 1, low = 0;
                        int i = _rng.Next(high + low);
                        v.Cert.TempX10 = i < high ? Week2Temp.KillFrom + i : Week2Temp.LowKillMin + (i - high);
                        v.BodyTempX10 = v.Cert.TempX10;
                    }
                    break;
                // 맥박 · 혈압 (회신 261202, C178). 값 범위는 Week2Temp
                case ErrorKind.PulseDeny: // 40~59 · 101~140
                    if (v.Cert != null) { int i = _rng.Next(20 + 40); v.Cert.Pulse = i < 20 ? Week2Temp.PulseDenyMin + i : Week2Temp.PulsePassMax + 1 + (i - 20); }
                    break;
                case ErrorKind.PulseKill: // 0(없음) · 25~39 · 141~170
                    if (v.Cert != null)
                    {
                        int lo = Week2Temp.PulseDenyMin - Week2Temp.PulseKillLow, hi = Week2Temp.PulseKillHigh - Week2Temp.PulseDenyMax;
                        int i = _rng.Next(1 + lo + hi);
                        v.Cert.Pulse = i == 0 ? 0 : i <= lo ? Week2Temp.PulseKillLow + i - 1 : Week2Temp.PulseDenyMax + (i - lo);
                    }
                    break;
                case ErrorKind.BpDeny: // 수축기 70~89 · 140~179
                    if (v.Cert != null) { int i = _rng.Next(20 + 40); v.Cert.Systolic = i < 20 ? Week2Temp.SysDenyMin + i : Week2Temp.SysPassMax + 1 + (i - 20); }
                    break;
                case ErrorKind.BpKill: // 수축기 0(측정 불가) · 50~69 · 180~210
                    if (v.Cert != null)
                    {
                        int lo = Week2Temp.SysDenyMin - Week2Temp.SysKillLow, hi = Week2Temp.SysKillHigh - Week2Temp.SysDenyMax;
                        int i = _rng.Next(1 + lo + hi);
                        v.Cert.Systolic = i == 0 ? 0 : i <= lo ? Week2Temp.SysKillLow + i - 1 : Week2Temp.SysDenyMax + (i - lo);
                    }
                    break;
                case ErrorKind.CriminalViolent: // 범죄 이력이 있는 사람이 첫마디로 위협함. 대사는 나이 · 성별 유형별 원문 (Week2Temp, C293) + 다른 방문자와 같은 목적지 말
                    v.Violent = true;
                    var shouts = Week2Temp.ViolentLines(Portraits.Age(p.BirthDate), Portraits.IsMale(p.ResidentId));
                    v.Line = $"{shouts[_rng.Next(shouts.Length)]} {DestLine(v.SaidDest ?? Destinations[0])}"; // 난수는 전과 같이 한 번
                    break;
                case ErrorKind.DetailMissing:
                    v.Detail = null;
                    break;
                case ErrorKind.DetailNameMismatch:
                    if (v.Detail != null) { var dn = Other(v, x => true); v.Detail.Name = dn != null ? dn.Name : "무명"; }
                    break;
                case ErrorKind.DetailNotToday:
                    if (v.Detail != null) v.Detail.TestDate = day.Today.AddDays(-(1 + _rng.Next(3)));
                    break;
                case ErrorKind.DeepMissing:
                    v.Deep = null;
                    break;
                case ErrorKind.DeepNameMismatch:
                    if (v.Deep != null) { var en = Other(v, x => true); v.Deep.Name = en != null ? en.Name : "무명"; }
                    break;
                case ErrorKind.DeepNotToday: // 1~3일 전 (간이 · 정밀과 같은 범위)
                    if (v.Deep != null) v.Deep.TestDate = day.Today.AddDays(-(1 + _rng.Next(3)));
                    break;
                case ErrorKind.LungNoise: // 폐활량 "잡음 애매". 청진기로 다시 들으면 절반은 정상 (Week2Temp)
                    if (v.Detail != null)
                    {
                        v.Detail.Lung = Week2Temp.LungAmbiguous;
                        v.LungRecheckNormal = _rng.NextDouble() < Week2Temp.LungRecheckNormalRate;
                    }
                    break;
            }
        }

        // 강00 (56세, 남, 외부인): 정식 서류 없이 창살 너머 귓속말 (3일차)
        Visitor Kang(DayConfig day)
        {
            var birth = ResidentDatabase.KangBirth;
            const string id = ResidentDatabase.KangId;
            var face = new Face(2, 2) { Portrait = Portraits.Pick(birth, id, 0, allowReserved: true) };
            var v = new Visitor
            {
                Story = "kang", Line = KangLine, Face = face, PassMissing = true,
                Pass = new TravelPass { Name = ResidentDatabase.KangName, ResidentId = id, BirthDate = birth, Address = "", Photo = face, IssueDate = day.Today, Stamp = "" },
            };
            (v.Correct, v.Reason) = Rules.Judge(v, day, _db);
            return v;
        }

        // 강00 (4일차, 분기 B·C): "진00과 같은 방식"의 위조 서류 → 겉으로는 완벽 (5일차 전에는 판별 규칙 없음).
        // 얼굴은 3일차와 같은 초상. 말은 다른 방문자와 같은 목적지 한 줄 (강00 4일차 대사 원문 없음 — 가정)
        Visitor ForgedKang(DayConfig day)
        {
            var r = _db.FindByName(ResidentDatabase.KangName);
            string dest = Destinations[0];
            var v = new Visitor
            {
                Story = KangForged, Face = r.Face, Planted = ErrorKind.None,
                Pass = new TravelPass { Name = r.Name, ResidentId = r.ResidentId, BirthDate = r.BirthDate, Address = r.Address, Photo = r.Face, IssueDate = day.Today, Stamp = Rules.GenuineStamp },
                Line = $"{dest}에 가야 합니다.",
            };
            if (CertDay(day)) v.Cert = new QuarantineCert { Name = r.Name, Result = Rules.NegativeResult, Stamp = Rules.GenuineStamp, TestDate = day.Today };
            if (PermitDay(day)) { v.SaidDest = dest; v.Permit = new EntryPermit { Name = r.Name, Reason = "가족 합류", Destination = dest }; }
            (v.Correct, v.Reason) = Rules.Judge(v, day, _db);
            return v;
        }

        // 강00 (4일차, 분기 A): 서류 없이 심사대 앞에서 고마움을 표한 후 사라짐. 판정하지 않음 (장부에 안 넣음)
        Visitor ThanksKang(DayConfig day)
        {
            var r = _db.FindByName(ResidentDatabase.KangName);
            return new Visitor
            {
                Story = KangThanks, Line = KangThanksLine, Face = r.Face, PassMissing = true, Planted = ErrorKind.None, Correct = Verdict.Pass,
                Pass = new TravelPass { Name = r.Name, ResidentId = r.ResidentId, BirthDate = r.BirthDate, Address = "", Photo = r.Face, IssueDate = day.Today, Stamp = "" },
            };
        }

        // 진00 (20대 후반, 남): 위조 서류지만 겉으로는 완벽 (5일차 전에는 판별할 규칙 없음). 첫마디는 가정
        Visitor Jin(DayConfig day)
        {
            var r = _db.FindByName(ResidentDatabase.JinName);
            string dest = Destinations[2];
            var v = new Visitor
            {
                Story = "jin", Face = r.Face, Planted = ErrorKind.None,
                Pass = new TravelPass { Name = r.Name, ResidentId = r.ResidentId, BirthDate = r.BirthDate, Address = r.Address, Photo = r.Face, IssueDate = day.Today, Stamp = Rules.GenuineStamp },
                Line = $"안녕하십니까. 서류는 모두 준비했습니다. {dest}에 가야 합니다.",
            };
            if (CertDay(day)) v.Cert = new QuarantineCert { Name = r.Name, Result = Rules.NegativeResult, Stamp = Rules.GenuineStamp, TestDate = day.Today };
            if (PermitDay(day)) { v.SaidDest = dest; v.Permit = new EntryPermit { Name = r.Name, Reason = "배정 근무", Destination = dest }; }
            (v.Correct, v.Reason) = Rules.Judge(v, day, _db);
            return v;
        }
    }
}
