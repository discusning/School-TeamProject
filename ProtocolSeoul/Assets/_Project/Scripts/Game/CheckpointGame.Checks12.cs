using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;

namespace ProtocolSeoul.Game
{
    // 확인 실행 12: C258 노션 UI 설명서대로 안 된 것 (-c258check <폴더>). 마우스는 게임 안에서 만들어 넣음
    //   doc (탁자 위 서류마다 기본 · 올림 · 누름 · 끌기) · stage (소견서 간이 · 정밀 · 심층 색을 올림 · 누름 때 유지) · crime (범죄 DB 이력 있음 · 없음 · 고름 · 불일치)
    //   -scene 이름 으로 한 장면만, -day N 으로 그 일차, -visitor K 로 K번째 방문자 (스토리 인물이면 일반 방문자)
    public partial class CheckpointGame
    {
        IEnumerator C258CheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var ck = new CheckLog(dir);
            var log = ck.Log;
            ck.ShotStyle(wait: 0.25f, realtime: true, indent: "  ");
            string scene = ArgStr("-scene");
            int argDay = ArgInt("-day", 0), argVisitor = ArgInt("-visitor", 0);
            bool On(string s) => scene == null || scene == s;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            var mouse = InputSystem.AddDevice<Mouse>("C258Mouse");
            Vector2 mp = new(5, 5), away = new(5, 5);
            yield return null; yield return null;
            log.AppendLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] C258 확인 · seed {_seed} / 화면 {Screen.width}x{Screen.height} / 글자 기준 {MinPx}px / 소리 끔 {GameSettings.Mute}");

            IEnumerator Move(Vector2 p, bool down)
            {
                InputSystem.QueueStateEvent(mouse, new MouseState { position = p, delta = p - mp }.WithButton(MouseButton.Left, down));
                mp = p;
                yield return null; yield return null;
            }
            Vector2 Mid(Component c) { Canvas.ForceUpdateCanvases(); return Scr((RectTransform)c.transform).center; }
            IEnumerator ClickAt(Vector2 p) { yield return Move(p, false); yield return Move(p, true); yield return Move(p, false); }
            // N일차 일반 방문자. want에 맞지 않으면 그날 규칙으로 kind 방문자를 만들어 넣음 (-visitor K 를 주면 그 방문자 그대로)
            IEnumerator Go(int day, ErrorKind kind, Func<Visitor, bool> want)
            {
                Enter(day); StopTalk();
                bool given = argVisitor >= 1 && argVisitor <= _visitors.Count && !IsStory(_visitors[argVisitor - 1]);
                _vi = given ? argVisitor - 1 : _visitors.FindIndex(v => !IsStory(v));
                if (!given) _visitors[_vi] = MakeVisitor(kind, _seed + 77, v => !v.PassMissing && want(v)) ?? _visitors[_vi];
                ShowVisitor(); StopTalk();
                while (_entering || _dropCo != null) yield return null;
                yield return Move(away, false);
                log.AppendLine($"  {Day.DayLabel} {_vi + 1}번째 {Who(V)} · 오류 {V.Reason}");
            }
            Button Card(int i) => _smallDocs[i].GetComponentInChildren<Button>();
            GameObject Line(int i) => _smallDocs[i].GetComponentsInChildren<RectTransform>(true).First(r => r.name == "HoverLine").gameObject;
            // 지금 상태: 테두리 보임 · 종이에 곱해진 색 (1이면 원래 색)
            void State(int i, string what, bool line, Color paper)
            {
                var img = Card(i).image; Color m = img.canvasRenderer.GetColor();
                bool same = img.color == paper && Mathf.Abs(m.r - 1f) < 0.01f && Mathf.Abs(m.g - 1f) < 0.01f && Mathf.Abs(m.b - 1f) < 0.01f;
                bool only = _smallDocs.Select((_, k) => Line(k).activeInHierarchy).Where((on, k) => k != i).All(on => !on);
                ck.Expect(Line(i).activeInHierarchy == line && same && only, $"{DocName(_docKinds[i])} {what}: 테두리 {Line(i).activeInHierarchy} · 종이 색 {ColorUtility.ToHtmlStringRGB(img.color)} (원래 {ColorUtility.ToHtmlStringRGB(paper)}) · 곱한 색 {m.r:0.00}/{m.g:0.00}/{m.b:0.00} · 다른 서류 테두리 없음 {only}");
            }
            // 기본 → 올림 → 누름 (→ 끌기) → 뗌
            IEnumerator Cycle(int i, string tag, bool drag)
            {
                Color paper = Card(i).image.color;
                Vector2 a = Mid(Card(i));
                yield return Move(away, false);
                yield return new WaitForSecondsRealtime(0.2f);
                State(i, "기본", false, paper);
                yield return ck.Shot(tag + "_1_normal");
                yield return Move(a, false);
                yield return new WaitForSecondsRealtime(0.2f); // 버튼 색이 바뀌는 시간(0.1초)보다 길게
                State(i, "올림", true, paper);
                yield return ck.Shot(tag + "_2_hover");
                yield return Move(a, true);
                yield return new WaitForSecondsRealtime(0.2f);
                State(i, "누름", true, paper);
                yield return ck.Shot(tag + "_3_press");
                if (drag)
                {
                    Vector2 b = a + new Vector2(i == 0 ? 40 : -40, 60);
                    for (int s = 1; s <= 8; s++) yield return Move(Vector2.Lerp(a, b, s / 8f), true);
                    ck.Expect(Card(i).GetComponent<DragMove>().Dragging, "끌리는 중");
                    State(i, "끌기", true, paper);
                    yield return ck.Shot(tag + "_4_drag");
                    yield return Move(b, false);
                }
                else
                {
                    yield return Move(away, true); // 밖에서 떼어 펼치지 않음
                    yield return Move(away, false);
                }
                yield return Move(away, false);
                yield return new WaitForSecondsRealtime(0.2f);
                State(i, "뗀 뒤", false, paper);
            }

            if (On("doc"))
            {
                log.AppendLine("── 1 탁자 위 서류 올림 테두리");
                yield return Go(argDay > 0 ? argDay : 9, ErrorKind.None, v => true);
                for (int i = 0; i < _docKinds.Count; i++) yield return Cycle(i, $"doc_{GrabKey(_docKinds[i])}", true);
                ck.Fonts("탁자 위 서류", _tray);
            }

            if (On("stage"))
            {
                log.AppendLine("── 2 소견서 단계 색 유지");
                for (int s = 0; s < 3; s++)
                {
                    _certStageOverride = s; // 정밀 · 심층은 1~10일차에 안 나와 색만 바꿔 봄
                    yield return Go(argDay > 0 ? argDay : 9, ErrorKind.None, v => v.Cert != null);
                    int i = _docKinds.IndexOf(Doc.Cert);
                    if (i < 0) { ck.Expect(false, "이 일차에는 검역 소견서가 없음"); break; }
                    ck.Expect(Card(i).image.color == CertStageTint[s], $"{CertStageNames[s]} 종이 색 {ColorUtility.ToHtmlStringRGB(CertStageTint[s])}");
                    yield return Cycle(i, $"stage{s}", false);
                    ck.Fonts($"소견서 {CertStageNames[s]}", _tray);
                }
                _certStageOverride = -1;
            }

            if (On("crime"))
            {
                log.AppendLine("── 3 범죄 DB 항목 칸");
                FieldCell Db(Field f) => _cells.First(c => c.Src == Source.Database && c.Field == f);
                string Pic(FieldCell c) => c.Bg.sprite != null ? c.Bg.sprite.texture.name : "그림 없음";
                void Cells(string what)
                {
                    foreach (var c in _cells.Where(c => c.Src == Source.Database))
                    {
                        var tx = c.Bg.GetComponentsInChildren<Text>();
                        Rect box = Scr(c.Bg.rectTransform);
                        bool fits = tx.All(t => Inside(InkRect(t), box, 1f) && Px(t) >= MinPx);
                        ck.Expect(fits && Pic(c).StartsWith("cell_db_"), $"{what} {c.Field}: {Pic(c)} · 칸 {R(box)} · {string.Join(" | ", tx.Select(t => $"\"{t.text}\" {Px(t)}px"))}");
                    }
                    ck.Fonts($"범죄 DB {what}", _termContent);
                }
                foreach (int d in argDay > 0 ? new[] { argDay } : new[] { 4, 9 })
                    foreach (bool has in new[] { false, true })
                    {
                        yield return Go(d, has ? ErrorKind.CriminalRecord : ErrorKind.None, v => true);
                        if (!CrimeTabDay) { log.AppendLine("  범죄 DB 탭이 없는 일차"); break; }
                        yield return ClickAt(Mid(_termTabs[2]));
                        yield return Move(away, false);
                        Cells($"{d}일차 이력 {(Record?.CriminalRecord != null ? "있음" : "없음")}");
                        yield return ck.Shot($"crime_day{d}_{(Record?.CriminalRecord != null ? "record" : "none")}");
                    }
                // 검사 모드: 범죄 DB 이름을 고름 (노랑) → 이름이 다른 소견서의 이름을 누름 (빨강)
                yield return Go(argDay > 0 ? argDay : 9, ErrorKind.CertNameMismatch, v => v.Cert != null);
                int ci = _docKinds.IndexOf(Doc.Cert);
                if (CrimeTabDay && ci >= 0)
                {
                    yield return ClickAt(Mid(_termTabs[2]));
                    yield return ClickAt(Mid(_smallDocs[ci]));
                    yield return new WaitForSecondsRealtime(ZoomTime + 0.2f);
                    if (!_inspect) SetInspect(true);
                    yield return ClickAt(Mid(Db(Field.Name).Bg));
                    yield return Move(away, false);
                    ck.Expect(Pic(Db(Field.Name)) == "cell_db_pick" && Pic(Db(Field.CriminalRecord)) == "cell_db_normal", $"고름: 이름 {Pic(Db(Field.Name))} · 범죄기록 {Pic(Db(Field.CriminalRecord))}");
                    yield return ck.Shot("crime_pick");
                    yield return ClickAt(Mid(_cells.First(c => c.Src == Source.Quarantine && c.Field == Field.Name).Bg));
                    yield return Move(away, false);
                    bool bad = V.Cert.Name != Record?.Name;
                    ck.Expect(Pic(Db(Field.Name)) == (bad ? "cell_db_bad" : "cell_db_pick"), $"소견서 이름 {V.Cert.Name} ↔ DB {Record?.Name}: {Pic(Db(Field.Name))} · 안내 \"{_inspectLine.text}\"");
                    Cells("대조 뒤");
                    yield return ck.Shot("crime_mismatch");
                    SetInspect(false);
                    CloseDoc();
                }
                _termTab = 0; RebuildTerminal();
            }

            log.AppendLine($"끝: 실패 {ck.Fails} · {MinPx}px 미만 글자 {ck.Below}");
            yield return EndCheck(dir, "c258check_log.txt", log);
        }
    }
}
