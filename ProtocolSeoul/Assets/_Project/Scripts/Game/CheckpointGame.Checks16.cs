using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UI;

namespace ProtocolSeoul.Game
{
    // 확인 실행 16: C264 게임 속 날짜 (주말 이틀 건너뜀) (-c264check <폴더>)
    //   days: 일차마다 하루 시작 창 · 위쪽 날짜 · 올바른 방문자의 발급일 · 검사일이 모두 같은지. -day N -visitor K 로 한 장면만
    //   save: 예전 저장 파일을 불러와 새 날짜로 나오고 판정이 맞는지. -oldsave <저장 파일;저장 파일...>
    public partial class CheckpointGame
    {
        IEnumerator C264CheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var ck = new CheckLog(dir);
            var log = ck.Log;
            ck.ShotStyle(wait: 0.4f, indent: "  ");
            string scene = ArgStr("-scene");
            int argDay = ArgInt("-day", 0), argVisitor = ArgInt("-visitor", 0);
            bool On(string s) => scene == null || scene == s;
            var anyDate = new Regex(@"2050\.\d\d\.\d\d");
            string Text1(Component root, string name) => root.GetComponentsInChildren<Text>().FirstOrDefault(t => t.name == name)?.text;
            // 화면에 보이는 2050년 날짜 전부 (숨은 칸 제외)
            List<string> Dates() => _canvas.GetComponentsInChildren<Text>().SelectMany(t => anyDate.Matches(t.text ?? "").Select(m => m.Value)).ToList();
            string Shown(Source s, Field f)
            {
                var c = _cells.FirstOrDefault(x => x.Src == s && x.Field == f && x.Bg != null);
                return c == null ? "칸 없음" : string.Join(" ", c.Bg.GetComponentsInChildren<Text>().Select(t => t.text));
            }
            // 그날 방문자 전원: 정답이 규칙과 같고, 날짜 오류가 아니면 발급일 · 검사일 = 오늘, 날짜 오류면 오늘이 아님
            void Everyone(string tag)
            {
                int bad = 0, wrongDates = 0;
                foreach (var v in _visitors.Where(x => !Week2Story.Is(x.Story) && x.Story != VisitorGenerator.KangThanks))
                {
                    if (v.Story == null && Rules.Judge(v, Day, _db) != (v.Correct, v.Reason)) bad++;
                    if (!v.PassMissing && (v.Pass.IssueDate == Day.Today) == (v.Reason == ErrorKind.PassDateWrong)) bad++;
                    if (v.Cert != null && Day.CertToday && (v.Cert.TestDate == Day.Today) == (v.Reason == ErrorKind.CertNotToday)) bad++;
                    if (v.Reason is ErrorKind.PassDateWrong or ErrorKind.CertNotToday) wrongDates++;
                }
                ck.Expect(bad == 0, $"{tag} 방문자 {_visitors.Count}명 정답 · 날짜 어긋남 {bad} (날짜 오류 방문자 {wrongDates}명)");
            }

            yield return null;
            log.AppendLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] C264 확인 · seed {_seed} / 화면 {Screen.width}x{Screen.height} / 시작일 {Fmt.Date(GameCalendar.Start)}");

            if (On("days"))
            {
                var table = new List<string> { "| 일차 | 위쪽 날짜 | 하루 시작 창 | 통행증 발급일 | 소견서 검사일 |", "|---|---|---|---|---|" };
                foreach (int d in _days.Select(x => x.Day))
                {
                    if (argDay > 0 && d != argDay) continue;
                    string want = Fmt.Date(GameCalendar.DateOf(d));
                    log.AppendLine($"── {Fmt.DayName(d)} (기대 {want})");
                    StopTalk(); ChooseDay(d - 1);
                    yield return ck.Shot($"day{d}_intro");
                    string title = Text1(_overlay, "Title");
                    ck.Expect(title == $"{Fmt.DayName(d)} · {want}" && _header.text == title, $"하루 시작 창 \"{title}\" · 위쪽 \"{_header.text}\"");
                    ck.Fonts($"{d}일차 하루 시작 창", _overlay, _header.transform);
                    StartDay(); StopTalk();
                    Everyone(Fmt.DayName(d));
                    int k = argVisitor > 0 ? Mathf.Min(argVisitor, _visitors.Count) - 1
                        : _visitors.FindIndex(v => v.Story == null && !v.PassMissing && v.Correct == Verdict.Pass && (!Day.HasCert || v.Cert != null));
                    if (k < 0) { ck.Expect(false, "올바른 방문자 없음 (다른 -seed로)"); continue; }
                    _vi = k; ShowVisitor(); StopTalk();
                    yield return new WaitForSeconds(DropTime + DropStagger * 3 + 0.3f);
                    string issue = "없음", test = Day.HasCert ? "없음" : "서류 없는 날";
                    for (int i = 0; i < _docKinds.Count; i++)
                    {
                        if (_docKinds[i] is not (Doc.Pass or Doc.Cert)) continue;
                        bool pass = _docKinds[i] == Doc.Pass;
                        OpenDoc(i);
                        yield return ck.Shot($"day{d}_v{k + 1}_{(pass ? "pass" : "cert")}", ZoomTime + 0.3f);
                        if (pass) issue = Shown(Source.TravelPass, Field.IssueDate); else test = Shown(Source.Quarantine, Field.TestDate);
                        if (V.Correct == Verdict.Pass)
                        {
                            var other = Dates().Where(x => x != want).Distinct().ToList();
                            ck.Expect(other.Count == 0, $"{DocName(_docKinds[i])} 펼친 화면의 다른 날짜 {other.Count}개 {string.Join(", ", other)}");
                        }
                        ck.Fonts($"{d}일차 {DocName(_docKinds[i])}", _docView, _header.transform);
                        CloseDoc();
                    }
                    if (V.Correct == Verdict.Pass) ck.Expect(issue.Contains(want) && (!Day.HasCert || test.Contains(want)), $"{V.Pass.Name} 발급일 [{issue}] · 검사일 [{test}]");
                    else log.AppendLine($"  {k + 1}번째 {V.Pass.Name} ({Fmt.ErrorText(V.Reason)}) 발급일 [{issue}] · 검사일 [{test}]");
                    table.Add($"| {Fmt.DayName(d)} | {_header.text} | {title} | {issue} | {test} |");
                }
                File.WriteAllLines(Path.Combine(dir, "days.md"), table);
            }

            if (On("save"))
                foreach (string path in (ArgStr("-oldsave") ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var s = SaveData.Load(path);
                    if (s == null) { ck.Expect(false, $"저장 파일을 못 읽음 {path}"); continue; }
                    string want = Fmt.Date(GameCalendar.DateOf(s.DayIndex + 1));
                    log.AppendLine($"── 예전 저장 {SaveDataText(s)} (기대 {want}) {path}");
                    LoadFromSlot(s);
                    yield return null;
                    StopTalk();
                    ck.Expect(_header.text == $"{Fmt.DayName(s.DayIndex + 1)} · {want}", $"위쪽 날짜 \"{_header.text}\"");
                    if (s.InDay)
                    {
                        ck.Expect(_vi == s.VisitorIndex && _visitors.Count == s.VisitorCount, $"방문자 {_vi + 1} / {_visitors.Count} (저장 {s.VisitorIndex + 1} / {s.VisitorCount})");
                        Everyone("불러온 날");
                        int k = _visitors.FindIndex(v => v.Story == null && !v.PassMissing && v.Correct == Verdict.Pass);
                        if (k >= 0)
                        {
                            _vi = k; ShowVisitor(); StopTalk();
                            yield return new WaitForSeconds(DropTime + DropStagger * 3 + 0.3f);
                            int miss = _ledger.Mistakes;
                            OpenDoc(0);
                            yield return ck.Shot($"save_day{s.DayIndex + 1}_v{k + 1}", ZoomTime + 0.3f);
                            ck.Expect(Shown(Source.TravelPass, Field.IssueDate).Contains(want), $"{V.Pass.Name} 발급일 {Shown(Source.TravelPass, Field.IssueDate)}");
                            CloseDoc();
                            Decide(Verdict.Pass);
                            ck.Expect(_ledger.Mistakes == miss, $"통과 처분 → 실수 {miss} → {_ledger.Mistakes}");
                        }
                    }
                    else yield return ck.Shot($"save_day{s.DayIndex + 1}_intro");
                }

            log.AppendLine($"끝: 실패 {ck.Fails} · {MinPx}px 미만 글자 {ck.Below}");
            yield return EndCheck(dir, "c264check_log.txt", log);
        }
    }
}
