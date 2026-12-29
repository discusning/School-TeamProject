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
    // 확인 실행 10: C252 (-c252check <폴더>). 조작 장면은 키보드 · 마우스 입력을 게임 안에서 만들어 넣어 실제 Update · UI 입력 경로로 확인
    //   글자: stamp (서류 도장 줄바꿈, 창 크기 7종) · band (오답 띠 이유 글 전부, 창 크기 7종)
    //   조작: tab (대화 로그) · space (검사 모드 키 · 버튼) · screen (F11 · 설정 ◀▶) · enter (ESC 메뉴 중 Enter) · esc (Esc 순서) · speed (말풍선 속도 표시 시간)
    //         manual (매뉴얼 줄 고른 노란 글자) · unreg (미등록 방문자 거부 오답 띠)
    //   -scene 이름 으로 한 장면만, -day N 으로 그 일차, -visitor K 로 K번째 방문자 (스토리 인물이면 일반 방문자로 바꿈)
    //   설정 값은 c252check. 키에 따로 두고 끝나면 지움 (실제 플레이 설정을 건드리지 않음). 소리 끔
    public partial class CheckpointGame
    {
        static readonly (int w, int h)[] C252Sizes = { (1920, 1080), (1600, 900), (1280, 720), (1024, 768), (1280, 1024), (1920, 800), (960, 540) };

        // 실제로 그려진 글자의 화면 자리 (px)
        static Rect InkRect(Text t)
        {
            var g = t.cachedTextGenerator;
            float k = 1f / t.pixelsPerUnit;
            var lo = new Vector2(float.MaxValue, float.MaxValue); var hi = -lo;
            var vs = g.verts;
            for (int i = 0; i + 3 < vs.Count; i += 4)
            {
                if ((vs[i].position - vs[i + 2].position).sqrMagnitude < 0.01f) continue; // 빈칸 · 줄바꿈
                for (int j = 0; j < 4; j++) { Vector2 p = t.rectTransform.TransformPoint(vs[i + j].position * k); lo = Vector2.Min(lo, p); hi = Vector2.Max(hi, p); }
            }
            return Rect.MinMaxRect(lo.x, lo.y, hi.x, hi.y);
        }

        // 화면에 나온 줄. midWord = 낱말 중간에서 바뀐 줄 수
        static List<string> ShownLines(Text t, out int midWord)
        {
            var ls = t.cachedTextGenerator.lines; var a = new List<string>(); midWord = 0;
            for (int i = 0; i < ls.Count; i++)
            {
                int s = ls[i].startCharIdx, e = i + 1 < ls.Count ? ls[i + 1].startCharIdx : t.text.Length;
                if (s > 0 && s < t.text.Length && !char.IsWhiteSpace(t.text[s - 1]) && !char.IsWhiteSpace(t.text[s])) midWord++;
                a.Add(t.text.Substring(Mathf.Min(s, t.text.Length), Mathf.Max(0, e - s)).Trim());
            }
            return a;
        }

        static bool Inside(Rect a, Rect box, float tol = 1f) => a.xMin >= box.xMin - tol && a.xMax <= box.xMax + tol && a.yMin >= box.yMin - tol && a.yMax <= box.yMax + tol;

        IEnumerator C252CheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var ck = new CheckLog(dir);
            var log = ck.Log;
            ck.ShotStyle(wait: 0.25f, realtime: true, indent: "  ");
            string scene = ArgStr("-scene");
            int argDay = ArgInt("-day", 0), argVisitor = ArgInt("-visitor", 0);
            bool On(string s) => scene == null || scene == s;
            GameSettings.ClearKeys(); GameSettings.Load(); GameSettings.ApplyAudio(_audio);
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus; // 창이 앞에 없어도 입력이 들어가게
            var kb = InputSystem.AddDevice<Keyboard>("C252Keyboard");
            var mouse = InputSystem.AddDevice<Mouse>("C252Mouse");
            Vector2 mp = new(5, 5);
            yield return null; yield return null;
            log.AppendLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] C252 확인 · seed {_seed} / 화면 {Screen.width}x{Screen.height} / 글자 기준 {MinPx}px / 소리 끔 {GameSettings.Mute} · 음량 {AudioListener.volume:0.00}");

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
            IEnumerator ClickOn(Component c, string what)
            {
                if (c == null) { ck.Expect(false, $"누를 것 없음: {what}"); yield break; }
                Canvas.ForceUpdateCanvases();
                Vector2 p = Scr((RectTransform)c.transform).center;
                yield return Move(p, false); yield return Move(p, true); yield return Move(p, false);
                log.AppendLine($"  마우스 누름: {what}");
            }
            IEnumerator Resize(int w, int h)
            {
                Screen.SetResolution(w, h, FullScreenMode.Windowed);
                for (int i = 0; i < 30 && (Screen.width != w || Screen.height != h); i++) yield return null;
                yield return new WaitForSecondsRealtime(0.4f);
                Canvas.ForceUpdateCanvases();
            }
            IEnumerator Stand() { while (_entering || _dropCo != null) yield return null; yield return null; }
            // N일차 일반 방문자 (다음도 일반 방문자인 사람 우선)
            IEnumerator Go(int day, bool docs = true)
            {
                Enter(argDay > 0 ? argDay : day); StopTalk();
                int k = argVisitor >= 1 && argVisitor <= _visitors.Count && !IsStory(_visitors[argVisitor - 1]) ? argVisitor - 1
                    : Enumerable.Range(0, _visitors.Count - 1).First(i => !IsStory(_visitors[i]) && !IsStory(_visitors[i + 1]));
                if (docs && _visitors[k].PassMissing) _visitors[k] = new VisitorGenerator(_db, _seed + 77).Generate(Day, ErrorKind.None);
                _vi = k; ShowVisitor();
                yield return Stand();
                log.AppendLine($"  {Day.DayLabel} {_vi + 1}번째 {Who(V)}");
            }

            if (On("stamp"))
            {
                log.AppendLine("── 서류 도장 글자 (창 크기 7종 · 진짜 1 + 위조 4)");
                foreach (var (day, kind) in new[] { (5, Doc.Pass), (6, Doc.Cert), (10, Doc.Cert), (10, Doc.Detail) })
                {
                    if (argDay > 0 && argDay != day) continue;
                    Enter(day); StopTalk();
                    if (kind == Doc.Detail && !Day.HasDetail) { log.AppendLine($"  {day}일차 {DocName(kind)}: 지금 규칙에 이 서류 없음 → 건너뜀 (소견서와 같은 코드로 그림)"); continue; }
                    int at = _visitors.FindIndex(v => !IsStory(v));
                    var who = MakeVisitor(ErrorKind.None, _seed, v => !v.PassMissing && (kind != Doc.Cert || v.Cert != null) && (kind != Doc.Detail || v.Detail != null));
                    if (who == null) { ck.Expect(false, $"{day}일차 {DocName(kind)} 방문자 만듦"); continue; }
                    _visitors[at] = who; _vi = at; ShowVisitor(); yield return Stand();
                    var src = kind == Doc.Pass ? Source.TravelPass : kind == Doc.Cert ? Source.Quarantine : Source.QuarantineDetail;
                    foreach (var (w, h) in C252Sizes)
                    {
                        yield return Resize(w, h);
                        var bad = new List<string>(); string shown = "";
                        foreach (var st in Rules.ForgedStamps.Append(Rules.GenuineStamp)) // 진짜 도장이 마지막 = 사진
                        {
                            if (kind == Doc.Pass) V.Pass.Stamp = st; else if (kind == Doc.Cert) V.Cert.Stamp = st; else V.Detail.Stamp = st;
                            CloseDoc(); OpenDoc(_docKinds.IndexOf(kind));
                            yield return new WaitForSeconds(ZoomTime + 0.1f);
                            Canvas.ForceUpdateCanvases();
                            var tx = _cells.Last(c => c.Src == src && c.Field == Field.Stamp).Bg.transform.Find("Value").GetComponent<Text>();
                            var lines = ShownLines(tx, out int mid);
                            Rect ink = InkRect(tx), card = Scr((RectTransform)_docContent.Find("Card") ?? _docView);
                            shown = $"{string.Join(" / ", lines)} · {Px(tx)}px · 글자 {R(ink)} · 서류 {R(card)}";
                            if (mid > 0 || !lines.SequenceEqual(st.Split(' ')) || !Inside(ink, card)) bad.Add($"\"{st}\" → {shown}");
                            if (w == 1920 && h == 1080 && Px(tx) < MinPx) bad.Add($"{Px(tx)}px");
                        }
                        yield return ck.Shot($"stamp_day{day}_{GrabKey(kind)}_{w}x{h}");
                        ck.Expect(bad.Count == 0 && Screen.width == w && Screen.height == h, $"{day}일차 {DocName(kind)} {Screen.width}x{Screen.height}: 낱말 중간 줄바꿈 0 · 서류 안 [{shown}] {string.Join(" | ", bad)}");
                        if (w == 1920 && h == 1080) ck.Fonts($"{day}일차 펼친 {DocName(kind)}", _docView);
                    }
                    yield return Resize(1920, 1080);
                    CloseDoc();
                }
            }

            if (On("band"))
            {
                log.AppendLine("── 오답 띠 이유 글 (창 크기 7종)");
                yield return Go(5);
                var whys = Enum.GetValues(typeof(ErrorKind)).Cast<ErrorKind>().Where(e => e != ErrorKind.None).Select(e => "놓친 것: " + Fmt.ErrorText(e))
                    .Append("이 방문자는 문제가 없었습니다").Append("온도계로 다시 재면 정상 체온이었습니다").Append("청진기로 다시 들으면 정상이었습니다").ToList();
                string Head() => "경고 — 처리 거부";
                (bool ok, string text) Fit()
                {
                    Canvas.ForceUpdateCanvases();
                    var lines = ShownLines(_verdictWhy, out _);
                    Rect ink = InkRect(_verdictWhy), box;
                    if (_whyPlate.gameObject.activeSelf) box = Scr(_whyPlate.rectTransform);
                    else { Rect b = Scr(_verdictBand.rectTransform); float k = b.width / 1724f; box = Rect.MinMaxRect(b.xMin + 414 * k, b.yMax - 271 * k, b.xMin + 1049 * k, b.yMax - 201 * k); } // 그림의 아래 칸
                    bool all = _verdictWhy.cachedTextGenerator.characterCountVisible >= _verdictWhy.text.Length;
                    return (all && Inside(ink, box, 0.5f), $"{Px(_verdictWhy)}px {lines.Count}줄 [{string.Join(" / ", lines)}] 글자 {R(ink)} · 어두운 칸 {R(box)} · 글자 다 나옴 {all}");
                }
                whys = whys.OrderByDescending(s => { ShowBand(false, Head(), s); _verdictWhy.fontSize = 20; return _verdictWhy.preferredWidth; }).ToList();
                foreach (var (w, h) in C252Sizes)
                {
                    // 띠가 뜬 채 창 크기가 바뀐 때
                    ShowBand(false, Head(), whys[0]);
                    yield return Resize(w, h);
                    var kept = Fit();
                    int bad = 0;
                    foreach (var s in whys)
                    {
                        ShowBand(false, Head(), s);
                        var (ok, text) = Fit();
                        bool px = w != 1920 || h != 1080 || Px(_verdictWhy) >= MinPx;
                        if (!ok || !px) bad++;
                        if (!ok || !px || (w == 1920 && h == 1080)) log.AppendLine($"    {(ok && px ? "" : "벗어남 ")}{text}");
                    }
                    ck.Expect(bad == 0 && kept.ok && Screen.width == w && Screen.height == h, $"{Screen.width}x{Screen.height}: 이유 글 {whys.Count}개 중 어두운 칸 벗어남 {bad} · 띠가 뜬 채 크기 바뀜 {(kept.ok ? "칸 안" : "벗어남 " + kept.text)}");
                    ShowBand(false, Head(), whys[0]);
                    yield return ck.Shot($"band_longest_{w}x{h}");
                    if (w != 1920 || h != 1080) continue;
                    ck.Fonts("오답 띠", _verdictBand.transform);
                    ShowBand(false, Head(), whys[whys.Count / 2]); yield return ck.Shot("band_middle");
                    ShowBand(false, Head(), whys[whys.Count - 1]); yield return ck.Shot("band_shortest");
                }
                yield return Resize(1920, 1080);
                SetBand(false);
            }

            if (On("tab"))
            {
                log.AppendLine("── Tab 키로 대화 로그");
                yield return Go(3);
                ck.Expect(!LogOpen, "처음 닫힘");
                yield return PressKey(Key.Tab);
                ck.Expect(LogOpen, "Tab → 열림");
                yield return ck.Shot("tab_open");
                ck.Fonts("대화 로그", _logPanel);
                yield return PressKey(Key.Tab);
                ck.Expect(!LogOpen, "Tab 한 번 더 → 닫힘");
                yield return ck.Shot("tab_closed");
            }

            if (On("space"))
            {
                log.AppendLine("── Space 키 · 버튼으로 검사 모드");
                yield return Go(3);
                ck.Expect(!_inspect, "처음 꺼짐");
                yield return PressKey(Key.Space); ck.Expect(_inspect, "Space → 켜짐");
                yield return ck.Shot("space_on");
                yield return PressKey(Key.Space); ck.Expect(!_inspect, "Space 한 번 더 → 꺼짐");
                yield return ck.Shot("space_off");
                yield return ClickOn(_inspectBtn, "검사 모드 버튼"); ck.Expect(_inspect, "버튼 → 켜짐");
                yield return ck.Shot("button_on");
                yield return ClickOn(_inspectBtn, "검사 모드 버튼"); ck.Expect(!_inspect, "버튼 한 번 더 → 꺼짐");
                yield return ClickOn(_inspectBtn, "검사 모드 버튼");
                yield return PressKey(Key.Space); ck.Expect(!_inspect, "버튼으로 켠 뒤 Space → 꺼짐 (두 번 바뀌지 않음)");
            }

            if (On("screen"))
            {
                log.AppendLine($"── F11 · 설정 ◀▶ 창 크기 (모니터 {Display.main.systemWidth}x{Display.main.systemHeight})");
                yield return Go(3);
                bool locked = _screenLocked;
                _screenLocked = false; // -window 로 켜도 설정 창이 실제로 창을 바꾸게 (이 장면만)
                string Now() => $"{Screen.width}x{Screen.height} {Screen.fullScreenMode}";
                Vector2Int Want() // GameSettings.ApplyScreen의 창 크기
                {
                    int sw = Display.main.systemWidth, sh = Display.main.systemHeight; var r = GameSettings.Resolution;
                    if (GameSettings.Fullscreen || (r.x < sw && r.y < sh)) return r;
                    int ww = Mathf.RoundToInt(Mathf.Min(sw * 0.8f, sh * 0.8f * 16f / 9f));
                    return new Vector2Int(ww, Mathf.RoundToInt(ww * 9f / 16f));
                }
                bool SizeOk() => Screen.width == Want().x && Screen.height == Want().y;
                for (int i = 1; i <= 2; i++)
                {
                    string before = Now(); bool win = Screen.fullScreenMode == FullScreenMode.Windowed;
                    yield return PressKey(Key.F11);
                    yield return new WaitForSecondsRealtime(1f);
                    ck.Expect((Screen.fullScreenMode == FullScreenMode.Windowed) != win && GameSettings.Fullscreen == win && SizeOk(), $"F11 {i}번: {before} → {Now()} (기대 {(win ? "전체 화면" : "창")} {Want().x}x{Want().y})");
                    yield return ck.Shot($"f11_{i}");
                }
                yield return PressKey(Key.Escape);
                yield return ClickOn(FindButton(_pause, "Settings"), "설정");
                yield return ClickOn(FindButton(_settingsRoot, "Windowed"), "창");
                yield return new WaitForSecondsRealtime(0.8f);
                ck.Expect(!GameSettings.Fullscreen && SizeOk(), $"설정 \"창\": {Now()}");
                foreach (var (name, mark, d) in new[] { ("ResPrev", "◀", -1), ("ResNext", "▶", 1) })
                {
                    for (int guard = 0; guard < 8; guard++)
                    {
                        var b = FindButton(_settingsRoot, name);
                        if (b == null || !b.interactable) break;
                        var list = GameSettings.Resolutions(); int at = list.IndexOf(GameSettings.Resolution); string before = Now();
                        yield return ClickOn(b, mark);
                        yield return new WaitForSecondsRealtime(0.8f);
                        ck.Expect(list.IndexOf(GameSettings.Resolution) == at + d && SizeOk(), $"{mark}: 고른 크기 {list[at].x}x{list[at].y} → {GameSettings.Resolution.x}x{GameSettings.Resolution.y} · 창 {before} → {Now()} (기대 {Want().x}x{Want().y})");
                        yield return ck.Shot($"res_{(d < 0 ? "prev" : "next")}_{GameSettings.Resolution.x}x{GameSettings.Resolution.y}");
                    }
                    var end = FindButton(_settingsRoot, name);
                    ck.Expect(end != null && !end.interactable, $"{mark} 끝에서 꺼짐");
                }
                ClosePause();
                _screenLocked = locked;
                GameSettings.ClearKeys(); GameSettings.Load();
                yield return Resize(1920, 1080);
            }

            if (On("enter"))
            {
                log.AppendLine("── ESC 메뉴가 열린 동안 Enter");
                yield return Go(2);
                yield return ClickOn(_denyBtn, "거부");
                yield return new WaitForSeconds(VisitorWalk.FadeOutTime + VisitorWalk.ExitTime + 0.2f);
                int vi = _vi;
                ck.Expect(_decided && NextKeyReady, "처분 뒤 \"다음 방문자\" 버튼 나옴");
                yield return PressKey(Key.Escape);
                ck.Expect(_pause != null, "Esc → 메뉴 열림");
                foreach (var k in new[] { Key.Enter, Key.NumpadEnter })
                {
                    yield return PressKey(k);
                    ck.Expect(_vi == vi && _pause != null && !_pauseSub, $"메뉴 중 {k} → 방문자 그대로 ({_vi + 1}번째) · 메뉴 그대로");
                }
                yield return PressKey(Key.Tab); yield return PressKey(Key.Space);
                ck.Expect(!LogOpen && !_inspect, "메뉴 중 Tab · Space도 무시");
                yield return ck.Shot("enter_in_menu");
                yield return PressKey(Key.Escape);
                ck.Expect(_pause == null && _vi == vi, "Esc → 메뉴 닫힘");
                yield return PressKey(Key.Enter);
                ck.Expect(_vi == vi + 1, $"메뉴를 닫은 뒤 Enter → 다음 방문자 ({_vi + 1}번째)");
            }

            if (On("esc"))
            {
                log.AppendLine("── Esc 순서");
                yield return Go(8);
                IEnumerator Esc(string what, Func<bool> ok)
                {
                    int n = _escCount;
                    yield return PressKey(Key.Escape);
                    ck.Expect(_escCount == n + 1 && ok(), $"Esc → {what} (서류 {DocOpen} · 상자 {ToolBoxOpen} · 로그 {LogOpen} · 메뉴 {_pause != null})");
                }
                if (_boxArea.gameObject.activeSelf)
                {
                    yield return ClickOn(_boxBtn, "소품 상자"); ck.Expect(ToolBoxOpen, "상자 열림");
                    yield return ck.Shot("esc_1_box");
                    yield return Esc("상자만 닫힘", () => !ToolBoxOpen && _pause == null);
                }
                else log.AppendLine("  이 일차에는 소품 상자 없음");
                yield return PressKey(Key.Tab); ck.Expect(LogOpen, "대화 로그 열림");
                yield return ck.Shot("esc_2_log");
                yield return Esc("대화 로그만 닫힘", () => !LogOpen && _pause == null);
                yield return Esc("메뉴 열림", () => _pause != null);
                yield return ck.Shot("esc_3_menu");
                yield return ClickOn(FindButton(_pause, "Settings"), "설정"); ck.Expect(_settingsRoot != null, "설정 창 열림");
                yield return Esc("설정 창 → 메뉴", () => _pause != null && _settingsRoot == null && !_pauseSub);
                yield return Esc("메뉴 닫힘 · 시간 다시 감", () => _pause == null && Time.timeScale == 1f);
                if (_boxArea.gameObject.activeSelf)
                {
                    // 여러 개가 함께 열린 때: 서류 → 상자 → 메뉴. 상자와 대화 로그는 한 번에 하나만 열림
                    yield return ClickOn(_smallDocs[0].GetComponentInChildren<Button>(), "탁자 서류");
                    yield return new WaitForSeconds(ZoomTime + 0.1f);
                    yield return ClickOn(_boxBtn, "소품 상자"); ck.Expect(DocOpen && ToolBoxOpen, "서류와 상자 함께 열림");
                    yield return Esc("서류만 닫힘", () => !DocOpen && ToolBoxOpen && _pause == null);
                    yield return PressKey(Key.Tab); ck.Expect(LogOpen && !ToolBoxOpen, "상자가 열린 채 Tab → 로그가 열리고 상자는 닫힘");
                    yield return Esc("대화 로그만 닫힘", () => !LogOpen && _pause == null);
                    yield return Esc("메뉴 열림", () => _pause != null);
                    yield return Esc("메뉴 닫힘", () => _pause == null);
                }
            }

            if (On("speed"))
            {
                log.AppendLine("── 말풍선 속도별 표시 시간");
                Enter(6); StopTalk();
                int han = _visitors.FindIndex(v => v.Story == Week2Story.Han6), one = _visitors.FindIndex(v => !IsStory(v));
                var total = new float[3]; var first = new float[3];
                string line = _visitors[one].Line;
                for (int sp = 0; sp < 3; sp++)
                {
                    StopTalk(); _vi = one; ShowVisitor(); yield return Stand();
                    yield return PressKey(Key.Escape);
                    yield return ClickOn(FindButton(_pause, "Settings"), "설정");
                    yield return ClickOn(FindButton(_settingsRoot, new[] { "TalkSlow", "TalkNormal", "TalkFast" }[sp]), GameSettings.TalkNames[sp]);
                    if (sp != 1) yield return ck.Shot($"speed_{(sp == 0 ? "slow" : "fast")}_settings");
                    yield return PressKey(Key.Escape); yield return PressKey(Key.Escape);
                    ck.Expect(GameSettings.TalkSpeed == sp && _pause == null, $"설정 창에서 {GameSettings.TalkNames[sp]} 고름");
                    // 일반 방문자 첫마디: 다 들어온 때 → 말풍선이 사라진 때
                    StopTalk(); _vi = one; ShowVisitor();
                    while (_entering) yield return null;
                    float t0 = Time.time;
                    while (_bubble.activeSelf && Time.time < t0 + 20f) yield return null;
                    first[sp] = Time.time - t0;
                    float want = SpeechHold(line);
                    ck.Expect(Mathf.Abs(first[sp] - want) < 0.15f, $"{GameSettings.TalkNames[sp]} 일반 방문자 첫마디 {line.Length}글자 \"{line}\": {first[sp]:0.00}초 (설정값 {want:0.00}초)");
                    // 스토리 인물 (2주차 1일 한00): 말풍선이 새로 생긴 때 사이의 시간
                    _w2 = new Week2State();
                    StopTalk(); _vi = han; ShowVisitor();
                    var at = new List<float> { Time.time }; var said = new List<string> { V.Story == null ? "" : Week2Story.Get(V.Story, _w2).Lines[0].text };
                    for (float until = Time.time + 60f; !_leaving && Time.time < until;)
                    {
                        yield return null;
                        if (_logContent.childCount <= at.Count && !_leaving) continue;
                        at.Add(Time.time);
                        if (!_leaving) said.Add(_logContent.GetChild(_logContent.childCount - 1).GetComponentsInChildren<Text>().First(x => x.name == "Text").text);
                    }
                    bool ok = at.Count == said.Count + 1;
                    for (int i = 0; i < said.Count && i + 1 < at.Count; i++)
                    {
                        float sec = at[i + 1] - at[i], w = Mathf.Clamp(said[i].Length * TalkPerChar, TalkMin, TalkMax) * GameSettings.TalkScale;
                        ok &= Mathf.Abs(sec - w) < 0.15f;
                        log.AppendLine($"    {GameSettings.TalkNames[sp]} 스토리 {said[i].Length}글자 \"{said[i]}\": {sec:0.00}초 (설정값 {w:0.00}초)");
                    }
                    total[sp] = at[at.Count - 1] - at[0];
                    ck.Expect(ok, $"{GameSettings.TalkNames[sp]} 스토리 대사 {said.Count}줄 합계 {total[sp]:0.00}초");
                    StopTalk();
                }
                ck.Expect(first[0] > first[1] && first[1] > first[2] && total[0] > total[1] && total[1] > total[2],
                    $"느림 > 보통 > 빠름: 첫마디 {first[0]:0.00} · {first[1]:0.00} · {first[2]:0.00}초 / 스토리 합계 {total[0]:0.00} · {total[1]:0.00} · {total[2]:0.00}초");
                GameSettings.ClearKeys(); GameSettings.Load();
            }

            if (On("manual"))
            {
                log.AppendLine("── 매뉴얼 줄 고르기");
                yield return Go(5);
                yield return ClickOn(_termTabs[1], "규칙 및 매뉴얼 탭");
                yield return PressKey(Key.Space); // C255: 매뉴얼 줄은 검사 모드에서만 골라짐
                ck.Expect(_inspect, "Space → 검사 모드 켜짐");
                yield return ck.Shot("manual_before");
                var row = _ruleItems.FirstOrDefault(r => Inside(Scr(r.Hit.rectTransform), Scr(r.Hit.GetComponentInParent<ScrollRect>().viewport)) && r.Name == "얼굴") ?? _ruleItems[0];
                yield return ClickOn(row.Hit, $"매뉴얼 줄 \"{row.Row}\"");
                ck.Expect(_rulePick == row && row.Labels.All(l => l.color == Ui.Pick), $"고른 줄 글자 {row.Labels.Length}칸 모두 노랑");
                ck.Expect(_ruleItems.Where(r => r != row).All(r => r.Labels.All(l => l.color != Ui.Pick)), $"다른 줄 {_ruleItems.Count - 1}개는 원래 색");
                yield return ck.Shot("manual_picked_yellow");
                ck.Fonts("매뉴얼", _termContent);
                yield return ClickOn(row.Hit, "같은 줄");
                ck.Expect(_rulePick == null && row.Labels.All(l => l.color != Ui.Pick), "같은 줄 한 번 더 → 풀림");
            }

            if (On("unreg"))
            {
                log.AppendLine("── 미등록 방문자를 거부");
                yield return Go(2);
                var none = MakeVisitor(ErrorKind.NotInDatabase, _seed, v => !v.PassMissing && v.Reason == ErrorKind.NotInDatabase);
                if (none == null) ck.Expect(false, "미등록 방문자 만듦");
                else
                {
                    _visitors[_vi] = none; ShowVisitor(); yield return Stand();
                    log.AppendLine($"  {Who(V)} 정답 {Name(V.Correct)} ({Fmt.ErrorText(V.Reason)})");
                    ck.Expect(V.Correct == Verdict.Kill, "정답 사살");
                    yield return ck.Shot("unreg_before");
                    int miss = _ledger.Mistakes;
                    yield return ClickOn(_denyBtn, "거부");
                    ck.Expect(_verdictBand.gameObject.activeInHierarchy && _verdictText.text == "경고 — 처리 거부" && _verdictWhy.text.Contains("주민등록 DB에 없는 사람") && _ledger.Mistakes == miss + 1,
                        $"오답 띠 \"{_verdictText.text}\" / \"{_verdictWhy.text}\" · 실수 {miss} → {_ledger.Mistakes}");
                    yield return ck.Shot("unreg_deny_band");
                    ck.Fonts("오답 띠", _verdictBand.transform);
                }
            }

            GameSettings.ClearKeys();
            log.AppendLine($"끝: 실패 {ck.Fails} · {MinPx}px 미만 글자 {ck.Below}");
            yield return EndCheck(dir, "c252check_log.txt", log, HasArg("-stay"));
        }
    }
}
