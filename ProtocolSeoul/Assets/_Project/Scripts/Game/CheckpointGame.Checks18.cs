using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProtocolSeoul.Game
{
    // 확인 실행 18: C277 임시통행증 AI 검사 버튼 (12일차~)
    //   전체: -c277check <폴더> [-scene days|kinds|overlap|save] [-day N] (days · kinds는 -day를 주면 그 일차만)
    //   한 장면만: -c277check <폴더> -day N -visitor K [-kind 오류이름] [-stay] → N일차 K번째 방문자의 통행증을 펼치고 AI 버튼을 누름
    public partial class CheckpointGame
    {
        // 기대값 (판정 규칙 표를 직접 적음): 오류 → 빨갛게 될 칸 · 정답. field가 null이면 통행증에는 문제 없음
        static readonly (ErrorKind kind, string label, Field? field, Verdict right)[] AiCases =
        {
            (ErrorKind.None, "정상", null, Verdict.Pass),
            (ErrorKind.PassDateWrong, "날짜", Field.IssueDate, Verdict.Deny),
            (ErrorKind.NotInDatabase, "이름", Field.Name, Verdict.Kill),
            (ErrorKind.IdDigitMismatch, "주민번호", Field.ResidentId, Verdict.Deny),
            (ErrorKind.AddressMismatch, "주소", Field.Address, Verdict.Deny),
            (ErrorKind.OutsiderAppearance, "사진(얼굴)", Field.Photo, Verdict.Kill),
            (ErrorKind.ForgedStamp, "도장 모양 다름", Field.Stamp, Verdict.Report),
            (ErrorKind.ForgedStamp, "도장 없음", Field.Stamp, Verdict.Report),
            (ErrorKind.CriminalRecord, "범죄기록", Field.CriminalRecord, Verdict.Deny),
            (ErrorKind.CriminalViolent, "범죄기록(위협하는 말)", Field.CriminalRecord, Verdict.Kill),
            (ErrorKind.CertNotToday, "다른 서류 오류(소견서 검사일)", null, Verdict.Deny),
            (ErrorKind.EntryReasonDenied, "다른 서류 오류(사유서 사유)", null, Verdict.Deny),
        };

        // 화면 자리를 실제 마우스처럼 누름 (맨 위에 있는 것이 받음). 받은 것의 이름
        string ClickAt(RectTransform r)
        {
            Canvas.ForceUpdateCanvases();
            var pd = new PointerEventData(EventSystem.current) { position = Scr(r).center, button = PointerEventData.InputButton.Left };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pd, hits);
            if (hits.Count == 0) return "없음";
            var h = ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject);
            if (h == null) return "없음";
            ExecuteEvents.Execute(h, pd, ExecuteEvents.pointerClickHandler);
            return h.name;
        }

        // 빨갛게 표시된 통행증 칸
        List<Field> AiMarked() => _cells.Where(c => c.Src == Source.TravelPass && c.Bg != null && c.Bg.transform.Find("AiMark") != null && _aiMarks.Contains(c.Bg.transform.Find("AiMark").gameObject)).Select(c => c.Field).ToList();

        IEnumerator PutVisitor(Visitor v)
        {
            StopTalk(); _visitors[_vi] = v; ShowVisitor();
            yield return new WaitForSeconds(DropTime + DropStagger * 3 + 0.2f);
        }

        IEnumerator OpenPass()
        {
            OpenDoc(_docKinds.IndexOf(Doc.Pass));
            yield return new WaitForSeconds(ZoomTime + 0.15f);
        }

        IEnumerator AiDone()
        {
            while (Scanning) yield return null;
            yield return null;
        }

        Visitor AiVisitor(ErrorKind kind, string label, int seed) => MakeVisitor(kind, seed, v => !v.PassMissing && v.Story == null
            && (kind != ErrorKind.ForgedStamp || string.IsNullOrEmpty(v.Pass.Stamp) == (label == "도장 없음")));

        IEnumerator C277CheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var ck = new CheckLog(dir);
            var log = ck.Log;
            ck.ShotStyle(wait: 0.1f, indent: "  ");
            int argDay = ArgInt("-day", 0), argVisitor = ArgInt("-visitor", 0);
            string scene = ArgStr("-scene");
            yield return null;
            log.AppendLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] C277 AI 검사 버튼 / seed {_seed} / 화면 {Screen.width}x{Screen.height}");
            string Names(IEnumerable<Field> f) => f.Any() ? string.Join(", ", f.Select(Fmt.FieldName)) : "없음";

            if (argVisitor > 0)
            {
                Enter(argDay > 0 ? argDay : 12);
                StopTalk();
                _vi = Mathf.Clamp(argVisitor - 1, 0, _visitors.Count - 1);
                var v = _visitors[_vi];
                if (Enum.TryParse(ArgStr("-kind"), out ErrorKind k)) v = MakeVisitor(k, _seed) ?? v;
                yield return PutVisitor(v);
                log.AppendLine($"{Day.Day}일차 {_vi + 1}번째 {v.Pass.Name} · 심은 오류 {v.Planted} · 정답 {Name(v.Correct)}");
                if (_docKinds.Contains(Doc.Pass)) yield return OpenPass();
                yield return ck.Shot("open");
                log.AppendLine($"  AI 버튼 {(_aiBtn != null ? "있음" : "없음")}");
                if (_aiBtn != null)
                {
                    log.AppendLine($"  누름 → {ClickAt((RectTransform)_aiBtn.transform)}");
                    yield return ck.Shot("scan", AiScanTime * 0.45f);
                    yield return AiDone();
                    yield return ck.Shot("result");
                    log.AppendLine($"  빨간 칸: {Names(AiMarked())} · 기록 {_ai}");
                    ck.Fonts("펼친 통행증", _docView);
                }
                yield return EndCheck(dir, "c277check_log.txt", log, HasArg("-stay"));
                yield break;
            }

            // ── ① 버튼이 나오는 날 · 서류 ──
            if (scene is null or "days")
                foreach (var cfg in _days.Where(d => argDay == 0 || d.Day == argDay).ToList())
                {
                    Enter(cfg.Day);
                    var seen = new List<string>();
                    bool ok = true;
                    // 그날 나오는 서류를 모두 보게 서울 · 서울지역 외 한 명씩
                    foreach (bool seoul in new[] { true, false })
                    {
                        var v = MakeVisitor(ErrorKind.None, _seed + cfg.Day, x => _db.FindByName(x.Pass.Name) is Resident r && ResidentDatabase.IsSeoul(r.Address) == seoul);
                        if (v == null) { if (!cfg.Has(ErrorKind.NotSeoul)) ck.Expect(false, $"{cfg.Day}일차 방문자 못 만듦"); continue; }
                        yield return PutVisitor(v);
                        bool Any() => _canvas.GetComponentsInChildren<Button>().Any(b => b.name == "AiButton");
                        ok &= !Any();
                        for (int i = 0; i < _docKinds.Count; i++)
                        {
                            OpenDoc(i);
                            yield return new WaitForSeconds(ZoomTime + 0.1f);
                            bool want = cfg.Day >= 12 && _docKinds[i] == Doc.Pass;
                            ok &= Any() == want;
                            string d = $"{DocName(_docKinds[i])} {(Any() ? "있음" : "없음")}";
                            if (!seen.Contains(d))
                            {
                                seen.Add(d);
                                if (_docKinds[i] == Doc.Pass || cfg.Day == 13) yield return ck.Shot($"day{cfg.Day}_{GrabKey(_docKinds[i])}");
                                if (cfg.Day >= 12) ck.Fonts($"{cfg.Day}일차 {DocName(_docKinds[i])}", _docView);
                            }
                        }
                        CloseDoc();
                        yield return null;
                        ok &= !Any();
                    }
                    ck.Expect(ok, $"{cfg.Day}일차 AI 버튼: 탁자 없음 · {string.Join(" · ", seen)}");
                }

            // ── ② 오류 종류마다 빨간 칸 · 판정 · 실수 · 배급 ──
            var table = new StringBuilder("| 일차 | 오류 | 판정 규칙 | 정답 | 빨갛게 표시된 칸 | 쓰지 않고 / 쓰고 처분 | 결과 |\n|:-:|---|---|:-:|---|---|:-:|\n");
            if (scene is null or "kinds")
                foreach (int day in new[] { 12, 13, 14, 15 }.Where(d => argDay == 0 || d == argDay))
                {
                    Enter(day);
                    bool shots = day == (argDay == 0 ? 12 : argDay);
                    int n = 0;
                    foreach (var (kind, label, field, right) in AiCases)
                    {
                        n++;
                        string key = $"day{day}_{n:00}_{kind}";
                        var v = AiVisitor(kind, label, _seed + day * 1000);
                        if (v == null) { ck.Expect(false, $"{day}일차 {label} 방문자 못 만듦"); continue; }
                        // 쓰지 않고 처분
                        yield return PutVisitor(v);
                        (int m, int t) S() => (_ledger.Mistakes, _ledger.Total);
                        var s0 = S(); Decide(right); StopForce(); var s1 = S();
                        // 쓰고 처분
                        yield return PutVisitor(v);
                        yield return OpenPass();
                        if (shots && kind == ErrorKind.None) yield return ck.Shot(key + "_before");
                        string got = ClickAt((RectTransform)_aiBtn.transform);
                        bool scan = Scanning && AiMarked().Count == 0;
                        if (shots && n <= 2) yield return ck.Shot(key + "_scan", AiScanTime * 0.45f);
                        yield return AiDone();
                        var marks = AiMarked();
                        if (shots) yield return ck.Shot(key + "_result");
                        var want = field.HasValue ? new List<Field> { field.Value } : new List<Field>();
                        // 닫았다 다시 펼쳐도 같은 결과
                        CloseDoc(); yield return null; yield return OpenPass();
                        bool keep = AiMarked().SequenceEqual(marks);
                        var s2 = S(); Decide(right); StopForce(); var s3 = S();
                        bool same = s1.m - s0.m == 0 && s3.m - s2.m == 0 && s3.t - s2.t == s1.t - s0.t && v.Correct == right;
                        bool off = !_aiBtn.interactable;
                        bool ok = got == "AiButton" && scan && marks.SequenceEqual(want) && keep && same && off;
                        ck.Expect(ok, $"{day}일차 {label}: 누름 {got} · 스캔 {scan} · 빨간 칸 {Names(marks)} (기대 {Names(want)}) · 다시 펼침 {keep} · 정답 {Name(v.Correct)} · 배급 {s1.t - s0.t} / {s3.t - s2.t} · 처분 뒤 꺼짐 {off}");
                        table.AppendLine($"| {day} | {label} | {Fmt.ErrorText(kind)} | {Name(v.Correct)} | {Names(marks)} | 실수 +{s1.m - s0.m} 배급 +{s1.t - s0.t} / 실수 +{s3.m - s2.m} 배급 +{s3.t - s2.t} | {(ok ? "통과" : "실패")} |");
                    }
                }
            File.WriteAllText(Path.Combine(dir, "c277_kinds.txt"), table.ToString());

            // ── ③ 도장 · 검사 모드 · 매뉴얼 대조 · 서류 넘기기와 겹치지 않음 ──
            if (scene is null or "overlap")
            {
                Enter(argDay > 0 ? argDay : 13);
                yield return PutVisitor(AiVisitor(ErrorKind.IdDigitMismatch, "", _seed));
                yield return OpenPass();
                Canvas.ForceUpdateCanvases();
                var ai = Scr((RectTransform)_aiBtn.transform);
                foreach (var c in _cells.Where(c => c.Src == Source.TravelPass))
                    ck.Expect(!ai.Overlaps(Scr(c.Bg.rectTransform)), $"AI 버튼 {R(ai)} ↔ {Fmt.FieldName(c.Field)} 칸 {R(Scr(c.Bg.rectTransform))} 안 겹침");
                var stampText = _cells.First(c => c.Src == Source.TravelPass && c.Field == Field.Stamp).Bg.transform.Find("Value").GetComponent<Text>();
                var st = Scr(stampText.rectTransform); float half = stampText.preferredWidth * stampText.transform.lossyScale.x / 2f;
                ck.Expect(st.center.x + half < ai.xMin, $"도장 글자 오른쪽 끝 {st.center.x + half:0} < AI 버튼 왼쪽 {ai.xMin:0}");
                ck.Expect(!ai.Overlaps(Scr((RectTransform)_docView.Find("Close"))), "닫기 버튼과 안 겹침");
                var desk = Scr(_desk);
                ck.Expect(desk.Contains(ai.min) && desk.Contains(ai.max), $"서류 검토 칸 {R(desk)} 안에 있음");
                foreach (var b in new[] { _passBtn, _denyBtn, _killBtn, _reportBtn })
                    ck.Expect(!ai.Overlaps(Scr((RectTransform)b.transform)), $"{b.name} 버튼과 안 겹침");

                // 검사 모드: AI 표시가 있는 칸도 고르고 비교됨. AI 표시는 그대로
                ClickAt((RectTransform)_aiBtn.transform); yield return AiDone();
                SetInspect(true);
                FieldCell Cell(Source s, Field f) => _cells.First(c => c.Src == s && c.Field == f);
                string h1 = ClickAt(Cell(Source.TravelPass, Field.ResidentId).Bg.rectTransform);
                string h2 = ClickAt(Cell(Source.Database, Field.ResidentId).Bg.rectTransform);
                ck.Expect(h1 == "ResidentId" && h2 == "ResidentId" && _inspectLine.text == "불일치" && AiMarked().Contains(Field.ResidentId), $"검사 모드 주민번호 비교 \"{_inspectLine.text}\" · 빨간 표시 그대로 {Names(AiMarked())}");
                yield return ck.Shot("overlap_inspect");
                ClickAt((RectTransform)_aiBtn.transform);
                ck.Expect(Scanning && _inspect, "검사 모드를 켠 채 AI 버튼 눌림 · 검사 모드 그대로");
                yield return AiDone();
                // 매뉴얼 항목을 고른 채 (테이블을 덮는 투명 칸) AI 버튼
                _termTab = 1; RebuildTerminal();
                yield return null;
                PickRule(_ruleItems.First(r => r.Kinds.Contains(ErrorKind.IdDigitMismatch)));
                int notes = _logContent.childCount;
                string h3 = ClickAt((RectTransform)_aiBtn.transform);
                ck.Expect(h3 == "AiButton" && Scanning && _rulePick != null && _logContent.childCount == notes, $"매뉴얼 항목을 고른 채 AI 버튼 → {h3} · 항목 선택 그대로");
                yield return AiDone();
                yield return ck.Shot("overlap_rule");
                string h4 = ClickAt(Cell(Source.TravelPass, Field.Name).Bg.rectTransform);
                ck.Expect(h4 == "ContrastCatch" && _rulePick == null, $"통행증을 누르면 전처럼 대조됨 → {h4}");
                SetInspect(false);

                // 스캔 중에 다른 서류로 넘기기 · 닫기 · 다시 펼침
                ClickAt((RectTransform)_aiBtn.transform);
                yield return new WaitForSeconds(0.3f);
                bool mid = Scanning;
                CloseDoc(); OpenDoc(1);
                yield return new WaitForSeconds(AiScanTime + 0.3f);
                ck.Expect(mid && !Scanning && _aiBtn == null && _docView.Find("AiScan") == null && AiMarked().Count == 0, "스캔 중 닫고 다른 서류를 펼침 → 스캔 멈춤 · 버튼 없음 · 표시 없음");
                CloseDoc(); yield return null;
                yield return OpenPass();
                ck.Expect(_aiBtn != null && _aiBtn.interactable && AiMarked().Count == 0, "통행증을 다시 펼치면 버튼 다시 누를 수 있음");
                // 스캔 중 처분 → 다음 방문자
                ClickAt((RectTransform)_aiBtn.transform);
                yield return new WaitForSeconds(0.2f);
                Decide(V.Correct); StopForce();
                int was = _vi;
                Next();
                yield return new WaitForSeconds(AiScanTime + DropTime + 0.6f);
                ck.Expect(_vi == was + 1 && !Scanning && _aiFound == null, "스캔 중 처분하고 다음 방문자 → 앞 결과가 안 남음");
            }

            // ── ④ 날마다 저장 ──
            if (scene is null or "save")
            {
                Enter(12);
                for (int i = 0; i < 4; i++) if (_visitors[i].PassMissing) _visitors[i] = AiVisitor(ErrorKind.None, "", _seed + i);
                int total = _visitors.Count;
                IEnumerator Use(int times)
                {
                    yield return new WaitForSeconds(DropTime + DropStagger * 3 + 0.2f);
                    yield return OpenPass();
                    for (int i = 0; i < times; i++) { ClickAt((RectTransform)_aiBtn.transform); ClickAt((RectTransform)_aiBtn.transform); yield return AiDone(); } // 스캔 중 한 번 더 누른 것은 안 셈
                }
                void Rec(string when, SaveData s, int day, int presses, int used)
                {
                    var d = s?.Ai?.Get(day);
                    ck.Expect(d != null && d.Presses == presses && d.UsedVisitors == used && d.Visitors == _days[day - 1].VisitorCount, $"{when}: {s?.Ai} (기대 {day}일차 {presses} / {used} / {_days[day - 1].VisitorCount})");
                }
                void Pass1() { CloseDoc(); Decide(V.Correct); StopForce(); Next(); }
                StopTalk(); ShowVisitor();
                Rec("아직 안 씀", Snapshot(true), 12, 0, 0);
                yield return Use(3);
                Rec("1번째 방문자에게 3번", Snapshot(true), 12, 3, 1);
                Rec("자동 저장 파일", SaveData.Load(_savePath), 12, 3, 1);
                var all = _canvas.GetComponentsInChildren<Text>().Select(t => t.text ?? "").Where(t => t.Contains("AI")).ToList();
                ck.Expect(all.Count == 1 && all[0] == "AI", $"화면의 AI 글자는 버튼 하나: {string.Join(" | ", all)}");
                Pass1();
                yield return Use(1);
                Rec("2번째 방문자에게 1번", Snapshot(true), 12, 4, 2);
                Pass1(); Pass1(); // 3번째는 안 씀
                Rec("3번째는 안 쓰고 지나감", SaveData.Load(_savePath), 12, 4, 2);
                yield return Use(1);
                string where = ManualSave(1);
                Rec($"4번째에서 칸 1에 저장 ({where})", SaveData.Load(SlotPath(1)), 12, 5, 3);
                _ai = new AiUse(); // 다른 판을 하던 것처럼 비운 뒤 불러옴
                LoadFromSlot(LoadSlot(1));
                yield return null;
                Rec("칸 1 불러옴", Snapshot(true), 12, 5, 3);
                if (V.PassMissing) _visitors[_vi] = AiVisitor(ErrorKind.None, "", _seed + 3);
                StopTalk(); ShowVisitor();
                yield return Use(1);
                Rec("불러온 뒤 같은 4번째 방문자에게 또 1번", Snapshot(true), 12, 6, 3);
                for (float until = Time.time + 60f; _overlay == null && Time.time < until;) { if (!_decided) Decide(V.Correct); StopForce(); Next(); yield return null; }
                ck.Expect(!OverlayTexts().Contains("AI") && !_overlay.GetComponentsInChildren<Text>().Any(t => t.text.Contains("AI")), "12일차 정산 화면에 AI 기록 글자 없음");
                yield return ck.Shot("save_settlement");
                Press("Next");
                yield return null;
                Rec("13일차 하루 시작 자동 저장", SaveData.Load(_savePath), 12, 6, 3);
                Press("Start");
                yield return null;
                if (V.PassMissing) { _visitors[_vi] = AiVisitor(ErrorKind.None, "", _seed + 9); ShowVisitor(); }
                yield return Use(2);
                var f = SaveData.Load(_savePath);
                Rec("13일차 1번째 방문자에게 2번 (자동 저장 파일)", f, 13, 2, 1);
                Rec("12일차 기록 그대로", f, 12, 6, 3);
                ck.Expect(!f.InDay, "첫 방문자를 보는 중의 자동 저장은 원래대로 하루 시작 창");
                LoadGame(f);
                yield return null;
                Press("Start");
                yield return null;
                Rec("자동 저장을 이어 하고 근무 시작", Snapshot(true), 13, 2, 1);
                // AI 기록이 없는 예전 저장 파일
                string json = System.Text.RegularExpressions.Regex.Replace(Snapshot(true).ToJson(), ",\\s*\"Ai\"\\s*:\\s*\\{[\\s\\S]*\\}\\s*\\}$", "\n}");
                ck.Expect(!json.Contains("\"Ai\""), "예전 저장 모양 (Ai 칸 없음)");
                LoadGame(SaveData.FromJson(json));
                yield return null;
                Rec("예전 저장 파일을 불러옴", Snapshot(true), 13, 0, 0);
                ChooseDay(14);
                ck.Expect(_ai.Days.Count == 0, "일차를 새로 고르면 기록도 새로 시작");
                File.Copy(SlotPath(1), Path.Combine(dir, "save_sample.json"), true);
            }

            log.AppendLine($"끝: 실패 {ck.Fails} · {MinPx}px 미만 글자 {ck.Below}");
            yield return EndCheck(dir, "c277check_log.txt", log, HasArg("-stay"));
        }
    }
}
