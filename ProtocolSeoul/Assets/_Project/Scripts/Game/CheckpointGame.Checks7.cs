using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace ProtocolSeoul.Game
{
    // 확인 실행 7: C234 게임 글꼴 Neo둥근모 (-fontcheck <폴더>)
    //   화면마다 사진 · 글자 크기 목록 (20px 기준) · 칸 넘침 · 잘림 · 글꼴 이름을 기록
    //   장면: menu (메인 메뉴 · ESC 메뉴 · 설정 창) · intro (하루 시작 창) · desk (검문소 · 판정 버튼 · 탁자 서류 · 소품 상자 · 대화 로그)
    //         docs (펼친 서류 전부) · term (주민등록 DB · 범죄 DB · 규칙 및 매뉴얼) · settle (정산)
    //   -scene 이름 으로 한 장면만, -day N 으로 그 일차 (기본 10일차 = 서류 4장 · 범죄 DB), -visitor K 로 K번째 방문자, -stay 로 창을 남김
    public partial class CheckpointGame
    {
        IEnumerator FontCheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var ck = new CheckLog(dir);
            var log = ck.Log;
            ck.ShotStyle(realtime: true, indent: "  ");
            string scene = ArgStr("-scene");
            int argDay = ArgInt("-day", 0), argVisitor = ArgInt("-visitor", 0);
            bool stay = HasArg("-stay");
            bool On(string s) => scene == null || scene == s;
            float settle = DropTime + DropStagger * 3 + 0.3f;
            int day = argDay >= 1 && argDay <= _days.Count ? argDay : 10;
            int over = 0, cut = 0, other = 0;

            // 칸 넘침 (줄이지 않는 글자: 글 높이 > 칸 높이) · 잘림 (줄이는 글자: 가장 작게 줄여도 칸에 안 들어가 끝이 잘림) · 다른 글꼴
            void Check(string where, params Transform[] roots)
            {
                Canvas.ForceUpdateCanvases();
                ck.Fonts(where, roots);
                var texts = roots.Where(r => r != null).SelectMany(r => r.GetComponentsInChildren<Text>()).Where(t => !string.IsNullOrEmpty(t.text)).Distinct().ToList();
                foreach (var t in texts)
                {
                    if (t.font != Ui.Font) { other++; log.AppendLine($"    다른 글꼴 {t.transform.parent.name}/{t.name} {(t.font != null ? t.font.name : "없음")}"); }
                    var r = t.rectTransform.rect;
                    if (r.width <= 0f || r.height <= 0f) continue;
                    var s = t.GetGenerationSettings(r.size);
                    s.resizeTextForBestFit = false;
                    s.verticalOverflow = VerticalWrapMode.Overflow;
                    if (t.resizeTextForBestFit) s.fontSize = Mathf.Max(1, t.cachedTextGenerator.fontSizeUsedForBestFit);
                    float ppu = t.pixelsPerUnit > 0 ? t.pixelsPerUnit : 1f;
                    float h = t.cachedTextGeneratorForLayout.GetPreferredHeight(t.text, s) / ppu;
                    float w = t.horizontalOverflow == HorizontalWrapMode.Overflow ? t.cachedTextGeneratorForLayout.GetPreferredWidth(t.text, s) / ppu : 0f;
                    // 줄이는 글자(Truncate)는 칸보다 높으면 실제로 잘림. 줄이지 않는 글자(Overflow)는 칸 밖으로 넘침
                    bool tooTall = h > r.height + 2f, tooWide = w > r.width + 2f;
                    if (!tooTall && !tooWide) continue;
                    string what = $"{t.transform.parent.name}/{t.name} {Px(t)}px 글 {w:0}×{h:0} > 칸 {r.width:0}×{r.height:0} \"{t.text.Replace("\n", " / ")}\"";
                    if (t.verticalOverflow == VerticalWrapMode.Truncate && tooTall) { cut++; log.AppendLine($"    잘림 {what}"); }
                    else { over++; log.AppendLine($"    넘침 {what}"); }
                }
            }
            void ShowAt(int k) { StopTalk(); _vi = Mathf.Clamp(k, 0, _visitors.Count - 1); ShowVisitor(); StopTalk(); }
            int First() => argVisitor >= 1 && argVisitor <= _visitors.Count ? argVisitor - 1 : Mathf.Max(0, _visitors.FindIndex(v => !IsStory(v) && !v.PassMissing));
            IEnumerator Open(Doc d)
            {
                if (DocOpen) { CloseDoc(); yield return null; }
                int i = _docKinds.IndexOf(d);
                if (i < 0) yield break;
                _smallDocs[i].GetComponentInChildren<Button>(true).onClick.Invoke();
                yield return new WaitForSeconds(ZoomTime + 0.15f);
            }

            yield return null; yield return null;
            var f = Ui.Font;
            log.AppendLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] C234 글꼴 확인 · seed {_seed} / 화면 {Screen.width}x{Screen.height} / 글자 기준 {MinPx}px / 소리 {AudioListener.volume:0.00} (끔 {GameSettings.Mute})");
            log.AppendLine($"  글꼴 {Ui.FontPath} → {(f != null ? f.name : "없음")} · 픽셀 크기 맞춤 {Ui.PixelFont} · 대체 글꼴 {(f != null && f.fontNames != null ? string.Join(", ", f.fontNames) : "")} · 글자 그림 필터 {(f != null && f.material != null && f.material.mainTexture != null ? f.material.mainTexture.filterMode.ToString() : "없음")}");
            ck.Expect(f != null && (!Ui.PixelFont || f.name == "NeoDunggeunmo"), $"게임 글꼴 = {Ui.FontPath}");

            if (On("menu"))
            {
                log.AppendLine("── 메인 메뉴 · ESC 메뉴 · 설정 창");
                if (!_inMenu) ShowMainMenu();
                yield return ck.Shot("main_menu");
                Check("메인 메뉴", _overlay);
            }
            Enter(day); StopTalk();
            if (On("intro"))
            {
                log.AppendLine($"── 하루 시작 창 ({Day.DayLabel})");
                ChooseDay(day - 1);
                yield return ck.Shot("day_intro");
                Check("하루 시작 창", _overlay);
                StartDay(); StopTalk();
            }
            ShowAt(First());
            yield return new WaitForSeconds(settle);
            if (On("menu"))
            {
                OpenPause(); yield return null;
                yield return ck.Shot("esc_menu");
                Check("ESC 메뉴", _pause);
                ShowSettings(); yield return null;
                yield return ck.Shot("settings");
                Check("설정 창", _pause);
                ClosePause(); yield return null;
            }
            if (On("desk"))
            {
                log.AppendLine($"── 검문소 ({Day.DayLabel} {_vi + 1}번째 {Who(V)}) 서류 [{string.Join(", ", _docKinds.Select(DocName))}]");
                SetVerdictButtons(true);
                yield return ck.Shot("checkpoint");
                Check("검문소 전체 (판정 버튼 · 탁자 서류 · 상단 · 시계)", _canvas.transform);
                log.AppendLine("  판정 버튼: " + string.Join(", ", new[] { _passBtn, _denyBtn, _killBtn, _reportBtn }.Select(b => $"{b.name}=\"{b.GetComponentInChildren<Text>()?.text}\" {Px(b.GetComponentInChildren<Text>())}px")));
                Check("판정 버튼", VerdictRoot());
                Check("탁자 위 작은 서류", _tray);
                if (_boxArea.gameObject.activeSelf) { OpenToolBox(); yield return null; UseThermometer(); yield return ThermoDone(); OpenToolBox(); yield return null; yield return ck.Shot("toolbox"); Check("소품 상자", _toolBox); CloseToolBox(); }
                SetLog(true); yield return null;
                yield return ck.Shot("talk_log");
                Check("대화 로그", _logPanel);
                SetLog(false);
            }
            if (On("docs"))
            {
                foreach (var kd in _docKinds.ToList())
                {
                    yield return Open(kd);
                    yield return ck.Shot($"doc_{GrabKey(kd)}");
                    Check($"펼친 {DocName(kd)}", _docView);
                }
                CloseDoc();
                // 2주차 1일 (6일차) 입성 사유서 · 1주차 서류 모양 (통행증만인 날)
                foreach (int d2 in new[] { 2, 6 }.Where(x => x != day && argDay == 0))
                {
                    Enter(d2); StopTalk(); ShowAt(First());
                    yield return new WaitForSeconds(settle);
                    yield return ck.Shot($"desk_day{d2}");
                    Check($"{d2}일차 탁자 위 작은 서류", _tray);
                    foreach (var kd in _docKinds.ToList()) { yield return Open(kd); yield return ck.Shot($"doc_day{d2}_{GrabKey(kd)}"); Check($"{d2}일차 펼친 {DocName(kd)}", _docView); }
                    CloseDoc();
                }
                if (argDay == 0) { Enter(day); StopTalk(); ShowAt(First()); yield return new WaitForSeconds(settle); }
            }
            if (On("term"))
            {
                string[] names = { "주민등록 DB", "규칙 및 매뉴얼", "범죄 DB" };
                for (int k = 0; k < 3; k++)
                {
                    if (k == 0 && !DbDay) continue;
                    if (k == 2 && !CrimeTabDay) continue;
                    _termTab = k; RebuildTerminal(); yield return null;
                    yield return ck.Shot("term_" + k);
                    Check(names[k], _termContent);
                }
            }
            if (On("settle"))
            {
                // 그날 방문자를 모두 처리한 것처럼 정답으로 판정 기록 → 정산 화면
                foreach (var v in _visitors.Where(v => !IsStory(v))) _ledger.Record(v, v.Correct);
                ShowSettlement(); yield return null;
                yield return ck.Shot("settlement");
                Check("정산", _overlay);
                CloseOverlay();
            }

            log.AppendLine($"실패 {ck.Fails}건 · 글자 {MinPx}px 미만 {ck.Below}개 · 칸 넘침 {over}개 · 잘림 {cut}개 · 다른 글꼴 {other}개");
            yield return EndCheck(dir, "fontcheck.txt", log, stay);
        }
    }
}
