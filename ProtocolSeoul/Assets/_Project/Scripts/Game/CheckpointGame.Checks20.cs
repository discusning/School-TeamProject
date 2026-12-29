using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace ProtocolSeoul.Game
{
    // 확인 실행 20: C293 난동 부리는 방문자의 대사 (-c293check <폴더>). -day N (기본 9) -visitor K (세울 자리, 기본 첫 일반 방문자) -type 1~6 (청년남 · 청년여 · 중년남 · 중년여 · 노년남 · 노년여)
    //   원문 줄마다 그 유형 방문자를 세워 대화창 · 로그 글, 글자 크기, 로그 목적지 ↔ 입성 사유서 목적지 대조, 처분(사살 = 맞음)을 봄
    //   정밀 · 심층 도장 위조는 -judgecheck <폴더> -day 11~15 -case shape|nostamp
    public partial class CheckpointGame
    {
        // 기대 글: 윤신재 초안 4차 과제 원문을 직접 적음 (Week2Temp와 따로)
        static readonly (string type, int min, int max, bool male, string line)[] ViolentCases =
        {
            ("청년남", 13, 29, true, "밖에서 죽느니 여기서 죽겠어! 비켜!"),
            ("청년여", 13, 29, false, "들여보내 달라고요!"),
            ("청년여", 13, 29, false, "들여보내 달라고요! 밖에 있으면 죽는다고요!"),
            ("중년남", 30, 59, true, "들여보내!"),
            ("중년여", 30, 59, false, "우리 애들 죽으면 책임질 거야?!"),
            ("중년여", 30, 59, false, "우리 애들 굶어 죽으면 당신이 책임질 거야?!"),
            ("노년남", 60, 200, true, "이놈! 어른 앞길을 막아서다니!"),
            ("노년남", 60, 200, true, "이놈! 어른 앞길을 막아서다니, 고얀 놈 같으니!"),
            ("노년여", 60, 200, false, "이 늙은이를 밖에서 죽으라는 거야?!"),
            ("노년여", 60, 200, false, "이 늙은이를 밖에서 죽으라는 거야?! 비켜!"),
        };

        IEnumerator C293CheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var ck = new CheckLog(dir);
            var log = ck.Log;
            ck.ShotStyle(wait: 0.2f, indent: "  ");
            int day = ArgInt("-day", 9), argVisitor = ArgInt("-visitor", 0), argType = ArgInt("-type", 0);
            var types = ViolentCases.Select(c => c.type).Distinct().ToList();
            var table = new StringBuilder("| 유형 | 방문자 | 대화창 글 | 글자 | 목적지 대조 (같음 / 다름) | 사살 / 거부 | 결과 |\n|---|---|---|:-:|---|---|:-:|\n");
            yield return null; yield return null;
            log.AppendLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] C293 확인 · seed {_seed} / 화면 {Screen.width}x{Screen.height}");
            Enter(day); StopTalk();
            int n = 0;
            foreach (var (type, min, max, male, line) in ViolentCases)
            {
                n++;
                if (argType > 0 && types.IndexOf(type) != argType - 1) continue;
                var v = MakeVisitor(ErrorKind.CriminalViolent, _seed + 293, x => !x.PassMissing && x.Permit != null && Portraits.Age(x.Pass.BirthDate) is int a && a >= min && a <= max
                    && Portraits.IsMale(x.Pass.ResidentId) == male && x.Line == $"{line} {x.SaidDest}에 가야 합니다.");
                if (v == null) { ck.Expect(false, $"{type} \"{line}\" 방문자 못 만듦"); continue; }
                int at = argVisitor > 0 ? Mathf.Min(argVisitor, _visitors.Count) - 1 : _visitors.FindIndex(x => !IsStory(x));
                void Put() { StopTalk(); _vi = at; _visitors[at] = v; ShowVisitor(); }
                // 대화 로그의 말풍선 ↔ 사유서 목적지 칸
                string CompareDest()
                {
                    OpenDoc(_docKinds.IndexOf(Doc.Permit)); SetLog(true); SetInspect(true);
                    OnCellClicked(_logCell);
                    OnCellClicked(_cells.First(c => c.Src == Source.EntryPermit && c.Field == Field.Destination));
                    return _inspectLine.text;
                }
                void Close() { SetInspect(false); SetLog(false); CloseDoc(); }

                Put();
                yield return ck.Shot($"{n}_{type}_speech", DropTime + DropStagger * 3 + 0.3f);
                Canvas.ForceUpdateCanvases();
                int px = Px(_speech);
                bool all = _speech.cachedTextGenerator.characterCountVisible >= _speech.text.Length;
                bool shown = _bubble.activeSelf && _speech.text == v.Line && px >= MinPx && all;
                ck.Fonts($"{type} 대화창", _bubble.transform);
                bool inLog = _logContent.GetComponentsInChildren<Text>(true).Any(t => t.text == v.Line);
                string same = CompareDest();
                yield return ck.Shot($"{n}_{type}_dest", ZoomTime + 0.2f);
                Close();
                // 사유서 목적지만 다르게 → 불일치
                string dest = v.Permit.Destination;
                v.Permit.Destination = VisitorGenerator.Destinations.First(x => x != v.SaidDest);
                Put();
                string diff = CompareDest();
                Close();
                v.Permit.Destination = dest;
                Put();
                int m0 = _ledger.Mistakes;
                Decide(Verdict.Deny); StopForce();
                int m1 = _ledger.Mistakes;
                Put();
                Decide(Verdict.Kill); StopForce();
                int m2 = _ledger.Mistakes;
                bool ok = shown && inLog && same.StartsWith("일치") && diff.StartsWith("불일치") && m1 == m0 + 1 && m2 == m1 && v.Reason == ErrorKind.CriminalViolent;
                string who = $"{v.Pass.Name} {Portraits.Age(v.Pass.BirthDate)}세 {(male ? "남" : "여")}";
                ck.Expect(ok, $"{type} {who}: \"{_logContent.GetComponentsInChildren<Text>(true).FirstOrDefault(t => t.text == v.Line)?.text}\" {px}px · 다 보임 {all} · 로그 {inLog} · 목적지 \"{same}\" / 바꾸면 \"{diff}\" · 거부 실수 {m0}→{m1} · 사살 {m1}→{m2}");
                table.AppendLine($"| {type} | {who} | {v.Line} | {px}px | {same} / {diff} | +{m2 - m1} / +{m1 - m0} | {(ok ? "통과" : "실패")} |");
                yield return null;
            }
            File.WriteAllText(Path.Combine(dir, "c293check_table.txt"), table.ToString());
            log.AppendLine($"끝: 실패 {ck.Fails} · {MinPx}px 미만 글자 {ck.Below}");
            yield return EndCheck(dir, "c293check_log.txt", log);
        }
    }
}
