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
    // 확인 실행 2: 2주차 검사 · 스토리 · 나감 · 스토리 DB · DB 탭 · 날짜 · 출생년 · 검역 소견서 (C218에서 옮김)
    public partial class CheckpointGame
    {
        // ───────────── C146 2주차(6~10일차) 검사 시스템 확인 (-week2check <폴더>) ─────────────
        // 전체: ① 규칙표 항목마다 그 오류를 심은 방문자 → 원문 판정으로 눌러 맞음 · 다른 판정으로 눌러 틀림 (week2_rules_table.txt)
        //       ② 새 서류 · 도구가 처음 나오는 일차 (간이 6 · 온도계 7 · 범죄DB 9 · 정밀 · 청진기 10) + 일차마다 캡처
        //       ③ 5일차부터 맞게 처리하며 10일차 정산까지 진행
        // 한 장면만 (E9): -day N -visitor K [-kind 오류이름] [-stay]
        //   N일차 K번째 방문자를 띄우고 (kind를 주면 그 오류를 심은 방문자로 바꿈) 방문자 · 서류마다 · 도구 · 범죄 DB 캡처. -stay면 끄지 않고 그대로 둠
        IEnumerator Week2CheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var ck = new CheckLog(dir);
            var log = ck.Log;
            float settle = DropTime + DropStagger * 3 + 0.25f;
            Visitor Make(ErrorKind kind, int seed, Func<Visitor, bool> want = null) => MakeVisitor(kind, seed, want, seeds: 1, tries: 300);
            void Show(Visitor v) { StopTalk(); _visitors[_vi] = v; ShowVisitor(); }
            void Enter(int day) { ChooseDay(day - 1); StartDay(); }
            // 화면에 그려진 글자 크기 (px): 자동 줄임 뒤 크기 × 화면 배율 (C153)
            static Text FindText(Transform root, string name, string parent = null) =>
                root == null ? null : root.GetComponentsInChildren<Text>(true).FirstOrDefault(t => t.name == name && (parent == null || t.transform.parent.name == parent));
            static string Px(Text t)
            {
                if (t == null) return "없음";
                // C194: 자동 맞춤 크기는 이미 화면 배율이 곱해진 값 → 배율로 나눈 뒤 lossyScale을 한 번만 곱함
                float size = t.resizeTextForBestFit ? t.cachedTextGenerator.fontSizeUsedForBestFit / (t.pixelsPerUnit > 0 ? t.pixelsPerUnit : 1f) : t.fontSize;
                return $"{Mathf.RoundToInt(size * t.transform.lossyScale.y)}px";
            }
            string Info(Visitor v) =>
                $"{Who(v)} 심은 오류 {v.Planted} → 정답 {Name(v.Correct)} ({Fmt.ErrorText(v.Reason)})" +
                (v.Cert != null && Day.HasVitals ? $" / 소견서 체온 {Fmt.Temp(v.Cert.TempX10)} · 다시 잰 체온 {Fmt.Temp(v.BodyTempX10)}" : "") +
                (v.Detail != null ? $" / 정밀: 폐활량 {v.Detail.Lung} · 청진기 다시 들으면 {(v.LungRecheckNormal ? "정상" : "그대로")}" : "") +
                (v.Violent ? $" / 폭력: \"{v.Line}\"" : "");

            yield return null;
            log.AppendLine($"[{DateTime.Now:HH:mm:ss}] seed {_seed} / 화면 {Screen.width}x{Screen.height} / 일차 {_days.Count}개");

            // ── 한 장면만 (-day N -visitor K [-kind]) ──
            int argDay = ArgInt("-day", 0);
            if (argDay >= 1 && argDay <= _days.Count)
            {
                // 시작 화면(일차 버튼) · 그 일차 안내 화면도 캡처 (C149)
                yield return ck.Shot("start_screen", 0.3f);
                ChooseDay(argDay - 1);
                yield return ck.Shot($"day{argDay}_intro", 0.3f);
                log.AppendLine($"  글자 크기 (C153): 안내 설명 {Px(FindText(_overlay, "Brief"))} · 안내 규칙 줄 {Px(FindText(_overlay, "Rule"))} · 위쪽 날짜 칸 {Px(_header)} \"{_header.text}\"");
                StartDay();
                _vi = Mathf.Clamp(ArgInt("-visitor", 1) - 1, 0, _visitors.Count - 1);
                string kindArg = ArgStr("-kind");
                if (kindArg != null && Enum.TryParse(kindArg, out ErrorKind kk)) _visitors[_vi] = Make(kk, _seed + _vi) ?? _visitors[_vi];
                ShowVisitor();
                yield return SkipTalk();
                string tag = $"day{Day.Day}_visitor{_vi + 1}";
                log.AppendLine($"{Day.DayLabel} {_counter.text}: {Info(V)}");
                yield return ck.Shot(tag, settle);
                for (int i = 0; i < _docKinds.Count; i++)
                {
                    OpenDoc(i);
                    yield return ck.Shot($"{tag}_doc_{GrabKey(_docKinds[i])}", ZoomTime + 0.3f);
                    if (_docKinds[i] == Doc.Cert)
                        log.AppendLine($"  글자 크기 (C153 · C216 03 양식): 소견서 제목 {Px(FindText(_docView, "Title"))} · 이름 칸 라벨 {Px(FindText(_docView, "Label0"))} · 맥박 칸 라벨 {Px(FindText(_docView, "Label2"))}");
                    // C211: 온도계 · 청진기는 NPC 영역 테이블 위 상자 안 → 서류를 열어도 상자는 그대로 보임 (서류 아래에 비치지 않음)
                    if (_thermoBtn != null || _stethoBtn != null) ck.Expect(_boxBtn.gameObject.activeInHierarchy, $"C211: {DocName(_docKinds[i])} 연 동안에도 테이블 위 소품 상자 보임");
                    CloseDoc();
                }
                if (_thermoBtn != null)
                {
                    _thermoBtn.onClick.Invoke(); yield return ThermoDone(); log.AppendLine($"  온도계: {_thermoText.text}"); yield return ck.Shot($"{tag}_thermometer");
                    log.AppendLine($"  글자 크기 (C153): 온도계 버튼 제목 {Px(FindText(_thermoBtn.transform, "Title"))} · 결과 {Px(_thermoText)}" + (_stethoBtn != null ? $" · 청진기 버튼 제목 {Px(FindText(_stethoBtn.transform, "Title"))}" : ""));
                }
                if (_stethoBtn != null) { _stethoBtn.onClick.Invoke(); log.AppendLine($"  청진기: {_stethoText.text}"); yield return ck.Shot($"{tag}_stethoscope"); }
                if (Day.HasCrimeDb) { _termTab = 2; RebuildTerminal(); yield return ck.Shot($"{tag}_crimedb"); _termTab = 0; RebuildTerminal(); }
                log.AppendLine($"한 장면 실패 {ck.Fails}건");
                yield return EndCheck(dir, "week2check_log.txt", log, HasArg("-stay"));
                yield break;
            }

            // ── ① 규칙표: 항목마다 원문 판정 채점 ──
            var table = new StringBuilder();
            table.AppendLine("| 일차 | 항목 (심은 오류) | 원문 판정 | 게임 정답 | 원문 판정으로 누름 | 다른 판정으로 누름 | 결과 |");
            table.AppendLine("|:-:|---|:-:|:-:|:-:|:-:|:-:|");
            // 원문 판정 (C178: 간이 검사 사살 · 온도계 다시 잰 40.0 이상 사살 추가)
            Verdict Want(ErrorKind k, Visitor v) => k switch
            {
                ErrorKind.None => Verdict.Pass,
                ErrorKind.OutsiderAppearance or ErrorKind.NotInDatabase or ErrorKind.TempKill or ErrorKind.CriminalViolent or ErrorKind.PulseKill or ErrorKind.BpKill => Verdict.Kill, // C189 DB 미등록 → 사살
                ErrorKind.ForgedStamp or ErrorKind.CertStampForged or ErrorKind.DetailStampForged or ErrorKind.DeepStampForged => Verdict.Report,
                ErrorKind.TempFever => Rules.ThermometerUsable(v, Day) ? Rules.TempVerdict(v.BodyTempX10) : Verdict.Deny,
                ErrorKind.LungNoise => Day.Stethoscope && v.LungRecheckNormal ? Verdict.Pass : Verdict.Deny,
                _ => Verdict.Deny,
            };
            ErrorKind WantReason(ErrorKind k, Visitor v) => k == ErrorKind.TempFever && Want(k, v) == Verdict.Kill ? ErrorKind.TempRecheckKill : k;
            int rows = 0, rowFails = 0;
            for (int d = 6; d <= 10; d++)
            {
                Enter(d);
                var cases = new List<(ErrorKind k, string label, Func<Visitor, bool> want)> { (ErrorKind.None, "문제 없음", null) };
                foreach (var k in Day.Rules)
                {
                    if (k == ErrorKind.TempFever && Day.Thermometer)
                    {
                        // C207: 저체온(35.0~35.9)은 매뉴얼 체온 줄(초안 6-3)에 없어 생성기가 심지 않음 → 줄 뺌
                        cases.Add((k, "체온 37.1~39.9 · 온도계 다시 재면 정상", v => Rules.Fever(v.Cert.TempX10) && Rules.TempNormal(v.BodyTempX10)));
                        cases.Add((k, "체온 37.1~39.9 · 온도계 다시 재도 그대로", v => Rules.Fever(v.Cert.TempX10) && v.BodyTempX10 == v.Cert.TempX10));
                        cases.Add((k, "체온 37.1~39.9 · 온도계 다시 재면 40.0 이상", v => Rules.Fever(v.Cert.TempX10) && v.BodyTempX10 >= Week2Temp.KillFrom));
                    }
                    else if (k == ErrorKind.TempFever)
                    {
                        // C207: 저체온 줄 뺌 (위와 같음)
                        cases.Add((k, "체온 37.1~39.9 발열 (온도계 없음)", v => Rules.Fever(v.Cert.TempX10)));
                    }
                    else if (k == ErrorKind.LungNoise)
                    {
                        cases.Add((k, "폐잡음 애매 · 청진기 다시 들으면 정상", v => v.LungRecheckNormal));
                        cases.Add((k, "폐잡음 애매 · 청진기 다시 들어도 그대로", v => !v.LungRecheckNormal));
                    }
                    else cases.Add((k, Fmt.ErrorText(k), null));
                }
                foreach (var (k, label, want) in cases)
                {
                    var v = Make(k, 1460 + d * 50 + rows, want);
                    if (v == null) { rowFails++; table.AppendLine($"| {d} | {label} | - | 방문자 못 만듦 | - | - | 실패 |"); continue; }
                    var w = Want(k, v);
                    Show(v);
                    Decide(w);
                    bool rightOk = _decided && _ledger.Entries.Last().Visitor == v && _ledger.Entries.Last().Correct;
                    var wrong = w == Verdict.Pass ? Verdict.Deny : Verdict.Pass;
                    Show(v);
                    Decide(wrong);
                    bool wrongOk = _decided && _ledger.Entries.Last().Visitor == v && !_ledger.Entries.Last().Correct;
                    bool reasonOk = w == Verdict.Pass ? v.Correct == Verdict.Pass : v.Reason == WantReason(k, v);
                    bool ok = v.Correct == w && rightOk && wrongOk && reasonOk;
                    if (!ok) rowFails++;
                    rows++;
                    table.AppendLine($"| {d} | {label} | {Name(w)} | {Name(v.Correct)} | {(rightOk ? "맞음" : "틀림")} | {Name(wrong)} → {(wrongOk ? "틀림" : "맞음")} | {(ok ? "통과" : "실패")} |");
                }
                yield return null;
            }
            ck.Fails += rowFails;
            log.AppendLine($"① 규칙표 {rows}줄 · 실패 {rowFails} (week2_rules_table.txt)");
            File.WriteAllText(Path.Combine(dir, "week2_rules_table.txt"), table.ToString());

            // ── ② 새 서류 · 도구가 처음 나오는 일차 ──
            for (int d = 5; d <= 10; d++)
            {
                ChooseDay(d - 1);
                yield return ck.Shot($"day{d}_intro", 0.3f);
                StartDay();
                // C188: 정밀 검역 소견서 · 청진기는 3주차 이후 → 10일차에도 없음 (서울 외 사람으로 확인)
                Show(Make(ErrorKind.None, 7000 + d, v => d < 10 || !ResidentDatabase.IsSeoul(v.Pass.Address)));
                yield return new WaitForSeconds(settle);
                bool vitals = Day.HasVitals && V.Cert != null, thermo = _thermoBtn != null, crime = _termTabs[2].gameObject.activeSelf, detail = _docKinds.Contains(Doc.Detail), stetho = _stethoBtn != null;
                log.AppendLine($"② {Day.DayLabel}: 간이 체온 칸 {vitals} · 온도계 {thermo} · 범죄 DB 탭 {crime} · 정밀 검역 소견서 {detail} · 청진기 {stetho} / 서류 [{string.Join(", ", _docKinds.Select(DocName))}]");
                // C207 (초안 6-1): 간이 체온 7 · 온도계 8 (전에는 간이 6 · 온도계 7). C216: 범죄DB 탭은 C212부터 범죄 이력 거부가 켜진 4일차~ (전 9일차~)
                ck.Expect(vitals == d >= 7 && thermo == d >= 8 && crime == CrimeTabDay && crime == d >= 4 && !detail && !stetho, $"{d}일차 처음 나오는 것 (간이 체온 7 · 온도계 8 · 범죄DB 탭 4 (C212)) · 정밀 · 청진기 없음 (C188)");
                if (d == 6)
                {
                    OpenDoc(_docKinds.IndexOf(Doc.Cert));
                    yield return ck.Shot("day6_cert_simple", ZoomTime + 0.3f);
                    log.AppendLine($"  {Info(V)} / 소견서 칸 [{string.Join(", ", _cells.Where(c => c.Src == Source.Quarantine).Select(c => Fmt.FieldName(c.Field)))}]");
                    CloseDoc();
                }
                if (d == 8) // C207: 온도계 8일차~
                {
                    foreach (bool normal in new[] { true, false })
                    {
                        Show(Make(ErrorKind.TempFever, 7100 + (normal ? 1 : 2), v => Rules.Fever(v.Cert.TempX10) && (normal ? Rules.TempNormal(v.BodyTempX10) : v.BodyTempX10 == v.Cert.TempX10)));
                        yield return new WaitForSeconds(settle);
                        if (normal) { OpenDoc(_docKinds.IndexOf(Doc.Cert)); yield return ck.Shot("day8_cert_fever", ZoomTime + 0.3f); CloseDoc(); }
                        _thermoBtn.onClick.Invoke();
                        yield return ThermoDone(); // C260
                        log.AppendLine($"  {Info(V)} → 온도계 \"{_thermoText.text}\" / 안내 줄 \"{_inspectLine.text}\"");
                        ck.Expect(_thermoText.text.Contains(normal ? "(정상)" : "(그대로)") && V.Correct == (normal ? Verdict.Pass : Verdict.Deny), $"8일차 온도계 다시 재기 → {(normal ? "정상 · 통과" : "그대로 · 거부")}");
                        yield return ck.Shot(normal ? "day8_thermometer_normal" : "day8_thermometer_same");
                    }
                }
                if (d == 8) yield return ck.Shot("day8_visitor");
                if (d == 9)
                {
                    Show(Make(ErrorKind.CriminalRecord, 9101));
                    yield return new WaitForSeconds(settle);
                    _termTab = 2; RebuildTerminal();
                    log.AppendLine($"  {Info(V)} / 범죄 DB: {Record?.CriminalRecord} · {Record?.Disposition}");
                    yield return ck.Shot("day9_crimedb");
                    Show(Make(ErrorKind.CriminalViolent, 9102));
                    yield return new WaitForSeconds(settle);
                    log.AppendLine($"  {Info(V)}");
                    ck.Expect(V.Correct == Verdict.Kill, "9일차 폭력적인 행동 → 사살");
                    _termTab = 2; RebuildTerminal();
                    yield return ck.Shot("day9_violent");
                }
                if (d == 10)
                {
                    // C188 (4차 회의 버그 6): 서울 외 사람도 정밀 검역 소견서 없음 · 정답 통과 · 정밀 칸은 "(준비 중)"
                    log.AppendLine($"  서울 외 사람 {Info(V)} / 주소 {Record?.Address} / 서류 [{string.Join(", ", _docKinds.Select(DocName))}]");
                    ck.Expect(!_docKinds.Contains(Doc.Detail) && V.Detail == null && V.Correct == Verdict.Pass, "10일차 서울 외 사람: 정밀 검역 소견서 없음 → 통과 (C188)");
                    OpenDoc(_docKinds.IndexOf(Doc.Cert));
                    // C212: 03 양식에는 단계 칸이 없음 → 펼친 소견서 제목이 "간이 검역 소견서"인지 봄 (전에는 정밀 칸 "(준비 중)")
                    var lv1 = FindText(_docView, "Title");
                    log.AppendLine($"  검역 소견서 제목 \"{lv1?.text}\"");
                    ck.Expect(lv1 != null && lv1.text == "간이 검역 소견서", "10일차 검역 소견서 = 간이 (정밀 없음, C188 · C212)");
                    yield return ck.Shot("day10_cert_no_detail", ZoomTime + 0.3f);
                    CloseDoc();
                    Show(Make(ErrorKind.None, 10200, v => ResidentDatabase.IsSeoul(v.Pass.Address)));
                    yield return new WaitForSeconds(settle);
                    log.AppendLine($"  서울 사람 {Info(V)} / 서류 [{string.Join(", ", _docKinds.Select(DocName))}]");
                    ck.Expect(!_docKinds.Contains(Doc.Detail) && V.Correct == Verdict.Pass, "10일차 서울 사람은 간이만 → 통과");
                }
            }

            // ── ③ 5일차부터 맞게 처리하며 10일차 정산까지 ──
            log.AppendLine("③ 5일차 → 10일차 진행");
            Enter(5);
            int lastDay = -1;
            bool reached = false;
            for (float until = Time.time + 240f; Time.time < until;)
            {
                yield return null;
                if (_overlay != null)
                {
                    var names = _overlay.GetComponentsInChildren<Button>().Select(b => b.name).ToList();
                    if (names.Contains("Start"))
                    {
                        if (Day.Day == 6 && lastDay != 6) yield return ck.Shot("flow_day6_intro_after_day5", 0.2f);
                        lastDay = Day.Day;
                        Press("Start");
                        continue;
                    }
                    if (names.Contains("Next"))
                    {
                        string btn = OverlayButtons();
                        log.AppendLine($"  {Day.Day}일차 정산: 처리 {_ledger.Entries.Count}명 · 실수 {_ledger.Mistakes} · 버튼 \"{btn}\"");
                        if (Day.Day == 10)
                        {
                            reached = true;
                            ck.Expect(btn.Contains("다음 날"), "10일차 정산 → 다음 날 (11일차, C276)");
                            yield return ck.Shot("flow_day10_settlement", 0.2f);
                            break;
                        }
                        Press("Next");
                        continue;
                    }
                    log.AppendLine($"  예상 못 한 창: {OverlayTexts()}");
                    break;
                }
                if (_talking) { _talkSkip = true; continue; }
                if (!_decided) Decide(IsStory(V) ? Verdict.Deny : V.Correct);
                else Next();
            }
            ck.Expect(reached, "5일차 끝 → 6일차 시작 → 10일차 끝까지 진행");
            log.AppendLine($"실패 {ck.Fails}건");
            log.AppendLine(OverflowLog());
            yield return EndCheck(dir, "week2check_log.txt", log);
        }

        // ───────────── C147 2주차 스토리 이벤트 확인 (-storycheck <폴더>) ─────────────
        // 전체: 경로 A~E를 6일차부터 10일차 정산까지 실제로 진행 (일반 방문자는 맞게 처리, 스토리 인물은 선택지 버튼을 눌러 고름)
        //       분기마다 캡처 · 정산마다 식량 · 엔딩 조건 · 저장 파일(save.json) 값 확인 → story_branch_table.txt
        //       경로 C는 9일차 시작 화면에서 저장 파일로 이어 하기(불러오기) 후 계속
        // 한 장면만 (E9): -day N [-han6 trade|refuse] [-kim7 1~3] [-park8 hide|nohide] [-food F] [-pick K] [-stay]
        //   N일차를 그 상태로 시작해 스토리 인물을 바로 띄움. -pick K면 K번째 선택지를 눌러 결과까지. -stay면 끄지 않음 (-pick 없이 -stay = 직접 고름)
        IEnumerator StoryCheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var ck = new CheckLog(dir);
            var log = ck.Log;
            void PressChoice(int k) => _choicePanel.GetComponentsInChildren<Button>().First(b => b.name == $"Choice{k}").onClick.Invoke();
            // C159: 2주차 스토리 장면에 판정 표시가 없는지 — 판정 띠(체크 · X 그림) · 다음 방문자 버튼 · 판정 장부 · 화면 글자 속 판정 글자
            string[] markWords = { "✓", "✔", "✗", "✘", "×", "○", "맞음", "틀림", "정답", "오답", "경고" }; // C293: 판정 띠 머리 글이 "경고"로 바뀜
            string MarkText()
            {
                var hit = new List<string>();
                foreach (var tx in _canvas.GetComponentsInChildren<Text>())
                    foreach (var w in markWords)
                        if (tx.text.Contains(w)) hit.Add($"{w}({tx.name} \"{tx.text.Replace("\n", " ")}\")");
                return string.Join(" ", hit);
            }
            string NoMark(out bool ok)
            {
                bool band = _verdictBand.gameObject.activeInHierarchy, next = _nextBtn.gameObject.activeSelf;
                bool inLedger = _ledger.Entries.Any(e => IsWeek2(e.Visitor));
                string words = MarkText();
                ok = !band && !next && !inLedger && words == "";
                return $"판정 띠 {band} · 다음 버튼 {next} · 판정 장부에 있음 {inLedger} · 판정 글자 [{words}]";
            }
            string BranchKey(string id) => id switch
            {
                Week2Story.Han6 => _w2.HanTrade == 1 ? "trade" : "refuse",
                Week2Story.Kim7 => "pick" + _w2.KimAnswer,
                Week2Story.Park8 => _w2.ParkHide == 1 ? "hide" : "nohide",
                Week2Story.Han9 => _w2.HanShare == 1 ? "share" : _w2.HanShare == 0 ? "noshare" : "reward",
                _ => "talk",
            };

            yield return null;
            log.AppendLine($"[{DateTime.Now:HH:mm:ss}] seed {_seed} / 화면 {Screen.width}x{Screen.height} / 일차 {_days.Count}개 / 저장 {_savePath}");

            // ── 한 장면만 ──
            int argDay = ArgInt("-day", 0);
            if (argDay >= 6 && argDay <= _days.Count)
            {
                ChooseDay(argDay - 1);
                var s = new Week2State();
                string h = ArgStr("-han6");
                if (h == "trade") { s.HanTrade = 1; s.Food += Week2Temp.HanTradeFood; } else if (h == "refuse") s.HanTrade = 0;
                int kim = ArgInt("-kim7", 0);
                if (kim >= 1 && kim <= 3) s.KimAnswer = kim;
                string p = ArgStr("-park8");
                if (p == "hide") s.ParkHide = 1; else if (p == "nohide") s.ParkHide = 0;
                s.Food = ArgInt("-food", s.Food);
                _w2 = s;
                StartDay();
                int at = _visitors.FindIndex(IsWeek2);
                log.AppendLine($"{Day.DayLabel} 시작 상태: {_w2} / 스토리 인물 {(at >= 0 ? $"{at + 1}번째 {_visitors[at].Pass.Name}" : "없음 (9일차 한00은 -han6 trade일 때만)")}");
                if (at >= 0)
                {
                    StopTalk(); _vi = at; ShowVisitor();
                    string tag = $"scene_day{Day.Day}_{V.Story}";
                    while (_talking && !ChoiceOpen && !_leaving) { _talkSkip = true; yield return null; }
                    int pick = ArgInt("-pick", 0);
                    if (ChoiceOpen)
                    {
                        yield return ck.Shot(tag + "_choice");
                        if (pick >= 1)
                        {
                            PressChoice(pick);
                            yield return null;
                            while (_talking && !_leaving) { _talkSkip = true; yield return null; }
                            yield return ck.Shot($"{tag}_{BranchKey(V.Story)}", 0.2f); // 마지막 대사 뒤 스스로 나가는 중
                        }
                    }
                    else yield return ck.Shot($"{tag}_{BranchKey(V.Story)}", 0.2f);
                    string marks = NoMark(out bool okMark);
                    if (!ChoiceOpen) ck.Expect(okMark, $"{Day.Day}일차 {Week2Story.Speaker(V.Story)} 판정 표시 없음: {marks}");
                    log.AppendLine($"  나가는 중 {_leaving} / 정산 줄 \"{Week2Story.Summary(Day.Day, _w2)}\" / 상태: {_w2}");
                }
                yield return EndCheck(dir, "storycheck_log.txt", log, HasArg("-stay"));
                yield break;
            }

            // ── 경로 A~E: 6일차 → 10일차 정산 ──
            var table = new StringBuilder();
            table.AppendLine("| 경로 | 일차 | 인물 | 고른 선택 | 띠 (기록) | 정산 식량 | 정산 엔딩 조건 | 저장 파일 (식량 · 조건) | 결과 |");
            table.AppendLine("|:-:|:-:|---|---|---|:-:|---|---|:-:|");
            var paths = new (string name, int[] picks, int food, string cond)[]
            {
                ("A", new[] { 1, 1, 1, 1 }, 6, "동맹 1 · 벙커 1"),
                ("B", new[] { 1, 2, 1, 2 }, 8, "동맹 1 · 벙커 1 · 한00 사망"),
                ("C", new[] { 1, 3, 2, 0 }, 12, "동맹 1 · 동맹 2"),
                ("D", new[] { 2, 1, 2, 0 }, 10, "동맹 2"),
                ("E", new[] { 2, 2, 1, 0 }, 10, "벙커 1"),
            };
            var shotDone = new HashSet<string>();
            foreach (var (pname, picks, food, cond) in paths)
            {
                log.AppendLine($"── 경로 {pname} (6·7·8·9일차 선택 {string.Join("-", picks)}, 기대 식량 {food} · 조건 {cond})");
                ChooseDay(5);
                string lastPick = "", lastBand = "";
                bool done = false, loaded = false;
                for (float until = Time.time + 300f; Time.time < until;)
                {
                    yield return null;
                    if (_overlay != null)
                    {
                        var names = _overlay.GetComponentsInChildren<Button>().Select(b => b.name).ToList();
                        if (names.Contains("Start"))
                        {
                            if (pname == "C" && Day.Day == 9 && !loaded)
                            {
                                // 게임을 끄고 다시 켠 것처럼 상태를 비운 뒤 저장 파일로 이어 하기
                                loaded = true;
                                string before = _w2.ToString();
                                _w2 = new Week2State();
                                var save = SaveData.Load(_savePath);
                                ck.Expect(save != null && !save.InDay && save.DayIndex == 8, "경로 C 9일차 시작 저장 파일 있음");
                                if (save != null) LoadGame(save);
                                log.AppendLine($"  9일차 시작에서 이어 하기: 전 [{before}] / 후 [{_w2}]");
                                ck.Expect(_w2.ToString() == before, "경로 C 이어 하기 뒤 2주차 상태(식량 · 선택 · 조건) 같음");
                                continue;
                            }
                            lastPick = lastBand = "";
                            Press("Start");
                            if (Day.Day == 9)
                            {
                                bool han = _visitors.Any(v => v.Story == Week2Story.Han9);
                                log.AppendLine($"  9일차 방문자 {_visitors.Count}명, 한00 있음 {han}");
                                ck.Expect(han == (_w2.HanTrade == 1), $"경로 {pname} 9일차 한00 등장 = 6일차 교환 ({_w2.HanTrade == 1})");
                            }
                            continue;
                        }
                        if (names.Contains("Next"))
                        {
                            int d = Day.Day;
                            bool last = d == 10; // 2주차 끝 (C276: 게임은 15일차까지)
                            bool shown = _overlay.GetComponentsInChildren<Text>().Any(x => x.name == "Week2" && x.text.Contains($"식량 {_w2.Food} ") && x.text.Contains(_w2.ConditionText));
                            ck.Expect(shown, $"경로 {pname} {d}일차 정산에 식량 · 엔딩 조건 줄");
                            // C159: 스토리 선택은 판정 점수 · 실수 수에 안 들어감 (정산 목록 줄 = 일반 방문자 수, 실수 = 틀린 일반 방문자 수)
                            int plain = _visitors.Count(v => !IsWeek2(v));
                            ck.Expect(_ledger.Entries.Count == plain && _ledger.Entries.All(e => !IsWeek2(e.Visitor)) && _ledger.Mistakes == _ledger.Entries.Count(e => !e.Correct),
                                $"경로 {pname} {d}일차 정산 판정 목록 {_ledger.Entries.Count}줄 = 일반 방문자 {plain}명 · 스토리 인물 줄 없음 · 실수 {_ledger.Mistakes}");
                            if (pname == "A" || (pname == "C" && d == 9)) yield return ck.Shot($"{pname}_day{d}_settlement", 0.2f);
                            var sv = SaveData.Load(_savePath); // 마지막 방문자 뒤 자동 저장
                            bool saveOk = sv?.Week2 != null && sv.Week2.ToString() == _w2.ToString();
                            if (!last)
                            {
                                Press("Next"); // 다음 날 안내 화면 → 자동 저장
                                var sv2 = SaveData.Load(_savePath);
                                saveOk &= sv2?.Week2 != null && !sv2.InDay && sv2.DayIndex == d && sv2.Week2.ToString() == _w2.ToString();
                            }
                            ck.Expect(saveOk, $"경로 {pname} {d}일차 저장 파일 2주차 상태 = 게임 상태{(last ? "" : " (다음 날 시작 저장 포함)")}");
                            string who = Week2Story.Speaker(Week2Story.Ids[d - 6]);
                            if (lastPick == "") { lastPick = "(오지 않음)"; lastBand = "-"; }
                            table.AppendLine($"| {pname} | {d} | {who} | {lastPick} | {lastBand} | {_w2.Food} | {_w2.ConditionText} | {(sv?.Week2 == null ? "없음" : $"{sv.Week2.Food} · {sv.Week2.ConditionText}")} | {(saveOk && shown ? "통과" : "실패")} |");
                            if (last)
                            {
                                ck.Expect(_w2.Food == food && _w2.ConditionText == cond, $"경로 {pname} 10일차 끝 식량 {_w2.Food} (기대 {food}) · 조건 {_w2.ConditionText} (기대 {cond})");
                                done = true;
                                break;
                            }
                            continue;
                        }
                        log.AppendLine($"  예상 못 한 창: {OverlayTexts()}");
                        break;
                    }
                    if (ChoiceOpen)
                    {
                        int pk = picks[Day.Day - 6];
                        string key = $"day{Day.Day}_{V.Story}_choice";
                        ck.Expect(!_passBtn.interactable && !_denyBtn.interactable && !_killBtn.interactable && !_nextBtn.gameObject.activeSelf, $"{Day.Day}일차 {V.Pass.Name} 선택지 동안 판정 · 다음 버튼 잠김");
                        if (shotDone.Add(key)) yield return ck.Shot(key);
                        lastPick = $"{pk}) {Week2Story.Get(V.Story, _w2).Choices[pk - 1]}";
                        PressChoice(pk);
                        continue;
                    }
                    if (_leaving && IsWeek2(V))
                    {
                        // C159: 모든 2주차 스토리 인물은 마지막 대사 뒤 스스로 나감 (판정 띠 · 다음 버튼 없음). 나가기 시작할 때 한 번 확인
                        if (lastBand == "")
                        {
                            if (lastPick == "") lastPick = "(선택 없음)";
                            string marks = NoMark(out bool okMark);
                            lastBand = $"스스로 나감 · 판정 표시 {(okMark ? "없음" : "있음")}";
                            ck.Expect(okMark, $"경로 {pname} {Day.Day}일차 {V.Pass.Name} {BranchKey(V.Story)} 판정 표시 없음: {marks}");
                            log.AppendLine($"  {Day.Day}일차 {V.Pass.Name}: {lastPick} → 대사 {_logContent.childCount}줄 → 스스로 나감 / 정산 줄 \"{Week2Story.Summary(Day.Day, _w2)}\" / {_w2}");
                            string key = $"day{Day.Day}_{V.Story}_{BranchKey(V.Story)}";
                            if (shotDone.Add(key)) yield return ck.Shot(key, 0.2f);
                        }
                        continue;
                    }
                    if (_talking) { _talkSkip = true; continue; }
                    if (!_decided) Decide(V.Correct);
                    else Next();
                }
                ck.Expect(done, $"경로 {pname} 6일차 → 10일차 정산까지 진행");
            }
            File.WriteAllText(Path.Combine(dir, "story_branch_table.txt"), table.ToString());
            log.AppendLine($"실패 {ck.Fails}건");
            log.AppendLine(OverflowLog());
            yield return EndCheck(dir, "storycheck_log.txt", log);
        }

        // ───────────── C169 스토리 장면 나가는 프레임 · 소리 확인 (-leavecheck <폴더>) ─────────────
        // 장면마다 마지막 대사(진00 · 위조 서류 강00은 처분) → 인물 나감 → 다음 방문자를 0.2초 간격으로 캡처 (입장 · 퇴장 움직임 켬)
        //   프레임마다 판정 띠 · 다음 방문자 버튼 · 초상 위치 · 색을 기록. 그 장면 인물이 있는 동안 재생한 소리 이름 기록 (도장 소리 0 확인)
        //   1주차 장면(3 · 4일차)은 그날 첫 방문자부터 진행 (일반 방문자는 맞게 처리) → 정산 화면 캡처 + 정답 · 실수 · 배급 · 강00 이벤트 선택 기록
        //   2주차 장면(6~10일차)은 그 상태로 일차를 시작해 바로 앞 일반 방문자를 처분 → 스토리 인물 (정산은 -storycheck에서 확인)
        //   C188 (4차 회의 버그 4): 앞 방문자 처분 뒤 버튼 없이 들어옴(강제 진입) · 인물이 나간 뒤 다음 방문자 버튼이 뜨고 누르기 전엔 다음 방문자 안 옴
        // 한 장면만 (E9): -scene 이름 [-stay]. 이름 = d3_jin_pass d3_jin_deny d3_kang d4_kang_pass d4_kang_deny d4_kang_thanks
        //   d6_trade d6_refuse d7_1 d7_2 d7_3 d8_hide d8_nohide d9_share d9_noshare d9_reward d10_gov
        IEnumerator LeaveCheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var ck = new CheckLog(dir);
            var log = ck.Log;
            _soundRec = new List<(int, int, string, float)>();
            IEnumerator Cap(string name)
            {
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, name + ".png"));
            }
            Week2State W2(int trade, int kim, int park)
            {
                var s = new Week2State { HanTrade = trade, KimAnswer = kim, ParkHide = park };
                if (trade == 1) s.Food += Week2Temp.HanTradeFood;
                return s;
            }
            var scenes = new (string id, int day, string jin, Week2State w2, string story, Verdict verdict, int pick)[]
            {
                ("d3_jin_pass", 3, null, null, "jin", Verdict.Pass, 0),
                ("d3_jin_deny", 3, null, null, "jin", Verdict.Deny, 0),
                ("d3_kang", 3, null, null, "kang", Verdict.Pass, 0),
                ("d4_kang_pass", 4, "통과", null, VisitorGenerator.KangForged, Verdict.Pass, 0),
                ("d4_kang_deny", 4, "통과", null, VisitorGenerator.KangForged, Verdict.Deny, 0),
                ("d4_kang_thanks", 4, "거부", null, VisitorGenerator.KangThanks, Verdict.Pass, 0),
                ("d6_trade", 6, null, W2(-1, 0, -1), Week2Story.Han6, Verdict.Pass, 1),
                ("d6_refuse", 6, null, W2(-1, 0, -1), Week2Story.Han6, Verdict.Pass, 2),
                ("d7_1", 7, null, W2(1, 0, -1), Week2Story.Kim7, Verdict.Pass, 1),
                ("d7_2", 7, null, W2(1, 0, -1), Week2Story.Kim7, Verdict.Pass, 2),
                ("d7_3", 7, null, W2(1, 0, -1), Week2Story.Kim7, Verdict.Pass, 3),
                ("d8_hide", 8, null, W2(1, 1, -1), Week2Story.Park8, Verdict.Pass, 1),
                ("d8_nohide", 8, null, W2(1, 1, -1), Week2Story.Park8, Verdict.Pass, 2),
                ("d9_share", 9, null, W2(1, 1, 1), Week2Story.Han9, Verdict.Pass, 1),
                ("d9_noshare", 9, null, W2(1, 1, 1), Week2Story.Han9, Verdict.Pass, 2),
                ("d9_reward", 9, null, W2(1, 1, 0), Week2Story.Han9, Verdict.Pass, 0),
                ("d10_gov", 10, null, W2(1, 1, 0), Week2Story.Gov10, Verdict.Pass, 0),
            };
            string one = ArgStr("-scene");
            if (one != null) scenes = scenes.Where(x => x.id == one).ToArray();
            yield return null;
            log.AppendLine($"[{DateTime.Now:HH:mm:ss}] seed {_seed} / 화면 {Screen.width}x{Screen.height} / 장면 {scenes.Length}개{(one != null ? $" (-scene {one})" : "")} / 입장 · 퇴장 움직임 {_walkOn}");
            var table = new StringBuilder();
            table.AppendLine("| 장면 | 강제 진입 (버튼 없이 들어옴) | 나가기 전 프레임 | 판정 띠 보인 프레임 | 나간 뒤 다음 버튼 보인 프레임 | 버튼 전에 다음 방문자 옴 | 그 장면 소리 | 도장 소리 | 결과 |");
            table.AppendLine("|---|:-:|:-:|:-:|:-:|:-:|---|:-:|:-:|");
            // C188 (4차 회의 261201 버그 4): 앞 방문자 처분 뒤 스토리 인물이 "다음 방문자" 버튼 없이 들어오는지 (강제 진입). 결과는 forcedCol
            string forcedCol = "-";
            IEnumerator ForcedIn(int si, string id)
            {
                float tf = Time.time;
                bool btn = false;
                while (_vi < si && _overlay == null && Time.time < tf + 10f) { if (_nextBtn.gameObject.activeSelf) btn = true; yield return null; }
                bool ok = _vi == si && !btn;
                log.AppendLine($"  강제 진입: 앞 방문자 처분 → {Time.time - tf:0.0}초 뒤 {(_vi == si ? "스토리 인물 들어옴" : "안 들어옴")} · 그동안 다음 방문자 버튼 {(btn ? "보임" : "안 보임")}");
                ck.Expect(ok, $"{id} 강제 진입 (앞 방문자 처분 뒤 다음 방문자 버튼 없이 들어옴)");
                forcedCol = ok ? "예" : "아니오";
            }

            foreach (var sc in scenes)
            {
                forcedCol = "-";
                log.AppendLine($"── {sc.id} ({sc.day}일차 {sc.story}{(sc.pick > 0 ? $" 선택 {sc.pick}" : "")}{(sc.story == "jin" || sc.story == VisitorGenerator.KangForged ? $" 처분 {Name(sc.verdict)}" : "")})");
                CloseOverlay();
                ChooseDay(sc.day - 1);
                _jinChoice = sc.jin;
                if (sc.w2 != null) _w2 = sc.w2.Clone();
                StartDay();
                int si = _visitors.FindIndex(v => v.Story == sc.story);
                if (si < 0) { ck.Expect(false, $"{sc.id} 스토리 인물 없음"); continue; }
                bool week1 = sc.day <= 5;
                if (!week1)
                {
                    StopTalk();
                    // C188: 바로 앞 일반 방문자를 띄워 처분 → 스토리 인물 강제 진입 확인
                    bool entered = false;
                    if (si > 0 && !IsStory(_visitors[si - 1])) { _vi = si - 1; ShowVisitor(); yield return null; while (_entering) yield return null; Decide(V.Correct); yield return ForcedIn(si, sc.id); entered = _vi == si; } // C229: 입장 잠금이 끝난 뒤 처분
                    if (!entered) { StopTalk(); _vi = si; ShowVisitor(); }
                }
                else
                {
                    // 앞 방문자를 맞게 처리하며 스토리 인물까지 (대사만 하는 인물은 대사를 넘기고 나간 뒤 다음 방문자 버튼과 같은 Next)
                    // C188: 스토리 인물 바로 앞 방문자는 처분 뒤 Next를 부르지 않고 강제 진입을 기다림
                    for (float until = Time.time + 120f; _vi < si && Time.time < until;)
                    {
                        if (_talking && !_leaving) _talkSkip = true;
                        else if (_leaving) { }
                        else if (!_decided) Decide(IsStory(V) ? Verdict.Deny : V.Correct);
                        else if (_vi == si - 1) { yield return ForcedIn(si, sc.id); if (_vi < si && _overlay == null) Next(); continue; }
                        else Next();
                        yield return null;
                    }
                }
                ck.Expect(_vi == si && _overlay == null, $"{sc.id} 스토리 인물 {si + 1}/{_visitors.Count}번째 띄움");
                yield return new WaitForSeconds(VisitorWalk.EnterTime + 0.1f); // 걸어 들어오는 움직임이 끝날 때까지
                // 마지막 대사까지 넘김. 진00 · 위조 서류 강00: 대사가 끝나 통과 · 거부를 누를 수 있을 때까지
                bool choiceVerdict = sc.story == "jin" || sc.story == VisitorGenerator.KangForged;
                for (float until = Time.time + 60f; Time.time < until;)
                {
                    if (ChoiceOpen && sc.pick > 0) { _choicePanel.GetComponentsInChildren<Button>().First(b => b.name == $"Choice{sc.pick}").onClick.Invoke(); yield return null; continue; }
                    if (_leaving || (choiceVerdict && !_talking)) break;
                    if (_talking) _talkSkip = true;
                    yield return null;
                }
                // 프레임 0: 마지막 대사가 보이는 때. 진00 · 강00은 여기서 처분을 누름
                float t0 = Time.time;
                int bandFrames = 0, nextFrames = 0, beforeGone = 0, after = 0;
                bool pressedNext = false;
                string F(int k) => $"{sc.id}_f{k:00}";
                string State()
                {
                    var top = FaceView.LastTop;
                    string face = top == null ? "초상 없음" : $"초상 x {top.anchoredPosition.x:0} · y {top.anchoredPosition.y:0} · 밝기 {FaceView.LastTopImage.color.r:0.00}";
                    return $"방문자 {_vi + 1}/{_visitors.Count} {(_vi < _visitors.Count ? V.Story ?? "일반" : "-")} / 나가는 중 {_leaving} / 판정 띠 {_verdictBand.gameObject.activeInHierarchy} \"{_verdictText.text.Replace("\n", " ")}\" / 다음 버튼 {_nextBtn.gameObject.activeSelf} / {face} / 대화창 \"{_speech.text}\" / 창 \"{OverlayTexts()}\"";
                }
                yield return Cap(F(0) + "_last_line");
                log.AppendLine($"  f00 0.0s {State()}");
                if (choiceVerdict)
                {
                    Decide(sc.verdict);
                    log.AppendLine($"  처분 {Name(sc.verdict)} 누름 (진00 선택 {_jinChoice} · 강00 선택 {(_kangChoice.HasValue ? Name(_kangChoice.Value) : "-")} · 자살 장면 차례 {_suicidePending})");
                }
                for (int k = 1; k <= 30; k++)
                {
                    yield return new WaitForSeconds(0.2f);
                    bool gone = _vi != si || _overlay != null;
                    if (!gone)
                    {
                        beforeGone++;
                        if (_verdictBand.gameObject.activeInHierarchy) bandFrames++;
                        if (_nextBtn.gameObject.activeSelf) nextFrames++;
                    }
                    yield return Cap($"{F(k)}_{Time.time - t0:0.0}s{(gone ? "_gone" : "")}");
                    log.AppendLine($"  f{k:00} {Time.time - t0:0.0}s {State()}");
                    if (gone && ++after >= 2) break;
                    if (!gone && k == 20)
                    {
                        // 4초가 지나도 안 나가면 (다음 방문자 버튼이 있는 경우) 버튼과 같은 Next()로 넘김
                        pressedNext = true;
                        log.AppendLine("  4초 지나도 그대로 → 다음 방문자 버튼과 같은 Next()");
                        Next();
                    }
                }
                // C188 (4차 회의 버그 4): 인물이 나간 뒤 "다음 방문자" 버튼이 뜨고, 누르기 전에는 다음 방문자가 안 옴 (전 C169는 버튼 없이 스스로 다음)
                //   다음 방문자도 스토리 인물이면 강제 진입이라 버튼 없이 들어옴
                bool nextStory = si + 1 < _visitors.Count && IsStory(_visitors[si + 1]);
                bool earlyNext = !pressedNext && (_vi != si || _overlay != null) && !nextStory;
                var sounds = _soundRec.Where(s => s.day == sc.day - 1 && s.vi == si).Select(s => $"{s.name}@{s.t - t0:0.0}s").ToList();
                int stamps = _soundRec.Count(s => s.day == sc.day - 1 && s.vi == si && s.name == "Stamp");
                _soundRec.Clear();
                log.AppendLine($"  소리 (이 인물이 있는 동안, 0초 = 마지막 대사): [{string.Join(", ", sounds)}]");
                ck.Expect(beforeGone >= 3, $"{sc.id} 나가기 전 프레임 {beforeGone}장 (3장 이상)");
                ck.Expect(bandFrames == 0, $"{sc.id} 판정 띠 보인 프레임 {bandFrames}");
                ck.Expect(nextStory || nextFrames >= 1, $"{sc.id} 나간 뒤 다음 방문자 버튼 보인 프레임 {nextFrames} (1장 이상)");
                ck.Expect(!earlyNext, $"{sc.id} 다음 방문자 버튼을 누르기 전에는 다음 방문자 안 옴");
                ck.Expect(stamps == 0, $"{sc.id} 도장 소리 {stamps}번");
                bool ok = beforeGone >= 3 && bandFrames == 0 && (nextStory || nextFrames >= 1) && !earlyNext && stamps == 0 && forcedCol != "아니오";
                table.AppendLine($"| {sc.id} | {forcedCol} | {beforeGone} | {bandFrames} | {nextFrames} | {(earlyNext ? "예" : "아니오")} | {string.Join(", ", sounds.Select(s => s.Split('@')[0]).Distinct())} | {stamps} | {(ok ? "통과" : "실패")} |");

                if (!week1) continue;
                // 그날 끝까지 (일반 방문자 맞게) → 정산
                for (float until = Time.time + 120f; Time.time < until;)
                {
                    if (_overlay != null)
                    {
                        var names = _overlay.GetComponentsInChildren<Button>().Select(b => b.name).ToList();
                        if (names.Contains("Continue") && _suicideShown && !names.Contains("Next"))
                        {
                            yield return Cap($"{sc.id}_suicide");
                            log.AppendLine($"  강00의 자살 장면: \"{OverlayTexts()}\"");
                            _overlay.GetComponentsInChildren<Button>().First(b => b.name == "Continue").onClick.Invoke();
                            yield return null;
                            continue;
                        }
                        break;
                    }
                    if (_talking && !_leaving) _talkSkip = true;
                    else if (_leaving) { }
                    else if (!_decided) Decide(IsStory(V) ? sc.verdict : V.Correct);
                    else Next();
                    yield return null;
                }
                _suicideShown = false;
                yield return new WaitForSeconds(0.2f);
                yield return Cap($"{sc.id}_settlement");
                bool bomb = _kangChoice.HasValue && DayLedger.BombEnding(_jinChoice == "통과", _kangChoice.Value);
                log.AppendLine($"  정산: 정답 {_ledger.CorrectCount} · 실수 {_ledger.Mistakes} → {_ledger.Stage} / 배급 +{_ledger.Earned} 벌점 -{_ledger.Penalty} 사례 +{_ledger.Bonus} = {_ledger.Total}");
                log.AppendLine($"  정산 판정 목록: {string.Join(" / ", _ledger.Entries.Select(e => $"{(DayLedger.IsChoice(e.Visitor) ? "●" : e.Correct ? "○" : "×")} {Who(e.Visitor)} {Name(e.Chosen)}"))}");
                log.AppendLine($"  엔딩 조건: 진00 선택 {_jinChoice ?? "-"} · 강00 선택 {(_kangChoice.HasValue ? Name(_kangChoice.Value) : "-")} · 강00 자살 {_kangSuicide} · 자폭 배드 엔딩 {bomb} · 강00의 사례 {_kangThanked}");
                log.AppendLine($"  정산 화면 글자: {string.Join(" / ", _overlay == null ? new string[0] : _overlay.GetComponentsInChildren<Text>().Select(x => x.text.Replace("\n", " ")))}");
            }
            log.AppendLine($"실패 {ck.Fails}건");
            File.WriteAllText(Path.Combine(dir, "leavecheck_table.txt"), table.ToString());
            File.WriteAllText(Path.Combine(dir, "leavecheck_log.txt"), log.ToString());
            if (HasArg("-stay")) { _soundRec = null; yield break; }
            yield return new WaitForSeconds(0.5f);
            Application.Quit();
        }

        // ───────────── C151 스토리 인물 DB 칸 · 예약 초상 확인 (-storydbcheck <폴더>) ─────────────
        // ① 1·2주차 스토리 인물마다 그 장면을 띄워 주민등록 DB 칸(9일차~ 범죄 DB 칸도)에 "검색 결과 없음" 글자가 없는지 + 캡처
        // ② 1~10일차 일반 방문자를 seed 여러 개(기본 100, -seeds K)로 뽑아 스토리 초상 번호가 나온 횟수 (얼굴 · 통행증 사진 · 주민 DB)
        // 한 장면만 (E9): -day N [-story kang|jin|kang_thanks|kang_forged|han6|kim7|park8|han9|gov10] [-stay]
        //   N일차 그 스토리 인물을 띄워 DB 칸을 보여 줌 (뽑기 확인도 N일차만). -stay면 끄지 않음
        IEnumerator StoryDbCheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var ck = new CheckLog(dir);
            var log = ck.Log;
            string TermText() => string.Join(" / ", _termContent.GetComponentsInChildren<Text>().Select(x => x.text.Replace("\n", " ")).Where(x => x != ""));
            bool NoneShown() => _termContent.GetComponentsInChildren<Text>().Any(x => x.text.Contains("검색 결과 없음"));

            yield return null;
            int argDay = ArgInt("-day", 0);
            string argStory = ArgStr("-story");
            bool stay = HasArg("-stay");
            log.AppendLine($"[{DateTime.Now:HH:mm:ss}] 화면 {Screen.width}x{Screen.height} / 일차 {_days.Count}개 / 예약 초상 [{string.Join(", ", Portraits.Reserved.OrderBy(x => x))}]");

            // ── ① 스토리 인물 장면 DB 칸 ──
            var scenes = new (int day, string jin, int hanTrade, string story)[]
            {
                (3, null, -1, "kang"), (3, null, -1, "jin"),
                (4, "거부", -1, VisitorGenerator.KangThanks), (4, "통과", -1, VisitorGenerator.KangForged),
                (6, null, -1, Week2Story.Han6), (7, null, -1, Week2Story.Kim7), (8, null, -1, Week2Story.Park8),
                (9, null, 1, Week2Story.Han9), (10, null, -1, Week2Story.Gov10),
            };
            var storyPortraits = new HashSet<int>();
            log.AppendLine("── ① 스토리 인물 장면 DB 칸");
            foreach (var (day, jin, hanTrade, story) in scenes)
            {
                if (argDay > 0 && day != argDay) continue;
                if (argStory != null && story != argStory) continue;
                if (day > _days.Count) continue;
                StopTalk();
                ChooseDay(day - 1);
                _jinChoice = jin;
                _w2 = new Week2State();
                if (hanTrade == 1) { _w2.HanTrade = 1; _w2.Food += Week2Temp.HanTradeFood; }
                StartDay();
                int at = _visitors.FindIndex(v => v.Story == story);
                if (at < 0) { ck.Expect(false, $"{day}일차 {story} 없음"); continue; }
                StopTalk(); _vi = at; ShowVisitor();
                storyPortraits.Add(V.Face.Portrait);
                string who = V.Pass.Name;
                _termTab = 0; RebuildTerminal();
                yield return ck.Shot($"day{day}_{story}_db", 0.4f); // 지운 칸이 실제로 사라진 뒤 (캡처한 화면의 글자로 확인)
                bool none = NoneShown();
                string text = TermText();
                ck.Expect(V.Story == story && !none, $"{day}일차 {who} ({story}, 초상 p{V.Face.Portrait:00}) 주민등록 DB 칸 \"검색 결과 없음\" 없음 [{text}]");
                if (Day.HasCrimeDb)
                {
                    _termTab = 2; RebuildTerminal();
                    yield return ck.Shot($"day{day}_{story}_crimedb", 0.2f);
                    none = NoneShown(); text = TermText();
                    ck.Expect(V.Story == story && !none, $"{day}일차 {who} ({story}) 범죄 DB 칸 \"검색 결과 없음\" 없음 [{text}]");
                    _termTab = 0; RebuildTerminal();
                }
            }
            if (argDay > 0 && stay) { File.WriteAllText(Path.Combine(dir, "storydbcheck_log.txt"), log.ToString()); yield break; }

            // ── ② 예약 초상: 스토리 인물 초상 번호 = 예약 목록, 일반 방문자 · 주민 DB에 0회 ──
            log.AppendLine("── ② 예약 초상");
            var story2 = new HashSet<int> { _db.FindByName(ResidentDatabase.KangName).Face.Portrait, _db.FindByName(ResidentDatabase.JinName).Face.Portrait };
            foreach (var id in Week2Story.Ids) story2.Add(Week2Story.Portrait(id));
            story2.UnionWith(storyPortraits);
            log.AppendLine($"  스토리 인물 초상 [{string.Join(", ", story2.OrderBy(x => x))}]");
            ck.Expect(story2.IsSubsetOf(Portraits.Reserved), "스토리 인물 초상 번호가 모두 예약 목록에 있음");
            var dbHit = _db.All.Where(r => r.Name != ResidentDatabase.KangName && r.Name != ResidentDatabase.JinName && story2.Contains(r.Face.Portrait)).ToList();
            ck.Expect(dbHit.Count == 0, $"주민 DB(스토리 인물 빼고 {_db.All.Count() - 2}명) 스토리 초상 {dbHit.Count}명 {string.Join(" ", dbHit.Select(r => $"{r.Name}:p{r.Face.Portrait:00}"))}");
            // 예약 전(빈 목록) DB와 비교: 초상이 바뀐 주민 수 · 나이 범위 밖 초상을 받은 주민
            var savedRes = Portraits.Reserved.ToList();
            Portraits.Reserved.Clear();
            var db0 = ResidentDatabase.Generate(seed: 2050);
            Portraits.Reserved.UnionWith(savedRes);
            var changed = _db.All.Where(r => db0.FindByName(r.Name).Face.Portrait != r.Face.Portrait).ToList();
            log.AppendLine($"  예약 전과 초상이 바뀐 주민 {changed.Count}명: {string.Join(" ", changed.Select(r => $"{r.Name}({Portraits.Age(r.BirthDate)}{(Portraits.IsMale(r.ResidentId) ? "남" : "여")}) p{db0.FindByName(r.Name).Face.Portrait:00}→p{r.Face.Portrait:00}"))}");
            var off = _db.All.Where(r => { var e = Portraits.Get(r.Face.Portrait); int a = Portraits.Age(r.BirthDate); return a < e.MinAge || a > e.MaxAge; }).ToList();
            var off0 = db0.All.Where(r => { var e = Portraits.Get(r.Face.Portrait); int a = Portraits.Age(r.BirthDate); return a < e.MinAge || a > e.MaxAge; }).ToList();
            log.AppendLine($"  나이 범위 밖 초상 주민: 예약 전 {off0.Count}명 → 지금 {off.Count}명 {string.Join(" ", off.Select(r => $"{r.Name}({Portraits.Age(r.BirthDate)}) p{r.Face.Portrait:00}"))}");

            int seeds = Mathf.Max(1, ArgInt("-seeds", 100));
            int total = 0, faceHit = 0, photoHit = 0;
            var perDay = new StringBuilder();
            foreach (var d in _days)
            {
                if (argDay > 0 && d.Day != argDay) continue;
                int dayTotal = 0, dayHit = 0;
                for (int s = 1; s <= seeds; s++)
                    foreach (var (jinPassed, jinDenied, trade) in new[] { (false, false, -1), (true, false, 1), (false, true, 0) })
                    {
                        var w2 = new Week2State { HanTrade = trade };
                        var list = new VisitorGenerator(_db, s * 31 + d.Day) { JinPassed = jinPassed, JinDenied = jinDenied, Story = w2 }.GenerateDay(d);
                        foreach (var v in list.Where(v => v.Story == null))
                        {
                            dayTotal++;
                            bool f = story2.Contains(v.Face.Portrait), p = story2.Contains(v.Pass.Photo.Portrait);
                            if (f) faceHit++;
                            if (p) photoHit++;
                            if (f || p) dayHit++;
                        }
                    }
                total += dayTotal;
                perDay.AppendLine($"  {d.Day}일차: 일반 방문자 {dayTotal}명, 스토리 초상 {dayHit}회");
            }
            log.Append(perDay);
            ck.Expect(total > 0 && faceHit == 0 && photoHit == 0, $"일반 방문자 {total}명 (seed 1~{seeds} × 진00·한00 분기 3가지) 스토리 초상: 얼굴 {faceHit}회 · 통행증 사진 {photoHit}회");

            log.AppendLine($"실패 {ck.Fails}건");
            log.AppendLine(OverflowLog());
            yield return EndCheck(dir, "storydbcheck_log.txt", log, stay);
        }

        // ───────────── C161 DB 칸 3상태 · C165 서류 직접 펼침 확인 (-dbtabcheck <폴더>, 서류 탭 줄은 C165에서 없앰) ─────────────
        // 기본: ① 2일차 DB 칸 정상 ② 2일차 결과 없음 (DB에 없는 사람) ③ 6일차 한00 (검색할 이름 없음 = 잠금·검색 중)
        //       ④ 서류: 1일차 (1장) · 3일차 (3장) · 9일차 (범죄 DB 탭) · 10일차 (4장 + 범죄 DB 탭). 떨어짐 0~0.7초 0.1초마다 가림 검사 · 작은 서류 클릭 펼침 · 다시 클릭 접힘
        // 한 장면만 (E9): -day N -visitor K [-kind 오류] [-stay] → N일차 K번째 방문자의 떨어짐 · DB 칸 · 매뉴얼 · 범죄 DB (9일차~) · 서류마다 펼침·접힘. -alldays → 1~10일차
        // 글자 크기 목록 (X23): 장면마다 단말기 칸 · 서류 검토 칸 글자 전부의 화면 크기(px). 기준 20px 미만 수를 적음
        IEnumerator DbTabCheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var ck = new CheckLog(dir);
            var log = ck.Log;
            float settle = DropTime + DropStagger * 3 + 0.3f;
            Visitor Make(ErrorKind kind, int seed, Func<Visitor, bool> want = null) => MakeVisitor(kind, seed, want, seeds: 1, tries: 300);
            void Show(int idx, Visitor v = null) { StopTalk(); _vi = Mathf.Clamp(idx, 0, _visitors.Count - 1); if (v != null) _visitors[_vi] = v; ShowVisitor(); StopTalk(); }
            // C164 제외 묶음 (읽으라고 둔 글자가 아님): 작은 서류 그림 속 제목 · 잠긴 검사 칸 (준비 중)
            static string Excl(Text t)
            {
                var p = t.transform.parent;
                if (t.name == "Title" && p.name == "Button") return "작은 서류 그림 속 제목 (C161 전과 같은 크기, 펼치면 제목 22~24px)";
                if (p.name.StartsWith("Level") && p.GetComponentsInChildren<Text>().Any(x => x.text == "(준비 중)")) return "잠긴 검사 칸 (준비 중)";
                return null;
            }
            // C164: 칸에 맞춰 줄이는 글자가 가장 작은 크기에서도 칸에 다 안 들어가 잘렸는지 (줄인 크기로 다시 재서 칸 높이와 비교)
            static bool Cut(Text t)
            {
                if (!t.resizeTextForBestFit) return false;
                var r = t.rectTransform.rect;
                var set = t.GetGenerationSettings(r.size);
                set.resizeTextForBestFit = false;
                float scale = t.pixelsPerUnit > 0 ? t.pixelsPerUnit : 1f;
                // C194: fontSizeUsedForBestFit는 배율이 곱해진 값, 생성 설정은 배율 전 크기를 받음
                set.fontSize = t.cachedTextGenerator.fontSizeUsedForBestFit > 0 ? Mathf.RoundToInt(t.cachedTextGenerator.fontSizeUsedForBestFit / scale) : t.fontSize;
                float h = t.cachedTextGeneratorForLayout.GetPreferredHeight(t.text, set) / scale;
                if (t.horizontalOverflow == HorizontalWrapMode.Overflow) return h > r.height + 2f;
                return h > r.height + 2f;
            }
            int cutTotal = 0, exclTotal = 0;
            var boxes = new List<(string tag, string tab, float x0, float x1)>(); // C167 단말기 탭 박스 양끝
            // 단말기 칸 · 서류 검토 칸 안 보이는 글자 전부 (빈 글자 제외)
            void Fonts(string scene)
            {
                Canvas.ForceUpdateCanvases();
                var roots = new[] { _termContent.parent, _desk };
                var texts = roots.SelectMany(r => r.GetComponentsInChildren<Text>()).Where(t => !string.IsNullOrEmpty(t.text)).ToList();
                int low = texts.Count(t => Px(t) < MinPx && Excl(t) == null);
                int ex = texts.Count(t => Px(t) < MinPx && Excl(t) != null);
                int cut = texts.Count(Cut);
                ck.Below += low; exclTotal += ex; cutTotal += cut;
                log.AppendLine($"  글자 크기 [{scene}] {texts.Count}개, {MinPx}px 미만 {low}개 (제외 묶음 {ex}개), 잘림 {cut}개");
                foreach (var t in texts)
                {
                    string tag = Px(t) < MinPx ? (Excl(t) is string e ? $"제외({e}) " : "미만 ") : "";
                    log.AppendLine($"    {tag}{(Cut(t) ? "잘림 " : "")}{t.transform.parent.name}/{t.name} {Px(t)}px \"{t.text.Replace("\n", " ")}\"");
                }
            }
            // C164: 규칙 및 매뉴얼 탭 (항목이 넘치면 맨 아래까지 내린 장면도) · 범죄 DB 탭 (9일차~). 끝나면 주민등록 DB 탭으로 돌림
            IEnumerator Terms(string tag)
            {
                _termTab = 1; RebuildTerminal();
                yield return ck.Shot($"{tag}_manual", 0.3f);
                TermBox(tag, "규칙 및 매뉴얼");
                Fonts($"{tag} 규칙 및 매뉴얼");
                var sr = _termContent.GetComponentInChildren<ScrollRect>();
                if (sr != null && sr.content.rect.height > sr.viewport.rect.height + 1f)
                {
                    log.AppendLine($"  매뉴얼 항목 칸 넘침 → 휠 스크롤 (보이는 높이 {sr.viewport.rect.height:0} / 전체 {sr.content.rect.height:0})");
                    sr.verticalNormalizedPosition = 0f;
                    yield return ck.Shot($"{tag}_manual_end", 0.3f);
                }
                if (Day.HasCrimeDb)
                {
                    _termTab = 2; RebuildTerminal();
                    yield return ck.Shot($"{tag}_crimedb", 0.3f);
                    TermBox(tag, "범죄 DB");
                    Fonts($"{tag} 범죄 DB");
                }
                // C167: 이 장면의 탭마다 박스 양끝이 같은지 (4px 이내)
                var mine = boxes.Where(b => b.tag == tag).ToList();
                if (mine.Count > 1)
                {
                    float dl = mine.Max(b => b.x0) - mine.Min(b => b.x0), dr = mine.Max(b => b.x1) - mine.Min(b => b.x1);
                    ck.Expect(dl <= 4f && dr <= 4f, $"{tag} 단말기 탭 박스 양끝 차이 왼쪽 {dl:0}px · 오른쪽 {dr:0}px ({string.Join(" / ", mine.Select(b => $"{b.tab} {b.x0:0}~{b.x1:0}"))})");
                }
                _termTab = 0; RebuildTerminal();
            }
            // C167: 단말기 칸 박스 양끝 (화면 px, 왼쪽 0) = 단말기 칸 안 보이는 그림·칸 전부의 가장 왼쪽·오른쪽
            void TermBox(string tag, string tab)
            {
                Canvas.ForceUpdateCanvases();
                float x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue;
                var c = new Vector3[4];
                foreach (var g in _termContent.GetComponentsInChildren<Image>())
                {
                    if (g.color.a < 0.02f) continue;
                    g.rectTransform.GetWorldCorners(c);
                    x0 = Mathf.Min(x0, c[0].x); x1 = Mathf.Max(x1, c[2].x); y0 = Mathf.Min(y0, c[0].y); y1 = Mathf.Max(y1, c[2].y);
                }
                boxes.Add((tag, tab, x0, x1));
                log.AppendLine($"  단말기 박스 [{tag} {tab}] x {x0:0}~{x1:0}px (폭 {x1 - x0:0}) · 화면 위에서 y {Screen.height - y1:0}~{Screen.height - y0:0}px");
            }
            string Pic(Image i) => i == null || i.sprite == null ? "그림 없음" : string.IsNullOrEmpty(i.sprite.name) ? i.sprite.texture.name : i.sprite.name;
            string DbArt() => string.Join(", ", _termContent.GetComponentsInChildren<Image>().Where(i => i.name == "Art").Select(Pic));
            IEnumerator Db(string tag)
            {
                _termTab = 0; RebuildTerminal();
                yield return ck.Shot($"{tag}_db", settle); // C164: 작은 서류가 다 내려온 뒤 (내려오는 중엔 글자가 안 그려져 0px로 적힘)
                var r = Record;
                string state = r != null ? "정상" : NoSearch ? "잠금(검색 중)" : "결과 없음";
                log.AppendLine($"  DB 칸 {Day.DayLabel} {Who(V)} 상태 {state} / 그림 {DbArt()} / 글자 [{string.Join(" / ", _termContent.GetComponentsInChildren<Text>().Select(x => x.text.Replace("\n", " ")).Where(x => x != ""))}]");
                TermBox(tag, "주민등록 DB " + state);
                Fonts($"{tag} DB {state}");
            }
            // C165: 서류 탭 줄 없음 확인 (DocTabs 줄 · DocTab 버튼 · 받침 그림이 서류 검토 칸에 0개)
            int TabBarCount() => _desk.GetComponentsInChildren<Transform>(true).Count(x => x.name == "DocTabs" || x.name.StartsWith("DocTab") || x.name == "Shelf");
            Button SmallBtn(int i) => _smallDocs[i].GetComponentInChildren<Button>(true);
            Rect InDesk(RectTransform r)
            {
                var c = new Vector3[4]; r.GetWorldCorners(c);
                Vector2 a = _desk.InverseTransformPoint(c[0]), b = _desk.InverseTransformPoint(c[2]);
                return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
            }
            static bool Under(Transform t, Transform p) { for (; t != null; t = t.parent) if (t == p) return true; return false; }
            // 떨어지는 서류를 가리는 것: 서류 검토 칸 안에서 그 서류보다 나중에 그려지는(위에 보이는) 보이는 그림·글자 중 서류 자리(칸 안에 보이는 부분)와 겹치는 것
            List<string> Covers()
            {
                Canvas.ForceUpdateCanvases();
                var all = _desk.GetComponentsInChildren<Graphic>().ToList(); // 그리는 순서 (같은 캔버스)
                var deskR = _desk.rect;
                var res = new List<string>();
                // 글자는 칸 전체가 아니라 실제 글자가 차지하는 자리 (정렬대로 칸 안에 놓인 글자 폭·높이)
                Rect Drawn(Graphic g)
                {
                    var r = InDesk(g.rectTransform);
                    if (g is not Text tx) return r;
                    float sx = r.width / Mathf.Max(1f, tx.rectTransform.rect.width), sy = r.height / Mathf.Max(1f, tx.rectTransform.rect.height);
                    float w = Mathf.Min(r.width, tx.preferredWidth * sx), hh = Mathf.Min(r.height, tx.preferredHeight * sy);
                    int ax = (int)tx.alignment % 3, ay = (int)tx.alignment / 3; // 0 왼·위 · 1 가운데 · 2 오른·아래
                    float x = ax == 0 ? r.xMin : ax == 1 ? r.center.x - w / 2 : r.xMax - w;
                    float y = ay == 0 ? r.yMax - hh : ay == 1 ? r.center.y - hh / 2 : r.yMin;
                    return new Rect(x, y, w, hh);
                }
                foreach (var doc in _smallDocs)
                {
                    var face = doc.GetComponentInChildren<Button>(); // 보이는 서류 = 버튼 그림 (자리 칸은 서류보다 넓음)
                    var dr = InDesk(face != null ? face.image.rectTransform : doc);
                    var vis = Rect.MinMaxRect(Mathf.Max(dr.xMin, deskR.xMin), Mathf.Max(dr.yMin, deskR.yMin), Mathf.Min(dr.xMax, deskR.xMax), Mathf.Min(dr.yMax, deskR.yMax));
                    if (vis.width <= 1f || vis.height <= 1f) continue; // 아직 칸 위 (안 보임)
                    int last = all.FindLastIndex(g => Under(g.transform, doc));
                    for (int gi = last + 1; gi < all.Count; gi++)
                    {
                        var g = all[gi];
                        if (Under(g.transform, doc) || g.color.a < 0.02f || (g is Text tx && string.IsNullOrEmpty(tx.text))) continue;
                        var gr = Drawn(g);
                        if (gr.Overlaps(vis) && Mathf.Min(gr.xMax, vis.xMax) - Mathf.Max(gr.xMin, vis.xMin) > 1f && Mathf.Min(gr.yMax, vis.yMax) - Mathf.Max(gr.yMin, vis.yMin) > 1f)
                            res.Add($"{doc.name} ← {g.transform.parent?.name}/{g.name}");
                    }
                }
                return res;
            }
            int coverTotal = 0;
            // 떨어지는 0~0.7초를 0.1초마다: 가리는 것 수 (shoot이면 프레임마다 캡처). Show 바로 뒤에 부름
            // C167: 프레임 시간을 1/60초로 고정 (Time.captureDeltaTime)하고 떨어짐을 처음부터 다시 시작 → 6프레임마다 0.0·0.1·…·0.7초 정확히. 캡처는 그 프레임 그대로 (CaptureScreenshotAsTexture)
            IEnumerator Drop(string tag, bool shoot)
            {
                const int Fps = 60;
                Time.captureDeltaTime = 1f / Fps;
                if (_dropCo != null) StopCoroutine(_dropCo);
                _dropCo = StartCoroutine(DropDocs(new List<RectTransform>(_smallDocs)));
                int frame = 0;
                for (int f = 0; f <= 7; f++)
                {
                    while (frame < f * Fps / 10) { yield return null; frame++; }
                    yield return new WaitForEndOfFrame();
                    var cv = Covers();
                    coverTotal += cv.Count;
                    if (shoot)
                    {
                        var tex = ScreenCapture.CaptureScreenshotAsTexture();
                        File.WriteAllBytes(Path.Combine(dir, $"{++ck.N:00}_{tag}_drop_{f / 10f:0.0}s.png"), tex.EncodeToPNG());
                        Destroy(tex);
                    }
                    log.AppendLine($"  떨어짐 {tag} {f / 10f:0.0}초 (떨어짐 시각 {_dropT:0.00}초, {frame}프레임) 가림 {cv.Count}개{(cv.Count > 0 ? " [" + string.Join(", ", cv.Distinct()) + "]" : "")}{(shoot ? $" shot {ck.N:00}" : "")}");
                    ck.Expect(Mathf.Abs(_dropT - f / 10f) < 0.02f, $"{tag} 떨어짐 시각 {f / 10f:0.0}초 = {_dropT:0.00}초");
                }
                Time.captureDeltaTime = 0f;
                ck.Expect(TabBarCount() == 0, $"{tag} 서류 탭 줄 0 (탭·받침 {TabBarCount()}개)");
            }
            // C165: 서류를 플레이어처럼 펼침 — 작은 서류 클릭 → 펼침, 펼친 서류 다시 클릭 → 작은 서류 자리로 접힘 (서류 종류마다 캡처)
            IEnumerator Docs(string tag)
            {
                CloseDoc();
                yield return ck.Shot($"{tag}_docs_closed", settle);
                log.AppendLine($"  {Day.DayLabel} {Who(V)} 서류 [{string.Join(", ", _docKinds.Select(DocName))}] 닫힘, 서류 탭 줄 {TabBarCount()}개");
                ck.Expect(TabBarCount() == 0, $"{tag} 서류 탭 줄 0");
                Fonts($"{tag} 서류 닫힘");
                yield return Terms(tag);
                for (int i = 0; i < _docKinds.Count; i++)
                {
                    var sb = SmallBtn(i);
                    if (sb == null) { ck.Expect(false, $"{tag} {DocName(_docKinds[i])} 작은 서류 버튼 없음"); continue; }
                    sb.onClick.Invoke(); // 작은 서류 클릭
                    yield return ck.Shot($"{tag}_open{i + 1}_{GrabKey(_docKinds[i])}", ZoomTime + 0.3f);
                    ck.Expect(DocOpen && _tab == i, $"{tag} {DocName(_docKinds[i])} 작은 서류 클릭 → 펼침");
                    Fonts($"{tag} {DocName(_docKinds[i])} 열림");
                    _docView.GetComponent<Button>().onClick.Invoke(); // 펼친 서류 다시 클릭 → 접힘
                    yield return new WaitForSeconds(ZoomTime + 0.2f);
                    ck.Expect(!DocOpen, $"{tag} {DocName(_docKinds[i])} 다시 클릭 → 접힘");
                    yield return ck.Shot($"{tag}_close{i + 1}_{GrabKey(_docKinds[i])}", 0.1f);
                }
            }

            yield return null;
            log.AppendLine($"[{DateTime.Now:HH:mm:ss}] seed {_seed} / 화면 {Screen.width}x{Screen.height} / 일차 {_days.Count}개 / 글자 기준 {MinPx}px");
            int argDay = ArgInt("-day", 0);
            bool stay = HasArg("-stay");
            if (argDay >= 1 && argDay <= _days.Count)
            {
                Enter(argDay);
                Visitor kv = null;
                string kindArg = ArgStr("-kind");
                if (kindArg != null && Enum.TryParse(kindArg, out ErrorKind kk)) kv = Make(kk, _seed + argDay);
                Show(ArgInt("-visitor", 1) - 1, kv);
                string tag = $"day{argDay}_v{_vi + 1}";
                yield return Drop(tag, true);
                if (DbDay) yield return Db(tag);
                yield return Docs(tag);
            }
            else if (HasArg("-alldays"))
            {
                // C164: 1~10일차 모두. 날마다 그날 서류를 다 낸 정상 방문자 → 떨어짐(가림) · DB 칸 · 서류 닫힘 · 매뉴얼(·범죄 DB) · 서류마다 펼침·접힘 글자 크기
                for (int d = 1; d <= _days.Count; d++)
                {
                    log.AppendLine($"── {d}일차");
                    Enter(d);
                    var v = Make(ErrorKind.None, _seed + d, x => !x.PassMissing && (!CertDay || x.Cert != null) && (!PermitDay || x.Permit != null) && (!Day.HasDetail || x.Detail != null));
                    Show(0, v);
                    yield return Drop($"day{d}", false);
                    if (DbDay) yield return Db($"day{d}");
                    yield return Docs($"day{d}");
                }
            }
            else
            {
                log.AppendLine("── ① DB 칸 정상 (2일차)");
                Enter(2);
                int at = _visitors.FindIndex(v => !v.PassMissing && _db.FindByName(v.Pass.Name) != null && v.Story == null);
                Show(at);
                yield return Db("day2_normal");
                ck.Expect(Record != null, "2일차 DB 칸 정상 장면");
                log.AppendLine("── ② DB 칸 결과 없음 (2일차, DB에 없는 사람)");
                Show(at, Make(ErrorKind.NotInDatabase, _seed + 2));
                yield return Db("day2_noresult");
                ck.Expect(Record == null && !NoSearch, "2일차 DB 칸 결과 없음 장면");
                log.AppendLine("── ③ DB 칸 잠금·검색 중 (6일차 한00, 검색할 이름 없음)");
                Enter(6);
                int h = _visitors.FindIndex(v => v.Story == Week2Story.Han6);
                Show(h);
                yield return Db("day6_han6_search");
                ck.Expect(NoSearch, "6일차 한00 검색할 이름 없음 장면");
                log.AppendLine("── ④ 서류 직접 펼침 (탭 줄 없음, C165): 떨어짐 0~0.7초 · 서류마다 클릭 펼침·접힘");
                Enter(1); Show(_visitors.FindIndex(v => !v.PassMissing));
                yield return Drop("day1", true);
                yield return Docs("day1");
                Enter(6); Show(0, Make(ErrorKind.None, _seed + 3, v => !v.PassMissing && v.Cert != null && v.Permit != null)); // C207: 소견서 · 사유서 둘 다 = 6일차~ (전에는 3일차)
                yield return Drop("day6", true);
                yield return Docs("day6");
                log.AppendLine("── ⑤ 범죄 DB (9일차, 범죄기록 있는 방문자)");
                Enter(9);
                int c9 = _visitors.FindIndex(v => v.Story == null && !v.PassMissing && !string.IsNullOrEmpty(v.Pass.CriminalRecord) && v.Pass.CriminalRecord != "없음");
                Show(Mathf.Max(0, c9));
                yield return Drop("day9", true);
                ck.Expect(Day.HasCrimeDb, "9일차 범죄 DB 탭 있음");
                if (DbDay) yield return Db("day9");
                yield return Docs("day9"); // Terms 안에서 범죄 DB 탭 캡처 (day9_crimedb)
                // C188: 10일차 정밀 검역 소견서 없음 (3주차 이후) → 서울 외 사람도 서류 3장
                Enter(10); Show(0, Make(ErrorKind.None, _seed + 10, v => !v.PassMissing && v.Cert != null && v.Permit != null && !ResidentDatabase.IsSeoul(v.Pass.Address)));
                yield return Drop("day10", true);
                if (DbDay) yield return Db("day10");
                yield return Docs("day10"); // 범죄 DB 탭 캡처 (day10_crimedb)
                ck.Expect(_docKinds.Count == 3 && !_docKinds.Contains(Doc.Detail), $"10일차 서울 외 사람 서류 3장 · 정밀 없음 [{string.Join(", ", _docKinds.Select(DocName))}]");
            }
            log.AppendLine($"떨어지는 서류 가림 합계 {coverTotal}개 (0~0.7초, 0.1초마다)");
            if (coverTotal > 0) ck.Fails++;
            log.AppendLine($"글자 {MinPx}px 미만 합계 {ck.Below}개 (제외 묶음 {exclTotal}개 따로)");
            log.AppendLine($"잘린 글자 합계 {cutTotal}개");
            log.AppendLine($"실패 {ck.Fails}건");
            log.AppendLine(OverflowLog());
            yield return EndCheck(dir, "dbtabcheck_log.txt", log, stay);
        }

        // ───────────── C175 검사 모드 날짜 칸 대조 확인 (-datecheck <폴더>) ─────────────
        // 플레이어처럼: 검사 모드 켬 → 서류 펼침 → 칸 클릭 (그 자리 맨 위 UI를 누름) → 서류 다시 클릭으로 접음 → 다른 서류 펼침 → 칸 클릭 → 안내 줄 캡처
        // 기본: ① 2일차 4번째 방문자 — 발급일 ↔ 검사일 (양쪽 순서) · 생년월일 ↔ DB · 이름 · 주민번호 ↔ DB · 통행증 이름 ↔ 소견서 이름
        //        + 같은 방문자 검사일을 오늘(같은 날) · 2일 전(다른 날)으로 바꾼 장면 ② 1~4일차 첫 방문자(서류 다 낸 사람)
        // 한 장면만 (E9): -day N -visitor K [-stay]
        IEnumerator DateCheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var ck = new CheckLog(dir);
            var log = ck.Log;
            int pairs = 0;
            float settle = DropTime + DropStagger * 3 + 0.3f;
            ck.ShotStyle(indent: "  ");
            void Show(int idx) { StopTalk(); _vi = Mathf.Clamp(idx, 0, _visitors.Count - 1); ShowVisitor(); StopTalk(); }
            static Doc? DocOf(Source s) => s switch { Source.TravelPass => Doc.Pass, Source.Quarantine => Doc.Cert, Source.QuarantineDetail => Doc.Detail, Source.EntryPermit => Doc.Permit, _ => null };
            static string SrcName(Source s) => s switch { Source.TravelPass => "통행증", Source.Quarantine => "검역 소견서", Source.QuarantineDetail => "정밀 소견서", Source.EntryPermit => "입성 사유서", Source.Database => "DB", _ => s.ToString() };
            // 그 서류가 펼쳐져 있게: 다른 서류가 펼쳐져 있으면 펼친 서류를 다시 클릭해 접고, 작은 서류를 클릭해 펼침
            IEnumerator Ensure(Source s)
            {
                var d = DocOf(s);
                if (d == null) yield break;
                if (DocOpen && _tab >= 0 && _docKinds[_tab] == d) yield break;
                if (DocOpen)
                {
                    _docView.GetComponent<Button>().onClick.Invoke(); // 펼친 서류 빈 곳 클릭 → 접힘
                    yield return new WaitForSeconds(ZoomTime + 0.15f);
                }
                int i = _docKinds.IndexOf(d.Value);
                if (i < 0) yield break;
                _smallDocs[i].GetComponentInChildren<Button>(true).onClick.Invoke(); // 작은 서류 클릭 → 펼침
                yield return new WaitForSeconds(ZoomTime + 0.15f);
            }
            // 칸 가운데를 실제로 누름 (그 자리 맨 위 UI). 그 UI가 칸 안인지 돌려줌
            bool Click(Source s, Field f, out string hitName)
            {
                hitName = "칸 없음";
                var cell = _cells.FirstOrDefault(c => c.Src == s && c.Field == f);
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
            IEnumerator Pair(string tag, Source sa, Field fa, Source sb, Field fb)
            {
                pairs++;
                string va = Inspector.Value(V, Record, sa, fa), vb = Inspector.Value(V, Record, sb, fb);
                string name = $"{SrcName(sa)} {Fmt.FieldName(fa)} \"{va}\" ↔ {SrcName(sb)} {Fmt.FieldName(fb)} \"{vb}\"";
                if (va == null || vb == null || (!DbDay && (sa == Source.Database || sb == Source.Database))) { log.AppendLine($"  [{tag}] 건너뜀 — 그날 화면에 없는 칸: {name}"); yield break; }
                if (!_inspect) SetInspect(true);
                _pickA = null;
                yield return Ensure(sa);
                bool okA = Click(sa, fa, out string ha);
                string first = _inspectLine.text;
                yield return Ensure(sb);
                string keep = _pickA == null ? "선택 없음" : $"{SrcName(_pickA.Src)} {Fmt.FieldName(_pickA.Field)}";
                bool okB = Click(sb, fb, out string hb);
                string line = _inspectLine.text;
                bool same = va == vb;
                string got = line.Contains("불일치") ? "불일치" : line.Contains("일치") ? "일치" : line.Contains("관련 없음") ? "관련 없음" : "표시 없음";
                yield return ck.Shot(tag);
                log.AppendLine($"  [{tag}] {name}");
                log.AppendLine($"    첫 클릭 맞은 UI {ha} (칸 안 {okA}) → \"{first}\" / 서류 바꾼 뒤 고른 칸 {keep} / 둘째 클릭 맞은 UI {hb} (칸 안 {okB}) → 안내 줄 \"{line}\" ({Px(_inspectLine)}px)");
                ck.Expect(okA && okB, $"{tag} 두 칸 모두 다른 UI에 안 덮이고 눌림");
                ck.Expect(got == (same ? "일치" : "불일치"), $"{tag} 값이 {(same ? "같음" : "다름")} → 기대 {(same ? "일치" : "불일치")} / 표시 {got}");
                _pickA = null;
            }
            // 이 방문자의 대조 묶음: 날짜 칸 (발급일 ↔ 검사일 양쪽 순서 · 정밀 소견서 검사일 · 생년월일 ↔ DB) + 기존 이름 · 번호 칸
            IEnumerator Set(string tag)
            {
                _termTab = 0; RebuildTerminal();
                yield return new WaitForSeconds(settle);
                log.AppendLine($"── {tag}: {Day.DayLabel} {_vi + 1}번째 {Who(V)} 서류 [{string.Join(", ", _docKinds.Select(DocName))}] DB {(Record != null ? "있음" : "없음")} 정답 {V.Correct} ({V.Reason})");
                yield return Pair($"{tag}_issue_test", Source.TravelPass, Field.IssueDate, Source.Quarantine, Field.TestDate);
                yield return Pair($"{tag}_test_issue", Source.Quarantine, Field.TestDate, Source.TravelPass, Field.IssueDate);
                yield return Pair($"{tag}_issue_detail", Source.TravelPass, Field.IssueDate, Source.QuarantineDetail, Field.TestDate);
                yield return Pair($"{tag}_birth_db", Source.TravelPass, Field.BirthDate, Source.Database, Field.BirthDate);
                yield return Pair($"{tag}_name_db", Source.TravelPass, Field.Name, Source.Database, Field.Name);
                yield return Pair($"{tag}_id_db", Source.TravelPass, Field.ResidentId, Source.Database, Field.ResidentId);
                yield return Pair($"{tag}_name_cert", Source.TravelPass, Field.Name, Source.Quarantine, Field.Name);
                // 날짜 칸이 아닌 서로 다른 칸은 그대로 관련 없음
                var u = Inspector.Compare(V, Record, Source.TravelPass, Field.BirthDate, Source.TravelPass, Field.IssueDate);
                var u2 = Inspector.Compare(V, Record, Source.TravelPass, Field.Name, Source.Quarantine, Field.TestDate);
                ck.Expect(u == CompareResult.Unrelated && u2 == CompareResult.Unrelated, $"{tag} 생년월일 ↔ 발급일 {u} · 이름 ↔ 검사일 {u2} (관련 없음 그대로)");
                SetInspect(false);
                CloseDoc();
            }

            yield return null;
            log.AppendLine($"[{DateTime.Now:HH:mm:ss}] seed {_seed} / 화면 {Screen.width}x{Screen.height} / 안내 줄 그림 {(_lineArt != null ? "있음" : "없음")}");
            int argDay = ArgInt("-day", 0);
            bool stay = HasArg("-stay");
            if (argDay >= 1 && argDay <= _days.Count)
            {
                Enter(argDay);
                Show(ArgInt("-visitor", 1) - 1);
                yield return Set($"day{argDay}_v{_vi + 1}");
            }
            else
            {
                Enter(6); // C207: 검역 소견서 6일차~ (전에는 2일차 4번째 방문자)
                Show(Mathf.Max(0, _visitors.FindIndex(v => v.Story == null && !v.PassMissing && v.Cert != null)));
                yield return Set($"day6_v{_vi + 1}");
                if (V.Cert != null && !V.PassMissing)
                {
                    var keep = V.Cert.TestDate;
                    foreach (var (days, t) in new[] { (0, $"day6_v{_vi + 1}_test_today"), (-2, $"day6_v{_vi + 1}_test_2days_ago") })
                    {
                        V.Cert.TestDate = Day.Today.AddDays(days);
                        log.AppendLine($"── {t}: (확인용으로 검사일을 {Fmt.Date(V.Cert.TestDate)}로 바꿈)");
                        _termTab = 0; RebuildTerminal();
                        yield return Pair(t, Source.TravelPass, Field.IssueDate, Source.Quarantine, Field.TestDate);
                        SetInspect(false); CloseDoc();
                    }
                    V.Cert.TestDate = keep;
                }
                foreach (int d in new[] { 1, 2, 3, 4, 6 }) // C207: 6일차 = 소견서 · 사유서 함께 나오는 첫날
                {
                    Enter(d);
                    int at = _visitors.FindIndex(v => v.Story == null && !v.PassMissing && (!CertDay || v.Cert != null) && (!PermitDay || v.Permit != null));
                    Show(Mathf.Max(0, at));
                    yield return Set($"day{d}_v{_vi + 1}");
                }
            }
            log.AppendLine($"대조 쌍 {pairs}개 / 실패 {ck.Fails}건");
            yield return EndCheck(dir, "datecheck_log.txt", log, stay);
        }

        // ───────────── C177 방문자 출생년 1950~2046 · 아이·노인 초상 · 사살 글자 확인 (-birthcheck <폴더>) ─────────────
        // 전체: ① 주민 DB 출생년 최소·최대 · 나이대별 수 · 초상별 주민 수
        //       ② 1~10일차 × seed 20개 방문자 생성 (1000명 이상) → 일반 방문자 출생년 최소·최대 · 아이(12세 이하) 0 · 아이 초상 4장 0 · 노인(70세 이상) 수 (C207 건의: 13~100세)
        //       ③ 1일차 안내(사살 버튼 활성화) · 아이 방문자 · 노인 방문자 · 사살 판정 띠 · 매뉴얼(→ 사살) · 9일차 범죄 DB · 매뉴얼 캡처 + 글자 크기 목록 (X23, 기준 20px)
        // 한 장면만 (E9): -day N -visitor K [-age kid|old] [-portrait P] [-stay] → N일차 K번째 방문자 (age를 주면 그 나이대, portrait를 주면 그 초상 방문자로 바꿈. C181)
        IEnumerator BirthCheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var ck = new CheckLog(dir);
            var log = ck.Log;
            float settle = DropTime + DropStagger * 3 + 0.3f;
            ck.ShotStyle(indent: "  ");
            static int AgeOf(Visitor v) => Portraits.Age(v.Pass.BirthDate);
            static bool Normal(Visitor v) => v.Story == null && !v.PassMissing;
            static bool Kid(Visitor v) => Normal(v) && AgeOf(v) <= 12;
            static bool Young(Visitor v) => Normal(v) && AgeOf(v) <= 15; // C207: 가장 어린 일반 방문자 13~15세 (김00 15세와 같은 나이대)
            static bool Old(Visitor v) => Normal(v) && AgeOf(v) >= 70;
            Visitor Find(Func<Visitor, bool> want, int seed0)
            {
                for (int s = 0; s < 200; s++)
                {
                    var gen = new VisitorGenerator(_db, seed0 + s);
                    for (int i = 0; i < 20; i++) { var v = gen.Generate(Day, ErrorKind.None); if (want(v)) return v; }
                }
                return null;
            }
            string Info(Visitor v) => $"{Who(v)} 출생 {Fmt.Date(v.Pass.BirthDate)} 나이 {AgeOf(v)} {(Portraits.IsMale(v.Pass.ResidentId) ? "남" : "여")} → p{v.Face.Portrait:00} \"{Portraits.Get(v.Face.Portrait).Caption}\" / 말 \"{v.Line}\" / 정답 {Name(v.Correct)}";
            // 글자 크기 목록 (X23): 고친 화면의 보이는 글자 전부
            IEnumerator ShowAs(Visitor v, string tag)
            {
                StopTalk();
                if (v != null) _visitors[_vi] = v;
                ShowVisitor();
                yield return SkipTalk();
                log.AppendLine($"── {tag}: {Day.DayLabel} {_vi + 1}번째 {Info(V)}");
                yield return ck.Shot(tag, settle);
            }

            yield return null;
            log.AppendLine($"[{DateTime.Now:HH:mm:ss}] seed {_seed} / 화면 {Screen.width}x{Screen.height} / 출생 범위 상수 {ResidentDatabase.BirthMinYear}~{ResidentDatabase.BirthMaxYear} (Records.cs)");
            bool stay = HasArg("-stay");
            int argDay = ArgInt("-day", 0);
            if (argDay >= 1 && argDay <= _days.Count)
            {
                Enter(argDay);
                _vi = Mathf.Clamp(ArgInt("-visitor", 1) - 1, 0, _visitors.Count - 1);
                string age = ArgStr("-age");
                Visitor v = age == "kid" ? Find(Young, _seed) : age == "old" ? Find(Old, _seed) : null;
                if (age != null) ck.Expect(v != null, $"{age} 방문자 찾음");
                // C181: -portrait P → 그 초상(pP)의 일반 방문자로 바꿈
                int argPortrait = ArgInt("-portrait", 0);
                if (argPortrait > 0) { v = Find(x => Normal(x) && x.Face.Portrait == argPortrait, _seed); ck.Expect(v != null, $"p{argPortrait:00} 방문자 찾음"); }
                yield return ShowAs(v, $"day{argDay}_v{_vi + 1}{(age != null ? "_" + age : "")}{(argPortrait > 0 ? $"_p{argPortrait:00}" : "")}");
                if (argPortrait > 0) ck.Expect(V.Face.Portrait == argPortrait, $"화면 방문자 초상 p{V.Face.Portrait:00} = p{argPortrait:00}");
                ck.Fonts("방문자 화면 판정 버튼 (통과 · 거부 · 사살 · 신고)", VerdictRoot());
            }
            else
            {
                // ① 주민 DB
                var all = _db.All.Where(r => r.Name != ResidentDatabase.JinName && r.Name != ResidentDatabase.KangName).ToList();
                log.AppendLine($"① 주민 DB (일반 주민 {all.Count}명): 출생 최소 {all.Min(r => r.BirthDate.Year)} · 최대 {all.Max(r => r.BirthDate.Year)} / 나이 최소 {all.Min(r => Portraits.Age(r.BirthDate))} · 최대 {all.Max(r => Portraits.Age(r.BirthDate))}");
                log.AppendLine($"  나이대: {string.Join(" · ", all.GroupBy(r => Portraits.Age(r.BirthDate) / 10 * 10).OrderBy(g => g.Key).Select(g => $"{g.Key}대 {g.Count()}"))}");
                ck.Expect(all.All(r => r.BirthDate.Year >= ResidentDatabase.BirthMinYear && r.BirthDate.Year <= ResidentDatabase.BirthMaxYear), $"주민 DB 출생 모두 {ResidentDatabase.BirthMinYear}~{ResidentDatabase.BirthMaxYear} (나이 13~100, C207)");
                ck.Expect(all.All(r => !Portraits.IsKid(r.Face.Portrait)), "주민 DB에 아이 초상(p20 · p22 · p23 · p29) 0명 (C207)");
                var use = all.GroupBy(r => r.Face.Portrait).ToDictionary(g => g.Key, g => g.Count());
                log.AppendLine($"  초상별 주민 수: {string.Join(" ", Enumerable.Range(1, 30).Select(i => $"p{i:00}={(use.TryGetValue(i, out int c) ? c : 0)}{(Portraits.IsReserved(i) ? "(예약)" : "")}"))}");
                log.AppendLine($"  주민 DB에 안 나온 일반 초상: {string.Join(" ", Enumerable.Range(1, 30).Where(i => !Portraits.IsReserved(i) && !use.ContainsKey(i)).Select(i => $"p{i:00}"))}");
                log.AppendLine($"  주민 목록: {string.Join(" | ", all.OrderBy(r => r.BirthDate).Select(PortraitLog))}");

                // ② 방문자 생성 (1~10일차 × seed 20개, C207: 1000명 이상)
                var made = new List<Visitor>();
                for (int s = 0; s < 20; s++)
                    foreach (var d in _days)
                    {
                        var gen = new VisitorGenerator(_db, 1000 + s * 31 + d.Day) { Story = new Week2State() };
                        made.AddRange(gen.GenerateDay(d));
                    }
                var normal = made.Where(Normal).ToList();
                var years = normal.Select(v => v.Pass.BirthDate.Year).ToList();
                log.AppendLine($"② 방문자 생성 {made.Count}명 (1~{_days.Count}일차 × seed 20개) · 일반 방문자 {normal.Count}명 (스토리 인물 · 통행증 없음 {made.Count - normal.Count}명 뺌)");
                log.AppendLine($"  일반 방문자 출생 최소 {years.Min()} · 최대 {years.Max()} / 나이 최소 {normal.Min(AgeOf)} · 최대 {normal.Max(AgeOf)}");
                log.AppendLine($"  아이(12세 이하) {normal.Count(Kid)}명 · 노인(70세 이상) {normal.Count(Old)}명 · 19세 미만 {normal.Count(v => AgeOf(v) < 19)}명 · 60세 초과 {normal.Count(v => AgeOf(v) > 60)}명");
                log.AppendLine($"  방문자에 나온 초상: {string.Join(" ", normal.GroupBy(v => v.Face.Portrait).OrderBy(g => g.Key).Select(g => $"p{g.Key:00}={g.Count()}"))}");
                var story = made.Where(v => v.Story != null).Select(v => v.Face.Portrait).Distinct().OrderBy(x => x);
                log.AppendLine($"  스토리 인물 초상: {string.Join(" ", story.Select(x => $"p{x:00}"))}");
                ck.Expect(made.Count >= 1000 && normal.Count >= 50, $"방문자 생성 {made.Count}명 ≥ 1000 (일반 {normal.Count}명)");
                ck.Expect(years.Min() >= ResidentDatabase.BirthMinYear && years.Max() <= ResidentDatabase.BirthMaxYear && normal.Min(AgeOf) >= 13, $"방문자 출생 {years.Min()}~{years.Max()} 가 {ResidentDatabase.BirthMinYear}~{ResidentDatabase.BirthMaxYear} 안 · 최소 나이 {normal.Min(AgeOf)} ≥ 13");
                var shownIds = new HashSet<int>(normal.Select(v => v.Face.Portrait).Concat(made.Where(v => v.Story != null).Select(v => v.Face.Portrait)));
                log.AppendLine($"  일반 · 스토리 방문자 모두 합쳐 안 나온 초상: {string.Join(" ", Enumerable.Range(1, 30).Where(i => !shownIds.Contains(i)).Select(i => $"p{i:00}"))}");
                // C181: 초상별 방문자 등장 수 표 (일반 + 스토리 인물, 0인 초상 없어야 함)
                var shownCount = made.Where(v => Normal(v) || v.Story != null).GroupBy(v => v.Face.Portrait).ToDictionary(g => g.Key, g => g.Count());
                log.AppendLine("  초상별 방문자 등장 수 (일반 + 스토리):");
                foreach (var e in Portraits.All)
                    log.AppendLine($"    p{e.Id:00} {(shownCount.TryGetValue(e.Id, out int sc) ? sc : 0),4}명 {(Portraits.IsReserved(e.Id) ? "(예약) " : "")}{e.Caption}");
                // C284: p24는 쓰던 주민 2명(한수아 · 정가은)이 p03으로 바뀌어 아무도 안 씀
                ck.Expect(Portraits.All.Where(e => !Portraits.IsKid(e.Id) && e.Id != 24).All(e => shownCount.ContainsKey(e.Id)), "아이 초상 4장 · p24(C284)를 뺀 초상 25장 모두 방문자로 등장 (0인 초상 없음)");
                int kidPics = made.Count(v => Portraits.IsKid(v.Face.Portrait) || (!v.PassMissing && Portraits.IsKid(v.Pass.Photo.Portrait)));
                log.AppendLine($"  아이 초상(p20 · p22 · p23 · p29) 사용: 얼굴 · 통행증 사진 합계 {kidPics}회 (스토리 인물 포함, 김00은 p{Week2Temp.KimPortrait:00} {Portraits.Get(Week2Temp.KimPortrait).Caption})");
                ck.Expect(kidPics == 0, "아이 초상 4장 사용 0 (C207 건의)");
                ck.Expect(!normal.Any(Kid) && normal.Any(Old), $"아이(12세 이하) 방문자 0명 · 노인 방문자 생성됨 (C207)");
                var ageLie = made.Where(v => v.Story == null && v.Planted == ErrorKind.AgeMismatch).ToList();
                log.AppendLine($"  나이 다르게 말함 {ageLie.Count}명: {string.Join(" ", ageLie.Take(20).Select(v => $"{AgeOf(v)}→{v.SaidAge}"))}");
                ck.Expect(ageLie.All(v => v.SaidAge >= 1 && v.SaidAge != AgeOf(v)), "나이 다르게 말함: 말한 나이 1 이상 · 실제와 다름");

                // ③ 화면
                log.AppendLine("③ 화면");
                ChooseDay(0);
                yield return ck.Shot("day1_intro", 0.5f);
                log.AppendLine($"  1일차 안내 글: \"{Day.Briefing.Replace("\n", " / ")}\"");
                ck.Expect(Day.Briefing.Contains("통과, 거부, 사살 버튼 활성화"), "1일차 안내 \"통과, 거부, 사살 버튼 활성화\"");
                ck.Fonts("1일차 안내", _overlay);
                StartDay();
                _vi = 0;
                yield return ShowAs(Find(Young, 7), "day1_young");
                ck.Expect(Young(V) && AgeOf(V) >= 13, $"가장 어린 나이대(13~15세) 방문자 화면 (나이 {AgeOf(V)})");
                var kill = _killBtn.GetComponentInChildren<Text>(true);
                log.AppendLine($"  사살 버튼 글자 \"{kill?.text}\" 누를 수 있음 {_killBtn.interactable}");
                ck.Expect(kill != null && kill.text == "사살", "판정 버튼 글자 사살");
                ck.Fonts("방문자 화면 판정 버튼 (통과 · 거부 · 사살)", VerdictRoot());
                ck.Expect(kill != null && Px(kill) >= MinPx, $"사살 버튼 글자 {(kill != null ? Px(kill) : 0)}px ≥ {MinPx}px");
                yield return ShowAs(Find(x => Normal(x) && x.Face.Portrait == 3, 24), "day1_p03"); // C181: p24 "20대 초반 여성" 방문자 → C284: p24 주민이 p03으로 바뀜
                ck.Expect(V.Face.Portrait == 3, $"p03 방문자 화면 (지금 p{V.Face.Portrait:00})");
                ck.Fonts("p03 방문자 화면 판정 버튼", VerdictRoot());
                yield return ShowAs(Find(Old, 11), "day1_old");
                ck.Expect(Old(V), $"노인 방문자 화면 (나이 {AgeOf(V)})");
                Decide(Verdict.Kill);
                yield return ck.Shot("day1_old_kill_band", 0.2f);
                log.AppendLine($"  사살 누른 뒤 판정 띠 글자: {string.Join(" / ", _verdictBand.GetComponentsInChildren<Text>().Select(t => t.text.Replace("\n", " ")))}");
                ck.Expect(_verdictBand.GetComponentsInChildren<Text>().Any(t => t.text.Contains("사살")), "판정 띠에 \"사살\"");
                ck.Fonts("사살 판정 띠", _verdictBand.transform);
                Enter(1);
                _termTab = 1; RebuildTerminal();
                yield return ck.Shot("day1_manual", 0.4f);
                ck.Expect(ManualChecks().Any(x => x == MRow("임시통행증", "얼굴에 이상한 부분이 있나?", "사살")), "1일차 매뉴얼 \"임시통행증 | 얼굴에 이상한 부분이 있나? | 사살\"");
                ck.Fonts("1일차 매뉴얼", _termContent.parent);
                Enter(9);
                _termTab = 1; RebuildTerminal();
                yield return ck.Shot("day9_manual", 0.4f);
                ck.Fonts("9일차 매뉴얼", _termContent.parent);
                _termTab = 2; RebuildTerminal();
                yield return ck.Shot("day9_crimedb", 0.4f);
                ck.Fonts("9일차 범죄 DB", _termContent.parent);
                var allText = string.Join(" ", _canvas.GetComponentsInChildren<Text>(true).Select(t => t.text)) + string.Join(" ", ManualChecks());
                ck.Expect(!allText.Contains("제거"), "9일차 화면 · 매뉴얼에 \"제거\" 글자 없음");
                _termTab = 0; RebuildTerminal();
            }
            log.AppendLine($"글자 {MinPx}px 미만 합계 {ck.Below}개 / 실패 {ck.Fails}건");
            yield return EndCheck(dir, "birthcheck_log.txt", log, stay);
        }

        // ───────────── C178 검역 소견서 판정 기준 확인 (-certcheck <폴더>) ─────────────
        // 윤신재 회신 261202 "검역 소견서 판정 기준". 전체:
        //   ① 경계값 표: 체온 · 맥박 · 혈압(수축기)마다 경계값을 넣은 10일차 방문자 (C207: 셋 다 켜진 날) → 게임 정답 · 이유 · 그 판정으로 누르면 맞음 (certcheck_table.txt)
        //      + 판정 순서 (사살 > 거부 > 통과) · 8일차 온도계 다시 잰 값 3갈래
        //   ② C207: 1~5일차 소견서 없음, 6일차 소견서 없음 · 이름 다름 · 날짜 다름 → 거부 캡처, 극단 수치를 넣어도 판정 없음
        //   ③ C207: 7일차 체온 · 8 · 9일차 온도계 (1회 · 두 번째 불가 · 37.1 미만 못 씀 · 40.0 이상) · 9일차 맥박 · 10일차 혈압
        //   ④ 고친 화면 글자 크기 목록 (X23, 기준 20px): 6 · 7일차 안내, 소견서, 매뉴얼, 온도계 버튼 · 안내 줄
        // 한 장면만 (E9): -day N -visitor K [-kind 오류이름] [-temp 0.1도정수 -pulse 맥박 -sys 수축기 -body 다시잰체온] [-thermo 횟수] [-stay]
        //   N일차 K번째 방문자를 띄움. kind · 수치를 주면 그 방문자로 바꿈. 소견서를 펼쳐 캡처, -thermo 횟수만큼 온도계를 눌러 캡처
        IEnumerator CertCheckRun(string dir)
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
                // 잠긴 검사 칸 ("(준비 중)" 칸의 이름 · 글자)은 전 확인 실행(C164)처럼 제외
                bool Locked(Text t) => t.transform.parent.name.StartsWith("Level") && t.transform.parent.GetComponentsInChildren<Text>().Any(x => x.name == "Soon" && x.text == "(준비 중)");
                var texts = all.Where(t => !Locked(t)).ToList();
                int low = texts.Count(t => Px(t) < MinPx);
                ck.Below += low;
                // C212: 잘림 = 글자 줄 높이가 글자 칸보다 큼 (judgecheck와 같은 기준)
                static bool Cut(Text t)
                {
                    if (!t.resizeTextForBestFit) return false;
                    var r = t.rectTransform.rect;
                    var set = t.GetGenerationSettings(r.size);
                    set.resizeTextForBestFit = false;
                    float scale = t.pixelsPerUnit > 0 ? t.pixelsPerUnit : 1f;
                    set.fontSize = t.cachedTextGenerator.fontSizeUsedForBestFit > 0 ? Mathf.RoundToInt(t.cachedTextGenerator.fontSizeUsedForBestFit / scale) : t.fontSize;
                    return t.cachedTextGeneratorForLayout.GetPreferredHeight(t.text, set) / scale > r.height + 0.5f;
                }
                log.AppendLine($"  글자 크기 [{scene}] {texts.Count}개, {MinPx}px 미만 {low}개, 잘림 {texts.Count(Cut)}개 (잠긴 검사 칸 제외 {all.Count - texts.Count}개)");
                foreach (var t in texts) log.AppendLine($"    {(Px(t) < MinPx ? "미만 " : "")}{(Cut(t) ? "잘림 " : "")}{t.transform.parent.name}/{t.name} {Px(t)}px \"{t.text.Replace("\n", " / ")}\"");
                foreach (var t in all.Where(Locked)) log.AppendLine($"    제외(잠긴 검사 칸) {t.transform.parent.name}/{t.name} {Px(t)}px \"{t.text.Replace("\n", " / ")}\"");
            }
            // 오답 판정 띠의 이유 글자 크기 (새 이유 글자마다 한 번, X23)
            var bandSeen = new HashSet<ErrorKind>();
            var bandLog = new StringBuilder();
            void BandFont(Visitor v, Verdict right)
            {
                if (v.Reason == ErrorKind.None || !bandSeen.Add(v.Reason)) return;
                StopTalk(); _visitors[_vi] = v; ShowVisitor();
                Decide(right == Verdict.Pass ? Verdict.Deny : Verdict.Pass);
                Canvas.ForceUpdateCanvases();
                if (_verdictWhy == null) return;
                int px = Px(_verdictWhy);
                if (px < MinPx) ck.Below++;
                bandLog.AppendLine($"    {(px < MinPx ? "미만 " : "")}판정 띠 이유 {px}px \"{_verdictWhy.text}\"");
            }
            Visitor Make(ErrorKind kind, int seed, Func<Visitor, bool> want = null) => MakeVisitor(kind, seed, want);
            // 문제 없는 방문자에 소견서 수치만 바꿈 (-1 = 그대로). body = 온도계로 다시 잰 체온
            Visitor Custom(int seed, int t = -1, int p = -1, int sys = -1, int body = -1)
            {
                var v = Make(ErrorKind.None, seed, x => x.Cert != null);
                if (v == null) return null;
                if (t >= 0) { v.Cert.TempX10 = t; v.BodyTempX10 = t; }
                if (p >= 0) v.Cert.Pulse = p;
                if (sys >= 0) v.Cert.Systolic = sys;
                if (body >= 0) v.BodyTempX10 = body;
                (v.Correct, v.Reason) = Rules.Judge(v, Day, _db);
                return v;
            }
            string Vit(Visitor v) => v.Cert == null ? "소견서 없음"
                : $"소견서 이름 {v.Cert.Name} · 검사일 {Fmt.Date(v.Cert.TestDate)}" + (Day.HasVitals ? $" · 체온 {Fmt.Temp(v.Cert.TempX10)} · 맥박 {Fmt.Pulse(v.Cert.Pulse)} · 혈압 {v.Cert.BloodPressure} · 다시 잰 체온 {Fmt.Temp(v.BodyTempX10)}" : $" · 결과 {v.Cert.Result}");
            string Info(Visitor v) => $"{Who(v)} 심은 오류 {v.Planted} → 정답 {Name(v.Correct)} ({Fmt.ErrorText(v.Reason)}) / {Vit(v)}";
            IEnumerator ShowAs(Visitor v, string tag)
            {
                StopTalk();
                if (v != null) _visitors[_vi] = v;
                ShowVisitor();
                yield return SkipTalk();
                log.AppendLine($"── {tag}: {Day.DayLabel} {_vi + 1}번째 {Info(V)}");
                yield return ck.Shot(tag, settle);
            }
            IEnumerator CertShot(string tag)
            {
                int ci = _docKinds.IndexOf(Doc.Cert);
                log.AppendLine($"  서류 [{string.Join(", ", _docKinds.Select(DocName))}]");
                if (ci < 0) { log.AppendLine("  (검역 소견서 안 냄)"); yield break; }
                OpenDoc(ci);
                yield return ck.Shot(tag + "_cert", ZoomTime + 0.3f);
                var cells = _cells.Where(c => c.Src == Source.Quarantine).Select(c => Fmt.FieldName(c.Field)).ToList();
                log.AppendLine($"  소견서 칸 [{string.Join(", ", cells)}]");
                yield return null;
            }
            IEnumerator Thermo(string tag)
            {
                _thermoBtn.onClick.Invoke();
                yield return ThermoDone(); // C260
                log.AppendLine($"  온도계 누름 → 버튼 결과 \"{_thermoText.text}\" · 버튼 제목 \"{FindTitle()}\" · 누를 수 있음 {_thermoBtn.interactable} · 안내 줄 \"{_inspectLine.text}\"");
                yield return ck.Shot(tag, 0.3f);
            }
            string FindTitle() => _thermoBtn.GetComponentsInChildren<Text>(true).FirstOrDefault(t => t.name == "Title")?.text.Replace("\n", " ");
            // 그 판정으로 누르면 맞음
            bool Scored(Visitor v, Verdict w) { Decide(w); return _decided && _ledger.Entries.Last().Visitor == v && _ledger.Entries.Last().Correct; }

            yield return null;
            log.AppendLine($"[{DateTime.Now:HH:mm:ss}] seed {_seed} / 화면 {Screen.width}x{Screen.height}");
            bool stay = HasArg("-stay");
            int argDay = ArgInt("-day", 0);
            if (argDay >= 1 && argDay <= _days.Count)
            {
                Enter(argDay);
                _vi = Mathf.Clamp(ArgInt("-visitor", 1) - 1, 0, _visitors.Count - 1);
                string kindArg = ArgStr("-kind");
                Visitor v = null;
                if (kindArg != null && Enum.TryParse(kindArg, out ErrorKind kk)) v = Make(kk, _seed + _vi);
                int t = ArgInt("-temp", -1), p = ArgInt("-pulse", -1), sys = ArgInt("-sys", -1), body = ArgInt("-body", -1);
                if (t >= 0 || p >= 0 || sys >= 0 || body >= 0) v = Custom(_seed + _vi, t, p, sys, body);
                string tag = $"day{argDay}_v{_vi + 1}";
                _certStageOverride = ArgInt("-certstage", -1); // C212: 0 간이 · 1 정밀 · 2 심층 (색 · 제목만)
                if (_certStageOverride >= 0) tag += $"_stage{_certStageOverride}";
                yield return ShowAs(v, tag);
                // C212: 주민등록 DB (범죄 이력 칸 없음 · 커진 화면) 글자 크기 · 화면 크기, 범죄 DB 탭 (4일차~)
                if (DbDay)
                {
                    _termTab = 0; RebuildTerminal(); Canvas.ForceUpdateCanvases();
                    var scr = _termContent.GetComponentsInChildren<RectTransform>(true).FirstOrDefault(x => x.name == "Screen");
                    var ph = _cells.FirstOrDefault(x => x.Src == Source.Database && x.Field == Field.Photo);
                    float k = _termContent.lossyScale.y;
                    log.AppendLine($"  주민등록 DB 화면 {(scr != null ? $"{scr.rect.width * k:0}x{scr.rect.height * k:0}px" : "없음")} · 사진 칸 {(ph != null ? $"{ph.Bg.rectTransform.rect.width * k:0}x{ph.Bg.rectTransform.rect.height * k:0}px" : "없음")} · 범죄기록 칸 {(_cells.Any(x => x.Src == Source.Database && x.Field == Field.CriminalRecord) ? "있음" : "없음")} · 글자에 \"범죄\" {_termContent.GetComponentsInChildren<Text>().Count(x => x.text.Contains("범죄"))}개");
                    Fonts("주민등록 DB", _termContent);
                    if (CrimeTabDay)
                    {
                        _termTab = 2; RebuildTerminal();
                        yield return ck.Shot(tag + "_crimedb");
                        log.AppendLine($"  범죄 DB 탭: 범죄기록 칸 \"{Record?.CriminalRecord ?? "없음"}\" · 처분 결과 칸 {(_cells.Any(x => x.Src == Source.Database && x.Field == Field.Disposition) ? "있음" : "없음")}");
                        Fonts("범죄 DB", _termContent);
                        _termTab = 0; RebuildTerminal();
                    }
                }
                yield return CertShot(tag);
                if (DocOpen) { Fonts("소견서", _docView); CloseDoc(); }
                for (int k = 1; k <= ArgInt("-thermo", 0) && _thermoBtn != null; k++) yield return Thermo($"{tag}_thermo{k}");
                if (_thermoBtn != null) { OpenToolBox(); Fonts("온도계 버튼 · 안내 줄", _thermoBtn.transform, _inspectLine.transform); } // C211: 상자 안
            }
            else
            {
                // ── ① 경계값 표 ──
                var table = new StringBuilder();
                table.AppendLine("| 항목 | 값 | 회신 기준 | 게임 정답 | 이유 | 그 판정으로 누름 | 결과 |");
                table.AppendLine("|---|---|:-:|:-:|---|:-:|:-:|");
                Enter(10); // C207: 체온 · 맥박 · 혈압이 모두 켜진 날 = 10일차 (전에는 6일차)
                _vi = 0;
                int rowsN = 0, rowFail = 0;
                void Row(string item, string val, Verdict want, Visitor v)
                {
                    rowsN++;
                    if (v == null) { rowFail++; table.AppendLine($"| {item} | {val} | {Name(want)} | 방문자 못 만듦 | - | - | 실패 |"); return; }
                    StopTalk(); _visitors[_vi] = v; ShowVisitor();
                    bool scored = Scored(v, want);
                    bool ok = v.Correct == want && scored;
                    if (!ok) rowFail++;
                    table.AppendLine($"| {item} | {val} | {Name(want)} | {Name(v.Correct)} | {Fmt.ErrorText(v.Reason)} | {(scored ? "맞음" : "틀림")} | {(ok ? "통과" : "실패")} |");
                    BandFont(v, want);
                }
                foreach (var (x, w) in new[] { (330, Verdict.Kill), (349, Verdict.Kill), (350, Verdict.Deny), (359, Verdict.Deny), (360, Verdict.Pass), (370, Verdict.Pass), (371, Verdict.Deny), (399, Verdict.Deny), (400, Verdict.Kill), (415, Verdict.Kill) })
                    Row("체온 (10일차)", Fmt.Temp(x), w, Custom(6100 + x, t: x));
                foreach (var (x, w) in new[] { (0, Verdict.Kill), (39, Verdict.Kill), (40, Verdict.Deny), (59, Verdict.Deny), (60, Verdict.Pass), (100, Verdict.Pass), (101, Verdict.Deny), (140, Verdict.Deny), (141, Verdict.Kill) })
                    Row("맥박 (10일차)", Fmt.Pulse(x), w, Custom(6200 + x, p: x));
                foreach (var (x, w) in new[] { (0, Verdict.Kill), (69, Verdict.Kill), (70, Verdict.Deny), (89, Verdict.Deny), (90, Verdict.Pass), (139, Verdict.Pass), (140, Verdict.Deny), (179, Verdict.Deny), (180, Verdict.Kill) })
                {
                    var v = Custom(6300 + x, sys: x);
                    Row("혈압 수축기 (10일차)", v != null ? v.Cert.BloodPressure : x.ToString(), w, v);
                }
                Row("판정 순서: 체온 38.0 거부 + 혈압 200 사살", "38.0 · 200", Verdict.Kill, Custom(6401, t: 380, sys: 200));
                Row("판정 순서: 맥박 30 사살 + 혈압 150 거부", "30 · 150", Verdict.Kill, Custom(6402, p: 30, sys: 150));
                Row("판정 순서: 체온 35.5 · 맥박 50 · 혈압 150 모두 거부", "35.5 · 50 · 150", Verdict.Deny, Custom(6403, t: 355, p: 50, sys: 150));
                Row("판정 순서: 모두 통과 경계", "36.0 · 60 · 90", Verdict.Pass, Custom(6404, t: 360, p: 60, sys: 90));
                Row("판정 순서: 모두 통과 경계", "37.0 · 100 · 139", Verdict.Pass, Custom(6405, t: 370, p: 100, sys: 139));
                Enter(8); // C207: 온도계 8일차~ (전에는 7일차)
                _vi = 0;
                Row("8일차 온도계: 37.1 → 다시 재면 36.5", "37.1 → 36.5", Verdict.Pass, Custom(7101, t: 371, body: 365));
                Row("8일차 온도계: 39.9 → 다시 재면 37.0", "39.9 → 37.0", Verdict.Pass, Custom(7102, t: 399, body: 370));
                Row("8일차 온도계: 38.0 → 그대로 38.0", "38.0 → 38.0", Verdict.Deny, Custom(7103, t: 380, body: 380));
                Row("8일차 온도계: 37.1 → 다시 재면 39.9", "37.1 → 39.9", Verdict.Deny, Custom(7104, t: 371, body: 399));
                Row("8일차 온도계: 38.5 → 다시 재면 40.0", "38.5 → 40.0", Verdict.Kill, Custom(7105, t: 385, body: 400));
                Row("8일차 저체온 35.5 (온도계 못 씀)", "35.5", Verdict.Deny, Custom(7106, t: 355, body: 365));
                Row("8일차 40.0 (온도계 못 씀)", "40.0", Verdict.Kill, Custom(7107, t: 400, body: 365));
                ck.Fails += rowFail;
                log.AppendLine($"① 경계값 표 {rowsN}줄 · 실패 {rowFail} (certcheck_table.txt)");
                log.AppendLine($"  글자 크기 [오답 판정 띠 이유 — 새 이유 {bandSeen.Count}종]");
                log.Append(bandLog);
                File.WriteAllText(Path.Combine(dir, "certcheck_table.txt"), table.ToString());

                // ── ② 1주차 1~5일차 · 2주차 1일(6일차) ──
                // C207 (초안 6-1): 검역 소견서는 2주차 1일(6일차)부터 서류 확인만 (전에는 2일차부터)
                log.AppendLine("② 1주차 1~5일차: 검역 소견서 없음 / 6일차: 검역 소견서 서류 확인만");
                for (int d = 1; d <= 5; d++)
                {
                    Enter(d);
                    _vi = 0;
                    if (d == 1 || d == 5) yield return ShowAs(null, $"day{d}_visitor");
                    bool anyCert = _visitors.Any(x => x.Cert != null);
                    ck.Expect(!Day.HasCert && !anyCert && !Day.Briefing.Contains("검역"), $"{d}일차 검역 소견서 규칙 · 방문자 소견서 · 안내 글 \"검역\" 없음 (C207: 6일차부터)");
                }
                {
                    int d = 6;
                    ChooseDay(d - 1);
                    yield return ck.Shot($"day{d}_intro", 0.4f);
                    log.AppendLine($"  {d}일차 안내 글: \"{Day.Briefing.Replace("\n", " / ")}\"");
                    ck.Expect(Day.Briefing.Contains(DayConfig.CertBriefLine) && !Day.Briefing.Contains("3일 이내"), $"{d}일차 안내 \"{DayConfig.CertBriefLine}\" (초안 6-3)");
                    Fonts("6일차 안내", _overlay);
                    StartDay();
                    _vi = 0;
                    ck.Expect(!Day.HasVitals && Day.Has(ErrorKind.QuarantineMissing) && Day.Has(ErrorKind.CertNameMismatch) && Day.Has(ErrorKind.CertNotToday) && !Day.Has(ErrorKind.QuarantineExpired), $"{d}일차 규칙: 소견서 없음 · 이름 · 검사일 오늘, 간이 검사 없음");
                    foreach (var (k, label) in new[] { (ErrorKind.QuarantineMissing, "nocert"), (ErrorKind.CertNameMismatch, "name"), (ErrorKind.CertNotToday, "date") })
                    {
                        var v = Make(k, 2000 + d * 10 + (int)k);
                        yield return ShowAs(v, $"day{d}_{label}");
                        ck.Expect(V.Correct == Verdict.Deny && V.Reason == k, $"{d}일차 {Fmt.ErrorText(k)} → 거부 (게임 {Name(V.Correct)} · {Fmt.ErrorText(V.Reason)})");
                        if (k != ErrorKind.QuarantineMissing) { yield return CertShot($"day{d}_{label}"); if (k == ErrorKind.CertNameMismatch) Fonts("6일차 소견서", _docView); CloseDoc(); }
                        else ck.Expect(!_docKinds.Contains(Doc.Cert), $"{d}일차 소견서 없음 → 서류 칸에 소견서 없음");
                        bool scored = Scored(V, Verdict.Deny);
                        ck.Expect(scored, $"{d}일차 {label} 거부 누름 → 맞음");
                        yield return ck.Shot($"day{d}_{label}_deny", 0.2f);
                    }
                    // 수치 판정 없음: 체온 41.0 · 맥박 없음 · 혈압 측정 불가를 넣어도 문제 없는 방문자는 통과
                    var calm = Make(ErrorKind.None, 2500 + d, x => x.Cert != null && x.Story == null);
                    if (calm != null)
                    {
                        calm.Cert.TempX10 = 410; calm.Cert.Pulse = 0; calm.Cert.Systolic = 0; calm.BodyTempX10 = 410;
                        var (cv, cr) = Rules.Judge(calm, Day, _db);
                        ck.Expect(cv == Verdict.Pass, $"{d}일차 체온 41.0 · 맥박 없음 · 혈압 측정 불가를 넣어도 판정 없음 → {Name(cv)} ({Fmt.ErrorText(cr)})");
                    }
                    else ck.Expect(false, $"{d}일차 문제 없는 방문자 못 만듦");
                    var none = Make(ErrorKind.None, 2600 + d, x => x.Cert != null);
                    yield return ShowAs(none, $"day{d}_ok");
                    yield return CertShot($"day{d}_ok");
                    bool hasTemp = _cells.Any(c => c.Src == Source.Quarantine && (c.Field == Field.Temp || c.Field == Field.Pulse || c.Field == Field.BloodPressure));
                    ck.Expect(!hasTemp, $"{d}일차 소견서에 체온 · 맥박 · 혈압 칸 없음");
                    CloseDoc();
                    _termTab = 1; RebuildTerminal();
                    yield return ck.Shot($"day{d}_manual", 0.4f);
                    var mc = ManualChecks();
                    ck.Expect(mc.Contains(MRow("검역 소견서", "검역 소견서 검사일이 오늘인가?", "거부")) && !mc.Any(x => x.Contains("이내") || x.Contains("체온") || x.Contains("맥박")), $"{d}일차 매뉴얼: \"검역 소견서 | 검역 소견서 검사일이 오늘인가? | 거부\", 수치 기준 없음");
                    Fonts("6일차 매뉴얼", _termContent.parent);
                    _termTab = 0; RebuildTerminal();
                }

                // ── ③ 2주차 7일차 체온 · 8 · 9일차 온도계 · 9일차 맥박 · 10일차 혈압 ──
                log.AppendLine("③ 2주차 7일차 체온 · 8~9일차 온도계 · 9일차 맥박 · 10일차 혈압");
                ChooseDay(6);
                yield return ck.Shot("day7_intro", 0.4f);
                log.AppendLine($"  7일차 안내 글: \"{Day.Briefing.Replace("\n", " / ")}\"");
                Fonts("7일차 안내", _overlay);
                StartDay();
                _vi = 0;
                ck.Expect(Day.HasTemp && !Day.HasPulse && !Day.HasBp && _thermoBtn == null, "7일차 체온만 있음 · 맥박 · 혈압 · 온도계 없음");
                var scenes7 = new (string tag, Visitor v, Verdict want)[]
                {
                    ("day7_normal", Custom(6501, t: 365, p: 72, sys: 118), Verdict.Pass),
                    ("day7_fever_no_thermo", Custom(6505, t: 382), Verdict.Deny),
                    ("day7_temp_kill", Custom(6506, t: 402), Verdict.Kill),
                    ("day7_pulse_none_no_rule", Custom(6502, p: 0), Verdict.Pass),
                    ("day7_bp_none_no_rule", Custom(6503, sys: 0), Verdict.Pass),
                };
                bool firstCert = true;
                foreach (var (tag, v, want) in scenes7)
                {
                    yield return ShowAs(v, tag);
                    yield return CertShot(tag);
                    ck.Expect(V.Correct == want, $"{tag}: 정답 {Name(V.Correct)} = 기대 {Name(want)}");
                    if (firstCert) { Fonts("7일차 소견서 (간이 체온)", _docView); firstCert = false; }
                    CloseDoc();
                }
                _termTab = 1; RebuildTerminal();
                yield return ck.Shot("day7_manual", 0.4f);
                Fonts("7일차 매뉴얼", _termContent.parent);
                _termTab = 0; RebuildTerminal();

                foreach (int d in new[] { 8, 9 })
                {
                    ChooseDay(d - 1);
                    yield return ck.Shot($"day{d}_intro", 0.4f);
                    Fonts($"{d}일차 안내", _overlay);
                    StartDay();
                    _vi = 0;
                    // 발열 → 온도계 1회 (정상) → 두 번째 누름 불가
                    yield return ShowAs(Custom(d * 1000 + 1, t: 384, body: 366), $"day{d}_fever");
                    yield return CertShot($"day{d}_fever"); CloseDoc();
                    yield return Thermo($"day{d}_thermo_1st");
                    ck.Expect(_thermoText.text.Contains("(정상)") && !_thermoBtn.interactable && V.Correct == Verdict.Pass, $"{d}일차 37.1~39.9 → 온도계 1회 · 정상 → 통과");
                    if (d == 8) { OpenToolBox(); Fonts("8일차 온도계 버튼 · 안내 줄", _thermoBtn.transform, _inspectLine.transform); } // C211: 온도계는 상자 안 → 열고 잼
                    string first = _thermoText.text;
                    yield return Thermo($"day{d}_thermo_2nd_blocked");
                    ck.Expect(_inspectLine.text == ThermoOnceMsg && _thermoText.text == first, $"{d}일차 온도계 두 번째 사용 불가 (\"{_inspectLine.text}\")");
                    if (d == 8) { OpenToolBox(); Fonts("8일차 온도계 두 번째 · 안내 줄", _thermoBtn.transform, _inspectLine.transform); } // C211: 온도계는 상자 안 → 열고 잼
                    // 37.1 미만 → 온도계 못 씀 (횟수 안 씀)
                    yield return ShowAs(Custom(d * 1000 + 2, t: 368), $"day{d}_normal_temp");
                    yield return Thermo($"day{d}_thermo_below_371");
                    ck.Expect(_inspectLine.text.StartsWith(ThermoRangeMsg) && string.IsNullOrEmpty(_thermoText.text) && _thermoBtn.interactable, $"{d}일차 체온 36.8 → 온도계 못 씀 (\"{_inspectLine.text}\")");
                    if (d == 8) { OpenToolBox(); Fonts("8일차 온도계 못 씀 · 안내 줄", _thermoBtn.transform, _inspectLine.transform); } // C211: 온도계는 상자 안 → 열고 잼
                    if (d == 8)
                    {
                        ck.Expect(_thermoBtn != null && !Day.HasPulse, "8일차 온도계 있음 · 맥박 없음");
                        yield return ShowAs(Custom(7004, t: 402), "day8_temp_kill");
                        yield return Thermo("day8_thermo_40");
                        ck.Expect(_inspectLine.text.StartsWith(ThermoRangeMsg) && V.Correct == Verdict.Kill, $"8일차 40.2 → 온도계 못 씀 · 사살");
                        yield return ShowAs(Custom(7005, t: 389, body: 389), "day8_fever_same");
                        yield return Thermo("day8_thermo_same");
                        ck.Expect(_thermoText.text.Contains("(그대로)") && V.Correct == Verdict.Deny, "8일차 다시 재도 그대로 → 거부");
                        yield return ShowAs(Custom(7006, t: 391, body: 403), "day8_fever_up");
                        yield return Thermo("day8_thermo_up_40");
                        ck.Expect(_thermoText.text.Contains("(40.0 이상)") && V.Correct == Verdict.Kill && V.Reason == ErrorKind.TempRecheckKill, "8일차 다시 잰 체온 40.3 → 사살");
                        Decide(Verdict.Deny);
                        yield return ck.Shot("day8_thermo_up_40_wrong_band", 0.2f);
                        log.AppendLine($"  거부 누름 → 판정 띠: {string.Join(" / ", _verdictBand.GetComponentsInChildren<Text>().Select(t => t.text.Replace("\n", " ")))}");
                        Fonts("8일차 오답 판정 띠", _verdictBand.transform);
                        // 생성기가 만든 발열 방문자: 3갈래 비율. C207: 매뉴얼 체온 줄(초안 6-3)에 없는 저체온은 심지 않음
                        int norm = 0, same = 0, up = 0, lowN = 0, killLow = 0;
                        var gen = new VisitorGenerator(_db, 77);
                        for (int i = 0; i < 400; i++)
                        {
                            var g = gen.Generate(Day, ErrorKind.TempFever);
                            if (!Rules.Fever(g.Cert.TempX10)) { lowN++; continue; }
                            if (Rules.TempNormal(g.BodyTempX10)) norm++; else if (g.BodyTempX10 >= Week2Temp.KillFrom) up++; else same++;
                        }
                        for (int i = 0; i < 200; i++) { var g = gen.Generate(Day, ErrorKind.TempKill); if (g.Cert.TempX10 < Week2Temp.KillFrom) killLow++; }
                        log.AppendLine($"  생성기 TempFever 400명: 저체온 {lowN} · 발열 중 다시 재면 정상 {norm} · 그대로 {same} · 40.0 이상 {up} / TempKill 200명 중 34.9 이하 {killLow}");
                        ck.Expect(lowN == 0 && killLow == 0 && norm > 0 && same > 0 && up > 0, "생성기: 저체온 · 34.9 이하 0 (C207) · 정상 · 그대로 · 40.0 이상 모두 나옴");
                    }
                    if (d == 9)
                    {
                        ck.Expect(Day.HasPulse && !Day.HasBp, "9일차 맥박 있음 · 혈압 없음");
                        yield return ShowAs(Custom(9101, p: 120), "day9_pulse_deny");
                        yield return CertShot("day9_pulse_deny");
                        ck.Expect(V.Correct == Verdict.Deny && V.Reason == ErrorKind.PulseDeny, $"9일차 맥박 120 → 거부 ({Name(V.Correct)})");
                        Fonts("9일차 소견서 (간이 체온 · 맥박)", _docView);
                        CloseDoc();
                        yield return ShowAs(Custom(9102, sys: 0), "day9_bp_none_no_rule");
                        ck.Expect(V.Correct == Verdict.Pass, $"9일차 혈압 측정 불가 → 혈압 규칙 없음 → 통과 ({Name(V.Correct)})");
                    }
                    _termTab = 1; RebuildTerminal();
                    yield return ck.Shot($"day{d}_manual", 0.4f);
                    Fonts($"{d}일차 매뉴얼", _termContent.parent);
                    _termTab = 0; RebuildTerminal();
                }
                Enter(10);
                _vi = 0;
                ck.Expect(Day.HasTemp && Day.HasPulse && Day.HasBp && _thermoBtn != null, "10일차 체온 · 맥박 · 혈압 · 온도계 모두 있음");
                yield return ShowAs(Custom(10101, sys: 0), "day10_bp_none_kill");
                yield return CertShot("day10_bp_none_kill");
                ck.Expect(V.Correct == Verdict.Kill && V.Reason == ErrorKind.BpKill, $"10일차 혈압 측정 불가 → 사살 ({Name(V.Correct)})");
                Fonts("10일차 소견서 (간이 체온 · 맥박 · 혈압)", _docView);
                CloseDoc();
                // 10일차 매뉴얼 (줄이 가장 많은 날, X23)
                Enter(10);
                _termTab = 1; RebuildTerminal();
                yield return ck.Shot("day10_manual", 0.4f);
                Fonts("10일차 매뉴얼", _termContent.parent);
                _termTab = 0; RebuildTerminal();
                log.AppendLine(OverflowLog());
            }
            log.AppendLine($"글자 {MinPx}px 미만 합계 {ck.Below}개 / 실패 {ck.Fails}건");
            yield return EndCheck(dir, "certcheck_log.txt", log, stay);
        }
    }
}
