using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace ProtocolSeoul.Game
{
    // 확인 실행 3: 4차 회의 버그 · 화면 · 규칙 · 대조 · 메뉴 · 설정 · 저장 칸 · 일차 분배 · UI 재배치 · 매뉴얼 표 (C218에서 옮김)
    public partial class CheckpointGame
    {
        // ───────────── C188 4차 회의 261201 버그 확인 (-judgecheck <폴더>) ─────────────
        // 전체 (-day 없음): ① 9 · 10일차 일반 방문자마다 정답과 다른 처분 → 오판 (실수 +1 · 오답 띠), 정답 처분 → 실수 그대로 (버그 5 "10일차 문제없는 방문자 거부해도 통과")
        //                  ② 9 · 10일차 seed 50개: 범죄 이력 방문자 수 (버그 1) · 10일차 정밀 검역 소견서 수 (버그 6)
        //                  ③ 6일차 (C207, 전에는 5일차) 정상 · 도장 없음 방문자: 작은 통행증 · 펼친 통행증 · 펼친 소견서 도장 이미지 유무 + 캡처 + 글자 크기 목록 (버그 2, X23 기준 20px)
        // 한 장면만 (E9): -day N [-visitor K] [-stay] → N일차 (K번째 방문자만) ① 표 + 그 방문자 서류 캡처. -stay면 끄지 않음
        //                  ④ -day 11~15 (C276, CertCases): 서울 · 서울지역 외 × 간이 · 정밀 · 심층 × 정상 · 없음 · 이름 다름 · 날짜 다름 · 도장 모양 다름 · 도장 없음(C293). -region seoul|outer · -case ok|missing|name|date|shape|nostamp · -doc cert|detail|deep 로 좁힘
        IEnumerator JudgeCheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var ck = new CheckLog(dir);
            var log = ck.Log;
            int cutAll = 0;
            ck.ShotStyle(wait: 0.4f, indent: "  ");
            void Fonts(string scene, Transform root)
            {
                Canvas.ForceUpdateCanvases();
                var texts = root.GetComponentsInChildren<Text>().Where(t => !string.IsNullOrEmpty(t.text)).ToList();
                int low = texts.Count(t => Px(t) < MinPx);
                ck.Below += low;
                int cut = texts.Count(Cut);
                cutAll += cut;
                log.AppendLine($"  글자 크기 [{scene}] {texts.Count}개, {MinPx}px 미만 {low}개, 잘림 {cut}개");
                foreach (var t in texts) log.AppendLine($"    {(Px(t) < MinPx ? "미만 " : "")}{(Cut(t) ? "잘림 " : "")}{t.transform.parent.name}/{t.name} {Px(t)}px \"{t.text.Replace("\n", " / ")}\"");
            }
            // C201: 칸 밖 넘침 = 줄인 크기로 다시 잰 글자 높이가 칸 높이보다 큼 (자동 맞춤 글자만, DbTabCheckRun의 Cut과 같은 식)
            static bool Cut(Text t)
            {
                if (!t.resizeTextForBestFit) return false;
                var r = t.rectTransform.rect;
                var set = t.GetGenerationSettings(r.size);
                set.resizeTextForBestFit = false;
                float scale = t.pixelsPerUnit > 0 ? t.pixelsPerUnit : 1f;
                set.fontSize = t.cachedTextGenerator.fontSizeUsedForBestFit > 0 ? Mathf.RoundToInt(t.cachedTextGenerator.fontSizeUsedForBestFit / scale) : t.fontSize;
                return t.cachedTextGeneratorForLayout.GetPreferredHeight(t.text, set) / scale > r.height + 0.5f; // C201: 0.5px만 봐줌 (2px 봐주면 (준비 중) 한 줄이 통째로 안 보여도 안 잡힘)
            }
            bool HasStampArt(Transform root) => root != null && root.GetComponentsInChildren<RectTransform>().Any(r => r.name == "StampArt");
            int argDay = ArgInt("-day", 0), argVisitor = ArgInt("-visitor", 0);
            bool stay = HasArg("-stay");
            yield return null;
            log.AppendLine($"[{DateTime.Now:HH:mm:ss}] seed {_seed} / 화면 {Screen.width}x{Screen.height} / 일차 {_days.Count}개");

            // ── ① 오판 처리 ──
            var table = new StringBuilder();
            // C204: 범죄 이력 방문자 한 명에게 거부 · 통과 · 사살을 차례로 누름. 정답 처분 → 실수 그대로 · 띠 없음, 다른 처분 → 실수 +1 · 오답 띠
            //   기대 정답 (지금 규칙 Rules.cs): 폭력 범죄 이력 = 사살, 폭력 아닌 범죄 이력 = 거부
            void CrimeTriple(int d, int i, Visitor v, string who)
            {
                var expect = v.Violent ? Verdict.Kill : Verdict.Deny;
                var parts = new List<string>();
                bool all = v.Correct == expect;
                foreach (var press in new[] { Verdict.Deny, Verdict.Pass, Verdict.Kill })
                {
                    StopTalk(); _vi = i; ShowVisitor();
                    int c0 = _ledger.Mistakes;
                    Decide(press);
                    StopForce();
                    bool right = _ledger.Entries.Last().Correct;
                    bool bandOn = _verdictBand.gameObject.activeInHierarchy && _verdictText.text.Contains("경고");
                    bool ok = press == expect ? right && _ledger.Mistakes == c0 && !_verdictBand.gameObject.activeInHierarchy
                                              : !right && _ledger.Mistakes == c0 + 1 && bandOn;
                    all &= ok;
                    parts.Add($"{Name(press)} → {(right ? "맞음" : "오판")} (실수 {c0}→{_ledger.Mistakes})");
                    table.AppendLine($"| {d} | {who} {(v.Violent ? "폭력 범죄 이력" : "폭력 아닌 범죄 이력")} | {v.Planted} | {Name(v.Correct)} | {Name(press)} 누름 | {(right ? "맞음" : "오판")} · 실수 {c0}→{_ledger.Mistakes} | {(ok ? "통과" : "실패")} |");
                }
                if (!all) ck.Fails++;
                log.AppendLine($"  {(v.Violent ? "폭력 범죄 이력" : "폭력 아닌 범죄 이력")} {who} DB \"{Record?.CriminalRecord ?? v.Pass.CriminalRecord}\" 정답 {Name(v.Correct)}: {string.Join(" / ", parts)} → {(all ? "통과" : "실패")}");
            }
            table.AppendLine("| 일차 | 방문자 | 심은 오류 | 정답 | 틀린 처분 → 실수 +1 · 오답 띠 | 맞는 처분 → 실수 그대로 | 결과 |");
            table.AppendLine("|:-:|---|---|:-:|---|---|:-:|");
            int[] days = argDay >= 1 && argDay <= _days.Count ? new[] { argDay } : new[] { 9, 10 };
            foreach (int d in days)
            {
                int crimSeen = 0, violentSeen = 0;
                ChooseDay(d - 1);
                StartDay();
                log.AppendLine($"── {Day.DayLabel} 방문자 {_visitors.Count}명 / 정밀 검역 소견서 규칙 {Day.HasDetail} · 청진기 {Day.Stethoscope}");
                for (int i = 0; i < _visitors.Count; i++)
                {
                    if (argVisitor >= 1 && i != argVisitor - 1) continue;
                    var v = _visitors[i];
                    string who = $"{i + 1}번째 {Who(v)}";
                    if (IsStory(v)) { log.AppendLine($"  {who}: 스토리 인물 ({v.Story}) — 판정 없음"); continue; }
                    var wrong = v.Correct == Verdict.Pass ? Verdict.Deny : Verdict.Pass;
                    StopTalk(); _vi = i; ShowVisitor();
                    int m0 = _ledger.Mistakes;
                    Decide(wrong);
                    StopForce();
                    bool band = _verdictBand.gameObject.activeInHierarchy && _verdictText.text.Contains("경고");
                    string bandText = _verdictText.text.Replace("\n", " ") + (_verdictWhy != null ? " / " + _verdictWhy.text : "");
                    bool wrongOk = _ledger.Mistakes == m0 + 1 && band && !_ledger.Entries.Last().Correct;
                    if (argVisitor >= 1 || (d == 10 && v.Correct == Verdict.Pass && i == _visitors.FindIndex(x => !IsStory(x) && x.Correct == Verdict.Pass)))
                        yield return ck.Shot($"day{d}_v{i + 1}_{Name(wrong)}_wrong");
                    StopTalk(); _vi = i; ShowVisitor();
                    int m1 = _ledger.Mistakes;
                    Decide(v.Correct);
                    StopForce();
                    bool rightOk = _ledger.Mistakes == m1 && _ledger.Entries.Last().Correct && !_verdictBand.gameObject.activeInHierarchy;
                    bool ok = wrongOk && rightOk;
                    if (!ok) ck.Fails++;
                    log.AppendLine($"  {who} 주소 {v.Pass.Address} 심은 오류 {v.Planted} → 정답 {Name(v.Correct)} ({Fmt.ErrorText(v.Reason)}) / {Name(wrong)} 누름 → 실수 {m0}→{m1} · 띠 \"{bandText}\" / {Name(v.Correct)} 누름 → 실수 {m1}→{_ledger.Mistakes} → {(ok ? "통과" : "실패")}");
                    table.AppendLine($"| {d} | {who} | {v.Planted} | {Name(v.Correct)} | {Name(wrong)} → {(wrongOk ? "오판 처리" : "오판 안 됨")} | {Name(v.Correct)} → {(rightOk ? "맞음" : "틀림 처리")} | {(ok ? "통과" : "실패")} |");
                    // 버그 1 (사용자 정의 261213): 범죄 이력 방문자 거부 → 오판 아님, 통과 → 오판
                    // C204 (12/22 회의 Y7 자료): 폭력 · 폭력 아닌 범죄 이력 방문자 모두 거부 · 통과 · 사살 세 처분을 눌러 정답 · 오판과 실수 수 변화를 적음
                    if (Day.HasCrimeDb && !v.PassMissing && v.Pass.CriminalRecord != null)
                    {
                        if (v.Violent) violentSeen++; else crimSeen++;
                        CrimeTriple(d, i, v, who);
                    }
                    yield return null;
                }
                if (d == 9 && argVisitor < 1) ck.Expect(crimSeen > 0, $"9일차 범죄 이력 방문자 {crimSeen}명 거부 → 오판 아님 · 통과 → 오판 확인 (버그 1)");
                // C204: 그날 방문자 중 폭력 범죄 이력이 없으면 같은 일차 규칙으로 1명 만들어 세 처분 확인
                if (d == 9 && argVisitor < 1 && violentSeen == 0)
                {
                    Visitor made = null;
                    var vg = new VisitorGenerator(_db, _seed + 9);
                    for (int t = 0; t < 400 && made == null; t++) { var x = vg.Generate(Day, ErrorKind.CriminalViolent); if (!x.PassMissing && x.Violent && x.Pass.CriminalRecord != null) made = x; }
                    if (made == null) ck.Expect(false, "9일차 폭력 범죄 이력 방문자 못 만듦 (C204)");
                    else { _visitors[_vi = 0] = made; violentSeen++; CrimeTriple(d, 0, made, $"만든 방문자 {Who(made)}"); }
                }
                if (d == 9 && argVisitor < 1) ck.Expect(violentSeen > 0, $"9일차 폭력 범죄 이력 방문자 {violentSeen}명 거부 · 통과 · 사살 세 줄 확인 (C204)");
            }
            File.WriteAllText(Path.Combine(dir, "judgecheck_table.txt"), table.ToString());

            if (argDay >= 1 && argDay <= _days.Count)
            {
                // 한 장면: 그 방문자 서류 펼침 캡처
                if (argVisitor >= 1)
                {
                    StopTalk(); _vi = Mathf.Clamp(argVisitor - 1, 0, _visitors.Count - 1); ShowVisitor();
                    yield return SkipTalk();
                    yield return ck.Shot($"day{argDay}_v{_vi + 1}", DropTime + DropStagger * 3 + 0.3f);
                    for (int i = 0; i < _docKinds.Count; i++) { OpenDoc(i); yield return ck.Shot($"day{argDay}_v{_vi + 1}_doc_{GrabKey(_docKinds[i])}", ZoomTime + 0.3f); Fonts($"{argDay}일차 {_vi + 1}번째 {DocName(_docKinds[i])} 펼침", _docView); CloseDoc(); }
                }
                else if (argDay >= 11) yield return CertCases(dir, ck, argDay); // ④ C276
            }
            else
            {
                // ── ② 9 · 10일차 seed 50개 ──
                foreach (int d in new[] { 9, 10 })
                {
                    int noCrime = 0, details = 0, crimPass = 0;
                    for (int s = 0; s < 50; s++)
                    {
                        var list = new VisitorGenerator(_db, s * 31 + d) { Story = new Week2State() }.GenerateDay(_days[d - 1]).Where(x => x.Story == null).ToList();
                        if (!list.Any(x => x.Pass.CriminalRecord != null)) noCrime++;
                        crimPass += list.Count(x => x.Pass.CriminalRecord != null && x.Correct == Verdict.Pass);
                        details += list.Count(x => x.Detail != null);
                    }
                    log.AppendLine($"② {d}일차 seed 50개: 범죄 이력 방문자 0명인 날 {noCrime} · 범죄 이력인데 정답 통과 {crimPass} · 정밀 검역 소견서 {details}장");
                    ck.Expect(noCrime == 0 && crimPass == 0, $"{d}일차 범죄 이력 방문자 날마다 1명 이상 · 모두 거부/사살 (버그 1)");
                    if (d == 10) ck.Expect(details == 0, "10일차 정밀 검역 소견서 0장 (버그 6)");
                }

                // ── ③ 도장 이미지 (6일차: 정상 도장 · 도장 없음. C207: 검역 소견서 도장 위조가 6일차~ → 전에는 5일차) ──
                ChooseDay(5);
                StartDay();
                var gen = new VisitorGenerator(_db, _seed + 6);
                Visitor Find(Func<Visitor, bool> want, ErrorKind kind) { for (int t = 0; t < 400; t++) { var x = gen.Generate(Day, kind); if (want(x)) return x; } return null; }
                var cases = new (string tag, Visitor v)[]
                {
                    ("stamp_ok", Find(x => !x.PassMissing && x.Cert != null && x.Permit != null, ErrorKind.None)),
                    ("pass_no_stamp", Find(x => !x.PassMissing && x.Pass.Stamp == "", ErrorKind.ForgedStamp)),
                    ("cert_no_stamp", Find(x => !x.PassMissing && x.Cert != null && x.Cert.Stamp == "", ErrorKind.CertStampForged)),
                };
                foreach (var (tag, v) in cases)
                {
                    if (v == null) { ck.Expect(false, $"도장 {tag} 방문자 못 만듦"); continue; }
                    StopTalk(); _visitors[_vi] = v; ShowVisitor();
                    yield return ck.Shot($"stamp_{tag}_desk", DropTime + DropStagger * 3 + 0.3f);
                    bool passStamp = !string.IsNullOrEmpty(v.Pass.Stamp), certStamp = v.Cert != null && !string.IsNullOrEmpty(v.Cert.Stamp);
                    var smallPass = _smallDocs.Count > 0 ? _smallDocs[0] : null;
                    bool smallArt = HasStampArt(smallPass);
                    var smallCert = _docKinds.Contains(Doc.Cert) ? _smallDocs[_docKinds.IndexOf(Doc.Cert)] : null;
                    bool smallCover = smallCert != null && smallCert.GetComponentsInChildren<Image>().Any(x => x.name == "StampCover");
                    OpenDoc(_docKinds.IndexOf(Doc.Pass));
                    yield return ck.Shot($"stamp_{tag}_pass", ZoomTime + 0.3f);
                    bool passArt = HasStampArt(_docView);
                    Fonts($"도장 {tag} 펼친 통행증", _docView);
                    CloseDoc();
                    bool certArt = false;
                    if (_docKinds.Contains(Doc.Cert))
                    {
                        OpenDoc(_docKinds.IndexOf(Doc.Cert));
                        yield return ck.Shot($"stamp_{tag}_cert", ZoomTime + 0.3f);
                        certArt = HasStampArt(_docView);
                        Fonts($"도장 {tag} 펼친 검역 소견서", _docView);
                        CloseDoc();
                    }
                    log.AppendLine($"③ 도장 {tag}: 통행증 도장 \"{v.Pass.Stamp}\" · 소견서 도장 \"{v.Cert?.Stamp}\" / 작은 통행증 도장 그림 {smallArt} · 펼친 통행증 도장 그림 {passArt} · 펼친 소견서 도장 그림 {certArt} · 작은 소견서 도장 덮개 {smallCover}");
                    ck.Expect(smallArt == passStamp && passArt == passStamp && certArt == certStamp && smallCover == (v.Cert != null && !certStamp), $"도장 {tag}: 도장 있으면 도장 이미지 보임, 없으면 안 보임 (버그 2)");
                }
            }
            log.AppendLine($"글자 {MinPx}px 미만 합계 {ck.Below}개 · 잘림 합계 {cutAll}개");
            log.AppendLine($"실패 {ck.Fails}건");
            yield return EndCheck(dir, "judgecheck_log.txt", log, stay);
        }

        // ───────────── C191 4차 회의 261201 안건 2 화면 표시 수정 5건 확인 (-screencheck <폴더>) ─────────────
        // 전체 (-day 없음): ① 1~10일차 위쪽 바: 방문자 수 칸 안 보임 · 날짜 "N주차 N일-날짜" (1 · 6 · 10일차 캡처)
        //                  ② 일차 표기: 1~10일차 안내 창 · 게임 화면(위쪽 바 · 매뉴얼) · 정산, 일차 선택 화면, 메인 메뉴 저장 줄, 저장 위치 글,
        //                     강00 자살 · 자폭 엔딩, 2주차 정산 이야기 줄 → 화면 글자에 "N일차" 0
        //                  ③ 서류 · DB 사진 가운데 맞춤 (2일차): 사진 칸 위 · 아래로 잘린 높이가 같음
        //                  ④ 스토리 대사 중 판정 · 서류 · 단말기 · 검사 버튼 클릭 → 무반응 (3일차 진00 · 6일차 한00). 대화창 · 대화 로그 버튼은 누를 수 있음
        //                  ⑤ 실루엣 좌우 반전 (1일차): 입장 첫 걸음 반전 · 색이 돌아올 때부터 원래 방향 · 퇴장 걸음 반전 · 제거는 반전 없음
        //                  글자 크기 목록 (X23 기준 20px): 위쪽 바 · 안내 창 · 정산 · 일차 선택 · 메인 메뉴 · 강00 자살 · 자폭 엔딩
        // 한 장면만 (E9): -day N [-visitor K] [-stay] → N일차로 ①~⑤ (K번째 방문자. ④는 K번째(없으면 그날 첫) 스토리 인물). -stay면 끄지 않음
        IEnumerator ScreenCheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var ck = new CheckLog(dir);
            var log = ck.Log;
            var dayWord = new System.Text.RegularExpressions.Regex(@"\d+일차");
            ck.ShotStyle(wait: 0.4f, indent: "  ");
            IEnumerator Until(float t) { while (Time.time < t) yield return null; }
            int words = 0; // "N일차"를 찾아본 화면 수
            void Words(string scene, Transform root)
            {
                if (root == null) { ck.Expect(false, $"{scene}: 화면 없음"); return; }
                words++;
                var bad = root.GetComponentsInChildren<Text>().Where(t => !string.IsNullOrEmpty(t.text) && dayWord.IsMatch(t.text)).Select(t => $"{t.name} \"{t.text.Replace("\n", " / ")}\"").ToList();
                ck.Expect(bad.Count == 0, $"{scene}: 글자에 \"N일차\" {bad.Count}개{(bad.Count > 0 ? " — " + string.Join(" | ", bad) : "")}");
            }
            Transform Bar() { var t = _header.transform; while (t != null && t.name != "Header") t = t.parent; return t != null ? t : _header.transform.parent; }
            string Now() => $"판정 기록 {_ledger.Entries.Count} · 판정됨 {_decided} · 서류 펼침 {DocOpen} · 검사 모드 {_inspect} · 단말기 탭 {_termTab} · 다음 버튼 {_nextBtn.gameObject.activeSelf} · 대조 덮개 {_contrastCatch.gameObject.activeSelf}";
            int argDay = ArgInt("-day", 0), argVisitor = ArgInt("-visitor", 0);
            bool stay = HasArg("-stay");
            bool one = argDay >= 1 && argDay <= _days.Count;
            int Plain(int k) => argVisitor >= 1 ? Mathf.Clamp(argVisitor - 1, 0, _visitors.Count - 1)
                : Mathf.Max(0, k < _visitors.Count ? _visitors.FindIndex(k, v => !IsStory(v) && !v.PassMissing) : _visitors.FindIndex(v => !IsStory(v) && !v.PassMissing));
            yield return null;
            log.AppendLine($"[{DateTime.Now:HH:mm:ss}] seed {_seed} / 화면 {Screen.width}x{Screen.height} / 일차 {_days.Count}개 / 글자 기준 {MinPx}px");

            // ── ① 위쪽 바 · ② 일차별 화면 ──
            log.AppendLine("── ① 방문자 수 칸 · ② 일차 표기 (일차별)");
            foreach (int d in one ? new[] { argDay } : Enumerable.Range(1, _days.Count).ToArray())
            {
                bool shoot = one || d == 1 || d == 6 || d == 10;
                ChooseDay(d - 1);
                yield return null;
                log.AppendLine($"  {d}일차 → 날짜 \"{_header.text}\" / 규칙 \"{_rule.text}\"");
                ck.Expect(_header.text == Day.DayLabel && Day.DayLabel.StartsWith(Fmt.DayName(d) + " · "), $"{d}일차 위쪽 날짜 = \"{Fmt.DayName(d)} · …\" (\"{_header.text}\")");
                Words($"{d}일차 안내 창", _overlay);
                if (shoot) { yield return ck.Shot($"day{d}_intro"); ck.Fonts($"{d}일차 안내 창", _overlay); }
                StartDay();
                StopTalk(); _vi = Plain(0); ShowVisitor();
                yield return null;
                ck.Expect(!_counter.gameObject.activeInHierarchy, $"{d}일차 방문자 수 칸 안 보임 (기록용 글자 \"{_counter.text}\")");
                Words($"{d}일차 게임 화면 (위쪽 바 · DB)", _canvas);
                _termTab = 1; RebuildTerminal();
                Words($"{d}일차 게임 화면 (매뉴얼)", _canvas);
                if (shoot) { yield return ck.Shot($"day{d}_desk_manual", DropTime + DropStagger * 3 + 0.2f); ck.Fonts($"{d}일차 위쪽 바", Bar()); }
                StopTalk(); StopForce();
                ShowSettlement();
                Words($"{d}일차 정산", _overlay);
                if (shoot) { yield return ck.Shot($"day{d}_settlement"); ck.Fonts($"{d}일차 정산", _overlay); }
                CloseOverlay();
            }
            // 2주차 정산 이야기 줄 (9일차 한00: 6일차에 교환하지 않음)
            string han = Week2Story.Summary(9, new Week2State { HanTrade = 0 });
            log.AppendLine($"  9일차 정산 이야기 줄 (한00 교환 안 함): \"{han}\"");
            ck.Expect(!dayWord.IsMatch(han), "2주차 정산 이야기 줄에 \"N일차\" 없음");
            // 저장 위치 글 (메인 메뉴 · 일차 선택 화면 · ESC 메뉴 "저장됨")
            foreach (var s in new[] { new SaveData { DayIndex = 9 }, new SaveData { DayIndex = 9, InDay = true, VisitorIndex = 2, VisitorCount = 10 }, new SaveData { DayIndex = 9, InDay = true, VisitorIndex = 10, VisitorCount = 10 } })
            {
                string w = SaveWhere(s);
                log.AppendLine($"  저장 위치 글: \"{w}\"");
                ck.Expect(!dayWord.IsMatch(w) && !w.Contains(" / "), $"저장 위치 글 \"N주차 N일\" · 방문자 수 없음 (\"{w}\")");
            }
            // 일차 선택 화면 · 메인 메뉴 (저장 파일 = 이 폴더 save.json, 마지막 안내 창에서 저장됨)
            ShowStartScreen(true);
            Words("일차 선택 화면", _overlay);
            yield return ck.Shot("day_select");
            ck.Fonts("일차 선택 화면", _overlay);
            ShowMainMenu();
            Words("메인 메뉴 (저장된 게임 줄)", _overlay);
            yield return ck.Shot("main_menu");
            ck.Fonts("메인 메뉴", _overlay);
            if (!one || argDay == 4)
            {
                ChooseDay(3); StartDay(); StopTalk();
                ShowKangSuicide();
                Words("강00의 자살 장면", _overlay);
                yield return ck.Shot("day4_kang_suicide");
                ck.Fonts("강00의 자살 장면", _overlay);
                CloseOverlay();
                ShowBombEnding();
                Words("자폭 배드 엔딩", _overlay);
                yield return ck.Shot("day4_bomb_ending");
                ck.Fonts("자폭 배드 엔딩", _overlay);
                CloseOverlay();
            }
            log.AppendLine($"  \"N일차\"를 찾아본 화면 {words}개");

            // ── ③ 서류 · DB 사진 가운데 맞춤 ──
            int pd = one ? argDay : 2;
            log.AppendLine($"── ③ 서류 · DB 사진 가운데 맞춤 ({pd}일차)");
            ChooseDay(pd - 1); StartDay();
            StopTalk(); _vi = Plain(0); ShowVisitor();
            yield return SkipTalk();
            yield return new WaitForSeconds(DropTime + DropStagger * 3 + 0.2f);
            if (_docKinds.Contains(Doc.Pass)) OpenDoc(_docKinds.IndexOf(Doc.Pass));
            if (DbDay) { _termTab = 0; RebuildTerminal(); }
            yield return null; yield return null;
            Canvas.ForceUpdateCanvases();
            int photos = 0;
            foreach (var img in _canvas.GetComponentsInChildren<Image>().Where(x => x.name == "Portrait" && x.transform.parent != null && x.transform.parent.name == "Face"))
            {
                var a = new Vector3[4]; ((RectTransform)img.transform.parent).GetWorldCorners(a);
                var c = new Vector3[4]; img.rectTransform.GetWorldCorners(c);
                float yMin = Mathf.Min(c[0].y, c[1].y), yMax = Mathf.Max(c[0].y, c[1].y); // 좌우 반전 · 목 늘림 포함
                float top = yMax - a[1].y, bottom = a[0].y - yMin;
                string where = DocOpen && img.transform.IsChildOf(_docView) ? "펼친 서류" : img.transform.IsChildOf(_termContent) ? "단말기 DB" : "작은 서류";
                photos++;
                log.AppendLine($"  {where} 사진 {Who(V)}: 칸 높이 {a[1].y - a[0].y:0}px · 그림 높이 {yMax - yMin:0}px → 위로 잘림 {top:0.0}px · 아래로 잘림 {bottom:0.0}px");
                ck.Expect(Mathf.Abs(top - bottom) <= 1.5f, $"{where} 사진 가운데 맞춤 (위 {top:0.0} ≈ 아래 {bottom:0.0})");
            }
            ck.Expect(photos > 0, $"사진 칸 {photos}개 찾음");
            // 부스 초상: 초상 칸 = 틀 안쪽 창, 그림 위 끝 = 창 위 끝 (틀 위쪽 테두리에 머리가 안 가림)
            var boothImg = FaceView.LastTopImage;
            if (boothImg != null && _boothCell.Frame != null)
            {
                var f = new Vector3[4]; _boothFace.GetWorldCorners(f);
                var p = new Vector3[4]; boothImg.rectTransform.GetWorldCorners(p);
                var fr = new Vector3[4]; _boothCell.Frame.rectTransform.GetWorldCorners(fr);
                float pTop = Mathf.Max(p[0].y, p[1].y), pBottom = Mathf.Min(p[0].y, p[1].y);
                float border = fr[1].y - f[1].y, frameH = fr[1].y - fr[0].y, winH = f[1].y - f[0].y;
                log.AppendLine($"  부스 초상 p{V.Face.Portrait:00}: 틀 위 y {fr[1].y:0} · 창 위 y {f[1].y:0} (위 테두리 {border:0}px) · 창 {f[2].x - f[0].x:0}×{winH:0}px / 그림 위 y {pTop:0} · 그림 높이 {pTop - pBottom:0}px → 창 안에 보이는 그림 위쪽 {Mathf.Clamp01(winH / Mathf.Max(1f, pTop - pBottom)) * 100f:0}%");
                bool fits = BoothFaceFits(out string fit);
                ck.Expect(fits && border >= frameH * 0.04f, $"부스 초상 머리 끝 ~ 턱 끝이 창 안 (C250 재작업: 초상마다 올림 · 크기) {fit}");
            }
            else ck.Expect(false, "부스 초상 · 틀 없음");
            yield return ck.Shot($"day{pd}_v{_vi + 1}_photo_center");
            CloseDoc();

            // ── ④ 스토리 대사 중 클릭 무반응 ──
            log.AppendLine("── ④ 스토리 대사 중 판정 · 서류 버튼 클릭");
            var storyDays = one ? new[] { (argDay, (string)null) } : new[] { (3, "jin"), (6, Week2Story.Han6) };
            var ped = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
            foreach (var (sd, want) in storyDays)
            {
                ChooseDay(sd - 1); StartDay(); StopTalk();
                int si = one && argVisitor >= 1 && IsStory(_visitors[Mathf.Clamp(argVisitor - 1, 0, _visitors.Count - 1)]) ? argVisitor - 1
                    : want != null ? _visitors.FindIndex(v => v.Story == want) : _visitors.FindIndex(IsStory);
                if (si < 0) { log.AppendLine($"  {sd}일차: 스토리 인물 없음 — 건너뜀"); if (!one) ck.Expect(false, $"{sd}일차 {want} 없음"); continue; }
                _vi = si; ShowVisitor();
                while (_talking && string.IsNullOrEmpty(_speech.text)) yield return null; // 방문자 대사가 나올 때까지 (작은 서류는 이미 있음)
                log.AppendLine($"  {sd}일차 {Who(V)} ({V.Story}) 대사 중 {_talking} / 말 \"{_speech.text}\" / 작은 서류 {_smallDocs.Count}장");
                var targets = _talkGroups.Where(g => g != null).SelectMany(g => g.GetComponentsInChildren<Button>()).Where(b => b.gameObject.activeInHierarchy).Distinct().ToList();
                int moved = 0, live = 0;
                foreach (var b in targets)
                {
                    if (!_talking) break;
                    string before = Now();
                    bool can = b.IsInteractable();
                    ExecuteEvents.Execute(b.gameObject, ped, ExecuteEvents.pointerClickHandler);
                    string after = Now();
                    if (after != before) moved++;
                    if (can) live++;
                    string label = b.GetComponentInChildren<Text>()?.text;
                    log.AppendLine($"    {b.transform.parent.name}/{b.name}{(string.IsNullOrEmpty(label) ? "" : $" \"{label.Replace("\n", " ")}\"")}: 누를 수 있음 {can} → 클릭 {(after == before ? "무반응" : "바뀜 [" + after + "]")}");
                }
                ck.Expect(_talking && targets.Count > 0 && moved == 0 && live == 0, $"{sd}일차 {V.Story} 대사 중 버튼 {targets.Count}개 클릭 → 무반응 {targets.Count - moved}개 · 비활성 {targets.Count - live}개");
                var skipBtn = _bubble.GetComponent<Button>();
                var logBtn = _canvas.GetComponentsInChildren<Button>().FirstOrDefault(b => b.name == "LogOpen");
                log.AppendLine($"    대화창(다음 줄) 누를 수 있음 {skipBtn != null && skipBtn.IsInteractable()} · 대화 로그 버튼 누를 수 있음 {logBtn != null && logBtn.IsInteractable()}");
                ck.Expect(skipBtn != null && skipBtn.IsInteractable(), $"{sd}일차 대사 중 대화창 클릭(다음 줄)은 됨");
                yield return ck.Shot($"day{sd}_{V.Story}_talking_locked", 0.1f);
                while (_talking) { _talkSkip = true; yield return null; } // 대사 끝 (대사만 하는 인물은 나갈 때까지)
                bool open = _talkGroups.All(g => g == null || g.interactable);
                log.AppendLine($"    대사 끝 → 영역 비활성 풂 {open} / 통과 {_passBtn.IsInteractable()} · 거부 {_denyBtn.IsInteractable()} · 다음 버튼 {_nextBtn.gameObject.activeSelf}");
                ck.Expect(open && (TalkOnly(V) || IsWeek2(V) ? _nextBtn.gameObject.activeSelf || _forceCo != null : _passBtn.IsInteractable() && _denyBtn.IsInteractable()), $"{sd}일차 {V.Story} 대사 끝 → 다시 누를 수 있음");
                yield return ck.Shot($"day{sd}_{V.Story}_talk_end");
            }

            // ── ⑤ 실루엣 좌우 반전 ──
            int wd = one ? argDay : 1;
            log.AppendLine($"── ⑤ 실루엣 좌우 반전 ({wd}일차)");
            _walkOn = true;
            ChooseDay(wd - 1); StartDay(); StopTalk();
            string W() { var img = FaceView.LastTopImage; if (img == null) return "초상 없음"; var c = img.color; return $"색 ({c.r:0.00}) 크기 x {img.rectTransform.localScale.x:0.00} (서 있을 때 {FaceView.LastTopScale.x:0.00}) 자리 x {FaceView.LastTop.anchoredPosition.x:0} → 좌우 반전 {(VisitorWalk.Mirrored(img) ? "예" : "아니오")}"; }
            _vi = Plain(0); ShowVisitor();
            float t0 = Time.time, T = VisitorWalk.EnterTime;
            yield return Until(t0 + T * 0.25f); log.AppendLine($"  {Who(V)} 입장 첫 걸음 (검정): {W()}"); ck.Expect(VisitorWalk.Mirrored(FaceView.LastTopImage), "입장 첫 걸음 반전");
            yield return ck.Shot("walk_enter_step1_black", 0f);
            yield return Until(t0 + T * 0.75f); log.AppendLine($"  입장 둘째 걸음 (색 돌아옴): {W()}"); ck.Expect(!VisitorWalk.Mirrored(FaceView.LastTopImage), "색이 돌아올 때 원래 방향");
            yield return ck.Shot("walk_enter_step2_color", 0f);
            yield return Until(t0 + T + 0.15f); log.AppendLine($"  선 자리: {W()}"); ck.Expect(!VisitorWalk.Mirrored(FaceView.LastTopImage) && FaceView.LastTopImage.rectTransform.localScale == FaceView.LastTopScale, "선 자리 원래 방향 (외부인 반전 그대로)");
            yield return ck.Shot("walk_stood", 0f);
            float t1 = Time.time;
            Decide(Verdict.Pass);
            yield return Until(t1 + VisitorWalk.FadeOutTime * 0.5f); log.AppendLine($"  통과 → 검정이 되는 중: {W()}"); ck.Expect(!VisitorWalk.Mirrored(FaceView.LastTopImage), "검정이 되는 중 원래 방향");
            yield return Until(t1 + VisitorWalk.FadeOutTime + VisitorWalk.ExitTime * 0.4f); log.AppendLine($"  왼쪽으로 걸어 나감: {W()}"); ck.Expect(VisitorWalk.Mirrored(FaceView.LastTopImage), "퇴장 걸음 반전");
            yield return ck.Shot("walk_exit_left", 0f);
            yield return new WaitForSeconds(VisitorWalk.ExitTime);
            StopForce(); StopLeave();
            _vi = Plain(_vi + 1); ShowVisitor();
            yield return new WaitForSeconds(VisitorWalk.EnterTime + 0.2f);
            float t2 = Time.time;
            Decide(Verdict.Kill);
            yield return Until(t2 + VisitorWalk.FadeOutTime + VisitorWalk.ShotPause * 0.5f); log.AppendLine($"  {Who(V)} 제거 → 총소리 뒤: {W()}"); ck.Expect(!VisitorWalk.Mirrored(FaceView.LastTopImage), "제거는 반전 없음");
            yield return ck.Shot("walk_kill_black", 0f);
            yield return new WaitForSeconds(VisitorWalk.ShotPause + VisitorWalk.DropTime);
            StopWalk(); StopForce();
            _walkOn = false;

            log.AppendLine($"글자 {MinPx}px 미만 합계 {ck.Below}개");
            log.AppendLine($"실패 {ck.Fails}건");
            yield return EndCheck(dir, "screencheck_log.txt", log, stay);
        }

        // ───────────── C189 4차 회의 261201 판정 규칙 3개 확인 (-rulecheck <폴더>) ─────────────
        // 전체 (-day 없음): ① 6~10일차 검역 소견서 (C207) 검사일 오늘 −3 · −2 · −1 · 0 · +1일 → 오늘만 통과, 나머지 거부 (CertNotToday)
        //                  ② 1~10일차 게임 방문자 중 DB 미등록자 표 (정답 사살) + 2~10일차 DB 미등록 방문자에게 거부 누름 → 실수 · 사살 누름 → 맞음
        //                  ③ 1~10일차 게임 방문자별 불일치 항목 수 표 + seed K개(-seeds, 기본 50) 방문자 0개 · 1개 · 2개 이상 수
        // 한 장면만 (E9): -day N [-visitor K] [-stay] → N일차만 (K번째 방문자만) ①~③ + 그 자리에 DB 미등록 방문자를 세운 캡처. -stay면 끄지 않음
        IEnumerator RuleCheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var ck = new CheckLog(dir);
            var log = ck.Log;
            ck.ShotStyle(wait: 0.4f, indent: "  ");
            int argDay = ArgInt("-day", 0), argVisitor = ArgInt("-visitor", 0), seeds = ArgInt("-seeds", 50);
            bool stay = HasArg("-stay");
            bool one = argDay >= 1 && argDay <= _days.Count;
            int[] DaysFrom(int from) => one ? (argDay >= from ? new[] { argDay } : new int[0]) : Enumerable.Range(from, _days.Count - from + 1).ToArray();
            static bool Judged(Visitor v) => !(Week2Story.Is(v.Story) || v.Story == VisitorGenerator.KangThanks);
            static string Items(List<ErrorKind> m) => m.Count == 0 ? "없음" : string.Join(" · ", m.Select(Fmt.ErrorText));
            yield return null;
            log.AppendLine($"[{DateTime.Now:HH:mm:ss}] seed {_seed} / 화면 {Screen.width}x{Screen.height} / 일차 {_days.Count}개");

            // ── ① 검역 소견서 검사일: 오늘만 인정 ──
            log.AppendLine("── ① 검역 소견서 검사일 오늘만 인정");
            var t1 = new StringBuilder();
            t1.AppendLine("| 일차 | 오늘 | 소견서 검사일 | 정답 | 이유 | 결과 |");
            t1.AppendLine("|:-:|:-:|:-:|:-:|---|:-:|");
            foreach (int d in DaysFrom(6)) // C207: 검역 소견서 6일차~ (전에는 2일차~)
            {
                var day = _days[d - 1];
                ck.Expect(day.HasCert && day.CertToday && !day.Has(ErrorKind.QuarantineExpired), $"{d}일차 규칙: 소견서 있음 · 검사일 오늘 켜짐 · 3일 이내 꺼짐");
                var gen = new VisitorGenerator(_db, 1890 + d);
                foreach (int off in new[] { -3, -2, -1, 0, 1 })
                {
                    var v = gen.Generate(day, ErrorKind.None);
                    if (v.Cert == null) { ck.Expect(false, $"{d}일차 소견서 없는 방문자"); continue; }
                    v.Cert.TestDate = day.Today.AddDays(off);
                    var (verdict, why) = Rules.Judge(v, day, _db);
                    bool ok = off == 0 ? verdict == Verdict.Pass : verdict == Verdict.Deny && why == ErrorKind.CertNotToday;
                    ck.Expect(ok, $"{d}일차 {v.Pass.Name} 소견서 검사일 {Fmt.Date(v.Cert.TestDate)} (오늘 {off:+0;-0;0}일) → {Name(verdict)} ({Fmt.ErrorText(why)})");
                    t1.AppendLine($"| {d} | {Fmt.Date(day.Today)} | {Fmt.Date(v.Cert.TestDate)} | {Name(verdict)} | {Fmt.ErrorText(why)} | {(ok ? "통과" : "실패")} |");
                }
            }
            File.WriteAllText(Path.Combine(dir, "rulecheck_cert.txt"), t1.ToString());

            // ── ② DB 미등록자 → 사살 · ③ 방문자별 불일치 항목 수 ──
            var t2 = new StringBuilder();
            t2.AppendLine("| 일차 | 방문자 | 이름 | 심은 오류 | 정답 | 이유 | 결과 |");
            t2.AppendLine("|:-:|---|---|---|:-:|---|:-:|");
            var t3 = new StringBuilder();
            t3.AppendLine("| 일차 | 방문자 | 이름 | 심은 오류 | 정답 | 불일치 항목 | 개수 |");
            t3.AppendLine("|:-:|---|---|---|:-:|---|:-:|");
            var t3s = new StringBuilder();
            t3s.AppendLine($"| 일차 | seed {seeds}개 방문자 | 불일치 0개 | 1개 | 2개 이상 | 정답 통과 ↔ 0개 어긋남 |");
            t3s.AppendLine("|:-:|:-:|:-:|:-:|:-:|:-:|");
            int notInDbRows = 0;
            foreach (int d in DaysFrom(1))
            {
                ChooseDay(d - 1);
                StartDay();
                log.AppendLine($"── {Day.DayLabel} 방문자 {_visitors.Count}명 / DB 미등록 규칙 {Day.Has(ErrorKind.NotInDatabase)}");
                for (int i = 0; i < _visitors.Count; i++)
                {
                    if (argVisitor >= 1 && i != argVisitor - 1) continue;
                    var v = _visitors[i];
                    string who = $"{i + 1}번째";
                    if (!Judged(v)) { t3.AppendLine($"| {d} | {who} | {Who(v)} | 스토리 인물 ({v.Story}) | 판정 없음 | — | — |"); continue; }
                    var m = Rules.Mismatches(v, Day, _db);
                    ck.Expect(m.Count <= 1 && (v.Correct == Verdict.Pass) == (m.Count == 0), $"{d}일차 {who} {Who(v)} 심은 오류 {v.Planted} → 정답 {Name(v.Correct)} · 불일치 {m.Count}개 ({Items(m)})");
                    t3.AppendLine($"| {d} | {who} | {Who(v)} | {(v.Story != null ? $"스토리 인물 ({v.Story})" : v.Planted.ToString())} | {Name(v.Correct)} | {Items(m)} | {m.Count} |");
                    if (Day.Has(ErrorKind.NotInDatabase) && !v.PassMissing && _db.FindByName(v.Pass.Name) == null)
                    {
                        bool ok = v.Correct == Verdict.Kill && v.Reason == ErrorKind.NotInDatabase;
                        ck.Expect(ok, $"{d}일차 {who} {v.Pass.Name} DB 미등록 → 정답 {Name(v.Correct)} ({Fmt.ErrorText(v.Reason)})");
                        t2.AppendLine($"| {d} | {who} (게임 방문자) | {v.Pass.Name} | {v.Planted} | {Name(v.Correct)} | {Fmt.ErrorText(v.Reason)} | {(ok ? "통과" : "실패")} |");
                        notInDbRows++;
                    }
                }
                // seed K개: 방문자별 불일치 항목 수 (4일차는 진00 통과 · 거부 분기를 번갈아)
                int total = 0, zero = 0, single = 0, multi = 0, odd = 0;
                for (int s = 0; s < seeds; s++)
                {
                    var g = new VisitorGenerator(_db, s * 31 + d) { JinPassed = s % 2 == 0, JinDenied = s % 2 == 1, Story = new Week2State() };
                    foreach (var v in g.GenerateDay(Day).Where(Judged))
                    {
                        var m = Rules.Mismatches(v, Day, _db);
                        total++;
                        if (m.Count == 0) zero++; else if (m.Count == 1) single++; else { multi++; log.AppendLine($"  {d}일차 seed {s} {Who(v)} 심은 오류 {v.Planted}: 불일치 {Items(m)}"); }
                        if ((v.Correct == Verdict.Pass) != (m.Count == 0)) odd++;
                    }
                }
                ck.Expect(multi == 0 && odd == 0, $"{d}일차 seed {seeds}개 방문자 {total}명: 불일치 0개 {zero} · 1개 {single} · 2개 이상 {multi} · 정답과 어긋남 {odd}");
                t3s.AppendLine($"| {d} | {total} | {zero} | {single} | {multi} | {odd} |");

                if (!Day.Has(ErrorKind.NotInDatabase)) { log.AppendLine($"  {d}일차: 주민등록 DB 없음 → DB 미등록 판정 없음"); continue; }
                // DB 미등록 방문자를 세워 실제 처분: 거부 → 실수 +1, 사살 → 맞음
                var stranger = new VisitorGenerator(_db, 1990 + d).Generate(Day, ErrorKind.NotInDatabase);
                int at = argVisitor >= 1 ? Mathf.Clamp(argVisitor - 1, 0, _visitors.Count - 1) : Math.Max(0, _visitors.FindIndex(x => !IsStory(x)));
                StopTalk(); _vi = at; _visitors[at] = stranger; ShowVisitor();
                yield return SkipTalk();
                if (one) yield return ck.Shot($"day{d}_v{at + 1}_notindb", DropTime + DropStagger * 3 + 0.3f);
                int m0 = _ledger.Mistakes;
                Decide(Verdict.Deny);
                StopForce();
                bool denyWrong = _ledger.Mistakes == m0 + 1 && !_ledger.Entries.Last().Correct;
                StopTalk(); _vi = at; ShowVisitor();
                int m1 = _ledger.Mistakes;
                Decide(Verdict.Kill);
                StopForce();
                bool killRight = _ledger.Mistakes == m1 && _ledger.Entries.Last().Correct;
                bool pressOk = denyWrong && killRight && stranger.Correct == Verdict.Kill;
                ck.Expect(pressOk, $"{d}일차 {at + 1}번째 자리 DB 미등록 {stranger.Pass.Name}: 정답 {Name(stranger.Correct)} ({Fmt.ErrorText(stranger.Reason)}) / 거부 누름 → 실수 {m0}→{m1} / 사살 누름 → 실수 {m1}→{_ledger.Mistakes}");
                t2.AppendLine($"| {d} | {at + 1}번째 자리 (확인용) | {stranger.Pass.Name} | {stranger.Planted} | {Name(stranger.Correct)} | {Fmt.ErrorText(stranger.Reason)} · 거부 {(denyWrong ? "실수" : "실수 아님")} · 사살 {(killRight ? "맞음" : "틀림")} | {(pressOk ? "통과" : "실패")} |");
                yield return null;
            }
            log.AppendLine($"게임 방문자 중 DB 미등록자 {notInDbRows}명");
            File.WriteAllText(Path.Combine(dir, "rulecheck_notindb.txt"), t2.ToString());
            File.WriteAllText(Path.Combine(dir, "rulecheck_mismatch.txt"), t3.ToString() + "\n" + t3s.ToString());
            log.AppendLine($"실패 {ck.Fails}건");
            yield return EndCheck(dir, "rulecheck_log.txt", log, stay);
        }

        // ───────────── C190 대조 상호작용 확인 (-contrastcheck <폴더>) ─────────────
        // 전체 (-day 없음):
        //   ① 1~10일차 매뉴얼 항목이 그날 규칙을 모두 덮는가 (대조 불가 사유 0) → contrastcheck_cover.txt
        //   ② 거부 사유(그날 규칙)마다 그 오류 방문자를 세우고 매뉴얼 항목 줄 클릭 → 테이블 클릭 → 안내 줄 · 대화 로그 대조 줄.
        //      사유마다 처음 나온 일차 1장 캡처 (대화 로그 연 화면). 7일차~ 체온은 온도계 전 · 후 → contrastcheck_reasons.txt
        //   ③ 1~10일차 seed K개(-seeds, 기본 30) 방문자 × 그날 매뉴얼 항목 모두 대조: 정답 통과 방문자의 "다르다" 0건 ·
        //      정답과 다른 항목의 "다르다" 0건 · 거부 방문자의 사유 항목이 못 찾음 0건 → contrastcheck_seeds.txt
        //   ④ 글자 크기 목록 (X23, 기준 20px): 일차마다 첫 캡처 장면의 매뉴얼(항목 고름) · 테이블 덮개 · 안내 줄 · 대화 로그
        // 한 장면 (E9): -day N [-visitor K] [-kind 오류] [-stay] → N일차 K번째 자리(기본 1)에 그 오류(기본 그날 규칙 모두) 방문자 → 대조 캡처.
        //   -stay면 마지막 장면에서 끄지 않음
        IEnumerator ContrastCheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var ck = new CheckLog(dir);
            var log = ck.Log;
            ck.ShotStyle(wait: 0.4f, indent: "  ");
            int argDay = ArgInt("-day", 0), argVisitor = ArgInt("-visitor", 0), seeds = ArgInt("-seeds", 30);
            string argKind = ArgStr("-kind");
            bool stay = HasArg("-stay");
            bool one = argDay >= 1 && argDay <= _days.Count;
            int[] Days() => one ? new[] { argDay } : Enumerable.Range(1, _days.Count).ToArray();
            static bool Judged(Visitor v) => !(Week2Story.Is(v.Story) || v.Story == VisitorGenerator.KangThanks);
            static ErrorKind Covers(ErrorKind k) => k == ErrorKind.TempRecheckKill ? ErrorKind.TempKill : k;
            string Note() => _logContent.GetComponentsInChildren<Text>(true).LastOrDefault(t => t.name == "Contrast")?.text ?? "";
            List<(string text, string name, ErrorKind[] kinds)> Items()
            {
                return ManualItems(); // C213: 필수 서류 줄은 ManualItems 안에 있음
            }
            static string Cell(string s) => s.Replace("|", "/");
            yield return null; yield return null;
            log.AppendLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] seed {_seed} / 화면 {Screen.width}x{Screen.height} / 일차 {_days.Count}개 / 목표 {(one ? $"{argDay}일차 {Math.Max(1, argVisitor)}번째 자리 {argKind ?? "그날 규칙 모두"}" : "전체")}");

            var cover = new StringBuilder();
            cover.AppendLine("| 일차 | 그날 규칙 수 | 매뉴얼 항목 수 | 대조 불가 사유 |");
            cover.AppendLine("|:-:|:-:|:-:|---|");
            var rows = new StringBuilder();
            rows.AppendLine("| 거부 사유 | 일차 | 방문자 | 정답 | 누른 매뉴얼 항목 | 안내 줄 | 대화 로그 대조 줄 | 캡처 | 결과 |");
            rows.AppendLine("|---|:-:|---|:-:|---|---|---|---|:-:|");
            var seedT = new StringBuilder();
            seedT.AppendLine($"| 일차 | seed {seeds}개 방문자 | 정답 통과 | 대조 수 | 통과인데 \"다르다\" | 정답과 다른 \"다르다\" | 사유 못 찾음 | 온도계 전 안내 |");
            seedT.AppendLine("|:-:|:-:|:-:|:-:|:-:|:-:|:-:|:-:|");
            var shotKeys = new HashSet<string>(); // 캡처한 사유 (+ 온도계 전 · 후)
            int uncoveredAll = 0, wrongAll = 0, missedAll = 0;

            foreach (int d in Days())
            {
                ChooseDay(d - 1);
                StartDay();
                yield return SkipTalk();
                log.AppendLine($"── {Day.DayLabel} 규칙 {Day.Rules.Count}개 / 온도계 {Day.Thermometer} · 청진기 {Day.Stethoscope}");

                // ① 대조 불가 사유
                var items = Items();
                var unc = Contrast.Uncovered(Day, items.Select(x => x.kinds));
                uncoveredAll += unc.Count;
                ck.Expect(unc.Count == 0, $"{d}일차 대조 불가 사유 {unc.Count}개 ({(unc.Count == 0 ? "없음" : string.Join(", ", unc))}) / 매뉴얼 항목 {items.Count}개: {string.Join(" · ", items.Select(x => x.name))}");
                cover.AppendLine($"| {d} | {Day.Rules.Distinct().Count()} | {items.Count} | {(unc.Count == 0 ? "없음" : string.Join(", ", unc))} |");

                // ② 사유마다 게임 화면에서 대조
                var kinds = Day.Rules.Distinct().ToList();
                if (one && argKind != null)
                {
                    if (Enum.TryParse(argKind, out ErrorKind ak)) kinds = new List<ErrorKind> { ak };
                    else log.AppendLine($"  -kind {argKind}: 오류 이름이 아님 → 그날 규칙 모두");
                }
                if (Day.Thermometer && (!one || argKind == null) && !kinds.Contains(ErrorKind.TempRecheckKill)) kinds.Add(ErrorKind.TempRecheckKill);
                int at = Mathf.Clamp(argVisitor >= 1 ? argVisitor - 1 : 0, 0, _visitors.Count - 1);
                bool fontsDone = false;
                foreach (var k in kinds)
                {
                    var gen = new VisitorGenerator(_db, 1900 + d * 97 + (int)k);
                    Visitor v = null;
                    for (int tries = 0; tries < 40 && v == null; tries++)
                    {
                        var c = gen.Generate(Day, k == ErrorKind.TempRecheckKill ? ErrorKind.TempFever : k);
                        if (k == ErrorKind.TempRecheckKill && c.Cert != null && Rules.Fever(c.Cert.TempX10))
                        {
                            c.BodyTempX10 = Week2Temp.KillFrom + 3; // 다시 잰 체온 40.3 → 사살
                            (c.Correct, c.Reason) = Rules.Judge(c, Day, _db);
                        }
                        if (c.Correct != Verdict.Pass && c.Reason == k) v = c;
                    }
                    if (v == null) { ck.Expect(false, $"{d}일차 {k} 방문자를 못 만듦"); rows.AppendLine($"| {Fmt.ErrorText(k)} | {d} | — | — | — | — | — | — | 실패 (방문자 없음) |"); continue; }
                    StopTalk(); _vi = at; _visitors[at] = v; ShowVisitor();
                    yield return SkipTalk();
                    _termTab = 1; RebuildTerminal();
                    var it = _ruleItems.FirstOrDefault(r => r.Kinds.Contains(Covers(v.Reason)));
                    if (it == null) { ck.Expect(false, $"{d}일차 {k}: 매뉴얼에 이 사유의 항목 없음 (대조 불가)"); rows.AppendLine($"| {Fmt.ErrorText(k)} | {d} | {Who(v)} | {Name(v.Correct)} | 없음 | — | — | — | 실패 (대조 불가) |"); continue; }
                    // 7일차~ 체온: 온도계 전 한 번 (안내), 온도계 쓴 뒤 한 번
                    bool thermo = Day.Thermometer && Rules.ThermometerUsable(v, Day) && _thermoBtn != null;
                    for (int pass = 0; pass < (thermo ? 2 : 1); pass++)
                    {
                        if (pass == 1) { _thermoBtn.onClick.Invoke(); yield return ThermoDone(); RebuildTerminal(); it = _ruleItems.FirstOrDefault(r => r.Kinds.Contains(Covers(v.Reason))); }
                        string when = thermo ? (pass == 0 ? " (온도계 전)" : " (온도계 후)") : "";
                        var exp = Contrast.Check(V, Day, _db, it.Kinds, _thermoUsed, StethoUsed);
                        if (!_inspect) SetInspect(true); // C255: 대조는 검사 모드에서만
                        it.Hit.GetComponent<Button>().onClick.Invoke(); // C213: 클릭 칸 = 표 한 줄
                        bool picked = _rulePick != null && _contrastCatch.gameObject.activeSelf;
                        string pickLine = _inspectLine.text;
                        string key = v.Reason + when;
                        bool shoot = one || !shotKeys.Contains(key);
                        if (shoot && !fontsDone) { yield return null; ck.Fonts($"{d}일차 매뉴얼 (항목 고름) · 테이블 덮개 · 안내 줄", _termContent, _contrastCatch.transform, _inspectLine.transform); } // 한 프레임 기다림: RebuildTerminal이 지운 DB 칸(프레임 끝에 사라짐)을 재지 않게
                        _contrastCatch.GetComponent<Button>().onClick.Invoke();
                        string line = _inspectLine.text, note = Note();
                        bool ok = picked && exp.Found && Rules.Item(exp.Reason) == Rules.Item(v.Reason)
                            && line == exp.Text && note == $"{ContrastTag} {it.Name} → {exp.Text}" && !_contrastCatch.gameObject.activeSelf && _rulePick == null;
                        ck.Expect(ok, $"{d}일차 {Who(v)} 사유 {v.Reason}{when} → 항목 「{it.Name}」 고름 \"{pickLine}\" → 테이블 → 안내 줄 \"{line}\" / 로그 \"{note}\"");
                        string shotName = "";
                        if (shoot)
                        {
                            SetLog(true);
                            if (!fontsDone) { ck.Fonts($"{d}일차 대조 뒤 안내 줄 · 대화 로그", _inspectLine.transform, _logPanel); fontsDone = true; }
                            yield return ck.Shot($"day{d}_{v.Reason}{(thermo ? (pass == 0 ? "_before" : "_after") : "")}", DropTime + DropStagger * 3 + 0.3f);
                            shotName = $"{ck.N:00}_day{d}_{v.Reason}{(thermo ? (pass == 0 ? "_before" : "_after") : "")}.png";
                            SetLog(false);
                            shotKeys.Add(key);
                        }
                        rows.AppendLine($"| {Fmt.ErrorText(v.Reason)}{when} | {d} | {Who(v)} | {Name(v.Correct)} | {Cell(it.Name)} | {Cell(line)} | {Cell(note)} | {(shotName == "" ? "—" : shotName)} | {(ok ? "통과" : "실패")} |");
                    }
                    yield return null;
                }

                // ③ seed K개 방문자 × 매뉴얼 항목 전부 (화면 없이 같은 계산)
                int total = 0, passN = 0, checks = 0, wrongPass = 0, wrongOther = 0, missed = 0, hints = 0;
                for (int s = 0; s < seeds; s++)
                {
                    var g = new VisitorGenerator(_db, s * 37 + d) { JinPassed = s % 2 == 0, JinDenied = s % 2 == 1, Story = new Week2State() };
                    foreach (var v in g.GenerateDay(Day).Where(Judged))
                    {
                        total++;
                        var m = Rules.Mismatches(v, Day, _db);
                        foreach (var item in items)
                        {
                            checks++;
                            var r = Contrast.Check(v, Day, _db, item.kinds, true, true);
                            if (r.Found && v.Correct == Verdict.Pass) { wrongPass++; log.AppendLine($"  실패 — {d}일차 seed {s} {Who(v)} 정답 통과인데 「{item.name}」 \"{r.Text}\""); }
                            else if (r.Found && !m.Contains(Rules.Item(r.Reason))) { wrongOther++; log.AppendLine($"  실패 — {d}일차 seed {s} {Who(v)} 사유 {v.Reason} 불일치 [{string.Join(", ", m)}]인데 「{item.name}」 \"{r.Text}\""); }
                            if (v.Correct == Verdict.Pass && Day.Thermometer)
                            {
                                var r0 = Contrast.Check(v, Day, _db, item.kinds, false, false);
                                if (r0.Found && r0.Text.Contains("온도계로 다시")) hints++;
                                else if (r0.Found) { wrongPass++; log.AppendLine($"  실패 — {d}일차 seed {s} {Who(v)} 정답 통과 · 온도계 전 「{item.name}」 \"{r0.Text}\""); }
                            }
                        }
                        if (v.Correct == Verdict.Pass) { passN++; continue; }
                        var own = items.FirstOrDefault(x => x.kinds.Contains(Covers(v.Reason)));
                        if (own.kinds == null || !Contrast.Check(v, Day, _db, own.kinds, true, true).Found) { missed++; log.AppendLine($"  실패 — {d}일차 seed {s} {Who(v)} 사유 {v.Reason}: 대조로 못 찾음"); }
                    }
                }
                wrongAll += wrongPass + wrongOther; missedAll += missed;
                ck.Expect(wrongPass == 0 && wrongOther == 0 && missed == 0, $"{d}일차 seed {seeds}개 방문자 {total}명 (정답 통과 {passN}) × 항목 → 대조 {checks}번: 통과인데 \"다르다\" {wrongPass} · 정답과 다른 \"다르다\" {wrongOther} · 사유 못 찾음 {missed} · 온도계 전 안내 {hints}");
                seedT.AppendLine($"| {d} | {total} | {passN} | {checks} | {wrongPass} | {wrongOther} | {missed} | {hints} |");
                yield return null;
            }

            File.WriteAllText(Path.Combine(dir, "contrastcheck_cover.txt"), cover.ToString());
            File.WriteAllText(Path.Combine(dir, "contrastcheck_reasons.txt"), rows.ToString());
            File.WriteAllText(Path.Combine(dir, "contrastcheck_seeds.txt"), seedT.ToString());
            log.AppendLine($"대조 불가 사유 {uncoveredAll}개 / 잘못된 \"다르다\" {wrongAll}건 / 사유 못 찾음 {missedAll}건 / 글자 {MinPx}px 미만 {ck.Below}개 / 실패 {ck.Fails}건");
            yield return EndCheck(dir, "contrastcheck_log.txt", log, stay);
        }

        // ───────────── C187 메인 메뉴 · ESC 메뉴 · 저장 → 종료 → 이어 하기 확인 (-menucheck <폴더>) ─────────────
        // 같은 폴더로 두 번 실행 (저장 파일 <폴더>/save.json 또는 -savefile):
        //   1번 (저장 없음): 메인 메뉴 → 새 게임 → 일차 선택 → N일차 K번째 방문자까지 진행 → Esc → ESC 메뉴 → 저장 → 처음으로(메인 메뉴)
        //        → 이어 하기 → Esc → 나가기 (게임 종료). N일차 방문자 순서를 menucheck_order.txt에 적음
        //   2번 (저장 있음): 메인 메뉴(이어 하기 켜짐) → 이어 하기 → 같은 일차 · 같은 방문자 번호 · 같은 방문자 순서인지 비교 → Esc → 처음으로 → 종료
        // 한 장면 (E9): -day N -visitor K (기본 2일차 3번째). -stay: 1번 실행에서 N일차 K번째 방문자에 ESC 메뉴를 연 채 멈춤
        // 글자 크기 목록 (X23, 기준 20px): 메인 메뉴 (저장 없음 · 있음) · 일차 선택 · ESC 메뉴 (저장 전 · 후)
        IEnumerator MenuCheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var ck = new CheckLog(dir);
            var log = ck.Log;
            int argDay = Mathf.Clamp(ArgInt("-day", 2), 1, _days.Count), argVisitor = Mathf.Max(1, ArgInt("-visitor", 3));
            bool stay = HasArg("-stay");
            string orderPath = Path.Combine(dir, "menucheck_order.txt");
            string logPath = Path.Combine(dir, "menucheck_log.txt");
            bool second = LoadSave() != null;
            string tag = second ? "2" : "1";
            ck.ShotStyle(wait: 0.4f, realtime: true, indent: "  ", prefix: $"run{tag}_");
            string State() => _overlay != null && _pause == null
                ? $"창 \"{OverlayTexts()}\""
                : $"{_header.text} / {_counter.text} / 방문자 {Who(V)} / 정답 {_ledger.CorrectCount} 실수 {_ledger.Mistakes} / 누적 {_runTotal} / seed {_seed} / 시간 배율 {Time.timeScale}";
            string Order() => string.Join(" | ", _visitors.Select((v, i) => $"{i + 1}:{Who(v)}:{Name(v.Correct)}"));
            // 실제 Esc 키 입력으로 ESC 메뉴를 엶 (키보드가 없으면 함수로 열고 기록)
            IEnumerator PressEsc()
            {
                var kb = Keyboard.current;
                if (kb != null)
                {
                    InputSystem.QueueStateEvent(kb, new UnityEngine.InputSystem.LowLevel.KeyboardState(Key.Escape));
                    yield return null; yield return null;
                    InputSystem.QueueStateEvent(kb, new UnityEngine.InputSystem.LowLevel.KeyboardState());
                    yield return null; yield return null;
                }
                if (_pause == null) { log.AppendLine(kb == null ? "  키보드 없음 → ESC 메뉴를 함수로 엶" : "  Esc 키 입력이 안 먹음 (창이 뒤에 있음 등) → ESC 메뉴를 함수로 엶"); OpenPause(); }
            }
            bool MainMenuShown() => _overlay != null && FindButton(_overlay, "NewGame") != null;

            yield return null; yield return null;
            log.AppendLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] 실행 {tag} / 화면 {Screen.width}x{Screen.height} / 저장 파일 {_savePath} 있음 {File.Exists(_savePath)} / 목표 {argDay}일차 {argVisitor}번째 방문자");
            ck.Expect(MainMenuShown(), "시작 화면 = 메인 메뉴 (새 게임 · 이어 하기 · 종료)");
            log.AppendLine("  메인 메뉴 버튼: " + OverlayButtons());

            if (!second)
            {
                var cont = FindButton(_overlay, "Continue");
                ck.Expect(cont != null && !cont.interactable, "저장 없음 → 이어 하기 꺼짐");
                ck.Fonts("메인 메뉴 (저장 없음)", _overlay);
                yield return ck.Shot("main_menu_no_save");
                ck.Press(_overlay, "NewGame");
                ck.Expect(_overlay != null && FindButton(_overlay, $"Day{argDay}") != null && FindButton(_overlay, "Back") != null, "새 게임 → 일차 선택 화면 (뒤로 버튼)");
                ck.Fonts("일차 선택 (새 게임)", _overlay);
                yield return ck.Shot("new_game_day_select");
                ck.Press(_overlay, $"Day{argDay}");
                ck.Press(_overlay, "Start");
                // K번째 방문자까지: 앞 방문자는 정답으로 처리 (대사는 넘김)
                for (int guard = 0; guard < 3000 && _overlay == null && _vi < argVisitor - 1 && _vi < _visitors.Count - 1; guard++)
                {
                    if (_talking) { _talkSkip = true; yield return null; continue; }
                    if (!_decided) Decide(V.Correct);
                    Next();
                    yield return null;
                }
                ck.Expect(_overlay == null && _vi == argVisitor - 1, $"{argDay}일차 {argVisitor}번째 방문자 도착 (지금 {_vi + 1}번째)");
                string order = Order();
                string before = State();
                log.AppendLine("  저장 직전: " + before);
                log.AppendLine("  방문자 순서: " + order);
                File.WriteAllText(orderPath, $"{_dayIndex}\n{_vi}\n{_seed}\n{order}\n");
                yield return ck.Shot("before_esc", DropTime + DropStagger * 3 + 0.3f);

                yield return PressEsc();
                ck.Expect(_pause != null && Time.timeScale == 0f, "Esc → ESC 메뉴 열림 · 시간 멈춤");
                log.AppendLine("  ESC 메뉴 버튼: " + (_pause == null ? "" : string.Join(", ", _pause.GetComponentsInChildren<Button>().Select(b => b.GetComponentInChildren<Text>()?.text))));
                ck.Fonts("ESC 메뉴", _pause);
                yield return ck.Shot("esc_menu");
                if (stay) { File.WriteAllText(logPath, log.ToString()); yield break; }

                // C196: 저장 → 칸 고르기 → 칸 1 (빈 칸 → 바로 저장) → 뒤로 → 처음으로
                ck.Press(_pause, "Save");
                ck.Press(_slotRoot, "Slot1");
                var saved = LoadSlot(1);
                ck.Expect(saved != null && saved.DayIndex == _dayIndex && saved.InDay && saved.VisitorIndex == _vi && saved.Seed == _seed,
                    $"저장 → 칸 1 파일 {SaveDataText(saved)}");
                log.AppendLine("  저장 문구: " + _slotMsg?.text);
                if (File.Exists(SlotPath(1))) log.AppendLine("  저장 파일: " + File.ReadAllText(SlotPath(1)).Replace("\n", " "));
                ck.Fonts("ESC 메뉴 (저장 뒤 칸 목록)", _pause);
                yield return ck.Shot("esc_saved");
                ck.Press(_slotRoot, "Back");

                ck.Press(_pause, "Home");
                yield return null;
                ck.Expect(_pause == null && Time.timeScale == 1f && MainMenuShown(), "처음으로 → ESC 메뉴 닫힘 · 메인 메뉴");
                cont = FindButton(_overlay, "Continue");
                ck.Expect(cont != null && cont.interactable, "저장 있음 → 이어 하기 켜짐");
                ck.Fonts("메인 메뉴 (저장 있음)", _overlay);
                yield return ck.Shot("home_main_menu");

                // 처음으로 뒤 같은 실행에서 이어 하기 → Esc → 나가기
                ck.Press(_overlay, "Continue");
                yield return null;
                ck.Expect(_overlay == null && _vi == argVisitor - 1 && Order() == order, $"같은 실행에서 이어 하기 → {State()}");
                yield return PressEsc();
                ck.Expect(_pause != null, "Esc → ESC 메뉴 (나가기 전)");
                yield return ck.Shot("esc_before_quit");
                log.AppendLine($"  나가기 누름 → 게임 종료 (다음 실행 2에서 이어 하기 확인) / 실패 {ck.Fails}건 / 글자 {MinPx}px 미만 {ck.Below}개");
                File.WriteAllText(logPath, log.ToString());
                ck.Press(_pause, "Quit");
                yield break;
            }

            // ── 실행 2: 종료 뒤 다시 켬 → 이어 하기 ──
            var save = LoadSave();
            ck.Expect(FindButton(_overlay, "Continue") is { interactable: true }, $"저장 있음 → 이어 하기 켜짐 ({SaveDataText(save)})");
            ck.Fonts("메인 메뉴 (다시 켬)", _overlay);
            yield return ck.Shot("restart_main_menu");
            ck.Press(_overlay, "Continue");
            yield return null;
            log.AppendLine("  이어 한 뒤: " + State());
            string[] prev = File.Exists(orderPath) ? File.ReadAllLines(orderPath) : Array.Empty<string>();
            if (prev.Length >= 4)
            {
                ck.Expect(_dayIndex.ToString() == prev[0], $"같은 일차 (저장 {int.Parse(prev[0]) + 1}일차 / 지금 {_dayIndex + 1}일차)");
                ck.Expect(_vi.ToString() == prev[1], $"같은 방문자 번호 (저장 {int.Parse(prev[1]) + 1}번째 / 지금 {_vi + 1}번째)");
                ck.Expect(Order() == prev[3], "같은 방문자 순서");
                log.AppendLine("  저장 때 순서: " + prev[3]);
                log.AppendLine("  지금 순서:   " + Order());
            }
            else ck.Expect(false, "menucheck_order.txt 없음 (실행 1을 같은 폴더로 먼저)");
            yield return ck.Shot("restart_after_continue", DropTime + DropStagger * 3 + 0.3f);
            yield return PressEsc();
            ck.Press(_pause, "Home");
            yield return null;
            ck.Expect(MainMenuShown(), "Esc → 처음으로 → 메인 메뉴");
            yield return ck.Shot("restart_home");
            log.AppendLine($"  메인 메뉴 종료 누름 / 실패 {ck.Fails}건 / 글자 {MinPx}px 미만 {ck.Below}개");
            File.AppendAllText(logPath, log.ToString());
            ck.Press(_overlay, "Quit");
        }

        // ───────────── C214 ESC 설정 창 확인 (-settingscheck <폴더>) ─────────────
        // 같은 폴더로 두 번 실행. 설정 키는 "settingscheck.tmp." 앞말 (실제 플레이 설정은 그대로, -settingskey X면 "X" + "tmp.")
        //   C274: 원래 앞말 키는 읽기만 하고 안 씀 → 강제로 꺼져도 실행 전 저장값 그대로. 예외가 나면 기록하고 임시 키를 지운 뒤 종료 코드 1로 끔
        //   1번 (폴더에 settingscheck_state.txt 없음 · "done"): 메인 메뉴 → 새 게임 → N일차 K번째 방문자 → 서류 펼침 → Esc = 서류만 닫힘 (ESC 메뉴 안 뜸)
        //        → 로그 열기 → Esc = 로그만 닫힘 → Esc = ESC 메뉴 (시간 멈춤 · 게임 시각 그대로) → 설정 → 음량 · 말풍선 속도 · 화면 모드 · 해상도 바꿈
        //        → 실제 소리 크기 (AudioListener · 효과음 AudioSource) 확인 → Esc = 메뉴 → Esc = 닫힘 (시간 다시 감) → 나가기
        //   2번: 다시 켬 → 켜자마자 소리 크기 · 설정 값이 1번 값 그대로인지 → N일차 → Esc → 설정 창 표시 값 확인 → 설정 키 지움 → 종료
        // 한 장면 (E9): -day N -visitor K (기본 2일차 3번째). -stay: 1번 실행에서 설정 창을 연 채 멈춤
        //   C274: -visitor가 없고 3번째가 서류를 안 냈으면 서류를 낸 다음 방문자로 감. -visitor K가 서류 0장이면 서류 펼침 확인만 건너뜀
        //   -settingsbreak throw|hang: 1번 실행에서 바꾼 값을 저장한 뒤 일부러 예외를 냄 | 멈춰 있음 (저장값이 그대로인지 보는 용도)
        // 글자 크기 목록 (X23, 기준 20px, 1920×1080 창): ESC 메뉴 · 설정 창 (처음 · 바꾼 뒤 · 다시 켠 뒤)
        const string SettingsTmp = "tmp.";
        // 이 확인 실행이 쓰는 임시 키 앞말 (Awake에서 씀). 다른 실행이면 null
        static string SettingsCheckKey() => ArgStr("-settingscheck") == null ? null : (ArgStr("-settingskey") ?? "settingscheck.") + SettingsTmp;
        // 원래 앞말에 저장돼 있는 값 (읽기만)
        static string SettingsSaved()
        {
            string p = ArgStr("-settingskey") ?? "settingscheck.";
            string F(string k) => PlayerPrefs.HasKey(p + k) ? PlayerPrefs.GetFloat(p + k).ToString() : "없음";
            string I(string k) => PlayerPrefs.HasKey(p + k) ? PlayerPrefs.GetInt(p + k).ToString() : "없음";
            return $"\"{p}\" {F("master")}|{F("bgm")}|{F("sfx")}|{I("talk")}|{I("fullscreen")}|{I("resw")}|{I("resh")}";
        }

        // 확인 순서를 한 단계씩 돌림. 안쪽 코루틴에서 난 예외도 여기서 잡음 (Unity에 맡기면 바깥이 끝없이 기다림)
        IEnumerator SettingsCheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var ck = new CheckLog(dir);
            string saved = SettingsSaved();
            var steps = new Stack<IEnumerator>();
            steps.Push(SettingsCheckSteps(dir, ck, saved));
            while (steps.Count > 0)
            {
                object wait;
                try
                {
                    if (!steps.Peek().MoveNext()) { steps.Pop(); continue; }
                    wait = steps.Peek().Current;
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                    GameSettings.ClearKeys(); // 임시 키만
                    ck.Expect(false, $"예외로 멈춤: {e.GetType().Name}: {e.Message}");
                    ck.Expect(SettingsSaved() == saved, $"실행 전 저장값 그대로 (전 {saved} / 지금 {SettingsSaved()})");
                    ck.Log.AppendLine($"  임시 키 지움 · 종료 코드 1 / 실패 {ck.Fails}건");
                    File.AppendAllText(Path.Combine(dir, "settingscheck_log.txt"), ck.Log.ToString());
                    File.WriteAllText(Path.Combine(dir, "settingscheck_state.txt"), "done\n"); // 다음 실행은 다시 1번부터
                    Time.timeScale = 1f;
                    Application.Quit(1);
                    yield break;
                }
                if (wait is IEnumerator inner && wait is not CustomYieldInstruction) { steps.Push(inner); continue; }
                yield return wait;
            }
        }

        IEnumerator SettingsCheckSteps(string dir, CheckLog ck, string saved)
        {
            var log = ck.Log;
            int argDay = Mathf.Clamp(ArgInt("-day", 2), 1, _days.Count), argVisitor = Mathf.Max(1, ArgInt("-visitor", 3));
            bool stay = HasArg("-stay"), anyVisitor = ArgStr("-visitor") == null;
            string statePath = Path.Combine(dir, "settingscheck_state.txt");
            string logPath = Path.Combine(dir, "settingscheck_log.txt");
            bool second = File.Exists(statePath) && File.ReadAllText(statePath).Trim() != "done";
            string tag = second ? "2" : "1";
            ck.ShotStyle(wait: 0.4f, realtime: true, indent: "  ", prefix: $"run{tag}_");
            // 실제 Esc 키 한 번 (안 먹으면 Update와 같은 OnEsc를 부르고 기록)
            IEnumerator Esc()
            {
                int before = _escCount;
                var kb = Keyboard.current;
                if (kb != null)
                {
                    InputSystem.QueueStateEvent(kb, new UnityEngine.InputSystem.LowLevel.KeyboardState(Key.Escape));
                    yield return null; yield return null;
                    InputSystem.QueueStateEvent(kb, new UnityEngine.InputSystem.LowLevel.KeyboardState());
                    yield return null; yield return null;
                }
                if (_escCount == before) { log.AppendLine("  Esc 키 입력이 안 먹음 → Update와 같은 OnEsc 부름"); OnEsc(); }
            }
            string Values() => $"전체 {GameSettings.Master:0.00} · 배경음 {GameSettings.Bgm:0.00} · 효과음 {GameSettings.Sfx:0.00} · 대사 {GameSettings.TalkNames[GameSettings.TalkSpeed]} (배율 {GameSettings.TalkScale}) · {(GameSettings.Fullscreen ? "전체 화면" : "창")} · 해상도 {GameSettings.Resolution.x}x{GameSettings.Resolution.y}";
            string Sound() => $"AudioListener.volume {AudioListener.volume:0.00} · 효과음 AudioSource.volume {_audio.volume:0.00}";
            // C246: 이 확인 실행도 스피커로 소리가 나가지 않음. 있는 AudioSource를 모두 찍음
            void Silent(string when)
            {
                var all = Resources.FindObjectsOfTypeAll<AudioSource>();
                string each = string.Join(" / ", all.Select(a => $"{a.name} mute {a.mute} · 멈춤 무시 {a.ignoreListenerPause}"));
                ck.Expect(GameSettings.Mute && AudioListener.pause && _audio.mute && all.All(a => a.mute || !a.ignoreListenerPause),
                    $"{when} 소리 끔: 전체 재생 멈춤 {AudioListener.pause} · 재생 AudioSource mute {_audio.mute} · AudioSource {all.Length}개 ({each})");
            }
            IEnumerator StartDay()
            {
                ck.Press(_overlay, "NewGame");
                ck.Press(_overlay, $"Day{argDay}");
                ck.Press(_overlay, "Start");
                // C274: 서류를 안 낸 방문자(무작위)면 펼칠 서류가 없음 → -visitor로 고르지 않았으면 서류를 낸 다음 방문자까지
                for (int guard = 0; guard < 3000 && _overlay == null && (_vi < argVisitor - 1 || anyVisitor && _smallDocs.Count == 0) && _vi < _visitors.Count - 1; guard++)
                {
                    if (_talking) { _talkSkip = true; yield return null; continue; }
                    if (!_decided) Decide(V.Correct);
                    Next();
                    yield return null;
                }
                for (int guard = 0; guard < 600 && _talking; guard++) { _talkSkip = true; yield return null; }
                yield return new WaitForSecondsRealtime(DropTime + DropStagger * 3 + 0.3f);
            }

            yield return null; yield return null;
            log.AppendLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] 실행 {tag} / 화면 {Screen.width}x{Screen.height} / 설정 키 앞말 \"{GameSettings.Prefix}\" / 목표 {argDay}일차 {argVisitor}번째 방문자");
            log.AppendLine($"  실행 전 저장값: {saved} / seed {_seed}");
            log.AppendLine("  켰을 때 설정: " + Values());
            log.AppendLine("  켰을 때 소리: " + Sound());
            Silent("켰을 때");

            if (!second)
            {
                GameSettings.ClearKeys(); // 지난 확인 실행의 남은 값 지움 (이 앞말 키만)
                GameSettings.Load();
                GameSettings.ApplyAudio(_audio);
                log.AppendLine("  기본값: " + Values());
                yield return StartDay();
                ck.Expect(_overlay == null && (_vi == argVisitor - 1 || anyVisitor && _vi >= argVisitor), $"{argDay}일차 {argVisitor}번째 방문자 도착 (지금 {_vi + 1}번째{(_vi >= argVisitor ? ", 앞 방문자가 서류를 안 내 넘어감" : "")})");

                // 서류 펼침 → Esc = 서류만 닫힘
                if (_smallDocs.Count == 0) log.AppendLine("  건너뜀 — 서류 펼침 · Esc로 서류 닫기 (이 방문자는 서류 0장)");
                else
                {
                    OpenDoc(0);
                    ck.Expect(DocOpen, $"서류 펼침 (작은 서류 {_smallDocs.Count}장)");
                    yield return ck.Shot("doc_open");
                    yield return Esc();
                    ck.Expect(!DocOpen && _pause == null, $"서류 열린 상태 Esc → 서류만 닫힘 (서류 {(DocOpen ? "열림" : "닫힘")} · ESC 메뉴 {(_pause == null ? "없음" : "열림")})");
                }
                // 로그 열기 → Esc = 로그만 닫힘
                SetLog(true);
                ck.Expect(LogOpen, "대화 로그 열림");
                yield return Esc();
                ck.Expect(!LogOpen && _pause == null, $"로그 열린 상태 Esc → 로그만 닫힘 (로그 {(LogOpen ? "열림" : "닫힘")} · ESC 메뉴 {(_pause == null ? "없음" : "열림")})");
                yield return ck.Shot("after_esc_closes");

                // 아무것도 안 열림 → Esc = ESC 메뉴 · 시간 멈춤
                yield return Esc();
                ck.Expect(_pause != null && Time.timeScale == 0f, "아무것도 안 열린 상태 Esc → ESC 메뉴 열림 · Time.timeScale 0");
                float t0 = Time.time;
                yield return new WaitForSecondsRealtime(1f);
                ck.Expect(Mathf.Abs(Time.time - t0) < 0.001f, $"ESC 메뉴 1초(실제 시간) 동안 게임 시각 그대로 ({t0:0.000} → {Time.time:0.000})");
                log.AppendLine("  ESC 메뉴 버튼: " + ButtonsText(_pause));
                ck.Expect(new[] { "Resume", "Save", "Load", "Settings", "Home", "Quit" }.All(b => FindButton(_pause, b) != null), "ESC 메뉴 6버튼 (계속하기 · 저장 · 불러오기 · 설정 · 처음으로 · 나가기)");
                ck.Fonts("ESC 메뉴", _pause);
                yield return ck.Shot("esc_menu");

                // 설정 창
                ck.Press(_pause, "Settings");
                ck.Expect(_settingsRoot != null && _pauseSub, "설정 → 설정 창");
                log.AppendLine("  설정 창 버튼: " + ButtonsText(_settingsRoot));
                ck.Expect(new[] { "Master", "Bgm", "Sfx" }.All(k => _settingSliders.ContainsKey(k)), "음량 슬라이더 3개 (전체 · 배경음 · 효과음)");
                ck.Fonts("설정 창 (기본값)", _settingsRoot);
                yield return ck.Shot("settings_default");
                if (stay) { File.WriteAllText(logPath, log.ToString()); yield break; }
                t0 = Time.time;
                yield return new WaitForSecondsRealtime(0.5f);
                ck.Expect(Mathf.Abs(Time.time - t0) < 0.001f && Time.timeScale == 0f, "설정 창 열린 동안 게임 시각 그대로 · 시간 멈춤");

                _settingSliders["Master"].value = 0.5f;
                _settingSliders["Bgm"].value = 0.3f;
                _settingSliders["Sfx"].value = 0.7f;
                ck.Expect(Mathf.Approximately(AudioListener.volume, 0.5f) && Mathf.Approximately(_audio.volume, 0.7f), $"슬라이더 → 실제 소리 크기 ({Sound()})");
                Silent("슬라이더 바꾼 뒤");
                ck.Press(_settingsRoot, "TalkFast");
                ck.Press(_settingsRoot, "Windowed");
                ck.Press(_settingsRoot, "ResPrev");
                ck.Expect(GameSettings.TalkSpeed == 2 && !GameSettings.Fullscreen, "말풍선 속도 빠름 · 화면 모드 창 고름");
                ck.Expect(FindButton(_settingsRoot, "TalkFast")?.GetComponent<Image>().color == Ui.PassGreen && FindButton(_settingsRoot, "Windowed")?.GetComponent<Image>().color == Ui.PassGreen, "고른 칸 초록 표시");
                log.AppendLine("  바꾼 값: " + Values());
                ck.Fonts("설정 창 (바꾼 뒤)", _settingsRoot);
                yield return ck.Shot("settings_changed");
                string breakAt = ArgStr("-settingsbreak");
                if (breakAt != null)
                {
                    GameSettings.Save();
                    log.AppendLine($"  일부러 멈춤 ({breakAt})");
                    if (breakAt == "throw") throw new InvalidOperationException("-settingsbreak throw");
                    File.WriteAllText(logPath, log.ToString());
                    while (true) yield return null;
                }

                // Esc = 메뉴 → Esc = 닫힘
                yield return Esc();
                ck.Expect(_pause != null && _settingsRoot == null && !_pauseSub, "설정 창 Esc → ESC 메뉴로");
                yield return Esc();
                ck.Expect(_pause == null && Time.timeScale == 1f, "Esc → ESC 메뉴 닫힘 · 시간 다시 감");
                t0 = Time.time;
                yield return new WaitForSecondsRealtime(0.5f);
                ck.Expect(Time.time - t0 > 0.3f, $"닫은 뒤 게임 시각 흐름 ({t0:0.000} → {Time.time:0.000})");
                File.WriteAllText(statePath, $"{GameSettings.Master}\n{GameSettings.Bgm}\n{GameSettings.Sfx}\n{GameSettings.TalkSpeed}\n{(GameSettings.Fullscreen ? 1 : 0)}\n{GameSettings.ResW}\n{GameSettings.ResH}\n");
                ck.Expect(SettingsSaved() == saved, $"실행 전 저장값 그대로 ({SettingsSaved()})");
                log.AppendLine($"  나가기 (다음 실행 2에서 유지 확인) / 실패 {ck.Fails}건 / 글자 {MinPx}px 미만 {ck.Below}개");
                File.WriteAllText(logPath, log.ToString());
                yield return Esc();
                ck.Press(_pause, "Quit");
                yield break;
            }

            // ── 실행 2: 다시 켬 → 값 유지 ──
            var prev = File.ReadAllLines(statePath);
            string want = string.Join("|", prev.Take(7));
            string now = $"{GameSettings.Master}|{GameSettings.Bgm}|{GameSettings.Sfx}|{GameSettings.TalkSpeed}|{(GameSettings.Fullscreen ? 1 : 0)}|{GameSettings.ResW}|{GameSettings.ResH}";
            ck.Expect(want == now, $"다시 켬 → 설정 값 유지 (저장 {want} / 지금 {now})");
            ck.Expect(Mathf.Approximately(AudioListener.volume, 0.5f) && Mathf.Approximately(_audio.volume, 0.7f), $"다시 켬 → 소리 크기 유지 ({Sound()})");
            yield return StartDay();
            yield return Esc();
            ck.Press(_pause, "Settings");
            var sl = _settingSliders;
            ck.Expect(sl.Count == 3 && Mathf.Approximately(sl["Master"].value, 0.5f) && Mathf.Approximately(sl["Bgm"].value, 0.3f) && Mathf.Approximately(sl["Sfx"].value, 0.7f)
                && FindButton(_settingsRoot, "TalkFast")?.GetComponent<Image>().color == Ui.PassGreen && FindButton(_settingsRoot, "Windowed")?.GetComponent<Image>().color == Ui.PassGreen,
                "설정 창 표시 = 저장 값 (슬라이더 50 · 30 · 70% · 빠름 · 창)");
            ck.Fonts("설정 창 (다시 켠 뒤)", _settingsRoot);
            yield return ck.Shot("settings_restart");
            ClosePause(); // 설정 창이 닫힐 때 값을 저장하므로 키를 지우기 전에 닫음 (C274, 전에는 지운 키가 다시 생김)
            GameSettings.ClearKeys();
            ck.Expect(SettingsSaved() == saved, $"실행 전 저장값 그대로 ({SettingsSaved()})");
            File.WriteAllText(statePath, "done\n"); // 다음 실행은 다시 1번부터
            log.AppendLine($"  설정 키 지움 · 종료 / 실패 {ck.Fails}건 / 글자 {MinPx}px 미만 {ck.Below}개");
            File.AppendAllText(logPath, log.ToString());
            QuitGame();
        }

        // ───────────── C196 저장 칸 여러 개 · 불러오기 확인 (-slotcheck <폴더>) ─────────────
        // 같은 폴더로 두 번 실행 (저장 파일 <폴더>/save.json · save_slot1~3.json). 폴더에 저장 칸 파일이 없으면 실행 1, 있으면 실행 2
        //   1번: 메인 메뉴(4버튼) → 새 게임 → N일차 K번째 방문자 → Esc → 저장 → 칸 1 → 방문자 처리(자동 저장) → 칸 1 그대로?
        //        → K2번째 방문자 → 저장 → 칸 2 → 칸 1 덮어쓰기 확인 → 취소 → 방문자 처리(자동 저장) → 칸 1 · 2 그대로?
        //        → Esc → 불러오기 → 칸 1 (같은 일차 · 방문자 번호 · 순서) → Esc → 불러오기 → 칸 2 (다른 지점) → 처음으로
        //        → 메인 메뉴 이어 하기 = 가장 최근(자동 저장) → 메인 메뉴 불러오기 → 칸 2 → Esc → 나가기
        //   2번: 다시 켬 → 메인 메뉴 불러오기 → 칸 1 · 칸 2 각각 저장 때와 같은 지점인지
        // 한 장면 (E9): -day N -visitor K -visitor2 K2 (기본 2일차 2번째 · 4번째). -stay: 실행 1에서 저장 칸 고르기 화면을 연 채 멈춤
        // 글자 크기 목록 (X23, 기준 20px): 메인 메뉴 · 불러오기 칸 목록 · ESC 메뉴 · 저장 칸 고르기 · 덮어쓰기 확인
        IEnumerator SlotCheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var ck = new CheckLog(dir);
            var log = ck.Log;
            int argDay = Mathf.Clamp(ArgInt("-day", 2), 1, _days.Count);
            int k1 = Mathf.Max(1, ArgInt("-visitor", 2));
            int k2 = Mathf.Max(k1 + 1, ArgInt("-visitor2", k1 + 2));
            bool stay = HasArg("-stay");
            string statePath = Path.Combine(dir, "slotcheck_state.txt");
            string logPath = Path.Combine(dir, "slotcheck_log.txt");
            bool second = LoadSlot(1) != null || LoadSlot(2) != null;
            string tag = second ? "2" : "1";
            ck.ShotStyle(wait: 0.4f, realtime: true, indent: "  ", prefix: $"run{tag}_");
            string Order() => _visitors == null ? "" : string.Join(" | ", _visitors.Select((v, i) => $"{i + 1}:{Who(v)}:{Name(v.Correct)}"));
            string Point() => $"{_dayIndex}|{_vi}|{_seed}|{_ledger.CorrectCount}|{_ledger.Mistakes}";
            string PointText(string p) { var a = p.Split('|'); return a.Length < 5 ? p : $"{Fmt.DayName(int.Parse(a[0]) + 1)} {int.Parse(a[1]) + 1}번째 방문자 · seed {a[2]} · 정답 {a[3]} 실수 {a[4]}"; }
            string File1() => File.Exists(SlotPath(1)) ? File.ReadAllText(SlotPath(1)) : "";
            string File2() => File.Exists(SlotPath(2)) ? File.ReadAllText(SlotPath(2)) : "";
            IEnumerator EscKey(bool down)
            {
                var kb = Keyboard.current;
                if (kb == null) yield break;
                InputSystem.QueueStateEvent(kb, down ? new UnityEngine.InputSystem.LowLevel.KeyboardState(Key.Escape) : new UnityEngine.InputSystem.LowLevel.KeyboardState());
                yield return null; yield return null;
            }
            // 실제 Esc 키로 ESC 메뉴 열기 (안 먹으면 함수로 열고 기록)
            IEnumerator OpenEsc()
            {
                yield return EscKey(true); yield return EscKey(false);
                if (_pause == null) { log.AppendLine("  Esc 키 입력이 안 먹음 → ESC 메뉴를 함수로 엶"); OpenPause(); }
            }
            // 실제 Esc 키로 ESC 메뉴 닫기 (칸 고르기면 메뉴로 → 한 번 더)
            IEnumerator CloseEsc()
            {
                for (int i = 0; i < 2 && _pause != null; i++) { yield return EscKey(true); yield return EscKey(false); }
                if (_pause != null) { log.AppendLine("  Esc 키 입력이 안 먹음 → ESC 메뉴를 함수로 닫음"); ClosePause(); }
            }
            // 방문자를 정답으로 처리하며 target번째(0부터) 방문자까지 (대사는 넘김). 처리할 때마다 자동 저장됨
            IEnumerator GoTo(int target)
            {
                for (int guard = 0; guard < 3000 && _overlay == null && _vi < target && _vi < _visitors.Count - 1; guard++)
                {
                    if (_talking) { _talkSkip = true; yield return null; continue; }
                    if (!_decided) Decide(V.Correct);
                    Next();
                    yield return null;
                }
            }
            IEnumerator LoadSlotFromEsc(int k)
            {
                yield return OpenEsc();
                ck.Press(_pause, "Load");
                ck.Expect(_pauseSub && FindButton(_slotRoot, "SlotAuto") != null && FindButton(_slotRoot, $"Slot{k}") is { interactable: true }, $"ESC 메뉴 불러오기 → 칸 목록 (자동 저장 · 칸 1~3), 칸 {k} 켜짐");
                ck.Press(_slotRoot, $"Slot{k}");
                yield return null;
            }

            yield return null; yield return null;
            log.AppendLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] 실행 {tag} / 화면 {Screen.width}x{Screen.height} / 자동 저장 {_savePath} / 목표 {argDay}일차 칸 1 = {k1}번째 · 칸 2 = {k2}번째 방문자");
            log.AppendLine("  메인 메뉴 버튼: " + ButtonsText(_overlay));
            ck.Expect(new[] { "NewGame", "Continue", "Load", "Quit" }.All(b => FindButton(_overlay, b) != null) && _overlay.GetComponentsInChildren<Button>().Length == 4,
                "메인 메뉴 4버튼 (새 게임 · 이어 하기 · 불러오기 · 종료)");

            if (!second)
            {
                ck.Expect(FindButton(_overlay, "Load") is { interactable: false } && FindButton(_overlay, "Continue") is { interactable: false }, "저장 없음 → 이어 하기 · 불러오기 꺼짐");
                ck.Fonts("메인 메뉴 (저장 없음)", _overlay);
                yield return ck.Shot("main_menu_no_save");
                ck.Press(_overlay, "NewGame");
                ck.Press(_overlay, $"Day{argDay}");
                ck.Press(_overlay, "Start");
                yield return GoTo(k1 - 1);
                ck.Expect(_overlay == null && _vi == k1 - 1, $"{argDay}일차 {k1}번째 방문자 도착 (지금 {_vi + 1}번째)");
                string order = Order(), p1 = Point();
                log.AppendLine("  방문자 순서: " + order);
                yield return ck.Shot("slot1_point", DropTime + DropStagger * 3 + 0.3f);

                // ESC 메뉴 (4버튼) → 저장 → 칸 고르기 → 칸 1
                yield return OpenEsc();
                log.AppendLine("  ESC 메뉴 버튼: " + ButtonsText(_pause));
                ck.Expect(_pause != null && Time.timeScale == 0f && new[] { "Resume", "Save", "Load", "Settings", "Home", "Quit" }.All(b => FindButton(_pause, b) != null) && _pause.GetComponentsInChildren<Button>().Length == 6,
                    "Esc → ESC 메뉴 6버튼 (계속하기 · 저장 · 불러오기 · 설정 · 처음으로 · 나가기, C214) · 시간 멈춤");
                ck.Fonts("ESC 메뉴", _pause);
                yield return ck.Shot("esc_menu");
                ck.Press(_pause, "Save");
                log.AppendLine("  저장 칸 고르기 버튼: " + ButtonsText(_slotRoot));
                ck.Expect(_pauseSub && FindButton(_slotRoot, "Slot1") != null && FindButton(_slotRoot, "Slot3") != null && FindButton(_slotRoot, "SlotAuto") == null, "저장 → 칸 고르기 (칸 1~3, 자동 저장 칸 없음)");
                ck.Fonts("저장 칸 고르기 (빈 칸)", _pause);
                yield return ck.Shot("save_slot_pick");
                if (stay) { File.WriteAllText(logPath, log.ToString()); yield break; }
                ck.Press(_slotRoot, "Slot1");
                var s1 = LoadSlot(1);
                ck.Expect(s1 != null && s1.DayIndex == _dayIndex && s1.InDay && s1.VisitorIndex == k1 - 1 && s1.Seed == _seed, $"칸 1 저장 → {SaveDataText(s1)}");
                log.AppendLine("  저장 문구: " + _slotMsg?.text);
                ck.Fonts("저장 칸 고르기 (칸 1 저장 뒤)", _pause);
                yield return ck.Shot("slot1_saved");
                string f1 = File1();
                var autoBefore = LoadSlot(0);

                // 방문자 처리 → 자동 저장 → 칸 1 그대로
                yield return CloseEsc();
                ck.Expect(_pause == null && Time.timeScale == 1f, "Esc 두 번 → 칸 고르기 → 메뉴 → 닫힘");
                yield return GoTo(k1);
                var auto1 = LoadSlot(0);
                ck.Expect(auto1 != null && auto1.InDay && auto1.VisitorIndex == k1 && auto1.DayIndex == argDay - 1, $"방문자 처리 → 자동 저장 발생 (자동 저장 {SaveDataText(autoBefore)} → {SaveDataText(auto1)})");
                ck.Expect(File1() == f1, "자동 저장 뒤 칸 1 내용 그대로");

                // K2번째 방문자 → 칸 2
                yield return GoTo(k2 - 1);
                ck.Expect(_overlay == null && _vi == k2 - 1, $"{argDay}일차 {k2}번째 방문자 도착 (지금 {_vi + 1}번째)");
                string order2 = Order(), p2 = Point();
                yield return OpenEsc();
                ck.Press(_pause, "Save");
                ck.Press(_slotRoot, "Slot2");
                var s2 = LoadSlot(2);
                ck.Expect(s2 != null && s2.VisitorIndex == k2 - 1 && s2.DayIndex == _dayIndex, $"칸 2 저장 → {SaveDataText(s2)}");
                ck.Expect(File1() == f1, "칸 2 저장 뒤 칸 1 내용 그대로");
                string f2 = File2();
                // 차 있는 칸 1 → 덮어쓰기 확인 → 취소
                ck.Press(_slotRoot, "Slot1");
                ck.Expect(FindButton(_slotRoot, "Yes") != null && FindButton(_slotRoot, "No") != null, "차 있는 칸 1 → 덮어쓰기 확인 (덮어쓰기 · 취소)");
                ck.Fonts("덮어쓰기 확인", _pause);
                yield return ck.Shot("overwrite_confirm");
                ck.Press(_slotRoot, "No");
                ck.Expect(File1() == f1 && FindButton(_slotRoot, "Slot1") != null, "취소 → 칸 1 그대로 · 칸 고르기로 돌아옴");
                ck.Fonts("저장 칸 고르기 (칸 1 · 2 찬 뒤)", _pause);
                yield return ck.Shot("save_slot_pick_filled");
                yield return CloseEsc();

                // 방문자 처리 → 자동 저장 → 칸 1 · 2 그대로
                yield return GoTo(k2);
                var auto2 = LoadSlot(0);
                ck.Expect(auto2 != null && auto2.VisitorIndex == k2, $"방문자 처리 → 자동 저장 발생 ({SaveDataText(auto2)})");
                ck.Expect(File1() == f1 && File2() == f2, "자동 저장 뒤 칸 1 · 칸 2 내용 그대로");
                log.AppendLine("  칸 1 파일: " + f1.Replace("\n", " "));
                log.AppendLine("  칸 2 파일: " + f2.Replace("\n", " "));

                // 게임 중 ESC 메뉴 불러오기 → 칸 1
                yield return OpenEsc();
                ck.Press(_pause, "Load");
                ck.Fonts("불러오기 칸 목록 (게임 중)", _pause);
                yield return ck.Shot("esc_load_list");
                ck.Press(_slotRoot, "Slot1");
                yield return null;
                ck.Expect(_pause == null && _overlay == null && Time.timeScale == 1f, "칸 1 불러오기 → ESC 메뉴 닫힘 · 게임 화면");
                ck.Expect(Point() == p1, $"칸 1 불러오기 → 같은 일차 · 방문자 번호 · 판정 수 (저장 {PointText(p1)} / 지금 {PointText(Point())})");
                ck.Expect(Order() == order, "칸 1 불러오기 → 같은 방문자 순서");
                yield return ck.Shot("after_load_slot1", DropTime + DropStagger * 3 + 0.3f);

                // 칸 2 → 다른 지점
                yield return LoadSlotFromEsc(2);
                ck.Expect(Point() == p2 && Order() == order2, $"칸 2 불러오기 → 칸 2 지점 (저장 {PointText(p2)} / 지금 {PointText(Point())})");
                ck.Expect(p1 != p2, $"칸 1 · 칸 2 서로 다른 지점 ({PointText(p1)} ≠ {PointText(p2)})");
                yield return ck.Shot("after_load_slot2", DropTime + DropStagger * 3 + 0.3f);
                ck.Expect(File1() == f1 && File2() == f2, "불러오기 뒤 칸 1 · 칸 2 내용 그대로");

                // 처음으로 → 메인 메뉴 이어 하기 = 가장 최근 저장 (자동 저장)
                yield return OpenEsc();
                ck.Press(_pause, "Home");
                yield return null;
                int latest = LatestSlot();
                var where = _overlay?.GetComponentsInChildren<Text>().FirstOrDefault(t => t.name == "Where")?.text ?? "";
                log.AppendLine($"  메인 메뉴 이어 하기 글: \"{where.Replace("\n", " / ")}\" / 가장 최근 {SlotName(latest)}");
                ck.Expect(latest == 0 && where.Contains("자동 저장") && FindButton(_overlay, "Continue") is { interactable: true } && FindButton(_overlay, "Load") is { interactable: true },
                    "메인 메뉴: 이어 하기 = 가장 최근 (자동 저장) · 불러오기 켜짐");
                ck.Fonts("메인 메뉴 (저장 있음)", _overlay);
                yield return ck.Shot("main_menu_saved");
                ck.Press(_overlay, "Load");
                log.AppendLine("  불러오기 칸 목록: " + ButtonsText(_slotRoot));
                ck.Expect(FindButton(_slotRoot, "SlotAuto") is { interactable: true } && FindButton(_slotRoot, "Slot1") is { interactable: true } && FindButton(_slotRoot, "Slot2") is { interactable: true } && FindButton(_slotRoot, "Slot3") is { interactable: false },
                    "메인 메뉴 불러오기 → 칸 목록 (자동 · 칸 1 · 칸 2 켜짐, 빈 칸 3 꺼짐 \"비어 있음\")");
                ck.Fonts("불러오기 칸 목록 (메인 메뉴)", _overlay);
                yield return ck.Shot("main_load_list");
                ck.Press(_slotRoot, "Back");
                ck.Expect(FindButton(_overlay, "NewGame") != null, "칸 목록 뒤로 → 메인 메뉴");
                ck.Press(_overlay, "Load");
                ck.Press(_slotRoot, "Slot2");
                yield return null;
                ck.Expect(_overlay == null && Point() == p2 && Order() == order2, $"메인 메뉴 불러오기 칸 2 → {PointText(Point())}");

                File.WriteAllText(statePath, $"{p1}\n{order}\n{p2}\n{order2}\n");
                yield return OpenEsc();
                log.AppendLine($"  나가기 누름 → 게임 종료 (다음 실행 2에서 칸 1 · 2 다시 확인) / 실패 {ck.Fails}건 / 글자 {MinPx}px 미만 {ck.Below}개");
                File.WriteAllText(logPath, log.ToString());
                ck.Press(_pause, "Quit");
                yield break;
            }

            // ── 실행 2: 다시 켬 → 메인 메뉴 불러오기 → 칸 1 · 칸 2 ──
            string[] prev = File.Exists(statePath) ? File.ReadAllLines(statePath) : Array.Empty<string>();
            ck.Expect(prev.Length >= 4, "slotcheck_state.txt 있음 (실행 1을 같은 폴더로 먼저)");
            ck.Fonts("메인 메뉴 (다시 켬)", _overlay);
            yield return ck.Shot("restart_main_menu");
            ck.Press(_overlay, "Load");
            ck.Fonts("불러오기 칸 목록 (다시 켬)", _overlay);
            yield return ck.Shot("restart_load_list");
            ck.Press(_slotRoot, "Slot1");
            yield return null;
            if (prev.Length >= 4)
                ck.Expect(Point() == prev[0] && Order() == prev[1], $"다시 켬 → 칸 1 불러오기 → 같은 지점 (저장 {PointText(prev[0])} / 지금 {PointText(Point())}) · 같은 순서");
            yield return ck.Shot("restart_slot1", DropTime + DropStagger * 3 + 0.3f);
            yield return LoadSlotFromEsc(2);
            if (prev.Length >= 4)
                ck.Expect(Point() == prev[2] && Order() == prev[3], $"칸 2 불러오기 → 같은 지점 (저장 {PointText(prev[2])} / 지금 {PointText(Point())}) · 같은 순서");
            yield return ck.Shot("restart_slot2", DropTime + DropStagger * 3 + 0.3f);
            // 차 있는 칸 1에 칸 2 지점을 덮어쓰기 (확인 → 덮어쓰기)
            yield return OpenEsc();
            ck.Press(_pause, "Save");
            ck.Press(_slotRoot, "Slot1");
            ck.Press(_slotRoot, "Yes");
            var over = LoadSlot(1);
            ck.Expect(prev.Length >= 4 && over != null && over.VisitorIndex.ToString() == prev[2].Split('|')[1] && _slotMsg != null && _slotMsg.text.StartsWith("칸 1에 저장됨"),
                $"칸 1 덮어쓰기 확인 → 덮어쓰기 → 칸 1 = {SaveDataText(over)}");
            yield return ck.Shot("restart_overwrite_slot1");
            ck.Press(_slotRoot, "Back");
            ck.Press(_pause, "Home");
            yield return null;
            log.AppendLine($"  메인 메뉴 종료 누름 / 실패 {ck.Fails}건 / 글자 {MinPx}px 미만 {ck.Below}개");
            File.AppendAllText(logPath, log.ToString());
            ck.Press(_overlay, "Quit");
        }

        // ───────────── C207 윤신재 확정 초안 일차 분배 · 매뉴얼 문구 · 입성 사유 확인 (-splitcheck <폴더>) ─────────────
        // 전체: ① 1~10일차 표 (켜진 검사 · 매뉴얼 줄 · 정상 도장 줄 · 판독 기준 줄 · 일차 안내 · 소견서 간이 칸) → splitcheck_table.txt, 6-1 기대값과 대조
        //       ② 매뉴얼 6-3 문구 6줄 (일차 안내 · 검사일 · 소견서 하단 · 체온 · 정상 도장 · DB 미등록) 화면 글자 대조 + "눈 충혈" · 위조 예시 0곳
        //       ③ 입성 사유서: 허용 5 · 불허 6 문구 화면 캡처 + 글자 크기
        //       ④ 매뉴얼 · 안내 · 소견서 · 사유서 글자 크기 목록 (X23 · E15, 1920x1080 기준 20px)
        // 한 장면만 (E9): -day N [-visitor K] [-reason 0~5 불허 번호] [-stay] → N일차 안내 · 매뉴얼 · (K번째 방문자 서류) 캡처
        IEnumerator SplitCheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var ck = new CheckLog(dir);
            var log = ck.Log;
            float settle = DropTime + DropStagger * 3 + 0.3f;
            ck.ShotStyle(indent: "  ");
            void Fonts(string scene, params Transform[] roots)
            {
                Canvas.ForceUpdateCanvases();
                var all = roots.Where(r => r != null).SelectMany(r => r.GetComponentsInChildren<Text>()).Where(t => !string.IsNullOrEmpty(t.text)).Distinct().ToList();
                bool Locked(Text t) => t.transform.parent.name.StartsWith("Level") && t.transform.parent.GetComponentsInChildren<Text>().Any(x => x.name == "Soon" && x.text == "(준비 중)");
                var texts = all.Where(t => !Locked(t)).ToList();
                int low = texts.Count(t => Px(t) < MinPx);
                ck.Below += low;
                log.AppendLine($"  글자 크기 [{scene}] {texts.Count}개, {MinPx}px 미만 {low}개 (잠긴 검사 칸 제외 {all.Count - texts.Count}개)");
                foreach (var t in texts) log.AppendLine($"    {(Px(t) < MinPx ? "미만 " : "")}{t.transform.parent.name}/{t.name} {Px(t)}px \"{t.text.Replace("\n", " / ")}\"");
            }
            string Find(Transform root, string name) => root == null ? null : root.GetComponentsInChildren<Text>(true).FirstOrDefault(t => t.name == name)?.text;
            Visitor Make(ErrorKind kind, int seed, Func<Visitor, bool> want = null) => MakeVisitor(kind, seed, want);
            IEnumerator ShowAs(Visitor v, string tag)
            {
                StopTalk();
                if (v != null) _visitors[_vi] = v;
                ShowVisitor();
                yield return SkipTalk();
                log.AppendLine($"── {tag}: {Day.DayLabel} {_vi + 1}번째 {Who(V)} 심은 오류 {V.Planted} → 정답 {Name(V.Correct)} ({Fmt.ErrorText(V.Reason)})");
                yield return ck.Shot(tag, settle);
            }
            IEnumerator OpenKind(Doc kind, string tag)
            {
                int ci = _docKinds.IndexOf(kind);
                if (ci < 0) { log.AppendLine($"  ({DocName(kind)} 안 냄)"); yield break; }
                OpenDoc(ci);
                yield return ck.Shot(tag, ZoomTime + 0.3f);
            }
            IEnumerator Manual(string tag)
            {
                _termTab = 1; RebuildTerminal();
                yield return ck.Shot(tag, 0.4f);
            }

            yield return null;
            log.AppendLine($"[{DateTime.Now:HH:mm:ss}] seed {_seed} / 화면 {Screen.width}x{Screen.height} / 일차 {_days.Count}개");
            bool stay = HasArg("-stay");
            int argDay = ArgInt("-day", 0);
            if (argDay >= 1 && argDay <= _days.Count)
            {
                ChooseDay(argDay - 1);
                yield return ck.Shot($"day{argDay}_intro", 0.4f);
                Fonts($"{argDay}일차 안내", _overlay);
                StartDay();
                yield return Manual($"day{argDay}_manual");
                Fonts($"{argDay}일차 매뉴얼", _termContent.parent);
                _termTab = 0; RebuildTerminal();
                _vi = Mathf.Clamp(ArgInt("-visitor", 1) - 1, 0, _visitors.Count - 1);
                int reason = ArgInt("-reason", -1);
                Visitor v = reason >= 0 && reason < Rules.DeniedReasons.Length && Day.HasPermit ? Make(ErrorKind.EntryReasonDenied, _seed, x => x.Permit != null && x.Permit.Reason == Rules.DeniedReasons[reason]) : null;
                yield return ShowAs(v, $"day{argDay}_v{_vi + 1}");
                foreach (var k in new[] { Doc.Cert, Doc.Permit })
                {
                    yield return OpenKind(k, $"day{argDay}_v{_vi + 1}_{k}");
                    if (DocOpen) { Fonts($"{argDay}일차 {DocName(k)}", _docView); CloseDoc(); }
                }
            }
            else
            {
                // ── ① 1~10일차 표 ──
                // 6-1 기대값: 켜지는 일차
                var want = new (string name, int from, Func<DayConfig, bool> on)[]
                {
                    ("임시통행증 · 얼굴", 1, d => d.Has(ErrorKind.PassMissing) && d.Has(ErrorKind.OutsiderAppearance)),
                    ("주민등록 DB · 모든 도시", 2, d => d.HasDatabase && !d.Has(ErrorKind.NotSeoul)),
                    ("입성 사유서", 3, d => d.HasPermit),
                    ("범죄 이력 거부", 4, d => d.Has(ErrorKind.CriminalRecord)),
                    ("위조문서 · 신고", 5, d => d.Has(ErrorKind.ForgedStamp) && d.Day >= ReportFromDay),
                    ("검역 소견서 (유무 · 이름 · 검사일)", 6, d => d.Has(ErrorKind.QuarantineMissing) && d.Has(ErrorKind.CertNameMismatch) && d.CertToday),
                    ("체온", 7, d => d.HasTemp),
                    ("온도계", 8, d => d.Thermometer),
                    ("맥박", 9, d => d.HasPulse),
                    ("혈압", 10, d => d.HasBp),
                };
                var table = new StringBuilder();
                table.AppendLine("| 일차 | 켜진 검사 (6-1) | 오늘의 규칙 | 일차 안내 | 매뉴얼 확인 항목 | 정상 도장 줄 | 판독 기준 줄 | 소견서 맥박 · 체온 · 혈압 줄 | 결과 |");
                table.AppendLine("|---|---|---|---|---|---|---|---|:-:|");
                bool sawRedEye = false, sawForgeExample = false;
                for (int d = 1; d <= _days.Count; d++)
                {
                    ChooseDay(d - 1);
                    yield return ck.Shot($"day{d}_intro", 0.4f);
                    Fonts($"{d}일차 안내", _overlay);
                    StartDay();
                    _vi = 0;
                    var dc = Day;
                    var on = want.Where(w => w.on(dc)).Select(w => w.name).ToList();
                    if (dc.Has(ErrorKind.NotSeoul)) on.Insert(1, "서울 사람만");
                    bool ok = want.All(w => w.on(dc) == (d >= w.from));
                    foreach (var w in want.Where(w => w.on(dc) != (d >= w.from))) log.AppendLine($"  {d}일차 \"{w.name}\" 켜짐 {w.on(dc)} ≠ 기대 {d >= w.from} ({w.from}일차~)");
                    void C(bool cond, string what) { if (cond) return; ok = false; log.AppendLine($"  {d}일차 어긋남: {what}"); }
                    C(dc.Has(ErrorKind.NotSeoul) == (d == 1), "서울 사람만 (1일차만)");
                    yield return Manual($"day{d}_manual");
                    var mroot = _termContent.parent;
                    string forge = Find(mroot, "Forge"), quar = Find(mroot, "Quar");
                    var checks = ManualChecks();
                    var screen = string.Join(" ", _canvas.GetComponentsInChildren<Text>(true).Select(t => t.text)) + " " + string.Join(" ", ManualChecks()) + " " + Day.BriefingText;
                    sawRedEye |= screen.Contains("충혈");
                    sawForgeExample |= screen.Contains(Rules.ForgedStamps[0]) || screen.Contains("위조 서류 판별 예시");
                    // 매뉴얼 줄 기대값 (6-1 · 6-3). C213: 잠금 줄 글자 없음, 정상 도장 · 체온 · 맥박 · 혈압은 표 줄
                    C(forge == null && quar == null, $"잠금 줄 글자 없음 (\"{forge}\" · \"{quar}\")");
                    C(checks.Any(x => x.Contains($"정상 도장: 「{Rules.GenuineStamp}」")) == (d >= 5), "정상 도장 표 줄 (5일차~)");
                    C(checks.Contains(MRow("검역 소견서", DayConfig.TempDenyRow, "거부")) == (d >= 7) && checks.Contains(MRow("검역 소견서", DayConfig.TempKillRow, "사살")) == (d >= 7), "체온 표 줄 (7일차~)");
                    C(checks.Contains(MRow("주민등록 DB", "주민등록 DB에 없는 사람인가?", "사살")) == (d >= 2), "DB 미등록 줄 (2일차~)");
                    C(checks.Contains(MRow("검역 소견서", "검역 소견서 검사일이 오늘인가?", "거부")) == (d >= 6), "검사일 오늘 줄 (6일차~)");
                    C(checks.Contains(MRow("검역 소견서", DayConfig.PulseDenyRow, "거부")) == (d >= 9) && checks.Contains(MRow("검역 소견서", DayConfig.BpDenyRow, "거부")) == (d >= 10), "맥박 9 · 혈압 10일차~ 줄");
                    if (d >= 9) C(_days[8].Briefing.Contains(DayConfig.PulseLine) && (d < 10 || _days[9].Briefing.Contains(DayConfig.BpLine)), "판독 줄 기준값 = 일차 안내 값");
                    string qp = null, qb = null;
                    C(Day.Briefing.Contains(DayConfig.CertBriefLine) == (d == 6), "일차 안내 검역 소견서 필수 (6일차)");
                    C(ManualChecks().Any(x => x.StartsWith("범죄") || x.Contains("범죄 이력")) == (d >= 4), "범죄 이력 줄 (4일차~)");
                    // 소견서 간이 칸
                    string level = "-";
                    if (d >= 6)
                    {
                        var cv = Make(ErrorKind.None, 7000 + d, x => x.Cert != null && x.Story == null);
                        yield return ShowAs(cv, $"day{d}_cert_visitor");
                        yield return OpenKind(Doc.Cert, $"day{d}_cert");
                        // C216: C212 03 양식 — 맥박(줄 2) · 체온(줄 3) · 혈압(줄 4) 줄. C242: 판정 전 날에도 숫자, 고를 수 있는 칸은 판정하는 날부터
                        string hint = Find(_docView, "Hint");
                        var certCells = _cells.Where(c => c.Src == Source.Quarantine).Select(c => Fmt.FieldName(c.Field)).ToList();
                        var certTexts = _docView.GetComponentsInChildren<Text>(true).Where(t => t.name == "Value" || t.name == "Value2").Select(t => t.text).ToList();
                        var qc = V.Cert;
                        var vit = new (string name, bool shown, bool pass, int from)[]
                        {
                            ("맥박", certTexts.Contains(Fmt.Pulse(qc.Pulse)), Rules.PulseVerdict(qc.Pulse) == Verdict.Pass, 9),
                            ("체온", certTexts.Contains(Fmt.Temp(qc.TempX10)), Rules.TempNormal(qc.TempX10), 7),
                            ("혈압", certTexts.Contains(qc.Systolic.ToString()) && certTexts.Contains(qc.Diastolic.ToString()), Rules.BpVerdict(qc.Systolic) == Verdict.Pass, 10),
                        };
                        level = $"맥박 {Fmt.Pulse(qc.Pulse)} · 체온 {Fmt.Temp(qc.TempX10)} · 혈압 {qc.BloodPressure} / 고를 수 있는 칸 {string.Join(" · ", vit.Where(x => certCells.Contains(x.name)).Select(x => x.name).DefaultIfEmpty("없음"))}";
                        C(hint != null && hint.EndsWith("오늘 검사한 소견서만 유효"), $"소견서 하단 \"{hint}\"");
                        C(!_docView.GetComponentsInChildren<Text>(true).Any(t => t.text.Contains("준비 중")), "소견서 \"(준비 중)\" 0곳");
                        foreach (var x in vit)
                        {
                            C(x.shown, $"소견서 {x.name} 숫자 표시 ({level})");
                            C(certCells.Contains(x.name) == (d >= x.from), $"소견서 {x.name} 고를 수 있는 칸 ({x.from}일차~)");
                            C(d >= x.from || x.pass, $"소견서 {x.name} 판정 전 값이 통과 범위 ({level})");
                        }
                        Fonts($"{d}일차 검역 소견서", _docView);
                        CloseDoc();
                    }
                    if (!ok) ck.Fails++;
                    table.AppendLine($"| {Day.DayName} | {string.Join(" · ", on)} | {Day.RuleText} | {Day.BriefingText.Replace("\n", " / ")} | {string.Join(" / ", checks)} | {forge ?? "-"} | {quar ?? "-"}{(qp != null ? " / " + qp : "")}{(qb != null ? " / " + qb : "")} | {level} | {(ok ? "통과" : "실패")} |");
                    log.AppendLine($"  {(ok ? "통과" : "실패")} — {Day.DayName} 켜진 검사 [{string.Join(" · ", on)}] · 정상 도장 줄 \"{forge}\" · 판독 기준 줄 \"{quar}\"{(qp != null ? $" + \"{qp}\"" : "")}{(qb != null ? $" + \"{qb}\"" : "")} · 소견서 줄 \"{level}\"");
                    _termTab = 1; RebuildTerminal();
                    yield return null; // 지운 단말기 글자가 사라진 뒤 글자 크기 목록
                    Fonts($"{d}일차 매뉴얼", _termContent.parent);
                    _termTab = 0; RebuildTerminal();
                }
                File.WriteAllText(Path.Combine(dir, "splitcheck_table.txt"), table.ToString());
                ck.Expect(!sawRedEye, "1~10일차 화면 · 매뉴얼 · 안내에 \"충혈\" 0곳 (6-3)");
                ck.Expect(!sawForgeExample, "1~10일차 화면 · 매뉴얼에 위조 도장 예시 0곳 (6-3)");

                // ── ② 6-3 수정 문구 6줄 (화면 글자 대조) ──
                log.AppendLine("② 6-3 수정 문구 6줄");
                Enter(7);
                yield return Manual("day7_manual_63");
                var mc = ManualChecks();
                string f7 = Find(_termContent.parent, "Forge"), q7 = Find(_termContent.parent, "Quar");
                ck.Expect(_days[5].Briefing.Contains(DayConfig.CertBriefLine), $"일차 안내 \"{DayConfig.CertBriefLine}\" (2주차 1일)");
                // C213: 3칸 표 · 괄호 없음 · 잠금 줄 글자 없음
                ck.Expect(mc.Contains(MRow("검역 소견서", "검역 소견서 검사일이 오늘인가?", "거부")), "매뉴얼 \"검역 소견서 | 검역 소견서 검사일이 오늘인가? | 거부\"");
                ck.Expect(q7 == null && mc.Contains(MRow("검역 소견서", DayConfig.TempDenyRow, "거부")) && mc.Contains(MRow("검역 소견서", DayConfig.TempKillRow, "사살")), $"매뉴얼 체온 표 줄 2개, 잠금 줄 글자 \"{q7}\"");
                ck.Expect(f7 == null && mc.Any(x => x.Contains("정상 도장: 「제1선별소 확인」")), $"매뉴얼 정상 도장 = 도장 표 줄, 잠금 줄 글자 \"{f7}\"");
                ck.Expect(mc.Contains(MRow("주민등록 DB", "주민등록 DB에 없는 사람인가?", "사살")), "매뉴얼 \"주민등록 DB | 주민등록 DB에 없는 사람인가? | 사살\" (초안 \"제거\" → 사살 통일)");
                _termTab = 0; RebuildTerminal();
                yield return ShowAs(Make(ErrorKind.None, 7700, x => x.Cert != null && x.Story == null), "day7_cert_hint_visitor");
                yield return OpenKind(Doc.Cert, "day7_cert_hint");
                string h7 = Find(_docView, "Hint");
                ck.Expect(h7 == $"오늘 {Fmt.Date(Day.Today)}\n오늘 검사한 소견서만 유효", $"검역 소견서 하단 \"{h7?.Replace("\n", " / ")}\"");
                CloseDoc();

                // ── ③ 입성 사유서 (3일차): 허용 5 · 불허 6 ──
                log.AppendLine("③ 입성 사유서 허용 5 · 불허 6");
                Enter(3);
                _vi = 0;
                for (int i = 0; i < Rules.AllowedReasons.Length; i++)
                {
                    var v = Make(ErrorKind.None, 3100 + i, x => x.Permit != null && x.Permit.Reason == Rules.AllowedReasons[i] && x.Story == null);
                    ck.Expect(v != null && v.Correct == Verdict.Pass, $"허용 \"{Rules.AllowedReasons[i]}\" 방문자 → 통과 ({(v == null ? "못 만듦" : Name(v.Correct))})");
                    if (v == null) continue;
                    yield return ShowAs(v, $"day3_allow{i}");
                    yield return OpenKind(Doc.Permit, $"day3_allow{i}_permit");
                    if (DocOpen) { Fonts($"입성 사유서 허용 {i}", _docView); CloseDoc(); }
                }
                for (int i = 0; i < Rules.DeniedReasons.Length; i++)
                {
                    var v = Make(ErrorKind.EntryReasonDenied, 3200 + i, x => x.Permit != null && x.Permit.Reason == Rules.DeniedReasons[i]);
                    ck.Expect(v != null && v.Correct == Verdict.Deny && v.Reason == ErrorKind.EntryReasonDenied, $"불허 \"{Rules.DeniedKinds[i]}\" 사유서 \"{Rules.DeniedReasons[i]}\" → 거부 ({(v == null ? "못 만듦" : Name(v.Correct))})");
                    if (v == null) continue;
                    yield return ShowAs(v, $"day3_deny{i}");
                    yield return OpenKind(Doc.Permit, $"day3_deny{i}_permit");
                    if (DocOpen)
                    {
                        var shown = _docView.GetComponentsInChildren<Text>().Any(t => t.text == Rules.DeniedReasons[i]);
                        ck.Expect(shown, $"사유서 화면에 \"{Rules.DeniedReasons[i]}\" 그대로 보임");
                        Fonts($"입성 사유서 불허 {i}", _docView);
                        CloseDoc();
                    }
                }
                log.AppendLine(OverflowLog());
            }
            log.AppendLine($"글자 {MinPx}px 미만 합계 {ck.Below}개 / 실패 {ck.Fails}건");
            yield return EndCheck(dir, "splitcheck_log.txt", log, stay);
        }

        // ───────────── C211 12/20 UI 재배치 확인 (-tablecheck <폴더>) ─────────────
        // 전체 (-day 없음): 1일차 · 8일차(온도계) · 9일차(범죄 DB) 일반 방문자로
        //   ① 메인 화면: 인물 창 크기 · 테이블 · 소품 상자(도구 있는 날만) · 로그 아이콘(테이블 위) · 벽시계(날짜 아래, 방문자마다 시각) · 방문자 수 안 보임 · 탭 순서
        //   ② 대화 로그: 테이블 위 로그 아이콘 클릭 → 펼침 · 다시 클릭 → 닫힘 (Tab 키 그대로)
        //   ③ 단말기: 주민등록 DB · 범죄 DB · 규칙 및 매뉴얼 탭 클릭 → 그 화면
        //   ④ 소품 상자 (8일차~): 클릭 → 열림 · 온도계 3색 (정상 초록 · 그대로 주황 · 40.0 이상 빨강) · 상자 밖 클릭 → 닫힘
        //   글자 크기 목록 (X23 기준 20px): NPC 영역 · 위쪽 바 · 단말기 탭 · 펼친 상자 · 펼친 로그
        // 한 장면만 (E9): -day N [-visitor K] [-stay] → N일차 K번째 방문자로 ①~④
        IEnumerator TableCheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var ck = new CheckLog(dir);
            var log = ck.Log;
            float settle = DropTime + DropStagger * 3 + 0.3f;
            ck.ShotStyle(indent: "  ");
            void Fonts(string scene, params Transform[] roots)
            {
                Canvas.ForceUpdateCanvases();
                var texts = roots.Where(r => r != null).SelectMany(r => r.GetComponentsInChildren<Text>()).Where(t => !string.IsNullOrEmpty(t.text)).Distinct().ToList();
                int low = texts.Count(t => Px(t) < MinPx);
                ck.Below += low;
                log.AppendLine($"  글자 크기 [{scene}] {texts.Count}개, {MinPx}px 미만 {low}개");
                var cut = texts.Where(t => t.cachedTextGenerator.characterCountVisible == 0).Select(t => $"{t.name} \"{t.text}\"").ToList(); // 칸이 작아 글자가 아예 안 그려짐
                ck.Expect(cut.Count == 0, $"[{scene}] 칸이 작아 안 보이는 글자 {cut.Count}개 {string.Join(" ", cut)}");
                foreach (var t in texts) log.AppendLine($"    {(Px(t) < MinPx ? "미만 " : "")}{t.transform.parent.name}/{t.name} {Px(t)}px \"{t.text.Replace("\n", " / ")}\"");
            }
            Transform Bar() { var t = _header.transform; while (t != null && t.name != "Header") t = t.parent; return t != null ? t : _header.transform.parent; }
            Visitor Make(ErrorKind kind, int seed, Func<Visitor, bool> want) => MakeVisitor(kind, seed, want, seeds: 60);
            int argDay = ArgInt("-day", 0), argVisitor = ArgInt("-visitor", 0);
            bool stay = HasArg("-stay");
            bool one = argDay >= 1 && argDay <= _days.Count;
            yield return null;
            log.AppendLine($"[{DateTime.Now:HH:mm:ss}] seed {_seed} / 화면 {Screen.width}x{Screen.height} / 글자 기준 {MinPx}px");
            var logBtn = GameObject.Find("LogOpen").GetComponent<Button>();
            foreach (int d in one ? new[] { argDay } : new[] { 1, 8, 9 })
            {
                StopTalk(); ChooseDay(d - 1); StartDay(); StopTalk();
                _vi = argVisitor >= 1 ? Mathf.Clamp(argVisitor - 1, 0, _visitors.Count - 1) : Mathf.Max(0, _visitors.FindIndex(v => !IsStory(v) && !v.PassMissing));
                ShowVisitor();
                yield return SkipTalk();
                yield return new WaitForSeconds(settle);
                Canvas.ForceUpdateCanvases();
                string tag = $"day{d}_v{_vi + 1}";
                log.AppendLine($"── {Day.DayLabel} ({d}일차) {_vi + 1}번째 {Who(V)}");
                // ① 메인 화면
                var glass = Scr(_boothCell.Bg.rectTransform);
                var frame = Scr(_boothCell.Frame.rectTransform);
                var npcR = Scr((RectTransform)_npc);
                log.AppendLine($"  NPC 영역 {R(npcR)} / 인물 창 틀 {R(frame)} / 유리(초상 칸) {R(glass)}");
                float facePct = glass.width / frame.width * 100f;
                ck.Expect(facePct >= 50f && facePct <= 55f, $"1 사람 크기 (C216 노션 배치안 비율 50~55%): 초상 칸 폭 {glass.width:0}px · 높이 {glass.height:0}px (C211: 497×440) · 창 폭의 {facePct:0.0}%");
                var tableImg = _npc.Find("Table").GetComponent<Image>();
                var tableR = Scr(tableImg.rectTransform);
                ck.Expect(tableImg.sprite != null && tableImg.gameObject.activeInHierarchy, $"2 테이블 그림 {tableImg.sprite?.texture?.name} {R(tableR)}");
                bool tools = Day.Thermometer || Day.Stethoscope;
                var boxR = Scr(_boxBtn.image.rectTransform);
                ck.Expect(_boxBtn.gameObject.activeInHierarchy == tools && (!tools || (boxR.yMin >= tableR.yMin - 1 && boxR.xMax <= tableR.xMax + 1)), $"3 소품 상자 {(tools ? "보임 (테이블 위)" : "안 보임 (도구 없는 날)")} {R(boxR)}");
                var logR = Scr(logBtn.image.rectTransform);
                ck.Expect(logBtn.gameObject.activeInHierarchy && logR.yMin >= tableR.yMin - 1 && logR.yMax <= tableR.yMax + 80f, $"4 대화 로그 아이콘 테이블 위 {R(logR)}");
                var tabs = _termTabs.Select(b => b.gameObject.activeInHierarchy ? Scr(b.image.rectTransform).center.x : -1f).ToArray();
                log.AppendLine($"  탭 가운데 x: 주민등록 DB {tabs[0]:0} · 규칙 및 매뉴얼 {tabs[1]:0} · 범죄 DB {tabs[2]:0} (-1 = 안 보임)");
                if (tabs[2] > 0) ck.Expect(tabs[0] < tabs[2] && tabs[2] < tabs[1], "5 탭 순서: 주민등록 DB · 범죄 DB · 규칙 및 매뉴얼"); // C216: C212부터 범죄 DB 탭은 4일차~ (전: Day.HasCrimeDb 9일차~)
                else ck.Expect(tabs[1] > 0 && tabs[2] < 0, "5 범죄 DB 없는 날: 규칙 및 매뉴얼 두 번째 자리");
                var dayR = Scr(_header.transform.parent as RectTransform);
                var clockR = Scr(_clock.rectTransform.parent as RectTransform);
                ck.Expect(_clock.gameObject.activeInHierarchy && _clock.text == ClockText(_vi) && clockR.yMax <= dayR.yMin + 1 && clockR.xMin < dayR.xMax, $"6 시계 \"{_clock.text}\" 날짜 아래 (날짜 칸 {R(dayR)} · 시계 {R(clockR)})");
                ck.Expect(!_counter.gameObject.activeInHierarchy, $"7 사람 수 칸 안 보임 (기록용 \"{_counter.text}\")");
                yield return ck.Shot($"{tag}_main");
                Fonts($"{d}일차 메인 화면 NPC 영역 · 위쪽 바 · 단말기 탭", _npc, Bar(), _termTabs[0].transform.root.Find("Frame/Root/Terminal"));
                // 시계: 다음 방문자 → 30분 뒤
                string t0 = _clock.text;
                int keep = _vi;
                _vi = Mathf.Min(_vi + 1, _visitors.Count - 1); ShowVisitor(); StopTalk();
                ck.Expect(_clock.text == ClockText(_vi) && (_vi == keep || _clock.text != t0), $"6 방문자 {keep + 1} → {_vi + 1}: 시계 {t0} → {_clock.text}");
                _vi = keep; ShowVisitor();
                yield return SkipTalk();
                yield return new WaitForSeconds(settle);
                // ② 대화 로그
                SetLog(false); CloseToolBox();
                logBtn.onClick.Invoke();
                yield return null;
                ck.Expect(LogOpen && _logContent.childCount > 0, $"대화 로그 아이콘 클릭 → 펼침 (말풍선 {_logContent.childCount}개)");
                yield return ck.Shot($"{tag}_log_open");
                Fonts($"{d}일차 대화 로그 펼침", _logPanel, logBtn.transform);
                logBtn.onClick.Invoke();
                ck.Expect(!LogOpen, "대화 로그 아이콘 다시 클릭 → 닫힘");
                // ③ 단말기 탭
                foreach (int i in new[] { 0, 2, 1 })
                {
                    if (!_termTabs[i].gameObject.activeInHierarchy) continue;
                    _termTabs[i].onClick.Invoke();
                    yield return null;
                    int texts = _termContent.GetComponentsInChildren<Text>().Count(x => !string.IsNullOrEmpty(x.text));
                    ck.Expect(_termTab == i && texts > 0, $"탭 {_termTabs[i].GetComponentInChildren<Text>().text} 클릭 → 그 화면 (글줄 {texts}개)");
                    if (i == 2 || (i == 1 && d == 1)) yield return ck.Shot($"{tag}_tab{i}");
                }
                _termTab = DbDay ? 0 : 1; RebuildTerminal();
                // ④ 소품 상자 · 온도계
                if (tools)
                {
                    CloseToolBox(); SetLog(false);
                    _boxBtn.onClick.Invoke();
                    yield return null;
                    ck.Expect(ToolBoxOpen && _boxBtn.image.sprite == _boxOpen, "상자 클릭 → 열림 (테이블 위 상자도 열린 그림)");
                    yield return ck.Shot($"{tag}_box_open");
                    Fonts($"{d}일차 펼친 상자", _toolBox);
                    // C216: 상자 글자 (도구 이름 · 준비 중 · 결과) 와 대화창 글자 겹침 0
                    void NoOverlap(string scene)
                    {
                        StopSpeechTimer(); _bubble.SetActive(true); // C255: 첫마디가 2초 뒤 사라지게 되어, 겹침을 재는 동안은 띄워 둠
                        Canvas.ForceUpdateCanvases();
                        var speechR = Scr(_speech.rectTransform);
                        var popR = Scr(_toolBox);
                        var hits = _toolBox.GetComponentsInChildren<Text>().Where(t => !string.IsNullOrEmpty(t.text) && Scr(t.rectTransform).Overlaps(speechR)).Select(t => $"{t.name} \"{t.text.Replace("\n", " / ")}\"").ToList();
                        ck.Expect(_speech.gameObject.activeInHierarchy && hits.Count == 0 && popR.yMin >= Scr((RectTransform)_bubble.transform).yMax - 1f,
                            $"[{scene}] 상자 글자 · 대화창 글자 겹침 {hits.Count}개 (펼친 상자 {R(popR)} · 대화창 글자 칸 {R(speechR)} \"{_speech.text}\") {string.Join(" ", hits)}");
                        // C220: 상자 글자 ("(1회 사용함)" 라벨 등) · 상자 그림과 안내 줄 겹침 0, 안내 줄 글자 다 보임
                        var lineR = Scr(_lineArt != null ? (RectTransform)_lineArt.transform : _inspectLine.rectTransform);
                        var lineHits = _toolBox.GetComponentsInChildren<Text>().Where(t => !string.IsNullOrEmpty(t.text) && Scr(t.rectTransform).Overlaps(lineR)).Select(t => $"{t.name} \"{t.text.Replace("\n", " / ")}\"").ToList();
                        ck.Expect(lineHits.Count == 0 && popR.yMin >= lineR.yMax - 1f,
                            $"[{scene}] 상자 글자 · 안내 줄 겹침 {lineHits.Count}개 (펼친 상자 {R(popR)} · 안내 줄 {R(lineR)} \"{_inspectLine.text}\") {string.Join(" ", lineHits)}");
                        if (!string.IsNullOrEmpty(_inspectLine.text))
                        {
                            int shownChars = _inspectLine.cachedTextGenerator.characterCountVisible, need = _inspectLine.text.Length;
                            ck.Expect(shownChars >= need, $"[{scene}] 안내 줄 글자 다 보임 {shownChars}/{need}자 {Px(_inspectLine)}px \"{_inspectLine.text}\"");
                        }
                    }
                    NoOverlap($"{d}일차 펼친 상자");
                    var cases = new (string name, Func<Visitor, bool> want, string art, string tag)[]
                    {
                        ("다시 재면 정상", v => Rules.Fever(v.Cert.TempX10) && Rules.TempNormal(v.BodyTempX10), "thermo_normal", "(정상)"),
                        ("다시 재도 그대로", v => Rules.Fever(v.Cert.TempX10) && v.BodyTempX10 == v.Cert.TempX10, "thermo_high", "(그대로)"),
                        ("다시 재면 40.0 이상", v => Rules.Fever(v.Cert.TempX10) && v.BodyTempX10 >= Week2Temp.KillFrom, "thermo_fever", "(40.0 이상)"),
                    };
                    if (Day.Thermometer && (!one || d >= 8))
                        for (int c = 0; c < cases.Length; c++)
                        {
                            var v = Make(ErrorKind.TempFever, 21100 + c * 7, x => x.Cert != null && cases[c].want(x));
                            if (v == null) { ck.Expect(false, $"온도계 {cases[c].name} 방문자 못 만듦"); continue; }
                            StopTalk(); _visitors[_vi] = v; ShowVisitor();
                            yield return SkipTalk();
                            yield return new WaitForSeconds(settle);
                            OpenToolBox();
                            _thermoBtn.onClick.Invoke();
                            yield return ThermoDone(); // C260: 다 잰 뒤 상자를 다시 열어 봄
                            OpenToolBox(); yield return null;
                            string shown = _thermoPic.gameObject.activeInHierarchy ? _thermoPic.sprite.texture.name : "없음";
                            log.AppendLine($"  {Who(V)} 소견서 {Fmt.Temp(V.Cert.TempX10)} → 결과 \"{_thermoText.text}\" · 화면 \"{_thermoLcd.text}\" 그림 {shown} · 안내 줄 \"{_inspectLine.text}\"");
                            ck.Expect(_thermoText.text.Contains(cases[c].tag) && shown == cases[c].art, $"온도계 {cases[c].name} → {cases[c].art} 그림 · \"{cases[c].tag}\"");
                            ck.Expect(!_thermoBtn.interactable && ToolTitle(_thermoBtn) == "온도계\n(1회 사용함)", "온도계 1회 사용 뒤 못 누름");
                            yield return ck.Shot($"{tag}_thermo_{cases[c].art}");
                            Fonts($"{d}일차 온도계 결과 {cases[c].name}", _toolBox, _lineArt != null ? _lineArt.transform : _inspectLine.transform); // C220: 3색 모두 · 안내 줄 포함
                            NoOverlap($"{d}일차 온도계 {cases[c].name}");
                        }
                    // 상자 밖(어두운 곳) 클릭 → 닫힘
                    if (!ToolBoxOpen) _boxBtn.onClick.Invoke();
                    _toolBox.GetComponent<Button>().onClick.Invoke();
                    ck.Expect(!ToolBoxOpen && _boxBtn.image.sprite == _boxClosed, "상자 밖 클릭 → 닫힘");
                    // 상자를 연 채 로그 열기 → 상자 닫힘 (하나만)
                    _boxBtn.onClick.Invoke(); logBtn.onClick.Invoke();
                    ck.Expect(LogOpen && !ToolBoxOpen, "상자 연 채 로그 아이콘 → 로그만 펼침");
                    SetLog(false);
                }
            }
            log.AppendLine($"글자 {MinPx}px 미만 합계 {ck.Below}개 / 실패 {ck.Fails}건");
            yield return EndCheck(dir, "tablecheck_log.txt", log, stay);
        }

        // ───────────── C213 규칙 · 매뉴얼 표 정리 확인 (-manualcheck <폴더>) ─────────────
        // 1~10일차 (-day N 이면 그 일차만): 하루 시작 창 · 규칙 및 매뉴얼 탭 캡처 (줄이 넘치면 맨 아래 캡처도)
        //   ① 매뉴얼 머리 줄("부분" · "설명" · "판단") 없음, 줄마다 부분 · 설명 · 판단 3칸
        //   ② 규칙 · 매뉴얼 글 (오늘의 규칙: 위쪽 바 · 하루 시작 창 · 매뉴얼 머리 칸, 매뉴얼 표 모든 칸)에 "(" ")" 0개
        //   ③ 잠금 줄(그림 y 805 아래) 글자 0개
        //   ④ 그날 추가된 줄 = 강조 칸 (1일차 0줄, 2일차~ 1줄 이상), 강조 안 된 줄은 전날에도 있던 줄
        //   ⑤ 매뉴얼 글자 크기 목록 (X23 · E15, 1920x1080 기준 20px)
        //   ⑥ C221: 하루 시작 창 일차 안내 글 "(" ")" 0개 · 하루 시작 창 글자 크기 목록 · 칸 밖 넘침 0
        IEnumerator ManualCheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var ck = new CheckLog(dir);
            var log = ck.Log;
            int parens = 0, lockTexts = 0, briefParens = 0, introCuts = 0;
            ck.ShotStyle(indent: "  ");
            // C221: 칸 밖 넘침 = 줄인 크기로 다시 잰 글자 높이가 칸 높이보다 큼 (자동 맞춤 글자만, JudgeCheckRun의 Cut과 같은 식)
            static bool IntroCut(Text t)
            {
                if (!t.resizeTextForBestFit) return false;
                var r = t.rectTransform.rect;
                var set = t.GetGenerationSettings(r.size);
                set.resizeTextForBestFit = false;
                float scale = t.pixelsPerUnit > 0 ? t.pixelsPerUnit : 1f;
                set.fontSize = t.cachedTextGenerator.fontSizeUsedForBestFit > 0 ? Mathf.RoundToInt(t.cachedTextGenerator.fontSizeUsedForBestFit / scale) : t.fontSize;
                return t.cachedTextGeneratorForLayout.GetPreferredHeight(t.text, set) / scale > r.height + 0.5f;
            }
            int Paren(string s) => s == null ? 0 : s.Count(ch => ch == '(' || ch == ')' || ch == '（' || ch == '）');
            int argDay = ArgInt("-day", 0);
            bool stay = HasArg("-stay");
            yield return null; yield return null;
            log.AppendLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] seed {_seed} / 화면 {Screen.width}x{Screen.height} / 글자 기준 {MinPx}px");
            var table = new StringBuilder();
            table.AppendLine("| 일차 | 오늘의 규칙 | 표 줄 수 | 강조 줄 (그날 추가) | 괄호 | 잠금 줄 글자 |");
            table.AppendLine("|:-:|---|:-:|---|:-:|:-:|");
            foreach (int d in argDay >= 1 && argDay <= _days.Count ? new[] { argDay } : Enumerable.Range(1, _days.Count).ToArray())
            {
                StopTalk(); ChooseDay(d - 1);
                log.AppendLine($"── {Day.DayLabel} ({d}일차)");
                yield return ck.Shot($"day{d}_intro", 0.4f);
                var introRule = _overlay != null ? _overlay.GetComponentsInChildren<Text>(true).Where(t => t.name == "Rule").Select(t => t.text).ToList() : new List<string>();
                // ⑥ C221: 하루 시작 창 일차 안내 글 괄호 0 · 글자 크기 · 칸 밖 넘침
                var introTexts = _overlay != null ? _overlay.GetComponentsInChildren<Text>(true).Where(t => !string.IsNullOrEmpty(t.text)).ToList() : new List<Text>();
                var brief = introTexts.FirstOrDefault(t => t.name == "Brief");
                int bp = Paren(brief?.text), introCut = introTexts.Count(IntroCut);
                briefParens += bp; introCuts += introCut;
                log.AppendLine($"  일차 안내 글: \"{brief?.text.Replace("\n", " / ")}\"");
                ck.Expect(brief != null && bp == 0, $"{d}일차 하루 시작 창 일차 안내 글 괄호 {bp}개");
                ck.Expect(introCut == 0, $"{d}일차 하루 시작 창 칸 밖 넘침 {introCut}개{string.Concat(introTexts.Where(IntroCut).Select(t => " " + t.name))}");
                ck.Fonts($"{d}일차 하루 시작 창", _overlay);
                StartDay(); StopTalk();
                _termTab = 1; RebuildTerminal(); // 규칙 및 매뉴얼 탭
                yield return null;
                Canvas.ForceUpdateCanvases();
                var mroot = _termContent.parent;
                var manual = mroot.GetComponentsInChildren<RectTransform>(true).FirstOrDefault(r => r.name == "Manual");
                var view = mroot.GetComponentsInChildren<RectTransform>(true).FirstOrDefault(r => r.name == "CheckView");
                var texts = mroot.GetComponentsInChildren<Text>(true).Where(t => !string.IsNullOrEmpty(t.text)).ToList();
                // ① 머리 줄 없음 · 줄마다 3칸
                var rows = view == null ? new List<Transform>() : view.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("Row") && t.parent.name == "Content").ToList();
                var items = ManualItems();
                bool head = texts.Any(t => t.text == "부분" || t.text == "설명" || t.text == "판단");
                int bad3 = rows.Count(r => r.GetComponentsInChildren<Text>(true).Count(t => !string.IsNullOrEmpty(t.text)) != 3);
                ck.Expect(!head && rows.Count == items.Count && bad3 == 0, $"{d}일차 머리 줄 없음 · 표 {rows.Count}줄 (항목 {items.Count}) · 3칸 아닌 줄 {bad3}");
                foreach (var r in rows)
                {
                    var cells = r.GetComponentsInChildren<Text>(true).Select(t => t.text).ToArray();
                    bool hot = r.GetComponentsInChildren<Image>(true).Any(im => im.name.EndsWith("Box") && im.color == ManualNewCell);
                    log.AppendLine($"    {(hot ? "[추가] " : "")}{string.Join(" | ", cells)}");
                }
                // ② 괄호 0
                var ruleTexts = new List<string> { Day.RuleLine, _rule != null ? _rule.text : null };
                ruleTexts.AddRange(introRule);
                int p = texts.Sum(t => Paren(t.text)) + ruleTexts.Sum(Paren) + items.Sum(x => Paren(x.text));
                parens += p;
                ck.Expect(p == 0, $"{d}일차 규칙 · 매뉴얼 글 괄호 {p}개 (위쪽 바 \"{_rule?.text}\" · 하루 시작 창 \"{string.Join(" / ", introRule)}\")");
                // ③ 잠금 줄 글자 0 (그림 y 805 아래, 표 칸 안 글자는 빼고)
                int lk = 0;
                if (manual != null)
                {
                    var mr = Scr(manual);
                    float lockTop = mr.yMin + mr.height * (1f - 805f / 1086f);
                    var under = texts.Where(t => (view == null || !t.transform.IsChildOf(view)) && Scr(t.rectTransform).center.y < lockTop).ToList();
                    lk = under.Count;
                    foreach (var t in under) log.AppendLine($"    잠금 줄 글자: {t.name} \"{t.text}\"");
                }
                lockTexts += lk;
                ck.Expect(manual != null && lk == 0, $"{d}일차 잠금 줄 글자 {lk}개");
                // C255: 자물쇠 줄을 가리고 표가 그 자리까지 내려옴
                ck.Expect(manual != null && manual.Find("BulletCoverLock") != null && view != null && Scr(view).yMin <= Scr(manual).yMin + Scr(manual).height * (1f - 1030f / 1086f), $"{d}일차 자물쇠 줄 가림 · 표가 그 자리까지 내려옴");
                // ④ 그날 추가된 줄 강조
                var fresh = NewManualRows();
                var prev = d >= 2 ? new HashSet<string>(ManualItems(_days[d - 2]).Select(x => x.text)) : new HashSet<string>();
                int hotRows = rows.Count(r => r.GetComponentsInChildren<Image>(true).Any(im => im.name.EndsWith("Box") && im.color == ManualNewCell));
                bool freshOk = d == 1 || Day.SameRules ? fresh.Count == 0 : fresh.Count > 0 && fresh.All(x => !prev.Contains(x));
                // C235: 갈색 강조 뺌 → 갈색 칸 0 (그날 추가 줄은 맨 위 순서만)
                ck.Expect(freshOk && hotRows == 0, $"{d}일차 갈색 칸 줄 {hotRows}개 (0이어야) · 그날 추가 {fresh.Count}개 ({string.Join(" / ", fresh)})");
                yield return ck.Shot($"day{d}_manual", 0.3f);
                var sr = view != null ? view.GetComponent<ScrollRect>() : null;
                if (sr != null && sr.content.rect.height > view.rect.height + 1f)
                {
                    log.AppendLine($"  표 넘침 → 휠 스크롤 (보이는 높이 {view.rect.height:0} / 전체 {sr.content.rect.height:0})");
                    sr.verticalNormalizedPosition = 0f;
                    yield return ck.Shot($"day{d}_manual_bottom", 0.3f);
                    sr.verticalNormalizedPosition = 1f;
                }
                ck.Fonts($"{d}일차 규칙 및 매뉴얼", mroot);
                table.AppendLine($"| {Day.DayName} | {Day.RuleText} | {rows.Count} | {(fresh.Count == 0 ? "-" : string.Join(" / ", fresh))} | {p} | {lk} |");
                _termTab = 0; RebuildTerminal();
            }
            log.AppendLine($"하루 시작 창 일차 안내 글 괄호 합계 {briefParens}개 / 하루 시작 창 칸 밖 넘침 합계 {introCuts}개 (C221)");
            log.AppendLine($"괄호 합계 {parens}개 / 잠금 줄 글자 합계 {lockTexts}개 / 글자 {MinPx}px 미만 합계 {ck.Below}개 / 실패 {ck.Fails}건");
            File.WriteAllText(Path.Combine(dir, "manualcheck_table.txt"), table.ToString());
            yield return EndCheck(dir, "manualcheck_log.txt", log, stay);
        }
    }
}
