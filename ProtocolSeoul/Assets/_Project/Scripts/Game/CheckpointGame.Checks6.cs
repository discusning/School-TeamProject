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
    // 확인 실행 6: C235 사용자 플레이 지적 7건 (-c235check <폴더>)
    //   장면: date (위쪽 날짜 칸 ↔ 서류 날짜 일치 · 불일치) · hint ("클릭" 글 0) · speech (첫마디 말풍선 사라짐) · permit (입성 사유서 크기 · 비율)
    //         keep (서류를 펼쳐도 탁자 서류 그대로) · text (기획 밖 부가 설명 삭제 · DB · 범죄 DB · 정산) · manual (매뉴얼 표 갈색 칸 0)
    //   -scene 이름 으로 한 장면만, -day N 으로 그 일차, -visitor K 로 K번째 방문자 (date · speech · permit · keep), -stay 로 창을 남김
    public partial class CheckpointGame
    {
        IEnumerator C235CheckRun(string dir)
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
            int Day0(int def) => argDay >= 1 && argDay <= _days.Count ? argDay : def;
            void ShowAt(int k) { StopTalk(); _vi = Mathf.Clamp(k, 0, _visitors.Count - 1); ShowVisitor(); StopTalk(); }
            void Put(Visitor v) { StopTalk(); _visitors[_vi] = v; ShowVisitor(); StopTalk(); }
            // -visitor K 가 있으면 그 사람, 없으면 want에 맞는 첫 일반 방문자
            int Pick(Func<Visitor, bool> want)
            {
                if (argVisitor >= 1 && argVisitor <= _visitors.Count) return argVisitor - 1;
                int k = _visitors.FindIndex(v => !IsStory(v) && want(v));
                return k >= 0 ? k : Mathf.Max(0, _visitors.FindIndex(v => !IsStory(v)));
            }
            IEnumerator OpenKind(Doc d)
            {
                if (DocOpen && _tab >= 0 && _docKinds[_tab] == d) yield break;
                if (DocOpen) { CloseDoc(); yield return null; }
                int i = _docKinds.IndexOf(d);
                if (i < 0) yield break;
                _smallDocs[i].GetComponentInChildren<Button>(true).onClick.Invoke();
                yield return new WaitForSeconds(ZoomTime + 0.15f);
            }
            // 칸 가운데를 실제로 누름 (그 자리 맨 위 UI). 그 UI가 칸 안인지 돌려줌
            bool Click(FieldCell cell, out string hitName)
            {
                hitName = "칸 없음";
                if (cell == null || cell.Bg == null) return false;
                Canvas.ForceUpdateCanvases();
                var r = cell.Bg.rectTransform;
                var pos = RectTransformUtility.WorldToScreenPoint(null, r.TransformPoint(r.rect.center));
                var ped = new PointerEventData(EventSystem.current) { position = pos };
                var hits = new List<RaycastResult>();
                EventSystem.current.RaycastAll(ped, hits);
                if (hits.Count == 0) { hitName = "맞은 UI 없음"; return false; }
                var top = hits[0].gameObject;
                hitName = $"{top.transform.parent?.name}/{top.name}";
                ExecuteEvents.ExecuteHierarchy(top, ped, ExecuteEvents.pointerClickHandler);
                return top.transform.IsChildOf(r);
            }
            FieldCell CellOf(Source s, Field f) => _cells.FirstOrDefault(c => c.Src == s && c.Field == f);
            List<Text> Shown() => _canvas.GetComponentsInChildren<Text>().Where(t => !string.IsNullOrEmpty(t.text)).ToList();

            yield return null; yield return null;
            log.AppendLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] C235 사용자 플레이 지적 확인 · seed {_seed} / 화면 {Screen.width}x{Screen.height} / 글자 기준 {MinPx}px / 소리 {AudioListener.volume:0.00} (끔 {GameSettings.Mute})");

            // ① 위쪽 날짜 칸 ↔ 서류 날짜 (검사 모드)
            if (On("date"))
            {
                int day = Day0(9);
                Enter(day); StopTalk();
                log.AppendLine($"── ① 날짜 대조 ({Day.DayLabel}) 오늘 {Fmt.Date(Day.Today)}");
                IEnumerator Pair(string tag, Doc doc, Source src, Field f, bool todayFirst, bool wantSame)
                {
                    yield return new WaitForSeconds(settle);
                    SetInspect(true);
                    yield return OpenKind(doc);
                    var docCell = CellOf(src, f);
                    string dv = Inspector.Value(V, Record, src, f);
                    bool okA, okB; string ha, hb;
                    if (todayFirst) { okA = Click(_todayCell, out ha); yield return null; okB = Click(docCell, out hb); }
                    else { okA = Click(docCell, out ha); yield return null; okB = Click(_todayCell, out hb); }
                    yield return null;
                    string line = _inspectLine.text;
                    string got = line.Contains("불일치") ? "불일치" : line.Contains("일치") ? "일치" : line.Contains("관련 없음") ? "관련 없음" : "표시 없음";
                    yield return ck.Shot(tag);
                    log.AppendLine($"  [{tag}] {_vi + 1}번째 {Who(V)} {Fmt.FieldName(f)} \"{dv}\" ↔ 오늘 날짜 \"{Fmt.Date(Day.Today)}\" ({(todayFirst ? "날짜 칸 먼저" : "서류 먼저")}) · 누른 UI {ha} / {hb} → 안내 줄 \"{line}\" · 날짜 칸 색 {_todayCell.Bg.color}");
                    ck.Expect(okA && okB, $"{tag} 날짜 칸 · 서류 칸 모두 다른 UI에 안 덮이고 눌림");
                    ck.Expect(got == (wantSame ? "일치" : "불일치") && (dv == Fmt.Date(Day.Today)) == wantSame, $"{tag} 기대 {(wantSame ? "일치" : "불일치")} / 표시 {got}");
                    SetInspect(false);
                    CloseDoc();
                }
                // 통행증 발급일: 일치 (오늘 발급) · 불일치 (발급일이 오늘이 아님)
                ShowAt(Pick(v => !v.PassMissing && v.Pass.IssueDate == Day.Today));
                yield return Pair("date_pass_match", Doc.Pass, Source.TravelPass, Field.IssueDate, true, V.Pass.IssueDate == Day.Today);
                var bad = MakeVisitor(ErrorKind.PassDateWrong, _seed, v => !v.PassMissing && v.Pass.IssueDate != Day.Today);
                if (bad != null) { Put(bad); yield return Pair("date_pass_mismatch", Doc.Pass, Source.TravelPass, Field.IssueDate, true, false); }
                else ck.Expect(false, "발급일이 오늘이 아닌 방문자를 못 만듦");
                // 검역 소견서 검사일 (6일차~): 일치 · 불일치, 서류 먼저 누르는 순서도
                if (Day.HasCert)
                {
                    int k = _visitors.FindIndex(v => !IsStory(v) && v.Cert != null && v.Cert.TestDate == Day.Today);
                    if (k >= 0) { ShowAt(k); yield return Pair("date_cert_match", Doc.Cert, Source.Quarantine, Field.TestDate, false, true); }
                    var badC = MakeVisitor(ErrorKind.CertNotToday, _seed, v => v.Cert != null && v.Cert.TestDate != Day.Today);
                    if (badC != null) { Put(badC); yield return Pair("date_cert_mismatch", Doc.Cert, Source.Quarantine, Field.TestDate, false, false); }
                    else log.AppendLine("  검사일이 오늘이 아닌 방문자를 못 만듦 (그날 규칙에 없음)");
                }
                // 날짜 칸 ↔ 날짜 아닌 칸은 관련 없음
                var u = Inspector.Compare(V, Record, Source.TopDate, Field.Today, Source.TravelPass, Field.Name, Day.Today);
                ck.Expect(u == CompareResult.Unrelated, $"날짜 칸 ↔ 통행증 이름 = {u} (관련 없음)");
                ck.Fonts("위쪽 날짜 칸", _header.transform.parent);
            }

            // ② "클릭" 글 0 (1~10일차 첫 일반 방문자 화면 + 서류 펼침 + 소품 상자 + 검사 모드 · 매뉴얼 항목 고름)
            if (On("hint"))
            {
                log.AppendLine("── ② 화면 글 \"클릭\"");
                int total = 0;
                var days = argDay >= 1 ? new[] { argDay } : Enumerable.Range(1, _days.Count).ToArray();
                foreach (int d in days)
                {
                    Enter(d); StopTalk();
                    ShowAt(Pick(v => true));
                    yield return new WaitForSeconds(settle);
                    var found = new List<string>();
                    void Scan(string where) { foreach (var t in Shown().Where(t => t.text.Contains("클릭"))) found.Add($"{where}:{t.transform.parent.name}/{t.name} \"{t.text.Replace("\n", " / ")}\""); }
                    Scan("탁자");
                    if (d == 3 || d == 8) yield return ck.Shot($"hint_day{d}_desk");
                    foreach (var kd in _docKinds.ToList()) { yield return OpenKind(kd); Scan("펼침 " + DocName(kd)); }
                    CloseDoc();
                    if (_boxArea.gameObject.activeSelf) { OpenToolBox(); yield return null; Scan("소품 상자"); if (d == 8) yield return ck.Shot($"hint_day{d}_toolbox"); CloseToolBox(); }
                    SetInspect(true); Scan("검사 모드"); SetInspect(false);
                    _termTab = 1; RebuildTerminal(); yield return null;
                    if (_ruleItems.Count > 0) { SetInspect(true); PickRule(_ruleItems[0]); yield return null; Scan("매뉴얼 항목 고름"); if (d == 8) yield return ck.Shot($"hint_day{d}_rulepick"); SetInspect(false); }
                    total += found.Count;
                    log.AppendLine($"  {Fmt.DayName(d)}: \"클릭\" 글 {found.Count}개{(found.Count > 0 ? " — " + string.Join(" | ", found) : "")}");
                }
                ck.Expect(total == 0, $"화면 글 \"클릭\" {total}개 (0이어야)");
            }

            // ③ 검문소 방문자 첫마디 말풍선: 몇 초 뒤 사라짐, 대화 로그에는 남음
            if (On("speech"))
            {
                int day = Day0(3);
                Enter(day); StopTalk();
                ShowAt(Pick(v => true));
                string line = V.Line;
                float hold = SpeechHold(line), t0 = Time.time;
                log.AppendLine($"── ③ 첫마디 말풍선 ({Day.DayLabel} {_vi + 1}번째 {Who(V)}) \"{line}\" {line.Length}자 → {hold:0.0}초 뒤 사라짐 (글자당 {SpeechPerChar}초, {SpeechMin}~{SpeechMax}초 × 말풍선 속도 {GameSettings.TalkScale})");
                yield return new WaitForSeconds(0.5f);
                bool shown = _bubble.activeInHierarchy && _speech.text == line;
                yield return ck.Shot("speech_0.5s");
                while (Time.time < t0 + hold - 0.4f) yield return null;
                bool still = _bubble.activeInHierarchy;
                while (Time.time < t0 + hold + 0.4f) yield return null;
                bool gone = !_bubble.activeInHierarchy;
                yield return ck.Shot("speech_after");
                bool inLog = _logContent.GetComponentsInChildren<Text>(true).Any(t => t.text == line);
                SetLog(true); yield return null;
                yield return ck.Shot("speech_after_log");
                SetLog(false);
                log.AppendLine($"  0.5초 보임 {shown} · {hold - 0.4f:0.0}초 보임 {still} · {hold + 0.4f:0.0}초 사라짐 {gone} · 대화 로그에 남음 {inLog}");
                ck.Expect(shown && still && gone && inLog, "첫마디는 대사 길이만큼 보이고 사라짐 · 대화 로그에는 남음");
                // 판정(정답) 뒤 띠를 내려도 사라진 말풍선이 다시 안 뜸
                SetBand(false);
                ck.Expect(!_bubble.activeInHierarchy, "사라진 뒤 판정 띠를 내려도 말풍선 다시 안 뜸");
                // 다음 방문자가 오면 다시 보임
                ShowAt(_vi + 1 < _visitors.Count ? _vi + 1 : 0);
                ck.Expect(_bubble.activeInHierarchy, "다음 방문자 첫마디 다시 보임");
            }

            // ④ 입성 사유서 크기 · ⑤ 서류를 펼쳐도 탁자 서류 그대로
            if (On("permit") || On("keep"))
            {
                int day = Day0(6);
                Enter(day); StopTalk();
                int k = argVisitor >= 1 ? argVisitor - 1 : -1;
                if (k < 0)
                    for (int i = 0; i < _visitors.Count && k < 0; i++)
                    {
                        if (IsStory(_visitors[i])) continue;
                        ShowAt(i);
                        if (_docKinds.Contains(Doc.Permit) && (!Day.HasCert || _docKinds.Contains(Doc.Cert))) k = i;
                    }
                ShowAt(Mathf.Max(0, k));
                yield return new WaitForSeconds(settle);
                log.AppendLine($"── ④⑤ 서류 ({Day.DayLabel} {_vi + 1}번째 {Who(V)}) [{string.Join(", ", _docKinds.Select(DocName))}]");
                RectTransform Card(Doc d) { int i = _docKinds.IndexOf(d); if (i < 0) return null; var c = _smallDocs[i].GetComponentsInChildren<RectTransform>(true).FirstOrDefault(r => r.name == "Card"); return c != null ? (RectTransform)c.Find("Fit") : _smallDocs[i]; } // Ui.Fit: Card(자리) 안 Fit = 실제 그림 칸
                string Sz(RectTransform r) { if (r == null) return "없음"; var s = Scr(r); return $"{s.width:0}×{s.height:0} (가로/세로 {s.width / Mathf.Max(1f, s.height):0.00})"; }
                if (On("permit"))
                {
                    var pc = Card(Doc.Permit);
                    log.AppendLine($"  탁자 위: 통행증 {Sz(Card(Doc.Pass))} · 소견서 {Sz(Card(Doc.Cert))} · 입성 사유서 {Sz(pc)}");
                    yield return ck.Shot("permit_desk");
                    ck.Fonts("탁자 위 작은 서류", _tray);
                    yield return OpenKind(Doc.Permit);
                    var oc = (RectTransform)_docContent.GetComponentsInChildren<RectTransform>(true).FirstOrDefault(r => r.name == "Card")?.Find("Fit");
                    yield return ck.Shot("permit_open");
                    ck.Fonts("펼친 입성 사유서", _docView);
                    CloseDoc();
                    if (pc != null && oc != null)
                    {
                        Rect a = Scr(pc), b = Scr(oc);
                        float ra = a.width / a.height, rb = b.width / b.height;
                        var cc = Card(Doc.Cert);
                        float certArea = cc != null ? Scr(cc).width * Scr(cc).height : float.MaxValue, permitArea = a.width * a.height;
                        log.AppendLine($"  펼친 사유서 {Sz(oc)} · 탁자 사유서 비율 {ra:0.00} = 펼친 비율 {rb:0.00} · 넓이 사유서 {permitArea:0} / 소견서 {certArea:0}");
                        ck.Expect(Mathf.Abs(ra - rb) < 0.03f, "탁자 위 입성 사유서 = 펼친 사유서와 같은 비율");
                        ck.Expect(permitArea <= certArea * 1.05f, "탁자 위 입성 사유서가 소견서보다 크지 않음");
                    }
                    else ck.Expect(false, "입성 사유서 칸 없음");
                }
                if (On("keep"))
                {
                    foreach (var kd in _docKinds.ToList())
                    {
                        yield return OpenKind(kd);
                        int vis = _smallDocs.Count(s => s != null && s.gameObject.activeInHierarchy);
                        yield return ck.Shot($"keep_open_{GrabKey(kd)}");
                        log.AppendLine($"  {DocName(kd)} 펼침: 탁자 서류 보임 {vis}/{_smallDocs.Count} · 자리 {string.Join(", ", _smallDocs.Select(s => R(Scr(s))))}");
                        ck.Expect(vis == _smallDocs.Count, $"{DocName(kd)} 펼친 동안 탁자 서류 {_smallDocs.Count}장 모두 원래 자리에 보임");
                    }
                    CloseDoc();
                }
            }

            // ⑥ 기획 밖 부가 설명 삭제 (주민등록 DB · 범죄 DB · 정산)
            if (On("text"))
            {
                int day = Day0(9);
                Enter(day); StopTalk();
                int k2 = _visitors.FindIndex(v => !IsStory(v) && !v.PassMissing && _db.FindByName(v.Pass.Name) != null);
                ShowAt(argVisitor >= 1 ? argVisitor - 1 : Mathf.Max(0, k2));
                yield return new WaitForSeconds(settle);
                log.AppendLine($"── ⑥ 부가 설명 ({Day.DayLabel} {_vi + 1}번째 {Who(V)}, DB {(Record != null ? "있음" : "없음")})");
                string[] gone = { "멸망 전 서버", "사진은 등록 당시", "죄명 (연도)", "배드엔딩", "기획 확정 전", "임시입니다", "테이블 클릭", "다시 검사)" };
                int bad = 0;
                void Scan(string where)
                {
                    foreach (var t in Shown().Where(t => gone.Any(g => t.text.Contains(g)))) { bad++; log.AppendLine($"    남음 [{where}] {t.transform.parent.name}/{t.name} \"{t.text.Replace("\n", " / ")}\""); }
                }
                _termTab = 0; RebuildTerminal(); yield return null;
                Scan("주민등록 DB"); yield return ck.Shot("text_db");
                ck.Fonts("주민등록 DB", _termContent);
                if (CrimeTabDay)
                {
                    _termTab = 2; RebuildTerminal(); yield return null;
                    Scan("범죄 DB"); yield return ck.Shot("text_crimedb");
                    ck.Fonts("범죄 DB", _termContent);
                    log.AppendLine($"  범죄 DB 규칙 줄 (2주차 원문 261130 9일차 문장, 남김): \"{_termContent.GetComponentsInChildren<Text>().FirstOrDefault(t => t.name == "Rule")?.text.Replace("\n", " / ")}\"");
                }
                ShowSettlement(); yield return null;
                Scan("정산"); yield return ck.Shot("text_settlement");
                ck.Fonts("정산", _overlay);
                log.AppendLine($"  정산 안내 줄: \"{_overlay.GetComponentsInChildren<Text>().FirstOrDefault(t => t.name == "Note")?.text}\"");
                CloseOverlay();
                ck.Expect(bad == 0, $"지운 글 남은 것 {bad}개");
            }

            // ⑦ 매뉴얼 표 갈색 칸 0
            if (On("manual"))
            {
                int day = Day0(9);
                Enter(day); StopTalk();
                ShowAt(Pick(v => true));
                yield return new WaitForSeconds(settle);
                _termTab = 1; RebuildTerminal(); yield return null;
                var boxes = _termContent.GetComponentsInChildren<Image>(true).Where(im => im.name.EndsWith("Box") && im.transform.parent.name.StartsWith("Row")).ToList();
                int brown = boxes.Count(im => im.color == ManualNewCell);
                var colors = boxes.Select(im => im.color).Distinct().ToList();
                log.AppendLine($"── ⑦ 매뉴얼 표 ({Day.DayLabel}) 칸 {boxes.Count}개 · 갈색 {brown}개 · 칸 색 {colors.Count}종 ({string.Join(", ", colors)}) · 그날 추가 줄 {NewManualRows().Count}개 (맨 위)");
                yield return ck.Shot("manual_table");
                ck.Fonts("규칙 및 매뉴얼", _termContent);
                ck.Expect(brown == 0, $"매뉴얼 표 갈색 칸 {brown}개 (0이어야)");
            }

            log.AppendLine($"실패 {ck.Fails}건 · 글자 {MinPx}px 미만 {ck.Below}개");
            yield return EndCheck(dir, "c235check.txt", log, stay);
        }
    }
}
