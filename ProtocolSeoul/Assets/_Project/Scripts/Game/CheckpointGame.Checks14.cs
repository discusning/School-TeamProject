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
    // 확인 실행 14: C260 온도계 재는 움직임 (-c260check <폴더>). 마우스 · 키보드는 게임 안에서 만들어 넣음
    //   motion (결과 3색 × 방문자: 상자 닫힘 → 이마 옆 → 숫자 → 사라짐 → 다시 열면 결과) · blocked (범위 밖 · 이미 씀)
    //   break (재는 중 판정 · 서류 · 검사 모드 · 로그 · 상자 · ESC · 방문자 바뀜 · 하루 끝 · 메뉴) · faces (초상 30장 × 원래 · 반전 이마 자리)
    //   bubble (C266: 말풍선이 떠 있을 때 나오는 중 · 돌아가는 중 글자 가림) · digits (C266: 색 3종 × 숫자 20가지가 색 화면 안인지)
    //   -scene 이름 으로 한 장면만, -day N (8~10), -visitor K 로 그날 K번째 방문자 그대로 (온도계를 못 쓰는 사람이면 기록만)
    public partial class CheckpointGame
    {
        IEnumerator C260CheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var ck = new CheckLog(dir);
            var log = ck.Log;
            ck.ShotStyle(wait: 0f, realtime: true, indent: "  ");
            string scene = ArgStr("-scene");
            int day = Mathf.Clamp(ArgInt("-day", 8), 1, _days.Count), argVisitor = ArgInt("-visitor", 0);
            bool On(string s) => scene == null || scene == s;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            var kb = InputSystem.AddDevice<Keyboard>("C260Keyboard");
            var mouse = InputSystem.AddDevice<Mouse>("C260Mouse");
            Vector2 mp = new(5, 5), away = new(5, 5);
            yield return null; yield return null;
            log.AppendLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] C260 확인 · seed {_seed} / 화면 {Screen.width}x{Screen.height} / 글자 기준 {MinPx}px / 소리 끔 {GameSettings.Mute}");
            log.AppendLine($"  시간 값: 이동 {ThermoGoTime} · 재기 {ThermoHoldTime} · 숫자 {ThermoShowTime} · 돌아감 {ThermoBackTime} = {ThermoGoTime + ThermoHoldTime + ThermoShowTime + ThermoBackTime:0.00}초");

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
            IEnumerator ClickAt(Vector2 p) { yield return Move(p, false); yield return Move(p, true); yield return Move(p, false); yield return Move(away, false); }
            // 상자 안 온도계 그림 위 (그림 px 270, 440)
            Vector2 InBox() { Canvas.ForceUpdateCanvases(); Rect a = Scr((RectTransform)_thermoHot.transform.parent); return new Vector2(a.xMin + a.width * 270f / 862f, a.yMax - a.height * 440f / 832f); }
            IEnumerator Stand() { while (_entering || _dropCo != null) yield return null; yield return null; }
            // N일차에 들어가 방문자 v를 세움 (null이면 -visitor 또는 첫 일반 방문자 그대로)
            IEnumerator Put(Func<Visitor> make)
            {
                Enter(day); StopTalk();
                int k = argVisitor >= 1 && argVisitor <= _visitors.Count && !IsStory(_visitors[argVisitor - 1]) ? argVisitor - 1 : _visitors.FindIndex(v => !IsStory(v));
                var nv = argVisitor >= 1 ? null : make?.Invoke();
                if (nv != null) _visitors[k] = nv;
                _vi = k; ShowVisitor(); StopTalk();
                yield return Stand();
                log.AppendLine($"  {Day.DayLabel} {_vi + 1}번째 {Who(V)} · 초상 p{V.Face.Portrait:00} 반전 {FaceView.LastTopScale.x < 0f} · 소견서 {(V.Cert != null ? Fmt.Temp(V.Cert.TempX10) : "없음")} · 다시 잰 체온 {Fmt.Temp(V.BodyTempX10)}");
            }
            Visitor Fever(int kind, int portrait, bool mirror = false)
            {
                var v = MakeVisitor(ErrorKind.TempFever, _seed + 31 * kind + portrait, x => x.Cert != null && !x.PassMissing && Rules.ThermometerUsable(x, Day)
                    && (kind == 0 ? Rules.TempNormal(x.BodyTempX10) : kind == 1 ? x.BodyTempX10 == x.Cert.TempX10 : x.BodyTempX10 >= Week2Temp.KillFrom), seeds: 200);
                if (v != null && portrait > 0) { var f = Rules.Normal(v.Face); f.Portrait = portrait; if (mirror) f.EyeOffset = 1; v.Face = f; }
                return v;
            }
            bool Groups(bool on) => _talkGroups.All(g => g.blocksRaycasts == on);
            bool Clean() => !Measuring && !_thermoHand.gameObject.activeInHierarchy && Groups(true);
            // 온도계가 머리 옆: 측정구 끝이 머리 옆선 왼쪽 0~20px, 이마 높이 (머리 끝 ~ 눈 위), 화면 밖으로 안 나감
            void AtForehead(string who)
            {
                Canvas.ForceUpdateCanvases();
                Rect h = Scr(_thermoHand), face = Scr(FaceView.LastTopImage.rectTransform), npc = Scr((RectTransform)_npc);
                if (face.width < 0f) face = Rect.MinMaxRect(face.xMax, face.yMin, face.xMin, face.yMax); // 좌우 반전
                var (l, r, row) = FaceView.HeadSide(V.Face.Portrait);
                var rows = FaceView.RowsOf(V.Face.Portrait);
                float side = face.xMin + face.width * (FaceView.LastTopScale.x < 0f ? 1f - r : l), y = _thermoHand.position.y;
                float top = face.yMax - face.height * rows.Top, chin = face.yMax - face.height * rows.Chin, at = (top - y) / (top - chin);
                ck.Expect(h.xMax <= side && side - h.xMax < 20f && at > 0.2f && at < 0.5f && h.xMin >= npc.xMin, $"{who} 이마 옆: 측정구 끝 x {h.xMax:0} (머리 옆선 {side:0}) · 머리 끝~턱 {at * 100:0}% 높이 · 온도계 {R(h)}");
            }

            // C266: 화면 픽셀. what을 켠 화면과 끈 화면을 견주어 area 안에서 달라진 픽셀 = what이 그린 자리 (시간을 멈춘 채 부름)
            var shotOn = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            var shotOff = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            var drawn = new List<Vector2Int>();
            IEnumerator Diff(Action<bool> show, Rect area)
            {
                foreach (bool on in new[] { true, false })
                {
                    show(on);
                    yield return null; yield return new WaitForEndOfFrame();
                    (on ? shotOn : shotOff).ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0);
                }
                show(true);
                drawn.Clear();
                for (int y = Mathf.FloorToInt(area.yMin); y <= area.yMax; y++)
                    for (int x = Mathf.FloorToInt(area.xMin); x <= area.xMax; x++)
                    {
                        Color a = shotOn.GetPixel(x, y), b = shotOff.GetPixel(x, y);
                        if (Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) > 0.03f) drawn.Add(new(x, y));
                    }
                yield return null;
            }
            // 숫자 픽셀이 모두 색 화면 안인지: 숫자를 끈 화면에서 그 줄의 색 칠해진 왼쪽 끝 ~ 오른쪽 끝 사이
            IEnumerator InScreen(Text lcd, string where)
            {
                Canvas.ForceUpdateCanvases();
                Rect r = Scr((RectTransform)lcd.transform.parent), box = Rect.MinMaxRect(r.xMin + r.width * 0.12f, r.yMax - r.height * 0.32f, r.xMin + r.width * 0.46f, r.yMax - r.height * 0.09f);
                yield return Diff(on => lcd.enabled = on, box);
                int bad = 0, slack = int.MaxValue;
                foreach (var row in drawn.GroupBy(p => p.y))
                {
                    int l = int.MaxValue, h = -1;
                    for (int x = Mathf.FloorToInt(box.xMin); x <= box.xMax; x++)
                    {
                        Color c = shotOff.GetPixel(x, row.Key);
                        if (c.maxColorComponent > 0.45f && c.maxColorComponent - Mathf.Min(c.r, Mathf.Min(c.g, c.b)) > 0.176f) { l = Mathf.Min(l, x); h = Mathf.Max(h, x); }
                    }
                    bad += row.Count(p => p.x < l || p.x > h);
                    if (h >= 0) slack = Mathf.Min(slack, Mathf.Min(row.Min(p => p.x) - l, h - row.Max(p => p.x)));
                }
                ck.Expect(drawn.Count > 50 && bad == 0, $"{where} 숫자 {lcd.text} ({lcd.fontSize}px): 숫자 픽셀 {drawn.Count} · 색 화면 밖 {bad} · 좌우 남는 폭 최소 {slack}px");
            }

            if (On("motion"))
            {
                var cases = new[] { (0, "정상", "thermo_normal", 1, false), (1, "그대로", "thermo_high", 21, false), (2, "40.0 이상", "thermo_fever", 9, true), (1, "그대로", "thermo_high", 18, false), (0, "정상", "thermo_normal", 11, true) };
                foreach (var (kind, tag, art, portrait, mirror) in cases)
                {
                    log.AppendLine($"── 재는 움직임 ({tag})");
                    yield return Put(() => Fever(kind, portrait, mirror));
                    if (!Day.Thermometer || !Rules.ThermometerUsable(V, Day)) { log.AppendLine("  이 방문자 · 일차는 온도계를 못 씀"); break; }
                    string n = $"p{V.Face.Portrait:00}_{V.BodyTempX10}";
                    int fails = ck.Fails;
                    // 1차: 시간 · 상태를 프레임마다 기록 (사진 없음)
                    yield return ClickAt(Mid(_boxBtn));
                    ck.Expect(ToolBoxOpen, "상자 열림");
                    yield return ck.Shot(n + "_1_open");
                    int bubbles = _logContent.childCount;
                    _soundRec = new();
                    yield return Move(InBox(), false); yield return Move(InBox(), true);
                    InputSystem.QueueStateEvent(mouse, new MouseState { position = mp });
                    while (!Measuring) yield return null;
                    float t0 = Time.time, tNum = -1f, tStop = -1f, tBack = -1f;
                    ck.Expect(!ToolBoxOpen && _boxBtn.image.sprite == _boxClosed && _thermoHand.gameObject.activeInHierarchy, "누른 순간 상자 닫힘 · 온도계 나옴");
                    bool early = false, lockOk = true, leak = false;
                    Vector3 last = _thermoHand.position, numAt = default;
                    while (Measuring)
                    {
                        bool number = _thermoHandLcd.text != "", off = _thermoHandOff.gameObject.activeSelf;
                        if (number && tNum < 0f) { tNum = Time.time; numAt = _thermoHand.position; }
                        bool still = (_thermoHand.position - last).sqrMagnitude < 0.0001f;
                        if (still && tStop < 0f && Time.time > t0 + 0.3f) tStop = Time.time;
                        if (!still && tNum > 0f && tBack < 0f) tBack = Time.time;
                        if (tNum < 0f && (!off || _thermoHandPic.sprite != Ui.Art("thermo_normal"))) leak = true;
                        if (tNum < 0f && (_inspectLine.text != "" || _logContent.childCount != bubbles || _thermoText.text != "" || _soundRec.Count > 0)) early = true;
                        if (!Groups(false) || ToolBoxOpen) lockOk = false;
                        last = _thermoHand.position;
                        yield return null;
                    }
                    float end = Time.time;
                    yield return Move(away, false);
                    ck.Expect(tStop > 0f && tNum > tStop, $"숫자는 멈춘 뒤에만: 멈춤 {tStop - t0:0.00}초 · 숫자 {tNum - t0:0.00}초");
                    ck.Expect(tNum - t0 is > 1f and < 1.4f && tBack - tNum is > 1f and < 1.4f && end - t0 <= 3f, $"시간: 누름 → 숫자 {tNum - t0:0.00}초 · 숫자 보임 {tBack - tNum:0.00}초 · 전체 {end - t0:0.00}초");
                    ck.Expect(!leak, "숫자 전에 화면 색이 보이지 않음");
                    ck.Expect(!early, "결과 글 · 대화 로그 · 소리는 숫자가 나온 뒤");
                    ck.Expect(lockOk, "재는 동안 상자 닫힘 · 서류 · 단말기 · 판정 칸 클릭 막음");
                    ck.Expect(_inspectLine.text.Contains(ThermoNumber) && _logContent.childCount == bubbles + 1 && _soundRec.Count(s => s.name == "Tick") == 1, $"결과: 안내 줄 \"{_inspectLine.text}\" · 로그 +{_logContent.childCount - bubbles} · 소리 {_soundRec.Count}");
                    _soundRec = null;
                    ck.Expect(Clean(), "끝난 뒤 온도계 사라짐 · 잠금 풀림");
                    yield return ck.Shot(n + "_5_after");
                    yield return ClickAt(Mid(_boxBtn));
                    ck.Expect(ToolBoxOpen && _thermoPic.gameObject.activeInHierarchy && _thermoPic.sprite.texture.name == art && _thermoLcd.text == ThermoNumber && _thermoText.text.Contains(tag), $"다시 연 상자: 그림 {_thermoPic.sprite.texture.name} · 숫자 {_thermoLcd.text} · 글 \"{_thermoText.text}\"");
                    yield return ck.Shot(n + "_6_reopen");
                    ck.Fonts("다시 연 상자", _toolBox);
                    Time.timeScale = 0f; yield return InScreen(_thermoLcd, "다시 연 상자"); Time.timeScale = 1f;

                    // 2차: 같은 방문자를 다시 세워 사진 (시간을 멈추고 찍음)
                    ShowVisitor(); StopTalk(); yield return Stand();
                    OpenToolBox(); yield return null;
                    UseThermometer();
                    foreach (var (name, at) in new[] { ("2_out", 0.32f), ("3_measure", ThermoGoTime + 0.3f), ("4_result", ThermoGoTime + ThermoHoldTime + 0.4f) })
                    {
                        while (Measuring && Time.time - _thermoT0 < at) yield return null;
                        Time.timeScale = 0f;
                        yield return null;
                        if (name != "2_out") AtForehead(name);
                        if (name == "4_result")
                        {
                            ck.Expect(_thermoHandPic.sprite.texture.name == art && !_thermoHandOff.gameObject.activeSelf && _thermoHandLcd.text == ThermoNumber, $"결과 화면: {_thermoHandPic.sprite.texture.name} · {_thermoHandLcd.text}");
                            Rect ink = InkRect(_thermoHandLcd), box = Scr(_thermoHandLcd.rectTransform);
                            ck.Expect(Inside(ink, box, 1f), $"숫자가 온도계 화면 안: 글자 {R(ink)} · 화면 {R(box)}");
                            ck.Fonts("재는 온도계 · 안내 줄", _thermoHand, _inspectLine.transform);
                            yield return InScreen(_thermoHandLcd, "재는 온도계");
                        }
                        yield return ck.Shot($"{n}_{name}");
                        yield return null;
                        Time.timeScale = 1f;
                    }
                    yield return ThermoDone();
                    log.AppendLine($"  이 장면 실패 {ck.Fails - fails}");
                    if (argVisitor >= 1) break;
                }
            }

            if (On("blocked"))
            {
                log.AppendLine("── 못 쓰는 경우");
                yield return Put(() => MakeVisitor(ErrorKind.None, _seed + 5, v => !v.PassMissing && v.Cert != null && !Rules.Fever(v.Cert.TempX10)));
                OpenToolBox(); yield return null;
                yield return ClickAt(InBox());
                if (Rules.ThermometerUsable(V, Day)) { log.AppendLine("  이 방문자는 온도계를 쓸 수 있음"); yield return ThermoDone(); }
                else ck.Expect(Clean() && ToolBoxOpen && !_thermoUsed && _inspectLine.text.StartsWith(ThermoRangeMsg), $"범위 밖: 안내 \"{_inspectLine.text}\" · 상자 열린 채 {ToolBoxOpen} · 움직임 없음");
                yield return ck.Shot("blocked_range");
                yield return Put(() => Fever(0, 1));
                OpenToolBox(); UseThermometer(); yield return ThermoDone();
                OpenToolBox(); yield return null;
                yield return ClickAt(InBox());
                ck.Expect(Clean() && ToolBoxOpen && !_thermoBtn.interactable, "이미 씀 (마우스): 눌리지 않음 · 상자 열린 채 · 움직임 없음");
                UseThermometer(); yield return null;
                ck.Expect(Clean() && ToolBoxOpen && _inspectLine.text == ThermoOnceMsg, $"이미 씀: 안내 \"{_inspectLine.text}\" · 상자 열린 채 {ToolBoxOpen}");
                yield return ck.Shot("blocked_used");
                CloseToolBox();
            }

            if (On("break"))
            {
                log.AppendLine("── 재는 중 다른 조작");
                IEnumerator Begin(float wait)
                {
                    yield return Put(() => Fever(1, 21));
                    OpenToolBox(); yield return null;
                    UseThermometer();
                    yield return new WaitForSeconds(wait);
                }
                yield return Begin(0.1f);
                yield return ClickAt(Mid(_denyBtn));
                Decide(Verdict.Deny);
                ck.Expect(Measuring && !_decided && _ledger.Entries.Count == 0, "판정 버튼 · 판정 → 안 됨");
                yield return ClickAt(Mid(_smallDocs[0]));
                ck.Expect(Measuring && !DocOpen, "서류 누름 → 안 펼침");
                yield return PressKey(Key.Space);
                ck.Expect(Measuring && !_inspect, "Space → 검사 모드 안 켜짐");
                yield return PressKey(Key.Tab);
                ck.Expect(Measuring && !LogOpen, "Tab → 대화 로그 안 열림");
                yield return ClickAt(Mid(_boxBtn));
                ck.Expect(Measuring && !ToolBoxOpen, "상자 누름 → 안 열림");
                UseStethoscope();
                ck.Expect(Measuring && _stethoText.text == "", "청진기 → 안 됨");
                yield return ThermoDone();
                ck.Expect(Clean() && _thermoText.text != "" && _logContent.childCount == 3, $"그 뒤 결과는 한 번 그대로 나옴 \"{_thermoText.text}\"");
                yield return ClickAt(Mid(_smallDocs[0])); yield return new WaitForSeconds(ZoomTime + 0.1f);
                ck.Expect(DocOpen, "끝난 뒤 서류 펼침"); CloseDoc();
                yield return PressKey(Key.Space); ck.Expect(_inspect, "끝난 뒤 검사 모드 켜짐"); SetInspect(false);
                yield return ClickAt(Mid(_denyBtn)); ck.Expect(_decided && _ledger.Entries.Count == 1, "끝난 뒤 거부 버튼 눌림");

                // ESC 메뉴: 멈췄다가 이어짐 · 처음으로
                yield return Begin(0.8f);
                yield return PressKey(Key.Escape);
                Vector3 p0 = _thermoHand.position;
                yield return new WaitForSecondsRealtime(1.5f);
                ck.Expect(_pause != null && Measuring && _thermoHand.position == p0 && _thermoHandLcd.text == "", "ESC 메뉴 → 재는 움직임도 멈춤");
                yield return ck.Shot("break_esc");
                yield return PressKey(Key.Escape);
                yield return ThermoDone();
                ck.Expect(_pause == null && Clean() && _thermoText.text != "", "ESC 메뉴 닫음 → 이어서 잼");
                yield return Begin(0.8f);
                yield return PressKey(Key.Escape);
                GoHome(); yield return null;
                ck.Expect(Clean() && _inMenu, "처음으로 → 온도계 없음"); yield return ck.Shot("break_menu");
                yield return new WaitForSeconds(2.5f);
                ck.Expect(Clean() && _thermoText.text == "", "그 뒤에도 결과가 늦게 나오지 않음");

                foreach (float at in new[] { 0.3f, 0.9f, 1.6f, 2.6f }) // 나오는 중 · 재는 중 · 결과 · 돌아가는 중
                {
                    yield return Begin(at);
                    _vi = _visitors.FindIndex(_vi + 1, v => !IsStory(v)); ShowVisitor(); yield return null;
                    ck.Expect(Clean() && !_thermoUsed && _thermoText.text == "", $"{at}초에 방문자 바뀜 → 온도계 없음 · 새 방문자는 안 쓴 상태");
                    yield return new WaitForSeconds(1.5f);
                    ck.Expect(_thermoText.text == "" && _logContent.childCount == 2, "새 방문자에게 앞사람 결과가 안 나옴");
                    yield return Begin(at);
                    ShowSettlement(); yield return null;
                    ck.Expect(Clean() && _overlay != null, $"{at}초에 하루 끝 (정산) → 온도계 없음");
                    if (at == 0.9f) yield return ck.Shot("break_settlement");
                }

                // 걸어 들어오는 중에 누름 → 선 뒤에 숫자
                yield return Put(() => Fever(0, 1));
                ShowVisitor(); yield return null;
                OpenToolBox(); UseThermometer();
                bool bad = false;
                while (Measuring) { if (_entering && _thermoHandLcd.text != "") bad = true; yield return null; }
                ck.Expect(!bad && Clean() && _thermoText.text != "", "걸어 들어오는 중에 누름 → 방문자가 선 뒤에 숫자");
                StopTalk();
            }

            if (On("faces"))
            {
                log.AppendLine("── 초상마다 이마 자리");
                foreach (bool mirror in new[] { false, true })
                    for (int p = 1; p <= 30; p++)
                    {
                        if (FaceView.Portrait(p) == null) continue;
                        Enter(day); StopTalk();
                        int k = _visitors.FindIndex(v => !IsStory(v));
                        _visitors[k] = Fever(1, p, mirror) ?? _visitors[k];
                        _vi = k; ShowVisitor(); StopTalk(); StopWalk();
                        FaceView.LastTop.anchoredPosition = Vector2.zero; FaceView.LastTopImage.color = Color.white; VisitorWalk.Mirror(FaceView.LastTopImage, false);
                        yield return null;
                        UseThermometer();
                        while (Measuring && _thermoHandLcd.text == "") yield return null;
                        yield return null;
                        AtForehead($"p{p:00}{(mirror ? " 반전" : "")}");
                        yield return ck.Shot($"face_{(mirror ? "m" : "n")}{p:00}");
                        StopThermo();
                    }
            }

            if (On("digits"))
            {
                log.AppendLine("── 색 3종 × 숫자 (재는 온도계 · 다시 연 상자)");
                yield return Put(() => Fever(2, 9));
                if (!Day.Thermometer || !Rules.ThermometerUsable(V, Day)) log.AppendLine("  이 방문자 · 일차는 온도계를 못 씀");
                else
                {
                    IEnumerator All(Image pic, Text lcd, string where)
                    {
                        var art0 = pic.sprite; string num0 = lcd.text;
                        foreach (string art in new[] { "thermo_normal", "thermo_high", "thermo_fever" })
                            foreach (string num in Enumerable.Range(0, 10).SelectMany(d => new[] { $"40.{d}", $"3{(d < 5 ? 6 : 9)}.{d}" }))
                            {
                                pic.sprite = Ui.Art(art); lcd.text = num;
                                yield return InScreen(lcd, $"{where} {art}");
                                if (num == "40.3") yield return ck.Shot($"digits_{(lcd == _thermoLcd ? "box" : "hand")}_{art}_403");
                            }
                        pic.sprite = art0; lcd.text = num0;
                    }
                    OpenToolBox(); yield return null;
                    UseThermometer();
                    while (Measuring && _thermoHandLcd.text == "") yield return null;
                    Time.timeScale = 0f;
                    yield return All(_thermoHandPic, _thermoHandLcd, "재는 온도계");
                    Time.timeScale = 1f;
                    yield return ThermoDone();
                    OpenToolBox(); yield return null;
                    yield return All(_thermoPic, _thermoLcd, "다시 연 상자");
                    CloseToolBox();
                }
            }

            if (On("bubble"))
            {
                log.AppendLine("── 말풍선이 떠 있을 때");
                float back = ThermoGoTime + ThermoHoldTime + ThermoShowTime;
                foreach (bool full in new[] { false, true }) // 그 방문자의 첫마디 · 종이 칸을 꽉 채운 글
                {
                    yield return Put(() => Fever(2, 9));
                    if (!Day.Thermometer || !Rules.ThermometerUsable(V, Day)) { log.AppendLine("  이 방문자 · 일차는 온도계를 못 씀"); break; }
                    StopSpeechTimer(); // 돌아갈 때까지 말풍선이 떠 있게
                    if (full) _speech.text = string.Concat(Enumerable.Repeat("가나다라마바사아자차 ", 7)).Trim();
                    OpenToolBox(); yield return null;
                    UseThermometer();
                    int covered = 0, near = 0, seenAll = 0;
                    foreach (float at in new[] { 0.08f, 0.16f, 0.22f, 0.28f, 0.34f, 0.42f, 0.5f, ThermoGoTime + 0.2f, back + 0.06f, back + 0.12f, back + 0.17f, back + 0.22f, back + 0.28f, back + 0.36f })
                    {
                        while (Measuring && Time.time - _thermoT0 < at) yield return null;
                        Time.timeScale = 0f;
                        yield return null;
                        if (!Measuring) { ck.Expect(false, $"{at:0.00}초: 이미 끝남"); Time.timeScale = 1f; break; }
                        float now = Time.time - _thermoT0;
                        Canvas.ForceUpdateCanvases();
                        Rect text = Scr(_speech.rectTransform);
                        bool over = Scr(_thermoHand).Overlaps(text);
                        void Show(bool on) => _thermoHandPic.enabled = _thermoHandOff.enabled = _thermoHandLcd.enabled = on;
                        yield return Diff(Show, Scr(_thermoHand));
                        int seen = drawn.Count; // 온도계가 화면에 그려진 픽셀 전체 (0이면 이 재기가 헛것)
                        yield return Diff(Show, text);
                        covered += drawn.Count; if (over) near++; seenAll += seen;
                        ck.Expect(_bubble.activeInHierarchy && drawn.Count == 0, $"{now:0.00}초 {(at < ThermoGoTime ? "나오는 중" : at < back ? "재는 중" : "돌아가는 중")}: 말풍선 글자 칸을 덮은 픽셀 {drawn.Count} / 보이는 온도계 {seen}{(over ? " (자리는 겹침)" : "")}");
                        yield return ck.Shot($"bubble_{(full ? "full" : "line")}_{now * 100:000}");
                        Time.timeScale = 1f;
                    }
                    yield return ThermoDone();
                    ck.Expect(near > 0 && seenAll > 5000 && covered == 0, $"자리가 겹친 시점 {near}번 · 덮은 픽셀 합 {covered}");
                }
            }

            log.AppendLine($"끝: 실패 {ck.Fails} · {MinPx}px 미만 글자 {ck.Below}");
            yield return EndCheck(dir, "c260check_log.txt", log);
        }
    }
}
