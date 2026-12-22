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
    // 확인 실행 5: C229 받은 QA(261213 김도경) 남은 것 확인 (-qa261213check <폴더>, 입장 · 퇴장 움직임 켬)
    //   장면: enter (걸어 들어오는 중 판정 버튼 · 정부여자) · intro (일차 선택으로 바로 들어온 날 하루 시작 창) · window (창 크기 바꿈)
    //   -scene enter|intro|window 로 한 장면만, -day N 으로 그 일차 (enter 기본 2주차 5일 · intro 기본 2주차 1~5일), -visitor K 로 K번째 방문자 (enter), -stay 로 창을 남김
    //   -noenterlock 을 같이 주면 수정 전처럼 입장 중 잠금 없음 (재현 비교용)
    public partial class CheckpointGame
    {
        IEnumerator Qa261213CheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var ck = new CheckLog(dir);
            var log = ck.Log;
            ck.ShotStyle(indent: "  ");
            string scene = ArgStr("-scene");
            int argDay = ArgInt("-day", 0), argVisitor = ArgInt("-visitor", 0);
            bool stay = HasArg("-stay");
            bool On(string s) => scene == null || scene == s;
            // 실제 마우스 클릭과 같게 누름 (꺼진 버튼 · 잠긴 CanvasGroup이면 아무 일 없음). onClick.Invoke는 잠금을 무시하므로 쓰지 않음
            void Click(Button b) => ExecuteEvents.Execute(b.gameObject, new PointerEventData(EventSystem.current), ExecuteEvents.pointerClickHandler);
            yield return null; yield return null;
            log.AppendLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] C229 받은 QA 261213 김도경 확인 · seed {_seed} / 화면 {Screen.width}x{Screen.height} / 글자 기준 {MinPx}px / 입장 움직임 {_walkOn} · 입장 중 잠금 {_enterLock}");
            // C229 (2026-12-22 사용자): 확인 실행은 소리 끔. 저장된 전체 음량 값은 그대로
            log.AppendLine($"  소리: AudioListener.volume {AudioListener.volume:0.00} (끔 {GameSettings.Mute}) · 저장된 전체 음량 {GameSettings.Master:0.00}");
            ck.Expect(AudioListener.volume == 0f && GameSettings.Mute, "확인 실행 소리 0 (설정 음량 저장값 그대로)");

            // ① 이상했던 것 7: 걸어 들어오는 중(얼굴 · 첫 대사 전)에 판정 버튼
            if (On("enter"))
            {
                int day = argDay > 0 ? argDay : 10;
                log.AppendLine($"── ① 걸어 들어오는 중 판정 ({Fmt.DayName(day)})");
                Enter(day); StopTalk();
                int k = argVisitor >= 1 && argVisitor <= _visitors.Count ? argVisitor - 1 : _visitors.FindIndex(v => !IsStory(v));
                StopTalk(); _vi = k; ShowVisitor();
                float t0 = Time.time;
                while (Time.time < t0 + 0.3f) yield return null;
                bool btnOn = _denyBtn.interactable;
                log.AppendLine($"  방문자 {k + 1} {Who(V)} 입장 {Time.time - t0:0.00}초 (입장 {VisitorWalk.EnterTime}초) · 초상 밝기 {FaceView.LastTopImage?.color.r:0.00} · 거부 버튼 켜짐 {btnOn}");
                yield return ck.Shot("enter_0.3s_normal", 0f);
                int before = _ledger.Entries.Count;
                Click(_denyBtn);
                yield return null;
                bool took = _ledger.Entries.Count > before || _decided;
                log.AppendLine($"  입장 중 [거부] 클릭 → 처분 {(took ? "됨 (나감)" : "안 됨")}");
                ck.Expect(!_enterLock || (!btnOn && !took), "일반 방문자: 입장 중 판정 버튼 꺼짐 · 눌러도 처분 안 됨");
                if (!_enterLock) log.AppendLine($"  (수정 전 비교 -noenterlock) 입장 중 처분 {(took ? "됨 — 보고서 7번 재현" : "안 됨")}");
                if (!took)
                {
                    while (Time.time < t0 + VisitorWalk.EnterTime + 0.2f) yield return null;
                    bool on2 = _denyBtn.interactable;
                    yield return ck.Shot("enter_stood_normal", 0f);
                    Click(_denyBtn);
                    yield return null;
                    log.AppendLine($"  입장 끝 ({Time.time - t0:0.00}초) 거부 버튼 켜짐 {on2} · 클릭 → 처분 {(_decided ? "됨" : "안 됨")}");
                    ck.Expect(on2 && _decided, "일반 방문자: 입장이 끝나면 판정 버튼 켜짐 · 처분 됨");
                }
                // 정부여자 (보고서 2주차 5일 6번째): 입장 중 · 대사 중 판정
                int g = _visitors.FindIndex(v => v.Story == Week2Story.Gov10);
                if (day == 10 && g >= 0)
                {
                    StopTalk(); _vi = g; ShowVisitor();
                    float tg = Time.time;
                    while (Time.time < tg + 0.3f) yield return null;
                    int b2 = _ledger.Entries.Count;
                    bool gOn = _denyBtn.interactable && _talkGroups.All(c => c == null || c.interactable);
                    yield return ck.Shot("enter_0.3s_gov", 0f);
                    Click(_denyBtn);
                    yield return null;
                    log.AppendLine($"  정부여자 {g + 1}번째 입장 0.3초: 거부 버튼 켜짐 {gOn} · 클릭 → 처분 기록 {_ledger.Entries.Count - b2}개 · 대화창 \"{_speech.text}\"");
                    ck.Expect(!gOn && _ledger.Entries.Count == b2, "정부여자: 입장 중 판정 버튼 꺼짐 · 처분 기록 없음");
                    // 첫 대사가 초상이 다 들어온 뒤에도 보이는지 (대사가 몇 초 떠 있는지)
                    while (Time.time < tg + VisitorWalk.EnterTime + 0.1f) yield return null;
                    yield return ck.Shot("enter_stood_gov", 0f);
                    log.AppendLine($"  정부여자 입장 끝 ({Time.time - tg:0.00}초) 대화창 \"{_speech.text}\" · 대사 중 {_talking}");
                    StopTalk();
                }
            }

            // ② 이상했던 것 6: 일차 선택으로 바로 들어온 날 하루 시작 창
            if (On("intro"))
            {
                var days = argDay > 0 ? new[] { argDay } : Enumerable.Range(6, 5).ToArray();
                foreach (int d in days)
                {
                    log.AppendLine($"── ② {Fmt.DayName(d)} 하루 시작 창");
                    // 이어서 온 날 (정산 → 다음 날): 원문 그대로
                    StopTalk(); _dayIndex = d - 1; _introDirect = false; ShowDayIntro();
                    yield return ck.Shot($"intro_{d}_이어서");
                    string cont = _overlay.GetComponentsInChildren<Text>().FirstOrDefault(t => t.name == "Brief")?.text ?? "";
                    log.AppendLine($"  이어서 온 날 안내: \"{cont.Replace("\n", " / ")}\"");
                    // 일차 선택으로 바로
                    ChooseDay(d - 1);
                    yield return ck.Shot($"intro_{d}_바로_위");
                    var brief = _overlay.GetComponentsInChildren<Text>().FirstOrDefault(t => t.name == "Brief");
                    string full = brief?.text ?? "";
                    log.AppendLine($"  바로 들어온 날 안내 ({full.Split('\n').Length}줄): \"{full.Replace("\n", " / ")}\"");
                    ck.Expect(!full.Contains("같음"), $"{Fmt.DayName(d)} 바로 들어온 날 \"같음\" 줄 없음");
                    ck.Expect(full == DayConfig.FullBriefingText(_days, d - 1), $"{Fmt.DayName(d)} 그날 규칙 전체 (앞 일차 안내를 펼침)");
                    var sr = _overlay.GetComponentInChildren<ScrollRect>();
                    if (sr != null)
                    {
                        Canvas.ForceUpdateCanvases();
                        float view = sr.viewport.rect.height, cont2 = sr.content.rect.height;
                        log.AppendLine($"  안내 칸 높이 {view:0} · 글 높이 {cont2:0} → {(cont2 > view + 1 ? "휠 · 막대로 내려 봄" : "한 번에 다 보임")}");
                        ck.Fonts($"{Fmt.DayName(d)} 바로 들어온 날 하루 시작 창", _overlay);
                        sr.verticalNormalizedPosition = 0f;
                        yield return ck.Shot($"intro_{d}_바로_아래");
                    }
                    else ck.Fonts($"{Fmt.DayName(d)} 바로 들어온 날 하루 시작 창", _overlay);
                }
                CloseOverlay();
            }

            // ③ 해 볼 것 9: 창 크기를 바꿔도 화면이 잘리지 않는다
            if (On("window"))
            {
                log.AppendLine($"── ③ 창 크기 바꿈 (모니터 {Screen.currentResolution.width}x{Screen.currentResolution.height})");
                Enter(argDay > 0 ? argDay : 10); StopTalk();
                int k = _visitors.FindIndex(v => !IsStory(v));
                _vi = Mathf.Max(0, k); ShowVisitor();
                var sizes = new (int w, int h)[] { (1920, 1080), (1600, 900), (1280, 720), (1024, 768), (1280, 1024), (1920, 800), (960, 540) };
                foreach (var (w, h) in sizes)
                {
                    Screen.SetResolution(w, h, FullScreenMode.Windowed);
                    for (int i = 0; i < 20 && (Screen.width != w || Screen.height != h); i++) yield return null;
                    yield return new WaitForSeconds(0.5f);
                    Canvas.ForceUpdateCanvases();
                    var root = _canvas.Find("Frame");
                    var fr = root != null ? Scr((RectTransform)root) : Rect.zero;
                    bool frameIn = fr.xMin >= -1 && fr.yMin >= -1 && fr.xMax <= Screen.width + 1 && fr.yMax <= Screen.height + 1;
                    // 화면 밖으로 나간 글자 (가려진 스크롤 칸 속 글자는 빼고: 판 1920×1080 안이면 화면 안)
                    var outText = _canvas.GetComponentsInChildren<Text>().Where(t => !string.IsNullOrEmpty(t.text)).Select(t => (t, r: Scr(t.rectTransform)))
                        .Where(x => x.r.xMin < fr.xMin - 1 || x.r.xMax > fr.xMax + 1 || x.r.yMin < fr.yMin - 1 || x.r.yMax > fr.yMax + 1)
                        .Where(x => x.t.GetComponentInParent<RectMask2D>() == null).ToList();
                    yield return ck.Shot($"window_{w}x{h}_실제{Screen.width}x{Screen.height}", 0f);
                    log.AppendLine($"  요청 {w}x{h} → 실제 {Screen.width}x{Screen.height} · 판(1920×1080) 화면 자리 {R(fr)} · 화면 안 {frameIn} · 판 밖 글자 {outText.Count}{(outText.Count > 0 ? ": " + string.Join(" | ", outText.Take(5).Select(x => $"{x.t.transform.parent.name}/{x.t.name}")) : "")}");
                    ck.Expect(frameIn && outText.Count == 0, $"{Screen.width}x{Screen.height} 창: 판이 창 안 · 잘린 글자 0");
                }
                Screen.SetResolution(1920, 1080, FullScreenMode.Windowed);
                yield return new WaitForSeconds(0.5f);
            }

            log.AppendLine($"실패 {ck.Fails}건 · 글자 {MinPx}px 미만 {ck.Below}개");
            yield return EndCheck(dir, "qa261213check.txt", log, stay);
        }
    }
}
