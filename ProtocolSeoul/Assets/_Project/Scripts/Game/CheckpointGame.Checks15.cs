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
    // 확인 실행 15: C262 스토리 대사 넘기기 · 작업창 어둡게 (-c262check <폴더>). 마우스 · 키보드는 게임 안에서 만들어 넣음
    //   people (스토리 인물 전원 · 선택지마다: 30초 대기 · 클릭 · Space · 누르고 있기 · ESC · 로그 · 선택지 · 판정 차례) · chain (연달아 오는 인물)
    //   state (저장 · 불러오기 · 메뉴 · 정산 · 엔딩 · 일반 방문자) · levels (어두운 정도 비교 사진)
    //   -scene 이름 으로 한 장면만, people은 -day N -pick K 로 한 사람만, -visitor K 는 그날 K번째 방문자가 그 스토리 인물일 때만
    public partial class CheckpointGame
    {
        IEnumerator C262CheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var ck = new CheckLog(dir);
            var log = ck.Log;
            ck.ShotStyle(wait: 0f, realtime: true, indent: "  ");
            string scene = ArgStr("-scene");
            int argDay = ArgInt("-day", 0), argPick = ArgInt("-pick", 0), argVisitor = ArgInt("-visitor", 0);
            bool On(string s) => scene == null || scene == s;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            var kb = InputSystem.AddDevice<Keyboard>("C262Keyboard");
            var mouse = InputSystem.AddDevice<Mouse>("C262Mouse");
            Vector2 mp = new(5, 5), away = new(5, 5);
            yield return null; yield return null;
            log.AppendLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] C262 확인 · seed {_seed} / 화면 {Screen.width}x{Screen.height} / 글자 기준 {MinPx}px / 소리 끔 {GameSettings.Mute} / 저절로 넘김 {_autoTalk}");
            log.AppendLine($"  값: 어두운 정도 {StoryDimAlpha} · 시간 {StoryDimTime} · 줄 막음 {TalkGap} · 끝 막음 {TalkEndGuard} · 선택지 막음 {ChoiceGuard} · 나가기 {PressLeaveDelay}");

            IEnumerator Real(float s) { yield return new WaitForSecondsRealtime(s); }
            IEnumerator Key1(Key k, float hold = 0f)
            {
                kb.MakeCurrent();
                InputSystem.QueueStateEvent(kb, new KeyboardState(k));
                yield return null; yield return null;
                if (hold > 0f) yield return Real(hold);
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
            IEnumerator ClickAt(Vector2 p, float hold = 0f)
            {
                yield return Move(p, false); yield return Move(p, true);
                if (hold > 0f) yield return Real(hold);
                yield return Move(p, false); yield return Move(away, false);
            }
            Vector2 Bubble() => Mid(_bubble.transform);
            int Lines() => _logContent.childCount;
            float A() => _dims[1].color.a;
            bool Dark() => _dimOn && Mathf.Approximately(A(), StoryDimAlpha) && Mathf.Approximately(_dims[0].color.a, A()) && _boxBtn.image.color.r < 0.7f;
            bool Bright() => !_dimOn && A() == 0f && !_dims[0].enabled && !_dims[1].enabled && (_boxClosed == null || _boxBtn.image.color == Color.white);
            string Dim() => $"어둡게 {_dimOn} · 진하기 {A():0.00}";

            // C269: 대화창(그림 · 이름표 · 대사)을 덮는 것이 없는지 (화면 px)
            bool Clear(RectTransform r) => !Scr(r).Overlaps(Scr((RectTransform)_bubble.transform)) && !Scr(r).Overlaps(Scr(_speaker.rectTransform));
            void BookClear() { foreach (var g in _logBook.GetComponentsInChildren<Graphic>()) if (!Clear(g.rectTransform)) ck.Expect(false, $"책 {g.name}이 대화창을 덮음 {R(Scr(g.rectTransform))}"); ck.Expect(Clear((RectTransform)_logBook.transform), $"대화 로그 책 {R(Scr((RectTransform)_logBook.transform))} · 대화창 {R(Scr((RectTransform)_bubble.transform))} 안 겹침"); }
            void LogClear() => ck.Expect(LogOpen && Clear(_logPanel), $"펼친 대화 로그 {R(Scr(_logPanel))} · 대화창 안 겹침");
            void ChoiceClear()
            {
                Canvas.ForceUpdateCanvases();
                var panel = (RectTransform)_choicePanel.transform; var pr = Scr(panel);
                ck.Expect(Clear(panel) && pr.xMin >= 0 && pr.yMin >= 0 && pr.xMax <= Screen.width && pr.yMax <= Screen.height, $"선택지 창 {R(pr)} · 대화창 · 이름표 안 겹침 · 화면 안");
                foreach (var t in panel.GetComponentsInChildren<Text>())
                {
                    // C303: 글자가 줄지 않았는지는 창 크기 배율을 곱한 원래 크기와 비교 (전에는 배율 1인 1920x1080에서만 맞았음)
                    var tr = Scr(t.rectTransform); float w = t.preferredWidth * t.transform.lossyScale.x;
                    ck.Expect(Px(t) == Mathf.RoundToInt(t.fontSize * t.transform.lossyScale.y) && Px(t) >= MinPx && w <= tr.width && t.cachedTextGenerator.characterCountVisible >= t.text.Length && tr.yMin >= pr.yMin && tr.yMax <= pr.yMax, $"선택지 글 {Px(t)}px · 폭 {w:0}/{tr.width:0} · 잘림 없음 \"{t.text}\"");
                }
            }

            // 넘기기 전 상태로 일차를 시작
            void Begin(int day, string jin, Week2State w2)
            {
                CloseOverlay(); StopTalk(); StopWalk();
                ChooseDay(day - 1);
                _jinChoice = jin;
                if (w2 != null) _w2 = w2.Clone();
                StartDay();
                StopTalk();
            }
            // si 바로 앞에 일반 방문자를 세워 처분 → 강제 진입으로 si가 들어옴
            IEnumerator Arrive(int si)
            {
                int before = si - 1;
                if (IsStory(_visitors[before])) { _vi = si; ShowVisitor(); yield break; }
                _vi = before; ShowVisitor();
                while (_entering) yield return null;
                yield return Real(StoryDimTime + 0.1f);
                ck.Expect(Bright() && _speaker.text == "", $"앞 일반 방문자: 밝음 ({Dim()}) · 이름표 비어 있음");
                Decide(V.Correct);
                for (float until = Time.time + 10f; _vi == before && Time.time < until;) { if (_dimOn) ck.Expect(false, "들어오기 전에 어두워짐"); yield return null; }
                ck.Expect(_vi == si, $"{Who(V)} 강제 진입");
            }

            var han = new Week2State { HanTrade = 1 };
            var hid = new Week2State { HanTrade = 1, ParkHide = 1 };
            var shown = new Week2State { HanTrade = 1, ParkHide = 0 };
            var people = new (int day, string story, string jin, Week2State w2, int pick, string kind)[]
            {
                (3, "kang", null, null, 0, "대사만"), (3, "jin", null, null, 0, "서류"),
                (4, VisitorGenerator.KangThanks, "거부", null, 0, "대사만"), (4, VisitorGenerator.KangForged, "통과", null, 0, "서류"),
                (6, Week2Story.Han6, null, new Week2State(), 1, "선택지"), (6, Week2Story.Han6, null, new Week2State(), 2, "선택지"),
                (7, Week2Story.Kim7, null, han, 1, "선택지"), (7, Week2Story.Kim7, null, han, 2, "선택지"), (7, Week2Story.Kim7, null, han, 3, "선택지"),
                (8, Week2Story.Park8, null, han, 1, "선택지"), (8, Week2Story.Park8, null, han, 2, "선택지"),
                (9, Week2Story.Han9, null, hid, 1, "선택지"), (9, Week2Story.Han9, null, hid, 2, "선택지"), (9, Week2Story.Han9, null, shown, 0, "대사만"),
                (10, Week2Story.Gov10, null, han, 0, "대사만"),
            };

            if (On("people"))
                foreach (var p in people)
                {
                    if (argDay > 0 && p.day != argDay || argPick > 0 && p.pick != argPick) continue;
                    Begin(p.day, p.jin, p.w2);
                    int si = _visitors.FindIndex(v => v.Story == p.story);
                    string tag = $"d{p.day}_{p.story}{(p.pick > 0 ? "_p" + p.pick : "")}";
                    if (argVisitor > 0 && argVisitor != si + 1) continue;
                    log.AppendLine($"── {tag} ({p.kind})");
                    if (si < 0) { ck.Expect(false, "스토리 인물 없음"); continue; }
                    int fails = ck.Fails;
                    yield return Arrive(si);

                    // 들어올 때
                    float t0 = Time.time, full = -1f;
                    bool enterDark = _dimOn && _entering;
                    while (_entering) { if (full < 0f && Dark()) { full = Time.time - t0; yield return ck.Shot(tag + "_1_enter"); } yield return null; }
                    ck.Expect(enterDark && full is > 0.3f and < 0.6f, $"들어오기 시작할 때 어두워짐: {full:0.00}초에 다 어두움");

                    var ev = IsWeek2(V) ? Week2Story.Get(V.Story, _w2) : null;
                    var want = new List<(bool player, string text)>();
                    if (ev != null) want.AddRange(ev.Lines);
                    else
                    {
                        want.Add((true, PlayerAsk)); want.Add((false, V.Line));
                        if (p.story == VisitorGenerator.KangThanks) { want.Add((true, VisitorGenerator.KangAskLine)); want.Add((false, VisitorGenerator.KangConfessLine)); }
                    }
                    string name = V.Pass.Name;
                    bool Shows(int i) => i < want.Count && Lines() == i + 1 && _talkWaiting && _speech.text == want[i].text && _speaker.text == (want[i].player ? "플레이어" : want[i].text.StartsWith("(") ? "(장면)" : name) && _inspectLine.text == TalkLockHint && !_inspect && Dark();
                    void Big() { Canvas.ForceUpdateCanvases(); int px = Px(_speech); if (px < MinPx) ck.Below++; ck.Expect(px >= MinPx, $"대사 글자 {px}px · \"{_speech.text}\""); } // 대사 줄마다 크기
                    string Now(int i) => $"{i + 1}번째 줄 [{_speaker.text}] \"{_speech.text}\"{(Shows(i) ? "" : $" ← 다름: 로그 {Lines()}줄 · 기다림 {_talkWaiting} · 안내 \"{_inspectLine.text}\" · 검사 {_inspect} · {Dim()}")}";
                    IEnumerator Wait30(int i)
                    {
                        Time.timeScale = 10f; float g = Time.time;
                        while (Time.time - g < 30f) yield return null;
                        Time.timeScale = 1f;
                        ck.Expect(Shows(i), $"게임 시간 30초 기다려도 그대로: {Now(i)}");
                    }

                    ck.Expect(Shows(0), Now(0)); Big(); BookClear();
                    yield return Wait30(0);
                    yield return ck.Shot(tag + (want[0].player ? "_2_player" : "_2_talk"));
                    ck.Fonts(tag + " 대사 중", _canvas);
                    // 넘어가지 않아야 하는 때: ESC 메뉴 · 설정 · 대화 로그 · 작업창 클릭
                    yield return Key1(Key.Escape);
                    ck.Expect(_pause != null, "ESC 메뉴 열림");
                    yield return Real(0.2f); yield return Key1(Key.Space); yield return ClickAt(Bubble()); TalkPress();
                    ShowSettings(); yield return null; yield return Key1(Key.Space); TalkPress(); yield return null;
                    ck.Expect(Lines() == 1 && _pause != null, "ESC 메뉴 · 설정이 떠 있는 동안 Space · 클릭 → 안 넘어감");
                    ShowPauseMain(); yield return Key1(Key.Escape);
                    ck.Expect(_pause == null && Shows(0), "ESC 메뉴 닫음 → 같은 줄");
                    yield return Key1(Key.Tab);
                    yield return Key1(Key.Space); yield return ClickAt(Bubble());
                    ck.Expect(LogOpen && Lines() == 1 && _inspectLine.text == TalkLogHint, $"대화 로그가 열린 동안 안 넘어감 · 안내 \"{_inspectLine.text}\"");
                    LogClear();
                    if (p.pick <= 1) yield return ck.Shot(tag + "_2_log");
                    yield return Key1(Key.Tab);
                    yield return ClickAt(Mid(_denyBtn)); yield return ClickAt(Mid(_inspectBtn)); yield return ClickAt(Mid(_termTabs[1]));
                    if (_smallDocs.Count > 0) yield return ClickAt(Mid(_smallDocs[0]));
                    if (_boxArea.gameObject.activeSelf) yield return ClickAt(Mid(_boxBtn));
                    ck.Expect(Shows(0) && !DocOpen && !ToolBoxOpen && _ledger.Entries.Count == 1, "작업창(판정 · 검사 · 탭 · 서류 · 상자) 클릭 → 반응 없음");

                    // 줄 넘기기: Space · 클릭 · 누르고 있는 Space · 누르고 있는 클릭 · 두 번 빠르게를 돌아가며
                    int step = 0;
                    IEnumerator Advance(int from, bool last)
                    {
                        yield return Real(TalkGap + 0.05f);
                        int n = Lines();
                        string how;
                        switch (step++ % 5)
                        {
                            case 0: how = "Space 1번"; yield return Key1(Key.Space); break;
                            case 1: how = "클릭 1번"; yield return ClickAt(Bubble()); break;
                            case 2: how = "Space 1초 누르고 있기"; yield return Key1(Key.Space, 1f); break;
                            case 3: how = "마우스 1초 누르고 있기"; yield return ClickAt(Bubble(), 1f); break;
                            default: how = "Space 연달아 2번"; yield return Key1(Key.Space); yield return Key1(Key.Space); break;
                        }
                        if (!last) { ck.Expect(Lines() == n + 1 && Shows(from + 1), $"{how} → 한 줄: {Now(from + 1)}"); Big(); }
                        else log.AppendLine($"  마지막 줄에서 {how}");
                    }
                    int at = 0;
                    for (; at < want.Count - 1; at++)
                    {
                        yield return Advance(at, false);
                        if (at == 0) yield return ck.Shot(tag + "_3_talk");
                    }

                    var expect = _w2.Clone();
                    if (ev != null && ev.Choices.Length > 0)
                    {
                        yield return Advance(at, true);
                        ck.Expect(ChoiceOpen && !_talkWaiting && Dark(), $"마지막 줄 뒤 선택지 {ev.Choices.Length}개 · {Dim()}");
                        int n = Lines();
                        yield return Key1(Key.Space); yield return Key1(Key.Space, 0.5f); TalkPress();
                        yield return ClickAt(Mid(_speech) - new Vector2(0f, 40f)); // 선택지 창 아래로 보이는 대화창
                        Time.timeScale = 10f; float g = Time.time; while (Time.time - g < 30f) yield return null; Time.timeScale = 1f;
                        ck.Expect(ChoiceOpen && _choicePick < 0 && Lines() == n && !_inspect, "선택지에서 Space · 대화창 클릭 · 30초 → 그대로");
                        yield return ck.Shot(tag + "_4_choice");
                        ck.Fonts(tag + " 선택지", _canvas);
                        ChoiceClear(); BookClear();
                        yield return Key1(Key.Tab); LogClear(); // C269: 대사가 쌓인 로그를 선택지 위에 폄
                        yield return ck.Shot(tag + "_4_choice_log");
                        yield return Key1(Key.Tab); ck.Expect(!LogOpen && ChoiceOpen && _choicePick < 0, "로그 닫음 → 선택지 그대로");
                        want.Add((true, ev.Says[p.pick - 1])); want.AddRange(ev.Replies[p.pick - 1]);
                        Week2Story.Apply(p.story, p.pick - 1, expect);
                        yield return ClickAt(Mid(FindButton(_choicePanel.transform, $"Choice{p.pick}")));
                        at++;
                        ck.Expect(!ChoiceOpen && Shows(at), $"{p.pick}번 클릭 → {Now(at)}"); Big();
                        for (; at < want.Count - 1; at++) yield return Advance(at, false);
                    }
                    else if (ev != null) Week2Story.Apply(p.story, -1, expect);
                    yield return Wait30(at); // 마지막 줄도 눌러야 끝남
                    ck.Expect(!_leaving && _vi == si, "마지막 줄: 누르기 전에는 안 나감 · 판정 차례 아님");
                    step = 0; // 마지막 줄은 Space로
                    yield return Advance(at, true);
                    if (p.kind == "서류")
                    {
                        ck.Expect(!_talking && !_dimOn && !_inspect && _passBtn.interactable && _denyBtn.interactable && !_killBtn.interactable && _inspectLine.text == "", $"마지막 Space → 판정 차례 (통과 · 거부만) · 검사 모드 꺼짐 · {Dim()}");
                        yield return Key1(Key.Space);
                        ck.Expect(!_inspect, "바로 한 번 더 누른 Space → 검사 모드 안 켜짐");
                        yield return Real(StoryDimTime + 0.1f);
                        ck.Expect(Bright(), $"판정 차례에 밝아짐 ({Dim()})");
                        yield return ck.Shot(tag + "_5_judge");
                        ck.Fonts(tag + " 판정 차례", _canvas);
                        yield return Key1(Key.Space); ck.Expect(_inspect, "그 뒤 Space → 검사 모드 켜짐 (전과 같음)");
                        yield return Key1(Key.Space); ck.Expect(!_inspect, "Space → 꺼짐");
                        yield return ClickAt(Mid(_smallDocs[0])); yield return Real(ZoomTime + 0.2f);
                        ck.Expect(DocOpen, "서류 펼쳐짐"); CloseDoc();
                        yield return ClickAt(Mid(_denyBtn));
                        ck.Expect(_decided, "거부 눌림");
                    }
                    else
                    {
                        ck.Expect(_leaving && _talking && !_inspect, "마지막 Space → 나가기 시작 · 검사 모드 꺼짐");
                        yield return Key1(Key.Space);
                        while (_dimOn && _vi == si) yield return null;
                        float off = Time.time;
                        yield return Real(StoryDimTime + 0.1f);
                        ck.Expect(Bright() && _leaving && _vi == si, $"나가는 동안 밝아짐 ({Dim()})");
                        yield return ck.Shot(tag + "_5_leave");
                        while (_leaving) yield return null;
                        yield return null;
                        ck.Expect(_nextBtn.gameObject.activeSelf && !_talking && !_inspect, "나간 뒤 다음 방문자 버튼");
                        ck.Expect(_w2.ToString() == expect.ToString(), $"선택 결과 {_w2}");
                    }
                    log.AppendLine($"  이 인물 실패 {ck.Fails - fails}");
                }

            if (On("chain"))
            {
                log.AppendLine("── 스토리 인물이 연달아 옴");
                foreach (var second in new[] { "jin", "kang" })
                {
                    Begin(3, null, null);
                    int a = _visitors.FindIndex(v => v.Story == "kang");
                    var b = _visitors.First(v => v.Story == "jin"); _visitors.Remove(b);
                    _visitors.Insert(a + 1, second == "jin" ? b : _visitors[a]);
                    yield return Arrive(a);
                    yield return Real(StoryDimTime + 0.2f);
                    int k = 0;
                    while (!_leaving) { yield return Real(TalkGap + 0.05f); yield return Key1(Key.Space); if (++k > 20) break; }
                    float min = 1f; bool insp = false; bool shot = false;
                    for (float until = Time.time + 10f; _vi == a && Time.time < until;)
                    {
                        min = Mathf.Min(min, A());
                        if (!_talking && !shot) { shot = true; yield return Key1(Key.Space); insp |= _inspect; yield return ClickAt(Mid(_boxBtn)); yield return ck.Shot($"chain_{second}_between"); }
                        yield return null;
                    }
                    for (float g = Time.time; Time.time - g < 1f;) { min = Mathf.Min(min, A()); yield return null; }
                    ck.Expect(_vi == a + 1 && _talking && Mathf.Approximately(min, StoryDimAlpha) && !insp, $"대사만 → {second}: 사이에 가장 밝을 때도 진하기 {min:0.00} (깜빡임 없음) · Space로 검사 모드 안 켜짐");
                    StopTalk();
                }
            }

            if (On("state"))
            {
                log.AppendLine("── 저장 · 불러오기 · 메뉴 · 하루 끝 · 엔딩");
                IEnumerator Talking(int day, string story, string jin, Week2State w2)
                {
                    Begin(day, jin, w2);
                    int si = _visitors.FindIndex(v => v.Story == story);
                    yield return Arrive(si);
                    yield return Real(StoryDimTime + 0.2f);
                    ck.Expect(Dark() && _talkWaiting, $"{Who(V)} 대사 중 어두움");
                }
                // 대사 중 저장 → 다음 줄까지 → 불러오기: 그 인물 처음부터, 어두움
                yield return Talking(7, Week2Story.Kim7, null, han);
                _lastSave = Snapshot(true);
                string first = _speech.text; int vi = _vi;
                yield return Key1(Key.Escape);
                ck.Expect(ManualSave(1) != null, "대사 중 칸 1에 저장");
                yield return Key1(Key.Escape);
                yield return Key1(Key.Space);
                ck.Expect(Lines() == 2, "한 줄 넘김");
                LoadFromSlot(LoadSlot(1)); yield return null;
                ck.Expect(_vi == vi && Lines() == 1 && _speech.text == first && _talkWaiting && _dimOn, "불러오기 → 그 인물 첫 줄부터 · 어두움");
                yield return Real(2.5f);
                ck.Expect(Dark() && Lines() == 1, $"불러온 뒤 그대로 어두움 ({Dim()})");
                yield return ck.Shot("state_loaded_story");
                yield return Key1(Key.Space); ck.Expect(Lines() == 2, "불러온 뒤 Space → 한 줄");
                // 일반 방문자 저장을 대사 중에 불러옴 → 밝음
                int one = _visitors.FindIndex(v => !IsStory(v));
                int back = _vi; _vi = one; var plain = Snapshot(true); _vi = back;
                LoadFromSlot(plain); yield return Real(StoryDimTime + 0.2f);
                ck.Expect(!IsStory(V) && Bright() && _speaker.text == "" && _inspectLine.text == "", $"대사 중 일반 방문자 저장을 불러옴 → 밝음 ({Dim()})");
                while (_entering) yield return null;
                yield return ck.Shot("state_loaded_normal");
                // 일반 방문자: 말풍선은 전처럼 시간이 지나 사라짐 · Space는 검사 모드
                float hold = SpeechHold(V.Line), s0 = Time.time;
                while (_bubble.activeSelf && Time.time - s0 < 10f) yield return null;
                ck.Expect(Mathf.Abs(Time.time - s0 - hold) < 0.6f, $"일반 방문자 말풍선 {Time.time - s0:0.0}초 뒤 사라짐 (설정값 {hold:0.0}초)");
                yield return Key1(Key.Space); ck.Expect(_inspect, "일반 방문자 Space → 검사 모드"); yield return Key1(Key.Space);
                // 처음으로 → 새 일차
                yield return Talking(10, Week2Story.Gov10, null, han);
                GoHome(); yield return Real(StoryDimTime + 0.2f);
                ck.Expect(Bright() && _inMenu && !_talking, $"처음으로 → 밝음 ({Dim()})");
                yield return ck.Shot("state_menu");
                yield return Key1(Key.Space); ck.Expect(!_inspect && !_talking, "메뉴에서 Space → 아무 일 없음");
                // 하루 끝: 마지막 방문자가 스토리 인물
                yield return Talking(10, Week2Story.Gov10, null, han);
                _visitors.RemoveRange(_vi + 1, _visitors.Count - _vi - 1);
                for (int k = 0; k < 20 && !_leaving; k++) { yield return Real(TalkGap + 0.05f); yield return Key1(Key.Space); }
                while (_leaving) yield return null;
                yield return Key1(Key.Enter);
                yield return Real(0.2f);
                ck.Expect(_overlay != null && Bright(), $"하루 끝 정산 → 밝음 ({Dim()})");
                yield return ck.Shot("state_settlement");
                // 강00의 자살 장면 · 자폭 엔딩
                foreach (var v in new[] { Verdict.Deny, Verdict.Pass })
                {
                    yield return Talking(4, VisitorGenerator.KangForged, "통과", null);
                    if (v == Verdict.Pass) _visitors.RemoveRange(_vi + 1, _visitors.Count - _vi - 1);
                    for (int k = 0; k < 20 && _talking; k++) { yield return Real(TalkGap + 0.05f); yield return Key1(Key.Space); }
                    Decide(v);
                    while (_leaving) yield return null;
                    yield return Key1(Key.Enter); yield return Real(0.2f);
                    if (v == Verdict.Pass) { var b = FindButton(_overlay, "Next"); ck.Expect(b != null, "정산"); b?.onClick.Invoke(); yield return null; }
                    yield return Real(StoryDimTime);
                    ck.Expect(_overlay != null && Bright() && (v == Verdict.Deny ? _suicideShown : _bombShown), $"{(v == Verdict.Deny ? "강00의 자살 장면" : "자폭 엔딩")} → 밝음 ({Dim()})");
                    yield return ck.Shot(v == Verdict.Deny ? "state_suicide" : "state_ending");
                }
            }

            if (On("levels"))
            {
                log.AppendLine("── 어두운 정도 비교");
                float keep = StoryDimAlpha;
                foreach (var (day, story, jin, w2) in new[] { (4, VisitorGenerator.KangForged, "통과", (Week2State)null), (10, Week2Story.Gov10, null, han) })
                {
                    Begin(day, jin, w2);
                    _vi = _visitors.FindIndex(v => v.Story == story); ShowVisitor();
                    while (_entering) yield return null;
                    foreach (float a in new[] { 0.7f, 0.85f, 0.93f })
                    {
                        StoryDimAlpha = a; PaintDim();
                        yield return ck.Shot($"level_d{day}_{a * 100:0}");
                    }
                    StoryDimAlpha = keep; PaintDim();
                }
                StopTalk();
            }

            log.AppendLine($"끝: 실패 {ck.Fails} · {MinPx}px 미만 글자 {ck.Below}");
            yield return EndCheck(dir, "c262check_log.txt", log);
        }
    }
}
