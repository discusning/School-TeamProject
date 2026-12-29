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
    // 확인 실행 17: C276 3주차 (11~15일차) 서울 · 서울지역 외 사람별 검역 소견서
    //   서류 판정 표: -judgecheck <폴더> -day 11~15 [-region seoul|outer] [-doc cert|detail|deep] [-case ok|missing|name|date|shape|nostamp] (CertCases. shape · nostamp = 도장 모양 다름 · 없음, C293)
    //   이어 하기: -c276check <폴더> -oldsave <저장 파일;저장 파일...> [-to N] (저장한 곳 → 15일차 정산. -to N이면 N일차 하루 시작 창까지)
    public partial class CheckpointGame
    {
        static (ErrorKind missing, ErrorKind name, ErrorKind date) CertKinds(Doc d) => d switch
        {
            Doc.Detail => (ErrorKind.DetailMissing, ErrorKind.DetailNameMismatch, ErrorKind.DetailNotToday),
            Doc.Deep => (ErrorKind.DeepMissing, ErrorKind.DeepNameMismatch, ErrorKind.DeepNotToday),
            _ => (ErrorKind.QuarantineMissing, ErrorKind.CertNameMismatch, ErrorKind.CertNotToday),
        };

        static ErrorKind StampKind(Doc d) => d switch { Doc.Detail => ErrorKind.DetailStampForged, Doc.Deep => ErrorKind.DeepStampForged, _ => ErrorKind.CertStampForged };
        static string StampOf(Visitor v, Doc d) => d switch { Doc.Detail => v.Detail?.Stamp, Doc.Deep => v.Deep?.Stamp, _ => v.Cert?.Stamp };

        // 지금 일차(StartDay 뒤)에서 지역 × 서류 × 정상 · 없음 · 이름 다름 · 날짜 다름 · 도장 모양 다름 · 도장 없음 방문자를 세워 탁자 서류 · 펼친 글자 · 판정을 확인
        IEnumerator CertCases(string dir, CheckLog ck, int day)
        {
            string argRegion = ArgStr("-region"), argCase = ArgStr("-case"), argDoc = ArgStr("-doc");
            var log = ck.Log;
            var table = new StringBuilder("| 일차 | 사람 | 경우 | 탁자 위 서류 | 정답 (이유) | 매뉴얼 대조 | 틀린 처분 / 맞는 처분 | 결과 |\n|:-:|---|---|---|---|---|---|:-:|\n");
            log.AppendLine($"④ {day}일차 검역 소견서 (C276)");
            foreach (bool seoul in new[] { true, false })
            {
                if (argRegion != null && argRegion != (seoul ? "seoul" : "outer")) continue;
                // 기대 서류 (3주차 원문을 직접 적음): 11 · 12일차 서울 간이 / 서울 외 간이+정밀, 13~15일차 서울 간이+정밀 / 서울 외 간이+심층
                var need = new List<Doc> { Doc.Cert };
                if (day <= 12 && !seoul || day >= 13 && seoul) need.Add(Doc.Detail);
                if (day >= 13 && !seoul) need.Add(Doc.Deep);
                var cases = new List<(string tag, string label, Doc? doc, ErrorKind kind)> { ("ok", "정상", null, ErrorKind.None) };
                foreach (var d in need)
                {
                    var (missing, name, date) = CertKinds(d);
                    string dn = d == Doc.Cert ? "간이" : d == Doc.Detail ? "정밀" : "심층";
                    cases.Add(("missing", dn + " 없음", d, missing));
                    cases.Add(("name", dn + " 이름 다름", d, name));
                    cases.Add(("date", dn + " 날짜 다름", d, date));
                    cases.Add(("shape", dn + " 도장 모양 다름", d, StampKind(d)));
                    cases.Add(("nostamp", dn + " 도장 없음", d, StampKind(d)));
                }
                foreach (var (tag, label, doc, kind) in cases)
                {
                    if (argCase != null && argCase != tag || argDoc != null && doc.HasValue && argDoc != GrabKey(doc.Value)) continue;
                    string key = $"day{day}_{(seoul ? "seoul" : "outer")}_{(doc.HasValue ? GrabKey(doc.Value) + "_" : "")}{tag}";
                    string who = seoul ? "서울사람" : "서울지역 외 사람";
                    var v = MakeVisitor(kind, _seed + day * 1000, x => !x.PassMissing && _db.FindByName(x.Pass.Name) is Resident r && ResidentDatabase.IsSeoul(r.Address) == seoul
                        && (tag is not ("shape" or "nostamp") || (StampOf(x, doc.Value) == "") == (tag == "nostamp")));
                    bool stampCase = tag is "shape" or "nostamp";
                    if (v == null) { ck.Expect(false, key + " 방문자 못 만듦"); continue; }
                    var bad = new List<string>();
                    void Want(bool ok, string what) { if (!ok) bad.Add(what); }

                    StopTalk(); _vi = 0; _visitors[0] = v; ShowVisitor();
                    yield return ck.Shot(key + "_desk", DropTime + DropStagger * 3 + 0.3f);
                    var expect = new List<Doc> { Doc.Pass, Doc.Cert, Doc.Permit };
                    expect.AddRange(need.Where(d => d != Doc.Cert));
                    if (tag == "missing") expect.Remove(doc.Value);
                    Want(_docKinds.SequenceEqual(expect) && _smallDocs.Count == expect.Count, "탁자 서류가 기대와 다름: " + string.Join(", ", expect.Select(DocName)));

                    // C293: 탁자 위 작은 소견서 — 도장이 없으면 그림의 도장을 덮음
                    foreach (var d in need.Where(_docKinds.Contains))
                        Want(_smallDocs[_docKinds.IndexOf(d)].GetComponentsInChildren<Image>().Any(x => x.name == "StampCover") == string.IsNullOrEmpty(StampOf(v, d)), $"탁자 {DocName(d)} 도장 덮개");

                    // 펼친 소견서: 이름 · 검사일 글자가 그 경우대로
                    foreach (var d in need.Where(_docKinds.Contains))
                    {
                        OpenDoc(_docKinds.IndexOf(d));
                        if (doc == null || doc == d) yield return ck.Shot($"{key}_open_{GrabKey(d)}", ZoomTime + 0.3f);
                        else yield return new WaitForSeconds(ZoomTime + 0.1f);
                        var src = d == Doc.Cert ? Source.Quarantine : d == Doc.Detail ? Source.QuarantineDetail : Source.QuarantineDeep;
                        string Cell(Field f) => _cells.FirstOrDefault(c => c.Src == src && c.Field == f && c.Bg != null)?.Bg.GetComponentsInChildren<Text>().FirstOrDefault(t => t.name == "Value")?.text;
                        bool wrongName = tag == "name" && doc == d, wrongDate = tag == "date" && doc == d;
                        Want(Cell(Field.Name) != null && (Cell(Field.Name) != Record.Name) == wrongName, $"{DocName(d)} 이름 \"{Cell(Field.Name)}\" / DB \"{Record.Name}\"");
                        Want(Cell(Field.TestDate) != null && (Cell(Field.TestDate) != Fmt.Date(Day.Today)) == wrongDate, $"{DocName(d)} 검사일 \"{Cell(Field.TestDate)}\"");
                        string stampShown = Cell(Field.Stamp) ?? "";
                        bool stampArt = _docView.GetComponentsInChildren<RectTransform>().Any(x => x.name == "StampArt"), badStamp = stampCase && doc == d;
                        Want(stampShown.Replace('\n', ' ') == (StampOf(v, d) ?? "") && stampArt == (stampShown != "") && (stampShown.Replace('\n', ' ') != Rules.GenuineStamp) == badStamp, $"{DocName(d)} 도장 \"{stampShown.Replace("\n", " ")}\" · 도장 그림 {stampArt}");
                        var texts = _docView.GetComponentsInChildren<Text>().Select(t => t.text).ToList();
                        Want(texts.Contains(CertTitle(d == Doc.Cert ? 0 : d == Doc.Detail ? 1 : 2)), $"{DocName(d)} 제목");
                        if (d != Doc.Cert) Want(!texts.Any(t => t.Contains("채혈") || t.Contains("폐") || t.Contains("PCR") || t.Contains("X-ray")), $"{DocName(d)}에 켜지 않은 검사 글자");
                        ck.Fonts($"{key} {DocName(d)}", _docView);
                        CloseDoc();
                    }
                    var all = _canvas.GetComponentsInChildren<Text>().Select(t => t.text ?? "").ToList();
                    Want(!all.Any(t => t.Contains("미제출") || t.Contains("준비 중")), "\"미제출\" · \"준비 중\" 글자");
                    ck.Fonts($"{key} 탁자", _tray);

                    // 매뉴얼 대조: 걸리는 항목 글
                    var hits = ManualItems().Select(it => (it.name, r: Contrast.Check(v, Day, _db, it.kinds, false, false))).Where(x => x.r.Found).ToList();
                    Want(kind == ErrorKind.None ? hits.Count == 0 : hits.Count > 0 && hits.All(x => x.r.Reason == kind), "매뉴얼 대조");
                    string hitText = hits.Count == 0 ? "이상 없다" : string.Join(" / ", hits.Select(x => $"{x.name}: {x.r.Text}"));

                    // 판정: 틀린 처분 → 실수 +1 · 오답 띠, 맞는 처분 → 실수 그대로
                    //   C293: 도장 위조는 신고가 정답. 나머지 세 처분을 모두 눌러 봄
                    var right = kind == ErrorKind.None ? Verdict.Pass : stampCase ? Verdict.Report : Verdict.Deny;
                    var wrongs = stampCase ? new[] { Verdict.Pass, Verdict.Deny, Verdict.Kill } : new[] { right == Verdict.Pass ? Verdict.Deny : Verdict.Pass };
                    Want(v.Correct == right && v.Reason == kind, $"정답 {v.Correct} {v.Reason}");
                    int m0 = _ledger.Mistakes, m1 = m0;
                    string band = "";
                    foreach (var wrong in wrongs)
                    {
                        if (wrong != wrongs[0]) { StopTalk(); _vi = 0; ShowVisitor(); }
                        int before = _ledger.Mistakes;
                        Decide(wrong); StopForce();
                        band = _verdictText.text + (_verdictWhy != null ? " / " + _verdictWhy.text : "");
                        m1 = _ledger.Mistakes;
                        Want(m1 == before + 1 && _verdictBand.gameObject.activeInHierarchy, $"{Name(wrong)}: 틀린 처분이 오판이 아님");
                        Want(_verdictText.text == $"경고 — 처리 {Name(wrong)}" && (kind == ErrorKind.None || band.Contains(Fmt.ErrorText(kind))), $"띠 글 \"{band}\"");
                    }
                    if (stampCase) { ck.Fonts($"{key} 띠", _verdictBand.transform); yield return ck.Shot(key + "_band"); }
                    string wrongNames = string.Join("·", wrongs.Select(Name));
                    StopTalk(); _vi = 0; ShowVisitor();
                    Decide(right); StopForce();
                    int m2 = _ledger.Mistakes;
                    Want(m2 == m1 && !_verdictBand.gameObject.activeInHierarchy, "맞는 처분이 오판");
                    string docs = string.Join(" · ", _docKinds.Select(DocName));
                    ck.Expect(bad.Count == 0, $"{day}일차 {who} {label}: {v.Pass.Name} ({Record.Address}) 서류 [{docs}] 정답 {Name(v.Correct)} ({Fmt.ErrorText(v.Reason)}) · 대조 \"{hitText}\" · {wrongNames} 실수 {m0}→{m1} \"{band}\" · {Name(right)} 실수 {m1}→{m2}{(bad.Count > 0 ? " ▶ " + string.Join(" / ", bad) : "")}");
                    table.AppendLine($"| {day} | {who} | {label} | {docs} | {Name(v.Correct)} ({Fmt.ErrorText(v.Reason)}) | {hitText} | {wrongNames} 실수 +{m1 - m0} / {Name(right)} 실수 +{m2 - m1} | {(bad.Count == 0 ? "통과" : "실패")} |");
                    yield return null;
                }
            }
            File.WriteAllText(Path.Combine(dir, "judgecheck_certs.txt"), table.ToString());
        }

        IEnumerator C276CheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var ck = new CheckLog(dir);
            var log = ck.Log;
            ck.ShotStyle(wait: 0.4f, indent: "  ");
            int to = ArgInt("-to", 0);
            yield return null;
            log.AppendLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] C276 이어 하기 / 화면 {Screen.width}x{Screen.height} / 일차 {_days.Count}개");
            ck.Expect(_days.Count == 15, $"일차 {_days.Count}개");
            int file = 0;
            foreach (string path in (ArgStr("-oldsave") ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                file++;
                var s = SaveData.Load(path);
                if (s == null) { ck.Expect(false, $"저장 파일을 못 읽음 {path}"); continue; }
                log.AppendLine($"── 저장 {SaveDataText(s)} ({path})");
                LoadFromSlot(s);
                yield return null;
                ck.Expect(_dayIndex == s.DayIndex, $"불러온 일차 {Day.DayName}");
                string w2 = s.InDay && s.VisitorIndex >= s.VisitorCount ? _w2.ToString() : null;
                var seen = new List<int>();
                bool end = false, reloaded = false;
                for (float until = Time.time + 300f; Time.time < until;)
                {
                    yield return null;
                    if (_overlay != null)
                    {
                        var names = _overlay.GetComponentsInChildren<Button>().Select(b => b.name).ToList();
                        if (names.Contains("Start"))
                        {
                            seen.Add(Day.Day);
                            if (Day.Day >= 11) { yield return ck.Shot($"s{file}_day{Day.Day}_intro"); ck.Fonts($"{Day.Day}일차 하루 시작 창", _overlay, _header.transform, _rule.transform); }
                            if (to > 0 && Day.Day >= to) { end = true; break; }
                            Press("Start");
                            if (Day.Day >= 11) { StopTalk(); ck.Expect(_visitors.All(v => v.Story == null) && _visitors.Count == 10, $"{Day.Day}일차 방문자 {_visitors.Count}명 · 스토리 인물 없음"); }
                            continue;
                        }
                        if (!names.Contains("Next")) { ck.Expect(false, $"예상 못 한 창: {OverlayTexts()}"); break; }
                        string btn = OverlayButtons();
                        int d = Day.Day;
                        yield return ck.Shot($"s{file}_day{d}_settlement");
                        ck.Expect(btn.Contains(d == 15 ? "처음부터 다시" : "다음 날"), $"{d}일차 정산: 처리 {_ledger.Entries.Count}명 · 실수 {_ledger.Mistakes} · 버튼 \"{btn}\"");
                        if (w2 != null) { ck.Expect(_w2.ToString() == w2, $"2주차 상태 그대로: {_w2}"); }
                        Press("Next");
                        if (d == 15) { ck.Expect(_dayIndex == 0, $"15일차 정산 뒤 처음으로 → {Day.DayName}"); end = true; break; }
                        ck.Expect(Day.Day == d + 1, $"{d}일차 다음 = {Day.Day}일차 ({Day.DayLabel})");
                        continue;
                    }
                    if (Day.Day == 13 && _vi == 3 && !reloaded)
                    {
                        // 3주차 중간 저장 → 불러오기: 같은 방문자 · 서류
                        reloaded = true;
                        string List() => string.Join(", ", _visitors.Select(v => $"{v.Pass.Name}/{v.Planted}/{v.Detail?.Name}/{v.Deep?.Name}/{v.Deep?.TestDate}"));
                        string before = List();
                        var mid = SaveData.FromJson(Snapshot(true).ToJson());
                        LoadGame(mid);
                        yield return null;
                        ck.Expect(Day.Day == 13 && _vi == 3 && List() == before, $"13일차 4번째 방문자에서 저장 → 불러오기: 방문자 · 서류 같음");
                    }
                    if (_talking) { _talkSkip = true; continue; }
                    if (!_decided) Decide(IsStory(V) ? Verdict.Deny : V.Correct);
                    else Next();
                }
                ck.Expect(end, $"{(to > 0 ? $"{to}일차 시작" : "15일차 정산")}까지 진행 (지난 일차 {string.Join(" → ", seen)})");
                StopTalk();
            }
            log.AppendLine($"끝: 실패 {ck.Fails} · {MinPx}px 미만 글자 {ck.Below}");
            yield return EndCheck(dir, "c276check_log.txt", log, HasArg("-stay"));
        }
    }
}
