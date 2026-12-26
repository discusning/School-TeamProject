using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;

namespace ProtocolSeoul.Game
{
    // 확인 실행 13: C259 매뉴얼 "폭력적인 행동" 줄 → 방문자의 말만 강조 · 대조 (-c259check <폴더>). 마우스는 게임 안에서 만들어 넣음
    //   9 · 10일차 × 위협한 방문자 · 범죄 이력만 있는 방문자 · 이상 없는 방문자: 말풍선 있을 때 → 사라진 뒤(로그 닫음 · 엶) → "범죄 이력" 줄
    //   -day N 으로 그 일차, -visitor K 로 그날 K번째 방문자 그대로 (스토리 인물이면 일반 방문자를 만들어 넣음)
    public partial class CheckpointGame
    {
        IEnumerator C259CheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var ck = new CheckLog(dir);
            var log = ck.Log;
            ck.ShotStyle(wait: 0.15f, realtime: true, indent: "  ");
            int argDay = ArgInt("-day", 0), argVisitor = ArgInt("-visitor", 0);
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            var mouse = InputSystem.AddDevice<Mouse>("C259Mouse");
            Vector2 mp = new(5, 5), away = new(5, 5);
            yield return null; yield return null;
            log.AppendLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] C259 확인 · seed {_seed} / 화면 {Screen.width}x{Screen.height} / 글자 기준 {MinPx}px / 소리 끔 {GameSettings.Mute}");

            IEnumerator Move(Vector2 p, bool down)
            {
                InputSystem.QueueStateEvent(mouse, new MouseState { position = p, delta = p - mp }.WithButton(MouseButton.Left, down));
                mp = p;
                yield return null; yield return null;
            }
            Vector2 Mid(Component c) { Canvas.ForceUpdateCanvases(); return Scr((RectTransform)c.transform).center; }
            IEnumerator Click(Component c) { Vector2 p = Mid(c); yield return Move(p, false); yield return Move(p, true); yield return Move(p, false); yield return Move(away, false); }
            // 매뉴얼 줄을 보이게 굴린 뒤 누름
            IEnumerator PickRow(ErrorKind k)
            {
                var hit = _ruleItems.First(r => r.Kinds.Contains(k)).Hit;
                var sr = hit.GetComponentInParent<ScrollRect>();
                Canvas.ForceUpdateCanvases();
                for (int s = 20; s >= 0 && !Inside(Scr(hit.rectTransform), Scr(sr.viewport)); s--) { sr.verticalNormalizedPosition = s / 20f; Canvas.ForceUpdateCanvases(); }
                yield return Click(hit);
            }
            FieldCell PassCrime() => _cells.FirstOrDefault(c => c.Src == Source.TravelPass && c.Field == Field.CriminalRecord);
            // 강조된 곳을 적고 견줌: want = 대화창 | 로그 말풍선 | 로그 책
            void Speech(string when, string want)
            {
                var frames = _ruleFrames.Where(f => f != null && f.activeInHierarchy).Select(f => f.transform.parent == _speech.transform.parent ? "대화창" : f.transform.parent == _logBook.transform ? "로그 책" : "서류").ToList();
                if (LogOpen && _ruleMarks.Contains(_logCell) && _logCell.Bg.color == LogTints[1] && Inside(Scr(_logCell.Bg.rectTransform), Scr(_logScroll.viewport), 1f)) frames.Add("로그 말풍선");
                bool docs = _ruleMarks.Any(c => c.Src != Source.Log);
                var crime = PassCrime();
                bool plain = crime == null || crime.Bg.sprite == crime.Art?[0];
                ck.Expect(_rulePick != null && frames.Count == 1 && frames[0] == want && !docs && plain, $"{when}: 강조 [{string.Join(", ", frames)}] (기준 {want}) · 서류 칸 강조 {docs} · 통행증 범죄기록 칸 {(crime == null ? "안 펼침" : plain ? "원래 색" : "노랑")}");
            }
            void Result(string where)
            {
                string want = V.Violent ? "방문자가 위협하는 말을 했다" : "폭력적인 행동: 이상 없다";
                ck.Expect(_inspectLine.text == want && _rulePick == null && _ruleMarks.Count == 0 && _ruleFrames.Count == 0, $"{where} 누름 → \"{_inspectLine.text}\" (기준 \"{want}\") · 강조 풀림");
            }

            foreach (int d in argDay > 0 ? new[] { argDay } : new[] { 9, 10 })
                foreach (var (kind, tag) in new[] { (ErrorKind.CriminalViolent, "violent"), (ErrorKind.CriminalRecord, "record"), (ErrorKind.None, "clean") })
                {
                    Enter(d); StopTalk();
                    if (!Day.Has(ErrorKind.CriminalViolent)) { log.AppendLine($"  {d}일차에는 폭력적인 행동 줄이 없음"); break; }
                    bool given = argVisitor >= 1 && argVisitor <= _visitors.Count && !IsStory(_visitors[argVisitor - 1]);
                    _vi = given ? argVisitor - 1 : _visitors.FindIndex(v => !IsStory(v));
                    if (!given) _visitors[_vi] = MakeVisitor(kind, _seed + 77, v => !v.PassMissing && v.Reason == kind) ?? _visitors[_vi];
                    ShowVisitor(); StopTalk();
                    while (_entering || _dropCo != null) yield return null;
                    string t = $"day{d}_{(given ? $"visitor{argVisitor}" : tag)}";
                    log.AppendLine($"── {Day.DayLabel} {_vi + 1}번째 {Who(V)} · 위협 {V.Violent} · DB 범죄 이력 {Record?.CriminalRecord ?? "없음"} · 정답 {Name(V.Correct)} · 첫마디 \"{V.Line}\"");

                    // 말풍선이 떠 있을 때
                    yield return Click(_termTabs[1]);
                    SetInspect(true);
                    yield return PickRow(ErrorKind.CriminalViolent);
                    Speech("말풍선 있을 때", "대화창");
                    yield return ck.Shot(t + "_1_bubble");
                    ck.Expect(_bubble.activeSelf, "캡처할 때 말풍선 떠 있음");
                    yield return Click(_speech.transform.parent);
                    Result("대화창");
                    // 고른 채 말풍선이 사라짐
                    yield return PickRow(ErrorKind.CriminalViolent);
                    while (!_speechGone) yield return null;
                    yield return null;
                    Speech("말풍선 사라진 뒤 (로그 닫힘)", "로그 책");
                    yield return ck.Shot(t + "_2_gone");
                    // 통행증을 펼쳐도 범죄기록 칸은 그대로
                    ClearRulePick();
                    if (_docKinds.Contains(Doc.Pass))
                    {
                        yield return Click(_smallDocs[_docKinds.IndexOf(Doc.Pass)]);
                        yield return new WaitForSeconds(ZoomTime + 0.2f);
                        if (!_inspect) SetInspect(true);
                    }
                    yield return PickRow(ErrorKind.CriminalViolent);
                    Speech("통행증 펼침", "로그 책");
                    yield return Click(_logBook);
                    Speech("대화 로그 엶", "로그 말풍선");
                    yield return ck.Shot(t + "_3_log");
                    if (kind == ErrorKind.CriminalViolent) ck.Fonts($"{d}일차 매뉴얼 · 대화 로그 · 안내 줄", _termContent, _logPanel, _inspectLine.transform);
                    yield return Click(_logCell.Bg);
                    Result("로그 말풍선");
                    yield return ck.Shot(t + "_4_result");
                    // 대조 줄이 많이 쌓여도 다시 고르면 그 말이 보임
                    for (int i = 0; i < 20; i++) AddNote($"{ContrastTag} 확인용 줄 {i + 1}", false);
                    yield return null;
                    yield return PickRow(ErrorKind.CriminalViolent);
                    Speech("로그에 줄이 쌓인 뒤 다시 고름", "로그 말풍선");
                    SetLog(false);
                    Speech("로그 닫음", "로그 책");

                    // "범죄 이력" 줄은 전과 같음: 통행증 범죄기록 칸 + 통행증 테두리
                    yield return PickRow(ErrorKind.CriminalRecord);
                    var pc = PassCrime();
                    ck.Expect(_rulePick != null && !SpeechRule && _ruleMarks.Count == 1 && _ruleMarks[0] == pc && _ruleFrames.Count == 1 && _logCell.Bg.color == LogTints[0], $"「범죄 이력」 줄: 강조 칸 {string.Join(", ", _ruleMarks.Select(c => $"{c.Src} {c.Field}"))} · 테두리 {_ruleFrames.Count}개 · 로그 말풍선 원래 색");
                    yield return ck.Shot(t + "_5_crime");
                    yield return Click(_contrastCatch);
                    string cw = Record?.CriminalRecord != null ? "DB에 범죄 기록이 있다" : "범죄 이력: 이상 없다";
                    ck.Expect(_inspectLine.text == cw, $"「범죄 이력」 줄 → 테이블 → \"{_inspectLine.text}\" (기준 \"{cw}\")");
                    SetInspect(false); CloseDoc();
                    if (given) break;
                }

            log.AppendLine($"끝: 실패 {ck.Fails} · {MinPx}px 미만 글자 {ck.Below}");
            yield return EndCheck(dir, "c259check_log.txt", log);
        }
    }
}
