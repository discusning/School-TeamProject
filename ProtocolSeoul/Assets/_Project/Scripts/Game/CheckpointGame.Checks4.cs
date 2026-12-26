using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace ProtocolSeoul.Game
{
    // 확인 실행 4: C226 받은 QA(261222 윤신재) 바로 수정 확인 (-qafixcheck <폴더>)
    //   장면 (일차 · 이름): 4 manual (사유서 이름 줄) · 4 kang (강00 대사 · 로그 이름) · 2 nopass (통행증 없는 방문자 로그 이름) ·
    //   8 intro · 9 intro (하루 시작 문구) · 1 intro (날짜 " · ") · 1 newgame (새 게임 → 일차 선택 뒤 비움) · 8 toolbox (청진기 뺌) ·
    //   6~10 cert (소견서 빈 줄 · 사진 · 맥박 · 체온 · 혈압 숫자) · 2 settle (판정 띠 · 정산 괄호)
    //   -day N 으로 그 일차 장면만, -visitor K 로 그 일차 K번째 방문자 (cert · nopass · settle 띠 · newgame), -stay 로 창을 남김
    public partial class CheckpointGame
    {
        IEnumerator QaFixCheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var ck = new CheckLog(dir);
            var log = ck.Log;
            ck.ShotStyle(indent: "  ");
            int argDay = ArgInt("-day", 0), argVisitor = ArgInt("-visitor", 0);
            bool stay = HasArg("-stay");
            bool On(int d) => argDay <= 0 || argDay == d;
            int Paren(string s) => s == null ? 0 : s.Count(ch => ch == '(' || ch == ')');
            List<string> LogTexts() => _logContent.GetComponentsInChildren<Text>(true).Select(t => $"{t.transform.parent.name}/{t.name}={t.text}").ToList();
            List<string> LogWho() => _logContent.GetComponentsInChildren<Text>(true).Where(t => t.name == "Who").Select(t => t.text).ToList();
            // K번째 방문자 (1부터). 없으면 조건에 맞는 첫 일반 방문자, 그래도 없으면 kind 방문자를 만들어 그 자리에 넣음
            int Pick(Func<Visitor, bool> want, ErrorKind kind)
            {
                // C241: -visitor K는 그 방문자가 조건에 맞을 때만 씀 (전에는 무조건 써서 -visitor 1이면 통행증 낸 첫 방문자로 확인함)
                if (argVisitor >= 1 && argVisitor <= _visitors.Count)
                {
                    if (want(_visitors[argVisitor - 1])) return argVisitor - 1;
                    log.AppendLine($"  -visitor {argVisitor}번째 {_visitors[argVisitor - 1].Pass.Name}는 조건에 안 맞아 맞는 방문자를 찾음");
                }
                int k = _visitors.FindIndex(v => !IsStory(v) && want(v));
                if (k >= 0) return k;
                var made = MakeVisitor(kind, _seed * 7 + Day.Day, want);
                k = _visitors.FindIndex(v => !IsStory(v));
                if (made != null && k >= 0) { _visitors[k] = made; log.AppendLine($"  {Day.DayLabel}에 {kind} 방문자가 없어 {k + 1}번째 자리에 만들어 넣음"); }
                return Mathf.Max(0, k);
            }
            void Show(int k) { StopTalk(); _vi = k; ShowVisitor(); }
            yield return null; yield return null;
            log.AppendLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] C226 받은 QA 261222 바로 수정 확인 · seed {_seed} / 화면 {Screen.width}x{Screen.height} / 글자 기준 {MinPx}px");

            // ① 버그 1: 1주차 3~5일 매뉴얼 "입성 사유서 | 사유서 이름이 DB와 다른가? | 거부"
            string nameRow = MRow("입성 사유서", "사유서 이름이 DB와 다른가?", "거부");
            foreach (int d in Enumerable.Range(1, _days.Count))
                if (On(d)) ck.Expect(ManualItems(_days[d - 1]).Any(x => x.text == nameRow) == _days[d - 1].Has(ErrorKind.EntryNameMismatch), $"{d}일차 매뉴얼 사유서 이름 줄 {(ManualItems(_days[d - 1]).Any(x => x.text == nameRow) ? "있음" : "없음")} (사유서 이름 규칙 {_days[d - 1].Has(ErrorKind.EntryNameMismatch)})");
            foreach (int md in new[] { 3, 4, 5 }) if (On(md))
            {
                log.AppendLine($"── ① {Fmt.DayName(md)} 매뉴얼 (3일은 새 줄이라 맨 위 · 4 · 5일은 표 아래쪽)");
                Enter(md); StopTalk();
                _termTab = 1; RebuildTerminal();
                yield return ck.Shot($"{md}일차_매뉴얼_사유서이름");
                var cells = _termContent.parent.GetComponentsInChildren<Text>(true).Select(t => t.text).ToList();
                ck.Expect(cells.Contains("사유서 이름이 DB와 다른가?"), $"{Fmt.DayName(md)} 매뉴얼 화면에 \"사유서 이름이 DB와 다른가?\" 칸");
                ck.Fonts($"{Fmt.DayName(md)} 매뉴얼", _termContent.parent);
            }

            // ② 버그 4 · 5: 1주차 4일 강00의 사례 (3일차 진00 거부) — 대사 "장난감같이 다뤄지다" · 로그 이름 강00
            if (On(4))
            {
                log.AppendLine("── ② 1주차 4일 강00");
                StopTalk(); ChooseDay(3); _jinChoice = "거부"; StartDay(); StopTalk();
                int k = _visitors.FindIndex(v => v.Story == VisitorGenerator.KangThanks);
                ck.Expect(k >= 0, $"1주차 4일 강00의 사례 {k + 1}번째");
                if (k >= 0)
                {
                    Show(k);
                    yield return SkipTalk();
                    SetLog(true);
                    yield return ck.Shot("4일_강00_대사_로그이름", 0.5f);
                    var who = LogWho();
                    var texts = LogTexts();
                    log.AppendLine($"  로그: {string.Join(" / ", texts)}");
                    ck.Expect(texts.Any(t => t.Contains("장난감같이 다뤄지다 살해당했소")) && !texts.Any(t => t.Contains("장난처럼")), "강00 대사 \"장난감같이 다뤄지다 살해당했소\"");
                    ck.Expect(who.Contains(ResidentDatabase.KangName) && !who.Contains("방문자"), $"강00 로그 이름 [{string.Join(", ", who.Distinct())}]");
                    ck.Fonts("1주차 4일 대화 로그", _logPanel);
                    SetLog(false);
                }
            }

            // ③ 버그 5: 1주차 2일 통행증 없는 방문자 — 로그 이름
            if (On(2))
            {
                log.AppendLine("── ③ 1주차 2일 통행증 없는 방문자");
                Enter(2); StopTalk();
                // C241: 이 seed 2일차에 통행증 없는 방문자가 없으면 있는 seed로 바꿔 다시 들어감 (방문자를 만들어 끼우지 않음)
                if (!_visitors.Any(v => !IsStory(v) && v.PassMissing))
                {
                    int was = _seed;
                    for (int s = 1; s <= 200 && !_visitors.Any(v => !IsStory(v) && v.PassMissing); s++) { _seed = was + s; Enter(2); StopTalk(); }
                    log.AppendLine($"  seed {was} 2일차에 통행증 없는 방문자가 없어 seed {_seed}로 바꿈");
                }
                int k = Pick(v => v.PassMissing, ErrorKind.PassMissing);
                Show(k);
                yield return null;
                SetLog(true);
                yield return ck.Shot("2일_통행증없음_로그이름", 0.4f);
                var who = LogWho();
                log.AppendLine($"  {k + 1}번째 {V.Pass.Name} 통행증 냄 {!V.PassMissing} / 로그 이름 [{string.Join(", ", who)}]");
                ck.Expect(V.PassMissing && who.Contains(V.Pass.Name) && !who.Contains("방문자"), $"통행증 없는 방문자 로그 이름 = {V.Pass.Name}");
                ck.Fonts("1주차 2일 대화 로그", _logPanel);
                SetLog(false);
            }

            // ④ 버그 7 · 글자: 하루 시작 창 (1일 날짜 " · " · 2주차 3일 온도계 · 2주차 4일 범죄DB 처분 결과 칸)
            foreach (int d in new[] { 1, 8, 9 })
            {
                if (!On(d)) continue;
                log.AppendLine($"── ④ {Fmt.DayName(d)} 하루 시작 창");
                StopTalk(); ChooseDay(d - 1);
                yield return ck.Shot($"{d}일차_하루시작", 0.4f);
                var tx = _overlay.GetComponentsInChildren<Text>(true).Where(t => !string.IsNullOrEmpty(t.text)).ToList();
                string title = tx.FirstOrDefault(t => t.name == "Title")?.text, brief = tx.FirstOrDefault(t => t.name == "Brief")?.text;
                log.AppendLine($"  제목 \"{title}\" / 안내 \"{brief?.Replace("\n", " / ")}\"");
                ck.Expect(title == $"{Fmt.DayName(d)} · {Fmt.Date(GameCalendar.DateOf(d))}" && _header.text == title, $"{d}일차 하루 시작 창 · 위쪽 날짜 \"{title}\" (하이픈 없음)");
                if (d == 8) ck.Expect(brief != null && brief.Contains("다시 재서 정상이면 통과 · 그대로면 거부 · 40.0 이상 사살") && !brief.Contains("정상온도"), "2주차 3일 온도계 설명 문구");
                if (d == 9) ck.Expect(brief != null && brief.Contains("범죄DB에 처분 결과 칸 추가") && !brief.Contains("범죄DB 추가"), "2주차 4일 \"범죄DB에 처분 결과 칸 추가\"");
                ck.Expect(Paren(brief) == 0, $"{d}일차 안내 글 괄호 {Paren(brief)}개");
                ck.Fonts($"{d}일차 하루 시작 창", _overlay);
            }

            // ⑤ 버그 7: 판을 하다가 처음으로 → 새 게임 → 일차 선택 → 하루 시작 창 뒤 검문소가 비어 있음
            if (On(1))
            {
                log.AppendLine("── ⑤ 처음으로 → 새 게임 → 일차 선택");
                Enter(1); StopTalk();
                Show(Mathf.Min(1, _visitors.Count - 1));
                yield return null;
                log.AppendLine($"  판 중: 얼굴 {_boothFace.childCount} · 대사 \"{_speech.text}\" · 서류 {_tray.childCount} · 로그 {_logContent.childCount} · 시계 {_clock.text}");
                GoHome();
                ShowStartScreen(true);
                ChooseDay(0);
                yield return ck.Shot("새게임_일차선택_하루시작", 0.4f);
                log.AppendLine($"  하루 시작 창 뒤: 얼굴 {_boothFace.childCount} · 대사 \"{_speech.text}\" · 서류 {_tray.childCount} · 로그 {_logContent.childCount} · 단말기 {_termContent.childCount} · 방문자 수 \"{_counter.text}\" · 시계 {_clock.text}");
                ck.Expect(_boothFace.childCount == 0 && _speech.text == "" && _tray.childCount == 0 && _logContent.childCount == 0 && _termContent.childCount == 0 && _clock.text == ClockText(0), "새 게임 일차 선택 뒤 이전 판 얼굴 · 대사 · 서류 · 로그 · 단말기 없음, 시계 08:00");
                // C265: 전에는 서류가 1장 이상이어야 통과 → 첫 방문자가 통행증을 안 낸 seed(4242 박다은)에서 정상 동작인데 실패로 나옴.
                //   지금: 낸 서류와 탁자 서류가 똑같아야 통과 (통행증을 냈으면 1장, 안 냈으면 0장. 1일차 서류는 통행증뿐).
                //   이 seed의 첫 방문자를 본 뒤, 반대 경우(냄 ↔ 안 냄)가 첫 방문자인 seed로도 봄 → "서류가 다시 나옴"은 어느 seed로 켜도 늘 확인됨.
                //   실제 게임처럼 걸어 들어오는 움직임을 켜고 봄. -visitor K면 그 방문자도
                bool walkWas = _walkOn;
                int seedWas = _seed;
                _walkOn = true;
                IEnumerator Booth(string who)
                {
                    int want = V.PassMissing ? 0 : 1;
                    ck.Expect(V.PassMissing == (V.Planted == ErrorKind.PassMissing), $"{who} {V.Pass.Name}: 통행증 {(V.PassMissing ? "안 냄" : "냄")} = 심은 오류 {V.Planted}");
                    yield return ck.Shot($"{who}_직후", 0.1f);
                    yield return new WaitForSeconds(VisitorWalk.EnterTime + DropTime + 0.3f);
                    var img = FaceView.LastTopImage;
                    ck.Expect(_boothFace.childCount > 0 && img != null && img.sprite != null && img.color == Color.white && Mathf.Abs(FaceView.LastTop.anchoredPosition.x) < 1f && !_entering, $"{who} 얼굴 다시 나옴 (초상 {V.Face.Portrait} · 그림 {(img != null && img.sprite != null ? img.sprite.name : "없음")}, 제자리 · 원래 색)");
                    var tray = Scr(_tray);
                    int seen = _smallDocs.Count(d => d != null && d.gameObject.activeInHierarchy && tray.Contains(Scr(d).center));
                    ck.Expect(_tray.childCount == want && seen == want && _docKinds.Count(x => x == Doc.Pass) == want, $"{who} 탁자 서류 {_tray.childCount}장 (보임 {seen}) = 낸 서류 {want}장");
                    ck.Expect(_speech.text == V.Line && _logContent.childCount > 0 && _passBtn.interactable, $"{who} 대사 \"{_speech.text}\" · 로그 {_logContent.childCount} · 판정 버튼 켜짐 {_passBtn.interactable}");
                    yield return ck.Shot($"{who}_들어온뒤", 0.1f);
                }
                StartDay();
                yield return null;
                bool firstMissing = V.PassMissing;
                yield return Booth("첫방문자");
                if (argVisitor >= 1 && argVisitor <= _visitors.Count) { Show(argVisitor - 1); yield return null; yield return Booth($"{argVisitor}번째방문자"); }
                // 반대 경우: 다른 seed로 처음으로 → 새 게임 → 일차 선택 → 근무 시작
                int other = Enumerable.Range(1, 500).Select(s => seedWas + s).FirstOrDefault(s => new VisitorGenerator(_db, s * 31 + 1).GenerateDay(_days[0])[0].PassMissing != firstMissing);
                ck.Expect(other != 0, $"첫 방문자가 통행증을 {(firstMissing ? "낸" : "안 낸")} seed {other}");
                if (other != 0)
                {
                    GoHome();
                    ShowStartScreen(true);
                    _seed = other;
                    ChooseDay(0);
                    yield return null;
                    ck.Expect(_boothFace.childCount == 0 && _tray.childCount == 0, $"seed {other} 하루 시작 창 뒤 얼굴 · 서류 없음");
                    StartDay();
                    yield return null;
                    ck.Expect(V.PassMissing != firstMissing, $"seed {other} 첫 방문자 {V.Pass.Name} 통행증 {(V.PassMissing ? "안 냄" : "냄")}");
                    yield return Booth("다른seed_첫방문자");
                }
                StopTalk(); StopWalk();
                _walkOn = walkWas;
                _seed = seedWas;
            }

            // ⑥ 버그 8: 2주차 3일 소품 상자에서 청진기 뺌
            if (On(8))
            {
                log.AppendLine("── ⑥ 2주차 3일 소품 상자");
                Enter(8); StopTalk();
                OpenToolBox();
                yield return ck.Shot("8일차_소품상자", 0.4f);
                ck.Expect(_thermoHot.gameObject.activeSelf && !_stethoHot.gameObject.activeSelf, $"온도계 칸 보임 {_thermoHot.gameObject.activeSelf} · 청진기 칸 보임 {_stethoHot.gameObject.activeSelf}");
                var boxTexts = _toolBox.GetComponentsInChildren<Text>(false).Select(t => t.text).ToList();
                ck.Expect(!boxTexts.Any(t => t.Contains("청진기") || t.Contains("준비 중")), $"상자 안 글자 [{string.Join(" / ", boxTexts.Where(t => t != "").Select(t => t.Replace("\n", " ")))}]");
                ck.Fonts("2주차 3일 소품 상자", _toolBox);
                CloseToolBox();
            }

            // ⑦ 버그 8 · 글자: 소견서. C242: 2주차 1~5일 모두, 판정 전 맥박 · 체온 · 혈압도 숫자 (고를 수 있는 칸은 체온 7 · 맥박 9 · 혈압 10일차~)
            foreach (int d in new[] { 6, 7, 8, 9, 10 })
            {
                if (!On(d)) continue;
                log.AppendLine($"── ⑦ {Fmt.DayName(d)} 검역 소견서");
                Enter(d); StopTalk();
                int k = Pick(v => v.Cert != null, ErrorKind.None);
                Show(k);
                yield return null;
                int ci = _docKinds.IndexOf(Doc.Cert);
                ck.Expect(ci >= 0, $"{k + 1}번째 {V.Pass.Name} 소견서 있음");
                if (ci < 0) continue;
                OpenDoc(ci);
                yield return ck.Shot($"{d}일차_소견서", 0.8f);
                var card = _docContent.GetComponentsInChildren<RectTransform>(true).FirstOrDefault(r => r.name == "Card");
                var names = card == null ? new List<string>() : card.GetComponentsInChildren<Transform>(true).Select(t => t.name).ToList();
                var texts = card == null ? new List<Text>() : card.GetComponentsInChildren<Text>(true).Where(t => !string.IsNullOrEmpty(t.text)).ToList();
                string Label(int i) => texts.FirstOrDefault(t => t.name == "Label" + i)?.text;
                log.AppendLine($"  줄 이름: {string.Join(" · ", Enumerable.Range(0, 7).Select(i => $"{i}={Label(i) ?? "없음"}"))}");
                log.AppendLine($"  글자: {string.Join(" / ", texts.Select(t => t.text.Replace("\n", " ")))}");
                ck.Expect(Label(5) == "검사일" && texts.Any(t => t.text == Fmt.Date(V.Cert.TestDate)), $"혈압 아래 줄 5 = 검사일 ({Fmt.Date(V.Cert.TestDate)}), 이름 없는 빈 줄 없음");
                ck.Expect((card?.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == "Photo")?.childCount ?? 0) > 0, "사진 칸에 방문자 사진 (그림자 아님)");
                {
                    var q = V.Cert;
                    string RowText(int i, Field f, string name = "Value")
                    {
                        var cell = _cells.FirstOrDefault(c => c.Src == Source.Quarantine && c.Field == f);
                        var row = cell != null ? cell.Bg.transform : card?.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == "Row" + i); // 판정 전 줄 (Card 안쪽 칸 아래에 있음)
                        return row?.Find(name)?.GetComponent<Text>()?.text;
                    }
                    string p = RowText(2, Field.Pulse), t = RowText(3, Field.Temp), b1 = RowText(4, Field.BloodPressure), b2 = RowText(4, Field.BloodPressure, "Value2");
                    bool Can(Field f) => _cells.Any(c => c.Src == Source.Quarantine && c.Field == f);
                    ck.Expect(!texts.Any(x => x.text.Contains("준비 중")) && !names.Contains("BpSlashCover"), "소견서 \"(준비 중)\" 0 · 혈압 \"/\" 덮개 없음");
                    ck.Expect(p == Fmt.Pulse(q.Pulse) && (q.Pulse <= 0 || p.EndsWith("회/분")), $"맥박 \"{p}\"");
                    ck.Expect(t == Fmt.Temp(q.TempX10), $"체온 \"{t}\"");
                    ck.Expect(b1 == (q.Systolic > 0 ? q.Systolic.ToString() : "-") && b2 == (q.Diastolic > 0 ? q.Diastolic.ToString() : "-"), $"혈압 두 막대 \"{b1}\" / \"{b2}\"");
                    ck.Expect(Can(Field.Temp) == (d >= 7) && Can(Field.Pulse) == (d >= 9) && Can(Field.BloodPressure) == (d >= 10), $"고를 수 있는 칸: 체온 {Can(Field.Temp)} · 맥박 {Can(Field.Pulse)} · 혈압 {Can(Field.BloodPressure)}");
                    ck.Expect((d >= 7 || Rules.TempNormal(q.TempX10)) && (d >= 9 || Rules.PulseVerdict(q.Pulse) == Verdict.Pass) && (d >= 10 || Rules.BpVerdict(q.Systolic) == Verdict.Pass), "판정 전 값은 통과 범위");
                }
                ck.Expect(!texts.Any(t => t.text.Contains("검역소견서")), "소견서 글자 띄어쓰기 \"검역 소견서\"");
                ck.Fonts($"{d}일차 검역 소견서", _docView);
                CloseDoc();
            }

            // ⑧ 글자: 판정 띠 · 정산 괄호 (1주차 2일 날짜 오류 방문자를 일부러 틀림 → 띠, 나머지는 정답 → 정산)
            if (On(2))
            {
                log.AppendLine("── ⑧ 1주차 2일 판정 띠 · 정산");
                Enter(2); StopTalk();
                int wrong = Pick(v => v.Reason == ErrorKind.PassDateWrong, ErrorKind.PassDateWrong);
                foreach (var e in new[] { ErrorKind.OutsiderAppearance, ErrorKind.PassDateWrong })
                    ck.Expect(Paren(Fmt.ErrorText(e)) == 0, $"이유 글 괄호 0: \"{Fmt.ErrorText(e)}\"");
                for (int i = 0; i < _visitors.Count; i++)
                {
                    Show(i);
                    yield return null;
                    var pick = i == wrong ? (V.Correct == Verdict.Pass ? Verdict.Deny : Verdict.Pass) : V.Correct;
                    Decide(pick);
                    if (i == wrong)
                    {
                        yield return ck.Shot("2일차_판정띠", 0.4f);
                        log.AppendLine($"  띠: \"{_verdictText.text}\" / \"{_verdictWhy?.text}\"");
                        ck.Expect(Paren(_verdictText.text) + Paren(_verdictWhy?.text) == 0, "판정 띠 괄호 0");
                        ck.Fonts("1주차 2일 판정 띠", _verdictBand.transform);
                    }
                    StopLeave();
                }
                _vi = _visitors.Count;
                ShowSettlement();
                yield return ck.Shot("2일차_정산", 0.4f);
                var st = _overlay.GetComponentsInChildren<Text>(true).Where(t => !string.IsNullOrEmpty(t.text)).ToList();
                var names = st.Where(t => t.name == "Name").Select(t => t.text).ToList();
                var sum = st.FirstOrDefault(t => t.name == "Sum")?.text;
                log.AppendLine($"  정산 이름: {string.Join(", ", names)} / 합계: \"{sum?.Replace("\n", " / ")}\"");
                ck.Expect(names.All(n => Paren(n) == 0) && Paren(sum) == 0, "정산 이름 · 합계 괄호 0 (누적 · 통행증 없음)");
                ck.Expect(st.Where(t => t.name == "Why").All(t => Paren(t.text) == 0), "정산 이유 글 괄호 0 (외부인 · 받은 날만 입성 가능)");
                ck.Fonts("1주차 2일 정산", _overlay);
                CloseOverlay();
            }

            log.AppendLine($"── 끝: 실패 {ck.Fails} · 글자 {MinPx}px 미만 {ck.Below}");
            yield return EndCheck(dir, "qafixcheck.txt", log, stay);
        }
    }
}
