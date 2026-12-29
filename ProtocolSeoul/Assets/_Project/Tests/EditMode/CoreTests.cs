using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace ProtocolSeoul.Tests
{
    // P0 확인: 화면 없이 방문자 생성·정답 계산·검사 모드 비교가 맞는지.
    // 실행: Unity Test Runner (EditMode) 또는 -runTests -testPlatform EditMode
    public class CoreTests
    {
        static ResidentDatabase Db() => ResidentDatabase.Generate(seed: 2050);
        static DayConfig Day(int n) => DayConfig.Defaults()[n - 1];

        [Test]
        public void Database_HasUniqueNamesAndValidIds()
        {
            var db = Db();
            Assert.AreEqual(62, db.All.Count); // 주민 60 + 대본 인물 진00 · 강00 (C061)
            foreach (var r in db.All)
            {
                StringAssert.StartsWith(r.BirthDate.ToString("yyMMdd"), r.ResidentId);
                Assert.AreEqual(14, r.ResidentId.Length);
            }
            Assert.Greater(db.Criminals.Count(), 0);
        }

        [Test]
        public void CleanVisitor_IsPass_OnEveryDay()
        {
            var db = Db();
            for (int d = 1; d <= 15; d++)
            {
                var gen = new VisitorGenerator(db, seed: d);
                for (int i = 0; i < 30; i++)
                {
                    var v = gen.Generate(Day(d), ErrorKind.None);
                    Assert.AreEqual(Verdict.Pass, v.Correct, $"{d}일차 문제 없는 방문자가 거부됨: {v.Reason}");
                }
            }
        }

        // 심은 오류는 반드시 그 오류 이유로 거부(얼굴 이상은 사살)되어야 한다 (생성기와 판정이 같은 기준인지)
        [Test]
        public void EveryPlantedError_IsDeniedForThatReason()
        {
            var db = Db();
            var gen = new VisitorGenerator(db, seed: 7);
            for (int d = 1; d <= 15; d++)
            {
                var day = Day(d);
                foreach (var kind in day.Rules)
                    for (int i = 0; i < 20; i++)
                    {
                        var v = gen.Generate(day, kind);
                        // 얼굴 이상 · DB 미등록(C189) · 체온 40 이상 · 폭력 → 사살(제거), 위조 도장 → 신고. 7일차~ 체온 · 10일차 폐잡음은 다시 재서 정상이면 통과 (C146)
                        // C178: 온도계는 체온 37.1~39.9일 때만. 다시 잰 체온 40.0 이상 → 사살 (이유 TempRecheckKill). 맥박 · 혈압 사살
                        bool thermo = kind == ErrorKind.TempFever && Rules.ThermometerUsable(v, day);
                        bool recheckOk = (thermo && Rules.TempNormal(v.BodyTempX10))
                            || (kind == ErrorKind.LungNoise && day.Stethoscope && v.LungRecheckNormal);
                        bool recheckKill = thermo && v.BodyTempX10 >= Week2Temp.KillFrom;
                        var want = recheckOk ? Verdict.Pass
                            : recheckKill || kind is ErrorKind.OutsiderAppearance or ErrorKind.NotInDatabase or ErrorKind.TempKill or ErrorKind.CriminalViolent or ErrorKind.PulseKill or ErrorKind.BpKill ? Verdict.Kill
                            : kind is ErrorKind.ForgedStamp or ErrorKind.CertStampForged or ErrorKind.DetailStampForged or ErrorKind.DeepStampForged ? Verdict.Report : Verdict.Deny;
                        Assert.AreEqual(want, v.Correct, $"{d}일차 {kind} 방문자 판정이 {v.Correct}");
                        Assert.AreEqual(recheckOk ? ErrorKind.None : recheckKill ? ErrorKind.TempRecheckKill : kind, v.Reason, $"{d}일차 {kind}를 심었는데 이유가 {v.Reason}");
                    }
            }
        }

        // 1일차 DB 없음: DB에 없는 이름이어도 DB 규칙으로 거부하지 않음. 3일차 대본 인물: 강00 통행증 없음 → 거부, 진00 서류 완벽 → 통과
        [Test]
        public void Day1_NoDb_Day3_StoryVisitors()
        {
            var db = Db();
            Assert.IsFalse(Day(1).Has(ErrorKind.NotInDatabase));
            var list = new VisitorGenerator(db, 11).GenerateDay(Day(3));
            var kang = list.Single(v => v.Story == "kang");
            var jin = list.Single(v => v.Story == "jin");
            Assert.AreEqual(Verdict.Deny, kang.Correct);
            Assert.AreEqual(ErrorKind.PassMissing, kang.Reason);
            Assert.AreEqual(Verdict.Pass, jin.Correct, $"진00 이유 {jin.Reason}");
            Assert.Less(list.IndexOf(kang), list.IndexOf(jin));
        }

        [Test]
        public void GeneratedDays_MatchConfig_AndHaveAtLeastOneError()
        {
            var db = Db();
            foreach (var day in DayConfig.Defaults())
                for (int seed = 0; seed < 20; seed++)
                {
                    var list = new VisitorGenerator(db, seed).GenerateDay(day);
                    Assert.AreEqual(day.VisitorCount + day.ScriptedVisitors.Count(s => s != VisitorGenerator.KangForged && s != Week2Story.Han9), list.Count); // 4일차 강00은 진00 통과 때만 (C061), 9일차 한00은 6일차 교환 때만 (C147)
                    Assert.IsTrue(list.Any(v => v.Correct != Verdict.Pass), $"{day.Day}일차 seed {seed}: 오류 방문자 없음");
                    Assert.IsTrue(list.All(v => v.Planted == ErrorKind.None || day.Has(v.Planted)), "꺼진 규칙의 오류가 심어짐");
                    Assert.AreEqual(list.Count, list.Select(v => v.Pass.Name).Distinct().Count(), "같은 사람이 하루에 두 번 옴");
                }
        }

        [Test]
        public void Day1to5_HasNoQuarantineCert_Day6_HasIt()
        {
            var db = Db();
            var gen = new VisitorGenerator(db, 1);
            Assert.IsNull(gen.Generate(Day(1), ErrorKind.None).Cert);
            Assert.IsNull(gen.Generate(Day(2), ErrorKind.None).Cert); // C207 초안 6-1: 2주차 1일(6일차)부터 (전에는 2일차부터)
            Assert.IsNull(gen.Generate(Day(5), ErrorKind.None).Cert);
            Assert.IsNotNull(gen.Generate(Day(6), ErrorKind.None).Cert);
            Assert.IsNull(gen.Generate(Day(6), ErrorKind.QuarantineMissing).Cert);
        }

        // C060: 임시통행증 생년월일 칸은 모든 일차. 범죄기록 칸은 4일차~ (C207 초안 6-1 범죄 이력 거부와 함께. 전에는 2일차~)
        [Test]
        public void PassFields_HaveBirthDate_EveryDay()
        {
            foreach (var day in DayConfig.Defaults())
            {
                CollectionAssert.Contains(day.PassFields, Field.BirthDate, $"{day.Day}일차 통행증에 생년월일 칸 없음");
                CollectionAssert.Contains(day.PassFields, Field.IssueDate, $"{day.Day}일차 통행증에 발급일 칸 없음");
                Assert.AreEqual(day.Day >= 4, day.PassFields.Contains(Field.CriminalRecord), $"{day.Day}일차 범죄기록 칸");
            }
        }

        // C060: 정상 방문자의 발급일 = 화면 왼쪽 위 날짜. 발급일을 바꾸는 오류는 PassDateWrong 하나뿐
        [Test]
        public void IssueDate_EqualsDayLabel_UnlessPassDateWrong()
        {
            var db = Db();
            var gen = new VisitorGenerator(db, 21);
            foreach (var day in DayConfig.Defaults())
            {
                StringAssert.EndsWith(" · " + Fmt.Date(day.Today), day.DayLabel);
                Assert.AreEqual($"{(day.Day - 1) / 5 + 1}주차 {(day.Day - 1) % 5 + 1}일 · {Fmt.Date(GameCalendar.DateOf(day.Day))}", day.DayLabel); // C191 "N주차 N일"
                foreach (var kind in day.Rules.Prepend(ErrorKind.None))
                    for (int i = 0; i < 10; i++)
                    {
                        var v = gen.Generate(day, kind);
                        string issue = Fmt.Date(v.Pass.IssueDate);
                        if (kind == ErrorKind.PassDateWrong) Assert.IsFalse(day.DayLabel.EndsWith(" · " + issue), $"{day.Day}일차 날짜 오류인데 발급일 {issue}");
                        else Assert.IsTrue(day.DayLabel.EndsWith(" · " + issue), $"{day.Day}일차 {kind} 발급일 {issue} ≠ {day.DayLabel}");
                        if (!v.PassMissing) Assert.AreEqual(issue, Inspector.Value(v, null, Source.TravelPass, Field.IssueDate));
                    }
                foreach (var v in new VisitorGenerator(db, 5).GenerateDay(day).Where(x => x.Story != null))
                    Assert.AreEqual(day.Today, v.Pass.IssueDate, $"{v.Story} 발급일");
            }
        }

        // C264 (2026-12-25 사용자): 5일 일하고 주말 이틀은 건너뜀. 기대 날짜는 계산하지 않고 직접 적음
        [Test]
        public void Dates_SkipWeekend()
        {
            var want = new[] { "2050.03.01", "2050.03.02", "2050.03.03", "2050.03.04", "2050.03.05", "2050.03.08", "2050.03.09", "2050.03.10", "2050.03.11", "2050.03.12", "2050.03.15", "2050.03.16", "2050.03.17", "2050.03.18", "2050.03.19" };
            CollectionAssert.AreEqual(want, DayConfig.Defaults().Select(d => Fmt.Date(d.Today)).ToList());
            Assert.AreEqual("2050.03.15", Fmt.Date(GameCalendar.DateOf(11)), "3주차 1일");
            Assert.AreEqual("2050.03.26", Fmt.Date(GameCalendar.DateOf(20)), "4주차 5일");
            Assert.AreEqual("2050.04.01", Fmt.Date(GameCalendar.DateOf(24)), "5주차 4일 (월 넘어감)");
        }

        // C264: 틀린 발급일 · 검사일은 오늘과 같은 날이 나오지 않고 며칠 전 · 후 범위 그대로, 판정도 그 오류. 월이 바뀌는 날(3/1 · 4/1 앞뒤)도 같음
        [Test]
        public void WrongDates_NeverToday_AcrossMonths()
        {
            var db = Db();
            var gen = new VisitorGenerator(db, 264);
            var rules = Day(10).Rules.ToArray();
            foreach (var day in DayConfig.Defaults().Concat(new[] { 22, 23, 24, 25 }.Select(n => DayConfig.Make(n, 8, 0.5f, "", "", rules))))
                foreach (var kind in new[] { ErrorKind.PassDateWrong, ErrorKind.CertNotToday }.Where(day.Has))
                    for (int i = 0; i < 100; i++)
                    {
                        var v = gen.Generate(day, kind);
                        int off = ((kind == ErrorKind.PassDateWrong ? v.Pass.IssueDate : v.Cert.TestDate) - day.Today).Days;
                        Assert.IsTrue(off is >= -3 and <= -1 || kind == ErrorKind.PassDateWrong && off is 1 or 2, $"{day.Day}일차 {kind} {off}일");
                        Assert.AreEqual((Verdict.Deny, kind), Rules.Judge(v, day, db), $"{day.Day}일차 {off}일");
                    }
        }

        // C191 (4차 회의 261201 안건 2): 일차 표기 "N주차 N일" (5일 단위). 안내 · 규칙 글 속 "N일차"도 화면에서는 바뀜
        [Test]
        public void DayName_WeekAndDay()
        {
            Assert.AreEqual("1주차 1일", Fmt.DayName(1));
            Assert.AreEqual("1주차 5일", Fmt.DayName(5));
            Assert.AreEqual("2주차 1일", Fmt.DayName(6));
            Assert.AreEqual("2주차 5일", Fmt.DayName(10));
            Assert.AreEqual("6주차 5일", Fmt.DayName(30));
            Assert.AreEqual("1주차 3일 입성사유 허용 · 2주차 4일과 같음", Fmt.Days("3일차 입성사유 허용 · 9일차와 같음"));
            foreach (var day in DayConfig.Defaults())
            {
                StringAssert.DoesNotMatch(@"\d+일차", day.BriefingText ?? "", $"{day.Day}일 안내 글");
                StringAssert.DoesNotMatch(@"\d+일차", day.RuleText ?? "", $"{day.Day}일 규칙 글");
            }
        }

        // C255 (12/24 사용자): 오늘의 규칙 한 줄은 풀어 쓴 글 ("+" · 괄호 · 화살표 없음). 에셋도 코드 기본값과 같음
        [Test]
        public void RuleLine_ReadsAsSentence()
        {
            foreach (var day in DayConfig.Defaults())
            {
                StringAssert.DoesNotMatch(@"[+()→]", day.RuleLine, $"{day.Day}일");
                StringAssert.StartsWith(day.Day is 1 or 12 or 14 or 15 ? "오늘의 규칙: " : "오늘 추가된 규칙: ", day.RuleLine);
                var asset = UnityEngine.Resources.Load<DayConfig>($"Days/Day{day.Day}");
                if (asset != null) Assert.AreEqual(day.RuleShort, asset.RuleShort, $"{day.Day}일 에셋");
            }
        }

        // C060: 지역 설정이 달라도(태국 불기 달력·독일 등) 날짜 글자가 같음
        [Test]
        public void DateText_IgnoresCulture()
        {
            var old = System.Globalization.CultureInfo.CurrentCulture;
            try
            {
                foreach (var c in new[] { "th-TH", "de-DE", "ko-KR", "ar-SA" })
                {
                    System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo(c);
                    Assert.AreEqual("1주차 2일 · 2050.03.02", Day(2).DayLabel, c);
                    Assert.AreEqual(new DateTime(2050, 3, 2), Day(2).Today, c);
                }
            }
            finally { System.Globalization.CultureInfo.CurrentCulture = old; }
        }

        // C060: 일차별 자료 (C058 항목 3 표, 검역 소견서는 3차 회의록 "2일차부터")
        // 1일차 통행증만 · DB 없음 / 2일차 통행증 · DB · 검역 소견서 / 3일차 + 입성 사유서. 위조 판별은 5일차라 1~3일차 없음
        [Test]
        public void DocsPerDay_MatchC058Table()
        {
            var db = Db();
            var want = new[] { (db: false, cert: false, permit: false), (db: true, cert: false, permit: false), (db: true, cert: false, permit: true), (db: true, cert: false, permit: true), (db: true, cert: false, permit: true), (db: true, cert: true, permit: true), (db: true, cert: true, permit: true), (db: true, cert: true, permit: true), (db: true, cert: true, permit: true), (db: true, cert: true, permit: true) }.Concat(Enumerable.Repeat((db: true, cert: true, permit: true), 5)).ToArray(); // 11~15일차 = 10일차와 같음 (C276)
            foreach (var day in DayConfig.Defaults())
            {
                var w = want[day.Day - 1];
                Assert.AreEqual(w.db, day.HasDatabase, $"{day.Day}일차 DB");
                Assert.AreEqual(w.cert, day.HasCert, $"{day.Day}일차 검역 소견서");
                Assert.AreEqual(w.permit, day.HasPermit, $"{day.Day}일차 입성 사유서");
                Assert.AreEqual(day.Day >= 5, day.HasForgery, $"{day.Day}일차 위조 판별"); // 5일차~ (스토리 261122)
                foreach (var v in new VisitorGenerator(db, 8).GenerateDay(day).Where(x => x.Story == null))
                {
                    if (!w.cert) Assert.IsNull(v.Cert, $"{day.Day}일차에 검역 소견서가 나옴");
                    if (!w.permit) Assert.IsNull(v.Permit, $"{day.Day}일차에 입성 사유서가 나옴");
                }
                var clean = new VisitorGenerator(db, 9).Generate(day, ErrorKind.None);
                Assert.AreEqual(w.cert, clean.Cert != null, $"{day.Day}일차 문제 없는 방문자 검역 소견서");
                Assert.AreEqual(w.permit, clean.Permit != null, $"{day.Day}일차 문제 없는 방문자 입성 사유서");
            }
        }

        // C060: 게임이 읽는 에셋(Resources/Days)이 기본값과 같은 규칙·날짜 (테스트가 에셋과 다른 규칙을 보지 않게)
        [Test]
        public void DayAssets_MatchDefaults()
        {
            var assets = UnityEngine.Resources.LoadAll<DayConfig>("Days").OrderBy(d => d.Day).ToList();
            var defs = DayConfig.Defaults();
            Assert.AreEqual(defs.Count, assets.Count);
            for (int i = 0; i < defs.Count; i++)
            {
                Assert.AreEqual(defs[i].Day, assets[i].Day);
                Assert.AreEqual(defs[i].Today, assets[i].Today, $"{defs[i].Day}일차 날짜");
                CollectionAssert.AreEqual(defs[i].Rules, assets[i].Rules, $"{defs[i].Day}일차 규칙");
                CollectionAssert.AreEqual(defs[i].PassFields, assets[i].PassFields);
                Assert.AreEqual(defs[i].Thermometer, assets[i].Thermometer, $"{defs[i].Day}일차 온도계");
                Assert.AreEqual(defs[i].DetailSeoul, assets[i].DetailSeoul, $"{defs[i].Day}일차 정밀 소견서 대상");
                Assert.AreEqual(defs[i].Stethoscope, assets[i].Stethoscope, $"{defs[i].Day}일차 청진기");
                Assert.AreEqual(defs[i].VisitorCount, assets[i].VisitorCount, $"{defs[i].Day}일차 방문자 수");
                CollectionAssert.AreEqual(defs[i].ScriptedVisitors, assets[i].ScriptedVisitors, $"{defs[i].Day}일차 스토리 인물");
            }
        }

        // C147: 2주차 스토리 — 분기별 식량 · 엔딩 조건, 9일차 한00 등장 조건, 일반 방문자는 C146과 같음, 저장 파일에 이어짐
        [Test]
        public void Week2Story_BranchesFoodConditions_AndSave()
        {
            var s = new Week2State();
            Assert.AreEqual(Week2Temp.FoodStart, s.Food);
            Week2Story.Apply(Week2Story.Han6, 0, s);
            Assert.AreEqual(Week2Temp.FoodStart - 2, s.Food);
            Assert.IsTrue(s.AllyCond1);
            Week2Story.Apply(Week2Story.Kim7, 2, s);
            Assert.AreEqual(3, s.KimAnswer);
            Week2Story.Apply(Week2Story.Park8, 1, s);
            Assert.IsTrue(s.AllyCond2);
            Assert.IsFalse(s.BunkerCond1);
            Assert.AreEqual(0, Week2Story.Get(Week2Story.Han9, s).Choices.Length, "숨겨주지 않았으면 선택 없이 보상");
            Week2Story.Apply(Week2Story.Han9, -1, s);
            Assert.AreEqual(Week2Temp.FoodStart - 2 + 4, s.Food);
            Assert.AreEqual("동맹 1 · 동맹 2", s.ConditionText);

            var h = new Week2State();
            Week2Story.Apply(Week2Story.Han6, 0, h);
            Week2Story.Apply(Week2Story.Park8, 0, h);
            Assert.IsTrue(h.BunkerCond1);
            Assert.AreEqual(2, Week2Story.Get(Week2Story.Han9, h).Choices.Length);
            Week2Story.Apply(Week2Story.Han9, 1, h);
            Assert.IsTrue(h.HanDead);
            Assert.AreEqual(Week2Temp.FoodStart - 2, h.Food);

            var db = Db();
            var refused = new Week2State { HanTrade = 0 };
            Assert.IsFalse(new VisitorGenerator(db, 3) { Story = refused }.GenerateDay(Day(9)).Any(v => v.Story == Week2Story.Han9), "교환하지 않으면 9일차 한00 안 옴");
            var traded = new Week2State { HanTrade = 1 };
            var day9 = new VisitorGenerator(db, 3) { Story = traded }.GenerateDay(Day(9));
            Assert.AreEqual(1, day9.Count(v => v.Story == Week2Story.Han9));
            CollectionAssert.AreEqual(new VisitorGenerator(db, 3).GenerateDay(Day(9)).Select(v => v.Line).ToList(), day9.Where(v => v.Story == null).Select(v => v.Line).ToList(), "일반 방문자는 그대로");
            var day8 = new VisitorGenerator(db, 4).GenerateDay(Day(8));
            Assert.AreEqual(Week2Story.Park8, day8.Last().Story, "박00은 문을 닫기 전 (맨 끝)");

            var r = SaveData.FromJson(new SaveData { Week2 = h }.ToJson());
            Assert.AreEqual(h.ToString(), r.Week2.ToString());
            var old = SaveData.FromJson("{\"Version\":1,\"DayIndex\":2}");
            Assert.AreEqual(Week2Temp.FoodStart, old.Week2.Food, "예전 저장 파일은 기본값");
        }

        [Test]
        public void Inspector_ComparesOnlySameField()
        {
            var db = Db();
            var gen = new VisitorGenerator(db, 3);
            var v = gen.Generate(Day(1), ErrorKind.BirthMismatch);
            var rec = db.FindByName(v.Pass.Name);
            Assert.AreEqual(CompareResult.Mismatch, Inspector.Compare(v, rec, Source.TravelPass, Field.BirthDate, Source.Database, Field.BirthDate));
            Assert.AreEqual(CompareResult.Match, Inspector.Compare(v, rec, Source.TravelPass, Field.Address, Source.Database, Field.Address));
            Assert.AreEqual(CompareResult.Unrelated, Inspector.Compare(v, rec, Source.TravelPass, Field.BirthDate, Source.Database, Field.Address));
            Assert.AreEqual(CompareResult.Unrelated, Inspector.Compare(v, rec, Source.TravelPass, Field.Name, Source.TravelPass, Field.Name));
        }

        [Test]
        public void Inspector_FindsOutsiderFace()
        {
            var db = Db();
            var v = new VisitorGenerator(db, 4).Generate(Day(2), ErrorKind.OutsiderAppearance);
            var rec = db.FindByName(v.Pass.Name);
            Assert.AreEqual(CompareResult.Mismatch, Inspector.Compare(v, rec, Source.Booth, Field.Photo, Source.Database, Field.Photo));
            Assert.AreEqual(CompareResult.Match, Inspector.Compare(v, rec, Source.TravelPass, Field.Photo, Source.Database, Field.Photo));
        }

        // C061: 검사 모드에서 대화 로그 말풍선 ↔ 서류 칸. 말과 서류가 다르면 불일치, 그 방문자는 그 이유로 거부
        [Test]
        public void Inspector_ComparesLogWithDocs()
        {
            var db = Db();
            var gen = new VisitorGenerator(db, 61);
            var checks = new[]
            {
                (day: 1, kind: ErrorKind.SpokenNameMismatch, src: Source.TravelPass, f: Field.Name),
                (day: 1, kind: ErrorKind.AgeMismatch, src: Source.TravelPass, f: Field.BirthDate),
                (day: 3, kind: ErrorKind.EntryDestMismatch, src: Source.EntryPermit, f: Field.Destination),
            };
            foreach (var c in checks)
                for (int i = 0; i < 20; i++)
                {
                    var ok = gen.Generate(Day(c.day), ErrorKind.None);
                    Assert.AreEqual(CompareResult.Match, Inspector.Compare(ok, db.FindByName(ok.Pass.Name), Source.Log, c.f, c.src, c.f), $"{c.day}일차 {c.f} 정상");
                    Assert.AreEqual(CompareResult.Match, Inspector.Compare(ok, db.FindByName(ok.Pass.Name), c.src, c.f, Source.Log, Field.Name), $"{c.day}일차 {c.f} 순서 반대 (말풍선 칸 종류는 무시)");
                    var bad = gen.Generate(Day(c.day), c.kind);
                    Assert.AreEqual(CompareResult.Mismatch, Inspector.Compare(bad, db.FindByName(bad.Pass.Name), Source.Log, Field.Name, c.src, c.f), $"{c.kind}");
                    Assert.AreEqual(c.kind, bad.Reason);
                    Assert.AreEqual(Verdict.Deny, bad.Correct);
                }
            // 3일차: 말한 목적지가 없는 칸(사유 · 주소)·같은 말풍선끼리는 관련 없음. 1일차 말풍선 ↔ 사유서 없음 → 관련 없음
            var v3 = gen.Generate(Day(3), ErrorKind.None);
            var r3 = db.FindByName(v3.Pass.Name);
            Assert.AreEqual(CompareResult.Unrelated, Inspector.Compare(v3, r3, Source.Log, Field.Name, Source.EntryPermit, Field.Reason));
            Assert.AreEqual(CompareResult.Unrelated, Inspector.Compare(v3, r3, Source.Log, Field.Name, Source.TravelPass, Field.Address));
            Assert.AreEqual(CompareResult.Unrelated, Inspector.Compare(v3, r3, Source.Log, Field.Name, Source.Log, Field.Name));
            var v1 = gen.Generate(Day(1), ErrorKind.None);
            Assert.AreEqual(CompareResult.Unrelated, Inspector.Compare(v1, null, Source.Log, Field.Name, Source.EntryPermit, Field.Destination));
            // 통행증을 안 낸 방문자: 통행증 칸 없음 → 관련 없음
            var miss = gen.Generate(Day(1), ErrorKind.PassMissing);
            Assert.AreEqual(CompareResult.Unrelated, Inspector.Compare(miss, null, Source.Log, Field.Name, Source.TravelPass, Field.Name));
        }

        // C061: 4일차 = 3일차 + 범죄 이력 거부 (C207). 강00은 3일차 진00을 통과시켰을 때만 위조 서류로 옴 (분기 B·C), 진00 거부면 안 옴 (분기 A)
        [Test]
        public void Day4_KangComesOnlyIfJinPassed()
        {
            var db = Db();
            CollectionAssert.IsSubsetOf(Day(3).Rules, Day(4).Rules);
            CollectionAssert.AreEqual(new[] { ErrorKind.CriminalRecord }, Day(4).Rules.Except(Day(3).Rules).ToList(), "4일차에 새로 켜지는 규칙 = 범죄 이력 (C207)");
            Assert.AreEqual(GameCalendar.DateOf(4), Day(4).Today);
            var day3Kang = new VisitorGenerator(db, 2).GenerateDay(Day(3)).Single(v => v.Story == "kang");
            for (int seed = 0; seed < 20; seed++)
            {
                Assert.IsFalse(new VisitorGenerator(db, seed).GenerateDay(Day(4)).Any(v => v.Story == VisitorGenerator.KangForged), "진00 거부인데 강00이 옴");
                var list = new VisitorGenerator(db, seed) { JinPassed = true }.GenerateDay(Day(4));
                var kang = list.Single(v => v.Story == VisitorGenerator.KangForged);
                Assert.AreEqual(Day(4).VisitorCount + 1, list.Count);
                Assert.AreEqual(ResidentDatabase.KangName, kang.Pass.Name);
                Assert.AreEqual(day3Kang.Face, kang.Face, "3일차와 같은 얼굴");
                Assert.AreEqual(Verdict.Pass, kang.Correct, $"위조 서류가 겉으로 완벽해야 함: {kang.Reason}");
                Assert.AreEqual(list.Count, list.Select(v => v.Pass.Name).Distinct().Count());
            }
            // 일반 방문자로 강00 · 진00이 뽑히지 않음
            var gen = new VisitorGenerator(db, 3);
            for (int i = 0; i < 200; i++)
            {
                var v = gen.Generate(Day(4), (ErrorKind)(i % 2 == 0 ? 0 : 7));
                Assert.AreNotEqual(ResidentDatabase.KangName, v.Pass.Name);
                Assert.AreNotEqual(ResidentDatabase.JinName, v.Pass.Name);
            }
        }

        // C061: 자폭 배드 엔딩 = 3일차 진00 통과 + 4일차 강00 통과 (분기 B). 강00 처분은 실수로 세지 않음
        [Test]
        public void BombEnding_OnlyWhenJinThenKangPassed()
        {
            Assert.IsTrue(DayLedger.BombEnding(true, Verdict.Pass));
            Assert.IsFalse(DayLedger.BombEnding(true, Verdict.Deny));
            Assert.IsFalse(DayLedger.BombEnding(true, Verdict.Kill));
            Assert.IsFalse(DayLedger.BombEnding(false, Verdict.Pass));
            var db = Db();
            var kang = new VisitorGenerator(db, 1) { JinPassed = true }.GenerateDay(Day(4)).Single(v => v.Story == VisitorGenerator.KangForged);
            var ledger = new DayLedger();
            ledger.Record(kang, Verdict.Deny);
            Assert.AreEqual(0, ledger.Mistakes);
            Assert.AreEqual(0, ledger.CorrectCount);
        }

        // 나이 (C082, 4차 회의 D5): 나이 = 2050 − 출생 연도 (생일 무관). 방문자가 말한 나이 = 통행증 나이 = DB 나이 → 정상이면 통과
        [Test]
        public void Age_Is2050MinusBirthYear_SameForPassDbAndJudge()
        {
            Assert.AreEqual(56, Portraits.Age(new DateTime(1994, 1, 1)));
            Assert.AreEqual(56, Portraits.Age(new DateTime(1994, 12, 31)));
            Assert.AreEqual(25, Portraits.Age(new DateTime(2025, 3, 2)));
            Assert.AreEqual(56, Portraits.Age(ResidentDatabase.KangBirth), "강00 56세");
            var db = Db();
            for (int seed = 1; seed <= 20; seed++)
            {
                var v = new VisitorGenerator(db, seed).Generate(Day(1), ErrorKind.None);
                var r = db.FindByName(v.Pass.Name);
                Assert.AreEqual(2050 - v.Pass.BirthDate.Year, v.SaidAge, $"seed {seed} 말한 나이");
                Assert.AreEqual(Portraits.Age(r.BirthDate), Portraits.Age(v.Pass.BirthDate), $"seed {seed} DB 나이");
                Assert.AreEqual(Verdict.Pass, Rules.Judge(v, Day(1), db).verdict, $"seed {seed} 판정");
            }
        }

        // 초상 (C038): 모든 주민이 초상을 받고, 초상 캡션의 성별이 주민번호 성별과 같음. 서류 사진 = DB 사진.
        [Test]
        public void EveryResident_HasPortrait_MatchingSexAndAge()
        {
            var db = Db();
            foreach (var r in db.All)
            {
                Assert.That(r.Face.Portrait, Is.InRange(1, 30), r.Name);
                var e = Portraits.Get(r.Face.Portrait);
                bool male = Portraits.IsMale(r.ResidentId);
                Assert.IsTrue(e.Male == null || e.Male == male, $"{r.Name} 성별 다름: {e.Caption}");
                // 스토리 인물(강00·진00)은 예약 초상도 후보 (C151 예약 목록)
                bool story = r.Name == ResidentDatabase.KangName || r.Name == ResidentDatabase.JinName;
                // C284: 20~22세 남성 3명은 나이가 가장 가까운 p26 대신 p14 (C282 QA: p26은 30~40대로 보임)
                if (r.Name is "김건우" or "이선우" or "정현우") { Assert.AreEqual(14, e.Id, r.Name); continue; }
                CollectionAssert.Contains(Portraits.Candidates(Portraits.Age(r.BirthDate), male, story).Select(c => c.Id).ToList(), e.Id, r.Name);
            }
            var v = new VisitorGenerator(db, 9).Generate(Day(1), ErrorKind.None);
            Assert.AreEqual(v.Face, v.Pass.Photo);
            Assert.AreEqual(db.FindByName(v.Pass.Name).Face, v.Pass.Photo);
        }

        // C115 (C113 F2): 일반 입성자를 seed 1~20 × 모든 일차로 생성. 스토리 방문자(Story != null)는 뺌
        static List<Visitor> GeneralVisitors(ResidentDatabase db)
        {
            var list = new List<Visitor>();
            foreach (var day in DayConfig.Defaults())
                for (int seed = 1; seed <= 20; seed++)
                    list.AddRange(new VisitorGenerator(db, seed).GenerateDay(day).Where(v => v.Story == null));
            return list;
        }

        // 예약 목록을 잠시 바꿔 실행하고 원래 목록으로 되돌림
        static void WithReserved(IEnumerable<int> ids, Action body)
        {
            var saved = Portraits.Reserved.ToList();
            try { Portraits.Reserved.Clear(); Portraits.Reserved.UnionWith(ids); body(); }
            finally { Portraits.Reserved.Clear(); Portraits.Reserved.UnionWith(saved); }
        }

        // C115: 예약 목록에 초상 1개를 넣으면 일반 입성자(100명 이상)에서 그 초상 0회. 주민 DB·사진 다름 오류 얼굴도 안 씀
        [Test]
        public void ReservedPortrait_NeverUsedByGeneralVisitors()
        {
            int top = 0;
            WithReserved(new int[0], () =>
            {
                var before = GeneralVisitors(Db());
                // 빈 목록일 때 가장 많이 나온 초상을 예약해 봄 (나오던 초상이 사라지는지 확인)
                top = before.GroupBy(v => v.Face.Portrait).OrderByDescending(g => g.Count()).First().Key;
                Assert.That(before.Count(v => v.Face.Portrait == top), Is.GreaterThan(0));
            });
            WithReserved(new[] { top }, () =>
            {
                var db = Db();
                var after = GeneralVisitors(db);
                Assert.That(after.Count, Is.GreaterThanOrEqualTo(100), "생성 수");
                Assert.AreEqual(0, after.Count(v => v.Face.Portrait == top), $"p{top:00} 일반 입성자 얼굴");
                Assert.AreEqual(0, after.Count(v => v.Pass.Photo.Portrait == top), $"p{top:00} 통행증 사진");
                foreach (var r in db.All.Where(r => r.Name != ResidentDatabase.KangName && r.Name != ResidentDatabase.JinName))
                    Assert.AreNotEqual(top, r.Face.Portrait, $"{r.Name} DB 초상");
            });
        }

        // C115: 스토리 방문자(강00·진00)는 예약 초상을 그대로 씀
        [Test]
        public void ReservedPortrait_StoryVisitorsKeepIt()
        {
            var db0 = Db();
            int kangP = db0.FindByName(ResidentDatabase.KangName).Face.Portrait;
            int jinP = db0.FindByName(ResidentDatabase.JinName).Face.Portrait;
            WithReserved(new[] { kangP, jinP }, () =>
            {
                var db = Db();
                Assert.AreEqual(kangP, db.FindByName(ResidentDatabase.KangName).Face.Portrait, "강00 DB");
                Assert.AreEqual(jinP, db.FindByName(ResidentDatabase.JinName).Face.Portrait, "진00 DB");
                var day3 = new VisitorGenerator(db, 1).GenerateDay(Day(3));
                Assert.AreEqual(kangP, day3.Single(v => v.Story == "kang").Face.Portrait, "강00 3일차");
                Assert.AreEqual(jinP, day3.Single(v => v.Story == "jin").Face.Portrait, "진00 3일차");
                Assert.AreEqual(0, GeneralVisitors(db).Count(v => v.Face.Portrait == kangP || v.Face.Portrait == jinP), "일반 입성자");
            });
        }

        // C115: 빈 목록이면 후보가 예약 기능 전과 같음 (allowReserved 여부와 무관).
        //   C207: 일반 방문자 후보에서 아이 초상 4장을 뺌 → 아이 초상이 가장 가까울 수 있는 15세 이하는 비교하지 않고, 대신 아이 초상 0을 확인
        [Test]
        public void ReservedPortrait_EmptyList_SameCandidates()
        {
            WithReserved(new int[0], () =>
            {
                for (int age = 0; age <= 100; age++)
                    foreach (bool male in new[] { true, false })
                    {
                        Assert.IsFalse(Portraits.Candidates(age, male).Any(e => Portraits.IsKid(e.Id)), $"{age} {male} 일반 후보에 아이 초상");
                        if (age < 16) continue;
                        CollectionAssert.AreEqual(
                            Portraits.Candidates(age, male, true).Select(e => e.Id).ToList(),
                            Portraits.Candidates(age, male).Select(e => e.Id).ToList(), $"{age} {male}");
                    }
            });
        }

        // C280: 한00(26세 남) · 박00(30세 여) 초상이 기획서 나이 · 성별과 맞고, 스토리 인물끼리 · 일반 방문자와 안 겹침
        [Test]
        public void C280_StoryPortraits_MatchPlan_AndStayUnique()
        {
            var han = Portraits.Get(Week2Temp.HanPortrait); var park = Portraits.Get(Week2Temp.ParkPortrait);
            Assert.IsTrue(han.Male == true && han.MinAge <= 26 && han.MaxAge >= 26, han.Caption);
            Assert.IsTrue(park.Male == false && park.MinAge <= 30 && park.MaxAge >= 30, park.Caption);
            Assert.AreEqual(6, Portraits.Reserved.Count, "스토리 인물 6명 초상이 서로 다름");
            var all = GeneralVisitors(Db());
            Assert.AreEqual(0, all.Count(v => Portraits.IsReserved(v.Face.Portrait) || Portraits.IsReserved(v.Pass.Photo.Portrait)), "일반 방문자");
            Assert.AreEqual(0, all.Count(v => v.Reason == ErrorKind.PhotoMismatch && v.Face.Portrait == v.Pass.Photo.Portrait), "사진 다름인데 같은 초상");
        }

        // C280 재작업 (C281 F1): 같은 날 같은 사람이 두 번 오지 않음. 같은 얼굴(사진 불일치 제외)이 겹치는 날은 C280 전보다 늘지 않음.
        //   seed 0~3999만 (0~65535 전체는 따로 1번 확인: 같은 사람 0일, 같은 얼굴 223일 · C280 전 423일). 뽑기 번호는 게임과 같음 (seed * 31 + 일차)
        [Test]
        public void C280_SameDay_NoSamePerson_SameFaceNotMoreThanBefore()
        {
            const int FaceDaysBefore = 26; // C280 전 같은 범위에서 잰 값
            var db = Db(); int faceDays = 0; var twice = new List<string>();
            foreach (var day in DayConfig.Defaults())
                for (int seed = 0; seed < 4000; seed++)
                {
                    var list = new VisitorGenerator(db, seed * 31 + day.Day).GenerateDay(day).Where(v => v.Story == null).ToList();
                    if (list.Select(v => v.Pass.Name).Distinct().Count() < list.Count) twice.Add($"seed {seed} {day.Day}일차");
                    var faces = list.Where(v => v.Planted != ErrorKind.PhotoMismatch).Select(v => v.Face.Portrait).ToList();
                    if (faces.Distinct().Count() < faces.Count) faceDays++;
                }
            Assert.IsEmpty(twice, "같은 사람 2번: " + string.Join(", ", twice.Take(5)));
            Assert.LessOrEqual(faceDays, FaceDaysBefore, "같은 얼굴이 겹친 날");
        }

        // C284 (C282 QA): 나이 · 성별이 안 맞던 주민 7명의 화면 초상. 부스 얼굴 = 통행증 사진 = DB 사진, p10(노인 남성)은 남성만, 사진 불일치는 늘 다른 그림
        [Test]
        public void C284_SevenResidents_NewPortraits()
        {
            var db = Db();
            var want = new Dictionary<string, int> { { "박다은", 11 }, { "조다은", 11 }, { "한수아", 3 }, { "정가은", 3 }, { "김건우", 14 }, { "이선우", 14 }, { "정현우", 14 } };
            foreach (var w in want) Assert.AreEqual(w.Value, db.FindByName(w.Key).Face.Portrait, w.Key);
            Assert.AreEqual(4, db.FindByName("오서윤").Face.Portrait, "오서윤 (p14가 겹치지 않게 p04)");
            Assert.IsTrue(db.All.Where(r => r.Face.Portrait == 10).All(r => Portraits.IsMale(r.ResidentId)), "p10은 남성만");
            var seen = new HashSet<string>();
            foreach (var v in GeneralVisitors(db))
            {
                if (v.Planted == ErrorKind.PhotoMismatch) { Assert.AreNotEqual(v.Face.Portrait, v.Pass.Photo.Portrait, v.Pass.Name); continue; }
                Assert.AreEqual(v.Face.Portrait, v.Pass.Photo.Portrait, v.Pass.Name);
                if (!want.TryGetValue(v.Pass.Name, out int p)) continue;
                Assert.AreEqual(p, v.Face.Portrait, v.Pass.Name); seen.Add(v.Pass.Name);
            }
            Assert.AreEqual(7, seen.Count, "7명 모두 방문자로 나옴");
        }

        // C207 (윤신재 확정 초안 6-2 · 건의): 입성 사유 허용 5 · 불허 6 (사유서는 방문자 말투 문구), 일반 방문자 13~100세 · 아이 초상 4장 안 씀
        [Test]
        public void C207_Reasons_Ages_KidPortraits()
        {
            CollectionAssert.AreEqual(new[] { "가족 합류", "의료 치료", "배정 근무", "거주지 귀환", "배급품 수령" }, Rules.AllowedReasons);
            Assert.AreEqual(6, Rules.DeniedKinds.Length);
            Assert.AreEqual(6, Rules.DeniedReasons.Length);
            foreach (var r in Rules.DeniedReasons) Assert.IsFalse(Rules.ReasonAllowed(r), r);
            var db = Db();
            var gen = new VisitorGenerator(db, 207);
            var denied = Enumerable.Range(0, 200).Select(_ => gen.Generate(Day(3), ErrorKind.EntryReasonDenied)).ToList();
            Assert.IsTrue(denied.All(v => Rules.DeniedKind(v.Permit.Reason) != null && v.Correct == Verdict.Deny && v.Reason == ErrorKind.EntryReasonDenied));
            Assert.AreEqual(6, denied.Select(v => v.Permit.Reason).Distinct().Count(), "불허 문구 6개 모두 나옴");
            var ok = Enumerable.Range(0, 200).Select(_ => gen.Generate(Day(3), ErrorKind.None)).ToList();
            Assert.AreEqual(5, ok.Select(v => v.Permit.Reason).Distinct().Count(), "허용 사유 5개 모두 나옴");
            foreach (var r in db.All.Where(x => x.Name != ResidentDatabase.KangName && x.Name != ResidentDatabase.JinName))
            {
                Assert.GreaterOrEqual(Portraits.Age(r.BirthDate), 13, r.Name);
                Assert.IsFalse(Portraits.IsKid(r.Face.Portrait), $"{r.Name} p{r.Face.Portrait}");
            }
            var all = GeneralVisitors(db);
            Assert.GreaterOrEqual(all.Count, 1000);
            Assert.IsTrue(all.All(v => Portraits.Age(v.Pass.BirthDate) >= 13 && !Portraits.IsKid(v.Face.Portrait) && !Portraits.IsKid(v.Pass.Photo.Portrait)));
            Assert.IsTrue(new[] { 20, 22, 23, 29 }.All(Portraits.IsKid) && !Portraits.IsKid(Week2Temp.KimPortrait), "아이 초상 4장 · 김00 초상은 아님");
        }

        // C049: 5일차 = 4일차 확인 항목(DB 대조 포함) + 위조문서 판별. 선별소 도장 · 검역 소견서 도장이 모양이 다르거나 없으면 신고. 1~4일차엔 도장 판정 없음
        [Test]
        public void Day5_ForgedStamps_AreReported()
        {
            var db = Db();
            CollectionAssert.IsSubsetOf(Day(4).Rules, Day(5).Rules);
            Assert.AreEqual(GameCalendar.DateOf(5), Day(5).Today);
            var gen = new VisitorGenerator(db, 49);
            foreach (var stamp in new[] { "", Rules.ForgedStamps[0], Rules.ForgedStamps[3] })
            {
                var v = gen.Generate(Day(5), ErrorKind.None);
                v.Pass.Stamp = stamp;
                Assert.AreEqual((Verdict.Report, ErrorKind.ForgedStamp), Rules.Judge(v, Day(5), db), $"통행증 도장 \"{stamp}\"");
                v.Pass.IssueDate = Day(4).Today; // 4일차 날짜로 바꿔 날짜 판정을 피함
                Assert.IsNull(v.Cert, "5일차 검역 소견서 없음 (C207)");
                Assert.AreEqual(Verdict.Pass, Rules.Judge(v, Day(4), db).verdict, "4일차엔 도장 판정 없음");
                var c = gen.Generate(Day(6), ErrorKind.None); // C207: 검역 소견서 도장 위조는 소견서가 나오는 6일차~
                c.Cert.Stamp = stamp;
                Assert.AreEqual((Verdict.Report, ErrorKind.CertStampForged), Rules.Judge(c, Day(6), db), $"소견서 도장 \"{stamp}\"");
            }
            // 5일차 DB 대조 (주민번호 · 이름 · 주소)
            foreach (var k in new[] { ErrorKind.NotInDatabase, ErrorKind.IdDigitMismatch, ErrorKind.AddressMismatch })
            {
                var v = gen.Generate(Day(5), k);
                // C189: DB 미등록자 = 외부인 → 사살 (4차 회의 261201 안건 3)
                Assert.AreEqual((k == ErrorKind.NotInDatabase ? Verdict.Kill : Verdict.Deny, k), (v.Correct, v.Reason));
            }
            // 여러 번 심으면 모양 다른 도장 · 도장 없음 둘 다 나옴
            var stamps = Enumerable.Range(0, 60).Select(_ => gen.Generate(Day(5), ErrorKind.ForgedStamp).Pass.Stamp).ToList();
            Assert.IsTrue(stamps.Contains(""));
            Assert.IsTrue(stamps.Any(s => s != "" && s != Rules.GenuineStamp));
        }

        // C049: 4일차 분기 A = 진00 거부 → 강00의 사례 (서류 없음, 장부에 안 넣음). 분기 C = 진00 통과 + 강00 반려 → 강00의 자살
        [Test]
        public void Day4_BranchA_KangThanks_BranchC_Suicide()
        {
            var db = Db();
            for (int seed = 0; seed < 10; seed++)
            {
                var a = new VisitorGenerator(db, seed) { JinDenied = true }.GenerateDay(Day(4));
                var thanks = a.Single(v => v.Story == VisitorGenerator.KangThanks);
                Assert.IsFalse(a.Any(v => v.Story == VisitorGenerator.KangForged));
                Assert.IsTrue(thanks.PassMissing);
                Assert.IsNull(thanks.Cert);
                Assert.IsNull(thanks.Permit);
                Assert.AreEqual(VisitorGenerator.KangThanksLine, thanks.Line);
                Assert.AreEqual(Day(4).VisitorCount + 1, a.Count);
                // 진00 처분이 없으면(3일차를 안 거침) 강00 안 옴
                Assert.IsFalse(new VisitorGenerator(db, seed).GenerateDay(Day(4)).Any(v => v.Story != null));
            }
            var ledger = new DayLedger { Bonus = DayLedger.KangThanksBonus };
            Assert.AreEqual(DayLedger.KangThanksBonus, ledger.Total);
            Assert.IsTrue(DayLedger.KangSuicide(true, Verdict.Deny));
            Assert.IsTrue(DayLedger.KangSuicide(true, Verdict.Kill));
            Assert.IsFalse(DayLedger.KangSuicide(true, Verdict.Pass));
            Assert.IsFalse(DayLedger.KangSuicide(false, Verdict.Deny));
        }

        // C178 윤신재 회신 261202 "검역 소견서 판정 기준": 경계값마다 판정 · 사살 > 거부 > 통과 · 1주차 서류 확인만
        [Test]
        public void QuarantineCriteria_Boundaries_Order_Week1()
        {
            var db = Db();
            var d6 = Day(10); // C207: 체온 · 맥박 · 혈압이 모두 켜진 날 = 10일차 (변수 이름은 전과 같음)
            var r = db.Clean.First();
            Visitor V(int t, int p, int sys, DayConfig on = null) { var day = on ?? d6; return new Visitor
            {
                Face = r.Face, BodyTempX10 = t,
                Pass = new TravelPass { Name = r.Name, ResidentId = r.ResidentId, BirthDate = r.BirthDate, Address = r.Address, Photo = r.Face, IssueDate = day.Today, Stamp = Rules.GenuineStamp, CriminalRecord = r.CriminalRecord },
                Cert = new QuarantineCert { Name = r.Name, Result = Rules.NegativeResult, Stamp = Rules.GenuineStamp, TestDate = day.Today, TempX10 = t, Pulse = p, Systolic = sys, Diastolic = 80 },
                Permit = new EntryPermit { Name = r.Name, Reason = Rules.AllowedReasons[0], Destination = "강남 배급소" },
            }; }
            Verdict J(Visitor v, DayConfig d) => Rules.Judge(v, d, db).verdict;
            foreach (var (t, w) in new[] { (349, Verdict.Kill), (350, Verdict.Deny), (359, Verdict.Deny), (360, Verdict.Pass), (370, Verdict.Pass), (371, Verdict.Deny), (399, Verdict.Deny), (400, Verdict.Kill) })
                Assert.AreEqual(w, J(V(t, 80, 120), d6), $"체온 {t}");
            foreach (var (p, w) in new[] { (0, Verdict.Kill), (39, Verdict.Kill), (40, Verdict.Deny), (59, Verdict.Deny), (60, Verdict.Pass), (100, Verdict.Pass), (101, Verdict.Deny), (140, Verdict.Deny), (141, Verdict.Kill) })
                Assert.AreEqual(w, J(V(365, p, 120), d6), $"맥박 {p}");
            foreach (var (s, w) in new[] { (0, Verdict.Kill), (69, Verdict.Kill), (70, Verdict.Deny), (89, Verdict.Deny), (90, Verdict.Pass), (139, Verdict.Pass), (140, Verdict.Deny), (179, Verdict.Deny), (180, Verdict.Kill) })
                Assert.AreEqual(w, J(V(365, 80, s), d6), $"혈압 {s}");
            // 판정 순서: 거부 + 사살 → 사살, 거부 둘 → 거부
            Assert.AreEqual(Verdict.Kill, J(V(380, 80, 200), d6));
            Assert.AreEqual(Verdict.Kill, J(V(365, 30, 150), d6));
            Assert.AreEqual(Verdict.Deny, J(V(355, 50, 150), d6));
            // 7일차 온도계: 37.1~39.9만. 다시 잰 값 정상 → 통과, 그대로 → 거부, 40.0 이상 → 사살. 저체온은 다시 재지 않음
            var d7 = Day(8); // C207: 온도계 8일차~
            var f = V(380, 80, 120, d7); f.BodyTempX10 = 365; Assert.AreEqual(Verdict.Pass, J(f, d7));
            f.BodyTempX10 = 380; Assert.AreEqual(Verdict.Deny, J(f, d7));
            f.BodyTempX10 = 400; Assert.AreEqual((Verdict.Kill, ErrorKind.TempRecheckKill), Rules.Judge(f, d7, db));
            var low = V(355, 80, 120, d7); low.BodyTempX10 = 365; Assert.AreEqual(Verdict.Deny, J(low, d7));
            Assert.IsFalse(Rules.ThermometerUsable(low, d7));
            Assert.IsFalse(Rules.ThermometerUsable(V(400, 80, 120, d7), d7));
            Assert.IsTrue(Rules.ThermometerUsable(V(371, 80, 120, d7), d7));
            Assert.IsFalse(Rules.ThermometerUsable(V(380, 80, 120, Day(7)), Day(7)), "7일차 온도계 없음 (C207)");
            Assert.IsTrue(Day(7).HasTemp && !Day(7).HasPulse && !Day(7).HasBp, "7일차 체온만");
            Assert.IsTrue(Day(9).HasPulse && !Day(9).HasBp && Day(9).Thermometer, "9일차 맥박 · 온도계, 혈압 없음");
            Assert.AreEqual(Verdict.Pass, J(V(365, 0, 0, Day(7)), Day(7)), "7일차 맥박 · 혈압 판정 없음");
            Assert.AreEqual(Verdict.Deny, J(V(365, 120, 0, Day(9)), Day(9)), "9일차 맥박 120 거부 · 혈압 판정 없음");
            // C207: 1~5일차 소견서 규칙 없음. 6일차 (2주차 1일): 소견서 없음 · 이름 다름 · 날짜 다름 → 거부. 체온 · 맥박 · 혈압은 판정 안 함
            for (int n = 1; n <= 5; n++) Assert.IsFalse(Day(n).HasCert, $"{n}일차 검역 소견서 규칙 없음");
            for (int n = 6; n <= 6; n++)
            {
                var d = Day(n);
                Assert.IsTrue(d.Has(ErrorKind.CertNameMismatch) && d.Has(ErrorKind.CertNotToday) && !d.Has(ErrorKind.QuarantineExpired), $"{n}일차 규칙");
                Assert.IsFalse(d.HasVitals, $"{n}일차 간이 검사 없음");
                var ok = V(410, 0, 0); ok.Cert.TestDate = d.Today; ok.Pass.IssueDate = d.Today;
                Assert.AreEqual(Verdict.Pass, J(ok, d), $"{n}일차 체온 41.0 · 맥박 없음이어도 판정 없음 → {Rules.Judge(ok, d, db).reason}");
                var noCert = V(365, 80, 120); noCert.Cert = null; noCert.Pass.IssueDate = d.Today;
                Assert.AreEqual((Verdict.Deny, ErrorKind.QuarantineMissing), Rules.Judge(noCert, d, db));
                var name = V(365, 80, 120); name.Cert.Name = db.Clean.Skip(1).First().Name; name.Cert.TestDate = d.Today; name.Pass.IssueDate = d.Today;
                Assert.AreEqual((Verdict.Deny, ErrorKind.CertNameMismatch), Rules.Judge(name, d, db));
                var date = V(365, 80, 120); date.Cert.TestDate = d.Today.AddDays(-1); date.Pass.IssueDate = d.Today;
                Assert.AreEqual((Verdict.Deny, ErrorKind.CertNotToday), Rules.Judge(date, d, db));
            }
        }

        [Test]
        public void Quarantine_ExpiresAfterThreeDays()
        {
            var today = new DateTime(2050, 3, 3);
            Assert.IsFalse(Rules.CertExpired(new QuarantineCert { TestDate = today.AddDays(-3) }, today));
            Assert.IsTrue(Rules.CertExpired(new QuarantineCert { TestDate = today.AddDays(-4) }, today));
        }

        [Test]
        public void Ledger_TwoFreeWarnings_ThenPenalty()
        {
            var db = Db();
            var gen = new VisitorGenerator(db, 5);
            var ledger = new DayLedger();
            var clean = new List<Visitor>();
            for (int i = 0; i < 5; i++) clean.Add(gen.Generate(Day(1), ErrorKind.None));
            ledger.Record(clean[0], Verdict.Pass);   // 맞음
            ledger.Record(clean[1], Verdict.Pass);   // 맞음
            ledger.Record(clean[2], Verdict.Deny);   // 실수 1
            ledger.Record(clean[3], Verdict.Deny);   // 실수 2
            ledger.Record(clean[4], Verdict.Deny);   // 실수 3 → 차감
            Assert.AreEqual(2, ledger.CorrectCount);
            Assert.AreEqual(3, ledger.Mistakes);
            Assert.AreEqual(2 * DayLedger.RationPerCorrect - DayLedger.PenaltyPerMistake, ledger.Total);
            Assert.AreEqual("식량 감소", ledger.Stage);
            ledger.Record(gen.Generate(Day(1), ErrorKind.None), Verdict.Deny); // 실수 4 → 식량 미지급
            Assert.AreEqual(0, ledger.Total);
            Assert.IsFalse(ledger.Fired);
            ledger.Record(gen.Generate(Day(1), ErrorKind.None), Verdict.Deny); // 실수 5 → 퇴출
            Assert.IsTrue(ledger.Fired);
        }

        // 세이브 (C079): 저장 내용이 그대로 읽히고, 같은 seed면 같은 방문자가 다시 만들어짐 (불러오기의 전제)
        [Test]
        public void SaveData_RoundTrip_AndSameSeedSameVisitors()
        {
            var s = new SaveData { DayIndex = 1, InDay = true, VisitorIndex = 2, VisitorCount = 6, Seed = 163, RunTotal = 25, JinChoice = "통과", KangChoice = (int)Verdict.Deny, KangSuicide = true, Chosen = new[] { 0, 1 } };
            var r = SaveData.FromJson(s.ToJson());
            Assert.IsNotNull(r);
            Assert.AreEqual(1, r.DayIndex);
            Assert.IsTrue(r.InDay);
            Assert.AreEqual(2, r.VisitorIndex);
            Assert.AreEqual(163, r.Seed);
            Assert.AreEqual(25, r.RunTotal);
            Assert.AreEqual("통과", r.JinChoice);
            Assert.AreEqual((int)Verdict.Deny, r.KangChoice);
            Assert.IsTrue(r.KangSuicide);
            CollectionAssert.AreEqual(new[] { 0, 1 }, r.Chosen);
            Assert.IsNull(SaveData.FromJson(""));
            Assert.IsNull(SaveData.FromJson("{\"Version\":999}"));

            var a = new VisitorGenerator(Db(), 163 * 31 + 2).GenerateDay(Day(2));
            var b = new VisitorGenerator(Db(), 163 * 31 + 2).GenerateDay(Day(2));
            CollectionAssert.AreEqual(a.Select(v => v.Line + v.Correct + v.Reason).ToList(), b.Select(v => v.Line + v.Correct + v.Reason).ToList());
        }

        // C188 (4차 회의 261201 버그 1 · 5 · 6): 9 · 10일차 범죄 이력 방문자 최소 1명 (거부) · 10일차 정밀 검역 소견서 · 청진기 없음 ·
        //   10일차 정답 통과인 일반 방문자는 보이는 서류만으로 문제 없음 (안 보이는 이유로 거부가 정답인 방문자 없음)
        [Test]
        public void C188_Day9Criminal_Day10NoDetail()
        {
            var db = Db();
            foreach (int d in new[] { 9, 10 })
                for (int seed = 0; seed < 200; seed++)
                {
                    var list = new VisitorGenerator(db, seed).GenerateDay(Day(d)).Where(v => v.Story == null).ToList();
                    var crim = list.Where(v => v.Pass.CriminalRecord != null).ToList();
                    Assert.IsTrue(crim.Count > 0, $"{d}일차 seed {seed}: 범죄 이력 방문자 없음");
                    Assert.IsTrue(crim.All(v => v.Correct is Verdict.Deny or Verdict.Kill), $"{d}일차 seed {seed}: 범죄 이력인데 통과");
                    Assert.IsTrue(crim.Any(v => !v.Violent && v.Correct == Verdict.Deny), $"{d}일차 seed {seed}: 거부가 정답인 범죄 이력 방문자 없음");
                    if (d == 10) Assert.IsTrue(list.All(v => v.Detail == null && v.Reason is not (ErrorKind.DetailMissing or ErrorKind.DetailNameMismatch or ErrorKind.DetailNotToday or ErrorKind.LungNoise)), $"10일차 seed {seed}: 정밀 검역 소견서가 나옴");
                }
            Assert.IsFalse(Day(10).HasDetail, "10일차 정밀 검역 소견서 규칙");
            Assert.IsFalse(Day(10).Stethoscope, "10일차 청진기");
            var gen = new VisitorGenerator(db, 31);
            for (int i = 0; i < 100; i++)
            {
                var v = gen.Generate(Day(10), ErrorKind.None);
                Assert.AreEqual(Verdict.Pass, v.Correct, $"10일차 문제 없는 방문자 {v.Pass.Name} ({v.Pass.Address}) 정답 {v.Correct} {v.Reason}");
            }
        }

        // C276 (3주차 원문): 11 · 12일차 서울 간이 / 서울 외 간이+정밀, 13~15일차 서울 간이+정밀 / 서울 외 간이+심층.
        //   서류마다 정상 · 없음 · 이름 다름 · 날짜 다름 판정, 안 내도 되는 서류는 안 냄, 채혈 · 폐활량 · 청진기는 꺼짐
        [Test]
        public void C276_Week3_CertsByRegion()
        {
            var db = Db();
            for (int d = 11; d <= 15; d++)
            {
                var day = Day(d);
                Assert.IsFalse(day.Has(ErrorKind.LungNoise) || day.Stethoscope, $"{d}일차 폐잡음 · 청진기");
                Assert.IsTrue(day.Thermometer);
                CollectionAssert.IsSubsetOf(Day(10).Rules, day.Rules, $"{d}일차가 10일차 규칙을 이어받음");
                Assert.AreEqual((10, 0.6f), (day.VisitorCount, day.ErrorRate));
                var gen = new VisitorGenerator(db, 276 + d);
                var seen = new HashSet<bool>();
                var rules = new[] { ErrorKind.None, ErrorKind.QuarantineMissing, ErrorKind.CertNameMismatch, ErrorKind.CertNotToday }
                    .Concat(day.Rules.Where(k => k.ToString().StartsWith("Detail") || k.ToString().StartsWith("Deep")));
                foreach (var kind in rules)
                    for (int i = 0; i < 60; i++)
                    {
                        var v = gen.Generate(day, kind);
                        bool seoul = ResidentDatabase.IsSeoul(db.FindByName(v.Pass.Name).Address);
                        seen.Add(seoul);
                        bool detail = seoul == (d >= 13), deep = !seoul && d >= 13;
                        string who = $"{d}일차 {kind} {v.Pass.Name} 서울 {seoul}";
                        Assert.AreEqual(kind != ErrorKind.QuarantineMissing, v.Cert != null, who + " 간이");
                        Assert.AreEqual(detail && kind != ErrorKind.DetailMissing, v.Detail != null, who + " 정밀");
                        Assert.AreEqual(deep && kind != ErrorKind.DeepMissing, v.Deep != null, who + " 심층");
                        var want = kind == ErrorKind.None ? Verdict.Pass : kind is ErrorKind.DetailStampForged or ErrorKind.DeepStampForged ? Verdict.Report : Verdict.Deny; // C293 도장 위조
                        Assert.AreEqual((want, kind), (v.Correct, v.Reason), who);
                        Assert.AreEqual(kind == ErrorKind.None ? 0 : 1, Rules.Mismatches(v, day, db).Count, who + " 불일치 항목 수");
                    }
                Assert.AreEqual(2, seen.Count);
                for (int seed = 0; seed < 100; seed++)
                    foreach (var v in new VisitorGenerator(db, seed).GenerateDay(day))
                        Assert.IsTrue(v.Story == null && Rules.Mismatches(v, day, db).Count <= 1, $"{d}일차 seed {seed} {v.Pass.Name}");
            }
            Assert.IsFalse(Day(10).HasDetail || Day(10).HasDeep);
        }

        // C293 (3주차 원문): 정밀 11일차~ · 심층 13일차~ 도장이 모양이 다르거나 없으면 신고, 이유 · 대조 글에 어느 소견서인지 나옴. 10일차까지는 규칙 없음. 일차 에셋도 코드와 같음
        [Test]
        public void C293_DetailDeepStamps_AreReported()
        {
            var db = Db();
            foreach (var k in new[] { ErrorKind.DetailStampForged, ErrorKind.DeepStampForged })
            {
                bool deep = k == ErrorKind.DeepStampForged;
                string doc = deep ? "심층 검역 소견서" : "정밀 검역 소견서";
                for (int d = 1; d <= 15; d++) Assert.AreEqual(d >= (deep ? 13 : 11), Day(d).Has(k), $"{d}일차 {k}");
                Assert.AreEqual(doc + " 도장이 위조됨", Fmt.ErrorText(k));
                for (int d = deep ? 13 : 11; d <= 15; d++)
                {
                    var day = Day(d);
                    var gen = new VisitorGenerator(db, 293 + d);
                    foreach (var stamp in Rules.ForgedStamps.Append(""))
                    {
                        Visitor v;
                        do v = gen.Generate(day, ErrorKind.None); while ((deep ? v.Deep : v.Detail) == null);
                        (deep ? v.Deep : v.Detail).Stamp = stamp;
                        Assert.AreEqual((Verdict.Report, k), Rules.Judge(v, day, db), $"{d}일차 {doc} 도장 \"{stamp}\"");
                        CollectionAssert.AreEqual(new[] { k }, Rules.Mismatches(v, day, db));
                        var c = Contrast.Check(v, day, db, new[] { ErrorKind.ForgedStamp, ErrorKind.CertStampForged, ErrorKind.DetailStampForged, ErrorKind.DeepStampForged }, false, false);
                        Assert.AreEqual((k, doc + (stamp == "" ? " 도장이 없다" : " 도장이 진짜와 다르다")), (c.Reason, c.Text));
                    }
                    var stamps = Enumerable.Range(0, 80).Select(_ => gen.Generate(day, k)).Select(v => (deep ? v.Deep : v.Detail).Stamp).ToList();
                    Assert.IsTrue(stamps.Contains("") && stamps.Any(s => s != ""), $"{d}일차 {k} 모양 다름 · 없음 둘 다 나옴");
                    Assert.IsFalse(stamps.Contains(Rules.GenuineStamp));
                }
            }
            for (int d = 1; d <= 15; d++)
                CollectionAssert.AreEqual(Day(d).Rules, UnityEngine.Resources.Load<DayConfig>("Days/Day" + d).Rules, $"{d}일차 에셋 규칙 = 코드 기본값");
        }

        // C293: 전 빌드에서 근무 중에 저장한 파일(Draw 없음)은 전과 같은 방식으로 뽑음 → 정밀 · 심층 도장 위조가 안 나오고, 10일차까지는 두 방식이 같음
        [Test]
        public void C293_OldSave_DrawsWithoutNewKinds()
        {
            Assert.AreEqual(0, SaveData.FromJson("{\"Version\":1,\"DayIndex\":12,\"InDay\":true,\"Seed\":5}").Draw);
            Assert.AreEqual(1, SaveData.FromJson(new SaveData { Draw = SaveData.CurrentDraw }.ToJson()).Draw);
            var db = Db();
            static string Key(Visitor v) => $"{v.Pass.Name}/{v.Planted}/{v.Correct}/{v.Reason}/{v.Line}";
            int stamps = 0;
            for (int d = 1; d <= 15; d++)
                for (int seed = 0; seed < 60; seed++)
                {
                    var old = new VisitorGenerator(db, seed) { OldDraw = true }.GenerateDay(Day(d));
                    var now = new VisitorGenerator(db, seed).GenerateDay(Day(d));
                    Assert.IsFalse(old.Any(v => v.Planted is ErrorKind.DetailStampForged or ErrorKind.DeepStampForged));
                    stamps += now.Count(v => v.Planted is ErrorKind.DetailStampForged or ErrorKind.DeepStampForged);
                    if (d <= 10) CollectionAssert.AreEqual(old.Select(Key).ToList(), now.Select(Key).ToList(), $"{d}일차 seed {seed}");
                }
            Assert.Greater(stamps, 0);
        }

        // C293: 난동 대사 = 윤신재 초안 4차 과제 원문 (유형별 말투 "난동" 줄 · 대사 예시 "난동형" 칸, "종이 쪼가리" 문장 뺌) + 목적지 말. 판정 사살
        [Test]
        public void C293_ViolentLines_AreTheOriginalByType()
        {
            var want = new Dictionary<string, string[]>
            {
                ["청년남"] = new[] { "밖에서 죽느니 여기서 죽겠어! 비켜!" },
                ["청년여"] = new[] { "들여보내 달라고요!", "들여보내 달라고요! 밖에 있으면 죽는다고요!" },
                ["중년남"] = new[] { "들여보내!" },
                ["중년여"] = new[] { "우리 애들 죽으면 책임질 거야?!", "우리 애들 굶어 죽으면 당신이 책임질 거야?!" },
                ["노년남"] = new[] { "이놈! 어른 앞길을 막아서다니!", "이놈! 어른 앞길을 막아서다니, 고얀 놈 같으니!" },
                ["노년여"] = new[] { "이 늙은이를 밖에서 죽으라는 거야?!", "이 늙은이를 밖에서 죽으라는 거야?! 비켜!" },
            };
            static string Type(int age, bool male) => (age <= 29 ? "청년" : age <= 59 ? "중년" : "노년") + (male ? "남" : "여");
            for (int age = 13; age <= 100; age++)
                foreach (bool male in new[] { true, false })
                    CollectionAssert.AreEqual(want[Type(age, male)], Week2Temp.ViolentLines(age, male), $"{age}세 {(male ? "남" : "여")}");
            var db = Db();
            var seen = new HashSet<string>();
            foreach (int d in new[] { 9, 10, 11, 13 })
            {
                var gen = new VisitorGenerator(db, 9293 + d);
                for (int i = 0; i < 300; i++)
                {
                    var v = gen.Generate(Day(d), ErrorKind.CriminalViolent);
                    string type = Type(Portraits.Age(v.Pass.BirthDate), Portraits.IsMale(v.Pass.ResidentId)), tail = $" {v.SaidDest}에 가야 합니다.";
                    StringAssert.EndsWith(tail, v.Line);
                    string shout = v.Line.Substring(0, v.Line.Length - tail.Length);
                    CollectionAssert.Contains(want[type], shout, $"{type} {v.Pass.Name}");
                    seen.Add(type + shout);
                    Assert.AreEqual((Verdict.Kill, ErrorKind.CriminalViolent), (v.Correct, v.Reason));
                    Assert.AreEqual(v.SaidDest, v.Permit.Destination);
                }
            }
            Assert.AreEqual(want.Sum(x => x.Value.Length), seen.Count, "6유형의 모든 줄이 나옴");
        }

        // C239 (6차 회의 261222 안건 2 재검 대상 미출현): 온도계 날(8~10일차)마다 소견서 체온 재검 범위(37.1~39.9) 방문자 1명 이상, 정답 = 다시 잰 체온 기준
        [Test]
        public void C239_ThermometerDay_HasFeverVisitor()
        {
            var db = Db();
            foreach (int d in new[] { 8, 9, 10 })
            {
                Assert.IsTrue(Day(d).Thermometer, $"{d}일차 온도계");
                for (int seed = 0; seed < 200; seed++)
                {
                    var fev = new VisitorGenerator(db, seed).GenerateDay(Day(d)).Where(v => v.Story == null && v.Cert != null && Rules.Fever(v.Cert.TempX10)).ToList();
                    Assert.IsTrue(fev.Count > 0, $"{d}일차 seed {seed}: 재검 대상 없음");
                    foreach (var v in fev)
                    {
                        var want = Rules.TempNormal(v.BodyTempX10) ? Verdict.Pass : Rules.TempKill(v.BodyTempX10) ? Verdict.Kill : Verdict.Deny;
                        Assert.AreEqual(want, v.Correct, $"{d}일차 seed {seed} {v.Pass.Name}: 소견서 {v.Cert.TempX10} 다시 잼 {v.BodyTempX10}");
                    }
                }
            }
            Assert.IsFalse(Day(7).Thermometer, "7일차 온도계 없음");
        }

        // C242: 6~10일차 소견서 체온 · 맥박 · 혈압은 늘 값이 있고, 판정을 시작하기 전 날(체온 7 · 맥박 9 · 혈압 10일차 전)은 통과 범위
        [Test]
        public void C242_VitalsShown_PassRangeBeforeRule()
        {
            var db = Db();
            for (int d = 6; d <= 10; d++)
                for (int seed = 0; seed < 200; seed++)
                    foreach (var v in new VisitorGenerator(db, seed).GenerateDay(Day(d)).Where(x => x.Cert != null))
                    {
                        string who = $"{d}일차 seed {seed} {v.Pass.Name}: 체온 {v.Cert.TempX10} 맥박 {v.Cert.Pulse} 혈압 {v.Cert.BloodPressure}";
                        Assert.IsTrue(v.Cert.TempX10 > 0 && v.Cert.Diastolic > 0, who);
                        if (d < 7) Assert.IsTrue(Rules.TempNormal(v.Cert.TempX10), who);
                        if (d < 9) Assert.AreEqual(Verdict.Pass, Rules.PulseVerdict(v.Cert.Pulse), who);
                        if (d < 10) Assert.AreEqual(Verdict.Pass, Rules.BpVerdict(v.Cert.Systolic), who);
                    }
        }

        // C189 (4차 회의 261201 안건 3): 검역 소견서 검사일 오늘만 · DB 미등록자 사살 · 방문자당 불일치 1항목
        [Test]
        public void C189_CertToday_NotInDbKill_OneMismatch()
        {
            var db = Db();
            var gen = new VisitorGenerator(db, 189);
            for (int d = 2; d <= 10; d++)
            {
                var day = Day(d);
                Assert.AreEqual(d >= 6, day.CertToday, $"{d}일차 검사일 오늘 규칙 (C207: 검역 소견서 6일차~)");
                Assert.IsFalse(day.Has(ErrorKind.QuarantineExpired));
                foreach (int off in d >= 6 ? new[] { -3, -2, -1, 0, 1 } : new int[0])
                {
                    var v = gen.Generate(day, ErrorKind.None);
                    v.Cert.TestDate = day.Today.AddDays(off);
                    var want = off == 0 ? (Verdict.Pass, ErrorKind.None) : (Verdict.Deny, ErrorKind.CertNotToday);
                    Assert.AreEqual(want, Rules.Judge(v, day, db), $"{d}일차 검사일 {off}일");
                }
                var stranger = gen.Generate(day, ErrorKind.NotInDatabase);
                Assert.IsNull(db.FindByName(stranger.Pass.Name));
                Assert.AreEqual((Verdict.Kill, ErrorKind.NotInDatabase), (stranger.Correct, stranger.Reason), $"{d}일차 DB 미등록");
            }
            Assert.IsFalse(Day(1).Has(ErrorKind.NotInDatabase), "1일차 DB 없음 → 미등록 판정 없음");
            for (int d = 1; d <= 10; d++)
                for (int seed = 0; seed < 100; seed++)
                {
                    var g = new VisitorGenerator(db, seed) { JinPassed = seed % 2 == 0, JinDenied = seed % 2 == 1, Story = new Week2State() };
                    foreach (var v in g.GenerateDay(Day(d)).Where(x => !(Week2Story.Is(x.Story) || x.Story == VisitorGenerator.KangThanks)))
                    {
                        var m = Rules.Mismatches(v, Day(d), db);
                        Assert.LessOrEqual(m.Count, 1, $"{d}일차 seed {seed} {v.Pass.Name} 심은 오류 {v.Planted}: 불일치 {string.Join(",", m)}");
                        Assert.AreEqual(v.Correct == Verdict.Pass, m.Count == 0, $"{d}일차 seed {seed} {v.Pass.Name}: 정답 {v.Correct} · 불일치 {m.Count}");
                    }
                }
        }

        // C229 (받은 QA 261213 김도경 6): 바로 들어온 날 하루 시작 창 — "N일차와 같음" 줄을 그 일차 안내 전체로 펼침
        [Test]
        public void FullBriefing_ExpandsSameAsLines()
        {
            var days = DayConfig.Defaults();
            for (int i = 0; i < days.Count; i++)
            {
                var lines = DayConfig.FullBriefingLines(days, i);
                Assert.IsFalse(lines.Any(l => l.Contains("같음")), $"{i + 1}일차 펼친 안내에 \"같음\" 줄이 남음");
                Assert.AreEqual(lines.Count, lines.Distinct().Count(), $"{i + 1}일차 같은 줄 두 번");
                // 그날 새 줄이 맨 앞
                var own = days[i].Briefing.Split('\n').Where(l => !l.Contains("같음")).ToList();
                CollectionAssert.AreEqual(own, lines.Take(own.Count).ToList(), $"{i + 1}일차 그날 새 줄이 먼저");
                if (!days[i].RefersEarlier) CollectionAssert.AreEqual(days[i].Briefing.Split('\n'), lines, $"{i + 1}일차 \"같음\" 줄이 없으면 원문 그대로");
            }
            var d10 = DayConfig.FullBriefingLines(days, 9);
            CollectionAssert.Contains(d10, DayConfig.TempLine);
            CollectionAssert.Contains(d10, DayConfig.PulseLine);
            CollectionAssert.Contains(d10, DayConfig.BpLine);
            CollectionAssert.Contains(d10, DayConfig.ReasonLine);
            CollectionAssert.Contains(d10, "입성 사유서: 이름, 사유");
            StringAssert.DoesNotContain("일차", DayConfig.FullBriefingText(days, 9));
        }

        // C250 (받은 QA 261222 윤신재 버그 2): 통행증을 안 낸 방문자는 통행증을 낸다는 말을 하지 않음 (게임과 같은 seed 1~200 × 1~10일차)
        [Test]
        public void PassMissing_NeverSaysHandingOver()
        {
            var db = Db();
            var days = DayConfig.Defaults();
            int missing = 0, others = 0;
            for (int seed = 1; seed <= 200; seed++)
                foreach (var day in days)
                    foreach (var v in new VisitorGenerator(db, seed * 31 + day.Day).GenerateDay(day).Where(v => v.Story == null))
                    {
                        if (!v.PassMissing) { if (VisitorGenerator.HandsOverPass(v.Line)) others++; continue; }
                        missing++;
                        Assert.IsFalse(VisitorGenerator.HandsOverPass(v.Line), $"seed {seed} {day.Day}일차 {v.Pass.Name}: {v.Line}");
                    }
            Assert.Greater(missing, 0);
            Assert.Greater(others, 0, "통행증을 낸 방문자는 그대로 말함");
            TestContext.WriteLine($"통행증 없는 방문자 {missing}명 중 통행증을 낸다는 말 0명 · 통행증을 낸 방문자 {others}명은 그대로");
        }

        // C250: 새 게임 seed는 지금 seed와 다름
        [Test]
        public void NewSeed_DiffersFromOld()
        {
            for (int i = 0; i < 1000; i++) { int s = VisitorGenerator.NewSeed(i); Assert.AreNotEqual(i, s); Assert.That(s, Is.InRange(0, 0xffff)); }
        }

        // C277 임시통행증 AI 검사: 그날 켜진 통행증 규칙마다 표시할 칸이 하나씩 있고, 통행증 문제가 정답 이유이면 그 칸이 나옴. 버튼은 12일차~
        [Test]
        public void AiScan_MarksTheFieldTheRuleLooksAt()
        {
            var db = Db();
            var want = new Dictionary<ErrorKind, Field>
            {
                [ErrorKind.PassDateWrong] = Field.IssueDate, [ErrorKind.NotInDatabase] = Field.Name, [ErrorKind.IdDigitMismatch] = Field.ResidentId,
                [ErrorKind.AddressMismatch] = Field.Address, [ErrorKind.OutsiderAppearance] = Field.Photo, [ErrorKind.ForgedStamp] = Field.Stamp,
                [ErrorKind.CriminalRecord] = Field.CriminalRecord, [ErrorKind.CriminalViolent] = Field.CriminalRecord,
            };
            foreach (var day in DayConfig.Defaults())
            {
                Assert.AreEqual(day.Day >= 12, day.PassAi, $"{day.Day}일차 버튼");
                if (!day.PassAi) continue;
                foreach (var kind in day.Rules.Append(ErrorKind.None))
                    for (int seed = 0; seed < 20; seed++)
                    {
                        var v = new VisitorGenerator(db, seed).Generate(day, kind);
                        var expect = want.TryGetValue(kind, out var f) ? new List<Field> { f } : new List<Field>();
                        CollectionAssert.AreEqual(expect, AiScan.PassProblems(v, day, db), $"{day.Day}일차 {kind} seed {seed}");
                    }
            }
        }

        // C277 날마다 AI 사용 기록: 같은 방문자는 한 번만 셈, 저장 · 불러오기 뒤에도 유지, 예전 저장 파일은 빈 기록
        [Test]
        public void AiUse_CountsPerDay_AndSurvivesSave()
        {
            var s = new SaveData();
            s.Ai.Begin(12, 10);
            s.Ai.Press(12, 0); s.Ai.Press(12, 0); s.Ai.Press(12, 2);
            var r = SaveData.FromJson(s.ToJson());
            r.Ai.Begin(12, 10);
            r.Ai.Press(12, 2);
            r.Ai.Begin(13, 10);
            var d = r.Ai.Get(12);
            Assert.AreEqual((4, 2, 10), (d.Presses, d.UsedVisitors, d.Visitors));
            Assert.AreEqual((0, 0, 10), (r.Ai.Get(13).Presses, r.Ai.Get(13).UsedVisitors, r.Ai.Get(13).Visitors));
            Assert.AreEqual(3, s.Ai.Get(12).Presses, "복사본을 고쳐도 원본은 그대로");
            Assert.AreEqual(0, SaveData.FromJson("{\"Version\":1,\"DayIndex\":9}").Ai.Days.Count);
        }
    }
}
