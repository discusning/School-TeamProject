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
    // 확인 실행 1: 자동 스크린샷 · 세이브 · 일차 선택 · 단축키 · UI 그림 · 그림 적용 · 잠김 · 끌기 · 실루엣 · 초상 (C218에서 옮김)
    public partial class CheckpointGame
    {
        // ───────────── 자동 확인용 스크린샷 (-shots <폴더>) ─────────────
        // 사람 대신 대표 장면을 눌러 사진을 남긴다 (QA·보고서용). 실제 버튼과 같은 함수를 부름.

        IEnumerator ShotRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var log = new StringBuilder();
            _seed = PickShotSeed();
            log.AppendLine($"seed {_seed}");
            int n = 0;
            IEnumerator Shot(string name)
            {
                yield return new WaitForSeconds(0.3f);
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, $"{++n:00}_{name}.png"));
                log.AppendLine("shot " + name);
                log.AppendLine("  C059 " + OverflowLog());
                yield return null;
            }
            // 오류 종류에 맞는 서류를 펼침 (사유서 오류 → 입성 사유서, 검역 오류 → 검역 소견서, 나머지 → 임시 통행증)
            int DocFor(ErrorKind e)
            {
                Doc want = e is ErrorKind.EntryMissing or ErrorKind.EntryNameMismatch or ErrorKind.EntryReasonDenied or ErrorKind.EntryDestMismatch ? Doc.Permit
                    : e is ErrorKind.QuarantineMissing or ErrorKind.QuarantineExpired or ErrorKind.CertStampForged or ErrorKind.CertNameMismatch or ErrorKind.CertNotToday ? Doc.Cert : Doc.Pass;
                return _docKinds.IndexOf(want); // 안 낸 서류면 -1 → 펼치지 않음
            }
            var seen = new HashSet<ErrorKind>();
            // C049: 그날 처음 나온 오류마다 서류를 펼친 장면 + 판정 띠 장면
            IEnumerator ReasonShots(string day)
            {
                yield return new WaitForSeconds(DropTime + DropStagger * 2);
                if (V.Reason != ErrorKind.OutsiderAppearance) { OpenDoc(DocFor(V.Reason)); yield return new WaitForSeconds(ZoomTime + 0.05f); }
                yield return Shot($"c049_{day}_{V.Reason}");
                CloseDoc();
                if (V.Reason is ErrorKind.PassMissing or ErrorKind.QuarantineMissing or ErrorKind.EntryMissing)
                {
                    // C056: 안 낸 서류는 칸 없음. 낸 서류 확대 · 검사 모드에서도 안 낸 서류 칸·글자 없음
                    log.AppendLine($"  C056 {day} {V.Reason} 작은 서류 칸 {string.Join(",", _docKinds)} (칸 수 {_tray.childCount})");
                    if (_docKinds.Count > 0) { OpenDoc(0); yield return new WaitForSeconds(ZoomTime + 0.05f); }
                    SetInspect(true);
                    yield return Shot($"c056_{day}_{V.Reason}_inspect");
                    SetInspect(false);
                    CloseDoc();
                }
                bool talk = V.Reason == ErrorKind.SpokenNameMismatch || V.Reason == ErrorKind.EntryDestMismatch || V.Reason == ErrorKind.AgeMismatch;
                if (talk) { SetLog(true); yield return Shot($"c051_{day}_{V.Reason}_log"); SetLog(false); } // 로그의 말과 서류 대조 (PDF 6쪽)
                if (V.Correct == Verdict.Kill)
                {
                    // C057: 제거 버튼을 실제로 눌러 판정 (얼굴 이상 → 제거 = 정답)
                    int before = _ledger.CorrectCount;
                    log.AppendLine($"  C057 {day} 사살 버튼 누를 수 있음 {_killBtn.interactable}, 글자 \"{_killBtn.GetComponentInChildren<Text>().text}\"");
                    _killBtn.onClick.Invoke();
                    log.AppendLine($"  C057 {day} 사살 클릭 → 정답 {V.Correct}, 정답 수 {before}→{_ledger.CorrectCount}");
                }
                else if (V.Correct == Verdict.Report)
                {
                    // C049: 신고 버튼을 실제로 눌러 판정 (위조 도장 → 신고 = 정답)
                    int before = _ledger.CorrectCount;
                    _reportBtn.onClick.Invoke();
                    log.AppendLine($"  C049 {day} 신고 클릭 ({V.Reason}) → 정답 수 {before}→{_ledger.CorrectCount}");
                }
                else Decide(V.Correct);
                yield return Shot($"c049_{day}_{V.Reason}_result");
                if (talk) { SetLog(true); yield return Shot($"c051_{day}_{V.Reason}_log_after"); log.AppendLine($"  C051 판정 뒤 로그 줄 수 {_logContent.childCount}"); SetLog(false); } // 판정 줄 없음
            }
            Verdict Wrong(Visitor v) => v.Correct == Verdict.Pass ? Verdict.Deny : Verdict.Pass;
            // C057: 판정 버튼 순서(위 → 아래 = 화면 왼쪽부터 읽는 순서)와 신고 버튼 보임 여부
            void VerdictLog(string day)
            {
                var btns = new[] { _passBtn, _denyBtn, _killBtn, _reportBtn }
                    .Where(b => b.gameObject.activeInHierarchy)
                    .OrderByDescending(b => b.transform.position.y)
                    .Select(b => b.GetComponentInChildren<Text>().text.Replace("\n", " "));
                log.AppendLine($"  C057 {day} 판정 버튼 {string.Join(" > ", btns)} / 신고 보임 {_reportBtn.gameObject.activeInHierarchy} / 검사 모드 버튼 글자 수 {InspectTextCount()}");
            }
            // C085: 스토리 대사 중 판정 버튼 · 서류 · 검사 모드를 눌러 봄 → 아무것도 안 바뀌어야 함
            IEnumerator TalkLockCheck(string tag)
            {
                while (_talking && string.IsNullOrEmpty(_speech.text)) yield return null; // 방문자 대사가 나올 때까지
                bool talking = _talking;
                int entries = _ledger.Entries.Count;
                var ped = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
                foreach (var b in new[] { _passBtn, _denyBtn, _killBtn }) ExecuteEvents.Execute(b.gameObject, ped, ExecuteEvents.pointerClickHandler);
                Decide(Verdict.Pass); // 버튼을 거치지 않고 불러도 막힘
                if (_smallDocs.Count > 0) ExecuteEvents.Execute(_smallDocs[0].GetComponentInChildren<Button>().gameObject, ped, ExecuteEvents.pointerClickHandler);
                bool docOpen = DocOpen;
                ToggleInspect();
                log.AppendLine($"  C085 {tag} 대사 중 {talking}: 말 \"{_speech.text}\" / 판정 버튼 통과 {_passBtn.interactable} 거부 {_denyBtn.interactable} 사살 {_killBtn.interactable} 신고 {_reportBtn.interactable} / 클릭 뒤 판정 기록 {entries}→{_ledger.Entries.Count}, 판정됨 {_decided} / 작은 서류 {_smallDocs.Count}장 클릭 → 열림 {docOpen} / 검사 모드 {_inspect} / 단말기 탭 {_termTabs[1].interactable} / 다음 버튼 {_nextBtn.gameObject.activeSelf} / 안내 \"{_inspectLine.text}\"");
                yield return Shot($"c085_{tag}_talking_locked");
            }
            // C085: 대사 끝 장면 → 스스로 나간 뒤 장면 (다음 방문자 버튼을 누르지 않음)
            IEnumerator TalkLeaveShots(string tag)
            {
                int vi = _vi;
                string who = Who(V);
                while (_talking && !_leaving) yield return null;
                yield return Shot($"c085_{tag}_talk_end");
                log.AppendLine($"  C085 {tag} 대사 끝: 말 \"{_speech.text}\" / 로그 말풍선 {_logContent.childCount}개 / 다음 버튼 {_nextBtn.gameObject.activeSelf} / 판정 버튼 통과 {_passBtn.interactable}");
                // C188: 나간 뒤 "다음 방문자" 버튼이 뜸 → 버튼과 같은 Next() (다음도 스토리 인물이면 강제 진입으로 스스로 들어옴)
                while (_talking) yield return null;
                log.AppendLine($"  C188 {tag} 나간 뒤 다음 버튼 {_nextBtn.gameObject.activeSelf}");
                for (float until = Time.time + 10f; _vi == vi && _overlay == null && Time.time < until;) { if (_nextBtn.gameObject.activeSelf) Next(); yield return null; }
                log.AppendLine($"  C085 {tag} 나감: {who} → {(_overlay == null ? $"방문자 {_vi + 1}/{_visitors.Count} {Who(V)}" : "정산")} / 판정 기록 {_ledger.Entries.Count(e => e.Visitor.Story == "kang" || e.Visitor.Story == VisitorGenerator.KangThanks)}건 (대사만 하는 인물)");
                yield return new WaitForSeconds(DropTime);
                yield return Shot($"c085_{tag}_after_leave");
            }
            // C060: 방문자마다 나온 자료 종류 · 통행증 글줄 · 왼쪽 위 날짜와 발급일. 그날 첫 정상 발급 통행증은 확대 캡처 + 매뉴얼 캡처
            var c060Shot = new HashSet<string>();
            IEnumerator C060(string day)
            {
                string rows = V.PassMissing ? "(안 냄)" : string.Join(",", PassRows(V.Pass).Select(r => Fmt.FieldName(r.f)));
                string issue = V.PassMissing ? "-" : Fmt.Date(V.Pass.IssueDate);
                log.AppendLine($"  C060 {day} 왼쪽 위 \"{_header.text}\" 자료 [{string.Join(",", _docKinds.Select(DocName))}] DB탭 {_termTabs[0].gameObject.activeSelf} 통행증 글줄 [{rows}] 발급일 {issue} 같음 {(V.PassMissing ? "-" : _header.text.EndsWith(" · " + issue).ToString())} (오류 {V.Reason})");
                if (V.PassMissing || V.Reason == ErrorKind.PassDateWrong || !c060Shot.Add(day)) yield break;
                yield return new WaitForSeconds(DropTime + DropStagger * 2);
                OpenDoc(_docKinds.IndexOf(Doc.Pass));
                yield return new WaitForSeconds(ZoomTime + 0.05f);
                yield return Shot($"c060_{day}_pass");
                CloseDoc();
                int tab = _termTab;
                _termTab = 1; RebuildTerminal();
                var manual = _termContent.GetComponentsInChildren<Text>().Select(x => x.text.Replace("\n", " / "));
                log.AppendLine($"  C060 {day} 매뉴얼: {string.Join(" | ", manual)}");
                yield return Shot($"c060_{day}_manual");
                _termTab = tab; RebuildTerminal();
            }

            yield return new WaitForSeconds(0.8f);
            yield return Shot("day1_intro"); // 1일차 안내: 통과·거부·제거, 주민등록 DB 없음
            StartDay();
            yield return new WaitForSeconds(DropTime + DropStagger);
            yield return Shot("day1_visitor"); // DB 탭 없음, 제거 버튼, 이름·나이를 말함
            VerdictLog("d1");
            SetLog(true);
            yield return Shot("c051_day1_log"); // 반투명 덮개 · 말풍선 (플레이어 우측, 방문자 좌측) · 스크롤바 없음
            SetLog(false);
            _passBtn.OnPointerEnter(new PointerEventData(EventSystem.current)); // 마우스 올림 상태 (그림 확인용)
            yield return Shot("day1_pass_hover");
            _passBtn.OnPointerExit(new PointerEventData(EventSystem.current));
            _inspectBtn.OnPointerEnter(new PointerEventData(EventSystem.current));
            yield return Shot("day1_inspect_off_hover");
            _inspectBtn.OnPointerExit(new PointerEventData(EventSystem.current));
            // C046: 검사 모드 버튼 끔↔켬·클릭 상태에서 글자가 그림의 글줄 칸과 같이 움직이는지
            {
                var ped = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
                string BtnLog() => $"C059 그림 {_inspectBtn.image.overrideSprite?.name}, 켬 {_inspect}, 버튼 위 글자 수 {InspectTextCount()}";
                yield return Shot("c046_inspect_off");
                log.AppendLine($"  C046 끔 기본: {BtnLog()}");
                _inspectBtn.OnPointerEnter(ped); _inspectBtn.OnPointerDown(ped);
                yield return Shot("c046_inspect_off_pressed");
                log.AppendLine($"  C046 끔 클릭 중: {BtnLog()}");
                _inspectBtn.OnPointerUp(ped); _inspectBtn.OnPointerClick(ped);
                yield return Shot("c046_inspect_on_hover");
                log.AppendLine($"  C046 클릭 뒤 켬 올림: {BtnLog()}");
                _inspectBtn.OnPointerDown(ped);
                yield return Shot("c046_inspect_on_pressed");
                log.AppendLine($"  C046 켬 클릭 중: {BtnLog()}");
                _inspectBtn.OnPointerUp(ped); _inspectBtn.OnPointerClick(ped); _inspectBtn.OnPointerExit(ped);
                EventSystem.current.SetSelectedGameObject(null);
                yield return Shot("c046_inspect_off_after_click");
                log.AppendLine($"  C046 클릭 뒤 끔: {BtnLog()}");
                ToggleInspect(); // Space 키와 같은 함수
                yield return Shot("c046_inspect_on_space");
                log.AppendLine($"  C046 Space 켬: {BtnLog()}");
                ToggleInspect();
                yield return Shot("c046_inspect_off_space");
                log.AppendLine($"  C046 Space 끔: {BtnLog()}");
            }
            // C050: 검사 모드 켜고 부스 초상 칸 클릭 → 초상 아래쪽 안내 줄
            SetInspect(true);
            OnCellClicked(_boothCell);
            yield return Shot("c050_inspect_line");
            log.AppendLine($"  C050 안내 줄: {_inspectLine.text}");
            SetInspect(false);
            _termTab = 1; RebuildTerminal();
            yield return Shot("day1_manual");
            int portraitShots = 0;
            while (_overlay == null)
            {
                // 초상 확인 (C038): 부스 초상 · 통행증 사진이 같은 인물인지, 나이·성별이 캡션과 맞는지
                if (portraitShots < 3 && Record != null)
                {
                    yield return new WaitForSeconds(DropTime);
                    OpenDoc(0);
                    yield return new WaitForSeconds(ZoomTime + 0.05f);
                    yield return Shot($"day1_portrait_{++portraitShots}");
                    if (portraitShots == 1)
                    {
                        // C045: 확대된 통행증 바탕을 다시 클릭 → 축소
                        ExecuteEvents.Execute(_docView.gameObject, new PointerEventData(EventSystem.current), ExecuteEvents.pointerClickHandler);
                        yield return new WaitForSeconds(ZoomTime + 0.1f);
                        log.AppendLine($"  C045 통행증 바탕 다시 클릭 → 열림 {DocOpen}, 크기 {_docView.localScale.x:0.00}");
                        yield return Shot("day1_pass_reclick_shrunk");
                        // 검사 모드 꺼진 채 통행증 칸(이름)을 클릭 → 축소
                        OpenDoc(0);
                        yield return new WaitForSeconds(ZoomTime + 0.1f);
                        var nameCell = _cells.First(c => c.Src == Source.TravelPass && c.Field == Field.Name);
                        ExecuteEvents.Execute(nameCell.Bg.gameObject, new PointerEventData(EventSystem.current), ExecuteEvents.pointerClickHandler);
                        yield return new WaitForSeconds(ZoomTime + 0.1f);
                        log.AppendLine($"  C045 통행증 칸 클릭(검사 모드 끔) → 열림 {DocOpen}");
                        // 기존 닫기 버튼
                        OpenDoc(0);
                        yield return new WaitForSeconds(ZoomTime + 0.1f);
                        ExecuteEvents.Execute(_docView.Find("Close").gameObject, new PointerEventData(EventSystem.current), ExecuteEvents.pointerClickHandler);
                        yield return null;
                        log.AppendLine($"  C045 닫기 버튼 → 열림 {DocOpen}");
                        // 검사 모드 켠 채 칸 클릭 → 서류는 그대로, 칸 선택
                        OpenDoc(0);
                        yield return new WaitForSeconds(ZoomTime + 0.1f);
                        SetInspect(true);
                        nameCell = _cells.First(c => c.Src == Source.TravelPass && c.Field == Field.Name);
                        ExecuteEvents.Execute(nameCell.Bg.gameObject, new PointerEventData(EventSystem.current), ExecuteEvents.pointerClickHandler);
                        yield return new WaitForSeconds(ZoomTime + 0.1f);
                        log.AppendLine($"  C045 통행증 칸 클릭(검사 모드 켬) → 열림 {DocOpen}, 선택 {_pickA?.Field}");
                        SetInspect(false);
                    }
                    CloseDoc();
                    log.AppendLine($"  초상 {PortraitLog(Record)}");
                }
                log.AppendLine($"D1 {Who(V)} 말 \"{V.Line}\" 심은 오류 {V.Planted} → 정답 {V.Correct} ({V.Reason})");
                yield return C060("d1");
                if (V.Reason != ErrorKind.None && seen.Add(V.Reason)) yield return ReasonShots("d1");
                else Decide(V.Correct);
                Next();
                yield return null;
            }
            yield return Shot("day1_settlement");

            // 2일차: DB 복구 · 통행증 범죄기록 칸 · 일부러 3번 틀려 "식량 감소" 정산
            CloseOverlay(); _dayIndex = 1; ShowDayIntro();
            yield return Shot("day2_intro");
            StartDay();
            yield return new WaitForSeconds(DropTime + DropStagger);
            yield return Shot("day2_docs");
            VerdictLog("d2");
            SetLog(true);
            yield return Shot("c051_day2_first_log"); // 새 일차 첫 방문자: 1일차 대화·날짜 줄 없이 지금 방문자만
            log.AppendLine($"  C051 2일차 첫 방문자 로그 줄 수 {_logContent.childCount}");
            SetLog(false);
            seen.Clear();
            int wrong = 0;
            bool shotCrime = false;
            while (_overlay == null)
            {
                log.AppendLine($"D2 {Who(V)} {V.Pass.Address} 심은 오류 {V.Planted} → 정답 {V.Correct} ({V.Reason})");
                yield return C060("d2");
                if (!V.PassMissing && !shotCrime && V.Pass.CriminalRecord != null)
                {
                    yield return new WaitForSeconds(DropTime);
                    OpenDoc(0);
                    yield return new WaitForSeconds(ZoomTime + 0.05f);
                    yield return Shot("c049_d2_pass_crime"); // 통행증 범죄기록 칸
                    CloseDoc();
                    shotCrime = true;
                }
                if (V.Reason != ErrorKind.None && seen.Add(V.Reason)) yield return ReasonShots("d2");
                else if (wrong < 3) { Decide(Wrong(V)); wrong++; }
                else Decide(V.Correct);
                Next();
                yield return null;
            }
            yield return Shot("c049_d2_settlement_ration_cut");

            // 3일차: 입성 사유서 · 강00 귓속말 · 진00 선택 저장
            CloseOverlay(); _dayIndex = 2; ShowDayIntro();
            yield return Shot("day3_intro");
            StartDay();
            yield return new WaitForSeconds(DropTime + DropStagger * 2);
            yield return Shot("day3_docs"); // 임시 통행증 · 검역 소견서 · 입성 사유서
            VerdictLog("d3");
            seen.Clear();
            bool shotPermitOk = false;
            while (_overlay == null)
            {
                log.AppendLine($"D3 {Who(V)} 말 \"{V.Line}\" 사유서 {V.Permit?.Name}/{V.Permit?.Reason}/{V.Permit?.Destination} 심은 오류 {V.Planted} → 정답 {V.Correct} ({V.Reason})");
                yield return C060("d3");
                if (V.Story == "kang")
                {
                    // C085: 대사 중 잠금 → 대사 끝 → 스스로 나감 (판정 없음)
                    yield return TalkLockCheck("d3_kang");
                    yield return Shot("c049_d3_kang");
                    yield return TalkLeaveShots("d3_kang");
                    continue;
                }
                else if (V.Story == "jin")
                {
                    yield return TalkLockCheck("d3_jin");
                    while (_talking) yield return null;
                    log.AppendLine($"  C085 d3_jin 대사 끝: 통과 {_passBtn.interactable} 거부 {_denyBtn.interactable} 사살 {_killBtn.interactable} 신고 {_reportBtn.interactable}");
                    yield return Shot("c085_d3_jin_after_talk");
                    OpenDoc(_docKinds.IndexOf(Doc.Permit));
                    yield return new WaitForSeconds(ZoomTime + 0.05f);
                    yield return Shot("c049_d3_jin");
                    CloseDoc();
                    Decide(Verdict.Deny); // 선택 1) 강00의 말을 믿고 진00을 거부
                    yield return Shot("c049_d3_jin_choice");
                }
                else if (!shotPermitOk && V.Reason == ErrorKind.None && V.Permit != null)
                {
                    yield return new WaitForSeconds(DropTime + DropStagger * 2);
                    OpenDoc(_docKinds.IndexOf(Doc.Permit));
                    yield return new WaitForSeconds(ZoomTime + 0.05f);
                    yield return Shot("c049_d3_permit_ok");
                    CloseDoc();
                    shotPermitOk = true;
                    Decide(V.Correct);
                }
                else if (V.Reason != ErrorKind.None && seen.Add(V.Reason)) yield return ReasonShots("d3");
                else Decide(V.Correct);
                if (_vi == _visitors.Count - 1)
                {
                    SetLog(true);
                    yield return Shot("day3_log_full");
                    SetLog(false);
                }
                Next();
                yield return null;
            }
            yield return Shot("day3_settlement"); // 강00 이벤트 선택 줄
            log.AppendLine($"  강00 이벤트 선택 {_jinChoice}");

            // C061 분기 A: 3일차 진00 거부 → 4일차 강00 위조 서류로 오지 않음. C049: 대신 강00의 사례 (고마움 · 고백 · 물질적인 감사)
            CloseOverlay(); _dayIndex = 3; ShowDayIntro();
            yield return Shot("c061_day4_intro");
            StartDay();
            log.AppendLine($"  C061 분기 A (진00 {_jinChoice}) 4일차 방문자 {_visitors.Count}명, 강00 있음 {_visitors.Any(x => x.Story == VisitorGenerator.KangForged)}, 강00의 사례 있음 {_visitors.Any(x => x.Story == VisitorGenerator.KangThanks)}");
            while (_overlay == null)
            {
                log.AppendLine($"D4A {Who(V)} 말 \"{V.Line}\" 심은 오류 {V.Planted} → 정답 {V.Correct} ({V.Reason})");
                if (V.Story == VisitorGenerator.KangThanks)
                {
                    yield return TalkLockCheck("d4A_kang_thanks");
                    yield return Shot("c049_d4A_kang_thanks"); // 서류 없음 · 판정 버튼 꺼짐 · 다음 방문자 버튼 없음
                    log.AppendLine($"  C049 분기 A 강00의 사례: 판정 버튼 누를 수 있음 {_passBtn.interactable}, 다음 버튼 {_nextBtn.gameObject.activeSelf}, 작은 서류 {_docKinds.Count}장, 사례 {_ledger.Bonus}");
                    yield return TalkLeaveShots("d4A_kang_thanks");
                    continue;
                }
                else Decide(V.Correct);
                Next(); yield return null;
            }
            yield return Shot("c061_day4_branchA_settlement");
            log.AppendLine($"  C061 분기 A 정산 버튼 \"{OverlayButtons()}\" 화면 \"{OverlayTexts()}\"");

            // C061 분기 B · C: 3일차 진00 통과 → 4일차 강00 통과(B, 자폭 배드 엔딩) / 거부(C)
            foreach (var (branch, kangPick) in new[] { ("B", Verdict.Pass), ("C", Verdict.Deny) })
            {
                CloseOverlay(); _dayIndex = 2; StartDay();
                while (_overlay == null) { Decide(V.Story == "jin" ? Verdict.Pass : V.Correct); Next(); yield return null; }
                log.AppendLine($"  C061 분기 {branch} 3일차 진00 선택 {_jinChoice}");
                CloseOverlay(); _dayIndex = 3; StartDay();
                log.AppendLine($"  C061 분기 {branch} 4일차 방문자 {_visitors.Count}명, 강00 있음 {_visitors.Any(x => x.Story == VisitorGenerator.KangForged)}");
                while (_overlay == null)
                {
                    if (V.Story == VisitorGenerator.KangForged)
                    {
                        if (branch == "B") yield return TalkLockCheck("d4_kang_forged");
                        while (_talking) yield return null;
                        yield return new WaitForSeconds(DropTime + DropStagger * 2);
                        if (branch == "B")
                        {
                            OpenDoc(_docKinds.IndexOf(Doc.Pass));
                            yield return new WaitForSeconds(ZoomTime + 0.05f);
                            yield return Shot("c061_d4_kang_pass_doc"); // 위조 서류 (겉으로는 완벽)
                            CloseDoc();
                        }
                        Decide(kangPick);
                        yield return Shot($"c061_d4_kang_{branch}_choice");
                        log.AppendLine($"  C061 분기 {branch} 4일차 강00 {Who(V)} 정답(규칙상) {V.Correct} ({V.Reason}) → 처분 {kangPick}, 실수 수 {_ledger.Mistakes}");
                        if (branch == "C")
                        {
                            // C049 분기 C: 반려 직후 "다음 방문자" → 강00의 자살 장면 → 계속
                            Next();
                            yield return null;
                            yield return Shot("c049_d4C_kang_suicide");
                            log.AppendLine($"  C049 분기 C 강00의 자살 장면 {_suicideShown}, 화면 \"{OverlayTexts()}\"");
                            _overlay.GetComponentsInChildren<Button>().First(b => b.name == "Continue").onClick.Invoke();
                            yield return null;
                            log.AppendLine($"  C049 분기 C 계속 → 방문자 {_vi + 1}/{_visitors.Count}, 창 {(_overlay == null ? "닫힘" : "열림 (정산)")}");
                            continue;
                        }
                    }
                    else Decide(V.Correct);
                    Next(); yield return null;
                }
                yield return Shot($"c061_day4_branch{branch}_settlement");
                _bombShown = false;
                string btn = OverlayButtons();
                _overlay.GetComponentsInChildren<Button>().First(b => b.name == "Next").onClick.Invoke();
                yield return null;
                yield return Shot($"c061_branch{branch}_after_settlement");
                log.AppendLine($"  C061 분기 {branch} 정산 버튼 \"{btn}\" → 누른 뒤 자폭 배드 엔딩 {_bombShown}, 화면 \"{OverlayTexts()}\"");
            }

            // C049 5일차: 위조문서 판별 (선별소 · 검역 소견서 도장 → 신고), 신고 버튼 활성화, DB 대조
            CloseOverlay(); _dayIndex = 4; ShowDayIntro();
            yield return Shot("c049_day5_intro");
            StartDay();
            yield return new WaitForSeconds(DropTime + DropStagger * 2);
            yield return Shot("c049_day5_docs"); // 신고 버튼 보임
            VerdictLog("d5");
            log.AppendLine($"  C049 5일차 신고 버튼 보임 {_reportBtn.gameObject.activeInHierarchy}, 누를 수 있음 {_reportBtn.interactable}, DB탭 {_termTabs[0].gameObject.activeSelf}");
            seen.Clear();
            while (_overlay == null)
            {
                log.AppendLine($"D5 {Who(V)} 통행증 도장 \"{V.Pass.Stamp}\" 소견서 도장 \"{V.Cert?.Stamp}\" 심은 오류 {V.Planted} → 정답 {V.Correct} ({V.Reason})");
                yield return C060("d5");
                if (V.Reason != ErrorKind.None && seen.Add(V.Reason)) yield return ReasonShots("d5");
                else Decide(V.Correct);
                Next(); yield return null;
            }
            yield return Shot("c049_day5_settlement");
            log.AppendLine($"  C049 5일차 정산 버튼 \"{OverlayButtons()}\"");
            // 5일차 위조 장면: 모양이 다른 도장 · 도장 없음 × 통행증 · 검역 소견서 (첫 방문자를 바꿔 촬영)
            foreach (var (k, empty, tag) in new[] { (ErrorKind.ForgedStamp, false, "pass_shape"), (ErrorKind.ForgedStamp, true, "pass_none"), (ErrorKind.CertStampForged, false, "cert_shape"), (ErrorKind.CertStampForged, true, "cert_none") })
            {
                CloseOverlay(); _dayIndex = k == ErrorKind.CertStampForged ? 5 : 4; StartDay(); // C207: 검역 소견서 도장 위조는 6일차~
                var fv = new VisitorGenerator(_db, 1049 + (int)k).Generate(Day, k);
                if (k == ErrorKind.ForgedStamp) fv.Pass.Stamp = empty ? "" : Rules.ForgedStamps[1];
                else fv.Cert.Stamp = empty ? "" : Rules.ForgedStamps[2];
                (fv.Correct, fv.Reason) = Rules.Judge(fv, Day, _db);
                _visitors[0] = fv;
                ShowVisitor();
                yield return new WaitForSeconds(DropTime + DropStagger * 2);
                yield return Shot($"c049_d5_{tag}_tray");
                log.AppendLine($"  C049 5일차 {tag}: 통행증 도장 \"{V.Pass.Stamp}\" 소견서 도장 \"{V.Cert?.Stamp}\" → 정답 {V.Correct} ({V.Reason})");
                yield return ReasonShots($"d5_{tag}");
            }

            // C061: 검사 모드에서 대화 로그 말풍선 ↔ 서류 칸 비교 (일치 · 불일치). 방문자를 그 오류로 바꿔 촬영
            foreach (var (di, k, src, f, tag) in new[]
            {
                (0, ErrorKind.None, Source.TravelPass, Field.Name, "d1_name_match"),
                (0, ErrorKind.SpokenNameMismatch, Source.TravelPass, Field.Name, "d1_name_mismatch"),
                (0, ErrorKind.None, Source.TravelPass, Field.BirthDate, "d1_age_match"),
                (0, ErrorKind.AgeMismatch, Source.TravelPass, Field.BirthDate, "d1_age_mismatch"),
                (2, ErrorKind.None, Source.EntryPermit, Field.Destination, "d3_dest_match"),
                (2, ErrorKind.EntryDestMismatch, Source.EntryPermit, Field.Destination, "d3_dest_mismatch"),
                (2, ErrorKind.None, Source.EntryPermit, Field.Reason, "d3_reason_unrelated"),
            })
            {
                CloseOverlay(); _dayIndex = di; StartDay();
                _visitors[0] = new VisitorGenerator(_db, 1061 + (int)k).Generate(Day, k);
                ShowVisitor();
                yield return new WaitForSeconds(DropTime + DropStagger * 2);
                OpenDoc(_docKinds.IndexOf(src == Source.EntryPermit ? Doc.Permit : Doc.Pass));
                yield return new WaitForSeconds(ZoomTime + 0.05f);
                SetLog(true);
                SetInspect(true);
                ExecuteEvents.Execute(_logCell.Bg.gameObject, new PointerEventData(EventSystem.current), ExecuteEvents.pointerClickHandler);
                string first = _inspectLine.text;
                var target = _cells.First(c => c.Src == src && c.Field == f);
                ExecuteEvents.Execute(target.Bg.gameObject, new PointerEventData(EventSystem.current), ExecuteEvents.pointerClickHandler);
                yield return Shot($"c061_{tag}");
                log.AppendLine($"  C061 {tag}: 말 \"{V.Line}\" → 첫 클릭 \"{first}\" → {src}.{f} \"{Inspector.Value(V, Record, src, f)}\" → \"{_inspectLine.text}\" (정답 {V.Correct} {V.Reason})");
                SetInspect(false);
                SetLog(false);
                CloseDoc();
            }

            // seed에서 안 나온 오류 장면: 첫 방문자를 그 오류로 바꿔 촬영
            foreach (var (di, k) in new[] { (0, ErrorKind.NotSeoul), (0, ErrorKind.PassMissing), (1, ErrorKind.PassDateWrong), (2, ErrorKind.EntryMissing), (2, ErrorKind.EntryReasonDenied), (3, ErrorKind.IdDigitMismatch), (3, ErrorKind.AddressMismatch), (4, ErrorKind.NotInDatabase), (4, ErrorKind.IdDigitMismatch), (4, ErrorKind.AddressMismatch) })
            {
                CloseOverlay(); _dayIndex = di; StartDay();
                _visitors[0] = new VisitorGenerator(_db, 977 + (int)k).Generate(Day, k);
                ShowVisitor();
                log.AppendLine($"  추가 장면 {di + 1}일차 {Who(V)} {V.Pass.Address} 말 \"{V.Line}\" → 정답 {V.Correct} ({V.Reason})");
                yield return ReasonShots($"d{di + 1}_extra");
            }

            // C081: 외부인 부스 초상(반전 · 반전+늘림)과 통행증 사진 비교, 일반 방문자는 그대로 (2일차, 통행증 펼침)
            foreach (var (eye, neck, tag) in new[] { (0, 0, "normal"), (1, 0, "outsider_flip"), (0, 1, "outsider_neck") })
            {
                CloseOverlay(); _dayIndex = 1; StartDay();
                var ov = new VisitorGenerator(_db, 1081).Generate(Day, eye + neck > 0 ? ErrorKind.OutsiderAppearance : ErrorKind.None);
                var of = ov.Pass.Photo; of.EyeOffset = eye; of.Neck = neck; ov.Face = of;
                (ov.Correct, ov.Reason) = Rules.Judge(ov, Day, _db);
                _visitors[0] = ov;
                ShowVisitor();
                yield return new WaitForSeconds(DropTime + DropStagger * 2);
                yield return Shot($"c081_{tag}_booth");
                OpenDoc(_docKinds.IndexOf(Doc.Pass));
                yield return new WaitForSeconds(ZoomTime + 0.05f);
                yield return Shot($"c081_{tag}_booth_and_pass");
                var booth = _boothFace.GetComponentsInChildren<Image>().FirstOrDefault(i => i.name == "Portrait");
                log.AppendLine($"  C081 {tag}: 부스 {V.Face} 크기 {(booth != null ? booth.rectTransform.localScale.ToString() : "-")} / 통행증 사진 {V.Pass.Photo} → 정답 {V.Correct} ({V.Reason})");
                CloseDoc();
            }

            // C082: 나이 = 2050 − 출생 연도. 같은 주민 3명을 1일차(말한 나이 · 통행증)와 2일차(통행증 · DB)로 촬영
            for (int i = 0; i < 3; i++)
            {
                CloseOverlay(); _dayIndex = 0; StartDay();
                var a1 = new VisitorGenerator(_db, 1082 + i * 7).Generate(Day, ErrorKind.None);
                _visitors[0] = a1;
                ShowVisitor();
                yield return new WaitForSeconds(DropTime + DropStagger * 2);
                OpenDoc(_docKinds.IndexOf(Doc.Pass));
                yield return new WaitForSeconds(ZoomTime + 0.05f);
                SetLog(true);
                yield return Shot($"c082_{i + 1}_d1_said_pass");
                string passAge = PassRows(V.Pass).First(r => r.f == Field.BirthDate).v;
                log.AppendLine($"  C082 {i + 1} 1일차 {V.Pass.Name} 출생 {V.Pass.BirthDate.Year} → 2050−출생={2050 - V.Pass.BirthDate.Year} / 말 \"{V.Line}\" / 통행증 \"{passAge}\" / 판정 기준 Age {Portraits.Age(V.Pass.BirthDate)} → 정답 {V.Correct} ({V.Reason})");
                SetLog(false);
                CloseDoc();

                CloseOverlay(); _dayIndex = 1; StartDay();
                var a2 = new VisitorGenerator(_db, 1082 + i * 7).Generate(Day, ErrorKind.None);
                var res = _db.FindByName(a1.Pass.Name);
                a2.Face = res.Face;
                a2.Pass.Name = res.Name; a2.Pass.ResidentId = res.ResidentId; a2.Pass.BirthDate = res.BirthDate; a2.Pass.Address = res.Address; a2.Pass.Photo = res.Face; a2.Pass.CriminalRecord = res.CriminalRecord;
                if (a2.Cert != null) a2.Cert.Name = res.Name;
                (a2.Correct, a2.Reason) = Rules.Judge(a2, Day, _db);
                _visitors[0] = a2;
                ShowVisitor();
                yield return new WaitForSeconds(DropTime + DropStagger * 2);
                OpenDoc(_docKinds.IndexOf(Doc.Pass));
                yield return new WaitForSeconds(ZoomTime + 0.05f);
                _termTab = 0; RebuildTerminal();
                yield return Shot($"c082_{i + 1}_d2_pass_db");
                string pass2 = PassRows(V.Pass).First(r => r.f == Field.BirthDate).v;
                string dbAge = BirthWithAge(Record.BirthDate);
                log.AppendLine($"  C082 {i + 1} 2일차 {V.Pass.Name} 통행증 \"{pass2}\" / DB \"{dbAge}\" / 검사 비교 통행증 {Inspector.Value(V, Record, Source.TravelPass, Field.BirthDate)} DB {Inspector.Value(V, Record, Source.Database, Field.BirthDate)} 같음 {pass2 == dbAge && pass2 == passAge} → 정답 {V.Correct} ({V.Reason})");
                CloseDoc();
            }

            // 실수 5번 → 퇴출 (1일차를 다시 시작해 일부러 모두 틀림)
            CloseOverlay(); _dayIndex = 0; _runTotal = 0; StartDay();
            while (_overlay == null) { Decide(Wrong(V)); Next(); yield return null; }
            log.AppendLine($"  퇴출 확인: 실수 {_ledger.Mistakes} → {_ledger.Stage}");
            yield return Shot("c049_fired_settlement");
            yield return EndCheck(dir, "log.txt", log);
        }

        // ───────────── 세이브 확인 (-savecheck <폴더> -savefile <경로>) ─────────────
        // 1번 실행 (저장 파일 없음): 새 게임 → 1일차 끝 → 2일차 방문자 2명 처리 → 촬영 후 종료
        // 2번 실행 (저장 파일 있음): 이어 하기 창 → 이어 하기 → 촬영 → 2일차 끝까지 진행 → 종료
        IEnumerator SaveCheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            string logPath = Path.Combine(dir, "savecheck_log.txt");
            var ck = new CheckLog(dir);
            var log = ck.Log;
            bool resumed = _overlay != null && OverlayButtons().Contains("이어 하기");
            ck.ShotStyle(wait: DropTime + DropStagger * 2 + 0.3f, numbered: false);
            string State() => _overlay != null
                ? $"창 \"{OverlayTexts()}\""
                : $"{_header.text} / {_counter.text} / 방문자 {Who(V)} 말 \"{V.Line}\" / 정답 {_ledger.CorrectCount} 실수 {_ledger.Mistakes} / 누적 {_runTotal} / seed {_seed}";
            IEnumerator PlayCorrect(int count)
            {
                for (int i = 0; i < count && _overlay == null; i++)
                {
                    if (!_decided) Decide(V.Correct);
                    Next();
                    yield return null;
                }
            }
            yield return null;
            log.AppendLine($"[{DateTime.Now:HH:mm:ss}] 저장 파일 {_savePath} 있음 {File.Exists(_savePath)} / 이어 하기 창 {resumed}");
            if (!resumed)
            {
                log.AppendLine("  시작 화면: " + State());
                yield return ck.Shot("01_no_save_new_game");
                Press("Day1");      // 시작 화면 → 1일차 (C080)
                Press("Start");
                yield return PlayCorrect(99);
                log.AppendLine("  1일차 정산: " + State());
                Press("Next");      // 다음 날 ▶ → 2일차 안내 (자동 저장)
                Press("Start");
                Decide(V.Correct); Next(); yield return null;                                   // 1번째: 맞게
                Decide(V.Correct == Verdict.Pass ? Verdict.Deny : Verdict.Pass); Next(); yield return null; // 2번째: 일부러 틀림
                log.AppendLine("  저장 직전: " + State());
                yield return ck.Shot("02_before_quit");
                log.AppendLine("  저장 파일: " + File.ReadAllText(_savePath).Replace("\n", " "));
            }
            else
            {
                yield return ck.Shot("03_continue_prompt");
                log.AppendLine("  이어 하기 창: " + State());
                Press("Continue");
                log.AppendLine("  불러온 뒤: " + State());
                yield return ck.Shot("04_after_load");
                yield return PlayCorrect(99);
                log.AppendLine("  2일차 끝까지 진행 → " + State());
                yield return ck.Shot("05_after_load_settlement");
            }
            File.AppendAllText(logPath, log.ToString());
            yield return new WaitForSeconds(0.5f);
            Application.Quit();
        }

        // ───────────── 일차 선택 확인 (-daycheck <폴더> -savefile <경로>) ─────────────
        // 시작 화면 → 1·2·3일차를 차례로 골라 안내 화면 · 근무 화면(그날 서류를 펼침)을 촬영 → 종료 (C080)
        IEnumerator DayCheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var ck = new CheckLog(dir);
            var log = ck.Log;
            ck.ShotStyle(numbered: false);
            yield return null;
            log.AppendLine($"[{DateTime.Now:HH:mm:ss}] seed {_seed} / 저장 파일 {_savePath}");
            log.AppendLine("시작 화면 버튼: " + OverlayButtons());
            yield return ck.Shot("00_start_screen", 0.3f);
            int days = Mathf.Min(3, _days.Count);
            for (int i = 0; i < days; i++)
            {
                if (i > 0) ShowStartScreen();
                int d = _days[i].Day;
                Press($"Day{d}");
                log.AppendLine($"{d}일차 고름 → 안내 화면: {OverlayTexts()}");
                yield return ck.Shot($"{d}a_day{d}_intro", 0.3f);
                Press("Start");
                // 그날 나오는 서류를 모두 낸 방문자까지 넘김 (안 낸 서류는 칸이 없음)
                int want = 1 + (CertDay ? 1 : 0) + (PermitDay ? 1 : 0);
                for (int g = 0; g < _visitors.Count - 1 && _docKinds.Count < want && _overlay == null; g++)
                {
                    int vi = _vi;
                    while (_talking && _vi == vi) yield return null; // 스토리 대사가 끝날 때까지 (C085)
                    if (_vi != vi) continue; // 대사만 하는 인물은 스스로 나감
                    if (!_decided) Decide(V.Correct);
                    Next();
                    yield return null;
                }
                yield return new WaitForSeconds(DropTime + DropStagger * 2 + 0.3f);
                int open = CertDay ? _docKinds.IndexOf(Doc.Cert) : 0;
                OpenDoc(open < 0 ? 0 : open);
                log.AppendLine($"  화면: {_header.text} / {_rule.text} / {_counter.text} / 방문자 {Who(V)}");
                log.AppendLine($"  서류 칸: {string.Join(", ", _docKinds.Select(DocName))} / 펼친 서류 {(open >= 0 && open < _docKinds.Count ? DocName(_docKinds[open]) : DocName(Doc.Pass))}");
                log.AppendLine($"  주민등록 DB 탭 {(_termTabs[0].gameObject.activeSelf ? "보임" : "숨김")} / 신고 버튼 {(_reportBtn.gameObject.activeSelf ? "보임" : "숨김")} / 통행증 글줄 {string.Join(", ", Day.PassFields.Select(Fmt.FieldName))}");
                log.AppendLine($"  누적 배급 {_runTotal} / 진00 처분 {_jinChoice ?? "없음"}");
                yield return ck.Shot($"{d}b_day{d}_work", ZoomTime + 0.3f);
            }
            yield return EndCheck(dir, "daycheck_log.txt", log);
        }

        // ───────────── 다음 방문자 단축키 확인 (-keycheck <폴더>) ─────────────
        // 키보드에 Enter 입력을 넣어 실제 Update 경로로 확인 (C086): 판정 전 안 먹음 → 판정 뒤 다음 방문자 → 스토리 대사 중 안 먹음 → 정산 창 안 먹음
        IEnumerator KeyCheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var ck = new CheckLog(dir);
            var log = ck.Log;
            // 창이 앞에 없어도 키 입력이 들어가게 (확인 실행에서만)
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            var kb = Keyboard.current ?? InputSystem.AddDevice<Keyboard>();
            ck.ShotStyle(numbered: false);
            IEnumerator PressKey(Key k)
            {
                InputSystem.QueueStateEvent(kb, new UnityEngine.InputSystem.LowLevel.KeyboardState(k));
                yield return null;
                yield return null;
                InputSystem.QueueStateEvent(kb, new UnityEngine.InputSystem.LowLevel.KeyboardState());
                yield return null;
                yield return null;
            }
            string State() => _overlay != null ? $"창 \"{OverlayTexts()}\"" : $"{_counter.text} / {Who(V)} / 판정됨 {_decided} / 대사 중 {_talking} / 다음 버튼 {_nextBtn.gameObject.activeInHierarchy}";
            // Enter를 누르고 방문자가 바뀌었는지 기록
            IEnumerator Try(string what, Key k, bool expect)
            {
                int vi = _vi; bool ov = _overlay != null;
                string before = State();
                yield return PressKey(k);
                bool moved = _vi != vi || (_overlay != null) != ov;
                log.AppendLine($"  {what}: {k} → 넘어감 {moved} (기대 {expect}) {(moved == expect ? "OK" : "FAIL")} / 전 {before} / 뒤 {State()}");
            }
            yield return null;
            log.AppendLine($"[{DateTime.Now:HH:mm:ss}] seed {_seed} / 키보드 {kb.name} / 버튼 글자 \"{_nextBtn.GetComponentInChildren<Text>().text}\"");
            // 1일차
            Press("Day1");
            Press("Start");
            yield return new WaitForSeconds(DropTime + DropStagger * 2);
            yield return Try("1일차 판정 전", Key.Enter, false);
            yield return ck.Shot("01_day1_before_verdict_enter_ignored", 0.2f);
            Decide(V.Correct);
            yield return ck.Shot("02_day1_after_verdict_before_enter", 0.3f);
            yield return Try("1일차 판정 뒤", Key.Enter, true);
            yield return ck.Shot("03_day1_after_enter_next_visitor", DropTime + DropStagger * 2 + 0.2f);
            Decide(V.Correct);
            yield return Try("1일차 판정 뒤 (숫자패드)", Key.NumpadEnter, true);
            yield return Try("1일차 판정 전 (숫자패드)", Key.NumpadEnter, false);
            // 1일차 끝까지 Enter로 넘김 → 정산 창에서는 안 먹음
            for (int g = 0; g < 40 && _overlay == null; g++)
            {
                Decide(V.Correct);
                yield return PressKey(Key.Enter);
            }
            log.AppendLine("  1일차 끝: " + State());
            yield return Try("정산 창", Key.Enter, false);
            yield return ck.Shot("04_day1_settlement_enter_ignored", 0.3f);
            // 3일차 스토리 인물: 대사 중 · 대사 뒤 판정 전 안 먹음, 판정 뒤 넘어감
            ShowStartScreen();
            Press("Day3");
            Press("Start");
            int shot = 5;
            for (int g = 0; g < 40 && _overlay == null; g++)
            {
                if (!IsStory(V))
                {
                    Decide(V.Correct);
                    // C188: 다음이 스토리 인물이면 버튼 없이 강제 진입 → 들어올 때까지 기다림
                    if (NextIsStory) { int v0 = _vi; for (float until = Time.time + 5f; _vi == v0 && Time.time < until;) yield return null; log.AppendLine($"  강제 진입: {State()}"); }
                    else yield return PressKey(Key.Enter);
                    continue;
                }
                string tag = V.Story, who = $"3일차 스토리 {tag}";
                while (_talking && string.IsNullOrEmpty(_speech.text)) yield return null;
                yield return Try($"{who} 대사 중", Key.Enter, false);
                yield return ck.Shot($"{shot++:00}_day3_{V.Story}_talking_enter_ignored", 0f);
                if (TalkOnly(V))
                {
                    // C188: 대사 뒤 인물이 나가면 "다음 방문자" 버튼이 뜸 → Enter로 넘어감
                    while (_talking) yield return null;
                    log.AppendLine($"  {who}: 대사 뒤 나감 → {State()}");
                    yield return Try($"{who} 나간 뒤 (다음 방문자 버튼)", Key.Enter, true);
                    continue;
                }
                while (_talking) yield return null;
                yield return Try($"{who} 대사 뒤 판정 전", Key.Enter, false);
                Decide(Verdict.Deny);
                yield return ck.Shot($"{shot++:00}_day3_{V.Story}_after_verdict_before_enter", 0.3f);
                for (float until = Time.time + 5f; !_nextBtn.gameObject.activeSelf && Time.time < until;) yield return null; // C188: 처분 뒤 나간 다음 버튼이 뜸
                yield return Try($"{who} 판정 뒤", Key.Enter, true);
                yield return ck.Shot($"{shot++:00}_day3_{tag}_after_enter", DropTime + DropStagger * 2 + 0.2f);
            }
            log.AppendLine("  3일차 끝: " + State());
            yield return EndCheck(dir, "keycheck_log.txt", log);
        }

        // ───────────── 받은 UI 그림 확인 (-uicheck <폴더>, C123) ─────────────
        // 1일차 시작 화면부터 방문자 1명 처리까지, 받은 그림(초상 칸 틀 · 사진 칸 · 검사 안내 줄 · 제거 버튼 · 서류 집기)이 보이는 장면마다 사진.
        // 이어서 2일차 DB 사진 칸, 3일차 소견서·사유서 집기, 5일차 신고 버튼
        IEnumerator UiCheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var ck = new CheckLog(dir);
            var log = ck.Log;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            var mouse = InputSystem.AddDevice<Mouse>("UiCheckMouse");
            Vector2 mp = new(10, 10);
            IEnumerator Move(Vector2 p, bool down)
            {
                var s = new UnityEngine.InputSystem.LowLevel.MouseState { position = p, delta = p - mp }.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left, down);
                InputSystem.QueueStateEvent(mouse, s);
                mp = p;
                yield return null;
                yield return null;
            }
            Vector2 Scr(RectTransform r) => RectTransformUtility.WorldToScreenPoint(null, r.TransformPoint(r.rect.center));
            string Frame(FieldCell c) => c?.Frame != null ? $"{c.Frame.sprite?.name} (보임 {c.Frame.rectTransform.rect.width:0}×{c.Frame.rectTransform.rect.height:0}, 칸 {c.Bg.rectTransform.rect.width:0}×{c.Bg.rectTransform.rect.height:0})" : "틀 없음";
            string Line() => $"\"{_inspectLine.text}\" 그림 {(_lineArt != null && _lineArt.Band.enabled ? _lineArt.Band.sprite.name : "없음")}";
            string Btn(Button b) => $"{b.name} 그림 {b.GetComponent<Image>().sprite?.name} 보임 {b.gameObject.activeInHierarchy} 누를 수 있음 {b.interactable} 크기 {b.image.rectTransform.rect.width:0}×{b.image.rectTransform.rect.height:0} 글자 \"{b.GetComponentInChildren<Text>().text}\"";
            string Tint(Button b) { var g = b.transform.Find("StateTint"); return g != null ? (g.GetComponent<Image>().canvasRenderer.GetColor() * g.GetComponent<Image>().color).ToString("F2") : "덮개 없음"; }
            // 서류를 누른 채 끌어 집기 그림이 보이는 동안 사진
            IEnumerator Grab(int i, string name)
            {
                while (_dropCo != null) yield return null;
                var btn = _smallDocs[i].GetComponentInChildren<Button>();
                Vector2 a = Scr(btn.image.rectTransform), b = a + new Vector2(Screen.width * 0.05f, -Screen.height * 0.05f);
                yield return Move(a, false);
                yield return Move(a, true);
                for (int s = 1; s <= 10; s++) yield return Move(Vector2.Lerp(a, b, s / 10f), true);
                var g = btn.transform.Find("Grab");
                var gi = g != null ? g.GetComponent<Image>() : null;
                log.AppendLine($"  {_docKinds[i]} 집기 그림 {(gi != null && g.gameObject.activeSelf ? gi.sprite.name : "없음")} / 배율 {_smallDocs[i].localScale.x:0.00} / 서류 칸 {btn.image.rectTransform.rect.width:0}×{btn.image.rectTransform.rect.height:0}");
                yield return ck.Shot(name, 0.1f);
                yield return Move(b, false);
                yield return new WaitForSeconds(0.2f);
            }
            // 스토리 대사 · 서류 조건이 맞는 방문자가 올 때까지 넘김
            IEnumerator SkipUntil(Func<bool> ok)
            {
                for (float until = Time.time + 60f; Time.time < until && _overlay == null;)
                {
                    yield return null;
                    if (_talking) { _talkSkip = true; continue; }
                    if (!IsStory(V) && ok()) { while (_dropCo != null) yield return null; yield break; }
                    if (!_decided) Decide(IsStory(V) ? Verdict.Deny : V.Correct);
                    Next();
                }
            }
            FieldCell Cell(Source s, Field f) => _cells.FirstOrDefault(c => c.Src == s && c.Field == f);

            yield return null;
            log.AppendLine($"[{DateTime.Now:HH:mm:ss}] seed {_seed} / 화면 {Screen.width}x{Screen.height}");
            // 1) 1일차 처음부터
            yield return ck.Shot("start_screen");
            Press("Day1");
            yield return ck.Shot("day1_intro");
            Press("Start");
            yield return new WaitForSeconds(DropTime + DropStagger * 2 + 0.2f);
            yield return SkipUntil(() => !V.PassMissing);
            log.AppendLine($"1일차 {_counter.text} {Who(V)} 정답 {V.Correct} ({V.Reason})");
            log.AppendLine($"  초상 칸 틀 {Frame(_boothCell)}");
            log.AppendLine($"  {Btn(_killBtn)}");
            log.AppendLine($"  사살 기본: 덮개 색 {Tint(_killBtn)}");
            yield return ck.Shot("day1_visitor_frame_kill");
            // 제거 버튼: 마우스 올림 · 클릭 (그림 1종 → 색 변화)
            var ped = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
            yield return Move(Scr(_killBtn.image.rectTransform), false); // 실제 마우스 입력으로 올림 (C123 재작업)
            yield return ck.Shot("day1_kill_hover");
            log.AppendLine($"  사살 올림: 덮개 색 {Tint(_killBtn)}");
            _killBtn.OnPointerDown(ped);
            yield return ck.Shot("day1_kill_pressed");
            log.AppendLine($"  사살 클릭: 덮개 색 {Tint(_killBtn)}");
            _killBtn.OnPointerUp(ped);
            yield return Move(new Vector2(10, 10), false);
            log.AppendLine($"  사살 마우스 뗌: 덮개 색 {Tint(_killBtn)}");
            EventSystem.current.SetSelectedGameObject(null);
            // 2) 검사 모드: 안내 줄 (안내) → 초상 칸 선택 (틀 선택됨)
            SetInspect(true);
            log.AppendLine($"  검사 모드 켬: 안내 줄 {Line()}");
            yield return ck.Shot("day1_inspect_on_line_info");
            OnCellClicked(_boothCell);
            log.AppendLine($"  초상 칸 선택: 틀 {Frame(_boothCell)} / 안내 줄 {Line()}");
            yield return ck.Shot("day1_booth_selected");
            // 3) 통행증 펼침 → 사진 칸과 비교: 일치
            OpenDoc(0);
            yield return new WaitForSeconds(ZoomTime + 0.1f);
            var photo = Cell(Source.TravelPass, Field.Photo);
            log.AppendLine($"  통행증 사진 칸 {Frame(photo)}");
            var face = V.Face;
            bool same = Inspector.Compare(V, Record, Source.Booth, Field.Photo, Source.TravelPass, Field.Photo) == CompareResult.Match;
            if (!same) { V.Face = V.Pass.Photo; log.AppendLine("  (이 방문자는 얼굴이 사진과 달라 일치 장면은 얼굴을 사진과 같게 바꿔 찍음)"); }
            OnCellClicked(photo);
            log.AppendLine($"  초상 ↔ 통행증 사진: 초상 틀 {Frame(_boothCell)} / 사진 틀 {Frame(photo)} / 안내 줄 {Line()}");
            yield return ck.Shot("day1_photo_match");
            // 불일치: 다른 방문자 얼굴로 잠시 바꿔 비교 (확인용, 끝나면 되돌림)
            var other = _visitors.First(v => v != V && !v.PassMissing).Pass.Photo;
            V.Face = other;
            FaceView.Draw(_boothFace, V.Face, _boothBg != null ? Color.clear : Ui.Booth * 1.2f, true);
            OnCellClicked(_boothCell);
            OnCellClicked(photo);
            log.AppendLine($"  (얼굴을 다른 방문자로 바꿔) 초상 ↔ 사진: 초상 틀 {Frame(_boothCell)} / 사진 틀 {Frame(photo)} / 안내 줄 {Line()}");
            yield return ck.Shot("day1_photo_mismatch");
            V.Face = face;
            FaceView.Draw(_boothFace, V.Face, _boothBg != null ? Color.clear : Ui.Booth * 1.2f, true);
            // 관련 없음: 초상 ↔ 통행증 이름 칸
            OnCellClicked(_boothCell);
            OnCellClicked(Cell(Source.TravelPass, Field.Name));
            log.AppendLine($"  초상 ↔ 이름: 안내 줄 {Line()}");
            yield return ck.Shot("day1_line_unrelated");
            SetInspect(false);
            CloseDoc();
            yield return new WaitForSeconds(0.2f);
            // 4) 서류 집기 (통행증)
            yield return Grab(0, "day1_grab_pass");
            // 5) 처분 → 다음 방문자 (방문자 1명 처리)
            Decide(V.Correct);
            log.AppendLine($"  처분 {V.Correct} / 판정 띠 {_verdictBand.gameObject.activeSelf}");
            yield return ck.Shot("day1_decided");
            Next();
            yield return new WaitForSeconds(DropTime + DropStagger * 2 + 0.2f);
            log.AppendLine($"  다음: {_counter.text} / 초상 칸 틀 {Frame(_boothCell)}");
            yield return ck.Shot("day1_next_visitor");
            // 6) 2일차 DB 사진 칸
            ShowStartScreen(); Press("Day2"); Press("Start");
            yield return new WaitForSeconds(DropTime + DropStagger * 2 + 0.2f);
            yield return SkipUntil(() => Record != null);
            _termTab = 0; RebuildTerminal();
            var dbPhoto = Cell(Source.Database, Field.Photo);
            SetInspect(true);
            OnCellClicked(_boothCell);
            OnCellClicked(dbPhoto);
            log.AppendLine($"2일차 {_counter.text} {Who(V)}: DB 사진 칸 {Frame(dbPhoto)} / 안내 줄 {Line()}");
            yield return ck.Shot("day2_db_photo");
            SetInspect(false);
            // 7) 검역 소견서 · 입성 사유서 집기 (C207: 검역 소견서 6일차~ → 6일차. 전에는 3일차)
            ShowStartScreen(); Press("Day6"); Press("Start");
            yield return new WaitForSeconds(DropTime + DropStagger * 2 + 0.2f);
            yield return SkipUntil(() => _docKinds.Contains(Doc.Cert) && _docKinds.Contains(Doc.Permit));
            log.AppendLine($"6일차 {_counter.text} {Who(V)} 서류 {string.Join(",", _docKinds)}");
            if (_docKinds.Contains(Doc.Cert)) yield return Grab(_docKinds.IndexOf(Doc.Cert), "day6_grab_cert");
            if (_docKinds.Contains(Doc.Permit)) yield return Grab(_docKinds.IndexOf(Doc.Permit), "day6_grab_permit");
            // 8) 5일차 신고 버튼
            ShowStartScreen(); Press("Day5"); Press("Start");
            yield return new WaitForSeconds(DropTime + DropStagger * 2 + 0.2f);
            yield return SkipUntil(() => true);
            log.AppendLine($"5일차 {_counter.text} {Who(V)}: {Btn(_reportBtn)} / {Btn(_killBtn)}");
            yield return Move(Scr(_reportBtn.image.rectTransform), false);
            yield return ck.Shot("day5_report_hover");
            log.AppendLine($"  신고 올림: 덮개 색 {Tint(_reportBtn)}");
            yield return Move(new Vector2(10, 10), false);
            log.AppendLine(OverflowLog());
            yield return EndCheck(dir, "uicheck_log.txt", log);
        }

        // ───────────── 받은 그림 그대로 적용 확인 (-artcheck <폴더>, C128) ─────────────
        // 1일차 처음(하루 시작 창)부터 방문자 1명 처리까지 + 로그 버튼 올림·클릭·로그 열림 + 매뉴얼 + 다음 방문자 버튼 3상태.
        // 이어서 2일차 단말기 탭 2종 · 검역 소견서 (작은 서류 · 펼침 · 도장 없는 경우)
        IEnumerator ArtCheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var ck = new CheckLog(dir);
            var log = ck.Log;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            var mouse = InputSystem.AddDevice<Mouse>("ArtCheckMouse");
            Vector2 mp = new(10, 10);
            IEnumerator Move(Vector2 p)
            {
                InputSystem.QueueStateEvent(mouse, new UnityEngine.InputSystem.LowLevel.MouseState { position = p, delta = p - mp });
                mp = p;
                yield return null;
                yield return null;
            }
            Vector2 Scr(RectTransform r) => RectTransformUtility.WorldToScreenPoint(null, r.TransformPoint(r.rect.center));
            string Size(Graphic g) => g == null ? "없음" : $"{g.rectTransform.rect.width:0}×{g.rectTransform.rect.height:0}";
            string Pic(Image i) => i == null || i.sprite == null ? "없음" : $"{(i.overrideSprite ?? i.sprite).name} {Size(i)}";
            IEnumerator SkipUntil(Func<bool> ok)
            {
                for (float until = Time.time + 60f; Time.time < until && _overlay == null;)
                {
                    yield return null;
                    if (_talking) { _talkSkip = true; continue; }
                    if (!IsStory(V) && ok()) { while (_dropCo != null) yield return null; yield break; }
                    if (!_decided) Decide(IsStory(V) ? Verdict.Deny : V.Correct);
                    Next();
                }
            }
            var ped = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };

            yield return null;
            log.AppendLine($"[{DateTime.Now:HH:mm:ss}] seed {_seed} / 화면 {Screen.width}x{Screen.height}");
            log.AppendLine($"택일: 대화창 {ReceivedArt.Dialog} · 검역 소견서 {ReceivedArt.Cert} · 매뉴얼 {ReceivedArt.Manual} · 단말기 탭 {ReceivedArt.TermTab} · 다음 버튼 {ReceivedArt.NextBtn} · 하루 시작 창 {ReceivedArt.DayStart}");
            // 1) 1일차 처음: 시작 화면 → 하루 시작 창
            Press("Day1");
            var panel = _overlay.GetComponentsInChildren<RectTransform>().FirstOrDefault(r => r.name == "Fit" && r.parent.name == "Panel");
            log.AppendLine($"하루 시작 창: 그림 {(panel != null ? Size(panel.GetComponentInChildren<Image>()) : "없음(색 상자)")} / 글 \"{OverlayTexts()}\"");
            yield return ck.Shot("day1_day_start");
            Press("Start");
            yield return new WaitForSeconds(DropTime + DropStagger * 2 + 0.2f);
            yield return SkipUntil(() => !V.PassMissing);
            log.AppendLine($"1일차 {_counter.text} {Who(V)}");
            log.AppendLine($"  위쪽 바: 날짜 \"{_header.text}\" 칸 {Size(_header)} · 번호 \"{_counter.text}\" 칸 {Size(_counter)} · 규칙 칸 {Size(_rule)} 글자 {_rule.cachedTextGenerator.fontSizeUsedForBestFit}px");
            log.AppendLine($"  대화창: 그림 {Pic(_bubble.GetComponentsInChildren<Image>().FirstOrDefault(i => i.name == "Art"))} / 글 칸 {Size(_speech)} 글자 {_speech.cachedTextGenerator.fontSizeUsedForBestFit}px \"{_speech.text}\"");
            var logBtn = GameObject.Find("LogOpen").GetComponent<Button>();
            log.AppendLine($"  로그 버튼: {Pic(logBtn.image)}");
            log.AppendLine($"  단말기 탭: {string.Join(" / ", _termTabs.Select(b => $"{b.GetComponentInChildren<Text>().text} {Pic(b.image)} 보임 {b.gameObject.activeInHierarchy}"))}");
            log.AppendLine($"  매뉴얼: {string.Join(" | ", _termContent.GetComponentsInChildren<Text>().Select(x => x.text))}");
            yield return ck.Shot("day1_visitor");
            // 2) 대화 로그 버튼: 올림 · 클릭 · 로그 열림
            yield return Move(Scr(logBtn.image.rectTransform));
            yield return ck.Shot("day1_log_hover");
            log.AppendLine($"  로그 버튼 올림: {Pic(logBtn.image)}");
            logBtn.OnPointerDown(ped);
            yield return ck.Shot("day1_log_pressed");
            log.AppendLine($"  로그 버튼 클릭: {Pic(logBtn.image)}");
            logBtn.OnPointerUp(ped);
            logBtn.onClick.Invoke();
            yield return Move(new Vector2(10, 10));
            EventSystem.current.SetSelectedGameObject(null);
            log.AppendLine($"  로그 열림 {LogOpen}");
            yield return ck.Shot("day1_log_open");
            SetLog(false);
            // 3) 처분 → 다음 방문자 버튼 기본 · 올림 · 클릭 → 다음 방문자 (1명 처리)
            Decide(V.Correct);
            log.AppendLine($"  처분 {V.Correct} / 다음 버튼 {Pic(_nextBtn.image)} 글자 \"{_nextBtn.GetComponentInChildren<Text>().text}\"");
            yield return ck.Shot("day1_decided_next");
            yield return Move(Scr(_nextBtn.image.rectTransform));
            yield return Move(Scr(_nextBtn.image.rectTransform) + new Vector2(3, 1));
            yield return new WaitForSeconds(0.2f);
            yield return ck.Shot("day1_next_hover");
            log.AppendLine($"  다음 버튼 올림: {Pic(_nextBtn.image)}");
            _nextBtn.OnPointerDown(ped);
            yield return ck.Shot("day1_next_pressed");
            log.AppendLine($"  다음 버튼 클릭: {Pic(_nextBtn.image)}");
            _nextBtn.OnPointerUp(ped);
            yield return Move(new Vector2(10, 10));
            EventSystem.current.SetSelectedGameObject(null);
            Next();
            yield return new WaitForSeconds(DropTime + DropStagger * 2 + 0.2f);
            log.AppendLine($"  다음: {_counter.text}");
            yield return ck.Shot("day1_visitor2");
            // 4) 6일차: 단말기 탭 2종 · 검역 소견서 (C207: 검역 소견서 6일차~. 전에는 2일차)
            ShowStartScreen(); Press("Day6");
            yield return ck.Shot("day6_day_start");
            Press("Start");
            yield return new WaitForSeconds(DropTime + DropStagger * 2 + 0.2f);
            yield return SkipUntil(() => Record != null && _docKinds.Contains(Doc.Cert));
            if (_overlay == null)
            {
                log.AppendLine($"6일차 {_counter.text} {Who(V)} 서류 {string.Join(",", _docKinds)}");
                _termTab = 0; RebuildTerminal();
                log.AppendLine($"  탭 DB 선택: {string.Join(" / ", _termTabs.Select(b => Pic(b.image)))}");
                yield return ck.Shot("day6_tab_db");
                _termTab = 1; RebuildTerminal();
                log.AppendLine($"  탭 매뉴얼 선택: {string.Join(" / ", _termTabs.Select(b => Pic(b.image)))}");
                log.AppendLine($"  매뉴얼: {string.Join(" | ", _termContent.GetComponentsInChildren<Text>().Select(x => x.text))}");
                yield return ck.Shot("day6_tab_manual");
                int ci = _docKinds.IndexOf(Doc.Cert);
                var small = _smallDocs[ci].GetComponentInChildren<Button>();
                log.AppendLine($"  작은 검역 소견서: {Pic(small.image)}");
                OpenDoc(ci);
                yield return new WaitForSeconds(ZoomTime + 0.1f);
                log.AppendLine($"  펼친 검역 소견서: 칸 {string.Join(", ", _cells.Where(c => c.Src == Source.Quarantine).Select(c => $"{c.Field} {Size(c.Bg)}"))} / 도장 \"{V.Cert.Stamp}\"");
                yield return ck.Shot("day6_cert_open");
                string stamp = V.Cert.Stamp;
                V.Cert.Stamp = ""; RebuildDoc();
                log.AppendLine($"  (확인용으로 도장을 지워) 도장 덮개 {_docContent.GetComponentsInChildren<Image>().Any(i => i.name == "StampCover")}");
                yield return ck.Shot("day6_cert_no_stamp");
                V.Cert.Stamp = stamp; RebuildDoc();
                CloseDoc();
            }
            else log.AppendLine("6일차: DB·검역 소견서가 있는 방문자 없음");
            log.AppendLine(OverflowLog());
            yield return EndCheck(dir, "artcheck_log.txt", log);
        }

        // ───────────── 제거·신고 잠김 확인 (-lockcheck <폴더>, C125) ─────────────
        // 실제 마우스 입력으로 누름: 켜진 때 → 판정됨 · 자물쇠 없음 / 잠긴 때(스토리 인물) → 그대로 · 자물쇠 보임. 화면 배치(머리글 숨김·로그 버튼 왼쪽)도 같은 장면으로 찍음
        IEnumerator LockCheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var ck = new CheckLog(dir);
            var log = ck.Log;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            var mouse = InputSystem.AddDevice<Mouse>("LockCheckMouse");
            Vector2 mp = new(10, 10);
            IEnumerator Move(Vector2 p, bool down)
            {
                var s = new UnityEngine.InputSystem.LowLevel.MouseState { position = p, delta = p - mp }.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left, down);
                InputSystem.QueueStateEvent(mouse, s);
                mp = p;
                yield return null;
                yield return null;
            }
            IEnumerator Click(Button b)
            {
                Vector2 p = RectTransformUtility.WorldToScreenPoint(null, b.image.rectTransform.TransformPoint(b.image.rectTransform.rect.center));
                yield return Move(p, false);
                yield return Move(p, true);
                yield return Move(p, false);
            }
            string State(string tag, Button b, GameObject cover) =>
                $"  {tag}: 보임 {b.gameObject.activeInHierarchy} / 누를 수 있음 {b.interactable} / 자물쇠 {(cover != null && cover.activeSelf ? "가림(안 보임)" : "보임")}";
            IEnumerator SkipUntil(Func<bool> ok)
            {
                for (float until = Time.time + 90f; Time.time < until && _overlay == null;)
                {
                    yield return null;
                    if (ok()) { while (_dropCo != null) yield return null; yield break; }
                    if (_talking) { _talkSkip = true; continue; }
                    if (!_decided) Decide(IsStory(V) ? Verdict.Deny : V.Correct);
                    Next();
                }
            }
            IEnumerator StartDay(string day)
            {
                ShowStartScreen(); Press(day); Press("Start");
                yield return new WaitForSeconds(DropTime + DropStagger * 2 + 0.2f);
            }

            yield return null;
            log.AppendLine($"[{DateTime.Now:HH:mm:ss}] seed {_seed} / 화면 {Screen.width}x{Screen.height}");
            log.AppendLine($"영역 머리글 보임 {ZoneNames} / 대화 로그 버튼 자리 x {GameObject.Find("LogOpen")?.GetComponent<RectTransform>().anchorMin.x:0.00}~{GameObject.Find("LogOpen")?.GetComponent<RectTransform>().anchorMax.x:0.00}");
            // 1) 1일차 일반 방문자: 제거 켜짐 → 자물쇠 없음, 누르면 판정됨 (C123 캡처 03과 같은 장면: 같은 seed · 첫 통행증 방문자)
            yield return StartDay("Day1");
            yield return SkipUntil(() => !IsStory(V) && !V.PassMissing);
            log.AppendLine($"1일차 {_counter.text} {Who(V)} 정답 {V.Correct}");
            log.AppendLine(State("사살", _killBtn, _killLock));
            ck.Expect(_killBtn.interactable && _killLock.activeSelf, "1일차 사살 켜짐 · 자물쇠 안 보임");
            yield return ck.Shot("day1_visitor_kill_on");
            int before = _ledger.Entries.Count;
            yield return Click(_killBtn);
            yield return new WaitForSeconds(0.2f);
            log.AppendLine($"  사살 클릭 → 판정됨 {_decided} / 판정 기록 {before}→{_ledger.Entries.Count}");
            ck.Expect(_decided && _ledger.Entries.Count == before + 1, "1일차 사살 클릭 → 판정 기록 1건 늘어남");
            log.AppendLine(State("사살 (판정 뒤)", _killBtn, _killLock));
            yield return ck.Shot("day1_kill_clicked");
            yield return Move(new Vector2(10, 10), false);
            // 2) 3일차 진00 (스토리 인물): 대사 뒤 제거 잠김 → 자물쇠 보임, 실제 클릭해도 그대로
            yield return StartDay("Day3");
            yield return SkipUntil(() => V.Story == "jin");
            yield return SkipTalk();
            yield return new WaitForSeconds(0.2f);
            log.AppendLine($"3일차 {_counter.text} 진00 (스토리 인물)");
            log.AppendLine(State("사살", _killBtn, _killLock));
            log.AppendLine($"  통과 누를 수 있음 {_passBtn.interactable} / 거부 누를 수 있음 {_denyBtn.interactable}");
            ck.Expect(!_killBtn.interactable && !_killLock.activeSelf, "3일차 진00 사살 잠김 · 자물쇠 보임");
            yield return ck.Shot("day3_jin_kill_locked");
            before = _ledger.Entries.Count;
            yield return Click(_killBtn);
            yield return new WaitForSeconds(0.2f);
            log.AppendLine($"  잠긴 사살 클릭 → 판정됨 {_decided} / 판정 기록 {before}→{_ledger.Entries.Count} / 판정 띠 {_verdictBand.gameObject.activeSelf}");
            ck.Expect(!_decided && _ledger.Entries.Count == before, "잠긴 사살 클릭 → 그대로 (판정 없음)");
            yield return ck.Shot("day3_jin_kill_locked_clicked");
            yield return Move(new Vector2(10, 10), false);
            // 3) 4일차: 신고 숨김, 제거 켜짐
            yield return StartDay("Day4");
            yield return SkipUntil(() => !IsStory(V));
            log.AppendLine($"4일차 {_counter.text} {Who(V)}");
            log.AppendLine(State("사살", _killBtn, _killLock));
            log.AppendLine(State("신고", _reportBtn, _reportLock));
            ck.Expect(_killBtn.interactable && !_reportBtn.gameObject.activeInHierarchy, "4일차 사살 켜짐 · 신고 숨김");
            // 4) 5일차 일반 방문자: 신고·제거 켜짐 → 둘 다 자물쇠 없음 (C123 캡처 17과 같은 장면)
            yield return StartDay("Day5");
            yield return SkipUntil(() => !IsStory(V));
            log.AppendLine($"5일차 {_counter.text} {Who(V)}");
            log.AppendLine(State("사살", _killBtn, _killLock));
            log.AppendLine(State("신고", _reportBtn, _reportLock));
            ck.Expect(_killBtn.interactable && _killLock.activeSelf && _reportBtn.interactable && _reportLock.activeSelf, "5일차 신고·사살 켜짐 · 자물쇠 안 보임");
            yield return ck.Shot("day5_report_kill_on");
            // C130: 5일차 신고 버튼 기본 · 마우스 올림 (C124부터 이어진 확인)
            string Pic(Button b) => b.image == null ? "없음" : $"{(b.image.overrideSprite ?? b.image.sprite)?.name} 색 {b.image.canvasRenderer.GetColor()}";
            log.AppendLine($"  신고 기본: {Pic(_reportBtn)}");
            yield return ck.Shot("day5_report_normal");
            Vector2 rp = RectTransformUtility.WorldToScreenPoint(null, _reportBtn.image.rectTransform.TransformPoint(_reportBtn.image.rectTransform.rect.center));
            yield return Move(rp, false);
            yield return Move(rp + new Vector2(3, 1), false);
            yield return new WaitForSeconds(0.2f);
            log.AppendLine($"  신고 올림: {Pic(_reportBtn)}");
            yield return ck.Shot("day5_report_hover");
            before = _ledger.Entries.Count;
            yield return Click(_reportBtn);
            yield return new WaitForSeconds(0.2f);
            log.AppendLine($"  신고 클릭 → 판정됨 {_decided} / 판정 기록 {before}→{_ledger.Entries.Count}");
            ck.Expect(_decided && _ledger.Entries.Count == before + 1, "5일차 신고 클릭 → 판정 기록 1건 늘어남");
            yield return Move(new Vector2(10, 10), false);
            // C130: 판정 띠 — 맞으면 띠 없음, 틀리면 오답 띠 ("정답" 글자 없음)
            string BandText() => _verdictText.text + (_verdictWhy != null ? " / " + _verdictWhy.text : "");
            Next();
            yield return new WaitForSeconds(DropTime + DropStagger * 2 + 0.2f);
            yield return SkipUntil(() => !IsStory(V) && !_talking);
            if (_overlay == null)
            {
                Decide(V.Correct);
                yield return new WaitForSeconds(0.2f);
                log.AppendLine($"5일차 {_counter.text} {Who(V)} 맞게 처분 {V.Correct} → 판정 띠 보임 {_verdictBand.gameObject.activeSelf}");
                ck.Expect(_decided && !_verdictBand.gameObject.activeSelf, "맞게 판정 → 판정 띠 안 보임");
                yield return ck.Shot("band_correct_none", 0.5f);
                Next();
                yield return new WaitForSeconds(DropTime + DropStagger * 2 + 0.2f);
                yield return SkipUntil(() => !IsStory(V) && !_talking);
            }
            if (_overlay == null)
            {
                Verdict wrong = V.Correct == Verdict.Pass ? Verdict.Deny : Verdict.Pass;
                Decide(wrong);
                yield return new WaitForSeconds(0.2f);
                log.AppendLine($"5일차 {_counter.text} {Who(V)} 틀리게 처분 {wrong} (맞는 처분 {V.Correct}) → 판정 띠 보임 {_verdictBand.gameObject.activeSelf} / 글 \"{BandText()}\"");
                ck.Expect(_verdictBand.gameObject.activeSelf && !BandText().Contains("정답"), "틀리게 판정 → 오답 띠 보임 · \"정답\" 글자 없음");
                yield return ck.Shot("band_wrong", 0.5f);
            }
            else log.AppendLine("판정 띠 확인: 5일차가 먼저 끝남");
            log.AppendLine($"실패 {ck.Fails}건");
            log.AppendLine(OverflowLog());
            yield return EndCheck(dir, "lockcheck_log.txt", log);
        }

        // ───────────── 서류 끌어 옮기기 확인 (-dragcheck <폴더>) ─────────────
        // 마우스 입력을 넣어 실제 UI 입력 경로로 확인 (C114): 끌기 → 놓은 자리 유지 · 짧게 누르기 → 확대 · 집기 그림 · 내려오는 중/대사 중/정산 창 안 끌림 · 새 방문자 다시 내려옴
        IEnumerator DragCheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var ck = new CheckLog(dir);
            var log = ck.Log;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            var mouse = InputSystem.AddDevice<Mouse>("DragCheckMouse");
            Vector2 mp = new(10, 10);
            ck.ShotStyle(numbered: false);
            IEnumerator Move(Vector2 p, bool down)
            {
                var s = new UnityEngine.InputSystem.LowLevel.MouseState { position = p, delta = p - mp }.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left, down);
                InputSystem.QueueStateEvent(mouse, s);
                mp = p;
                yield return null;
                yield return null;
            }
            // 누른 채 from → to 로 끌기. atHold: 놓기 전 상태 기록, hold: 놓기 전 장면 사진
            IEnumerator Drag(Vector2 from, Vector2 to, string hold = null, Action atHold = null)
            {
                yield return Move(from, false);
                yield return Move(from, true);
                for (int s = 1; s <= 12; s++) yield return Move(Vector2.Lerp(from, to, s / 12f), true);
                atHold?.Invoke();
                if (hold != null) yield return ck.Shot(hold, 0.1f);
                yield return Move(to, false);
            }
            IEnumerator Click(Vector2 at)
            {
                yield return Move(at, false);
                yield return Move(at, true);
                yield return Move(at, false);
            }
            void Check(string what, bool ok, string detail)
            {
                if (!ok) ck.Fails++;
                log.AppendLine($"  {what}: {(ok ? "OK" : "FAIL")} / {detail}");
            }
            Button Btn(int i) => _smallDocs[i].GetComponentInChildren<Button>();
            Vector2 Scr(int i) { var r = Btn(i).image.rectTransform; return RectTransformUtility.WorldToScreenPoint(null, r.TransformPoint(r.rect.center)); }
            DragMove Dm(int i) => Btn(i).GetComponent<DragMove>();
            string Pos(int i) => $"{_smallDocs[i].anchoredPosition.x:0},{_smallDocs[i].anchoredPosition.y:0}";
            int Shown(int i) => Btn(i).transform.Cast<Transform>().Count(c => c.gameObject.activeSelf);
            Vector2 step = new(Screen.width * 0.12f, -Screen.height * 0.12f);
            Vector2 a;

            yield return null;
            log.AppendLine($"[{DateTime.Now:HH:mm:ss}] seed {_seed} / 화면 {Screen.width}x{Screen.height} / 마우스 {mouse.name} / 배율 {GrabScale}");

            // ── C158 일차 지정: -day N [-dayto M] [-visitor K] ──
            // N일차(~M일차)마다 그날 나오는 서류 종류를 다 낸 방문자(-visitor K면 그 방문자)로, 서류마다 열기 → 닫기 4가지
            //   (확대된 서류 다시 클릭 · 닫기 버튼 · Esc · 끌어 옮긴 뒤 열고 다시 클릭) 를 실제 마우스 · 키 입력으로 하고
            //   닫을 때마다 작은 서류 · 온도계 · 청진기가 보이고 그 자리를 누르면 그것이 눌리는지 로그 1줄. 일차마다 닫은 뒤 캡처 1장
            int closeDay = ArgInt("-day", 0);
            if (closeDay >= 1 && closeDay <= _days.Count)
            {
                int closeTo = Mathf.Clamp(ArgInt("-dayto", closeDay), closeDay, _days.Count);
                int pickVisitor = ArgInt("-visitor", 0);
                var kb = InputSystem.AddDevice<Keyboard>("DragCheckKeyboard");
                float settle = DropTime + DropStagger * 3 + 0.25f;
                int hiddenTotal = 0;
                // 그 칸 가운데를 눌렀을 때 맨 위에서 받는 UI가 그 칸 안인지 (다른 것에 덮이지 않았는지)
                bool TopHit(RectTransform target)
                {
                    var c = RectTransformUtility.WorldToScreenPoint(null, target.TransformPoint(target.rect.center));
                    var hits = new List<RaycastResult>();
                    EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = c }, hits);
                    return hits.Count > 0 && hits[0].gameObject.transform.IsChildOf(target);
                }
                // 지금 작은 서류 · 도구 보임 상태 (안 보인 수, 글)
                (int hidden, string text) Seen()
                {
                    int hidden = 0;
                    var parts = new List<string>();
                    for (int i = 0; i < _smallDocs.Count; i++)
                    {
                        var b = Btn(i);
                        bool s = b.gameObject.activeInHierarchy && Mathf.Approximately(_smallDocs[i].localScale.x, 1f) && TopHit(b.image.rectTransform);
                        if (!s) hidden++;
                        parts.Add($"{DocName(_docKinds[i])} {(s ? "보임" : "안 보임")}");
                    }
                    foreach (var (t, name, on) in new[] { (_thermoBtn, "온도계", Day.Thermometer), (_stethoBtn, "청진기", Day.Stethoscope) })
                    {
                        if (!on) { parts.Add($"{name} 없는 날"); continue; }
                        bool s = _boxBtn.gameObject.activeInHierarchy && TopHit(_boxBtn.image.rectTransform); // C211: 도구는 테이블 위 상자 안
                        if (!s) hidden++;
                        parts.Add($"{name} {(s ? "보임" : "안 보임")}");
                    }
                    return (hidden, string.Join(" · ", parts));
                }
                bool UnderHidden() => !_tray.gameObject.activeInHierarchy; // C211: 온도계 · 청진기는 서류 아래가 아니라 테이블 위 상자 안
                Vector2 ScrOf(RectTransform r) => RectTransformUtility.WorldToScreenPoint(null, r.TransformPoint(r.rect.center));
                IEnumerator Esc()
                {
                    kb.MakeCurrent();
                    InputSystem.QueueStateEvent(kb, new UnityEngine.InputSystem.LowLevel.KeyboardState(Key.Escape));
                    yield return null; yield return null;
                    InputSystem.QueueStateEvent(kb, new UnityEngine.InputSystem.LowLevel.KeyboardState());
                    yield return null; yield return null;
                }
                string[] ways = { "다시 클릭", "닫기 버튼", "Esc", "끈 뒤 열고 다시 클릭" };
                for (int d = closeDay; d <= closeTo; d++)
                {
                    ChooseDay(d - 1);
                    StartDay();
                    var want = new List<Doc> { Doc.Pass };
                    if (CertDay) want.Add(Doc.Cert);
                    if (PermitDay) want.Add(Doc.Permit);
                    if (Day.HasDetail) want.Add(Doc.Detail);
                    if (pickVisitor >= 1) { _vi = Mathf.Clamp(pickVisitor - 1, 0, _visitors.Count - 1); ShowVisitor(); }
                    else
                    {
                        // 그날 나오는 서류 종류를 다 낸 방문자 (문제 없는 일반 방문자)
                        var gen = new VisitorGenerator(_db, _seed + d * 101);
                        Visitor full = null;
                        for (int t = 0; t < 400 && full == null; t++)
                        {
                            var v = gen.Generate(Day, ErrorKind.None);
                            if (!v.PassMissing && (!want.Contains(Doc.Cert) || v.Cert != null) && (!want.Contains(Doc.Permit) || v.Permit != null) && (!want.Contains(Doc.Detail) || v.Detail != null)) full = v;
                        }
                        if (full != null) { StopTalk(); _visitors[_vi] = full; ShowVisitor(); }
                        else log.AppendLine("  서류를 다 낸 방문자 못 만듦 — 첫 방문자로 확인");
                    }
                    yield return SkipTalk();
                    yield return new WaitForSeconds(settle);
                    log.AppendLine($"{d}일차 {_counter.text} {Who(V)} / 그날 서류 [{string.Join(", ", want.Select(DocName))}] / 이 방문자 서류 [{string.Join(", ", _docKinds.Select(DocName))}] / 온도계 {(Day.Thermometer ? "있음" : "없음")} · 청진기 {(Day.Stethoscope ? "있음" : "없음")}");
                    if (pickVisitor < 1) Check($"{d}일차 그날 서류 종류 전부 나옴", want.All(_docKinds.Contains), $"{_docKinds.Count}/{want.Count}종");
                    var first = Seen();
                    Check($"{d}일차 처음 (연 적 없음) 다 보임", first.hidden == 0, first.text);
                    int dayHidden = 0;
                    for (int i = 0; i < _docKinds.Count; i++)
                    {
                        for (int w = 0; w < ways.Length; w++)
                        {
                            string moved = "";
                            if (w == 3)
                            {
                                // 끌어 옮기기: 통행증은 오른쪽으로 (아래는 온도계 · 청진기 자리), 나머지 서류는 위로 조금
                                string pBefore = Pos(i);
                                a = Scr(i);
                                yield return Drag(a, a + (_docKinds[i] == Doc.Pass ? new Vector2(12, 0) : new Vector2(0, 12)));
                                yield return new WaitForSeconds(0.15f);
                                moved = $" (자리 {pBefore} → {Pos(i)})";
                            }
                            yield return Click(Scr(i));
                            yield return new WaitForSeconds(ZoomTime + 0.15f);
                            bool opened = DocOpen && _tab == i, under = UnderHidden();
                            if (w == 0 || w == 3) yield return Click(ScrOf(_docView));
                            else if (w == 1) yield return Click(ScrOf((RectTransform)_docView.Find("Close")));
                            else yield return Esc();
                            yield return new WaitForSeconds(ZoomTime + 0.15f);
                            var s = Seen();
                            dayHidden += s.hidden;
                            Check($"{d}일차 {DocName(_docKinds[i])} {ways[w]}{moved}", opened && under && !DocOpen && s.hidden == 0,
                                $"열림 {opened} · 연 동안 아래층 숨김 {under} · 닫힘 {!DocOpen} / 닫은 뒤 {s.text}");
                        }
                    }
                    hiddenTotal += dayHidden;
                    log.AppendLine($"  {d}일차 닫은 뒤 안 보인 것 {dayHidden}");
                    yield return ck.Shot($"day{d}_closed", 0.2f);
                }
                log.AppendLine($"닫은 뒤 안 보인 것 합계 {hiddenTotal}");
                log.AppendLine($"FAIL {ck.Fails}");
                yield return EndCheck(dir, "dragcheck_log.txt", log, HasArg("-stay"));
                yield break;
            }

            // 1) 1일차: 끌기 → 끄는 동안 확대, 놓은 자리 유지 (확대 창은 안 열림)
            Press("Day1");
            Press("Start");
            yield return new WaitForSeconds(DropTime + DropStagger * 2 + 0.2f);
            log.AppendLine($"1일차 {_counter.text} / 서류 {string.Join(",", _docKinds)}");
            string p0 = Pos(0);
            a = Scr(0);
            float scaleHeld = 0f; bool dragging = false;
            // 끌기 전 · 끄는 중 · 놓은 뒤 사진을 나란히 보면 옮긴 자리가 보이게 서류 중심 화면 좌표(왼쪽 위 기준)도 적음 (C116 QA 항목 7)
            string At() { var c = Scr(0); return $"{c.x:0},{Screen.height - c.y:0}"; }
            log.AppendLine($"  끌기 전 서류 중심 {At()}");
            yield return ck.Shot("00_drag_before", 0.1f);
            string atHeld = "";
            yield return Drag(a, a + step, "01_drag_holding", () => { scaleHeld = _smallDocs[0].localScale.x; dragging = Dm(0).Dragging; atHeld = At(); });
            log.AppendLine($"  끄는 중 서류 중심 {atHeld} / 놓은 뒤 {At()}");
            yield return new WaitForSeconds(ZoomTime + 0.1f);
            Check("끄는 동안 확대", dragging && Mathf.Approximately(scaleHeld, GrabScale), $"끄는 중 {dragging}, 배율 {scaleHeld:0.00}");
            Check("놓은 자리 유지", Pos(0) != p0 && !DocOpen && Mathf.Approximately(_smallDocs[0].localScale.x, 1f), $"자리 {p0} → {Pos(0)}, 놓은 뒤 배율 {_smallDocs[0].localScale.x:0.00}, 확대 열림 {DocOpen}");
            yield return ck.Shot("02_drag_dropped", 0.2f);
            // 칸 밖으로 멀리 끌어도 서류 검토 칸 안에 남음. C188 (4차 회의 버그 3 투명 벽): 위로 끌면 서류 검토 칸 맨 위까지 올라감 (전에는 Tray 위 끝에서 멈춤)
            a = Scr(0);
            yield return Drag(a, a + new Vector2(Screen.width, Screen.height));
            var tr = Dm(0).BoundsInArea(); var dr = _smallDocs[0];
            float trayTop = _tray.rect.yMax;
            Vector3 lp = dr.localPosition;
            bool inside = lp.x + dr.rect.xMax <= tr.xMax + 1f && lp.y + dr.rect.yMax <= tr.yMax + 1f;
            bool reachTop = lp.y + dr.rect.yMax >= tr.yMax - 1f && lp.y + dr.rect.yMax > trayTop + 1f;
            Check("칸 밖으로 안 나감", inside && !DocOpen, $"자리 {Pos(0)}, 서류 오른쪽 위 {lp.x + dr.rect.xMax:0},{lp.y + dr.rect.yMax:0} / 칸 {tr.xMax:0},{tr.yMax:0}");
            Check("C188 위로 끌면 서류 검토 칸 맨 위까지 (투명 벽 없음)", reachTop, $"서류 위 끝 {lp.y + dr.rect.yMax:0} / 서류 검토 칸 위 끝 {tr.yMax:0} / 옛 Tray 위 끝 {trayTop:0}");
            yield return ck.Shot("03_drag_clamped", 0.2f);
            // 2) 짧게 누르기 → 지금처럼 확대 (옮긴 자리에서 커짐)
            string p1 = Pos(0);
            yield return Click(Scr(0));
            yield return new WaitForSeconds(ZoomTime + 0.1f);
            Check("짧게 누르면 확대", DocOpen && Pos(0) == p1, $"확대 열림 {DocOpen}, 자리 {p1} → {Pos(0)}");
            yield return ck.Shot("04_click_open", 0.1f);
            CloseDoc();
            // 3) 집기 그림 파일이 있을 때 (파일을 넣은 것과 같게 그림을 끼움) → 집는 동안 그 그림, 놓으면 원래 그림
            var tex = new Texture2D(300, 200);
            var px = new Color[300 * 200];
            for (int y = 0; y < 200; y++)
                for (int x = 0; x < 300; x++)
                    px[y * 300 + x] = x < 12 || x > 287 || y < 12 || y > 187 ? new Color(0.2f, 0.1f, 0.05f) : (x / 20 + y / 20) % 2 == 0 ? new Color(1f, 0.6f, 0.2f) : new Color(1f, 0.85f, 0.5f);
            tex.SetPixels(px);
            tex.Apply();
            Ui.PutArt("doc_grab", Sprite.Create(tex, new Rect(0, 0, 300, 200), new Vector2(0.5f, 0.5f)));
            int before = Shown(0);
            bool grabOn = false; int shownHeld = -1;
            a = Scr(0);
            yield return Drag(a, a - step, "05_grab_art_holding", () =>
            {
                var g = Btn(0).transform.Find("Grab");
                grabOn = g != null && g.gameObject.activeSelf;
                shownHeld = Shown(0);
            });
            yield return new WaitForSeconds(0.1f);
            var g2 = Btn(0).transform.Find("Grab");
            Check("집기 그림 보임 → 놓으면 원래 그림", grabOn && shownHeld == 1 && g2 != null && !g2.gameObject.activeSelf && Shown(0) == before, $"집는 동안 집기 그림 {grabOn} (보이는 칸 {shownHeld}) / 놓은 뒤 집기 그림 {g2 != null && g2.gameObject.activeSelf} (보이는 칸 {before} → {Shown(0)})");
            yield return ck.Shot("06_grab_art_dropped", 0.1f);
            Ui.PutArt("doc_grab", null);
            // 4) 새 방문자: 내려오는 중에는 안 끌림 → 다 내려오면 처음 자리
            Decide(V.Correct);
            Next();
            // C207: 다음 방문자가 통행증을 안 낸 방문자면 끌 서류가 없어 멈춤 (seed에 따라) → 서류 있는 방문자로 바꿔 내려오게 함
            if (V.PassMissing) { StopTalk(); _visitors[_vi] = new VisitorGenerator(_db, _seed + 77).Generate(Day, ErrorKind.None); ShowVisitor(); }
            yield return null;
            a = Scr(0);
            yield return Drag(a, a + step);
            yield return new WaitForSeconds(DropTime + DropStagger * 2 + 0.2f);
            Check("새 방문자 다시 내려옴 (내려오는 중 안 끌림)", Pos(0) == "0,0", $"{_counter.text} 자리 {Pos(0)}");
            yield return ck.Shot("07_new_visitor_redrop", 0.1f);
            // 5) 3일차 스토리 인물(서류를 내는 인물) 대사 중: 안 끌림
            ShowStartScreen();
            Press("Day3");
            Press("Start");
            bool talkChecked = false, multiChecked = false;
            // 서류 여러 장 (3일차 통행증·소견서·사유서): 한 장씩 끌면 그 서류만 옮겨지고 맨 위로 옴, 다른 서류 자리는 그대로
            bool MultiReady() => !multiChecked && _smallDocs.Count >= 2 && !_talking && !TalkBlocked() && !_decided && !DocOpen;
            IEnumerator MultiDrag()
            {
                while (_dropCo != null) yield return null;
                multiChecked = true;
                bool ok = true;
                var moves = new List<string>();
                for (int i = 0; i < _smallDocs.Count; i++)
                {
                    var ps = Enumerable.Range(0, _smallDocs.Count).Select(Pos).ToList();
                    a = Scr(i);
                    // 통행증(왼쪽 큰 칸)은 아래로, 오른쪽 서류는 위로 (칸 안 남은 자리만큼)
                    Vector2 d = i == 0 ? new Vector2(0, -Screen.height * 0.1f) : new Vector2(0, Screen.height * 0.05f);
                    yield return Drag(a, a + d);
                    yield return new WaitForSeconds(0.1f);
                    var now = Enumerable.Range(0, _smallDocs.Count).Select(Pos).ToList();
                    bool top = _smallDocs[i].GetSiblingIndex() == _tray.childCount - 1;
                    bool others = Enumerable.Range(0, now.Count).All(j => j == i || now[j] == ps[j]);
                    ok &= now[i] != ps[i] && others && top && !DocOpen;
                    moves.Add($"{_docKinds[i]} {ps[i]} → {now[i]} (맨 위 {top}, 다른 서류 그대로 {others})");
                }
                Check("3일차 서류 여러 장 각각 끌기", ok, $"{Who(V)} 서류 {_smallDocs.Count}장 / " + string.Join(" / ", moves));
                yield return ck.Shot("10_day3_multi_docs_dragged", 0.2f);
            }
            for (float until = Time.time + 90f; Time.time < until && _overlay == null;)
            {
                yield return null;
                if (MultiReady() && !IsStory(V)) yield return MultiDrag();
                if (IsStory(V) && !TalkOnly(V) && _talking && _smallDocs.Count > 0)
                {
                    while (_dropCo != null) yield return null;
                    if (!_talking) continue;
                    string pt = Pos(0);
                    a = Scr(0);
                    yield return Drag(a, a + step);
                    Check("스토리 대사 중 안 끌림", Pos(0) == pt && !DocOpen, $"{Who(V)} 대사 중 {_talking}, 자리 {pt} → {Pos(0)}, 안내 \"{_inspectLine.text}\"");
                    yield return ck.Shot("08_talking_drag_blocked", 0f);
                    talkChecked = true;
                    break;
                }
                if (_talking) continue;
                if (!_decided) Decide(IsStory(V) ? Verdict.Deny : V.Correct);
                Next();
            }
            if (!talkChecked) log.AppendLine("  스토리 대사 중 확인 못 함");
            // 6) 정산 창: 안 끌림 (창이 화면을 덮음)
            for (float until = Time.time + 90f; Time.time < until && _overlay == null;)
            {
                yield return null;
                if (MultiReady() && !IsStory(V)) yield return MultiDrag();
                if (_talking) continue;
                if (!_decided) Decide(IsStory(V) ? Verdict.Deny : V.Correct);
                Next();
            }
            if (_overlay != null && _smallDocs.Count > 0)
            {
                while (_dropCo != null) yield return null; // 마지막 방문자 서류가 다 내려온 뒤 (내려오는 움직임과 구분)
                string ps = Pos(0);
                a = Scr(0);
                yield return Drag(a, a + step);
                Check("정산 창 안 끌림", _overlay != null && Pos(0) == ps, $"창 \"{OverlayTexts()}\", 자리 {ps} → {Pos(0)}");
                yield return ck.Shot("09_settlement_drag_blocked", 0.1f);
            }
            else log.AppendLine($"  정산 창 확인 못 함: 창 {_overlay != null}, 서류 {_smallDocs.Count}");
            if (!multiChecked) { ck.Fails++; log.AppendLine("  3일차 서류 여러 장 끌기: FAIL / 서류 2장 이상인 방문자 못 만남"); }
            log.AppendLine($"FAIL {ck.Fails}");
            yield return EndCheck(dir, "dragcheck_log.txt", log);
        }

        // ───────────── C120 입장·퇴장 실루엣 확인 (-walkcheck <폴더>) ─────────────
        // 1일차 방문자 3명: 입장 프레임 → 통과 퇴장 · 거부 퇴장 · 제거 퇴장 프레임. 초상 마스크 자리와 검사 안내 줄 글자도 적음
        IEnumerator WalkCheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var log = new StringBuilder();
            int n = 0;
            string State()
            {
                var img = FaceView.LastTopImage; var h = FaceView.LastTop;
                if (img == null || h == null) return "초상 없음";
                var c = img.color;
                return $"색 ({c.r:0.00},{c.g:0.00},{c.b:0.00}) 자리 x {h.anchoredPosition.x:0} y {h.anchoredPosition.y:0} 좌우 반전 {(VisitorWalk.Mirrored(img) ? "예" : "아니오")}";
            }
            IEnumerator At(float t0, float sec, string name)
            {
                while (Time.time < t0 + sec) yield return null;
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, $"{++n:00}_{name}.png"));
                log.AppendLine($"shot {n:00}_{name} ({Time.time - t0:0.00}초) {State()}");
                yield return null;
            }
            IEnumerator EnterFrames(string tag)
            {
                float t0 = Time.time;
                float T = VisitorWalk.EnterTime;
                yield return At(t0, 0.05f, $"{tag}_enter_0_start");
                yield return At(t0, T * 0.25f, $"{tag}_enter_1_step1");
                yield return At(t0, T * 0.5f, $"{tag}_enter_2_step1_end_black");
                yield return At(t0, T * 0.75f, $"{tag}_enter_3_step2_fading");
                yield return At(t0, T + 0.15f, $"{tag}_enter_4_stood");
            }
            void Skip() { while (IsStory(V)) { StopTalk(); _vi++; ShowVisitor(); } }

            yield return null;
            log.AppendLine($"[{DateTime.Now:HH:mm:ss}] seed {_seed} / 화면 {Screen.width}x{Screen.height}");
            log.AppendLine($"조정값 (VisitorWalk.cs): 입장 {VisitorWalk.EnterTime}초 걸음 {VisitorWalk.Steps}번 / 퇴장 검정 {VisitorWalk.FadeOutTime}초 · 왼쪽 {VisitorWalk.ExitTime}초 / 사살 멈춤 {VisitorWalk.ShotPause}초 · 아래 {VisitorWalk.DropTime}초");
            ChooseDay(0);
            yield return new WaitForSeconds(0.3f);
            StartDay();
            Skip();
            // 마스크 (6번): 초상이 그려지는 칸에 RectMask2D가 있고, 칸 아래 끝이 대화창 위 끝과 맞는지
            var fc = new Vector3[4]; _boothFace.GetWorldCorners(fc);
            var bc = new Vector3[4]; ((RectTransform)_bubble.transform).GetWorldCorners(bc);
            log.AppendLine($"마스크: 초상 칸 RectMask2D {(_boothFace.GetComponent<RectMask2D>() != null ? "있음" : "없음")} / 초상 칸 아래 y {fc[0].y:0} · 대화창 위 y {bc[1].y:0} (화면 px)");

            // 1) 통과
            log.AppendLine($"방문자 1 {Who(V)} p{V.Face.Portrait:00}");
            yield return EnterFrames("v1");
            // 검사 안내 줄 (9번): 초상 ↔ 통행증 사진 비교 글자
            SetInspect(true);
            if (_docKinds.Count > 0) OpenDoc(0);
            yield return new WaitForSeconds(ZoomTime + 0.2f);
            var photo = _cells.FirstOrDefault(c => c.Src == Source.TravelPass && c.Field == Field.Photo);
            if (photo != null)
            {
                OnCellClicked(_boothCell); OnCellClicked(photo);
                log.AppendLine($"검사 안내 줄 (초상 ↔ 사진): \"{_inspectLine.text}\"");
                yield return At(Time.time, 0.2f, "v1_inspect_line");
            }
            SetInspect(false);
            CloseDoc();
            yield return new WaitForSeconds(0.3f);
            float t1 = Time.time;
            Decide(Verdict.Pass);
            yield return At(t1, VisitorWalk.FadeOutTime * 0.5f, "v1_pass_1_fading_black");
            yield return At(t1, VisitorWalk.FadeOutTime + VisitorWalk.ExitTime * 0.4f, "v1_pass_2_walk_left");
            yield return At(t1, VisitorWalk.FadeOutTime + VisitorWalk.ExitTime + 0.15f, "v1_pass_3_gone");

            // 2) 거부
            Next(); Skip();
            log.AppendLine($"방문자 2 {Who(V)} p{V.Face.Portrait:00}");
            yield return EnterFrames("v2");
            float t2 = Time.time;
            Decide(Verdict.Deny);
            yield return At(t2, VisitorWalk.FadeOutTime * 0.5f, "v2_deny_1_fading_black");
            yield return At(t2, VisitorWalk.FadeOutTime + VisitorWalk.ExitTime * 0.4f, "v2_deny_2_walk_left");
            yield return At(t2, VisitorWalk.FadeOutTime + VisitorWalk.ExitTime + 0.15f, "v2_deny_3_gone");

            // 3) 제거
            Next(); Skip();
            log.AppendLine($"방문자 3 {Who(V)} p{V.Face.Portrait:00}");
            yield return EnterFrames("v3");
            float t3 = Time.time;
            var gun = _gunshot;
            Decide(Verdict.Kill);
            yield return At(t3, VisitorWalk.FadeOutTime * 0.5f, "v3_kill_1_fading_black");
            yield return At(t3, VisitorWalk.FadeOutTime + VisitorWalk.ShotPause * 0.5f, "v3_kill_2_black_after_shot");
            yield return At(t3, VisitorWalk.FadeOutTime + VisitorWalk.ShotPause + VisitorWalk.DropTime * 0.5f, "v3_kill_3_dropping");
            yield return At(t3, VisitorWalk.FadeOutTime + VisitorWalk.ShotPause + VisitorWalk.DropTime + 0.15f, "v3_kill_4_gone");
            log.AppendLine($"총소리: {(gun == null ? "소리 파일 없음 → 호출 자리만 (Play(_gunshot))" : gun.name)}");
            log.AppendLine($"  C059 {OverflowLog()}");
            yield return EndCheck(dir, "walkcheck_log.txt", log);
        }

        // ───────────── C135 초상 30장 게임 화면 확인 (-portraitcheck <폴더>) ─────────────
        // 1일차 첫 방문자 자리의 초상 칸에 p01~p30을 차례로 그려 원래 색 1장 · 검정 실루엣 1장씩 찍음.
        // 초상 칸 부분만 잘라 저장 (pNN_color.png · pNN_black.png). p01은 전체 화면도 같이. 저장 파일은 쓰지 않음 (확인 실행)
        IEnumerator PortraitCheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var log = new StringBuilder();
            void Crop(string name)
            {
                var c = new Vector3[4]; _boothFace.GetWorldCorners(c); // 화면 위 오버레이 캔버스 → 화면 px
                var tex = ScreenCapture.CaptureScreenshotAsTexture();
                int x0 = Mathf.Clamp(Mathf.FloorToInt(c[0].x), 0, tex.width - 1), y0 = Mathf.Clamp(Mathf.FloorToInt(c[0].y), 0, tex.height - 1);
                int x1 = Mathf.Clamp(Mathf.CeilToInt(c[2].x), x0 + 1, tex.width), y1 = Mathf.Clamp(Mathf.CeilToInt(c[2].y), y0 + 1, tex.height);
                var part = new Texture2D(x1 - x0, y1 - y0, TextureFormat.RGB24, false);
                part.SetPixels(tex.GetPixels(x0, y0, x1 - x0, y1 - y0));
                part.Apply();
                File.WriteAllBytes(Path.Combine(dir, name + ".png"), part.EncodeToPNG());
                Destroy(part); Destroy(tex);
                log.AppendLine($"shot {name} 초상 칸 x {x0}~{x1} y {y0}~{y1}");
            }

            yield return null;
            log.AppendLine($"[{DateTime.Now:HH:mm:ss}] seed {_seed} / 화면 {Screen.width}x{Screen.height}");
            ChooseDay(0);
            yield return new WaitForSeconds(0.3f);
            StartDay();
            while (IsStory(V)) { StopTalk(); _vi++; ShowVisitor(); }
            yield return new WaitForSeconds(0.5f);
            StopWalk();
            var keep = V.Face;
            int shots = 0, missing = 0;
            for (int id = 1; id <= 30; id++)
            {
                if (FaceView.Portrait(id) == null) { log.AppendLine($"p{id:00} 그림 없음"); missing++; continue; }
                V.Face = new Face(0, 0, 0, 0, id); // 좌우 반전·목 늘림 없이 받은 그림 그대로
                FaceView.Draw(_boothFace, V.Face, _boothBg != null ? Color.clear : Ui.Booth * 1.2f, true);
                foreach (bool black in new[] { false, true })
                {
                    FaceView.LastTopImage.color = black ? VisitorWalk.EnterColor(0f) : Color.white; // 실루엣 = 입장 첫 검정
                    FaceView.LastTop.anchoredPosition = Vector2.zero;
                    yield return null; // 칸 크기 맞춤이 끝난 뒤 찍음
                    yield return new WaitForEndOfFrame();
                    if (id == 1) ScreenCapture.CaptureScreenshot(Path.Combine(dir, $"00_full_p01_{(black ? "black" : "color")}.png"));
                    Crop($"p{id:00}_{(black ? "black" : "color")}");
                    shots++;
                    yield return null;
                }
            }
            V.Face = keep;
            FaceView.Draw(_boothFace, V.Face, _boothBg != null ? Color.clear : Ui.Booth * 1.2f, true);
            log.AppendLine($"찍은 초상 {shots}장 (원래 색 {shots / 2} + 실루엣 {shots / 2}) / 그림 없음 {missing}");
            log.AppendLine($"저장 파일: {(_savePath == null ? "쓰지 않음" : _savePath)}");
            yield return EndCheck(dir, "portraitcheck_log.txt", log);
        }
    }
}
