using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace ProtocolSeoul.Game
{
    // 확인 실행 9: C250 받은 QA(261222 윤신재 2차) 바로 고칠 5건 (-c250check <폴더>)
    //   장면: db (통행증 없는 방문자의 주민등록 · 범죄 DB 글) · face (초상 30장 일반 · 반전 · 목 김 얼굴, -portrait N) · ending (엔딩 화면마다 괄호 · 대괄호 글 0) · seed (새 게임 · 불러오기 seed)
    //   -scene 이름 으로 한 장면만, -day N 으로 그 일차 (face 기본 3일차, db 기본 2 · 4 · 9일차, ending은 그 일차 정산만), -visitor K 로 K번째 방문자 (db: 통행증 없는 방문자일 때만)
    //   -seed 를 같이 주면 seed 장면은 "새 게임도 같은 seed"를, 안 주면 "새 게임마다 다른 seed"를 확인
    public partial class CheckpointGame
    {
        // 부스 초상 그림의 줄(위 0 → 아래 1)이 화면에 그려지는 y (px). 목 늘림 · 크기 · 올림 포함
        static float BoothRow(float row)
        {
            var rt = FaceView.LastTopImage.rectTransform; var shape = rt.GetComponent<BoothPortrait>();
            return rt.TransformPoint(new Vector3(0f, rt.rect.yMax - rt.rect.height * BoothPortrait.MapRow(row, shape.Rows, shape.Extra), 0f)).y;
        }

        // 머리 끝이 초상 칸 안, 턱 끝(겹턱 포함)이 인물 창 틀 아래 테두리 위
        bool BoothFaceFits(out string text)
        {
            var rows = FaceView.RowsOf(V.Face.Portrait);
            Rect win = Scr(_boothFace), frame = Scr(_boothCell.Frame.rectTransform);
            var art = _boothCell.Frame.sprite;
            float ledge = frame.yMin + frame.height * art.border.y / art.rect.height;
            float head = win.yMax - BoothRow(rows.Top), chin = BoothRow(rows.Show) - ledge;
            text = $"[머리 위 {head:0}px · 턱 끝 아래 {chin:0}px · 크기 {Mathf.Abs(FaceView.LastTopScale.y) * 100f:0}%]";
            return head >= -0.5f && chin >= 4f;
        }

        IEnumerator C250CheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var ck = new CheckLog(dir);
            var log = ck.Log;
            ck.ShotStyle(indent: "  ");
            string scene = ArgStr("-scene");
            int argDay = ArgInt("-day", 0), argVisitor = ArgInt("-visitor", 0);
            bool On(string s) => scene == null || scene == s;
            string Names() => string.Join(",", _visitors.Select(v => $"{v.Pass.Name}/{v.Planted}"));
            yield return null; yield return null;
            log.AppendLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] C250 확인 · seed {_seed} (고정 {_fixedSeed.HasValue}) / 화면 {Screen.width}x{Screen.height} / 글자 기준 {MinPx}px");

            if (On("db"))
            {
                foreach (int d in argDay > 0 ? new[] { argDay } : new[] { 2, 4, 9 })
                {
                    Enter(d); StopTalk();
                    int k = argVisitor >= 1 && argVisitor <= _visitors.Count && _visitors[argVisitor - 1].PassMissing ? argVisitor - 1 : _visitors.FindIndex(v => !IsStory(v) && v.PassMissing);
                    if (k < 0)
                    {
                        k = _visitors.FindIndex(v => !IsStory(v));
                        _visitors[k] = MakeVisitor(ErrorKind.PassMissing, _seed);
                        log.AppendLine($"  {d}일차에 통행증 없는 방문자가 없어 {k + 1}번째 자리에 만들어 넣음");
                    }
                    _vi = k; ShowVisitor(); StopTalk();
                    log.AppendLine($"── ① {Day.DayLabel} {k + 1}번째 {Who(V)} 말 \"{V.Line}\" · 정답 {V.Correct} ({V.Reason})");
                    ck.Expect(V.Correct == Verdict.Deny && V.Reason == ErrorKind.PassMissing, "정답 거부 · 이유 임시통행증이 없음 그대로");
                    foreach (int tab in CrimeTabDay ? new[] { 0, 2 } : new[] { 0 })
                    {
                        _termTab = tab; RebuildTerminal();
                        yield return ck.Shot($"db_day{d}_{(tab == 0 ? "resident" : "crime")}");
                        string all = string.Join(" / ", _termContent.GetComponentsInChildren<Text>().Select(t => t.text.Replace("\n", " ")));
                        ck.Expect(all.Contains(NoPassText) && !all.Contains("등록되지 않은"), $"{(tab == 0 ? "주민등록 DB" : "범죄 DB")} 글 [{all}]");
                        ck.Fonts($"{d}일차 통행증 없음 {(tab == 0 ? "주민등록 DB" : "범죄 DB")}", _termContent.transform);
                    }
                    _termTab = 0;
                    // DB에 없는 사람은 전과 같은 글
                    if (d != 2) continue;
                    var none = MakeVisitor(ErrorKind.NotInDatabase, _seed, v => !v.PassMissing);
                    if (none == null) { ck.Expect(false, "DB 미등록 방문자 만듦"); continue; }
                    _visitors[k] = none; ShowVisitor(); StopTalk();
                    yield return ck.Shot("db_day2_not_registered");
                    ck.Expect(_termContent.GetComponentsInChildren<Text>().Any(t => t.text.Contains("등록되지 않은 이름입니다.")), "DB에 없는 사람은 \"등록되지 않은 이름입니다.\" 그대로");
                }
            }

            if (On("face"))
            {
                // 재작업: 초상 30장 × 일반 · 반전 · 목 김. -portrait N 으로 한 장만, -visitor K 로 그 자리에 세움
                int only = ArgInt("-portrait", 0);
                int sw = ArgInt("-facew", 0), sh = ArgInt("-faceh", 0); // 창 크기를 바꿔 확인 (예: 2560 1080 · 1440 1080)
                if (sw > 0 && sh > 0) { Screen.SetResolution(sw, sh, FullScreenMode.Windowed); yield return new WaitForSeconds(1f); log.AppendLine($"  창 {Screen.width}x{Screen.height}"); }
                Enter(argDay > 0 ? argDay : 3); StopTalk();
                int at = argVisitor >= 1 && argVisitor <= _visitors.Count && !IsStory(_visitors[argVisitor - 1]) ? argVisitor - 1 : _visitors.FindIndex(v => !IsStory(v));
                _vi = at; ShowVisitor(); StopTalk();
                yield return new WaitForSeconds(2f); // 하루 시작 어두운 화면이 걷힌 뒤
                for (int id = 1; id <= 30; id++)
                {
                    if (only > 0 && only != id) continue;
                    var spot = new Vector2[2]; // 턱 끝 자리: 일반 · 목 김
                    foreach (var (kind, eye, neck) in new[] { ("normal", 0, 0), ("mirror", 1, 0), ("neck", 0, 1) })
                    {
                        V.Face = new Face(0, 0, eye, neck, id);
                        ShowVisitor(); StopTalk(); StopWalk();
                        FaceView.LastTop.anchoredPosition = Vector2.zero; FaceView.LastTopImage.color = Color.white; FaceView.LastTopImage.rectTransform.localScale = FaceView.LastTopScale;
                        yield return ck.Shot($"face_p{id:00}_{kind}", 0.1f);
                        bool fits = BoothFaceFits(out string fit);
                        ck.Expect(fits, $"p{id:00} {kind} {fit}");
                        if (kind != "mirror") spot[neck] = new Vector2(BoothRow(FaceView.RowsOf(id).Top), BoothRow(FaceView.RowsOf(id).Chin));
                    }
                    float up = spot[1].y - spot[0].y;
                    ck.Expect(Mathf.Abs(up) <= _boothFace.rect.height * _boothFace.lossyScale.y * 0.12f, $"p{id:00} 목 김 턱 끝이 일반보다 {up:0}px 위 · 머리 끝 {spot[1].x - spot[0].x:0}px (창 높이 12% 안)");
                }
            }

            if (On("ending"))
            {
                IEnumerator Clean(string name)
                {
                    yield return ck.Shot("ending_" + name);
                    var bad = _overlay.GetComponentsInChildren<Text>().Select(t => t.text).Where(t => t.IndexOfAny("()[]".ToCharArray()) >= 0 || t.Contains("엔딩 조건 ") || t.Contains("루트")).ToList();
                    ck.Expect(bad.Count == 0, $"{name} 괄호 · 대괄호 메모 {bad.Count}줄 {string.Join(" / ", bad)}");
                    ck.Fonts(name, _overlay);
                }
                // 그 일차 정산을 끝난 화면으로 띄움. wrong = 모두 틀리게 (퇴출)
                void Settle(int day, bool wrong, string jin = null, Verdict? kang = null, Action<Week2State> w2 = null)
                {
                    CloseOverlay();
                    Enter(day); StopTalk();
                    w2?.Invoke(_w2);
                    if (jin != null && day == 4) { _jinChoice = jin; SetupDay(); }
                    foreach (var v in _visitors)
                    {
                        if (IsWeek2(v)) continue;
                        if (v.Story == VisitorGenerator.KangThanks) { _kangThanked = true; continue; }
                        if (v.Story == VisitorGenerator.KangForged) { _kangChoice = kang; _ledger.Record(v, kang ?? Verdict.Deny); continue; }
                        if (v.Story == "jin") { _jinChoice = jin; _ledger.Record(v, jin == "통과" ? Verdict.Pass : Verdict.Deny); continue; }
                        _ledger.Record(v, !wrong ? v.Correct : v.Correct == Verdict.Pass ? Verdict.Deny : Verdict.Pass);
                    }
                    ShowSettlement();
                    if (wrong) ck.Expect(_ledger.Fired, $"{day}일차 퇴출 정산 (실수 {_ledger.Mistakes})");
                }
                if (argDay <= 0 || argDay == 4)
                {
                    Enter(4); StopTalk();
                    ShowKangSuicide(); yield return Clean("suicide");
                    CloseOverlay(); ShowBombEnding(); yield return Clean("bomb");
                }
                var list = new List<(string name, int day, Action run)>
                {
                    ("fired_day1", 1, () => Settle(1, true)),
                    ("fired_day3_jin_pass", 3, () => Settle(3, true, "통과")),
                    ("fired_day3_jin_deny", 3, () => Settle(3, true, "거부")),
                    ("fired_day4_thanks", 4, () => Settle(4, true, "거부")),
                    ("fired_day4_kang_pass", 4, () => Settle(4, true, "통과", Verdict.Pass)),
                    ("fired_day4_kang_deny", 4, () => Settle(4, true, "통과", Verdict.Deny)),
                    ("fired_day6_trade", 6, () => Settle(6, true, w2: w => w.HanTrade = 1)),
                    ("fired_day7_kim", 7, () => Settle(7, true, w2: w => w.KimAnswer = 2)),
                    ("fired_day8_hide", 8, () => Settle(8, true, w2: w => w.ParkHide = 1)),
                    ("fired_day8_nohide", 8, () => Settle(8, true, w2: w => w.ParkHide = 0)),
                    ("fired_day9_notcome", 9, () => Settle(9, true)),
                    ("fired_day9_noshare", 9, () => Settle(9, true, w2: w => { w.HanTrade = 1; w.HanShare = 0; })),
                    ("last_day10", 10, () => Settle(10, false, w2: w => { w.HanTrade = 1; w.ParkHide = 0; w.GovMet = true; })),
                };
                foreach (var (name, day, run) in list)
                {
                    if (argDay > 0 && argDay != day) continue;
                    run();
                    yield return Clean(name);
                }
                CloseOverlay();
            }

            if (On("seed"))
            {
                var seeds = new List<int>(); var rosters = new List<string>();
                void Note(string how) { StartDay(); StopTalk(); seeds.Add(_seed); rosters.Add(Names()); log.AppendLine($"  {how}: seed {_seed} · {Names()}"); }
                for (int i = 0; i < 4; i++) { GoHome(); Press("NewGame"); Press("Day1"); Note($"새 게임 {i + 1}"); }
                CloseOverlay(); ShowBombEnding(); Press("Restart"); Note("자폭 엔딩 → 처음부터 다시");
                foreach (var v in _visitors) _ledger.Record(v, v.Correct == Verdict.Pass ? Verdict.Deny : Verdict.Pass);
                ShowSettlement(); Press("Next"); Note("퇴출 → 처음부터 다시");
                int kinds = seeds.Distinct().Count(), lists = rosters.Distinct().Count();
                if (_fixedSeed.HasValue) ck.Expect(kinds == 1 && lists == 1 && seeds[0] == _fixedSeed, $"-seed {_fixedSeed}: 새 게임 {seeds.Count}번 모두 같은 seed · 명단");
                else ck.Expect(kinds == seeds.Count && lists == rosters.Count, $"새 게임 {seeds.Count}번: seed {kinds}가지 · 명단 {lists}가지");
                // 다음 날로 이어지면 seed 그대로
                int keep = _seed;
                foreach (var v in _visitors) _ledger.Record(v, v.Correct);
                ShowSettlement(); Press("Next"); StartDay(); StopTalk();
                ck.Expect(_seed == keep && _dayIndex == 1, $"다음 날로 이어지면 seed 그대로 ({_seed})");
                // 저장 → 새 게임 → 불러오기: 저장한 seed · 명단
                var save = SaveData.FromJson(Snapshot(true).ToJson());
                save.Seed = keep ^ 1; // 다른 판의 저장
                LoadGame(save); StopTalk();
                string at = Names();
                GoHome(); Press("NewGame"); Press("Day2"); StartDay(); StopTalk();
                int fresh = _seed;
                LoadGame(save); StopTalk();
                ck.Expect(_seed == save.Seed && Names() == at, $"저장 seed {save.Seed} → 새 게임 seed {fresh} → 불러오기 seed {_seed} · 명단 같음 {Names() == at}");
                ck.Expect(_fixedSeed.HasValue ? fresh == _fixedSeed : fresh != save.Seed, "불러온 뒤 새 게임도 새 seed (-seed면 그 seed)");
            }
            log.AppendLine($"끝: 실패 {ck.Fails} · {MinPx}px 미만 글자 {ck.Below}");
            yield return EndCheck(dir, "c250check_log.txt", log, HasArg("-stay"));
        }
    }
}
