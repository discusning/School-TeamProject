using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;

namespace ProtocolSeoul.Game
{
    // 확인 실행 11: C255 동환 QA 12/24 화면 문제 9건 (-c255check <폴더>). 키보드 · 마우스는 게임 안에서 만들어 넣음
    //   speech (첫마디가 사라지는 시간) · inspect (매뉴얼 누름 ↔ 검사 모드 · 노란 칸) · cert (탁자 위 소견서 단계 글자) · box (온도계 · 청진기 테두리 · 이름)
    //   drag (서류를 끄는 동안 그림) · manual (매뉴얼 아래 자물쇠 줄 · 오늘의 규칙 글, 1~10일차) · crime (범죄 DB 규칙 줄)
    //   -scene 이름 으로 한 장면만, -day N 으로 그 일차, -visitor K 로 K번째 방문자 (스토리 인물이면 일반 방문자)
    public partial class CheckpointGame
    {
        IEnumerator C255CheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var ck = new CheckLog(dir);
            var log = ck.Log;
            ck.ShotStyle(wait: 0.25f, realtime: true, indent: "  ");
            string scene = ArgStr("-scene");
            int argDay = ArgInt("-day", 0), argVisitor = ArgInt("-visitor", 0);
            bool On(string s) => scene == null || scene == s;
            int[] Days(params int[] d) => argDay > 0 ? new[] { argDay } : d;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            var kb = InputSystem.AddDevice<Keyboard>("C255Keyboard");
            var mouse = InputSystem.AddDevice<Mouse>("C255Mouse");
            Vector2 mp = new(5, 5);
            yield return null; yield return null;
            log.AppendLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] C255 확인 · seed {_seed} / 화면 {Screen.width}x{Screen.height} / 글자 기준 {MinPx}px / 소리 끔 {GameSettings.Mute}");

            IEnumerator PressKey(Key k)
            {
                kb.MakeCurrent();
                InputSystem.QueueStateEvent(kb, new KeyboardState(k));
                yield return null; yield return null;
                InputSystem.QueueStateEvent(kb, new KeyboardState());
                yield return null; yield return null;
            }
            IEnumerator Move(Vector2 p, bool down)
            {
                InputSystem.QueueStateEvent(mouse, new MouseState { position = p, delta = p - mp }.WithButton(MouseButton.Left, down));
                mp = p;
                yield return null; yield return null;
            }
            Vector2 Mid(Component c) { Canvas.ForceUpdateCanvases(); return Scr((RectTransform)c.transform).center; }
            IEnumerator ClickAt(Vector2 p) { yield return Move(p, false); yield return Move(p, true); yield return Move(p, false); }
            IEnumerator Stand() { while (_entering || _dropCo != null) yield return null; yield return null; }
            // N일차 일반 방문자 (서류를 다 낸 사람). want가 있으면 그에 맞는 방문자로 바꿈
            IEnumerator Go(int day, Func<Visitor, bool> want = null)
            {
                Enter(day); StopTalk();
                int k = argVisitor >= 1 && argVisitor <= _visitors.Count && !IsStory(_visitors[argVisitor - 1]) ? argVisitor - 1 : _visitors.FindIndex(v => !IsStory(v));
                if (argVisitor < 1 && (_visitors[k].PassMissing || want != null && !want(_visitors[k])))
                    _visitors[k] = MakeVisitor(ErrorKind.None, _seed + 77, v => !v.PassMissing && (want == null || want(v))) ?? _visitors[k];
                _vi = k; ShowVisitor(); StopTalk();
                yield return Stand();
                log.AppendLine($"  {Day.DayLabel} {_vi + 1}번째 {Who(V)}");
            }
            // 탁자 위에서 지금 노랗게 보이는 넓은 칸 (탁자 넓이의 40% 이상)
            string YellowOverDesk()
            {
                Canvas.ForceUpdateCanvases();
                Rect d = Scr(_desk);
                var a = _desk.GetComponentsInChildren<Image>().Where(i => i.enabled && i.color.a > 0.01f && i.sprite == null && i.color.r > 0.9f && i.color.g > 0.6f && i.color.b < 0.5f)
                    .Where(i => { var r = Scr(i.rectTransform); return r.width * r.height > d.width * d.height * 0.4f; }).Select(i => i.name).ToList();
                return a.Count == 0 ? "없음" : string.Join(", ", a);
            }
            // 글자가 칸 안에 다 보이는지
            bool AllShown(Text t, Rect box, out string note)
            {
                Canvas.ForceUpdateCanvases();
                Rect ink = InkRect(t);
                bool all = t.cachedTextGenerator.characterCountVisible >= t.text.Length;
                var lines = ShownLines(t, out int mid);
                note = $"\"{string.Join(" / ", lines)}\" {Px(t)}px · 글자 {R(ink)} · 칸 {R(box)}{(all ? "" : " · 잘림")}{(mid > 0 ? $" · 낱말 중간 줄바꿈 {mid}" : "")}";
                return all && mid == 0 && Inside(ink, box, 2f) && Px(t) >= MinPx;
            }

            if (On("speech"))
            {
                log.AppendLine("── 1 첫마디가 사라지는 시간");
                foreach (int n in new[] { 5, 15, 25, 40, 60, 80 }) log.AppendLine($"  {n}글자 → {SpeechHold(new string('가', n)):0.00}초");
                foreach (int d in Days(1, 3))
                {
                    Enter(d); StopTalk();
                    _vi = argVisitor >= 1 && argVisitor <= _visitors.Count ? argVisitor - 1 : _visitors.FindIndex(v => !IsStory(v));
                    ShowVisitor();
                    while (_entering) yield return null;
                    float t0 = Time.time;
                    while (_bubble.activeSelf && Time.time < t0 + 15f) yield return null;
                    float got = Time.time - t0, want = SpeechHold(V.Line);
                    log.AppendLine($"  {Day.DayLabel} \"{V.Line}\" {V.Line.Length}글자");
                    ck.Expect(Mathf.Abs(got - want) < 0.15f && got <= 5.2f * GameSettings.TalkScale, $"실제로 잰 시간 {got:0.00}초 (설정값 {want:0.00}초)");
                }
            }

            if (On("inspect"))
            {
                foreach (int d in Days(2, 9))
                {
                    log.AppendLine("── 2 · 3 매뉴얼 누름과 검사 모드");
                    yield return Go(d);
                    yield return ClickAt(Mid(_termTabs[1]));
                    RuleItem Row() => _ruleItems.FirstOrDefault(r => r.Row.StartsWith("임시통행증") && Inside(Scr(r.Hit.rectTransform), Scr(r.Hit.GetComponentInParent<ScrollRect>().viewport)))
                        ?? _ruleItems.First(r => Inside(Scr(r.Hit.rectTransform), Scr(r.Hit.GetComponentInParent<ScrollRect>().viewport)));
                    ck.Expect(!_inspect, "처음: 검사 모드 꺼짐");
                    var row = Row();
                    yield return ClickAt(Mid(row.Hit));
                    log.AppendLine($"  매뉴얼 줄 누름 \"{row.Row}\" → 검사 모드 {_inspect} · 고른 항목 {_rulePick?.Name ?? "없음"} · 탁자 전체 노란 칸 {YellowOverDesk()}");
                    ck.Expect(!_inspect && _rulePick == null && YellowOverDesk() == "없음" && row.Labels.All(l => l.color != Ui.Pick) && _inspectLine.text == "", "검사 모드가 꺼진 채 매뉴얼 글을 누름 → 아무 일도 없음");
                    yield return ck.Shot($"inspect_day{d}_off_manual_click");
                    if (_rulePick != null) ClearRulePick();
                    yield return PressKey(Key.Space);
                    log.AppendLine($"  Space 누름 → 검사 모드 {_inspect}");
                    ck.Expect(_inspect, "Space → 검사 모드 켜짐");
                    row = Row();
                    yield return ClickAt(Mid(row.Hit));
                    log.AppendLine($"  매뉴얼 줄 누름 \"{row.Row}\" → 검사 모드 {_inspect} · 고른 항목 {_rulePick?.Name ?? "없음"} · 탁자 전체 노란 칸 {YellowOverDesk()}");
                    ck.Expect(_inspect && _rulePick == row && YellowOverDesk() == "없음", "검사 모드에서 매뉴얼 글을 누름 → 항목이 골라지고 탁자 전체 노란 칸 없음");
                    yield return ck.Shot($"inspect_day{d}_on_manual_pick");
                    yield return ClickAt(Mid(_smallDocs[0]));
                    log.AppendLine($"  통행증 누름 → 안내 줄 \"{_inspectLine.text}\" · 검사 모드 {_inspect}");
                    ck.Expect(_inspectLine.text.Length > 0 && _rulePick == null && _inspect && !DocOpen, "서류를 누름 → 대조 결과, 검사 모드 유지");
                    yield return ck.Shot($"inspect_day{d}_contrast_result");
                    // 펼친 서류에서 고름 → 맞는 칸만
                    yield return ClickAt(Mid(_smallDocs[0]));
                    yield return new WaitForSeconds(ZoomTime + 0.15f);
                    row = Row();
                    yield return ClickAt(Mid(row.Hit));
                    yield return ck.Shot($"inspect_day{d}_open_doc_pick");
                    yield return PressKey(Key.Space);
                    ck.Expect(!_inspect && _rulePick == null && YellowOverDesk() == "없음", "Space 한 번 더 → 꺼지고 고른 항목도 풀림");
                    yield return ck.Shot($"inspect_day{d}_off");
                }
            }

            if (On("cert"))
            {
                foreach (int d in Days(6, 10))
                {
                    log.AppendLine("── 4 탁자 위 소견서 단계 글자");
                    yield return Go(d, v => v.Cert != null);
                    foreach (var (kind, stageDay) in new[] { (Doc.Cert, false), (Doc.Detail, true) })
                    {
                        if (stageDay)
                        {
                            // 정밀은 지금 규칙에 안 나옴 → 그림만 보려고 서류 한 장을 만들어 넣음
                            V.Detail ??= new DetailCert { Name = V.Pass.Name, TestDate = Day.Today, Stamp = Rules.GenuineStamp };
                            if (_docKinds.Contains(Doc.Detail)) continue;
                            _docKinds.Add(Doc.Detail);
                            _smallDocs.Add(MakeSmallDoc(_docKinds.Count - 1, Doc.Detail));
                            yield return null;
                        }
                        var small = _smallDocs[_docKinds.IndexOf(kind)];
                        var card = (RectTransform)small.GetComponentInChildren<Button>().transform;
                        var bar = (RectTransform)card.Find("TitleBar");
                        bool ok = AllShown(card.Find("Title").GetComponent<Text>(), Scr(bar), out string note);
                        Rect c = Scr(card), slot = ReceivedArt.CertFormTitle is var s ? Rect.MinMaxRect(c.xMin + c.width * s.x / ReceivedArt.CertFormW, c.yMax - c.height * s.w / ReceivedArt.CertFormH, c.xMin + c.width * s.z / ReceivedArt.CertFormW, c.yMax - c.height * s.y / ReceivedArt.CertFormH) : default;
                        ck.Expect(ok, $"{CertStageNames[CertStage(kind)]}: {note}");
                        ck.Expect(Inside(slot, Scr(bar), 1.5f) && Mathf.Abs(slot.center.x - Scr(bar).center.x) < 1.5f, $"막대가 그림 제목 칸을 가로 가운데로 다 덮음: 그림 제목 칸 {R(slot)} · 막대 {R(Scr(bar))}");
                    }
                    yield return ck.Shot($"cert_day{d}_table");
                    ck.Fonts($"{d}일차 탁자 위 서류", _tray);
                    yield return ClickAt(Mid(_smallDocs[_docKinds.IndexOf(Doc.Cert)]));
                    yield return new WaitForSeconds(ZoomTime + 0.15f);
                    yield return ck.Shot($"cert_day{d}_open");
                    CloseDoc();
                }
            }

            if (On("box"))
            {
                foreach (int d in Days(8))
                {
                    log.AppendLine("── 5 · 6 상자 속 온도계 · 청진기");
                    bool had = Day.Stethoscope;
                    Enter(d); StopTalk();
                    had = Day.Stethoscope; Day.Stethoscope = true; // 청진기는 3주차부터 → 이 확인에서만 켬
                    int k = _visitors.FindIndex(v => !IsStory(v));
                    _visitors[k] = MakeVisitor(ErrorKind.TempFever, _seed, v => !v.PassMissing && Rules.ThermometerUsable(v, Day)) ?? _visitors[k];
                    _vi = k; ShowVisitor(); StopTalk(); yield return Stand();
                    yield return ClickAt(Mid(_boxBtn));
                    yield return Move(new Vector2(5, 5), false);
                    Text Tt(Button b) => b.transform.Find("Title").GetComponent<Text>();
                    ck.Expect(ToolBoxOpen && !Tt(_thermoHot).gameObject.activeInHierarchy && !Tt(_stethoHot).gameObject.activeInHierarchy, $"마우스를 대기 전: 이름 글 안 보임 (온도계 {Tt(_thermoHot).gameObject.activeInHierarchy} · 청진기 {Tt(_stethoHot).gameObject.activeInHierarchy})");
                    yield return ck.Shot("box_idle");
                    foreach (var (b, name, px) in new[] { (_thermoHot, "thermo", new Vector2(270, 440)), (_stethoHot, "stetho", new Vector2(610, 625)) })
                    {
                        Rect art = Scr((RectTransform)b.transform.parent);
                        yield return Move(new Vector2(art.xMin + art.width * px.x / 862f, art.yMax - art.height * px.y / 832f), false);
                        var line = b.transform.parent.Find(b.name + "Line");
                        bool square = b.transition == Selectable.Transition.ColorTint;
                        ck.Expect(Tt(b).gameObject.activeInHierarchy && line != null && line.gameObject.activeInHierarchy && !square, $"{name} 마우스를 댐: 이름 글 {Tt(b).gameObject.activeInHierarchy} · 윤곽 테두리 {line != null && line.gameObject.activeInHierarchy} · 네모 칸 색 {square}");
                        yield return ck.Shot($"box_hover_{name}");
                        ck.Fonts($"상자 {name}", _toolBox);
                    }
                    yield return Move(new Vector2(5, 5), false);
                    ck.Expect(!Tt(_thermoHot).gameObject.activeInHierarchy && !Tt(_stethoHot).gameObject.activeInHierarchy, "마우스를 떼면 이름 글 사라짐");
                    { Rect art = Scr((RectTransform)_thermoHot.transform.parent); yield return ClickAt(new Vector2(art.xMin + art.width * 270f / 862f, art.yMax - art.height * 440f / 832f)); }
                    yield return ThermoDone(); // C260: 다 잰 뒤 상자를 다시 엶
                    yield return ClickAt(Mid(_boxBtn));
                    ck.Expect(_thermoUsed && _thermoText.text.Length > 0 && _thermoLcd.text.Length > 0, $"온도계를 씀 → 결과 글 \"{_thermoText.text}\" · 화면 숫자 {_thermoLcd.text}");
                    yield return ck.Shot("box_used");
                    yield return Move(new Vector2(5, 5), false);
                    ck.Expect(_thermoText.gameObject.activeInHierarchy && _thermoPic.gameObject.activeInHierarchy, "마우스를 떼어도 결과 글과 숫자는 남음");
                    yield return ck.Shot("box_used_away");
                    Day.Stethoscope = had;
                    CloseToolBox();
                }
            }

            if (On("drag"))
            {
                foreach (int d in Days(10))
                {
                    log.AppendLine("── 7 서류를 끄는 동안 그림");
                    yield return Go(d, v => v.Cert != null && v.Permit != null);
                    yield return Move(new Vector2(5, 5), false);
                    yield return ck.Shot($"drag_day{d}_table");
                    for (int i = 0; i < _docKinds.Count; i++)
                    {
                        var btn = _smallDocs[i].GetComponentInChildren<Button>();
                        var img = btn.image; var sp = img.sprite; var col = img.color; float asp = img.rectTransform.rect.width / img.rectTransform.rect.height;
                        string Kids() => string.Join(",", btn.transform.Cast<Transform>().Where(t => t.gameObject.activeSelf).Select(t => t.name));
                        string kids = Kids();
                        Vector2 a = Mid(_smallDocs[i]), b = a + new Vector2(i == 0 ? 60 : -60, 45);
                        yield return Move(a, false); yield return Move(a, true);
                        for (int s = 1; s <= 10; s++) yield return Move(Vector2.Lerp(a, b, s / 10f), true);
                        ck.Expect(btn.GetComponent<DragMove>().Dragging && img.sprite == sp && img.color == col && Mathf.Min(img.canvasRenderer.GetColor().r, img.canvasRenderer.GetColor().b) > 0.99f && Kids() == kids && Mathf.Approximately(asp, img.rectTransform.rect.width / img.rectTransform.rect.height),
                            $"{DocName(_docKinds[i])} 끄는 중: 그림 {(img.sprite != null ? img.sprite.texture.name : "종이색")} · 색 같음 {img.color == col} · 밝기 {img.canvasRenderer.GetColor().r:0.00} · 안쪽 [{Kids()}] (탁자 위 [{kids}])");
                        yield return ck.Shot($"drag_day{d}_{GrabKey(_docKinds[i])}_holding");
                        yield return Move(b, false);
                    }
                }
            }

            if (On("manual"))
            {
                log.AppendLine("── 8 · 10 매뉴얼 아래 · 오늘의 규칙 글");
                foreach (int d in Days(1, 2, 3, 4, 5, 6, 7, 8, 9, 10))
                {
                    StopTalk(); ChooseDay(d - 1); yield return null; yield return null;
                    var intro = _overlay.GetComponentsInChildren<Text>().First(t => t.name == "Rule");
                    bool okI = AllShown(intro, Scr(intro.rectTransform), out string ni);
                    ck.Expect(okI, $"{d}일차 하루 시작 창 {ni}");
                    yield return ck.Shot($"rule_day{d}_intro");
                    yield return Go(d);
                    _termTab = 1; RebuildTerminal(); yield return null;
                    bool okT = AllShown(_rule, Scr(_rule.rectTransform), out string nt);
                    ck.Expect(okT, $"{d}일차 위쪽 바 {nt}");
                    var scr = _termContent.GetComponentsInChildren<RectTransform>().First(r => r.name == "Manual");
                    var head = scr.Find("Rule").GetComponent<Text>();
                    Rect strip = Scr(scr.Cast<RectTransform>().Last(r => r.name == "HeadStrip"));
                    bool okM = AllShown(head, strip, out string nm);
                    ck.Expect(okM, $"{d}일차 매뉴얼 머리 칸 {nm}");
                    ck.Expect(new[] { intro.text, _rule.text, head.text }.Distinct().Count() == 1 && !head.text.Contains("+") && !head.text.Contains("("), $"{d}일차 세 곳이 같은 글 · \"+\" · 괄호 없음");
                    Rect sr = Scr(scr), view = Scr((RectTransform)scr.Find("CheckView"));
                    // 그림의 자물쇠 줄 자리 (원본 y 829~1036)가 덮개로 가려지고 표가 거기까지 내려옴
                    float lockTop = sr.yMax - sr.height * 829f / 1086f, lockBottom = sr.yMax - sr.height * 1036f / 1086f;
                    var cover = scr.Cast<RectTransform>().Where(r => r.name.StartsWith("BulletCover")).Select(Scr).ToList();
                    ck.Expect(cover.Any(c => c.yMin <= lockBottom + 1f && c.yMax >= lockTop - 1f) && view.yMin <= lockBottom + 12f, $"{d}일차 자물쇠 줄 가림 · 표 아래 끝 y {view.yMin:0} (자물쇠 줄 y {lockBottom:0}~{lockTop:0})");
                    yield return ck.Shot($"manual_day{d}");
                    ck.Fonts($"{d}일차 매뉴얼 · 위쪽 바", _termContent, _rule.transform);
                    var scroll = scr.GetComponentInChildren<ScrollRect>();
                    log.AppendLine($"  표 높이 {scroll.content.rect.height:0} / 보이는 높이 {scroll.viewport.rect.height:0}");
                    if (scroll.content.rect.height > scroll.viewport.rect.height + 1f) { scroll.verticalNormalizedPosition = 0f; yield return ck.Shot($"manual_day{d}_bottom"); }
                }
            }

            if (On("crime"))
            {
                foreach (int d in Days(4, 5, 6, 7, 8, 9, 10))
                {
                    log.AppendLine("── 9 범죄 DB");
                    yield return Go(d);
                    _termTab = 2; RebuildTerminal(); yield return null;
                    var all = _termContent.GetComponentsInChildren<Text>().Select(t => t.text.Replace("\n", " / ")).Where(t => t.Length > 0).ToList();
                    ck.Expect(!all.Any(t => t.Contains("거부") || t.Contains("사살")), $"{d}일차 범죄 DB 글 [{string.Join(" | ", all)}] 규칙 줄 없음");
                    var man = ManualItems().Where(x => x.text.StartsWith("범죄 DB") || x.kinds.Contains(ErrorKind.CriminalViolent)).Select(x => x.text).ToList();
                    ck.Expect(man.Count == (Day.HasCrimeDb ? 2 : 1), $"{d}일차 매뉴얼에 있는 같은 규칙 [{string.Join(" / ", man)}]");
                    if (d == 4 || d == 9 || argDay > 0) yield return ck.Shot($"crime_day{d}");
                    ck.Fonts($"{d}일차 범죄 DB", _termContent);
                    _termTab = 0; RebuildTerminal();
                }
            }

            log.AppendLine($"끝: 실패 {ck.Fails} · {MinPx}px 미만 글자 {ck.Below}");
            yield return EndCheck(dir, "c255check_log.txt", log, HasArg("-stay"));
        }
    }
}
