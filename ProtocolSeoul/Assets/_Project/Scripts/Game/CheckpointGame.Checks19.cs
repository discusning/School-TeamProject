using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace ProtocolSeoul.Game
{
    // 확인 실행 19: C280 기획에서 빠진 것 (-c280check <폴더>). -day N -visitor K 로 한 장면만
    //   queue: 뒤에 줄 선 실루엣 (일차마다 방문자 전원의 줄 수, 첫 · 가운데 · 마지막 방문자 사진) + 창 안 바닥
    //   dbnone: 결과 없음 표시가 주민등록 DB와 범죄 DB에서 같은지 (2~15일차 × DB 미등록 · 통행증 없음). -kind NotInDatabase|PassMissing
    //   glow: 검사 모드에서 초상을 골랐을 때 · 불일치일 때 띠 (안을 가리지 않는지)
    public partial class CheckpointGame
    {
        IEnumerator C280CheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var ck = new CheckLog(dir);
            var log = ck.Log;
            ck.ShotStyle(wait: 0.2f, indent: "  ");
            string scene = ArgStr("-scene"), argKind = ArgStr("-kind");
            int argDay = ArgInt("-day", 0), argVisitor = ArgInt("-visitor", 0);
            bool On(string s) => scene == null || scene == s;
            float settle = DropTime + DropStagger * 3 + 0.3f;
            yield return null; yield return null;
            log.AppendLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] C280 확인 · seed {_seed} / 화면 {Screen.width}x{Screen.height}");

            int Queue() => _queue.GetComponentsInChildren<Image>().Count(i => i.name == "Silhouette" && i.color.maxColorComponent == 0f && i.color.a > 0.6f && i.sprite != null);

            if (On("queue"))
                foreach (int d in _days.Select(x => x.Day))
                {
                    if (argDay > 0 && d != argDay) continue;
                    Enter(d); StopTalk();
                    int last = _visitors.Count - 1, bad = 0;
                    var shots = argVisitor > 0 ? new HashSet<int> { Mathf.Min(argVisitor - 1, last) }
                        : argDay > 0 || d is 1 or 6 or 11 ? new HashSet<int> { 0, last / 2, last } : new HashSet<int> { last };
                    log.AppendLine($"── {Day.DayLabel} 방문자 {last + 1}명");
                    for (int k = 0; k <= last; k++)
                    {
                        _vi = k; ShowVisitor(); StopTalk();
                        yield return null;
                        int want = Mathf.Min(NpcLayout.QueueSpots.Length, last - k), got = Queue();
                        if (got != want) { bad++; log.AppendLine($"  {k + 1}번째 줄 {got}명 (기대 {want})"); }
                        if (shots.Contains(k)) { log.AppendLine($"  {k + 1}번째 {Who(V)} p{V.Face.Portrait:00} · 줄 {got}명 {string.Join(" ", _visitors.Skip(k + 1).Take(got).Select(v => $"p{v.Face.Portrait:00}"))}"); yield return ck.Shot($"day{d}_v{k + 1}_queue{got}", settle); }
                    }
                    ck.Expect(bad == 0 && Queue() == 0, $"{d}일차 줄 = 남은 방문자 수(최대 {NpcLayout.QueueSpots.Length}명), 마지막 방문자 때 {Queue()}명");
                    // 창 유리는 창 틀 안 · 대화창 위에만 있음 → 줄이 서류 · 글을 가릴 수 없음. 지금 인물 초상이 줄보다 나중에(위에) 그려짐
                    var glass = Scr((RectTransform)_queue.parent); var frame = Scr(_boothCell.Frame.rectTransform); var bubble = Scr((RectTransform)_bubble.transform);
                    ck.Expect(glass.xMin >= frame.xMin && glass.xMax <= frame.xMax && glass.yMin >= bubble.yMax && _queue.parent.GetComponent<RectMask2D>() != null, $"줄 자리(창 유리 {R(glass)})가 창 틀 안 · 대화창 위 (대화창 {R(bubble)})");
                    ck.Expect(_queue.parent.GetSiblingIndex() < _boothCell.Bg.transform.GetSiblingIndex(), "지금 인물이 줄보다 앞");
                    var art = _boothCell.Frame.sprite; var bg = Scr(_queue.parent.Find("Backdrop") as RectTransform);
                    float ledge = frame.yMin + art.border.y / art.pixelsPerUnit * 100f * _boothCell.Frame.transform.lossyScale.y / Mathf.Max(0.01f, _boothCell.Frame.pixelsPerUnitMultiplier);
                    float floorTop = bg.yMin + bg.height * 0.42f; // 검문소 그림에서 바닥은 아래 42%
                    ck.Expect(floorTop - ledge > 60f, $"바닥이 창 틀 위로 {floorTop - ledge:0}px 보임 (창 안 높이 {glass.yMax - ledge:0}px)");
                }

            if (On("dbnone"))
                foreach (int d in _days.Where(x => x.HasDatabase).Select(x => x.Day))
                {
                    if (argDay > 0 && d != argDay) continue;
                    Enter(d); StopTalk();
                    foreach (var kind in new[] { ErrorKind.NotInDatabase, ErrorKind.PassMissing })
                    {
                        if (argKind != null && argKind != kind.ToString()) continue;
                        int k = argVisitor > 0 ? Mathf.Min(argVisitor, _visitors.Count) - 1 : _visitors.FindIndex(v => !IsStory(v));
                        var none = MakeVisitor(kind, _seed + d, v => v.PassMissing == (kind == ErrorKind.PassMissing));
                        if (none == null) { log.AppendLine($"  {d}일차 {kind} 방문자 없음"); continue; }
                        _visitors[k] = none; _vi = k; ShowVisitor(); StopTalk();
                        var seen = new List<string>();
                        foreach (int tab in CrimeTabDay ? new[] { 0, 2 } : new[] { 0 })
                        {
                            _termTab = tab; RebuildTerminal();
                            yield return ck.Shot($"day{d}_{kind}_{(tab == 0 ? "resident" : "crime")}", settle);
                            var t = _termContent.GetComponentsInChildren<Text>().FirstOrDefault(x => x.name == "None");
                            ck.Expect(t != null && !t.text.Contains("\n") && t.cachedTextGenerator.lineCount == 1 && Px(t) >= MinPx, $"{d}일차 {(tab == 0 ? "주민등록 DB" : "범죄 DB")} \"{t?.text}\" {(t == null ? 0 : t.cachedTextGenerator.lineCount)}줄 {(t == null ? 0 : Px(t))}px");
                            seen.Add($"{t?.text} {(t == null ? "" : R(Scr(t.rectTransform)) + Px(t))} / {string.Join(",", _termContent.GetComponentsInChildren<Image>().Select(i => i.name + i.sprite?.name + R(Scr(i.rectTransform))))}");
                            ck.Fonts($"{d}일차 {kind} {(tab == 0 ? "주민등록 DB" : "범죄 DB")}", _termContent.transform);
                        }
                        ck.Expect(seen.Distinct().Count() == 1, $"{d}일차 {kind} 표시 방식 {seen.Distinct().Count()}가지 (탭 {seen.Count}개: 글 · 자리 · 그림 비교)");
                    }
                }

            if (On("glow"))
            {
                Enter(argDay > 0 ? argDay : 1); StopTalk();
                _vi = argVisitor > 0 ? Mathf.Min(argVisitor, _visitors.Count) - 1 : _visitors.FindIndex(v => !IsStory(v) && !v.PassMissing);
                ShowVisitor(); StopTalk();
                yield return new WaitForSeconds(settle);
                SetInspect(true);
                OnCellClicked(_boothCell);
                yield return ck.Shot("glow_pick");
                ck.Expect(_boothCell.Glow.gameObject.activeSelf && !_boothCell.Glow.fillCenter, "초상을 고르면 띠만 보임 (안은 비움)");
                Paint(_boothCell, 2);
                yield return ck.Shot("glow_bad");
                Paint(_boothCell, 0);
                SetInspect(false);
            }

            log.AppendLine($"끝: 실패 {ck.Fails} · {MinPx}px 미만 글자 {ck.Below}");
            yield return EndCheck(dir, "c280check_log.txt", log);
        }
    }
}
