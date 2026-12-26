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
    // 확인 실행 공통 도구 (C218: 확인 실행마다 따로 있던 같은 함수를 한 곳에 모음)
    public partial class CheckpointGame
    {
        // ───── 확인 실행 기록 (C218): 사진 · 통과/실패 · 글자 크기 목록. 전에는 확인 실행마다 같은 Shot · Expect · Fonts · Px를 따로 둠 ─────
        const int MinPx = 20; // 글자 크기 기준 (X23 · E15, 1920x1080 창 기준 px)

        sealed class CheckLog
        {
            public readonly string Dir;
            public readonly StringBuilder Log = new();
            public int N, Fails, Below; // 사진 번호 · 실패 수 · 기준 미만 글자 수
            float _wait = 0.3f;
            string _indent = "", _prefix = "";
            bool _realtime, _numbered = true;

            public CheckLog(string dir) { Dir = dir; }

            // 사진 모양: 기다릴 시간 (기본) · 기록 줄 앞 칸 · 파일 이름 앞 글자 · 실제 시간으로 기다림 (ESC 메뉴가 시간을 멈출 때) · 번호 붙임
            public void ShotStyle(float wait = 0.3f, bool realtime = false, string indent = "", string prefix = "", bool numbered = true)
            {
                _wait = wait; _realtime = realtime; _indent = indent; _prefix = prefix; _numbered = numbered;
            }

            public IEnumerator Shot(string name, float wait = -1f)
            {
                if (wait < 0f) wait = _wait;
                if (_realtime) yield return new WaitForSecondsRealtime(wait);
                else yield return new WaitForSeconds(wait);
                yield return new WaitForEndOfFrame();
                string file = _numbered ? $"{_prefix}{++N:00}_{name}" : name;
                ScreenCapture.CaptureScreenshot(Path.Combine(Dir, file + ".png"));
                Log.AppendLine($"{_indent}shot {file}");
                yield return null;
            }

            public void Expect(bool ok, string what) { if (!ok) Fails++; Log.AppendLine($"  {(ok ? "통과" : "실패")} — {what}"); }

            // 창(root) 안 버튼을 이름으로 누르고 기록 (없거나 꺼져 있으면 기록만)
            public void Press(Transform root, string name)
            {
                var b = FindButton(root, name);
                Log.AppendLine($"  누름 {name}{(b == null ? " (버튼 없음)" : b.interactable ? "" : " (꺼짐)")}");
                if (b != null && b.interactable) b.onClick.Invoke();
            }

            // 글자 크기 목록: 칸 이름 · px · 글자. 뿌리가 하나인데 없으면 "화면 없음"
            public void Fonts(string scene, params Transform[] roots)
            {
                Canvas.ForceUpdateCanvases();
                if (roots.Length == 1 && roots[0] == null) { Log.AppendLine($"  글자 크기 [{scene}] 화면 없음"); return; }
                var texts = roots.Where(r => r != null).SelectMany(r => r.GetComponentsInChildren<Text>()).Where(t => !string.IsNullOrEmpty(t.text)).Distinct().ToList();
                int low = texts.Count(t => Px(t) < MinPx);
                Below += low;
                Log.AppendLine($"  글자 크기 [{scene}] {texts.Count}개, {MinPx}px 미만 {low}개");
                foreach (var t in texts) Log.AppendLine($"    {(Px(t) < MinPx ? "미만 " : "")}{t.transform.parent.name}/{t.name} {Px(t)}px \"{t.text.Replace("\n", " / ")}\"");
            }
        }

        // 글자 크기 (1920x1080 화면 px). C194: 자동 맞춤 크기는 이미 화면 배율이 곱해진 값 → 배율(pixelsPerUnit)로 나눈 뒤 lossyScale을 한 번만 곱함
        static int Px(Text t) => Mathf.RoundToInt((t.resizeTextForBestFit ? t.cachedTextGenerator.fontSizeUsedForBestFit / (t.pixelsPerUnit > 0 ? t.pixelsPerUnit : 1f) : t.fontSize) * t.transform.lossyScale.y);
        // 화면 위 칸 자리 (px) · 기록용 글
        static Rect Scr(RectTransform r) { var c = new Vector3[4]; r.GetWorldCorners(c); return Rect.MinMaxRect(c[0].x, c[0].y, c[2].x, c[2].y); }
        static string R(Rect r) => $"x {r.xMin:0}~{r.xMax:0} · y {r.yMin:0}~{r.yMax:0} ({r.width:0}×{r.height:0})";

        // 겹쳐 띄운 창의 버튼을 이름으로 누름
        void Press(string name) => _overlay.GetComponentsInChildren<Button>().First(b => b.name == name).onClick.Invoke();
        static Button FindButton(Transform root, string name) => root == null ? null : root.GetComponentsInChildren<Button>().FirstOrDefault(b => b.name == name);
        static string ButtonsText(Transform root) => root == null ? "" : string.Join(", ", root.GetComponentsInChildren<Button>().Select(b => $"{b.name}=\"{b.GetComponentInChildren<Text>()?.text}\"{(b.interactable ? "" : "(꺼짐)")}"));

        // 스토리 대사를 끝까지 넘김
        IEnumerator SkipTalk()
        {
            while (_talking) { _talkSkip = true; yield return null; }
        }

        // C260: 온도계 재는 움직임이 끝날 때까지 (안 재는 중이면 바로). 상자는 닫혀 있음
        IEnumerator ThermoDone()
        {
            while (Measuring) yield return null;
            yield return null;
        }

        // N일차로 바로 들어감 (대사 멈춤 → 일차 선택 → 하루 시작)
        void Enter(int day) { StopTalk(); ChooseDay(day - 1); StartDay(); }

        // 그날 규칙으로 오류 종류 kind인 방문자를 뽑아 want에 맞는 첫 사람 (seed를 seeds번 바꾸며 tries명씩). 못 찾으면 null
        Visitor MakeVisitor(ErrorKind kind, int seed, Func<Visitor, bool> want = null, int seeds = 50, int tries = 40)
        {
            for (int s = 0; s < seeds; s++)
            {
                var gen = new VisitorGenerator(_db, seed + s * 97);
                for (int i = 0; i < tries; i++) { var v = gen.Generate(Day, kind); if (want == null || want(v)) return v; }
            }
            return null;
        }

        // 기록 파일을 쓰고 끝냄 (-stay면 창을 남김)
        IEnumerator EndCheck(string dir, string file, StringBuilder log, bool stay = false)
        {
            File.WriteAllText(Path.Combine(dir, file), log.ToString());
            if (stay) yield break;
            yield return new WaitForSeconds(0.5f);
            Application.Quit();
        }

        // 사진에 필요한 장면이 나오는 seed 찾기: 1일차 오류 종류가 많고, 2일차 날짜·통행증 오류, 3일차 사유서 오류
        int PickShotSeed()
        {
            int best = 1, bestScore = -1;
            for (int s = 1; s < 400; s++)
            {
                var d1 = new VisitorGenerator(_db, s * 31 + 1).GenerateDay(_days[0]);
                var d2 = new VisitorGenerator(_db, s * 31 + 2).GenerateDay(_days[1]);
                var d3 = new VisitorGenerator(_db, s * 31 + 3).GenerateDay(_days[2]);
                int score = d1.Select(v => v.Reason).Where(r => r != ErrorKind.None).Distinct().Count() * 3
                    + (d1.Any(v => v.Reason == ErrorKind.OutsiderAppearance) ? 4 : 0)
                    + d2.Select(v => v.Reason).Where(r => r is ErrorKind.PassDateWrong or ErrorKind.PassMissing).Distinct().Count() * 2
                    + d3.Select(v => v.Reason).Where(r => r is ErrorKind.EntryMissing or ErrorKind.EntryNameMismatch or ErrorKind.EntryReasonDenied or ErrorKind.EntryDestMismatch).Distinct().Count() * 3
                    + (d2.Any(v => v.Pass.CriminalRecord != null && !v.PassMissing) ? 1 : 0);
                if (score > bestScore) { bestScore = score; best = s; }
            }
            return best;
        }

        static string PortraitLog(Resident r)
        {
            var e = Portraits.Get(r.Face.Portrait);
            return $"{r.Name} {r.ResidentId} 나이 {Portraits.Age(r.BirthDate)} {(Portraits.IsMale(r.ResidentId) ? "남" : "여")} → p{e.Id:00} \"{e.Caption}\"";
        }

        // 겹쳐 띄운 창의 버튼 글자 · 모든 글자 (C061 확인용)
        string OverlayButtons() => _overlay == null ? "" : string.Join(", ", _overlay.GetComponentsInChildren<Button>().Select(b => b.GetComponentInChildren<Text>()?.text));
        string OverlayTexts() => _overlay == null ? "" : string.Join(" / ", _overlay.GetComponentsInChildren<Text>().Select(x => x.text.Replace("\n", " ")).Take(4));

        // 검사 모드 버튼 위 글자(비어 있지 않은 Text) 개수 (C059 확인용)
        int InspectTextCount() => _inspectBtn.GetComponentsInChildren<Text>(true).Count(x => !string.IsNullOrEmpty(x.text));

        // 칸을 벗어난 글자 (C059 확인용): 글자 크기를 줄이지 않는 글자 중 실제 글자 높이·폭이 글자 칸보다 큰 것
        string OverflowLog()
        {
            var bad = new List<string>();
            foreach (var t in _canvas.GetComponentsInChildren<Text>())
            {
                if (string.IsNullOrEmpty(t.text) || t.resizeTextForBestFit) continue;
                var r = t.rectTransform.rect;
                float h = t.preferredHeight;
                float w = t.horizontalOverflow == HorizontalWrapMode.Overflow ? t.preferredWidth : 0f;
                if (h > r.height + 2f || w > r.width + 2f)
                    bad.Add($"{t.transform.parent.name}/{t.name} \"{t.text.Replace("\n", " ")}\" {h:0}>{r.height:0}");
            }
            return bad.Count == 0 ? "칸 넘친 글자 0" : $"칸 넘친 글자 {bad.Count}: " + string.Join(" | ", bad);
        }

        Transform VerdictRoot() { var t = _killBtn.transform; while (t != null && t.name != "Verdict") t = t.parent; return t ?? _killBtn.transform.parent; } // 판정 버튼 패널 (C181 글자 크기 비교)

        static string SaveDataText(SaveData s) => s == null ? "없음" : $"{SaveWhere(s)} · seed {s.Seed} · 저장 {s.SavedAt}";

        static string ToolTitle(Button b) => b.transform.Find("Title")?.GetComponent<Text>()?.text;
    }
}
