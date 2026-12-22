using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProtocolSeoul.Game
{
    // 확인 실행 8: C239 버그 2개 + C234 남은 문제 (-c239check <폴더>)
    //   장면: db (DB 검사 모드에서 탁자 전체가 대상으로 뜸 — 고치기 전 재현 · 고친 뒤 주민등록 · 범죄 DB, 검색 결과 있음 · 없음, 서류 펼침 · 소품 상자 · 매뉴얼)
    //         temp (온도계 날 재검 대상 방문자 수 · 재검 → 정상 통과 · 그대로 거부 · 40.0 이상 사살 판정) · stamp (통행증 도장 글자 줄 바뀜)
    //   -scene 이름 으로 한 장면만, -day N 으로 그 일차, -visitor K 로 K번째 방문자, -seeds S 로 temp 방문자 수 표의 seed 수 (기본 40), -stay 로 창을 남김
    public partial class CheckpointGame
    {
        // 확인 실행 전용: 켜면 검사 모드를 켜도 대조 항목 선택이 안 풀림 (고치기 전 동작 재현). 게임에서는 늘 false
        static bool C239OldInspect;

        IEnumerator C239CheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var ck = new CheckLog(dir);
            var log = ck.Log;
            ck.ShotStyle(indent: "  ");
            string scene = ArgStr("-scene");
            int argDay = ArgInt("-day", 0), argVisitor = ArgInt("-visitor", 0);
            bool stay = HasArg("-stay");
            bool On(string s) => scene == null || scene == s;
            float settle = DropTime + DropStagger * 3 + 0.3f;
            void ShowAt(int k) { StopTalk(); _vi = Mathf.Clamp(k, 0, _visitors.Count - 1); ShowVisitor(); StopTalk(); }
            void Put(Visitor v) { StopTalk(); _visitors[_vi] = v; ShowVisitor(); StopTalk(); }
            IEnumerator OpenKind(Doc d)
            {
                if (DocOpen && _tab >= 0 && _docKinds[_tab] == d) yield break;
                if (DocOpen) { CloseDoc(); yield return null; }
                int i = _docKinds.IndexOf(d);
                if (i < 0) yield break;
                _smallDocs[i].GetComponentInChildren<Button>(true).onClick.Invoke();
                yield return new WaitForSeconds(ZoomTime + 0.15f);
            }
            // 칸 가운데 맨 위 UI (실제 클릭이 가는 곳). 칸 안이면 true
            bool TopIn(FieldCell cell, out string hitName)
            {
                hitName = "칸 없음";
                if (cell == null || cell.Bg == null) return false;
                Canvas.ForceUpdateCanvases();
                var r = cell.Bg.rectTransform;
                var pos = RectTransformUtility.WorldToScreenPoint(null, r.TransformPoint(r.rect.center));
                var hits = new List<RaycastResult>();
                EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = pos }, hits);
                if (hits.Count == 0) { hitName = "맞은 UI 없음"; return false; }
                var top = hits[0].gameObject;
                hitName = $"{top.transform.parent?.name}/{top.name}";
                return top.transform.IsChildOf(r);
            }
            FieldCell CellOf(Source s, Field f) => _cells.FirstOrDefault(c => c.Src == s && c.Field == f && c.Bg != null && c.Bg.gameObject.activeInHierarchy);
            // 서류 검토 영역(탁자) 넓이의 40% 넘게 덮는 검사 칸 · 탁자 위 노란 대조 칸
            string BigCells()
            {
                Canvas.ForceUpdateCanvases();
                var desk = Scr(_desk); float area = desk.width * desk.height;
                var big = AllCells.Where(c => c?.Bg != null && c.Bg.gameObject.activeInHierarchy).Select(c => (c, r: Scr(c.Bg.rectTransform))).Where(x => x.r.width * x.r.height > area * 0.4f).Select(x => $"{x.c.Src}/{x.c.Field} {R(x.r)}").ToList();
                return big.Count == 0 ? "" : string.Join(" | ", big);
            }
            bool CatchOn() => _contrastCatch != null && _contrastCatch.gameObject.activeInHierarchy;

            yield return null; yield return null;
            log.AppendLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] C239 확인 · seed {_seed} / 화면 {Screen.width}x{Screen.height} / 글자 기준 {MinPx}px / 소리 {AudioListener.volume:0.00} (끔 {GameSettings.Mute})");

            // ① DB 검사 모드: 탁자 전체가 대상으로 뜸
            if (On("db"))
            {
                log.AppendLine("── ① DB 검사 모드 (매뉴얼 항목을 고른 채 DB 탭 → 검사 모드 켬 → 통행증 펼쳐 이름 칸 클릭 자리 확인)");
                // 한 장면: tab 0 주민등록 · 2 범죄. old = 고치기 전 동작
                IEnumerator Scene(string tag, int tab, bool old, bool shot)
                {
                    C239OldInspect = old;
                    SetInspect(false); ClearRulePick(); if (DocOpen) { CloseDoc(); yield return null; }
                    _termTab = 1; RebuildTerminal(); yield return null;
                    string rule = _ruleItems.Count > 0 ? _ruleItems[0].Name : "(없음)";
                    if (_ruleItems.Count > 0) PickRule(_ruleItems[0]);
                    _termTab = tab; RebuildTerminal(); yield return null;
                    bool catchBefore = CatchOn();
                    SetInspect(true); yield return null;
                    yield return OpenKind(Doc.Pass);
                    var cell = CellOf(Source.TravelPass, Field.Name);
                    bool inCell = TopIn(cell, out string hit);
                    var db = CellOf(Source.Database, Field.Name);
                    bool dbIn = db == null || TopIn(db, out _);
                    string big = BigCells();
                    if (shot) yield return ck.Shot(tag);
                    log.AppendLine($"  [{tag}] {(old ? "고치기 전 동작" : "고친 뒤")} {Day.DayLabel} {_vi + 1}번째 {Who(V)} DB {(Record != null ? "있음" : "없음")} · 탭 {(tab == 0 ? "주민등록 DB" : "범죄 DB")} · 고른 매뉴얼 항목 \"{rule}\" · 대조 칸(탁자 전체 노랑) 검사 모드 전 {catchBefore} → 검사 모드 뒤 {CatchOn()} · 통행증 이름 칸 클릭 자리 {hit} (칸 안 {inCell}) · DB 이름 칸 {(db == null ? "없음" : dbIn ? "눌림" : "가림")} · 탁자 40% 넘는 칸 {(big == "" ? "0" : big)}");
                    if (!old) ck.Expect(!CatchOn() && inCell && dbIn && big == "", $"{tag} 검사 모드에서 탁자 전체 칸 없음 · 서류 칸 · DB 칸만 눌림");
                    else log.AppendLine($"  재현 {(CatchOn() && !inCell ? "됨" : "안 됨")} — 대조 칸이 탁자 전체를 덮고 서류 칸 클릭을 가로챔");
                    SetInspect(false); ClearRulePick(); CloseDoc();
                    C239OldInspect = false;
                }
                var days = argDay >= 1 ? new[] { argDay } : new[] { 4, 9 };
                bool first = true;
                foreach (int d in days)
                {
                    Enter(d); StopTalk();
                    int found = argVisitor >= 1 ? argVisitor - 1 : _visitors.FindIndex(v => !IsStory(v) && !v.PassMissing && _db.FindByName(v.Pass.Name) != null);
                    ShowAt(Mathf.Max(0, found));
                    yield return new WaitForSeconds(settle);
                    if (first) { yield return Scene($"before_db_day{d}", 0, true, true); if (CrimeTabDay) yield return Scene($"before_crimedb_day{d}", 2, true, true); first = false; }
                    yield return Scene($"after_db_day{d}_found", 0, false, true);
                    if (CrimeTabDay) yield return Scene($"after_crimedb_day{d}_found", 2, false, true);
                    // 검색 결과 없음 (DB에 없는 사람)
                    var none = MakeVisitor(ErrorKind.NotInDatabase, _seed, v => !v.PassMissing && _db.FindByName(v.Pass.Name) == null);
                    if (none != null)
                    {
                        Put(none); yield return new WaitForSeconds(settle);
                        yield return Scene($"after_db_day{d}_none", 0, false, d == 9);
                        if (CrimeTabDay) yield return Scene($"after_crimedb_day{d}_none", 2, false, d == 9);
                    }
                    else log.AppendLine($"  {Fmt.DayName(d)} DB에 없는 방문자를 못 만듦");
                }
                // 다른 화면: 서류 펼침 · 소품 상자 · 매뉴얼 탭에서 검사 모드 (항목 고른 채)
                {
                    int d = argDay >= 8 ? argDay : 9;
                    Enter(d); StopTalk();
                    ShowAt(Mathf.Max(0, _visitors.FindIndex(v => !IsStory(v) && !v.PassMissing)));
                    yield return new WaitForSeconds(settle);
                    _termTab = 1; RebuildTerminal(); yield return null;
                    if (_ruleItems.Count > 0) PickRule(_ruleItems[0]);
                    SetInspect(true); yield return null;
                    log.AppendLine($"  [매뉴얼 탭] 항목 고른 채 검사 모드 → 대조 칸 {CatchOn()} · 탁자 40% 넘는 칸 {(BigCells() == "" ? "0" : BigCells())}");
                    ck.Expect(!CatchOn() && BigCells() == "", "매뉴얼 탭에서 검사 모드: 탁자 전체 칸 없음");
                    yield return ck.Shot("after_manual_inspect");
                    // 검사 모드 중 매뉴얼 항목 고르면 검사 모드가 꺼짐 (둘이 함께 켜지지 않음)
                    if (_ruleItems.Count > 0) PickRule(_ruleItems[0]);
                    log.AppendLine($"  [매뉴얼 탭] 검사 모드 중 항목 고름 → 검사 모드 {_inspect} · 대조 칸 {CatchOn()}");
                    ck.Expect(!_inspect && CatchOn(), "검사 모드 중 매뉴얼 항목 고름 → 검사 모드 꺼지고 대조 칸만");
                    ClearRulePick();
                    foreach (var kd in _docKinds.ToList())
                    {
                        _termTab = 1; RebuildTerminal(); yield return null;
                        if (_ruleItems.Count > 0) PickRule(_ruleItems[0]);
                        _termTab = 0; RebuildTerminal(); yield return null;
                        yield return OpenKind(kd);
                        SetInspect(true); yield return null;
                        var c = _cells.FirstOrDefault(x => IsDocSrc(x.Src) && x.Bg != null && x.Bg.gameObject.activeInHierarchy && x.Field != Field.Photo);
                        bool inC = TopIn(c, out string hit);
                        log.AppendLine($"  [서류 펼침 {DocName(kd)}] 대조 칸 {CatchOn()} · 첫 칸 {c?.Field} 클릭 자리 {hit} (칸 안 {inC}) · 탁자 40% 넘는 칸 {(BigCells() == "" ? "0" : BigCells())}");
                        ck.Expect(!CatchOn() && inC && BigCells() == "", $"{DocName(kd)} 펼침 + 검사 모드: 탁자 전체 칸 없음 · 서류 칸 눌림");
                        SetInspect(false); CloseDoc();
                    }
                    if (_boxArea.gameObject.activeSelf)
                    {
                        _termTab = 1; RebuildTerminal(); yield return null;
                        if (_ruleItems.Count > 0) PickRule(_ruleItems[0]);
                        OpenToolBox(); yield return null;
                        SetInspect(true); yield return null;
                        log.AppendLine($"  [소품 상자] 대조 칸 {CatchOn()} · 탁자 40% 넘는 칸 {(BigCells() == "" ? "0" : BigCells())}");
                        ck.Expect(!CatchOn() && BigCells() == "", "소품 상자 + 검사 모드: 탁자 전체 칸 없음");
                        yield return ck.Shot("after_toolbox_inspect");
                        SetInspect(false); CloseToolBox();
                    }
                    ClearRulePick();
                }
            }

            // ② 온도계 재검 대상 방문자
            if (On("temp"))
            {
                int seeds = ArgInt("-seeds", 40);
                var tdays = _days.Where(x => x.Thermometer).ToList();
                log.AppendLine($"── ② 온도계 재검 대상 (온도계 일차 {string.Join(", ", tdays.Select(x => x.Day + "일차"))}, seed {seeds}개 × 일차)");
                log.AppendLine($"  기준 (코드값 유지, Week2Temp): 통과 {Week2Temp.NormalMin / 10f:0.0}~{Week2Temp.NormalMax / 10f:0.0} · 재검(거부) {(Week2Temp.NormalMax + 1) / 10f:0.0}~{Week2Temp.FeverMax / 10f:0.0} · 사살 {Week2Temp.KillFrom / 10f:0.0} 이상 / 다시 잰 결과 비율 정상 {Week2Temp.FeverRecheckNormalRate} · 40.0 이상 {Week2Temp.FeverRecheckKillRate} · 그대로 {1 - Week2Temp.FeverRecheckNormalRate - Week2Temp.FeverRecheckKillRate:0.0}");
                int judgeBad = 0;
                foreach (var dc in tdays)
                {
                    int[] Count(bool off, int s)
                    {
                        VisitorGenerator.NoFeverFloor = off;
                        var list = new VisitorGenerator(_db, s * 31 + dc.Day) { Story = new Week2State() }.GenerateDay(dc);
                        VisitorGenerator.NoFeverFloor = false;
                        var fev = list.Where(v => v.Story == null && v.Cert != null && Rules.Fever(v.Cert.TempX10)).ToList();
                        if (!off)
                            foreach (var v in fev)
                            {
                                var want = Rules.TempNormal(v.BodyTempX10) ? Verdict.Pass : Rules.TempKill(v.BodyTempX10) ? Verdict.Kill : Verdict.Deny;
                                if (v.Correct != want) { judgeBad++; log.AppendLine($"    판정 다름 seed {s} {dc.Day}일차 {v.Pass.Name} 소견서 {Fmt.Temp(v.Cert.TempX10)} → 다시 잼 {Fmt.Temp(v.BodyTempX10)} 정답 {v.Correct} ({v.Reason}) 기대 {want}"); }
                            }
                        return new[]
                        {
                            fev.Count,
                            fev.Count(v => Rules.TempNormal(v.BodyTempX10)),
                            fev.Count(v => v.BodyTempX10 == v.Cert.TempX10),
                            fev.Count(v => Rules.TempKill(v.BodyTempX10)),
                            list.Count(v => v.Story == null && v.Cert != null && Rules.TempKill(v.Cert.TempX10)),
                        };
                    }
                    var before = Enumerable.Range(0, seeds).Select(s => Count(true, s)).ToList();
                    var after = Enumerable.Range(0, seeds).Select(s => Count(false, s)).ToList();
                    int zb = before.Count(x => x[0] == 0), za = after.Count(x => x[0] == 0);
                    log.AppendLine($"  {dc.Day}일차 ({dc.VisitorCount}명 · 오류 {dc.ErrorRate} · 오류 {dc.Rules.Count}종): 재검 대상 0명인 날 고치기 전 {zb}/{seeds} → 고친 뒤 {za}/{seeds} · 고친 뒤 하루 최소 {after.Min(x => x[0])} · 평균 {after.Average(x => x[0]):0.00}명 · 다시 잼 결과 합 정상 {after.Sum(x => x[1])} · 그대로 {after.Sum(x => x[2])} · 40.0 이상 {after.Sum(x => x[3])} · 소견서 40.0 이상(사살) 방문자 평균 {after.Average(x => x[4]):0.00}명 (0명인 날 {after.Count(x => x[4] == 0)}/{seeds})");
                    ck.Expect(za == 0, $"{dc.Day}일차 재검 대상 방문자 하루 1명 이상 (seed {seeds}개 모두)");
                    // 게임 seed 그날 방문자 목록
                    Enter(dc.Day); StopTalk();
                    var rows = _visitors.Select((v, i) => (v, i)).Where(x => x.v.Story == null && x.v.Cert != null && (Rules.Fever(x.v.Cert.TempX10) || Rules.TempKill(x.v.Cert.TempX10))).Select(x => $"{x.i + 1}번째 {Who(x.v)} 소견서 {Fmt.Temp(x.v.Cert.TempX10)} → 다시 잼 {Fmt.Temp(x.v.BodyTempX10)} 정답 {x.v.Correct}").ToList();
                    log.AppendLine($"    게임 seed {_seed} {dc.Day}일차 체온 이상 방문자 {rows.Count}명: {string.Join(" | ", rows)}");
                }
                ck.Expect(judgeBad == 0, $"재검 대상 정답 계산 (다시 잰 체온 정상 → 통과 · 그대로 → 거부 · 40.0 이상 → 사살) 다름 {judgeBad}건");

                // 실제 화면에서 온도계 → 판정: 정상 통과 · 그대로 거부 · 40.0 이상 사살
                int day = argDay >= 8 ? argDay : tdays.Count > 0 ? tdays[0].Day : 8;
                foreach (var (tag, want) in new[] { ("recheck_normal_pass", Verdict.Pass), ("recheck_same_deny", Verdict.Deny), ("recheck_kill", Verdict.Kill) })
                {
                    Enter(day); StopTalk();
                    Func<Visitor, bool> ok = want == Verdict.Pass ? (Func<Visitor, bool>)(v => Rules.TempNormal(v.BodyTempX10)) : want == Verdict.Deny ? (Func<Visitor, bool>)(v => v.BodyTempX10 == v.Cert.TempX10) : (Func<Visitor, bool>)(v => Rules.TempKill(v.BodyTempX10));
                    int k = argVisitor >= 1 ? argVisitor - 1 : _visitors.FindIndex(v => v.Story == null && v.Cert != null && Rules.Fever(v.Cert.TempX10) && ok(v));
                    if (k >= 0) ShowAt(k);
                    else
                    {
                        ShowAt(Mathf.Max(0, _visitors.FindIndex(v => v.Story == null)));
                        var mv = MakeVisitor(ErrorKind.TempFever, _seed, v => v.Cert != null && Rules.Fever(v.Cert.TempX10) && ok(v));
                        if (mv == null) { ck.Expect(false, $"{tag} 방문자를 못 만듦"); continue; }
                        Put(mv);
                    }
                    yield return new WaitForSeconds(settle);
                    OpenToolBox(); yield return null;
                    UseThermometer(); yield return null;
                    string reading = _thermoText != null ? _thermoText.text : "";
                    yield return ck.Shot(tag + "_thermo");
                    CloseToolBox();
                    int n0 = _ledger.Entries.Count;
                    if (want == Verdict.Kill) log.AppendLine($"    사살 버튼 누를 수 있음 {_killBtn.interactable}");
                    Decide(want); yield return null;
                    bool right = _ledger.Entries.Count > n0 && _ledger.Entries[_ledger.Entries.Count - 1].Correct;
                    yield return ck.Shot(tag + "_verdict");
                    log.AppendLine($"  [{tag}] {Day.DayLabel} {_vi + 1}번째 {Who(V)} 소견서 {Fmt.Temp(V.Cert.TempX10)} → 온도계 \"{reading.Replace("\n", " / ")}\" (다시 잼 {Fmt.Temp(V.BodyTempX10)}) · 정답 {V.Correct} ({V.Reason}) · 처리 {want} → 맞음 {right} · 띠 \"{_verdictText?.text}\"");
                    ck.Expect(V.Correct == want && right, $"{tag}: 처리 {want} = 정답");
                }
            }

            // ③ 통행증 도장 글자 (C234 남은 문제 "제1선별/소 확인")
            if (On("stamp"))
            {
                int day = argDay >= 1 ? argDay : 5;
                Enter(day); StopTalk();
                ShowAt(argVisitor >= 1 ? argVisitor - 1 : Mathf.Max(0, _visitors.FindIndex(v => !IsStory(v) && !v.PassMissing && v.Pass.Stamp == Rules.GenuineStamp)));
                yield return new WaitForSeconds(settle);
                yield return OpenKind(Doc.Pass);
                Canvas.ForceUpdateCanvases();
                var sc = CellOf(Source.TravelPass, Field.Stamp);
                var tx = sc?.Bg.transform.Find("Value")?.GetComponent<Text>();
                yield return ck.Shot("stamp_pass");
                if (tx != null)
                {
                    var lines = tx.cachedTextGenerator.lines;
                    var parts = new List<string>();
                    for (int i = 0; i < lines.Count; i++)
                    {
                        int s0 = lines[i].startCharIdx, s1 = i + 1 < lines.Count ? lines[i + 1].startCharIdx : tx.text.Length;
                        parts.Add(tx.text.Substring(s0, Mathf.Max(0, Mathf.Min(s1, tx.text.Length) - s0)).Trim());
                    }
                    bool wordOk = parts.All(p => p.Length == 0 || V.Pass.Stamp.Split(' ').Contains(p) || p == V.Pass.Stamp);
                    log.AppendLine($"  {Day.DayLabel} {_vi + 1}번째 {Who(V)} 도장 \"{V.Pass.Stamp}\" → 화면 줄 {lines.Count}개: {string.Join(" / ", parts.Select(p => $"\"{p}\""))} · {Px(tx)}px");
                    ck.Expect(wordOk && Px(tx) >= MinPx, "도장 글자 한 줄 또는 낱말 단위 줄 바뀜 · 20px 이상");
                    ck.Expect(Inspector.Value(V, Record, Source.TravelPass, Field.Stamp) == V.Pass.Stamp, "검사 모드 비교 값은 도장 글자 그대로");
                }
                else ck.Expect(false, "통행증 도장 칸 없음");
                ck.Fonts("펼친 통행증", _docView);
                CloseDoc();
            }

            log.AppendLine($"실패 {ck.Fails}건 · 글자 {MinPx}px 미만 {ck.Below}개");
            yield return EndCheck(dir, "c239check.txt", log, stay);
        }
    }
}
