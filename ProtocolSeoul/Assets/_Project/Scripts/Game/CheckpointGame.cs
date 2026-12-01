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
    // 검문 프로토타입. 화면 구역은 기획_추가_261115 "4. 플레이어 인터페이스" 골격 (그림·색은 임시).
    //   좌측: NPC 영역 (초상 · 판정 결과 띠 · 첫마디 · 대화 로그 [Tab])
    //   우측 상단: 서류 검토 영역 (작은 서류가 위에서 내려옴 → 클릭하면 확대)
    //             그날 규칙에 없는 서류(예: 검역 소견서)는 칸 자체를 보이지 않음 (3차 회의 261117)
    //             방문자가 안 낸 서류도 칸이 없음 — 그 서류가 없는 것으로 처리 (2026-11-23)
    //   우측 하단: 단말기 (주민등록 DB · 규칙 및 매뉴얼)
    //   우측: 판정 버튼 (통과 · 거부 · 제거 · 신고[5일차부터 보임])
    // 기획에 있으나 로직이 없는 기능은 자리만 두고 "준비 중"으로 표시.
    // 흐름: 하루 시작 → 방문자 → (검사 모드로 서류 칸 ↔ DB 칸 비교) → 통과/거부 → 맞음·틀림 → 다음 → 하루 정산 → 다음 날
    // 판정 기준은 Core/Rules.cs 한 곳. 이 파일은 보여 주고 입력만 받는다.
    public class CheckpointGame : MonoBehaviour
    {
        // Art: 항목 칸 그림 3상태 (0 기본 · 1 선택됨 노랑 · 2 불일치 빨강). 없으면 색으로 표시.
        // Tints: 3상태 색을 따로 쓰는 칸 (대화 로그 말풍선 — 흰 글자가 읽히도록 어두운 색)
        // Frame·FrameArt: 칸 위에 얹는 틀 그림 3상태 (초상 칸 틀 05번 · 사진 칸 24번, C123). 있으면 칸 색은 칠하지 않고 틀만 바꿈
        class FieldCell { public Source Src; public Field Field; public Image Bg; public Color Normal; public Sprite[] Art; public Color[] Tints; public Image Frame; public Sprite[] FrameArt; }

        static readonly Color BadColor = new(1f, 0.55f, 0.45f);
        static readonly Color[] LogTints = { new(0f, 0f, 0f, 0.55f), new(0.5f, 0.4f, 0.05f, 0.9f), new(0.6f, 0.12f, 0.1f, 0.9f) };

        static void Paint(FieldCell c, int state)
        {
            if (c?.Bg == null) return;
            if (c.Frame != null && c.FrameArt != null) { c.Frame.sprite = c.FrameArt[state]; return; }
            if (c.Tints != null) { c.Bg.color = c.Tints[state]; return; }
            if (c.Art != null && c.Art[state] != null) { c.Bg.sprite = c.Art[state]; c.Bg.color = Color.white; return; }
            c.Bg.color = state == 0 ? c.Normal : state == 1 ? Ui.Pick : BadColor;
        }

        // 받은 UI 그림 (C037). 항목 칸: 서류용 베이지 · DB용 초록
        static Sprite[] DocCellArt => CellArt("doc");
        static Sprite[] DbCellArt => CellArt("db");
        static Sprite[] CellArt(string k)
        {
            var a = new[] { Ui.Art($"cell_{k}_normal", 14), Ui.Art($"cell_{k}_pick", 14), Ui.Art($"cell_{k}_bad", 14) };
            return a[0] == null ? null : a;
        }

        // 받은 UI 그림 (C123, 11/29 zip). 한 장에 상태 칸이 나란히 있어 칸마다 잘라 씀 (원본 왼쪽 위 기준 px, 그림이 있는 범위만)
        //   초상 칸 틀 05_초상칸틀_2 (2172×724): 기본 · 선택됨 · 불일치. 세트 _1·_2 중 _2 (통과·거부 금속판과 같은 느낌 — 가정)
        static Sprite[] PortraitFrameArt => Ui.ArtParts("frame_portrait", new RectInt(30, 25, 663, 670), new RectInt(754, 25, 663, 670), new RectInt(1479, 25, 663, 670));
        //   사진 칸 24_사진칸 (1881×836): 기본 · 선택됨 · 불일치 (점선 틀, 가운데 투명)
        static Sprite[] PhotoFrameArt => Ui.ArtParts("photo_cell", new RectInt(49, 57, 539, 720), new RectInt(671, 57, 539, 720), new RectInt(1293, 57, 539, 720));
        //   검사 안내 줄 09_검사안내줄_1 (2135×736): 안내 · 일치 · 불일치 · 관련 없음 (위→아래). 세트 _1 (가정)
        static Sprite[] InspectLineArtSet => Ui.ArtParts("inspect_line", new RectInt(27, 32, 2081, 160), new RectInt(27, 210, 2081, 154), new RectInt(27, 382, 2081, 154), new RectInt(27, 555, 2081, 153));
        //   신고·제거 버튼 20-21_신고제거버튼 (2172×724): 왼쪽 신고 · 오른쪽 제거, 상태 1종 (마우스 올림·클릭·비활성은 색 변화)
        static Sprite ReportArt => Ui.ArtPart("btn_report_kill", 52, 192, 951, 328);
        static Sprite KillArt => Ui.ArtPart("btn_report_kill", 1168, 192, 952, 328);
        //   자물쇠 가림 (C125): 그림에 자물쇠가 늘 그려져 있음 → 켜진 때는 자물쇠 자리(칸 기준 x 760~868, y 44~182)를 같은 판의 빈 금속 부분으로 덮음.
        //   위 조각은 바로 왼쪽(x 642~750)의 같은 줄, 아래 조각은 바로 아래(y 182~226)의 같은 열. 잠긴 때는 덮개를 숨겨 원래 자물쇠가 보임
        static Sprite[] LockCoverArt(int ox) => Ui.ArtParts("btn_report_kill", new RectInt(ox + 642, 236, 108, 94), new RectInt(ox + 760, 374, 108, 44));
        //   C128 (받은 그대로 적용): 택일·칸 자리는 ReceivedArt.cs 한 곳. 단말기 탭 0 선택됨 · 1 선택 안 됨
        static Sprite[] TabArt => Ui.ArtParts(ReceivedArt.Name("term_tab", ReceivedArt.TermTab), ReceivedArt.TabOn, ReceivedArt.TabOff);
        static RectInt CertR => ReceivedArt.CertRect;
        static Sprite CertArt => Ui.ArtPart(ReceivedArt.Name("cert", ReceivedArt.Cert), CertR.x, CertR.y, CertR.width, CertR.height);
        // 검역 소견서 그림 안 자리 (원본 1536×1024 px → 잘라 낸 그림 기준 비율 x0, y0, x1, y1. y는 아래가 0)
        static Vector4 CertBox(float x0, float y0, float x1, float y1) =>
            new((x0 - CertR.x) / CertR.width, 1f - (y1 - CertR.y) / CertR.height, (x1 - CertR.x) / CertR.width, 1f - (y0 - CertR.y) / CertR.height);

        // 칸 위에 틀 그림을 얹음 (그림 비율 유지, 칸 가운데). 얼굴 그림을 그린 뒤 불러야 틀이 얼굴 위에 보임
        static void AddFrame(FieldCell cell, Sprite[] art)
        {
            if (cell == null || art == null) return;
            var fit = Ui.Fit(cell.Bg.transform, "Frame", 0, 0, 1, 1, art[0].rect.width / art[0].rect.height);
            var img = fit.gameObject.AddComponent<Image>();
            img.sprite = art[0];
            img.raycastTarget = false;
            cell.Frame = img;
            cell.FrameArt = art;
        }

        // 신고·제거 버튼에 받은 그림을 씀. 글자는 그림 가운데 회색 글줄 칸 (그림 기준 x 0.368~0.773, y 0.378~0.576)
        //   lockCover가 있으면 자물쇠 덮개를 만들어 돌려줌 (켜진 때 보임 · 잠긴 때 숨김, C125)
        static GameObject ArtButton(Button b, Sprite art, Sprite[] lockCover)
        {
            if (b == null || art == null) return null;
            var area = Ui.Fit(b.transform.parent, b.name + "Area", 0, 0, 1, 1, art.rect.width / art.rect.height);
            var rt = (RectTransform)area.parent;
            var br = b.image.rectTransform;
            rt.anchorMin = br.anchorMin; rt.anchorMax = br.anchorMax; rt.offsetMin = br.offsetMin; rt.offsetMax = br.offsetMax;
            rt.SetSiblingIndex(br.GetSiblingIndex());
            br.SetParent(area, false);
            br.anchorMin = Vector2.zero; br.anchorMax = Vector2.one; br.offsetMin = br.offsetMax = Vector2.zero;
            b.image.sprite = art;
            b.image.color = Color.white;
            // 마우스 올림·클릭·사용 불가 (그림 1종, C123 재작업): 흰 그림에 1보다 큰 색을 곱하면 잘려 변화가 없음 →
            //   버튼 그림 모양으로 가린 덮개 한 장의 색만 바꿈 (올림 밝게 · 클릭 어둡게 · 불가 더 어둡게). 그림 자체 색은 그대로
            var t = b.GetComponentInChildren<Text>();
            b.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            var tint = Ui.Box(b.transform, "StateTint", 0, 0, 1, 1, Color.white);
            tint.raycastTarget = false;
            tint.transform.SetSiblingIndex(0); // 글자 아래
            // 자물쇠 덮개 (C125): 덮개 색(올림·클릭·불가)보다 아래에 깔아 같이 밝아지고 어두워짐
            GameObject cover = null;
            if (lockCover != null)
            {
                float w = art.rect.width, h = art.rect.height;
                cover = Ui.Rect(b.transform, "LockCover", 0, 0, 1, 1).gameObject;
                cover.transform.SetSiblingIndex(0);
                Ui.Picture(cover.transform, "Top", 760f / w, 1f - 138f / h, 868f / w, 1f - 44f / h, lockCover[0]);
                Ui.Picture(cover.transform, "Bottom", 760f / w, 1f - 182f / h, 868f / w, 1f - 138f / h, lockCover[1]);
            }
            b.targetGraphic = tint;
            b.transition = Selectable.Transition.ColorTint;
            var cb = b.colors;
            cb.normalColor = new Color(1f, 1f, 1f, 0f);
            cb.selectedColor = new Color(1f, 1f, 1f, 0f);
            cb.highlightedColor = new Color(1f, 1f, 1f, 0.04f); // 선형 색 공간이라 작은 값도 밝게 보임
            cb.pressedColor = new Color(0f, 0f, 0f, 0.35f);
            cb.disabledColor = new Color(0f, 0f, 0f, 0.45f);
            cb.colorMultiplier = 1f;
            cb.fadeDuration = 0.05f;
            b.colors = cb;
            var tr = t.rectTransform;
            tr.anchorMin = new Vector2(0.368f, 0.378f); tr.anchorMax = new Vector2(0.773f, 0.576f);
            tr.offsetMin = tr.offsetMax = Vector2.zero;
            Ui.Shrink(t, 10);
            t.gameObject.AddComponent<Shadow>().effectColor = new Color(0f, 0f, 0f, 0.7f);
            return cover;
        }
        const float PassAspect = 1536f / 1024f, DbAspect = 1598f / 984f;
        // 통행증 그림(1536×1024)의 제목 글줄 칸 (테두리 안쪽 x 270~1265, 높이는 테두리 가운데 y 90~164) — 그림 기준 비율 (x0, y0, x1, y1)
        static readonly Vector4 PassTitle = new(270f / 1536f, 1f - 164f / 1024f, 1265f / 1536f, 1f - 90f / 1024f);

        List<DayConfig> _days;
        int _dayIndex, _vi, _runTotal;
        ResidentDatabase _db;
        List<Visitor> _visitors = new();
        DayLedger _ledger;
        int _seed;

        bool _inspect, _decided;
        FieldCell _pickA;
        readonly List<FieldCell> _cells = new();
        FieldCell _boothCell;
        int _tab, _termTab;

        Text _header, _counter, _rule, _speech, _inspectLine, _inspectBtnText, _verdictText, _verdictWhy;
        Button _inspectBtn;
        InspectLineArt _lineArt;
        void LineKind(int k) { if (_lineArt != null) _lineArt.Set(k); }
        Sprite[] _inspectArtOff, _inspectArtOn;
        Sprite _bandOk, _bandBad, _boothBg;
        Text _who;
        GameObject _bubble;

        // 판정 결과 띠를 띄우면 그 자리의 첫마디 칸은 숨김 (그림 띠일 때만. 첫마디는 대화 로그에 남음)
        void SetBand(bool on)
        {
            _verdictBand.gameObject.SetActive(on);
            if (_bandOk == null) return;
            _bubble.SetActive(!on);
            _who.gameObject.SetActive(!on);
        }

        RectTransform _boothFace, _docContent, _termContent;
        Image _verdictBand;

        // 대화 로그 (3차 회의 261117: 질문 선택창 대신, 왼쪽 화면을 검정 불투명으로 덮고 흰 글씨)
        RectTransform _logPanel, _logContent;
        ScrollRect _logScroll;
        bool LogOpen => _logPanel != null && _logPanel.gameObject.activeSelf;
        Button _passBtn, _denyBtn, _killBtn, _reportBtn, _nextBtn;
        const int ReportFromDay = 5; // 신고 버튼이 보이기 시작하는 날
        readonly List<Button> _termTabs = new();
        // 서류 종류 (작은 서류 칸 순서). 그날 규칙에 있는 서류만 칸이 생김
        enum Doc { Pass, Cert, Permit, Detail }
        readonly List<Doc> _docKinds = new();
        static string DocName(Doc d) => d switch { Doc.Pass => "임시 통행증", Doc.Cert => "검역 소견서", Doc.Detail => "정밀 검역 소견서", _ => "입성 사유서" };
        string _jinChoice; // 강00 이벤트: 진00 처분 (3일차 선택 결과 저장)
        Verdict? _kangChoice; // 강00 이벤트: 4일차 위조 서류 강00 처분 (분기 B·C)
        FieldCell _logCell; // 대화 로그의 방문자 말풍선 (검사 모드 비교 칸, C061)

        bool _kangThanked;     // 4일차 강00의 사례가 나옴 (분기 A)
        bool _suicidePending;  // 4일차 강00 반려 직후 강00의 자살 장면을 띄울 차례 (분기 C)
        bool _kangSuicide;     // 강00의 자살을 봄 (조직/범죄 엔딩 루트 진행 가능, 분기 C)

        // 2주차 스토리 (C147): 선택 · 식량 · 엔딩 조건. 세이브에 저장되어 다음 일차로 이어짐
        Week2State _w2 = new();
        // 선택지 창 (NPC 영역, 대사가 끝나면 뜸). 그림이 오면 이 창만 바꿈 (지금은 단색 칸 · 글자 버튼)
        Transform _npc;
        GameObject _choicePanel;
        int _choicePick = -1;
        bool _autoChoice; // 다른 확인 실행(-week2check 등)은 선택지를 첫 번째로 자동 선택 (멈추지 않게)
        bool ChoiceOpen => _choicePanel != null && _choicePanel.activeSelf;

        // 제거·신고 잠김 (C125): 잠긴 때는 누를 수 없고 자물쇠 그림이 보임. 켜진 때는 자물쇠를 덮음.
        //   규칙 — 제거: 1일차부터 켜짐 (1주차 스토리 261122 "1일차 통과, 거부, 사살 버튼 활성화"). 신고: 5일차부터 보임 (같은 문서 "신고 버튼 활성화", 1~4일차 숨김 C057).
        //   스토리 인물(3일차 진00·강00, 4일차 강00)은 통과·거부만 (C085) → 이때 제거·신고 잠김
        GameObject _killLock, _reportLock;
        // 영역 이름 머리글 (NPC 영역·대화창·서류 검토·단말기·최종 처분): 개발용 글이라 화면에서 숨김 (C042 개발 할 일 1, C125 — 디자인 D1 답 없음, 가정)
        const bool ZoneNames = false;
        bool VerdictLocked => _visitors != null && _vi >= 0 && _vi < _visitors.Count && IsStory(V);
        void SetVerdictButtons(bool on)
        {
            _passBtn.interactable = _denyBtn.interactable = on;
            bool locked = VerdictLocked;
            _killBtn.interactable = _reportBtn.interactable = on && !locked;
            if (_killLock != null) _killLock.SetActive(!locked);
            if (_reportLock != null) _reportLock.SetActive(!locked);
        }

        // 스토리 대사 (4차 회의 261124 안건 1, C085): 페이퍼 플리즈처럼 대사가 나오는 동안 판정 버튼 · 서류 · 검사 모드 · 단말기 탭을 잠금.
        //   대사만 하는 인물 (3일차 강00 귓속말 · 4일차 강00의 사례): 판정 없음. 대사가 끝나면 스스로 나감 (다음 방문자 버튼 없음)
        //   서류를 내는 인물 (3일차 진00 · 4일차 위조 서류 강00): 대사 뒤 "올바르게 들어온 사람인지"만 판단 → 통과 · 거부만 누를 수 있음
        // 대사 한 줄은 글자 수만큼 보여 줌. 대화창을 클릭하면 다음 줄로 넘어감 (시간·넘기기는 가정)
        bool _talking, _leaving, _talkSkip;
        Coroutine _talkCo;
        const float TalkPerChar = 0.07f, TalkMin = 1.6f, TalkMax = 7f, LeaveDelay = 1.2f;
        static bool IsStory(Visitor v) => v.Story != null;
        static bool TalkOnly(Visitor v) => v.Story == "kang" || v.Story == VisitorGenerator.KangThanks || Week2Story.TalkOnly(v.Story);
        static bool IsWeek2(Visitor v) => Week2Story.Is(v.Story);
        const string TalkLockHint = "대사가 끝나면 조작할 수 있습니다";

        // 대사가 나오는 동안 잠금: 판정 버튼 · 단말기 탭 누를 수 없음 (서류 · 칸 · 검사 모드는 각 함수에서 막음)
        void SetTalking(bool on)
        {
            _talking = on;
            if (on) { SetVerdictButtons(false); SetInspect(false); }
            foreach (var b in _termTabs) b.interactable = !on;
        }

        void StopTalk()
        {
            if (_talkCo != null) StopCoroutine(_talkCo);
            _talkCo = null;
            _leaving = _talkSkip = false;
            HideChoices();
            SetTalking(false);
        }

        // ───── 2주차 스토리 선택지 (C147) ─────
        void ShowChoices(string[] choices)
        {
            HideChoices();
            _choicePick = -1;
            int n = choices.Length;
            float h = 0.075f, gap = 0.015f, y0 = 0.31f, y1 = y0 + 0.07f + n * (h + gap);
            var panel = Ui.Box(_npc, "Choices", 0.04f, y0, 0.96f, y1, new Color(0f, 0f, 0f, 0.8f));
            _choicePanel = panel.gameObject;
            float th = 0.06f / (y1 - y0);
            Ui.Label(panel.transform, "Title", 0.03f, 1f - th, 0.97f, 1f, "선택", 22, Ui.Pick, TextAnchor.MiddleCenter);
            for (int i = 0; i < n; i++)
            {
                int k = i;
                float top = 1f - (0.07f + i * (h + gap)) / (y1 - y0), bottom = top - h / (y1 - y0);
                var b = Ui.Button(panel.transform, $"Choice{i + 1}", 0.04f, bottom, 0.96f, top, $"{i + 1}) {choices[i]}", new Color(0.25f, 0.35f, 0.55f), Color.white, 26, () => { if (_choicePick < 0) { _choicePick = k; Play(_tick); } });
                Ui.Shrink(b.GetComponentInChildren<Text>(), 14);
            }
            _choicePanel.transform.SetAsLastSibling();
        }

        void HideChoices()
        {
            if (_choicePanel != null) Destroy(_choicePanel);
            _choicePanel = null;
        }

        // 잠긴 동안 누르면 안내 줄에 이유를 띄움
        bool TalkBlocked()
        {
            if (!_talking) return false;
            _inspectLine.text = TalkLockHint;
            _inspectLine.color = Ui.Pick;
            return true;
        }

        IEnumerator StoryTalk(List<(bool player, string text)> lines)
        {
            SetTalking(true);
            string who = V.PassMissing && !IsWeek2(V) ? "방문자" : V.Pass.Name;
            _speech.text = "";
            IEnumerator Say(List<(bool player, string text)> say)
            {
                foreach (var (player, text) in say)
                {
                    // "(" 로 시작하는 줄은 장면 설명 (2주차 스토리, C147)
                    AddBubble(player, player ? "플레이어" : text.StartsWith("(") ? "(장면)" : who, text);
                    if (!player) _speech.text = text; // 대화창은 방문자 말만 (플레이어 말은 대화 로그에)
                    float wait = Mathf.Clamp(text.Length * TalkPerChar, TalkMin, TalkMax);
                    _talkSkip = false;
                    for (float t = 0f; t < wait && !_talkSkip; t += Time.deltaTime) yield return null;
                }
            }
            yield return Say(lines);
            // 2주차 스토리 (C147): 대사 뒤 선택지 → 고른 대사 → 결과 기록 (식량 · 엔딩 조건). 판정 버튼은 계속 잠금
            if (IsWeek2(V) && !TalkOnly(V))
            {
                var ev = Week2Story.Get(V.Story, _w2);
                int pick = -1;
                if (ev.Choices.Length > 0)
                {
                    ShowChoices(ev.Choices);
                    while (_choicePick < 0)
                    {
                        if (_autoChoice) _choicePick = 0;
                        yield return null;
                    }
                    pick = _choicePick;
                    HideChoices();
                    var said = new List<(bool, string)> { (true, ev.Says[pick]) };
                    said.AddRange(ev.Replies[pick]);
                    yield return Say(said);
                }
                var (head, why) = Week2Story.Apply(V.Story, pick, _w2);
                _talkCo = null;
                SetTalking(false);
                _inspectLine.text = "";
                StartExit(false);
                Play(_stamp);
                ShowBand(true, head, why);
                SetVerdictButtons(false);
                _nextBtn.gameObject.SetActive(true);
                yield break;
            }
            if (TalkOnly(V))
            {
                if (IsWeek2(V)) Week2Story.Apply(V.Story, -1, _w2); // 10일차 정부여자: 들은 것만 기록
                // 대사가 끝나면 스스로 나감 (잠금은 나갈 때까지 유지)
                _leaving = true;
                yield return new WaitForSeconds(LeaveDelay);
                if (_walkOn) { StopWalk(); yield return ExitWalk(false); } // 대사만 하는 인물도 검정이 되며 왼쪽으로 나감 (C120)
                _talkCo = null;
                _leaving = false;
                SetTalking(false);
                if (_overlay == null) Advance();
                yield break;
            }
            _talkCo = null;
            SetTalking(false);
            _inspectLine.text = "";
            // 스토리 인물은 올바르게 들어온 사람인지만 판단: 통과 · 거부 (제거 · 신고는 누를 수 없음)
            _passBtn.interactable = _denyBtn.interactable = true;
        }
        static string Who(Visitor v) => v.PassMissing ? "(통행증 없음)" : v.Pass.Name;

        // 서류 연출 (3차 회의 261117): 작은 서류가 위에서 내려오고, 클릭하면 서류 검토 영역 가득 확대
        RectTransform _desk, _tray, _docView;
        readonly List<RectTransform> _smallDocs = new();
        Coroutine _dropCo, _zoomCo;
        Vector3? _docHome; // 축소 움직임 중 원래 자리 (중간에 끊겨도 되돌림)
        const float DropTime = 0.7f, DropStagger = 0.15f, DropFrom = 620f, ZoomTime = 0.18f;
        bool DocOpen => _docView != null && _docView.gameObject.activeSelf;
        static readonly Color Soon = new(0.6f, 0.6f, 0.6f);
        RectTransform _overlay, _canvas;

        AudioSource _audio;
        AudioClip _stamp, _buzz, _ding, _tick;
        AudioClip _gunshot; // 제거 퇴장의 총소리 자리 (C120). 소리 파일을 받으면 여기에 넣음. 없으면 Play가 아무것도 안 함

        // ───────────── 방문자 입장·퇴장 실루엣 (C120, 노단비 11/26 답 2·3·4·10번). 조정값은 VisitorWalk.cs 맨 위 ─────────────
        Coroutine _walkCo;
        bool _walkOn = true; // 예전 확인 실행(-shots·-uicheck 등)은 초상이 늘 보이는 화면 기준이라 끔. -walkcheck는 켬

        void StopWalk()
        {
            if (_walkCo != null) StopCoroutine(_walkCo);
            _walkCo = null;
        }

        void StartEnter()
        {
            StopWalk();
            if (!_walkOn || FaceView.LastTop == null) return;
            FaceView.LastTopImage.color = VisitorWalk.EnterColor(0f);
            FaceView.LastTop.anchoredPosition = new Vector2(_boothFace.rect.width, 0f);
            _walkCo = StartCoroutine(VisitorWalk.Enter(FaceView.LastTop, FaceView.LastTopImage, _boothFace.rect.width));
        }

        IEnumerator ExitWalk(bool kill) => VisitorWalk.Exit(FaceView.LastTop, FaceView.LastTopImage, _boothFace.rect.width, kill, () => Play(_gunshot));

        void StartExit(bool kill)
        {
            StopWalk();
            if (!_walkOn || FaceView.LastTop == null) return;
            _walkCo = StartCoroutine(ExitWalk(kill));
        }

        Visitor V => _visitors[_vi];
        Resident Record => V.PassMissing ? null : _db.FindByName(V.Pass.Name);
        // 서류 없이 말만 하는 스토리 인물 (3일차 강00 · 4일차 강00의 사례 · 2주차 한00 · 김00 · 박00 · 정부여자): 검색할 이름이 없음 →
        // DB 칸은 빈 검색 화면 ("검색 결과 없음" 글자 없음, C151. 기획에 없어 임시 결정)
        bool NoSearch => V.PassMissing && IsStory(V);
        DayConfig Day => _days[_dayIndex];
        // 주민등록 DB가 있는 날 (1일차 DB 없음 → 2일차 복구, 1주차 스토리 261122)
        bool DbDay => Day.HasDatabase;

        void Awake()
        {
            Ui.Font = Resources.Load<Font>("Fonts/NotoSansKR");
            _days = Resources.LoadAll<DayConfig>("Days").OrderBy(d => d.Day).ToList();
            if (_days.Count == 0) _days = DayConfig.Defaults();
            _db = ResidentDatabase.Generate(seed: 2050);
            _seed = ArgInt("-seed", Environment.TickCount & 0xffff);
            // 시연용: 항상 모니터 크기 전체 화면으로 시작 (지난번 창 크기 기억을 무시).
            // 자동 스크린샷(-shots)이나 -window 로 켜면 명령줄 크기를 그대로 쓴다.
            if (ArgStr("-shots") == null && Array.IndexOf(Environment.GetCommandLineArgs(), "-window") < 0)
                Screen.SetResolution(Display.main.systemWidth, Display.main.systemHeight, FullScreenMode.FullScreenWindow);
            BuildAudio();
            BuildUi();
        }

        void Start()
        {
            string shots = ArgStr("-shots");
            if (shots != null) Application.runInBackground = true; // 창이 앞에 없어도 자동 촬영이 멈추지 않게
            // 저장 파일: 기본 persistentDataPath/save.json, -savefile <경로>로 바꿈.
            // 확인 실행(-shots·-keycheck·-dragcheck·-daycheck·-savecheck)은 기본 save.json을 쓰지 않음 (C095):
            //   -savefile이 없으면 -savecheck는 <폴더>/save.json, 나머지는 저장하지 않음
            string keyCheck = ArgStr("-keycheck");
            string dragCheck = ArgStr("-dragcheck");
            string check = ArgStr("-savecheck");
            string dayCheck = ArgStr("-daycheck");
            string uiCheck = ArgStr("-uicheck"); // C123 받은 UI 그림 확인
            string lockCheck = ArgStr("-lockcheck"); // C125 제거·신고 잠김 확인
            string artCheck = ArgStr("-artcheck"); // C128 받은 그림 그대로 적용 확인
            string walkCheck = ArgStr("-walkcheck"); // C120 입장·퇴장 실루엣 확인
            string portraitCheck = ArgStr("-portraitcheck"); // C135 초상 30장 게임 화면 확인
            string week2Check = ArgStr("-week2check"); // C146 2주차(6~10일차) 검사 시스템 확인. -day N -visitor K (-kind 오류) 로 한 장면만
            string storyCheck = ArgStr("-storycheck"); // C147 2주차 스토리 이벤트 확인. -day N (-han6 trade|refuse -kim7 1~3 -park8 hide|nohide -pick K -stay) 로 한 장면만
            string storyDbCheck = ArgStr("-storydbcheck"); // C151 스토리 인물 DB 칸 · 예약 초상 확인. -day N (-story 이름) 으로 한 장면만, -seeds K 로 뽑기 seed 수
            bool checkRun = shots != null || keyCheck != null || check != null || dayCheck != null || dragCheck != null || uiCheck != null || lockCheck != null || artCheck != null || portraitCheck != null || week2Check != null || storyCheck != null || storyDbCheck != null;
            _walkOn = !checkRun; // 예전 확인 실행은 움직임 없이 (초상이 늘 제자리에 보이는 기준)
            checkRun |= walkCheck != null;
            _autoChoice = checkRun && storyCheck == null; // 다른 확인 실행은 2주차 선택지를 첫 번째로 자동 선택
            _savePath = ArgStr("-savefile")
                ?? (!checkRun ? SaveData.DefaultPath
                    : check != null ? Path.Combine(check, "save.json")
                    : storyCheck != null ? Path.Combine(storyCheck, "save.json")
                    : null);
            if (check != null || dayCheck != null || keyCheck != null || dragCheck != null || uiCheck != null || lockCheck != null || artCheck != null || walkCheck != null || portraitCheck != null || week2Check != null || storyCheck != null || storyDbCheck != null) Application.runInBackground = true;
            // 시작 화면 (4차 회의 261124 A2·안건 4): 일차를 골라 그 일차부터 시작. 저장 파일이 있으면 이어 하기도 같이
            // 자동 촬영(-shots)은 지금처럼 1일차 안내 화면부터
            if (shots != null) ShowDayIntro();
            else ShowStartScreen();
            if (shots != null) StartCoroutine(ShotRun(shots));
            else if (check != null) StartCoroutine(SaveCheckRun(check));
            else if (dayCheck != null) StartCoroutine(DayCheckRun(dayCheck));
            else if (keyCheck != null) StartCoroutine(KeyCheckRun(keyCheck));
            else if (dragCheck != null) StartCoroutine(DragCheckRun(dragCheck));
            else if (uiCheck != null) StartCoroutine(UiCheckRun(uiCheck));
            else if (lockCheck != null) StartCoroutine(LockCheckRun(lockCheck));
            else if (artCheck != null) StartCoroutine(ArtCheckRun(artCheck));
            else if (walkCheck != null) StartCoroutine(WalkCheckRun(walkCheck));
            else if (portraitCheck != null) StartCoroutine(PortraitCheckRun(portraitCheck));
            else if (week2Check != null) StartCoroutine(Week2CheckRun(week2Check));
            else if (storyCheck != null) StartCoroutine(StoryCheckRun(storyCheck));
            else if (storyDbCheck != null) StartCoroutine(StoryDbCheckRun(storyDbCheck));
        }

        // ───────────── 시작 화면 (일차 선택 · 이어 하기) ─────────────

        void ShowStartScreen()
        {
            var save = SaveData.Load(_savePath);
            if (save != null && save.DayIndex >= _days.Count) save = null;
            var o = OpenOverlay();
            var panel = Ui.Box(o, "Panel", 0.22f, 0.2f, 0.78f, 0.8f, Ui.Booth);
            var t = panel.transform;
            Ui.Label(t, "Title", 0.06f, 0.84f, 0.94f, 0.96f, "시작할 일차 선택", 46, Ui.Light, TextAnchor.MiddleCenter);
            // 일차 버튼: 고른 일차의 안내 화면부터 (앞 일차를 하지 않음). 누적 배급 0, 강00 이벤트 선택 없음으로 시작
            // C149: 한 줄 5개씩 (1~5 · 6~10일차). 10개를 한 줄에 두면 버튼 폭이 좁아 "10일차" 글자가 작아짐
            int n = _days.Count, cols = Mathf.Min(n, 5), lines = (n + cols - 1) / cols;
            float gap = 0.025f, x0 = 0.06f, w = (0.88f - gap * (cols - 1)) / cols;
            float rowH = 0.15f, rowGap = 0.03f, top = 0.8f;
            for (int i = 0; i < n; i++)
            {
                int k = i;
                float x = x0 + (i % cols) * (w + gap), y1 = top - (i / cols) * (rowH + rowGap);
                Ui.Shrink(Ui.Button(t, $"Day{_days[i].Day}", x, y1 - rowH, x + w, y1, $"{_days[i].Day}일차", Ui.PassGreen, Color.white, 36, () => ChooseDay(k)).GetComponentInChildren<Text>(), 20);
            }
            float below = top - lines * (rowH + rowGap); // 버튼 줄 아래 (10일차면 0.44)
            if (save == null)
            {
                Ui.Label(t, "NoSave", 0.06f, 0.1f, 0.94f, below, "저장된 게임 없음", 26, new Color(0.7f, 0.7f, 0.7f), TextAnchor.MiddleCenter);
                return;
            }
            string where = save.InDay
                ? (save.VisitorIndex >= save.VisitorCount ? $"{save.DayIndex + 1}일차 정산" : $"{save.DayIndex + 1}일차 · 방문자 {save.VisitorIndex + 1} / {save.VisitorCount}")
                : $"{save.DayIndex + 1}일차 시작";
            Ui.Shrink(Ui.Label(t, "Where", 0.06f, 0.26f, 0.94f, Mathf.Min(0.46f, below), $"저장된 게임: {where}\n저장 {save.SavedAt}", 26, Ui.Pick, TextAnchor.MiddleCenter), 16);
            Ui.Button(t, "Continue", 0.3f, 0.05f, 0.7f, 0.23f, "이어 하기", new Color(0.25f, 0.35f, 0.55f), Color.white, 32, () => LoadGame(save));
        }

        // 고른 일차부터 새로 시작. 안내 화면이 뜨면 그 일차 시작으로 자동 저장 (저장 파일을 덮어씀)
        void ChooseDay(int index)
        {
            CloseOverlay();
            _dayIndex = Mathf.Clamp(index, 0, _days.Count - 1);
            _runTotal = 0;
            _jinChoice = null; _kangChoice = null; _kangSuicide = false;
            _w2 = new Week2State();
            ShowDayIntro();
        }

        // ───────────── 세이브 (자동 저장 · 이어 하기) ─────────────

        string _savePath;
        string _dayJinChoice; // 이 일차 방문자를 만들 때의 진00 처분 (불러올 때 같은 방문자를 다시 만듦)

        void AutoSave(bool inDay)
        {
            if (_savePath == null) return;
            var s = new SaveData
            {
                SavedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                DayIndex = _dayIndex,
                InDay = inDay,
                VisitorIndex = inDay ? _vi : 0,
                VisitorCount = inDay ? _visitors.Count : 0,
                Seed = _seed,
                RunTotal = _runTotal,
                JinChoice = _jinChoice ?? "",
                DayJinChoice = inDay ? _dayJinChoice ?? "" : "",
                KangChoice = _kangChoice.HasValue ? (int)_kangChoice.Value : -1,
                KangSuicide = _kangSuicide,
                Week2 = _w2.Clone(),
            };
            if (inDay)
            {
                var chosen = Enumerable.Repeat(-1, _vi).ToArray();
                foreach (var e in _ledger.Entries)
                {
                    int i = _visitors.IndexOf(e.Visitor);
                    if (i >= 0 && i < _vi) chosen[i] = (int)e.Chosen;
                }
                s.Chosen = chosen;
            }
            try { s.Write(_savePath); }
            catch (Exception ex) { Debug.LogWarning("[Save] 저장 실패: " + ex.Message); }
        }

        // 시작 화면의 "이어 하기"
        void LoadGame(SaveData s)
        {
            CloseOverlay();
            _seed = s.Seed;
            _dayIndex = s.DayIndex;
            _runTotal = s.RunTotal;
            _kangSuicide = s.KangSuicide;
            _w2 = s.Week2 != null ? s.Week2.Clone() : new Week2State();
            if (!s.InDay)
            {
                _jinChoice = s.JinChoice == "" ? null : s.JinChoice;
                ShowDayIntro();
                return;
            }
            // 그 일차 방문자를 만들던 때와 같은 조건으로 다시 만든 뒤, 저장된 판정을 차례로 다시 적음
            _jinChoice = s.DayJinChoice == "" ? null : s.DayJinChoice;
            SetupDay();
            _jinChoice = s.JinChoice == "" ? null : s.JinChoice;
            _kangChoice = s.KangChoice < 0 ? null : (Verdict)s.KangChoice;
            int upto = Mathf.Min(s.VisitorIndex, _visitors.Count);
            for (int i = 0; i < upto; i++)
            {
                var v = _visitors[i];
                if (v.Story == VisitorGenerator.KangThanks) { _kangThanked = true; _ledger.Bonus += DayLedger.KangThanksBonus; continue; }
                if (IsWeek2(v)) continue; // 2주차 스토리 선택은 저장된 _w2에 이미 있음 (C147)
                if (i < s.Chosen.Length && s.Chosen[i] >= 0) _ledger.Record(v, (Verdict)s.Chosen[i]);
            }
            _vi = upto;
            if (_vi >= _visitors.Count) ShowSettlement();
            else ShowVisitor();
        }

        void Update()
        {
            // 클릭한 버튼이 "선택됨"으로 남으면 Space가 그 버튼을 다시 누름 → 선택을 계속 비움
            var es = EventSystem.current;
            if (es != null && es.currentSelectedGameObject != null) es.SetSelectedGameObject(null);
            FitScreen();
            var kb = Keyboard.current;
            if (kb == null) return;
            if (kb.spaceKey.wasPressedThisFrame && _overlay == null) ToggleInspect();
            if (kb.tabKey.wasPressedThisFrame && _overlay == null) SetLog(!LogOpen);
            if (kb.escapeKey.wasPressedThisFrame && _overlay == null && DocOpen) { CloseDoc(); Play(_tick); }
            if (kb.f11Key.wasPressedThisFrame) ToggleFullScreen();
            if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) NextByKey();
        }

        // "다음 방문자" 단축키 Enter (4차 회의 261124 안건 1 편의 기능, C086). 키 종류는 가정.
        // 버튼이 보이고 누를 수 있을 때만 버튼과 같은 Next() — 판정 전 · 스토리 대사 중 · 겹친 창(정산 등)에서는 안 먹음
        bool NextKeyReady => _nextBtn.gameObject.activeInHierarchy && _nextBtn.interactable && _overlay == null && !_talking;
        void NextByKey()
        {
            if (NextKeyReady) Next();
        }

        // F11: 전체 화면 ↔ 창 (창은 모니터의 80%, 16:9, 크기 조절 가능)
        static void ToggleFullScreen()
        {
            int w = Display.main.systemWidth, h = Display.main.systemHeight;
            if (Screen.fullScreenMode == FullScreenMode.Windowed)
            {
                Screen.SetResolution(w, h, FullScreenMode.FullScreenWindow);
                return;
            }
            int ww = Mathf.RoundToInt(Mathf.Min(w * 0.8f, h * 0.8f * 16f / 9f));
            Screen.SetResolution(ww, Mathf.RoundToInt(ww * 9f / 16f), FullScreenMode.Windowed);
        }

        // 화면 비율이 달라도 16:9 판(1920×1080 기준)을 통째로 키우고 줄임 → 남는 곳은 검은 띠.
        // 4:3·울트라와이드에서 칸이 눌려 글자가 줄바꿈되던 문제 방지.
        CanvasScaler _scaler;
        float _lastAspect;
        void FitScreen()
        {
            float aspect = Screen.width / (float)Mathf.Max(1, Screen.height);
            if (_scaler == null || Mathf.Approximately(aspect, _lastAspect)) return;
            _lastAspect = aspect;
            _scaler.matchWidthOrHeight = aspect < 16f / 9f ? 0f : 1f;
        }

        // ───────────── 하루 진행 ─────────────

        void ShowDayIntro()
        {
            var o = OpenOverlay();
            // 왼쪽 위 날짜도 안내 화면부터 그날로 (전에는 근무 시작 전까지 전날 날짜가 남음, C060)
            _header.text = Day.DayLabel;
            _rule.text = "오늘의 규칙: " + Day.RuleShort;
            var dayArt = Ui.Art(ReceivedArt.Name("day_start", ReceivedArt.DayStart));
            if (dayArt != null)
            {
                // 하루 시작 창 그림 (25번, C128, 1672×941 검은 바탕 불투명 그대로): 같은 자리(960×648) 안에 그림 비율대로.
                //   제목 칸 x 262~1410 · y 143~243 / 안내 글 x 275~1397 · y 270~470 / 글머리 상자 x 250~1422 · y 480~690 (글머리 x 318~347)
                //   근무 시작 버튼 x 405~1265 · y 717~850 (▶ x 990~1040). 버튼은 그림 위에 같은 크기의 투명 버튼 (그림 상태 1종)
                // C149: 창을 키움 (화면 가로 50% → 72%). 안내 글이 5~7줄인 날(5·10일차)도 글자가 작아지지 않게.
                //   글머리 상자 그림의 글머리 3개 중 규칙 줄(가운데) 것만 남기고 위·아래 글머리는 같은 그림의 빈 상자 조각으로 덮음 (빈 글머리 없음)
                // C153: 창을 더 키움 (72% → 80%), 안내 글 줄 간격 0.85 → 7줄인 5일차도 20px 이상
                // C156: 7줄인 5일차 안내 글이 22px (다른 날 31~32px) → 그림 양옆 어두운 바탕(x 0~130 · 1542~1672)을 잘라 틀만 쓰고
                //   창 높이를 화면 88% → 95%로 키움 (위쪽 날짜·규칙 칸 아래까지, 안내 글 칸 높이 약 1.09배). 7줄 이상인 날만 줄 간격 0.85 → 0.75
                const float W = 1672f, H = 941f;
                string artName = ReceivedArt.Name("day_start", ReceivedArt.DayStart);
                var crop = Ui.ArtPart(artName, 130, 0, 1412, 941);
                float cx = crop != null ? 130f : 0f, cw = crop != null ? 1412f : W;
                var fit = Ui.Fit(o, "Panel", 0.04f, 0.005f, 0.96f, 0.954f, cw / H);
                Ui.Picture(fit, "Art", 0, 0, 1, 1, crop != null ? crop : dayArt);
                Text Put(string name, float x0, float y0, float x1, float y1, string text, int size, Color c, TextAnchor a, int min) =>
                    Ui.Shrink(Ui.Label(fit, name, (x0 - cx) / cw, 1f - y1 / H, (x1 - cx) / cw, 1f - y0 / H, text, size, c, a, 4), min);
                foreach (float by in new[] { 508f, 621f }) // 위 · 아래 글머리 (x 318~348, y 514~542 · 627~655)
                {
                    var patch = Ui.ArtPart(artName, 420, (int)by, 42, 40);
                    if (patch != null) Ui.Picture(fit, "BulletCover", (312f - cx) / cw, 1f - (by + 40f) / H, (354f - cx) / cw, 1f - by / H, patch);
                }
                Put("Title", 262, 143, 1410, 243, Day.DayLabel, 44, Ui.Light, TextAnchor.MiddleCenter, 16);
                bool longBrief = (Day.Briefing ?? "").Split('\n').Length >= 7;
                Put("Brief", 230, 248, 1442, 478, Day.Briefing, 32, Ui.Ink, TextAnchor.MiddleCenter, 16).lineSpacing = longBrief ? 0.75f : 0.85f;
                Put("Rule", 365, 540, 1400, 630, "오늘의 규칙: " + Day.RuleShort, 30, Ui.Ink, TextAnchor.MiddleLeft, 16);
                var start = Ui.Button(fit, "Start", (405f - cx) / cw, 1f - 850f / H, (1265f - cx) / cw, 1f - 717f / H, "근무 시작", new Color(1f, 1f, 1f, 0f), Ui.Light, 36, StartDay);
                var st = start.GetComponentInChildren<Text>().rectTransform;
                st.anchorMin = new Vector2(35f / 860f, 0.1f); st.anchorMax = new Vector2(575f / 860f, 0.9f); st.offsetMin = st.offsetMax = Vector2.zero;
                AutoSave(false);
                return;
            }
            var panel = Ui.Box(o, "Panel", 0.25f, 0.2f, 0.75f, 0.8f, Ui.Booth);
            Ui.Label(panel.transform, "Title", 0.06f, 0.8f, 0.94f, 0.95f, Day.DayLabel, 48, Ui.Light, TextAnchor.MiddleCenter);
            Ui.Shrink(Ui.Label(panel.transform, "Brief", 0.08f, 0.38f, 0.92f, 0.78f, Day.Briefing, 30, Ui.Light, TextAnchor.MiddleCenter), 18);
            Ui.Shrink(Ui.Label(panel.transform, "Rule", 0.08f, 0.26f, 0.92f, 0.36f, "오늘의 규칙: " + Day.RuleShort, 26, Ui.Pick, TextAnchor.MiddleCenter), 16); // 2일차 규칙 글자가 길어짐 (C060)
            Ui.Button(panel.transform, "Start", 0.35f, 0.06f, 0.65f, 0.2f, "근무 시작", Ui.PassGreen, Color.white, 32, StartDay);
            AutoSave(false); // 일차 시작 때 자동 저장
        }

        void StartDay()
        {
            CloseOverlay();
            if (_dayIndex == 0) { _jinChoice = null; _kangSuicide = false; _w2 = new Week2State(); }
            SetupDay();
            ShowVisitor();
        }

        // 그날 방문자·정산·화면 머리를 준비 (첫 방문자는 아직 안 띄움). 불러오기도 이 함수를 씀
        void SetupDay()
        {
            _kangChoice = null;
            _kangThanked = _suicidePending = false;
            _dayJinChoice = _jinChoice;
            // 4일차 강00: 3일차에 진00을 들여보냈으면 위조 서류로 옴 (분기 B·C), 거부·반려했으면 사례하러 옴 (분기 A)
            _visitors = new VisitorGenerator(_db, _seed * 31 + Day.Day) { JinPassed = _jinChoice == "통과", JinDenied = _jinChoice != null && _jinChoice != "통과", Story = _w2 }.GenerateDay(Day);
            _ledger = new DayLedger();
            _vi = 0;
            _header.text = Day.DayLabel;
            _rule.text = "오늘의 규칙: " + Day.RuleShort;
            _termTabs[0].gameObject.SetActive(DbDay); // 1일차: 주민등록 DB 없음 → DB 탭 숨김
            _termTabs[2].gameObject.SetActive(Day.HasCrimeDb); // 범죄 DB 탭: 9일차~ (C146)
            _reportBtn.gameObject.SetActive(Day.Day >= ReportFromDay); // 신고: 1~4일차엔 아예 안 보임
            // 대화 로그에 날짜 줄 없음 (대화로그 PDF 4·6쪽, C051)
        }

        void ShowVisitor()
        {
            StopTalk();
            _decided = false;
            SetInspect(false);
            _counter.text = $"방문자 {_vi + 1} / {_visitors.Count}";
            _speech.text = V.Line;
            FaceView.Draw(_boothFace, V.Face, _boothBg != null ? Color.clear : Ui.Booth * 1.2f, true); // 배경 그림이 있으면 얼굴 뒤로 검문소가 보임. 폭을 꽉 채우고 아래를 자름 (C050)
            StartEnter(); // 검정 실루엣으로 오른쪽에서 걸어 들어옴 (C120)
            _termTab = DbDay ? 0 : 1;
            CloseDoc();
            BuildSmallDocs();
            RebuildTerminal();
            SetBand(false);
            SetLog(false);
            // 대화 로그는 지금 검사 중인 방문자의 대화만 (1인 1로그, 대화로그 PDF 4·5·6쪽). 새 방문자가 오면 비움
            ClearLog();
            _nextBtn.gameObject.SetActive(false);
            Play(_tick);
            if (IsStory(V))
            {
                // 스토리 인물: 대사를 한 줄씩 띄우는 동안 잠금 (C085)
                // 2주차 스토리 인물 (C147): 통행증을 내지 않음 → 플레이어 첫 질문 없이 인물 대사부터
                var lines = IsWeek2(V) ? Week2Story.Get(V.Story, _w2).Lines : new List<(bool, string)> { (true, PlayerAsk), (false, V.Line) };
                if (V.Story == VisitorGenerator.KangThanks) ShowKangThanks(lines);
                if (TalkOnly(V) || IsWeek2(V)) _decided = true; // 판정 없음 (2주차 인물은 선택지로 기록)
                _talkCo = StartCoroutine(StoryTalk(lines));
                return;
            }
            AddBubble(true, "플레이어", PlayerAsk);
            AddBubble(false, V.PassMissing ? "방문자" : V.Pass.Name, V.Line);
            SetVerdictButtons(true);
        }

        // 4일차 강00의 사례 (1주차 스토리 261122 분기 A): 고마움을 표한 후 사라짐 (물질적인 감사), 사연을 물어보면 딸 이야기를 고백.
        // 질문 기능이 없어 사연 질문·고백을 대사에 바로 이어 붙임. 판정 없음 → 대사가 끝나면 스스로 나감 (C085)
        void ShowKangThanks(List<(bool, string)> lines)
        {
            _kangThanked = true;
            _ledger.Bonus += DayLedger.KangThanksBonus;
            lines.Add((true, VisitorGenerator.KangAskLine));
            lines.Add((false, VisitorGenerator.KangConfessLine));
        }

        void Decide(Verdict chosen)
        {
            if (_decided || _overlay != null || TalkBlocked()) return;
            if (IsStory(V) && chosen is Verdict.Kill or Verdict.Report) return; // 스토리 인물은 통과 · 거부만 (C085)
            _decided = true;
            _ledger.Record(V, chosen);
            // 퇴장 (C120, 노단비 4번): 처분을 누르면 바로. 제거는 아래로, 통과·거부는 왼쪽으로. 신고도 왼쪽 (가정)
            StartExit(chosen == Verdict.Kill);
            if (V.Story == "jin")
            {
                // 강00 이벤트 (1주차 스토리 261122): 진00 처분을 선택 결과로 저장. 정답·오답으로 매기지 않음 (가정)
                _jinChoice = Name(chosen);
                Play(_stamp);
                ShowBand(true, $"선택 기록 — 진00 {Name(chosen)}", "강00 이벤트 선택이 저장됨");
                SetVerdictButtons(false);
                _nextBtn.gameObject.SetActive(true);
                return;
            }
            if (V.Story == VisitorGenerator.KangForged)
            {
                // 4일차 강00 (분기 B·C): 처분을 선택 결과로 저장. 통과면 그날 밤 자폭 배드 엔딩 (정산 뒤)
                _kangChoice = chosen;
                _suicidePending = DayLedger.KangSuicide(_jinChoice == "통과", chosen); // 분기 C: 반려 직후 강00의 자살 장면
                Play(_stamp);
                ShowBand(true, $"선택 기록 — 강00 {Name(chosen)}", "강00 이벤트 선택이 저장됨");
                SetVerdictButtons(false);
                _nextBtn.gameObject.SetActive(true);
                return;
            }
            bool ok = chosen == V.Correct;
            Play(_stamp);
            Play(ok ? _ding : _buzz, 0.12f);
            string why = V.Correct == Verdict.Pass
                ? (ok ? "문제 없는 방문자" : RecheckHint(V) ?? "이 방문자는 문제가 없었습니다")
                : (ok ? "이유: " : "놓친 것: ") + Fmt.ErrorText(V.Reason);
            // 판정 결과: 초상 아래쪽 띠. 대화 로그에는 판정 줄 없음 (대화로그 PDF 4·6쪽, C051)
            // 맞으면 띠 없음, 틀리면 오답 띠만. 띠에 "정답 ○○" 글자 없음 (노단비 1126 답 13번, C130)
            if (ok) SetBand(false);
            else ShowBand(false, $"오답 — 처리 {Name(chosen)}", why);
            SetVerdictButtons(false);
            _nextBtn.gameObject.SetActive(true);
        }

        // 다시 재면 정상인 방문자 (7일차~ 온도계 · 10일차~ 청진기, C146): 통과가 맞음 → 오답 띠에 이유
        string RecheckHint(Visitor v)
        {
            if (Day.Thermometer && v.Cert != null && Rules.Fever(v.Cert.TempX10) && Rules.TempNormal(v.BodyTempX10)) return "온도계로 다시 재면 정상 체온이었습니다";
            if (Day.Stethoscope && v.Detail != null && v.Detail.Lung == Week2Temp.LungAmbiguous && v.LungRecheckNormal) return "청진기로 다시 들으면 정상이었습니다";
            return null;
        }

        void ShowBand(bool ok, string head, string why)
        {
            if (_bandOk != null)
            {
                _verdictBand.sprite = ok ? _bandOk : _bandBad;
                _verdictBand.color = Color.white;
                _verdictText.text = head;
                _verdictWhy.text = why;
            }
            else
            {
                _verdictBand.color = ok ? Ui.Solid(Ui.PassGreen * 0.85f) : Ui.Solid(Ui.DenyRed * 0.85f);
                _verdictText.text = $"{head}\n{why}";
            }
            SetBand(true);
        }

        void Next()
        {
            if (!_decided || _overlay != null || _talking) return;
            if (_suicidePending) { _suicidePending = false; ShowKangSuicide(); return; }
            Advance();
        }

        // [분기 C] (4일차) 강00의 자살 — 1주차 스토리 261122 166~168행 원문 그대로. 그림·연출은 받으면 넣음 (지금은 글만)
        bool _suicideShown;
        void ShowKangSuicide()
        {
            _suicideShown = true;
            _kangSuicide = true;
            var o = OpenOverlay();
            var panel = Ui.Box(o, "Panel", 0.18f, 0.12f, 0.82f, 0.88f, new Color(0.05f, 0.05f, 0.08f));
            var t = panel.transform;
            Ui.Label(t, "Title", 0.05f, 0.82f, 0.95f, 0.95f, "(4일차) 강00의 자살", 52, new Color(1f, 0.6f, 0.5f), TextAnchor.MiddleCenter);
            Ui.Shrink(Ui.Label(t, "Try", 0.07f, 0.6f, 0.93f, 0.8f,
                "강00도 위조서류를 만들어 진00과 같은 방식으로 요새로 들어오려고 시도하지만 반려함.",
                28, Ui.Light, TextAnchor.MiddleCenter), 16);
            Ui.Shrink(Ui.Label(t, "Scene", 0.07f, 0.24f, 0.93f, 0.58f,
                "아무 복수도 이루지 못한 강00은 망연자실하며 플레이어가 보는 앞에서 일부러 외곽의 '외부인 감지 레이더/자동 방어포탑' 사거리 안으로 걸어가 자살함.  (조직/범죄 엔딩 루트 진행 가능).",
                28, Ui.Light, TextAnchor.MiddleCenter), 16);
            Ui.Button(t, "Continue", 0.35f, 0.04f, 0.65f, 0.15f, "계속 ▶", new Color(0.25f, 0.35f, 0.55f), Color.white, 30, () =>
            {
                CloseOverlay();
                Advance();
            });
        }

        void Advance()
        {
            _vi++;
            AutoSave(true); // 방문자 1명 처리 뒤 자동 저장 (일차 중간부터 이어 하기)
            if (_vi >= _visitors.Count) ShowSettlement();
            else ShowVisitor();
        }

        void ShowSettlement()
        {
            _runTotal += _ledger.Total;
            var o = OpenOverlay();
            var panel = Ui.Box(o, "Panel", 0.18f, 0.06f, 0.82f, 0.94f, Ui.Booth);
            var t = panel.transform;
            bool fired = _ledger.Fired;
            Ui.Label(t, "Title", 0.05f, 0.9f, 0.95f, 0.98f, fired ? $"{Day.Day}일차 정산 — 퇴출" : $"{Day.Day}일차 정산", 46, fired ? new Color(1f, 0.5f, 0.45f) : Ui.Light, TextAnchor.MiddleCenter);
            bool hasJin = _ledger.Entries.Any(e => e.Visitor.Story == "jin");
            bool hasKang = _ledger.Entries.Any(e => e.Visitor.Story == VisitorGenerator.KangForged);
            // 2주차 스토리 (C147): 그날 이벤트 결과 한 줄 (위) + 식량 · 엔딩 조건 한 줄 (합계 위)
            bool w2Day = Day.Day >= 6;
            string w2 = w2Day ? Week2Story.Summary(Day.Day, _w2) : null;
            float top = hasJin || hasKang || _kangThanked || w2 != null ? 0.8f : 0.86f;
            float bottom = w2Day ? 0.41f : 0.36f;
            float y = top, step = Mathf.Min(0.07f, (top - bottom) / Mathf.Max(1, _ledger.Entries.Count));
            if (w2 != null) Ui.Shrink(Ui.Label(t, "Story", 0.06f, 0.82f, 0.94f, 0.88f, w2, 24, Ui.Pick, TextAnchor.MiddleCenter), 14);
            if (w2Day) Ui.Shrink(Ui.Label(t, "Week2", 0.06f, 0.345f, 0.94f, 0.4f, $"식량 {_w2.Food}  ·  엔딩 조건: {_w2.ConditionText}", 26, Ui.Light, TextAnchor.MiddleCenter), 14);
            foreach (var e in _ledger.Entries)
            {
                bool story = DayLedger.IsChoice(e.Visitor);
                string mark = story ? "●" : e.Correct ? "○" : "×";
                string why = story ? "선택 기록 (강00 이벤트)" : e.Visitor.Correct == Verdict.Pass ? "문제 없음" : Fmt.ErrorText(e.Visitor.Reason);
                var col = story || e.Correct ? Ui.Light : new Color(1f, 0.55f, 0.5f);
                Ui.Label(t, "Mark", 0.06f, y - step, 0.1f, y, mark, 24, col, TextAnchor.MiddleCenter);
                Ui.Shrink(Ui.Label(t, "Name", 0.11f, y - step, 0.24f, y, Who(e.Visitor), 24, col), 14);
                Ui.Label(t, "Verdict", 0.24f, y - step, 0.5f, y, story ? $"처리 {Name(e.Chosen)}" : $"처리 {Name(e.Chosen)} · 정답 {Name(e.Visitor.Correct)}", 24, col);
                Ui.Shrink(Ui.Label(t, "Why", 0.5f, y - step, 0.95f, y, why, 24, col), 14);
                y -= step;
            }
            // 강00 이벤트 선택 (원문 선택 1~3). 선택 2·3은 4일차 강00 처분으로 갈림
            if (hasJin && _jinChoice != null)
            {
                string pick = _jinChoice == "통과" ? "진00을 들여보냄 (선택 2·3은 4일차에 갈림)" : "선택 1) 강00의 말을 믿고 진00을 거부·반려";
                Ui.Label(t, "Story", 0.06f, 0.82f, 0.94f, 0.88f, "강00 이벤트 — " + pick, 24, Ui.Pick, TextAnchor.MiddleCenter);
            }
            if (hasKang && _kangChoice != null)
            {
                string pick = _kangChoice == Verdict.Pass ? "선택 2) 진00을 들여보내고, 그 후에 강00을 들여보냄" : "선택 3) 진00을 들여보내고, 강00을 반려/무시 → 강00의 자살 (조직 엔딩으로 진입 가능)";
                Ui.Shrink(Ui.Label(t, "Story", 0.06f, 0.82f, 0.94f, 0.88f, "강00 이벤트 — " + pick, 24, Ui.Pick, TextAnchor.MiddleCenter), 16);
            }
            // 4일차 강00의 사례 (분기 A): 원문 "심사대 앞에서 고마움을 표한 후 사라짐.(물질적인 감사)"
            if (_kangThanked)
                Ui.Shrink(Ui.Label(t, "Story", 0.06f, 0.82f, 0.94f, 0.88f, "강00 이벤트 — 선택 1) 강00의 사례: 심사대 앞에서 고마움을 표한 후 사라짐.(물질적인 감사)", 24, Ui.Pick, TextAnchor.MiddleCenter), 16);
            bool bomb = hasKang && _kangChoice.HasValue && DayLedger.BombEnding(_jinChoice == "통과", _kangChoice.Value);
            string bonus = _ledger.Bonus > 0 ? $"  강00의 사례 +{_ledger.Bonus}" : "";
            Ui.Label(t, "Sum", 0.06f, 0.2f, 0.94f, 0.34f,
                $"정답 {_ledger.CorrectCount} · 실수 {_ledger.Mistakes} → {_ledger.Stage}\n" +
                $"배급 +{_ledger.Earned}  벌점 −{_ledger.Penalty}{bonus}  =  {_ledger.Total}   (누적 {_runTotal})", 28, fired || _ledger.RationStopped ? new Color(1f, 0.55f, 0.5f) : Ui.Pick, TextAnchor.MiddleCenter);
            Ui.Label(t, "Note", 0.06f, 0.13f, 0.94f, 0.2f, "실수 2번까진 경고, 3번부터 식량 감소, 4번부터 식량 미지급, 5번부터 퇴출(배드엔딩)\n※ 배급·벌점 숫자는 임시입니다 (기획 확정 전)", 20, new Color(0.7f, 0.7f, 0.7f), TextAnchor.MiddleCenter);
            bool last = fired || _dayIndex >= _days.Count - 1;
            // 자폭 배드 엔딩: 4일차 일이 끝난 밤 (정산 뒤). 퇴출이 먼저면 퇴출로 끝남 (가정)
            if (bomb && !fired)
            {
                Ui.Button(t, "Next", 0.35f, 0.03f, 0.65f, 0.12f, "그날 밤 ▶", Ui.DenyRed, Color.white, 30, ShowBombEnding);
                return;
            }
            Ui.Button(t, "Next", 0.35f, 0.03f, 0.65f, 0.12f, last ? "처음부터 다시" : "다음 날 ▶", Ui.PassGreen, Color.white, 30, () =>
            {
                CloseOverlay();
                if (last) { _dayIndex = 0; _runTotal = 0; } else _dayIndex++;
                ShowDayIntro();
            });
        }

        // [자폭 배드 엔딩] 글은 1주차 스토리 261122 분기 B 원문 그대로. 엔딩 그림·연출은 받으면 넣음 (지금은 글만)
        bool _bombShown;
        void ShowBombEnding()
        {
            _bombShown = true;
            var o = OpenOverlay();
            var panel = Ui.Box(o, "Panel", 0.18f, 0.12f, 0.82f, 0.88f, new Color(0.08f, 0.03f, 0.03f));
            var t = panel.transform;
            Ui.Label(t, "Title", 0.05f, 0.82f, 0.95f, 0.95f, "[자폭 배드 엔딩]", 52, new Color(1f, 0.45f, 0.4f), TextAnchor.MiddleCenter);
            Ui.Shrink(Ui.Label(t, "Night", 0.07f, 0.52f, 0.93f, 0.8f,
                "(4일차 일이 끝난 밤) 진00을 찾아내 사살함과 동시에, 요새 내부의 핵심 발전 시설이나 가스관에 폭발물을 설치해 대규모 자폭 테러를 일으킴. [심사관 파면 및 배드 엔딩]",
                28, Ui.Light, TextAnchor.MiddleCenter), 16);
            Ui.Shrink(Ui.Label(t, "Scenes", 0.07f, 0.22f, 0.93f, 0.5f,
                "자폭테러로 인해 성벽이 뚫려 아비규환인 요새 내부\n구속복을 입고 끌려가는 주인공\n심사관 파면으로 총살당함",
                28, Ui.Light, TextAnchor.MiddleCenter), 16);
            Ui.Button(t, "Restart", 0.35f, 0.04f, 0.65f, 0.15f, "처음부터 다시", Ui.PassGreen, Color.white, 30, () =>
            {
                CloseOverlay();
                _dayIndex = 0; _runTotal = 0;
                ShowDayIntro();
            });
        }

        // ───────────── 검사 모드 (보고서 9-5) ─────────────

        void ToggleInspect() { if (TalkBlocked()) return; SetInspect(!_inspect); }

        void SetInspect(bool on)
        {
            _inspect = on;
            _pickA = null;
            foreach (var c in _cells.Append(_boothCell)) Paint(c, 0);
            if (_inspectArtOn != null) Ui.SetSprites(_inspectBtn, on ? _inspectArtOn : _inspectArtOff);
            if (_inspectBtnText != null) _inspectBtnText.text = "검사 모드 [Space]"; // 그림이 없을 때만 글자 버튼
            _inspectLine.text = on ? "검사 모드 — 서류 · DB · 대화 로그 칸 두 개를 차례로 클릭" : "";
        }

        // 안내 줄의 칸 이름. 대화 로그 말풍선은 "대화 로그", 말한 나이 ↔ 생년월일 비교는 "나이"
        static string CellName(FieldCell c) => c.Src == Source.Log ? "대화 로그" : Fmt.FieldName(c.Field);
        static string PairName(FieldCell a, FieldCell b)
        {
            bool log = a.Src == Source.Log || b.Src == Source.Log;
            var f = a.Src == Source.Log ? b.Field : a.Field;
            return log && f == Field.BirthDate ? "나이" : log ? $"말한 {Fmt.FieldName(f)}" : Fmt.FieldName(f);
        }

        void OnCellClicked(FieldCell cell)
        {
            if (_overlay != null || TalkBlocked()) return;
            // 검사 모드가 꺼져 있으면 확대된 서류의 칸을 눌러도 서류 다시 클릭으로 봄 → 축소
            if (!_inspect && DocOpen && IsDocSrc(cell.Src)) { ShrinkDoc(); return; }
            if (!_inspect) { _inspectLine.text = "칸을 비교하려면 검사 모드를 켜세요 [Space]"; return; }
            if (_pickA == null)
            {
                foreach (var c in _cells.Append(_boothCell)) Paint(c, 0);
                _pickA = cell;
                Paint(cell, 1);
                _inspectLine.text = $"「{CellName(cell)}」 선택 — 비교할 칸을 하나 더 고르세요";
                Play(_tick);
                return;
            }
            if (_pickA == cell) { Paint(cell, 0); _pickA = null; _inspectLine.text = "선택 취소"; return; }

            var result = Inspector.Compare(V, Record, _pickA.Src, _pickA.Field, cell.Src, cell.Field);
            Paint(cell, 1);
            switch (result)
            {
                case CompareResult.Match:
                    // 노단비 11/26 답 9번: "일치"/"불일치" 글자만 (위치 그대로). 그림이 없으면 전처럼 칸 이름까지
                    _inspectLine.text = _lineArt != null ? "일치" : $"[일치] {PairName(_pickA, cell)}";
                    _inspectLine.color = new Color(0.55f, 1f, 0.6f);
                    LineKind(1);
                    Play(_ding);
                    break;
                case CompareResult.Mismatch:
                    _inspectLine.text = _lineArt != null ? "불일치"
                        : _pickA.Src == Source.Log || cell.Src == Source.Log
                        ? $"[불일치] {PairName(_pickA, cell)} — 말과 서류가 다릅니다"
                        : $"[불일치] {PairName(_pickA, cell)} — 두 칸이 다릅니다";
                    _inspectLine.color = new Color(1f, 0.5f, 0.45f);
                    LineKind(2);
                    Paint(_pickA, 2); Paint(cell, 2);
                    Play(_buzz);
                    break;
                default:
                    _inspectLine.text = _pickA.Src == Source.Log || cell.Src == Source.Log
                        ? "관련 없음 — 말한 이름 · 나이 · 목적지 칸과만 비교됩니다"
                        : "관련 없음 — 같은 종류의 칸끼리만 비교됩니다";
                    _inspectLine.color = Ui.Pick;
                    LineKind(3);
                    break;
            }
            _pickA = null;
        }

        // ───────────── 화면 만들기 ─────────────

        void BuildUi()
        {
            var canvasGo = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            _scaler = scaler;
            _canvas = (RectTransform)canvasGo.transform;
            FitScreen();
            if (FindAnyObjectByType<EventSystem>() == null)
                new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));

            Ui.Box(_canvas, "Letterbox", 0, 0, 1, 1, Color.black);
            var root = Ui.Box(Frame(_canvas), "Root", 0, 0, 1, 1, Ui.Bg).transform;

            // 위쪽 바
            var bar = Ui.Box(root, "Header", 0, 0.955f, 1, 1, new Color(0.07f, 0.07f, 0.08f)).transform;
            // 위쪽 바 그림 (02-04, C128): 칸 3개를 잘라 날짜(왼쪽)·방문자 번호(가운데)·오늘의 규칙(오른쪽) 자리에 비율대로. 글자는 각 칸의 초록 글자 칸 안
            var topArt = Ui.ArtParts("top_bar", ReceivedArt.TopDay, ReceivedArt.TopCount, ReceivedArt.TopRule);
            if (topArt != null)
            {
                Text TopCell(string name, float x0, float x1, RectInt r, Vector2 slot, int size, Color c, TextAnchor a)
                {
                    var fit = Ui.Fit(bar, name + "Area", x0, 0, x1, 1, r.width / (float)r.height);
                    Ui.Picture(fit, "Art", 0, 0, 1, 1, Ui.ArtPart("top_bar", r.x, r.y, r.width, r.height));
                    float sx0 = (slot.x - r.x) / r.width, sx1 = (slot.y - r.x) / r.width;
                    float sy0 = 1f - (ReceivedArt.TopSlotY1 - r.y) / r.height, sy1 = 1f - (ReceivedArt.TopSlotY0 - r.y) / r.height;
                    return Ui.Shrink(Ui.Label(fit, name, sx0, sy0, sx1, sy1, "", size, c, a, 2), 8);
                }
                // 날짜 칸 (C153): 그림 비율대로면 글자 칸이 좁아 "10일차-2050.03.10"이 12px 안팎 → 규칙 칸처럼 달력 아이콘(왼쪽)·끝(오른쪽)은 그대로 두고
                //   가운데만 늘려 방문자 번호 칸 왼쪽 빈 곳(x 0.2)까지 넓힘
                var dr = ReceivedArt.TopDay;
                float dL = ReceivedArt.TopDaySlot.x - dr.x, dR = dr.x + dr.width - ReceivedArt.TopDaySlot.y;
                var dayArea = Ui.Box(bar, "DayArea", 0.003f, 0, 0.2f, 1, Color.white);
                dayArea.raycastTarget = false;
                Ui.Sliced(dayArea, Ui.ArtPartSliced("top_bar", dr.x, dr.y, dr.width, dr.height, new Vector4(dL, 0, dR, 0)));
                float dayK = 1080f * 0.045f / dr.height; // 그림 px → 화면 기준 단위
                float dy0 = 1f - (ReceivedArt.TopSlotY1 - dr.y) / dr.height, dy1 = 1f - (ReceivedArt.TopSlotY0 - dr.y) / dr.height;
                //   글자 상자는 초록 칸보다 위아래 5씩 크게 (줄 높이 여유. 글자 모양은 초록 칸 안에 들어감) → 최대 22px
                _header = Ui.Shrink(Ui.Label(dayArea.transform, "Day", 0, dy0, 1, dy1, "", 22, Ui.Light, TextAnchor.MiddleCenter), 12);
                _header.rectTransform.offsetMin = new Vector2(dL * dayK + 4, -5);
                _header.rectTransform.offsetMax = new Vector2(-(dR * dayK + 4), 5);
                _counter = TopCell("Count", 0.25f, 0.45f, ReceivedArt.TopCount, ReceivedArt.TopCountSlot, 24, Ui.Light, TextAnchor.MiddleCenter);
                // 오늘의 규칙 칸 (C149): 그림 비율대로면 폭이 좁아 긴 규칙 글자가 작아짐 → 아이콘(왼쪽)·끝(오른쪽)은 그대로 두고 가운데만 늘려
                //   방문자 번호 칸 오른쪽 빈 곳(x 0.46~)까지 넓힘. 글자는 늘어난 초록 글자 칸 안
                var rr = ReceivedArt.TopRule;
                float bL = ReceivedArt.TopRuleSlot.x - rr.x, bR = rr.x + rr.width - ReceivedArt.TopRuleSlot.y;
                var ruleSprite = Ui.ArtPartSliced("top_bar", rr.x, rr.y, rr.width, rr.height, new Vector4(bL, 0, bR, 0));
                var ruleArea = Ui.Box(bar, "RuleArea", 0.46f, 0, 0.997f, 1, Color.white);
                ruleArea.raycastTarget = false;
                Ui.Sliced(ruleArea, ruleSprite);
                float ruleK = 1080f * 0.045f / rr.height; // 그림 px → 화면 기준 단위
                float ry0 = 1f - (ReceivedArt.TopSlotY1 - rr.y) / rr.height, ry1 = 1f - (ReceivedArt.TopSlotY0 - rr.y) / rr.height;
                _rule = Ui.Shrink(Ui.Label(ruleArea.transform, "Rule", 0, ry0, 1, ry1, "", 24, Ui.Pick, TextAnchor.MiddleLeft), 12);
                _rule.rectTransform.offsetMin = new Vector2(bL * ruleK + 10, 1);
                _rule.rectTransform.offsetMax = new Vector2(-(bR * ruleK + 8), -1);
            }
            else
            {
                _header = Ui.Label(bar, "Day", 0.01f, 0, 0.25f, 1, "", 26, Ui.Light);
                _counter = Ui.Label(bar, "Count", 0.25f, 0, 0.45f, 1, "", 26, Ui.Light, TextAnchor.MiddleCenter);
                _rule = Ui.Label(bar, "Rule", 0.45f, 0, 0.99f, 1, "", 24, Ui.Pick, TextAnchor.MiddleRight);
            }

            // ① NPC 영역 (좌측): 초상(판정 결과 띠) · 첫마디 · 대화 로그 버튼
            var npcImg = Ui.Box(root, "NpcArea", 0, 0, 0.4f, 0.95f, Ui.Booth);
            var npc = npcImg.transform;
            _npc = npc;
            // 배경 그림 (검문소·비): NPC 영역을 꽉 채우고 넘치는 부분은 잘라 냄. 아래쪽 글자 칸은 어둡게 깔아 읽히게 함
            _boothBg = Ui.Art("bg_checkpoint_rain");
            if (_boothBg != null)
            {
                npcImg.gameObject.AddComponent<RectMask2D>();
                var bg = Ui.Picture(npc, "Backdrop", 0, 0, 1, 1, _boothBg);
                var env = bg.gameObject.AddComponent<AspectRatioFitter>();
                env.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                env.aspectRatio = _boothBg.rect.width / _boothBg.rect.height;
                bg.color = new Color(0.85f, 0.85f, 0.85f);
                Ui.Box(npc, "Shade", 0, 0, 1, 0.215f, new Color(0f, 0f, 0f, 0.6f)).raycastTarget = false;
                Ui.Box(npc, "ShadeTop", 0, 0.95f, 1, 1, new Color(0f, 0f, 0f, 0.5f)).raycastTarget = false;
            }
            Ui.Label(npc, "Zone", 0.03f, 0.955f, 0.64f, 0.995f, "NPC 영역 — 방문자 얼굴 · 대화", 20, Soon).gameObject.SetActive(ZoneNames);
            // 초상 (C050, 대화로그 PDF 2쪽 수정안 · 3차 회의 "캐릭터는 화면을 꽉 채우게"): NPC 영역 폭을 꽉 채우고
            // 머리 위를 칸 위에 맞춤. 3:4 그림이 칸보다 길어 가슴 아래는 잘림. 칸 아래 끝 = 대화창 위 끝 (노단비 6번 "아래 잘리는 부분은 말풍선과 맞춤", C142: 9px 틈 없앰)
            const float BubbleTop = 0.212f; // 대화창 위 끝 (NPC 영역 높이 비율)
            _boothCell = MakeCell(npc, 0.02f, BubbleTop, 0.98f, 0.95f, Source.Booth, Field.Photo, null, _boothBg != null ? Color.clear : Ui.Booth * 1.2f, Ui.Light, out _);
            var faceArea = Ui.Rect(_boothCell.Bg.transform, "FaceArea", 0, 0, 1, 1, 4);
            faceArea.offsetMin = new Vector2(4f, -2f); // 아래만 칸 버튼 여백(2)을 되돌려 초상 마스크 아래 끝이 대화창 위 끝과 같은 줄 (C142)
            _boothFace = Ui.Rect(faceArea, "Face", 0, 0, 1, 1);
            // 초상 칸 틀 (05번, C123): 얼굴 위에 얹음. 선택됨·불일치는 칸 전체 색 대신 틀 그림으로 (그림 비율 유지, 칸 가운데)
            AddFrame(_boothCell, PortraitFrameArt);
            // 판정 결과 띠: 초상 바깥 아래, 판정 뒤 첫마디 칸 위에 뜸 (첫마디는 대화 로그에 남음). 그림 비율 유지, 글자는 그림의 글줄 칸 2개에 씀
            _bandOk = Ui.Art("band_ok");
            _bandBad = Ui.Art("band_bad");
            if (_bandOk != null)
            {
                var band = Ui.Fit(npc, "VerdictBandArea", 0.02f, 0.01f, 0.98f, 0.215f, _bandOk.rect.width / _bandOk.rect.height);
                _verdictBand = band.gameObject.AddComponent<Image>();
                _verdictBand.sprite = _bandOk;
                _verdictBand.raycastTarget = false;
                // 글줄 칸 (원본 1724×362): 위 칸 x 414~1589 · y 109~178, 아래 칸 x 414~1049 · y 203~272 (C059)
                _verdictText = Ui.Label(band, "Text", 424f / 1724f, 1f - 178f / 362f, 1579f / 1724f, 1f - 109f / 362f, "", 22, Color.white, TextAnchor.MiddleLeft);
                _verdictWhy = Ui.Label(band, "Why", 424f / 1724f, 1f - 272f / 362f, 1039f / 1724f, 1f - 203f / 362f, "", 20, Color.white, TextAnchor.MiddleLeft);
                Ui.Shrink(_verdictText, 12); Ui.Shrink(_verdictWhy, 12);
            }
            else
            {
                _verdictBand = Ui.Box(npc, "VerdictBand", 0.02f, 0.015f, 0.98f, 0.165f, Ui.PassGreen);
                _verdictBand.raycastTarget = false;
                _verdictText = Ui.Label(_verdictBand.transform, "Text", 0.02f, 0, 0.98f, 1, "", 22, Color.white, TextAnchor.MiddleCenter);
            }
            _verdictBand.gameObject.SetActive(false);

            // 대화창: NPC 영역 맨 아래 (PDF 2쪽 수정안). 하단 버튼 줄 없음
            _who = Ui.Label(npc, "Who", 0.03f, 0.17f, 0.97f, 0.21f, "대화창 — 방문자의 첫마디", 20, new Color(0.7f, 0.7f, 0.7f));
            _who.enabled = ZoneNames; // 개발용 머리글 (C125)
            // 대화창 그림 (07번, C128): 초상 칸 아래 빈 줄(0.012~0.212)에 그림 비율대로, 글자는 그림의 종이 칸 안. 이름표(초록 칸)는 비워 둠
            var dialogArt = Ui.ArtPart(ReceivedArt.Name("dialog", ReceivedArt.Dialog), ReceivedArt.DialogRect.x, ReceivedArt.DialogRect.y, ReceivedArt.DialogRect.width, ReceivedArt.DialogRect.height);
            if (dialogArt != null)
            {
                var bubbleImg = Ui.Box(npc, "Bubble", 0.02f, 0.012f, 0.98f, BubbleTop, Color.clear);
                _bubble = bubbleImg.gameObject;
                var r = ReceivedArt.DialogRect;
                var fit = Ui.Fit(bubbleImg.transform, "Dialog", 0, 0, 1, 1, r.width / (float)r.height);
                Ui.Picture(fit, "Art", 0, 0, 1, 1, dialogArt);
                Vector2 py = ReceivedArt.DialogPaperY;
                _speech = Ui.Shrink(Ui.Label(fit, "Text", (68f - r.x) / r.width, 1f - (py.y - r.y) / r.height, (2100f - r.x) / r.width, 1f - (py.x - r.y) / r.height, "", 30, Ui.Ink, TextAnchor.MiddleLeft, 12), 16);
            }
            else
            {
                var bubble = Ui.Box(npc, "Bubble", 0.02f, 0.015f, 0.98f, 0.165f, Ui.Light).transform;
                _bubble = bubble.gameObject;
                _speech = Ui.Shrink(Ui.Label(bubble, "Text", 0, 0, 1, 1, "", 30, Ui.Ink, TextAnchor.MiddleLeft, 20), 18);
            }
            // 스토리 대사 중 대화창 클릭 → 다음 줄 (C085)
            var skip = _bubble.AddComponent<Button>();
            skip.transition = Selectable.Transition.None;
            skip.onClick.AddListener(() => { if (_talking && !_leaving) _talkSkip = true; });

            // 대화 로그 버튼: NPC 영역 맨 위 줄 왼쪽 (대화로그 PDF 2쪽 "좌측 상단으로 이동"), 초상 칸 틀 바깥 줄이라 틀을 가리지 않음 (C123 재작업 → C125 왼쪽). 단축키 [Tab] 유지
            // 그림 (08번, C128): 기본·올림·클릭 3칸. 같은 줄 높이에 그림 비율대로 (왼쪽). 글자 "대화 로그"는 말풍선 아이콘과 키 사이, "Tab"은 키 그림 위
            var logArt = Ui.ArtParts("btn_log", ReceivedArt.LogBtn);
            Button logBtn;
            Transform logTop;
            if (logArt != null)
            {
                var r = ReceivedArt.LogBtn[0];
                var fit = Ui.Fit(npc, "LogOpenArea", 0.02f, 0.953f, 0.2f, 0.997f, r.width / (float)r.height);
                logBtn = Ui.SpriteButton(fit, "LogOpen", 0, 0, 1, 1, "대화 로그", new[] { logArt[0], logArt[1], logArt[2], logArt[0] }, Ui.Light, 22, () => { SetLog(!LogOpen); Play(_tick); });
                var lt = logBtn.GetComponentInChildren<Text>();
                lt.rectTransform.anchorMin = new Vector2(0.345f, 0.2f); lt.rectTransform.anchorMax = new Vector2(0.69f, 0.8f);
                lt.rectTransform.offsetMin = lt.rectTransform.offsetMax = Vector2.zero;
                Ui.Shrink(lt, 6);
                Ui.Shrink(Ui.Label(logBtn.transform, "Key", 0.694f, 0.3f, 0.876f, 0.7f, "Tab", 16, Ui.Ink, TextAnchor.MiddleCenter), 6);
                logTop = fit.parent;
            }
            else
            {
                logBtn = Ui.Button(npc, "LogOpen", 0.02f, 0.953f, 0.35f, 0.997f, "대화 로그 [Tab]", new Color(0.06f, 0.06f, 0.07f, 0.85f), Color.white, 22, () => { SetLog(!LogOpen); Play(_tick); });
                logTop = logBtn.transform;
            }
            // 검사 모드 안내 줄: 하단 버튼 줄이 빠져 초상 아래쪽에 겹쳐 띄움 (기획 원문에 자리 없음 — 가정)
            // 안내 줄 그림 (09번, C123): 같은 자리에 그림 비율대로 띠를 깔고 글자는 그림의 글줄 칸 (x 267~2018 / 2081 기준)에 씀
            var lineArt = InspectLineArtSet;
            Transform lineBox = null;
            if (lineArt != null)
            {
                var lineFit = Ui.Fit(npc, "InspectArea", 0.02f, 0.218f, 0.98f, 0.29f, lineArt[0].rect.width / lineArt[0].rect.height);
                lineBox = lineFit.parent;
                var band = lineFit.gameObject.AddComponent<Image>();
                band.sprite = lineArt[0];
                band.preserveAspect = true;
                band.raycastTarget = false;
                _inspectLine = Ui.Shrink(Ui.Label(lineFit, "Inspect", 0.115f, 0.15f, 0.957f, 0.85f, "", 24, Ui.Light, TextAnchor.MiddleLeft, 4), 12);
                _lineArt = lineFit.gameObject.AddComponent<InspectLineArt>();
                _lineArt.Label = _inspectLine; _lineArt.Band = band; _lineArt.Kinds = lineArt;
            }
            else
                _inspectLine = Ui.Label(npc, "Inspect", 0.04f, 0.22f, 0.96f, 0.285f, "", 24, Ui.Pick, TextAnchor.MiddleLeft);
            _inspectLine.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.9f);
            _inspectLine.raycastTarget = false;
            (_bandOk != null ? _verdictBand.transform.parent : _verdictBand.transform).SetAsLastSibling(); // 띠는 대화창 위에 뜸
            BuildLog(npc);
            (lineBox != null ? lineBox : _inspectLine.transform).SetAsLastSibling(); // 대화 로그를 연 채 비교해도 안내 줄이 덮개 위에 보임 (C061)
            logTop.SetAsLastSibling(); // 로그 덮개 위에도 버튼이 보임. 다시 누르면 닫힘 (PDF 4쪽 수정안 그림에 닫기 버튼 없음 — 가정)

            // ② 서류 검토 영역 (우측 상단): 방문자가 낸 작은 서류가 위에서 내려옴 → 클릭하면 확대 (닫기 · Esc)
            //    그날 필요한 서류 중 방문자가 낸 것만 칸이 생김. 안 낸 서류는 칸·글자 없음
            var deskImg = Ui.Box(root, "DocArea", 0.405f, 0.455f, 0.8f, 0.95f, Ui.Desk);
            deskImg.gameObject.AddComponent<RectMask2D>(); // 위에서 내려오는 서류가 영역 밖에서는 안 보이게
            _desk = deskImg.rectTransform;
            var desk = _desk.transform;
            Ui.Label(desk, "Zone", 0.03f, 0.9f, 0.97f, 0.99f, "서류 검토 — 서류를 클릭하면 크게 봅니다", 20, Soon).gameObject.SetActive(ZoneNames);
            _tray = Ui.Rect(desk, "Tray", 0, 0, 1, 0.9f);
            _docView = (RectTransform)Ui.Box(desk, "OpenDoc", 0.02f, 0.02f, 0.98f, 0.98f, Ui.Paper).transform;
            // 확대된 서류를 다시 클릭 → 작은 서류 자리로 축소 (칸·닫기 버튼 클릭은 각자 처리)
            var reclick = _docView.gameObject.AddComponent<Button>();
            reclick.transition = Selectable.Transition.None;
            reclick.onClick.AddListener(ShrinkDoc);
            _docContent = Ui.Rect(_docView, "Content", 0, 0, 1, 1);
            Ui.Button(_docView, "Close", 0.8f, 0.9f, 0.98f, 0.985f, "닫기 [Esc]", new Color(0.3f, 0.27f, 0.22f), Color.white, 20, () => { CloseDoc(); Play(_tick); });
            _docView.gameObject.SetActive(false);

            // ③ 단말기 / DB 영역 (우측 하단): 주민등록 DB · 규칙 및 매뉴얼 (탭)
            var term = Ui.Box(root, "Terminal", 0.405f, 0, 0.8f, 0.45f, Ui.Terminal).transform;
            string[] termNames = { "주민등록 DB", "규칙 및 매뉴얼", "범죄 DB" }; // 범죄 DB 탭: 9일차~ (2주차 원문 "범죄DB 추가", C146)
            for (int i = 0; i < termNames.Length; i++)
            {
                int k = i;
                // 탭 그림 (15번, C128): 선택됨·선택 안 됨 2장. 탭 자리에 그림 비율대로, 글자는 테두리 안쪽
                Transform tabParent = term;
                float tx0 = 0.02f + i * 0.33f, tx1 = 0.34f + i * 0.33f, ty0 = 0.88f, ty1 = 0.98f;
                if (TabArt != null)
                {
                    tabParent = Ui.Fit(term, "TermTabArea" + i, tx0, ty0, tx1, ty1, TabArt[0].rect.width / TabArt[0].rect.height);
                    tx0 = ty0 = 0; tx1 = ty1 = 1;
                }
                var tab = Ui.Button(tabParent, "TermTab" + i, tx0, ty0, tx1, ty1, termNames[i], Ui.Terminal * 2.2f, Ui.TermText, 22, () => { if (TalkBlocked()) return; _termTab = k; RebuildTerminal(); Play(_tick); });
                if (TabArt != null)
                {
                    var tt = tab.GetComponentInChildren<Text>().rectTransform;
                    tt.anchorMin = new Vector2(0.06f, 0.2f); tt.anchorMax = new Vector2(0.94f, 0.8f); tt.offsetMin = tt.offsetMax = Vector2.zero;
                    Ui.Shrink(tab.GetComponentInChildren<Text>(), 10);
                }
                _termTabs.Add(tab);
            }
            Ui.Label(term, "Zone", 0.69f, 0.88f, 0.98f, 0.98f, "단말기", 20, Ui.TermText * 0.6f, TextAnchor.MiddleRight).gameObject.SetActive(ZoneNames);
            _termContent = Ui.Rect(term, "Content", 0, 0, 1, 0.87f, 8);

            // ④ 판정 버튼 (우측): 최종 처분 4종 + 검사 모드 + 다음
            var verdict = Ui.Box(root, "Verdict", 0.805f, 0, 1, 0.95f, Ui.Booth).transform;
            Ui.Label(verdict, "Zone", 0.06f, 0.955f, 0.94f, 0.995f, "최종 처분", 20, Soon).gameObject.SetActive(ZoneNames);
            // 통과·거부: 받은 금속판 그림 4상태 (기본·마우스 올림·클릭·비활성). 글자는 그림 위에 게임 글꼴로
            var passArt = Ui.ArtSet("btn_pass_normal", "btn_pass_hover", "btn_pass_pressed", "btn_pass_disabled");
            var denyArt = Ui.ArtSet("btn_deny_normal", "btn_deny_hover", "btn_deny_pressed", "btn_deny_disabled");
            if (passArt[0] != null && denyArt[0] != null)
            {
                float a = passArt[0].rect.width / passArt[0].rect.height;
                _passBtn = Ui.SpriteButton(Ui.Fit(verdict, "PassArea", 0.04f, 0.81f, 0.96f, 0.95f, a), "Pass", 0, 0, 1, 1, "통과", passArt, Color.white, 44, () => Decide(Verdict.Pass));
                _denyBtn = Ui.SpriteButton(Ui.Fit(verdict, "DenyArea", 0.04f, 0.66f, 0.96f, 0.8f, a), "Deny", 0, 0, 1, 1, "거부", denyArt, Color.white, 44, () => Decide(Verdict.Deny));
                foreach (var b in new[] { _passBtn, _denyBtn }) b.GetComponentInChildren<Text>().gameObject.AddComponent<Shadow>().effectColor = new Color(0f, 0f, 0f, 0.7f);
            }
            else
            {
                _passBtn = Ui.Button(verdict, "Pass", 0.06f, 0.81f, 0.94f, 0.95f, "통과", Ui.PassGreen, Color.white, 40, () => Decide(Verdict.Pass));
                _denyBtn = Ui.Button(verdict, "Deny", 0.06f, 0.66f, 0.94f, 0.8f, "거부", Ui.DenyRed, Color.white, 40, () => Decide(Verdict.Deny));
            }
            // 순서 (위→아래): 통과·거부·제거·신고 (메인 기획 소감 261123)
            // 제거: 1일차부터 (얼굴에 이상한 부분 → 제거, 1주차 스토리 261122). 신고: 5일차부터 보임 (그 전엔 숨김, StartDay)
            _killBtn = Ui.Button(verdict, "Kill", 0.06f, 0.54f, 0.94f, 0.65f, "제거", new Color(0.35f, 0.05f, 0.05f), Color.white, 36, () => Decide(Verdict.Kill));
            // 신고: 5일차 신고 버튼 활성화 (문서위조는 범죄, 1주차 스토리 261122). 신고 버튼 그림은 아직 없음 → 다른 판정 버튼과 같은 글자 버튼 (색은 가정)
            _reportBtn = Ui.Button(verdict, "Report", 0.06f, 0.42f, 0.94f, 0.53f, "신고", new Color(0.62f, 0.4f, 0.08f), Color.white, 36, () => Decide(Verdict.Report));
            // 신고·제거 버튼 그림 (20·21번, C123): 같은 자리에 그림 비율대로. 상태 그림이 1종이라 올림·클릭·비활성은 덮개 색 변화 (ArtButton)
            // 자물쇠: 잠긴 때만 보임 (C125, SetVerdictButtons)
            _killLock = ArtButton(_killBtn, KillArt, LockCoverArt(1168));
            _reportLock = ArtButton(_reportBtn, ReportArt, LockCoverArt(52));
            _reportBtn.gameObject.SetActive(false);
            // 검사 모드: 끔/켬 × 기본·마우스 올림·클릭 그림. 글자는 그림 가운데 회색 글줄 칸에
            _inspectArtOff = Ui.ArtSet("inspect_off_normal", "inspect_off_hover", "inspect_off_pressed");
            _inspectArtOn = Ui.ArtSet("inspect_on_normal", "inspect_on_hover", "inspect_on_pressed");
            if (_inspectArtOff[0] == null || _inspectArtOn[0] == null) _inspectArtOff = _inspectArtOn = null;
            if (_inspectArtOn != null)
            {
                var area = Ui.Fit(verdict, "InspectArea", 0.04f, 0.225f, 0.96f, 0.365f, _inspectArtOff[0].rect.width / _inspectArtOff[0].rect.height);
                _inspectBtn = Ui.SpriteButton(area, "Inspect", 0, 0, 1, 1, "", _inspectArtOff, Ui.Ink, 20, ToggleInspect);
                // 버튼 위 글자 없음 (메인 기획 요청 261123, C059). 켬·끔은 그림(불빛)으로만 구분
                DestroyImmediate(_inspectBtn.GetComponentInChildren<Text>().gameObject);
                _inspectBtnText = null;
                Ui.Label(verdict, "InspectKey", 0.06f, 0.19f, 0.94f, 0.225f, "[Space] 키로 켜고 끄기", 18, Soon, TextAnchor.MiddleCenter);
            }
            else
            {
                _inspectBtn = Ui.Button(verdict, "Inspect", 0.06f, 0.22f, 0.94f, 0.36f, "", new Color(0.55f, 0.45f, 0.1f), Color.white, 24, ToggleInspect);
                _inspectBtnText = _inspectBtn.GetComponentInChildren<Text>();
            }
            // 다음 방문자 그림 (23번, C128): 세로 3칸을 기본·올림·클릭으로 잘라 씀. 그림에 ▶가 있어 글자는 "다음 방문자 [Enter]"만, ▶ 왼쪽 칸에
            var nextArt = Ui.ArtParts(ReceivedArt.Name("btn_next", ReceivedArt.NextBtn), ReceivedArt.NextStates);
            if (nextArt != null)
            {
                var nfit = Ui.Fit(verdict, "NextArea", 0.04f, 0.03f, 0.96f, 0.18f, nextArt[0].rect.width / nextArt[0].rect.height);
                _nextBtn = Ui.SpriteButton(nfit, "Next", 0, 0, 1, 1, "다음 방문자 [Enter]", new[] { nextArt[0], nextArt[1], nextArt[2], nextArt[0] }, Ui.Light, 26, Next);
                var nt = _nextBtn.GetComponentInChildren<Text>();
                // 안쪽 칸 x 150~1430 중 ▶(x 1445~) 왼쪽, 세로는 안쪽 칸 (원본 칸 1584×262 기준)
                nt.rectTransform.anchorMin = new Vector2(0.09f, 0.22f); nt.rectTransform.anchorMax = new Vector2(0.84f, 0.78f);
                nt.rectTransform.offsetMin = nt.rectTransform.offsetMax = Vector2.zero;
                Ui.Shrink(nt, 10);
            }
            else
                _nextBtn = Ui.Button(verdict, "Next", 0.06f, 0.03f, 0.94f, 0.18f, "다음 방문자 [Enter] ▶", new Color(0.25f, 0.35f, 0.55f), Color.white, 28, Next);
            SetInspect(false);
        }

        // 검역 소견서를 보는 날인지 (규칙에 검역 항목이 켜진 날부터 칸이 생김)
        bool CertDay => Day.HasCert;
        // 입성 사유서를 보는 날인지 (3일차~, 1주차 스토리 261122)
        bool PermitDay => Day.HasPermit;
        static bool IsDocSrc(Source s) => s == Source.TravelPass || s == Source.Quarantine || s == Source.EntryPermit || s == Source.QuarantineDetail;
        bool Missing(Doc d) => d switch { Doc.Pass => V.PassMissing, Doc.Cert => V.Cert == null, Doc.Detail => V.Detail == null, _ => V.Permit == null };

        // 작은 서류 칸을 만들고 위에서 아래로 내려보냄. 방문자가 낸 서류만 칸이 생김 (안 낸 서류는 없는 것으로 처리).
        void BuildSmallDocs()
        {
            if (_dropCo != null) StopCoroutine(_dropCo);
            Ui.Clear(_tray);
            _smallDocs.Clear();
            _docKinds.Clear();
            if (!Missing(Doc.Pass)) _docKinds.Add(Doc.Pass);
            if (CertDay && !Missing(Doc.Cert)) _docKinds.Add(Doc.Cert);
            if (PermitDay && !Missing(Doc.Permit)) _docKinds.Add(Doc.Permit);
            if (Day.HasDetail && !Missing(Doc.Detail)) _docKinds.Add(Doc.Detail); // 10일차~ 서울지역 외 사람 (C146)
            for (int i = 0; i < _docKinds.Count; i++) _smallDocs.Add(MakeSmallDoc(i, _docKinds[i]));
            _dropCo = StartCoroutine(DropDocs(new List<RectTransform>(_smallDocs)));
            BuildTools();
        }

        // ───────────── 도구: 온도계 (7일차~) · 청진기 (10일차~) — 2주차 원문 261130, C146 ─────────────
        // 서류 검토 칸 왼쪽 아래 (통행증 카드 밑 빈 자리). 누르면 그 방문자를 다시 재고 결과를 도구 위 · 안내 줄 · 대화 로그에 띄움.
        // 결과는 방문자마다 정해짐 (Week2Temp). 그림이 없어 단색 사각형 + 글자 (그림 파일 자리: UI/tool_thermometer · UI/tool_stethoscope)
        Text _thermoText, _stethoText;
        Button _thermoBtn, _stethoBtn;

        void BuildTools()
        {
            _thermoBtn = _stethoBtn = null;
            _thermoText = _stethoText = null;
            // C153: 버튼을 넓히고(폭 0.2 → 0.23, 높이 0.25 → 0.28) 제목을 두 줄(도구 이름 / 클릭 안내)로 → 제목 16px → 20px 이상.
            //   오른쪽 끝 0.49 (작은 서류 칸 x 0.52~ 와 안 겹침), 위 끝 0.29 (통행증 카드 칸 y 0.3~ 와 안 겹침)
            if (Day.Thermometer) _thermoBtn = MakeTool("ToolThermo", 0.02f, "tool_thermometer", "온도계", new Color(0.55f, 0.18f, 0.16f), UseThermometer, out _thermoText);
            if (Day.Stethoscope) _stethoBtn = MakeTool("ToolStetho", 0.26f, "tool_stethoscope", "청진기", new Color(0.18f, 0.32f, 0.5f), UseStethoscope, out _stethoText);
            ShowTools();
        }

        // C156: 확대한 서류 그림의 테두리 바깥(투명한 곳)으로 아래 온도계 · 청진기 버튼 · 작은 서류가 비침 → 서류를 연 동안 숨기고 닫으면 다시 보임
        void ShowTools()
        {
            bool on = !DocOpen;
            if (_tray != null) _tray.gameObject.SetActive(on);
            if (_thermoBtn != null) _thermoBtn.gameObject.SetActive(on);
            if (_stethoBtn != null) _stethoBtn.gameObject.SetActive(on);
        }

        Button MakeTool(string name, float x0, string art, string title, Color bg, Action use, out Text result)
        {
            var b = Ui.Button(_tray, name, x0, 0.01f, x0 + 0.23f, 0.29f, "", bg, Color.white, 18, () => use());
            var pic = Ui.Art(art);
            if (pic != null) { b.image.sprite = pic; b.image.color = Color.white; b.image.preserveAspect = true; }
            Destroy(b.GetComponentInChildren<Text>().gameObject);
            Ui.Shrink(Ui.Label(b.transform, "Title", 0.03f, 0.48f, 0.97f, 0.98f, title + "\n(클릭: 다시 검사)", 24, Color.white, TextAnchor.MiddleCenter), 9).lineSpacing = 0.85f;
            result = Ui.Shrink(Ui.Label(b.transform, "Result", 0.03f, 0.03f, 0.97f, 0.48f, "", 24, Ui.Pick, TextAnchor.MiddleCenter), 9);
            foreach (var t in b.GetComponentsInChildren<Text>()) t.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.8f);
            return b;
        }

        bool ToolBlocked() => _overlay != null || TalkBlocked() || _decided || IsStory(V);

        // 온도계: 다시 잰 체온. 정상(36~37)이면 "정상", 소견서 체온과 같으면 "그대로"
        public string ThermometerResult()
        {
            int t = V.BodyTempX10;
            string tag = Rules.TempNormal(t) ? "정상" : V.Cert != null && V.Cert.TempX10 == t ? "그대로" : "비정상";
            return $"{Fmt.Temp(t)} ({tag})";
        }

        // 청진기: 폐잡음이 애매한 사람은 정해진 결과 (정상 / 그대로), 나머지는 정상
        public string StethoscopeResult() =>
            V.Detail != null && V.Detail.Lung == Week2Temp.LungAmbiguous && !V.LungRecheckNormal ? "폐잡음 그대로" : "정상";

        void UseThermometer() => UseTool("온도계로 다시 잰 체온", ThermometerResult(), _thermoText);
        void UseStethoscope() => UseTool("청진기로 다시 들은 폐 소리", StethoscopeResult(), _stethoText);

        void UseTool(string what, string result, Text label)
        {
            if (ToolBlocked()) return;
            if (label != null) label.text = result;
            _inspectLine.text = $"{what}: {result}";
            _inspectLine.color = Ui.Pick;
            LineKind(0);
            AddBubble(true, "플레이어", $"({what}) {result}");
            Play(_tick);
        }

        RectTransform MakeSmallDoc(int i, Doc kind)
        {
            int k = i;
            var passArt = Ui.Art("pass_card");
            if (kind == Doc.Pass && passArt != null)
            {
                // 임시 통행증: 받은 카드 그림 (가로 카드). 제목은 그림 위 초록 띠 글줄 칸에
                var area = Ui.Rect(_tray, "SmallDoc0", 0.03f, 0.3f, 0.47f, 0.9f);
                var fit = Ui.Fit(area, "Card", 0, 0, 1, 1, PassAspect);
                var card = Ui.Button(fit, "Button", 0, 0, 1, 1, "", Color.white, Ui.Ink, 18, () => OpenDoc(k));
                card.image.sprite = passArt;
                Destroy(card.GetComponentInChildren<Text>().gameObject);
                // 제목: 회색 글줄 칸 안 (PassTitle). 칸이 작아 글자 크기를 칸에 맞춰 줄임 (C059)
                Ui.Shrink(Ui.Label(card.transform, "Title", PassTitle.x, PassTitle.y, PassTitle.z, PassTitle.w, DocName(Doc.Pass), 14, Ui.Ink, TextAnchor.MiddleCenter), 8);
                // "클릭": 카드 아래 물결선 밑 빈 띠 가운데 (모서리 장식 피함)
                Ui.Shrink(Ui.Label(card.transform, "Hint", 0.1f, 0.04f, 0.9f, 0.15f, "클릭", 16, Ui.Ink * 2.2f, TextAnchor.MiddleCenter), 8);
                AddDocDrag(card.gameObject, area, kind);
                return area;
            }
            // 통행증 칸은 왼쪽 큰 자리, 나머지 서류는 오른쪽에 나란히 (3장이면 폭을 줄임)
            float w = passArt != null && i > 0 ? (_docKinds.Count > 3 ? 0.145f : _docKinds.Count > 2 ? 0.2f : 0.22f) : 0.22f;
            float gap = _docKinds.Count > 3 ? 0.16f : _docKinds.Count > 2 ? 0.235f : 0.27f; // 4장 (10일차 정밀 검역 소견서, C146)
            float x0 = i == 0 ? (passArt != null ? 0.14f : 0.05f) : passArt != null ? 0.52f + (i - 1) * gap : 0.05f + i * 0.27f;
            var certArt = CertArt;
            if (kind == Doc.Cert && certArt != null)
            {
                // 검역 소견서 그림 (12번, C128): 같은 자리 안에 그림 비율대로 (가로 그림이라 자리 폭에 맞춰 작아짐). 제목은 그림의 제목 칸, 도장은 그림에 그려져 있음
                var area = Ui.Rect(_tray, "SmallDoc" + i, x0, 0.08f, x0 + w, 0.86f);
                var fit = Ui.Fit(area, "Card", 0, 0, 1, 1, CertR.width / (float)CertR.height);
                var card = Ui.Button(fit, "Button", 0, 0, 1, 1, "", Color.white, Ui.Ink, 18, () => OpenDoc(k));
                card.image.sprite = certArt;
                Destroy(card.GetComponentInChildren<Text>().gameObject);
                var tb = CertBox(135, 183, 970, 279);
                Ui.Shrink(Ui.Label(card.transform, "Title", tb.x, tb.y, tb.z, tb.w, DocName(Doc.Cert), 14, Ui.Light, TextAnchor.MiddleCenter), 6);
                var hb = CertBox(140, 760, 720, 855);
                Ui.Shrink(Ui.Label(card.transform, "Hint", hb.x, hb.y, hb.z, hb.w, "클릭", 14, Ui.Ink * 2.2f, TextAnchor.MiddleLeft), 6);
                AddDocDrag(card.gameObject, area, kind);
                return area;
            }
            var b = Ui.Button(_tray, "SmallDoc" + i, x0, 0.08f, x0 + w, 0.86f, "", Ui.Paper, Ui.Ink, 18, () => OpenDoc(k));
            var t = b.transform;
            Ui.Shrink(Ui.Label(t, "Title", 0.06f, 0.8f, 0.94f, 0.97f, DocName(kind), 20, Ui.Ink, TextAnchor.MiddleCenter), 9);
            var line = Ui.Solid(Ui.Paper * 0.75f);
            if (kind == Doc.Pass) // 통행증: 사진 자리 + 글줄 + 도장
            {
                Ui.Box(t, "Photo", 0.1f, 0.5f, 0.42f, 0.76f, line);
                for (int r = 0; r < 4; r++) Ui.Box(t, "Line" + r, 0.48f, 0.72f - r * 0.065f, 0.9f, 0.745f - r * 0.065f, line);
                for (int r = 0; r < 2; r++) Ui.Box(t, "Line" + (r + 4), 0.1f, 0.4f - r * 0.065f, 0.9f, 0.425f - r * 0.065f, line);
            }
            else if (kind == Doc.Cert) // 검역 소견서: 글줄 + 검사 칸 3개
            {
                for (int r = 0; r < 3; r++) Ui.Box(t, "Line" + r, 0.1f, 0.72f - r * 0.065f, 0.9f, 0.745f - r * 0.065f, line);
                for (int r = 0; r < 3; r++) Ui.Box(t, "Box" + r, 0.1f, 0.42f - r * 0.1f, 0.9f, 0.5f - r * 0.1f, line);
            }
            else // 입성 사유서: 글줄 3개 (이름 · 사유 · 목적지)
            {
                for (int r = 0; r < 3; r++) Ui.Box(t, "Line" + r, 0.1f, 0.68f - r * 0.12f, 0.9f, 0.72f - r * 0.12f, line);
            }
            // 도장 그림: 도장이 없는 위조 서류(5일차~)면 안 그림
            string stampText = kind == Doc.Pass ? V.Pass.Stamp : kind == Doc.Cert ? V.Cert?.Stamp : kind == Doc.Detail ? V.Detail?.Stamp : null;
            if (kind != Doc.Permit && !string.IsNullOrEmpty(stampText)) Ui.Circle(t, "Stamp", 0.56f, 0.05f, 0.9f, 0.2f, new Color(0.7f, 0.12f, 0.1f, 0.75f));
            Ui.Label(t, "Hint", 0.04f, 0.02f, 0.55f, 0.2f, "클릭", 16, Ui.Ink * 2.2f, TextAnchor.MiddleLeft);
            AddDocDrag(b.gameObject, b.image.rectTransform, kind);
            return b.image.rectTransform;
        }

        // 서류 끌어 옮기기 (4차 회의 261124 안건 2 "서류 드래그 이동 채택", C114): 누른 채 끌면 서류 검토 칸 안에서 옮겨지고 놓은 자리에 남음.
        //   짧게 누르면 지금처럼 확대. 내려오는 중 · 스토리 대사 중 · 겹친 창(정산 등) · 서류 확대 중에는 안 끌림. 새 방문자가 오면 칸을 새로 만들어 다시 위에서 내려옴
        // 집은 모습: 끄는 동안 GrabScale배 확대 (지금 서류 그림 그대로). 집기 그림 파일이 UI 폴더에 있으면 그 그림으로 바뀜
        //   이름 (Art/UI/Resources/UI): doc_grab_pass · doc_grab_cert · doc_grab_permit (서류별), 없으면 doc_grab (모든 서류 공통). 확대 배율은 가정
        const float GrabScale = 1.15f;
        static string GrabKey(Doc d) => d switch { Doc.Pass => "pass", Doc.Cert => "cert", Doc.Detail => "detail", _ => "permit" };

        void AddDocDrag(GameObject handle, RectTransform target, Doc kind)
        {
            var d = handle.AddComponent<DragMove>();
            d.Target = target;
            d.GrabScale = GrabScale;
            d.GrabArt = new[] { "doc_grab_" + GrabKey(kind), "doc_grab" };
            d.CanDrag = () => _dropCo == null && _overlay == null && !DocOpen && !TalkBlocked();
            d.Dropped = () => Play(_tick);
        }

        IEnumerator DropDocs(List<RectTransform> docs)
        {
            foreach (var d in docs) d.anchoredPosition = new Vector2(0, DropFrom);
            float total = DropTime + DropStagger * Mathf.Max(0, docs.Count - 1), t = 0f;
            while (t < total)
            {
                t += Time.deltaTime;
                for (int i = 0; i < docs.Count; i++)
                {
                    float k = Mathf.Clamp01((t - i * DropStagger) / DropTime);
                    float e = 1f - Mathf.Pow(1f - k, 3f); // 빠르게 떨어지다 책상에서 멈춤
                    docs[i].anchoredPosition = new Vector2(0, Mathf.Lerp(DropFrom, 0f, e));
                }
                yield return null;
            }
            foreach (var d in docs) d.anchoredPosition = Vector2.zero;
            Play(_tick);
            _dropCo = null;
        }

        // 작은 서류 클릭 → 서류 검토 영역 가득 확대 (작은 서류 자리에서 커지는 움직임)
        void OpenDoc(int i)
        {
            if (_overlay != null || TalkBlocked() || i < 0 || i >= _smallDocs.Count) return;
            _tab = i;
            _docView.gameObject.SetActive(true);
            ShowTools();
            RebuildDoc();
            if (_zoomCo != null) StopCoroutine(_zoomCo);
            RestoreDocHome();
            _zoomCo = StartCoroutine(ZoomFrom(_smallDocs[i]));
            Play(_tick);
        }

        // 확대된 서류 다시 클릭: 작은 서류 자리로 줄어드는 움직임 뒤 닫힘 (커질 때의 반대)
        void ShrinkDoc()
        {
            if (_overlay != null || _talking || !DocOpen || _docHome.HasValue) return;
            if (_tab < 0 || _tab >= _smallDocs.Count) { CloseDoc(); Play(_tick); return; }
            if (_zoomCo != null) StopCoroutine(_zoomCo);
            _zoomCo = StartCoroutine(ShrinkTo(_smallDocs[_tab]));
            Play(_tick);
        }

        IEnumerator ShrinkTo(RectTransform small)
        {
            Vector3 home = _docView.localPosition;
            _docHome = home;
            Vector3 to = _desk.InverseTransformPoint(small.TransformPoint(small.rect.center));
            Vector3 s1 = new(small.rect.width / Mathf.Max(1f, _docView.rect.width), small.rect.height / Mathf.Max(1f, _docView.rect.height), 1f);
            Vector3 s0 = _docView.localScale;
            float t = 0f;
            while (t < ZoomTime)
            {
                t += Time.deltaTime;
                float e = Mathf.Pow(Mathf.Clamp01(t / ZoomTime), 2f);
                _docView.localPosition = Vector3.Lerp(home, to, e);
                _docView.localScale = Vector3.Lerp(s0, s1, e);
                yield return null;
            }
            _zoomCo = null;
            CloseDoc();
        }

        void RestoreDocHome()
        {
            if (!_docHome.HasValue || _docView == null) return;
            _docView.localPosition = _docHome.Value;
            _docView.localScale = Vector3.one;
            _docHome = null;
        }

        void CloseDoc()
        {
            if (_zoomCo != null) { StopCoroutine(_zoomCo); _zoomCo = null; }
            RestoreDocHome();
            _tab = -1;
            if (_pickA != null && IsDocSrc(_pickA.Src)) SetInspect(_inspect);
            if (_docView != null)
            {
                _docView.localScale = Vector3.one;
                _docView.gameObject.SetActive(false);
            }
            ShowTools();
            RebuildDoc();
        }

        IEnumerator ZoomFrom(RectTransform small)
        {
            Vector3 home = _docView.localPosition;
            _docHome = home;
            Vector3 from = _desk.InverseTransformPoint(small.TransformPoint(small.rect.center));
            Vector3 s0 = new(small.rect.width / Mathf.Max(1f, _docView.rect.width), small.rect.height / Mathf.Max(1f, _docView.rect.height), 1f);
            float t = 0f;
            while (t < ZoomTime)
            {
                t += Time.deltaTime;
                float e = 1f - Mathf.Pow(1f - Mathf.Clamp01(t / ZoomTime), 2f);
                _docView.localPosition = Vector3.Lerp(from, home, e);
                _docView.localScale = Vector3.Lerp(s0, Vector3.one, e);
                yield return null;
            }
            _docView.localPosition = home;
            _docView.localScale = Vector3.one;
            _docHome = null;
            _zoomCo = null;
        }

        // 생년월일 칸 글: "yyyy.MM.dd (N세)". 나이는 Portraits.Age (2050 − 출생 연도) 하나만 씀 — 통행증·DB 같은 글 (C082)
        static string BirthWithAge(DateTime d) => $"{Fmt.Date(d)} ({Portraits.Age(d)}세)";

        // 임시통행증 글줄 (Day.PassFields). 생년월일(나이) 칸은 모든 일차, 범죄기록 칸은 2일차~ (C060)
        (Field f, string v)[] PassRows(TravelPass p) => Day.PassFields.Select(f => (f, f switch
        {
            Field.BirthDate => BirthWithAge(p.BirthDate),
            Field.CriminalRecord => p.CriminalRecord ?? "없음",
            Field.IssueDate => Fmt.Date(p.IssueDate),
            Field.Name => p.Name,
            Field.ResidentId => p.ResidentId,
            Field.Address => p.Address,
            _ => "",
        })).ToArray();

        void RebuildDoc()
        {
            _cells.RemoveAll(c => IsDocSrc(c.Src));
            Ui.Clear(_docContent);
            if (_tab < 0 || _tab >= _docKinds.Count) return;
            var t = _docContent.transform;
            var kind = _docKinds[_tab];
            var passArt = Ui.Art("pass_card");
            bool passCard = kind == Doc.Pass && passArt != null;
            _docView.GetComponent<Image>().color = passCard ? Color.clear : Ui.Paper;
            if (passCard)
            {
                // 임시 통행증 카드 그림 위에 칸을 그림 기준 비율로 얹음 (사진 점선 칸 · 글줄 5칸 · 도장 자리)
                var p = V.Pass;
                var card = Ui.Fit(t, "Card", 0, 0, 1, 0.9f, PassAspect);
                Ui.Picture(card, "Art", 0, 0, 1, 1, passArt);
                Ui.Shrink(Ui.Label(card, "Title", PassTitle.x, PassTitle.y, PassTitle.z, PassTitle.w, "임시 통행증 — 1차 선별소 발급", 22, Ui.Ink, TextAnchor.MiddleCenter), 12);
                var photo = MakeCell(card, 0.083f, 0.219f, 0.379f, 0.754f, Source.TravelPass, Field.Photo, null, new Color(1f, 1f, 1f, 0f), Ui.Ink, out _);
                FaceView.Draw(Ui.Rect(photo.Bg.transform, "Face", 0, 0, 1, 1, 9), p.Photo, new Color(0.8f, 0.8f, 0.78f));
                AddFrame(photo, PhotoFrameArt); // 사진 칸 점선 틀 (24번, C123)
                // 글줄 칸 (원본 1536×1024, 테두리 포함): x 636~1414, y 251~313 · 339~402 · 430~491 · 517~580 · 610~672.
                // 항목 칸 그림을 그림의 글줄 칸과 같은 크기로 겹침 (전에는 칸보다 커서 테두리가 어긋나 보임, C059)
                // 6번째 줄(2일차~ 범죄기록 + 생년월일, C060)은 5번째 줄 아래 같은 간격 700~762에 항목 칸 그림으로 그림
                float[,] rowY = { { 251, 313 }, { 339, 402 }, { 430, 491 }, { 517, 580 }, { 610, 672 }, { 700, 762 } };
                var rows = PassRows(p);
                for (int r = 0; r < rows.Length; r++)
                    MakeCell(card, 636f / 1536f, 1f - rowY[r, 1] / 1024f, 1414f / 1536f, 1f - rowY[r, 0] / 1024f, Source.TravelPass, rows[r].f, rows[r].v, Ui.Paper, Ui.Ink, out _, DocCellArt);
                // 도장 자리 (그림 오른쪽 아래): 도장 글자는 코드로 씀 (위조 도장 판정에 글자가 필요). 6줄이면 6번째 줄 아래로 내림
                bool six = rows.Length > 5;
                var stamp = MakeCell(card, six ? 0.73f : 0.72f, six ? 0.035f : 0.08f, six ? 0.92f : 0.93f, six ? 0.245f : 0.34f, Source.TravelPass, Field.Stamp, p.Stamp, new Color(1f, 1f, 1f, 0f), new Color(0.7f, 0.12f, 0.1f), out var stv);
                var ring = Ui.Circle(stamp.Bg.transform, "Ring", 0.12f, 0.02f, 0.88f, 0.98f, new Color(0.7f, 0.12f, 0.1f, 0.16f));
                ring.enabled = !string.IsNullOrEmpty(p.Stamp); // 도장 없음(위조)이면 테두리도 없음
                ring.raycastTarget = false;
                ring.transform.SetAsFirstSibling();
                Destroy(stamp.Bg.transform.Find("Name").gameObject);
                var sr = stv.rectTransform;
                sr.anchorMin = new Vector2(0.14f, 0.1f); sr.anchorMax = new Vector2(0.86f, 0.9f);
                stv.alignment = TextAnchor.MiddleCenter;
                stv.fontSize = 24; Ui.Shrink(stv, 12);
            }
            else if (kind == Doc.Pass)
            {
                var p = V.Pass;
                Ui.Label(t, "Title", 0.03f, 0.88f, 0.97f, 0.99f, "임시 통행증 — 1차 선별소 발급", 24, Ui.Ink);
                var photo = MakeCell(t, 0.03f, 0.4f, 0.24f, 0.86f, Source.TravelPass, Field.Photo, null, Ui.Solid(Ui.Paper * 0.9f), Ui.Ink, out _);
                FaceView.Draw(Ui.Rect(photo.Bg.transform, "Face", 0, 0, 1, 1, 4), p.Photo, new Color(0.8f, 0.8f, 0.78f));
                var rows = PassRows(p);
                for (int r = 0; r < 4; r++) DocRow(t, 0.27f, 0.86f - r * 0.12f, Source.TravelPass, rows[r].f, rows[r].v);
                for (int r = 4; r < rows.Length; r++) DocRow(t, 0.03f, 0.36f - (r - 4) * 0.12f, Source.TravelPass, rows[r].f, rows[r].v);
                bool six = rows.Length > 5;
                MakeCell(t, 0.03f, six ? 0.01f : 0.04f, 0.6f, six ? 0.12f : 0.22f, Source.TravelPass, Field.Stamp, p.Stamp, Ui.Solid(Ui.Paper * 0.95f), new Color(0.7f, 0.12f, 0.1f), out var st);
                st.fontSize = 28;
            }
            else if (kind == Doc.Permit)
            {
                // 입성 사유서 (이름 · 사유 · 목적지). 목적지는 방문자가 말한 목적지와 대조 (대화 로그)
                var e = V.Permit;
                Ui.Label(t, "Title", 0.03f, 0.88f, 0.97f, 0.99f, "입성 사유서", 24, Ui.Ink);
                DocRowW(t, 0.03f, 0.80f, 0.97f, Source.EntryPermit, Field.Name, e.Name);
                DocRowW(t, 0.03f, 0.64f, 0.97f, Source.EntryPermit, Field.Reason, e.Reason);
                DocRowW(t, 0.03f, 0.48f, 0.97f, Source.EntryPermit, Field.Destination, e.Destination);
            }
            else if (kind == Doc.Detail)
            {
                // 정밀 검역 소견서 (10일차~ 서울지역 외 사람, 2주차 원문 261130): 이름 · 검사날짜 · 채혈 · 폐활량 · 도장.
                // 그림이 없어 종이 색 + 글줄 칸 (그림 파일 자리: UI/doc_detail_cert). 채혈 · 폐활량 값은 Week2Temp 임시값
                var d = V.Detail;
                var detailArt = Ui.Art("doc_detail_cert");
                if (detailArt != null) Ui.Picture(t, "Art", 0, 0, 1, 1, detailArt).raycastTarget = false;
                Ui.Label(t, "Title", 0.03f, 0.88f, 0.75f, 0.99f, "정밀 검역 소견서", 24, Ui.Ink);
                DocRowW(t, 0.03f, 0.86f, 0.97f, Source.QuarantineDetail, Field.Name, d.Name);
                DocRowW(t, 0.03f, 0.73f, 0.97f, Source.QuarantineDetail, Field.TestDate, Fmt.Date(d.TestDate));
                DocRowW(t, 0.03f, 0.60f, 0.97f, Source.QuarantineDetail, Field.Blood, d.Blood);
                DocRowW(t, 0.03f, 0.47f, 0.97f, Source.QuarantineDetail, Field.Lung, d.Lung);
                MakeCell(t, 0.03f, 0.16f, 0.54f, 0.34f, Source.QuarantineDetail, Field.Stamp, d.Stamp ?? "", Ui.Solid(Ui.Paper * 0.95f), new Color(0.7f, 0.12f, 0.1f), out var dst);
                dst.fontSize = 26;
                Ui.Shrink(Ui.Label(t, "Hint", 0.56f, 0.01f, 0.97f, 0.34f, $"오늘 {Fmt.Date(Day.Today)}\n검사날짜가 오늘이어야 유효\n폐잡음이 애매하면 청진기로 다시 검사", 18, Ui.Ink * 1.6f), 10);
            }
            else if (CertArt != null)
            {
                // 검역 소견서 그림 (12번, C128) 위에 칸을 그림 자리대로 얹음 (원본 1536×1024 px 기준):
                //   제목 칸 x 135~970 · y 183~279 / 글줄 3개 (회색 이름 칸 x 135~302 + 밑줄 x 325~970) y 320~380 · 426~486 · 533~593
                //   오른쪽 잠금 칸 3개 x 1037~1418 · y 197~392 · 422~620 · 648~848 (간이·정밀·심층) / 도장 원 x 737~965 · y 620~845
                var c = V.Cert;
                _docView.GetComponent<Image>().color = Color.clear;
                var card = Ui.Fit(t, "Card", 0, 0, 1, 0.9f, CertR.width / (float)CertR.height);
                Ui.Picture(card, "Art", 0, 0, 1, 1, CertArt);
                var tb = CertBox(135, 183, 970, 279);
                Ui.Shrink(Ui.Label(card, "Title", tb.x, tb.y, tb.z, tb.w, "검역 소견서", 28, Ui.Light, TextAnchor.MiddleCenter), 12);
                string[] levels = { "간이: 혈압 · 맥박 · 체온", "정밀: 채혈(색·점도) · 폐활량(폐 잡음)", "심층: 간이 PCR · 흉부 X-ray" };
                float[,] lockY = { { 197, 392 }, { 422, 620 }, { 648, 848 } };
                for (int i = 0; i < levels.Length; i++)
                {
                    bool vit = i == 0 && Day.HasVitals;
                    // C153: 6일차~ 간이 칸은 값이 열린 칸 → 자물쇠 그림과 회색 글줄 표시를 같은 칸의 어두운 바탕 조각으로 덮고,
                    //   칸 안쪽 전체(x 1052~1414)에 라벨 한 줄 + 값 두 줄 (라벨 10px · 값 15px → 키움. 라벨은 칸 폭 한계)
                    var lb = vit ? CertBox(1052, lockY[i, 0] + 8, 1414, lockY[i, 1] - 6) : CertBox(1190, lockY[i, 0] + 20, 1405, lockY[i, 1] - 20);
                    var box = Ui.Rect(card, "Level" + i, lb.x, lb.y, lb.z, lb.w);
                    float split = vit ? 0.64f : 0.45f;
                    if (vit)
                    {
                        var plain = Ui.ArtPart(ReceivedArt.Name("cert", ReceivedArt.Cert), 1208, 226, 164, 28);
                        var pb = CertBox(1050, lockY[i, 0] + 18, 1400, lockY[i, 1] - 18);
                        if (plain != null) Ui.Picture(card, "LockCover", pb.x, pb.y, pb.z, pb.w, plain);
                        box.SetAsLastSibling(); // 글자는 덮개 위
                    }
                    var nameText = Ui.Shrink(Ui.Label(box, "Name", 0, split, 1, 0.98f, vit ? "간이: 혈압·맥박·체온" : levels[i], vit ? 24 : 16, Ui.Light, TextAnchor.MiddleLeft), 8);
                    string soon = vit ? $"맥박 {c.Pulse}\n혈압 {c.BloodPressure}" : CertLevelText(i, c);
                    var soonText = Ui.Shrink(Ui.Label(box, "Soon", 0, 0.02f, 1, split, soon, vit ? 26 : 16, vit ? Ui.Light : Ui.Light * 0.8f, TextAnchor.MiddleLeft), vit ? 12 : 8);
                    if (vit) { nameText.color = Color.white; soonText.lineSpacing = 0.85f; }
                }
                // 6일차~ 세 번째 줄 = 체온 (2주차 원문 "체온확인"). 1~5일차는 검사 결과 그대로
                (Field f, string v)[] rows = { (Field.Name, c.Name), (Field.TestDate, Fmt.Date(c.TestDate)), Day.HasVitals ? (Field.Temp, Fmt.Temp(c.TempX10)) : (Field.TestResult, c.Result) };
                float[] rowY0 = { 320, 426, 533 };
                for (int i = 0; i < rows.Length; i++)
                {
                    var rb = CertBox(135, rowY0[i], 970, rowY0[i] + 60);
                    var cell = MakeCell(card, rb.x, rb.y, rb.z, rb.w, Source.Quarantine, rows[i].f, rows[i].v, new Color(1f, 1f, 1f, 0f), Ui.Ink, out _);
                    // 이름 글자는 회색 이름 칸(x 135~302), 값은 밑줄 위(x 325~970)
                    var nr = cell.Bg.transform.Find("Name").GetComponent<Text>();
                    nr.rectTransform.anchorMin = new Vector2(0f, 3f / 60f); nr.rectTransform.anchorMax = new Vector2(167f / 835f, 50f / 60f);
                    nr.rectTransform.offsetMin = nr.rectTransform.offsetMax = Vector2.zero;
                    nr.color = Ui.Light; nr.alignment = TextAnchor.MiddleCenter;
                    var vr = cell.Bg.transform.Find("Value").GetComponent<RectTransform>();
                    vr.anchorMin = new Vector2(195f / 835f, 0f); vr.anchorMax = Vector2.one;
                    vr.offsetMin = vr.offsetMax = Vector2.zero;
                }
                // 도장: 그림의 도장 원 자리에 도장 글자 (위조 판정에 글자가 필요). 도장이 없는 위조면 그림의 도장을 같은 그림의 빈 종이 조각으로 덮음
                // C149: 그림 도장(빨간 원 + 가운데 십자) 위에 빨간 글자를 쓰면 겹쳐 안 읽힘 → 그림 도장은 늘 빈 종이 조각으로 덮고,
                //   그 자리에 빨간 테두리 원만 그린 뒤 원 안에 도장 글자 (임시 통행증 도장과 같은 방식). 도장 없음(위조)이면 원도 없음
                var sb = CertBox(737, 620, 965, 845);
                var blank = Ui.ArtPart(ReceivedArt.Name("cert", ReceivedArt.Cert), 440, 735, 228, 110);
                { var cv = CertBox(729, 612, 973, 853); if (blank != null) Ui.Picture(card, "StampCover", cv.x, cv.y, cv.z, cv.w, blank); }
                if (!string.IsNullOrEmpty(c.Stamp))
                {
                    Ui.Circle(card, "StampRing", sb.x, sb.y, sb.z, sb.w, new Color(0.66f, 0.16f, 0.12f, 0.9f)).raycastTarget = false;
                    float ix = (sb.z - sb.x) * 0.05f, iy = (sb.w - sb.y) * 0.05f;
                    Ui.Circle(card, "StampInner", sb.x + ix, sb.y + iy, sb.z - ix, sb.w - iy, new Color(0.69f, 0.65f, 0.55f)).raycastTarget = false;
                }
                var stampCell = MakeCell(card, sb.x, sb.y, sb.z, sb.w, Source.Quarantine, Field.Stamp, c.Stamp ?? "", new Color(1f, 1f, 1f, 0f), new Color(0.7f, 0.12f, 0.1f), out var cst);
                Destroy(stampCell.Bg.transform.Find("Name").gameObject);
                var csr = cst.rectTransform;
                csr.anchorMin = new Vector2(0.1f, 0.14f); csr.anchorMax = new Vector2(0.9f, 0.86f);
                cst.alignment = TextAnchor.MiddleCenter;
                cst.fontSize = 26; cst.resizeTextMaxSize = 26; cst.resizeTextMinSize = 12;
                cst.color = new Color(0.6f, 0.08f, 0.06f);
                var hb = CertBox(140, 725, 720, 855);
                Ui.Shrink(Ui.Label(card, "Hint", hb.x, hb.y, hb.z, hb.w, CertHint, 18, Ui.Ink * 1.6f, TextAnchor.LowerLeft), 10);
            }
            else
            {
                var c = V.Cert;
                Ui.Label(t, "Title", 0.03f, 0.88f, 0.97f, 0.99f, "검역 소견서", 24, Ui.Ink);
                // 간이 · 정밀 · 심층 검사 칸 자리 (판독 기준 미정 → 준비 중)
                string[] levels = { "간이: 혈압 · 맥박 · 체온", "정밀: 채혈(색·점도) · 폐활량(폐 잡음)", "심층: 간이 PCR · 흉부 X-ray" };
                for (int i = 0; i < levels.Length; i++)
                {
                    float y1 = 0.86f - i * 0.28f;
                    var box = Ui.Box(t, "Level" + i, 0.56f, y1 - 0.26f, 0.97f, y1, Ui.Solid(Ui.Paper * 0.88f)).transform;
                    Ui.Label(box, "Name", 0.04f, 0.45f, 0.96f, 0.98f, levels[i], 18, Ui.Ink, TextAnchor.MiddleLeft);
                    Ui.Shrink(Ui.Label(box, "Soon", 0.04f, 0.02f, 0.96f, 0.45f, CertLevelText(i, c), 18, Ui.Ink * 2.5f, TextAnchor.MiddleLeft), 9);
                }
                DocRowW(t, 0.03f, 0.86f, 0.54f, Source.Quarantine, Field.Name, c.Name);
                DocRowW(t, 0.03f, 0.73f, 0.54f, Source.Quarantine, Field.TestDate, Fmt.Date(c.TestDate));
                if (Day.HasVitals) DocRowW(t, 0.03f, 0.60f, 0.54f, Source.Quarantine, Field.Temp, Fmt.Temp(c.TempX10));
                else DocRowW(t, 0.03f, 0.60f, 0.54f, Source.Quarantine, Field.TestResult, c.Result);
                MakeCell(t, 0.03f, 0.2f, 0.54f, 0.38f, Source.Quarantine, Field.Stamp, c.Stamp, Ui.Solid(Ui.Paper * 0.95f), new Color(0.7f, 0.12f, 0.1f), out var st);
                st.fontSize = 26;
                Ui.Label(t, "Hint", 0.03f, 0.01f, 0.54f, 0.17f, CertHint, 18, Ui.Ink * 1.6f);
            }
        }

        // 검역 소견서 아래 안내: 1~5일차 "검사일 3일 이내", 6일차~ "검사날짜가 오늘" (2주차 원문 261130)
        string CertHint => Day.CertToday
            ? $"오늘 {Fmt.Date(Day.Today)}\n검사날짜가 오늘이어야 유효"
            : $"오늘 {Fmt.Date(Day.Today)}\n검사일 {Rules.QuarantineValidDays}일 이내만 유효";

        // 검역 소견서 오른쪽 칸 (간이 · 정밀 · 심층). 6일차~ 간이 칸 = 맥박 · 혈압 값 (기준 빈칸이라 판정 없음, Week2Temp).
        // 10일차~ 정밀 칸 = 별지 안내. 그 밖은 전처럼 "(준비 중)"
        string CertLevelText(int level, QuarantineCert c)
        {
            if (level == 0 && Day.HasVitals) return $"맥박 {c.Pulse} · 혈압 {c.BloodPressure}";
            if (level == 1 && Day.HasDetail) return "별지 (서울지역 외 사람)";
            return "(준비 중)";
        }

        void DocRow(Transform t, float x0, float yTop, Source src, Field f, string value) => DocRowW(t, x0, yTop, 0.97f, src, f, value);

        void DocRowW(Transform t, float x0, float yTop, float x1, Source src, Field f, string value) =>
            MakeCell(t, x0, yTop - 0.11f, x1, yTop, src, f, value, Ui.Solid(Ui.Paper * 0.95f), Ui.Ink, out _, DocCellArt);

        void RebuildTerminal()
        {
            var tabArt = TabArt;
            for (int i = 0; i < _termTabs.Count; i++)
            {
                if (tabArt != null) { _termTabs[i].image.sprite = tabArt[i == _termTab ? 0 : 1]; _termTabs[i].image.color = Color.white; }
                else _termTabs[i].image.color = i == _termTab ? Ui.Terminal * 4f : Ui.Terminal * 1.6f;
            }
            _cells.RemoveAll(c => c.Src == Source.Database);
            Ui.Clear(_termContent);
            var t = _termContent.transform;
            if (!DbDay) _termTab = 1; // 1일차: 주민등록 DB 없음
            if (_termTab == 2 && !Day.HasCrimeDb) _termTab = 0;
            if (_termTab == 1) { BuildManual(t); return; }
            if (_termTab == 2) { BuildCrimeDb(t); return; }
            var r = Record;
            var dbArt = Ui.Art(r == null ? "db_none" : "db_screen");
            if (dbArt != null)
            {
                BuildDbScreen(t, r, dbArt);
                return;
            }
            Ui.Label(t, "Search", 0.02f, 0.88f, 0.98f, 0.99f, $"이름 검색 > {(V.PassMissing ? "" : V.Pass.Name)}_", 22, Ui.TermText * 0.85f);
            if (r == null)
            {
                if (!NoSearch) Ui.Label(t, "None", 0.05f, 0.35f, 0.95f, 0.75f, "검색 결과 없음\n등록되지 않은 이름입니다.", 28, new Color(1f, 0.5f, 0.45f), TextAnchor.MiddleCenter);
            }
            else
            {
                var bg = Ui.Terminal * 2.2f;
                var photo = MakeCell(t, 0.02f, 0.36f, 0.25f, 0.86f, Source.Database, Field.Photo, null, bg, Ui.TermText, out _);
                FaceView.Draw(Ui.Rect(photo.Bg.transform, "Face", 0, 0, 1, 1, 4), r.Face, new Color(0.25f, 0.32f, 0.27f));
                TermRow(t, 0.27f, 0.86f, Field.Name, r.Name);
                TermRow(t, 0.27f, 0.74f, Field.ResidentId, r.ResidentId);
                TermRow(t, 0.27f, 0.62f, Field.BirthDate, BirthWithAge(r.BirthDate));
                TermRow(t, 0.27f, 0.50f, Field.Address, r.Address);
                bool crimeOn = Day.Has(ErrorKind.CriminalRecord);
                MakeCell(t, 0.02f, 0.16f, 0.98f, 0.32f, Source.Database, Field.CriminalRecord,
                    crimeOn ? r.CriminalRecord ?? "없음" : "(권한 없음 — 아직 복구되지 않은 서버)", bg,
                    r.CriminalRecord != null && crimeOn ? new Color(1f, 0.5f, 0.45f) : Ui.TermText, out _);
            }
            Ui.Label(t, "Foot", 0.02f, 0.01f, 0.98f, 0.13f, "※ 멸망 전 서버 일부만 복구됨 — 사진은 등록 당시 모습", 18, Ui.TermText * 0.6f);
        }

        // 주민등록 DB 화면 그림 (1598×984) 위에 칸을 그림 기준 비율로 얹음: 검색 칸 · 사진 칸 · 글줄 4칸 · 범죄 이력 칸
        void BuildDbScreen(Transform t, Resident r, Sprite screenArt)
        {
            var scr = Ui.Fit(t, "Screen", 0, 0, 1, 1, DbAspect);
            Ui.Picture(scr, "Art", 0, 0, 1, 1, screenArt);
            Ui.Label(scr, "Search", 0.12f, 0.814f, 0.95f, 0.922f, $"이름 검색 > {(V.PassMissing ? "" : V.Pass.Name)}_", 22, Ui.TermText);
            if (r == null)
            {
                if (!NoSearch) Ui.Label(scr, "None", 0.05f, 0.3f, 0.95f, 0.7f, "검색 결과 없음\n등록되지 않은 이름입니다.", 28, new Color(1f, 0.5f, 0.45f), TextAnchor.MiddleCenter);
                return;
            }
            // 사진 칸: 그림의 모서리 꺾쇠 안쪽
            var photo = MakeCell(scr, 0.066f, 0.35f, 0.266f, 0.761f, Source.Database, Field.Photo, null, new Color(1f, 1f, 1f, 0f), Ui.TermText, out _);
            FaceView.Draw(Ui.Rect(photo.Bg.transform, "Face", 0, 0, 1, 1, 6), r.Face, new Color(0.25f, 0.32f, 0.27f));
            AddFrame(photo, PhotoFrameArt); // 사진 칸 점선 틀 (24번, C123). 통행증과 같은 그림을 칸 크기에 맞춰 줄여 씀
            // 글줄 칸 가운데 (원본 984줄 기준 위에서부터): 278 · 382 · 486 · 590
            float[] rowY = { 278, 382, 486, 590 };
            (Field f, string v)[] rows = { (Field.Name, r.Name), (Field.ResidentId, r.ResidentId), (Field.BirthDate, BirthWithAge(r.BirthDate)), (Field.Address, r.Address) };
            for (int i = 0; i < rows.Length; i++)
                MakeCell(scr, 0.297f, 1f - (rowY[i] + 46f) / 984f, 0.955f, 1f - (rowY[i] - 46f) / 984f, Source.Database, rows[i].f, rows[i].v, Ui.Terminal * 2.2f, Ui.TermText, out _, DbCellArt);
            // 범죄 이력 칸: 없음(체크) · 기록 있음(경고) · 권한 없음(자물쇠) 그림
            bool crimeOn = Day.Has(ErrorKind.CriminalRecord);
            bool hasCrime = r.CriminalRecord != null && crimeOn;
            var crimeArt = Ui.Art(!crimeOn ? "crime_locked" : hasCrime ? "crime_record" : "crime_none", 20);
            var crime = MakeCell(scr, 0.041f, 0.148f, 0.959f, 0.299f, Source.Database, Field.CriminalRecord,
                crimeOn ? r.CriminalRecord ?? "없음" : "(권한 없음 — 아직 복구되지 않은 서버)", Ui.Terminal * 2.2f,
                hasCrime ? new Color(1f, 0.5f, 0.45f) : Ui.TermText, out var crimeValue);
            // 이름·값 글자 크기를 같게 (전에는 값 26 · 이름 21로 기준선이 어긋나 보임, C059)
            crimeValue.fontSize = crimeValue.resizeTextMaxSize = 21;
            if (crimeArt != null)
            {
                Ui.Sliced(crime.Bg, crimeArt);
                crime.Normal = Color.white;
                var nr = crime.Bg.transform.Find("Name").GetComponent<RectTransform>();
                nr.anchorMin = new Vector2(0.08f, 0f); nr.anchorMax = new Vector2(0.26f, 1f);
                var vr = crime.Bg.transform.Find("Value").GetComponent<RectTransform>();
                vr.anchorMin = new Vector2(0.27f, 0f);
            }
            Ui.Label(scr, "Foot", 0.04f, 0.05f, 0.96f, 0.14f, "※ 멸망 전 서버 일부만 복구됨 — 사진은 등록 당시 모습", 16, Ui.TermText * 0.6f);
        }

        // 범죄 DB (9일차~, 2주차 원문 261130 "범죄DB 추가 — 죄명과 처분 결과 표시"): 이름으로 검색한 사람의 죄명 · 처분 결과.
        // 범죄 DB 화면 그림이 없어 단말기 색 + 글줄 칸 (그림 파일 자리: UI/term_crime_db). 처분 결과 값은 Week2Temp 임시값
        void BuildCrimeDb(Transform t)
        {
            var art = Ui.Art("term_crime_db");
            if (art != null) Ui.Picture(t, "Art", 0, 0, 1, 1, art).raycastTarget = false;
            Ui.Label(t, "Search", 0.02f, 0.88f, 0.98f, 0.99f, $"범죄 DB 이름 검색 > {(V.PassMissing ? "" : V.Pass.Name)}_", 22, Ui.TermText * 0.85f);
            var r = Record;
            if (r == null)
            {
                if (!NoSearch) Ui.Label(t, "None", 0.05f, 0.35f, 0.95f, 0.75f, "검색 결과 없음\n등록되지 않은 이름입니다.", 28, new Color(1f, 0.5f, 0.45f), TextAnchor.MiddleCenter);
                return;
            }
            bool crime = r.CriminalRecord != null;
            var red = new Color(1f, 0.5f, 0.45f);
            TermRow(t, 0.02f, 0.84f, Field.Name, r.Name);
            MakeCell(t, 0.02f, 0.61f, 0.98f, 0.72f, Source.Database, Field.CriminalRecord, crime ? r.CriminalRecord : "범죄 기록 없음", Ui.Terminal * 2.2f, crime ? red : Ui.TermText, out _);
            MakeCell(t, 0.02f, 0.48f, 0.98f, 0.59f, Source.Database, Field.Disposition, crime ? r.Disposition ?? "-" : "-", Ui.Terminal * 2.2f, crime ? red : Ui.TermText, out _);
            Ui.Shrink(Ui.Label(t, "Rule", 0.02f, 0.2f, 0.98f, 0.44f, "■ 범죄이력이 있는 모든 시민 거부\n■ 만약 폭력적인 행동을 할 경우 - 사살 (제거)", 22, Ui.TermText, TextAnchor.UpperLeft), 12);
            Ui.Shrink(Ui.Label(t, "Foot", 0.02f, 0.01f, 0.98f, 0.13f, "※ 죄명 (연도) · 처분 결과", 24, Ui.TermText * 0.85f), 14); // C149: 18px 어두운 글자 → 24px 밝게
        }

        // 규칙 및 매뉴얼: 오늘의 규칙 · 필수 제출 서류 목록은 지금 규칙에서 채움. 위조 판별 예시(5일차~)·검역 판독 기준(검역 소견서 나오는 날)은 원문 예시로 채움.
        void BuildManual(Transform t)
        {
            var manualArt = Ui.Art(ReceivedArt.Name("manual", ReceivedArt.Manual));
            if (manualArt != null) { BuildManualArt(t, manualArt); return; }
            var docs = "임시 통행증" + (CertDay ? " · 검역 소견서" : "") + (PermitDay ? " · 입성 사유서" : "") + (Day.HasDetail ? " · 정밀 검역 소견서 (서울 외)" : "");
            var sb = new StringBuilder();
            sb.AppendLine("■ 오늘의 규칙: " + Day.RuleShort);
            sb.AppendLine("■ 필수 제출 서류: " + docs);
            foreach (var c in ManualChecks()) sb.AppendLine("■ " + c);
            Ui.Shrink(Ui.Label(t, "Rules", 0.03f, 0.25f, 0.97f, 0.98f, sb.ToString().TrimEnd(), 22, Ui.TermText, TextAnchor.UpperLeft), 12);
            // 그날 나오는 자료만 (C060): 위조 판별은 5일차~, 검역 소견서는 2일차~
            // 위조 서류 판별 예시: 원문 "(도장의 모양이 다르다, 도장이 없다)" + 게임의 정상·위조 도장 글자 (예시 글자는 가정)
            if (Day.HasForgery) Ui.Shrink(Ui.Label(t, "Forge", 0.03f, 0.13f, 0.97f, 0.24f, "■ " + ForgeExample, 20, Ui.TermText, TextAnchor.MiddleLeft), 12);
            // 검역 소견서 판독 기준: 기획 추가 261115 단말기 영역 원문 예시 그대로
            if (CertDay) Ui.Shrink(Ui.Label(t, "Quar", 0.03f, 0.02f, 0.97f, 0.13f, "■ " + QuarExample, 20, Ui.TermText, TextAnchor.MiddleLeft), 12);
        }

        // 확인 항목 (그날 규칙에 있는 것만). 문구는 1주차 스토리 261122 "일차별 확인 항목과 판정" 표에서 옮김
        List<string> ManualChecks()
        {
            var a = new List<string>();
            if (Day.Has(ErrorKind.OutsiderAppearance)) a.Add("얼굴에 이상한 부분이 있는가? → 제거");
            if (Day.Has(ErrorKind.PassDateWrong)) a.Add($"임시통행증은 받은 날만 입성 가능 (오늘 {Fmt.Date(Day.Today)})");
            if (Day.Has(ErrorKind.AgeMismatch)) a.Add("나이를 물어보고, 임시통행증의 나이와 일치하는가?");
            if (Day.Has(ErrorKind.SpokenNameMismatch)) a.Add("말한 이름이 임시통행증의 이름과 일치하는가?");
            if (Day.Has(ErrorKind.PhotoMismatch)) a.Add("실제 얼굴이 임시통행증의 사진과 같은가?");
            if (Day.Has(ErrorKind.NotSeoul)) a.Add("서울사람인가? (1일차엔 서울사람만 받을 수 있음)");
            if (DbDay) a.Add("DB와 대조했을때 문제가 없는가? (주민번호, 이름, 주소)");
            if (Day.Has(ErrorKind.EntryReasonDenied)) a.Add("입성사유 허용 : 공격적이지 않으면 허용 (예: 가족 합류, 의료, 배정 근무)");
            if (Day.Has(ErrorKind.EntryDestMismatch)) a.Add("사유서의 목적지가 방문자가 말한 목적지와 일치하는가? (대화 로그로 확인)");
            if (Day.HasForgery) a.Add("DB에 선별소 도장, 검역소견서 도장이 위조되지 않았는가? (도장의 모양이 다르다, 도장이 없다) → 신고");
            if (Day.Has(ErrorKind.QuarantineExpired)) a.Add($"검역 소견서 검사일: 오늘 기준 {Rules.QuarantineValidDays}일 이내");
            if (Day.Has(ErrorKind.CriminalRecord) && !Day.HasCrimeDb) a.Add("DB에 범죄 이력이 있으면 거부");
            // 2주차 (2주차 기획 원문 261130, C146). 사살 = 제거 버튼 (C145 X8 가정)
            if (Day.Has(ErrorKind.CertNameMismatch) || Day.CertToday) a.Add($"검역소견서 이름이 DB와 일치하는가? · 검사날짜가 오늘인가? (오늘 {Fmt.Date(Day.Today)})");
            if (Day.HasVitals) a.Add("체온확인: 36 ~ 37 통과 / 37.1 ~ 40 거부 / 40 이상 → 사살 (제거)");
            if (Day.Thermometer) a.Add("온도계: 체온이 37.1 ~ 40도 일때 다시 검사 — 정상온도로 되면 통과, 그대로면 거부");
            if (Day.HasCrimeDb) a.Add("범죄DB: 범죄이력이 있는 모든 시민 거부 · 폭력적인 행동을 할 경우 → 사살 (제거)");
            if (Day.HasDetail) a.Add("서울지역 외 사람은 간이 + 정밀 검역소견서 필요 (있는가 · 이름 · 검사날짜 오늘)");
            if (Day.Stethoscope) a.Add("청진기: 폐잡음에 대해 애매할때 다시 검사 — 정상으로 되면 통과, 그대로면 거부");
            return a;
        }

        static string ForgeExample => $"위조 서류 판별 예시: 정상 「{Rules.GenuineStamp}」 / 위조 「{Rules.ForgedStamps[0]}」「{Rules.ForgedStamps[3]}」 · 도장 없음";
        const string QuarExample = "검역 소견서 판독 기준 (예: 눈 충혈은 허용, 회색빛 안색은 거부 사유 등)";

        // 규칙 및 매뉴얼 그림 (17번, C128, 1448×1086 불투명 그대로): 단말기 칸 안에 그림 비율대로, 글자는 그림 자리대로 (원본 px)
        //   manual 1·2: 머리 칸 2개 (도장 아이콘 y 77~197 · 달력 아이콘 y 458~578), 글머리 3개씩 (y 251·315·378 / 630·693·756), 잠금 줄 2개 (y 830~925 · 942~1035)
        //   manual 3·4: 머리 칸 1개 (y 77~197), 글머리 6개 (y 257·347·437·528·621·727), 잠금 줄 2개 (같음)
        //   머리 칸 1 = 오늘의 규칙, 글머리 = 확인 항목. 두 묶음 그림은 머리 칸 2 = 필수 제출 서류 (서류마다 한 줄).
        //   잠금 줄 = 위조 서류 판별 예시(5일차~) · 검역 판독 기준(검역 소견서 나오는 날). 안 나오는 날은 글 없이 자물쇠 그림만
        void BuildManualArt(Transform t, Sprite art)
        {
            const float W = 1448f, H = 1086f;
            var scr = Ui.Fit(t, "Manual", 0, 0, 1, 1, W / H);
            Ui.Picture(scr, "Art", 0, 0, 1, 1, art);
            Text Put(string name, float x0, float y0, float x1, float y1, string text, int size, Color c, int min = 8) =>
                Ui.Shrink(Ui.Label(scr, name, x0 / W, 1f - y1 / H, x1 / W, 1f - y0 / H, text, size, c, TextAnchor.MiddleLeft, 2), min);
            // 글머리 줄: 줄 수가 글머리 수 이하면 글머리 높이에 맞춤, 넘치면 같은 범위를 줄 수로 나눔 (글머리 그림과 어긋남)
            void Rows(string name, List<string> items, float[] bullets, float y0, float y1)
            {
                float step = bullets.Length > 1 ? bullets[1] - bullets[0] : y1 - y0;
                for (int i = 0; i < items.Count; i++)
                {
                    float a, b;
                    if (items.Count <= bullets.Length) { a = bullets[i] - step / 2f; b = bullets[i] + step / 2f; }
                    else { float h = (y1 - y0) / items.Count; a = y0 + i * h; b = a + h; }
                    Put(name + i, 175, a, 1400, b, items[i], 20, Ui.TermText, 6);
                }
            }
            var headInk = new Color(0.92f, 1f, 0.86f);
            var docs = new List<string> { "임시 통행증" };
            if (CertDay) docs.Add(Day.HasVitals ? "검역 소견서 (간이)" : "검역 소견서");
            if (PermitDay) docs.Add("입성 사유서");
            if (Day.HasDetail) docs.Add("정밀 검역 소견서 (서울 외)");
            var checks = ManualChecks();
            Put("Rule", 262, 85, 1390, 190, "오늘의 규칙: " + Day.RuleShort, 24, headInk);
            if (ReceivedArt.Manual <= 2)
            {
                Rows("Check", checks, new float[] { 251, 315, 378 }, 215, 425);
                Put("DocsHead", 262, 466, 1390, 571, "필수 제출 서류", 24, headInk);
                Rows("Doc", docs, new float[] { 630, 693, 756 }, 600, 790);
            }
            else
            {
                checks.Insert(0, "필수 제출 서류: " + string.Join(" · ", docs));
                Rows("Check", checks, new float[] { 257, 347, 437, 528, 621, 727 }, 215, 790);
            }
            if (Day.HasForgery) Put("Forge", 215, 835, 1395, 920, ForgeExample, 20, Ui.Light);
            if (CertDay) Put("Quar", 215, 947, 1395, 1030, QuarExample, 20, Ui.Light);
        }

        void TermRow(Transform t, float x0, float yTop, Field f, string value) =>
            MakeCell(t, x0, yTop - 0.11f, 0.98f, yTop, Source.Database, f, value, Ui.Terminal * 2.2f, Ui.TermText, out _);

        // 클릭할 수 있는 칸 (이름 + 값). 검사 모드에서 고를 수 있다.
        // art: 항목 칸 그림 3상태 (있으면 이름·값 칸 나눔 선에 맞춰 글자를 놓음)
        FieldCell MakeCell(Transform parent, float x0, float y0, float x1, float y1, Source src, Field f, string value, Color bg, Color fg, out Text valueText, Sprite[] art = null)
        {
            var cell = new FieldCell { Src = src, Field = f, Normal = art != null ? Color.white : bg, Art = art };
            var b = Ui.Button(parent, f.ToString(), x0, y0, x1, y1, "", cell.Normal, fg, 20, () => OnCellClicked(cell), art != null ? 0 : 2);
            cell.Bg = b.image;
            if (art != null) Ui.Sliced(b.image, art[0]);
            var cb = b.colors; cb.normalColor = Color.white; b.colors = cb;
            Destroy(b.GetComponentInChildren<Text>().gameObject);
            valueText = null;
            if (value != null)
            {
                float split = art != null ? 0.235f : 0.3f; // 그림의 칸 나눔 선 위치
                // 서류 칸 그림은 통행증 글줄 칸 높이에 맞춰 낮아져 글자 여백을 줄임 (C059). DB 칸은 그대로
                var nameText = Ui.Label(b.transform, "Name", 0.02f, 0, split, 1, Fmt.FieldName(f), 21, Ui.Solid(Color.Lerp(fg, bg, 0.35f)), art != null ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft, art != null && src != Source.Database ? 1 : 4);
                valueText = Ui.Label(b.transform, "Value", split + 0.01f, 0, 0.98f, 1, value, 26, fg, TextAnchor.MiddleLeft, art != null && src != Source.Database ? 1 : 4);
                Ui.Shrink(nameText, 10); Ui.Shrink(valueText, 10);
            }
            if (src != Source.Booth) _cells.Add(cell);
            return cell;
        }

        // ───────────── 대화 로그 ─────────────
        // 대화로그 PDF 4쪽 수정안 (C051): NPC 영역을 반투명하게 어둡게 덮고, 지금 검사 중인 방문자의 대화만 말풍선으로 띄움.
        // 플레이어는 우측, 방문자는 좌측. 날짜 줄 · 판정 줄 없음. 스크롤바 없음 (휠 스크롤은 남김 — 가정).
        // 열기·닫기: 좌측 상단 "대화 로그 [Tab]" 버튼 또는 Tab. 새 방문자가 오면 닫히고 비워짐.

        // 플레이어 말: PDF 4쪽 수정안 그림 문구 그대로 (기획 대사 원문 없음 — 가정)
        const string PlayerAsk = "통행증 제출 부탁드립니다.";

        void BuildLog(Transform npc)
        {
            var panel = Ui.Box(npc, "Log", 0, 0, 1, 1, new Color(0f, 0f, 0f, 0.6f));
            _logPanel = panel.rectTransform;
            var t = panel.transform;

            var view = Ui.Box(t, "View", 0.04f, 0.215f, 0.96f, 0.87f, new Color(0, 0, 0, 0));
            view.gameObject.AddComponent<RectMask2D>();
            _logContent = Ui.Rect(view.transform, "Content", 0, 1, 1, 1);
            _logContent.pivot = new Vector2(0.5f, 1f);
            var vlg = _logContent.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.childControlWidth = vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            vlg.spacing = 14;
            vlg.padding = new RectOffset(6, 6, 6, 6);
            _logContent.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _logScroll = view.gameObject.AddComponent<ScrollRect>();
            _logScroll.horizontal = false;
            _logScroll.viewport = view.rectTransform;
            _logScroll.content = _logContent;
            _logScroll.movementType = ScrollRect.MovementType.Clamped;
            _logScroll.scrollSensitivity = 40;

            panel.gameObject.SetActive(false);
        }

        // 말풍선 한 개: 이름 줄 + 말. right = 플레이어(우측), 아니면 방문자(좌측)
        void AddBubble(bool right, string who, string text)
        {
            var row = Ui.Rect(_logContent, right ? "Player" : "Visitor", 0, 0, 1, 1);
            var rv = row.gameObject.AddComponent<VerticalLayoutGroup>();
            rv.childControlWidth = rv.childControlHeight = true;
            rv.childForceExpandWidth = rv.childForceExpandHeight = false;
            rv.childAlignment = right ? TextAnchor.UpperRight : TextAnchor.UpperLeft;
            rv.spacing = 6;
            var align = right ? TextAnchor.UpperRight : TextAnchor.UpperLeft;
            var whoText = Ui.Label(row, "Who", 0, 0, 1, 1, who, 26, Color.white, align);
            whoText.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.9f);
            var bubble = Ui.Box(row, "Bubble", 0, 0, 1, 1, LogTints[0]);
            bubble.raycastTarget = false;
            if (!right)
            {
                // 방문자 말풍선 = 검사 모드 비교 칸 (C061). 서류·DB 칸과 고르면 말한 이름 · 나이 · 목적지와 비교
                var cell = new FieldCell { Src = Source.Log, Field = Field.Name, Bg = bubble, Normal = LogTints[0], Tints = LogTints };
                bubble.raycastTarget = true;
                var btn = bubble.gameObject.AddComponent<Button>();
                btn.transition = Selectable.Transition.None;
                btn.onClick.AddListener(() => OnCellClicked(cell));
                _cells.Add(cell);
                _logCell = cell;
            }
            var bv = bubble.gameObject.AddComponent<VerticalLayoutGroup>();
            bv.childControlWidth = bv.childControlHeight = true;
            bv.childForceExpandWidth = true; bv.childForceExpandHeight = false;
            bv.padding = new RectOffset(16, 16, 10, 10);
            var be = bubble.gameObject.AddComponent<LayoutElement>();
            be.preferredWidth = 560; be.flexibleWidth = 0; // 말풍선 폭: 로그 폭의 약 80% (PDF 그림 눈대중 — 가정)
            Ui.Label(bubble.transform, "Text", 0, 0, 1, 1, text, 26, Color.white, align);
            if (LogOpen) ScrollLogToEnd();
        }

        void SetLog(bool on)
        {
            if (_logPanel == null) return;
            _logPanel.gameObject.SetActive(on);
            if (on) ScrollLogToEnd();
        }

        void ClearLog()
        {
            _cells.RemoveAll(c => c.Src == Source.Log);
            _logCell = null;
            for (int i = _logContent.childCount - 1; i >= 0; i--) DestroyImmediate(_logContent.GetChild(i).gameObject);
        }

        void ScrollLogToEnd()
        {
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(_logContent);
            _logScroll.verticalNormalizedPosition = 0f;
        }

        // ───────────── 겹쳐 띄우는 창 ─────────────

        RectTransform OpenOverlay()
        {
            CloseOverlay();
            _overlay = (RectTransform)Ui.Box(_canvas, "Overlay", 0, 0, 1, 1, Ui.Dim).transform;
            return Frame(_overlay);
        }

        // 가운데 고정 1920×1080 판 (FitScreen이 이 판이 화면 안에 꼭 맞게 배율을 고름)
        static RectTransform Frame(Transform parent)
        {
            var f = Ui.Rect(parent, "Frame", 0.5f, 0.5f, 0.5f, 0.5f);
            f.sizeDelta = new Vector2(1920, 1080);
            return f;
        }

        void CloseOverlay()
        {
            if (_overlay != null) Destroy(_overlay.gameObject);
            _overlay = null;
        }

        static string Name(Verdict v) => v switch { Verdict.Pass => "통과", Verdict.Deny => "거부", Verdict.Kill => "제거", _ => "신고" };

        // ───────────── 임시 효과음 (코드로 만든 소리, 정식 효과음 전까지) ─────────────

        void BuildAudio()
        {
            _audio = gameObject.AddComponent<AudioSource>();
            _stamp = Synth("Stamp", 0.18f, (t, i) => (Mathf.Sin(2 * Mathf.PI * 70 * t) * 0.9f + (UnityEngine.Random.value - 0.5f) * 0.6f) * Mathf.Exp(-t * 28));
            _buzz = Synth("Buzz", 0.28f, (t, i) => Mathf.Sign(Mathf.Sin(2 * Mathf.PI * 140 * t)) * 0.25f * (1 - t / 0.28f));
            _ding = Synth("Ding", 0.35f, (t, i) => Mathf.Sin(2 * Mathf.PI * 880 * t) * 0.35f * Mathf.Exp(-t * 9));
            _tick = Synth("Tick", 0.04f, (t, i) => (UnityEngine.Random.value - 0.5f) * 0.4f * Mathf.Exp(-t * 120));
        }

        static AudioClip Synth(string name, float seconds, Func<float, int, float> f)
        {
            const int rate = 44100;
            int n = (int)(seconds * rate);
            var data = new float[n];
            for (int i = 0; i < n; i++) data[i] = f(i / (float)rate, i);
            var clip = AudioClip.Create(name, n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        void Play(AudioClip c, float delay = 0f)
        {
            if (c == null) return;
            if (delay <= 0f) _audio.PlayOneShot(c);
            else StartCoroutine(PlayLater(c, delay));
        }

        IEnumerator PlayLater(AudioClip c, float d) { yield return new WaitForSeconds(d); _audio.PlayOneShot(c); }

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
                    : e is ErrorKind.QuarantineMissing or ErrorKind.QuarantineExpired or ErrorKind.CertStampForged ? Doc.Cert : Doc.Pass;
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
                    log.AppendLine($"  C057 {day} 제거 버튼 누를 수 있음 {_killBtn.interactable}, 글자 \"{_killBtn.GetComponentInChildren<Text>().text}\"");
                    _killBtn.onClick.Invoke();
                    log.AppendLine($"  C057 {day} 제거 클릭 → 정답 {V.Correct}, 정답 수 {before}→{_ledger.CorrectCount}");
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
                log.AppendLine($"  C085 {tag} 대사 중 {talking}: 말 \"{_speech.text}\" / 판정 버튼 통과 {_passBtn.interactable} 거부 {_denyBtn.interactable} 제거 {_killBtn.interactable} 신고 {_reportBtn.interactable} / 클릭 뒤 판정 기록 {entries}→{_ledger.Entries.Count}, 판정됨 {_decided} / 작은 서류 {_smallDocs.Count}장 클릭 → 열림 {docOpen} / 검사 모드 {_inspect} / 단말기 탭 {_termTabs[1].interactable} / 다음 버튼 {_nextBtn.gameObject.activeSelf} / 안내 \"{_inspectLine.text}\"");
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
                while (_vi == vi && _overlay == null) yield return null;
                log.AppendLine($"  C085 {tag} 스스로 나감: {who} → {(_overlay == null ? $"방문자 {_vi + 1}/{_visitors.Count} {Who(V)}" : "정산")} / 판정 기록 {_ledger.Entries.Count(e => e.Visitor.Story == "kang" || e.Visitor.Story == VisitorGenerator.KangThanks)}건 (대사만 하는 인물)");
                yield return new WaitForSeconds(DropTime);
                yield return Shot($"c085_{tag}_after_leave");
            }
            // C060: 방문자마다 나온 자료 종류 · 통행증 글줄 · 왼쪽 위 날짜와 발급일. 그날 첫 정상 발급 통행증은 확대 캡처 + 매뉴얼 캡처
            var c060Shot = new HashSet<string>();
            IEnumerator C060(string day)
            {
                string rows = V.PassMissing ? "(안 냄)" : string.Join(",", PassRows(V.Pass).Select(r => Fmt.FieldName(r.f)));
                string issue = V.PassMissing ? "-" : Fmt.Date(V.Pass.IssueDate);
                log.AppendLine($"  C060 {day} 왼쪽 위 \"{_header.text}\" 자료 [{string.Join(",", _docKinds.Select(DocName))}] DB탭 {_termTabs[0].gameObject.activeSelf} 통행증 글줄 [{rows}] 발급일 {issue} 같음 {(V.PassMissing ? "-" : _header.text.EndsWith("-" + issue).ToString())} (오류 {V.Reason})");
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
                    log.AppendLine($"  C085 d3_jin 대사 끝: 통과 {_passBtn.interactable} 거부 {_denyBtn.interactable} 제거 {_killBtn.interactable} 신고 {_reportBtn.interactable}");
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

            // C049 5일차: 위조문서 판별 (선별소 · 검역소견서 도장 → 신고), 신고 버튼 활성화, DB 대조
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
                CloseOverlay(); _dayIndex = 4; StartDay();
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
            File.WriteAllText(Path.Combine(dir, "log.txt"), log.ToString());
            yield return new WaitForSeconds(0.5f);
            Application.Quit();
        }

        // ───────────── 세이브 확인 (-savecheck <폴더> -savefile <경로>) ─────────────
        // 1번 실행 (저장 파일 없음): 새 게임 → 1일차 끝 → 2일차 방문자 2명 처리 → 촬영 후 종료
        // 2번 실행 (저장 파일 있음): 이어 하기 창 → 이어 하기 → 촬영 → 2일차 끝까지 진행 → 종료
        IEnumerator SaveCheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            string logPath = Path.Combine(dir, "savecheck_log.txt");
            var log = new StringBuilder();
            bool resumed = _overlay != null && OverlayButtons().Contains("이어 하기");
            IEnumerator Shot(string name)
            {
                yield return new WaitForSeconds(DropTime + DropStagger * 2 + 0.3f);
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, name + ".png"));
                log.AppendLine("shot " + name);
                yield return null;
            }
            void Press(string name) => _overlay.GetComponentsInChildren<Button>().First(b => b.name == name).onClick.Invoke();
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
                yield return Shot("01_no_save_new_game");
                Press("Day1");      // 시작 화면 → 1일차 (C080)
                Press("Start");
                yield return PlayCorrect(99);
                log.AppendLine("  1일차 정산: " + State());
                Press("Next");      // 다음 날 ▶ → 2일차 안내 (자동 저장)
                Press("Start");
                Decide(V.Correct); Next(); yield return null;                                   // 1번째: 맞게
                Decide(V.Correct == Verdict.Pass ? Verdict.Deny : Verdict.Pass); Next(); yield return null; // 2번째: 일부러 틀림
                log.AppendLine("  저장 직전: " + State());
                yield return Shot("02_before_quit");
                log.AppendLine("  저장 파일: " + File.ReadAllText(_savePath).Replace("\n", " "));
            }
            else
            {
                yield return Shot("03_continue_prompt");
                log.AppendLine("  이어 하기 창: " + State());
                Press("Continue");
                log.AppendLine("  불러온 뒤: " + State());
                yield return Shot("04_after_load");
                yield return PlayCorrect(99);
                log.AppendLine("  2일차 끝까지 진행 → " + State());
                yield return Shot("05_after_load_settlement");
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
            var log = new StringBuilder();
            IEnumerator Shot(string name, float wait)
            {
                yield return new WaitForSeconds(wait);
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, name + ".png"));
                log.AppendLine("shot " + name);
                yield return null;
            }
            void Press(string name) => _overlay.GetComponentsInChildren<Button>().First(b => b.name == name).onClick.Invoke();
            yield return null;
            log.AppendLine($"[{DateTime.Now:HH:mm:ss}] seed {_seed} / 저장 파일 {_savePath}");
            log.AppendLine("시작 화면 버튼: " + OverlayButtons());
            yield return Shot("00_start_screen", 0.3f);
            int days = Mathf.Min(3, _days.Count);
            for (int i = 0; i < days; i++)
            {
                if (i > 0) ShowStartScreen();
                int d = _days[i].Day;
                Press($"Day{d}");
                log.AppendLine($"{d}일차 고름 → 안내 화면: {OverlayTexts()}");
                yield return Shot($"{d}a_day{d}_intro", 0.3f);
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
                yield return Shot($"{d}b_day{d}_work", ZoomTime + 0.3f);
            }
            File.WriteAllText(Path.Combine(dir, "daycheck_log.txt"), log.ToString());
            yield return new WaitForSeconds(0.5f);
            Application.Quit();
        }

        // ───────────── 다음 방문자 단축키 확인 (-keycheck <폴더>) ─────────────
        // 키보드에 Enter 입력을 넣어 실제 Update 경로로 확인 (C086): 판정 전 안 먹음 → 판정 뒤 다음 방문자 → 스토리 대사 중 안 먹음 → 정산 창 안 먹음
        IEnumerator KeyCheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var log = new StringBuilder();
            // 창이 앞에 없어도 키 입력이 들어가게 (확인 실행에서만)
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            var kb = Keyboard.current ?? InputSystem.AddDevice<Keyboard>();
            IEnumerator Shot(string name, float wait)
            {
                yield return new WaitForSeconds(wait);
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, name + ".png"));
                log.AppendLine("shot " + name);
                yield return null;
            }
            IEnumerator PressKey(Key k)
            {
                InputSystem.QueueStateEvent(kb, new UnityEngine.InputSystem.LowLevel.KeyboardState(k));
                yield return null;
                yield return null;
                InputSystem.QueueStateEvent(kb, new UnityEngine.InputSystem.LowLevel.KeyboardState());
                yield return null;
                yield return null;
            }
            void Press(string name) => _overlay.GetComponentsInChildren<Button>().First(b => b.name == name).onClick.Invoke();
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
            yield return Shot("01_day1_before_verdict_enter_ignored", 0.2f);
            Decide(V.Correct);
            yield return Shot("02_day1_after_verdict_before_enter", 0.3f);
            yield return Try("1일차 판정 뒤", Key.Enter, true);
            yield return Shot("03_day1_after_enter_next_visitor", DropTime + DropStagger * 2 + 0.2f);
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
            yield return Shot("04_day1_settlement_enter_ignored", 0.3f);
            // 3일차 스토리 인물: 대사 중 · 대사 뒤 판정 전 안 먹음, 판정 뒤 넘어감
            ShowStartScreen();
            Press("Day3");
            Press("Start");
            int shot = 5;
            for (int g = 0; g < 40 && _overlay == null; g++)
            {
                if (!IsStory(V)) { Decide(V.Correct); yield return PressKey(Key.Enter); continue; }
                string tag = V.Story, who = $"3일차 스토리 {tag}";
                while (_talking && string.IsNullOrEmpty(_speech.text)) yield return null;
                yield return Try($"{who} 대사 중", Key.Enter, false);
                yield return Shot($"{shot++:00}_day3_{V.Story}_talking_enter_ignored", 0f);
                if (TalkOnly(V))
                {
                    int vi = _vi;
                    while (_vi == vi && _overlay == null) yield return null; // 스스로 나감
                    log.AppendLine($"  {who}: 대사 뒤 스스로 나감 → {State()}");
                    continue;
                }
                while (_talking) yield return null;
                yield return Try($"{who} 대사 뒤 판정 전", Key.Enter, false);
                Decide(Verdict.Deny);
                yield return Shot($"{shot++:00}_day3_{V.Story}_after_verdict_before_enter", 0.3f);
                yield return Try($"{who} 판정 뒤", Key.Enter, true);
                yield return Shot($"{shot++:00}_day3_{tag}_after_enter", DropTime + DropStagger * 2 + 0.2f);
            }
            log.AppendLine("  3일차 끝: " + State());
            File.WriteAllText(Path.Combine(dir, "keycheck_log.txt"), log.ToString());
            yield return new WaitForSeconds(0.5f);
            Application.Quit();
        }

        // ───────────── 받은 UI 그림 확인 (-uicheck <폴더>, C123) ─────────────
        // 1일차 시작 화면부터 방문자 1명 처리까지, 받은 그림(초상 칸 틀 · 사진 칸 · 검사 안내 줄 · 제거 버튼 · 서류 집기)이 보이는 장면마다 사진.
        // 이어서 2일차 DB 사진 칸, 3일차 소견서·사유서 집기, 5일차 신고 버튼
        IEnumerator UiCheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var log = new StringBuilder();
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            var mouse = InputSystem.AddDevice<Mouse>("UiCheckMouse");
            Vector2 mp = new(10, 10);
            int n = 0;
            IEnumerator Shot(string name, float wait = 0.3f)
            {
                yield return new WaitForSeconds(wait);
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, $"{++n:00}_{name}.png"));
                log.AppendLine($"shot {n:00}_{name}");
                yield return null;
            }
            IEnumerator Move(Vector2 p, bool down)
            {
                var s = new UnityEngine.InputSystem.LowLevel.MouseState { position = p, delta = p - mp }.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left, down);
                InputSystem.QueueStateEvent(mouse, s);
                mp = p;
                yield return null;
                yield return null;
            }
            void Press(string name) => _overlay.GetComponentsInChildren<Button>().First(b => b.name == name).onClick.Invoke();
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
                yield return Shot(name, 0.1f);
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
            yield return Shot("start_screen");
            Press("Day1");
            yield return Shot("day1_intro");
            Press("Start");
            yield return new WaitForSeconds(DropTime + DropStagger * 2 + 0.2f);
            yield return SkipUntil(() => !V.PassMissing);
            log.AppendLine($"1일차 {_counter.text} {Who(V)} 정답 {V.Correct} ({V.Reason})");
            log.AppendLine($"  초상 칸 틀 {Frame(_boothCell)}");
            log.AppendLine($"  {Btn(_killBtn)}");
            log.AppendLine($"  제거 기본: 덮개 색 {Tint(_killBtn)}");
            yield return Shot("day1_visitor_frame_kill");
            // 제거 버튼: 마우스 올림 · 클릭 (그림 1종 → 색 변화)
            var ped = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
            yield return Move(Scr(_killBtn.image.rectTransform), false); // 실제 마우스 입력으로 올림 (C123 재작업)
            yield return Shot("day1_kill_hover");
            log.AppendLine($"  제거 올림: 덮개 색 {Tint(_killBtn)}");
            _killBtn.OnPointerDown(ped);
            yield return Shot("day1_kill_pressed");
            log.AppendLine($"  제거 클릭: 덮개 색 {Tint(_killBtn)}");
            _killBtn.OnPointerUp(ped);
            yield return Move(new Vector2(10, 10), false);
            log.AppendLine($"  제거 마우스 뗌: 덮개 색 {Tint(_killBtn)}");
            EventSystem.current.SetSelectedGameObject(null);
            // 2) 검사 모드: 안내 줄 (안내) → 초상 칸 선택 (틀 선택됨)
            SetInspect(true);
            log.AppendLine($"  검사 모드 켬: 안내 줄 {Line()}");
            yield return Shot("day1_inspect_on_line_info");
            OnCellClicked(_boothCell);
            log.AppendLine($"  초상 칸 선택: 틀 {Frame(_boothCell)} / 안내 줄 {Line()}");
            yield return Shot("day1_booth_selected");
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
            yield return Shot("day1_photo_match");
            // 불일치: 다른 방문자 얼굴로 잠시 바꿔 비교 (확인용, 끝나면 되돌림)
            var other = _visitors.First(v => v != V && !v.PassMissing).Pass.Photo;
            V.Face = other;
            FaceView.Draw(_boothFace, V.Face, _boothBg != null ? Color.clear : Ui.Booth * 1.2f, true);
            OnCellClicked(_boothCell);
            OnCellClicked(photo);
            log.AppendLine($"  (얼굴을 다른 방문자로 바꿔) 초상 ↔ 사진: 초상 틀 {Frame(_boothCell)} / 사진 틀 {Frame(photo)} / 안내 줄 {Line()}");
            yield return Shot("day1_photo_mismatch");
            V.Face = face;
            FaceView.Draw(_boothFace, V.Face, _boothBg != null ? Color.clear : Ui.Booth * 1.2f, true);
            // 관련 없음: 초상 ↔ 통행증 이름 칸
            OnCellClicked(_boothCell);
            OnCellClicked(Cell(Source.TravelPass, Field.Name));
            log.AppendLine($"  초상 ↔ 이름: 안내 줄 {Line()}");
            yield return Shot("day1_line_unrelated");
            SetInspect(false);
            CloseDoc();
            yield return new WaitForSeconds(0.2f);
            // 4) 서류 집기 (통행증)
            yield return Grab(0, "day1_grab_pass");
            // 5) 처분 → 다음 방문자 (방문자 1명 처리)
            Decide(V.Correct);
            log.AppendLine($"  처분 {V.Correct} / 판정 띠 {_verdictBand.gameObject.activeSelf}");
            yield return Shot("day1_decided");
            Next();
            yield return new WaitForSeconds(DropTime + DropStagger * 2 + 0.2f);
            log.AppendLine($"  다음: {_counter.text} / 초상 칸 틀 {Frame(_boothCell)}");
            yield return Shot("day1_next_visitor");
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
            yield return Shot("day2_db_photo");
            SetInspect(false);
            // 7) 3일차 검역 소견서 · 입성 사유서 집기
            ShowStartScreen(); Press("Day3"); Press("Start");
            yield return new WaitForSeconds(DropTime + DropStagger * 2 + 0.2f);
            yield return SkipUntil(() => _docKinds.Contains(Doc.Cert) && _docKinds.Contains(Doc.Permit));
            log.AppendLine($"3일차 {_counter.text} {Who(V)} 서류 {string.Join(",", _docKinds)}");
            if (_docKinds.Contains(Doc.Cert)) yield return Grab(_docKinds.IndexOf(Doc.Cert), "day3_grab_cert");
            if (_docKinds.Contains(Doc.Permit)) yield return Grab(_docKinds.IndexOf(Doc.Permit), "day3_grab_permit");
            // 8) 5일차 신고 버튼
            ShowStartScreen(); Press("Day5"); Press("Start");
            yield return new WaitForSeconds(DropTime + DropStagger * 2 + 0.2f);
            yield return SkipUntil(() => true);
            log.AppendLine($"5일차 {_counter.text} {Who(V)}: {Btn(_reportBtn)} / {Btn(_killBtn)}");
            yield return Move(Scr(_reportBtn.image.rectTransform), false);
            yield return Shot("day5_report_hover");
            log.AppendLine($"  신고 올림: 덮개 색 {Tint(_reportBtn)}");
            yield return Move(new Vector2(10, 10), false);
            log.AppendLine(OverflowLog());
            File.WriteAllText(Path.Combine(dir, "uicheck_log.txt"), log.ToString());
            yield return new WaitForSeconds(0.5f);
            Application.Quit();
        }

        // ───────────── 받은 그림 그대로 적용 확인 (-artcheck <폴더>, C128) ─────────────
        // 1일차 처음(하루 시작 창)부터 방문자 1명 처리까지 + 로그 버튼 올림·클릭·로그 열림 + 매뉴얼 + 다음 방문자 버튼 3상태.
        // 이어서 2일차 단말기 탭 2종 · 검역 소견서 (작은 서류 · 펼침 · 도장 없는 경우)
        IEnumerator ArtCheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var log = new StringBuilder();
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            var mouse = InputSystem.AddDevice<Mouse>("ArtCheckMouse");
            Vector2 mp = new(10, 10);
            int n = 0;
            IEnumerator Shot(string name, float wait = 0.3f)
            {
                yield return new WaitForSeconds(wait);
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, $"{++n:00}_{name}.png"));
                log.AppendLine($"shot {n:00}_{name}");
                yield return null;
            }
            IEnumerator Move(Vector2 p)
            {
                InputSystem.QueueStateEvent(mouse, new UnityEngine.InputSystem.LowLevel.MouseState { position = p, delta = p - mp });
                mp = p;
                yield return null;
                yield return null;
            }
            void Press(string name) => _overlay.GetComponentsInChildren<Button>().First(b => b.name == name).onClick.Invoke();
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
            yield return Shot("day1_day_start");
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
            yield return Shot("day1_visitor");
            // 2) 대화 로그 버튼: 올림 · 클릭 · 로그 열림
            yield return Move(Scr(logBtn.image.rectTransform));
            yield return Shot("day1_log_hover");
            log.AppendLine($"  로그 버튼 올림: {Pic(logBtn.image)}");
            logBtn.OnPointerDown(ped);
            yield return Shot("day1_log_pressed");
            log.AppendLine($"  로그 버튼 클릭: {Pic(logBtn.image)}");
            logBtn.OnPointerUp(ped);
            logBtn.onClick.Invoke();
            yield return Move(new Vector2(10, 10));
            EventSystem.current.SetSelectedGameObject(null);
            log.AppendLine($"  로그 열림 {LogOpen}");
            yield return Shot("day1_log_open");
            SetLog(false);
            // 3) 처분 → 다음 방문자 버튼 기본 · 올림 · 클릭 → 다음 방문자 (1명 처리)
            Decide(V.Correct);
            log.AppendLine($"  처분 {V.Correct} / 다음 버튼 {Pic(_nextBtn.image)} 글자 \"{_nextBtn.GetComponentInChildren<Text>().text}\"");
            yield return Shot("day1_decided_next");
            yield return Move(Scr(_nextBtn.image.rectTransform));
            yield return Move(Scr(_nextBtn.image.rectTransform) + new Vector2(3, 1));
            yield return new WaitForSeconds(0.2f);
            yield return Shot("day1_next_hover");
            log.AppendLine($"  다음 버튼 올림: {Pic(_nextBtn.image)}");
            _nextBtn.OnPointerDown(ped);
            yield return Shot("day1_next_pressed");
            log.AppendLine($"  다음 버튼 클릭: {Pic(_nextBtn.image)}");
            _nextBtn.OnPointerUp(ped);
            yield return Move(new Vector2(10, 10));
            EventSystem.current.SetSelectedGameObject(null);
            Next();
            yield return new WaitForSeconds(DropTime + DropStagger * 2 + 0.2f);
            log.AppendLine($"  다음: {_counter.text}");
            yield return Shot("day1_visitor2");
            // 4) 2일차: 단말기 탭 2종 · 검역 소견서
            ShowStartScreen(); Press("Day2");
            yield return Shot("day2_day_start");
            Press("Start");
            yield return new WaitForSeconds(DropTime + DropStagger * 2 + 0.2f);
            yield return SkipUntil(() => Record != null && _docKinds.Contains(Doc.Cert));
            if (_overlay == null)
            {
                log.AppendLine($"2일차 {_counter.text} {Who(V)} 서류 {string.Join(",", _docKinds)}");
                _termTab = 0; RebuildTerminal();
                log.AppendLine($"  탭 DB 선택: {string.Join(" / ", _termTabs.Select(b => Pic(b.image)))}");
                yield return Shot("day2_tab_db");
                _termTab = 1; RebuildTerminal();
                log.AppendLine($"  탭 매뉴얼 선택: {string.Join(" / ", _termTabs.Select(b => Pic(b.image)))}");
                log.AppendLine($"  매뉴얼: {string.Join(" | ", _termContent.GetComponentsInChildren<Text>().Select(x => x.text))}");
                yield return Shot("day2_tab_manual");
                int ci = _docKinds.IndexOf(Doc.Cert);
                var small = _smallDocs[ci].GetComponentInChildren<Button>();
                log.AppendLine($"  작은 검역 소견서: {Pic(small.image)}");
                OpenDoc(ci);
                yield return new WaitForSeconds(ZoomTime + 0.1f);
                log.AppendLine($"  펼친 검역 소견서: 칸 {string.Join(", ", _cells.Where(c => c.Src == Source.Quarantine).Select(c => $"{c.Field} {Size(c.Bg)}"))} / 도장 \"{V.Cert.Stamp}\"");
                yield return Shot("day2_cert_open");
                string stamp = V.Cert.Stamp;
                V.Cert.Stamp = ""; RebuildDoc();
                log.AppendLine($"  (확인용으로 도장을 지워) 도장 덮개 {_docContent.GetComponentsInChildren<Image>().Any(i => i.name == "StampCover")}");
                yield return Shot("day2_cert_no_stamp");
                V.Cert.Stamp = stamp; RebuildDoc();
                CloseDoc();
            }
            else log.AppendLine("2일차: DB·검역 소견서가 있는 방문자 없음");
            log.AppendLine(OverflowLog());
            File.WriteAllText(Path.Combine(dir, "artcheck_log.txt"), log.ToString());
            yield return new WaitForSeconds(0.5f);
            Application.Quit();
        }

        // ───────────── 제거·신고 잠김 확인 (-lockcheck <폴더>, C125) ─────────────
        // 실제 마우스 입력으로 누름: 켜진 때 → 판정됨 · 자물쇠 없음 / 잠긴 때(스토리 인물) → 그대로 · 자물쇠 보임. 화면 배치(머리글 숨김·로그 버튼 왼쪽)도 같은 장면으로 찍음
        IEnumerator LockCheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var log = new StringBuilder();
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            var mouse = InputSystem.AddDevice<Mouse>("LockCheckMouse");
            Vector2 mp = new(10, 10);
            int n = 0, fails = 0;
            IEnumerator Shot(string name, float wait = 0.3f)
            {
                yield return new WaitForSeconds(wait);
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, $"{++n:00}_{name}.png"));
                log.AppendLine($"shot {n:00}_{name}");
                yield return null;
            }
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
            void Press(string name) => _overlay.GetComponentsInChildren<Button>().First(b => b.name == name).onClick.Invoke();
            string State(string tag, Button b, GameObject cover) =>
                $"  {tag}: 보임 {b.gameObject.activeInHierarchy} / 누를 수 있음 {b.interactable} / 자물쇠 {(cover != null && cover.activeSelf ? "가림(안 보임)" : "보임")}";
            void Expect(bool ok, string what) { if (!ok) fails++; log.AppendLine($"  {(ok ? "통과" : "실패")} — {what}"); }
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
            log.AppendLine(State("제거", _killBtn, _killLock));
            Expect(_killBtn.interactable && _killLock.activeSelf, "1일차 제거 켜짐 · 자물쇠 안 보임");
            yield return Shot("day1_visitor_kill_on");
            int before = _ledger.Entries.Count;
            yield return Click(_killBtn);
            yield return new WaitForSeconds(0.2f);
            log.AppendLine($"  제거 클릭 → 판정됨 {_decided} / 판정 기록 {before}→{_ledger.Entries.Count}");
            Expect(_decided && _ledger.Entries.Count == before + 1, "1일차 제거 클릭 → 판정 기록 1건 늘어남");
            log.AppendLine(State("제거 (판정 뒤)", _killBtn, _killLock));
            yield return Shot("day1_kill_clicked");
            yield return Move(new Vector2(10, 10), false);
            // 2) 3일차 진00 (스토리 인물): 대사 뒤 제거 잠김 → 자물쇠 보임, 실제 클릭해도 그대로
            yield return StartDay("Day3");
            yield return SkipUntil(() => V.Story == "jin");
            while (_talking) { _talkSkip = true; yield return null; }
            yield return new WaitForSeconds(0.2f);
            log.AppendLine($"3일차 {_counter.text} 진00 (스토리 인물)");
            log.AppendLine(State("제거", _killBtn, _killLock));
            log.AppendLine($"  통과 누를 수 있음 {_passBtn.interactable} / 거부 누를 수 있음 {_denyBtn.interactable}");
            Expect(!_killBtn.interactable && !_killLock.activeSelf, "3일차 진00 제거 잠김 · 자물쇠 보임");
            yield return Shot("day3_jin_kill_locked");
            before = _ledger.Entries.Count;
            yield return Click(_killBtn);
            yield return new WaitForSeconds(0.2f);
            log.AppendLine($"  잠긴 제거 클릭 → 판정됨 {_decided} / 판정 기록 {before}→{_ledger.Entries.Count} / 판정 띠 {_verdictBand.gameObject.activeSelf}");
            Expect(!_decided && _ledger.Entries.Count == before, "잠긴 제거 클릭 → 그대로 (판정 없음)");
            yield return Shot("day3_jin_kill_locked_clicked");
            yield return Move(new Vector2(10, 10), false);
            // 3) 4일차: 신고 숨김, 제거 켜짐
            yield return StartDay("Day4");
            yield return SkipUntil(() => !IsStory(V));
            log.AppendLine($"4일차 {_counter.text} {Who(V)}");
            log.AppendLine(State("제거", _killBtn, _killLock));
            log.AppendLine(State("신고", _reportBtn, _reportLock));
            Expect(_killBtn.interactable && !_reportBtn.gameObject.activeInHierarchy, "4일차 제거 켜짐 · 신고 숨김");
            // 4) 5일차 일반 방문자: 신고·제거 켜짐 → 둘 다 자물쇠 없음 (C123 캡처 17과 같은 장면)
            yield return StartDay("Day5");
            yield return SkipUntil(() => !IsStory(V));
            log.AppendLine($"5일차 {_counter.text} {Who(V)}");
            log.AppendLine(State("제거", _killBtn, _killLock));
            log.AppendLine(State("신고", _reportBtn, _reportLock));
            Expect(_killBtn.interactable && _killLock.activeSelf && _reportBtn.interactable && _reportLock.activeSelf, "5일차 신고·제거 켜짐 · 자물쇠 안 보임");
            yield return Shot("day5_report_kill_on");
            // C130: 5일차 신고 버튼 기본 · 마우스 올림 (C124부터 이어진 확인)
            string Pic(Button b) => b.image == null ? "없음" : $"{(b.image.overrideSprite ?? b.image.sprite)?.name} 색 {b.image.canvasRenderer.GetColor()}";
            log.AppendLine($"  신고 기본: {Pic(_reportBtn)}");
            yield return Shot("day5_report_normal");
            Vector2 rp = RectTransformUtility.WorldToScreenPoint(null, _reportBtn.image.rectTransform.TransformPoint(_reportBtn.image.rectTransform.rect.center));
            yield return Move(rp, false);
            yield return Move(rp + new Vector2(3, 1), false);
            yield return new WaitForSeconds(0.2f);
            log.AppendLine($"  신고 올림: {Pic(_reportBtn)}");
            yield return Shot("day5_report_hover");
            before = _ledger.Entries.Count;
            yield return Click(_reportBtn);
            yield return new WaitForSeconds(0.2f);
            log.AppendLine($"  신고 클릭 → 판정됨 {_decided} / 판정 기록 {before}→{_ledger.Entries.Count}");
            Expect(_decided && _ledger.Entries.Count == before + 1, "5일차 신고 클릭 → 판정 기록 1건 늘어남");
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
                Expect(_decided && !_verdictBand.gameObject.activeSelf, "맞게 판정 → 판정 띠 안 보임");
                yield return Shot("band_correct_none", 0.5f);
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
                Expect(_verdictBand.gameObject.activeSelf && !BandText().Contains("정답"), "틀리게 판정 → 오답 띠 보임 · \"정답\" 글자 없음");
                yield return Shot("band_wrong", 0.5f);
            }
            else log.AppendLine("판정 띠 확인: 5일차가 먼저 끝남");
            log.AppendLine($"실패 {fails}건");
            log.AppendLine(OverflowLog());
            File.WriteAllText(Path.Combine(dir, "lockcheck_log.txt"), log.ToString());
            yield return new WaitForSeconds(0.5f);
            Application.Quit();
        }

        // ───────────── 서류 끌어 옮기기 확인 (-dragcheck <폴더>) ─────────────
        // 마우스 입력을 넣어 실제 UI 입력 경로로 확인 (C114): 끌기 → 놓은 자리 유지 · 짧게 누르기 → 확대 · 집기 그림 · 내려오는 중/대사 중/정산 창 안 끌림 · 새 방문자 다시 내려옴
        IEnumerator DragCheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var log = new StringBuilder();
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            var mouse = InputSystem.AddDevice<Mouse>("DragCheckMouse");
            Vector2 mp = new(10, 10);
            int fails = 0;
            IEnumerator Shot(string name, float wait)
            {
                yield return new WaitForSeconds(wait);
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, name + ".png"));
                log.AppendLine("shot " + name);
                yield return null;
            }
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
                if (hold != null) yield return Shot(hold, 0.1f);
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
                if (!ok) fails++;
                log.AppendLine($"  {what}: {(ok ? "OK" : "FAIL")} / {detail}");
            }
            void Press(string name) => _overlay.GetComponentsInChildren<Button>().First(b => b.name == name).onClick.Invoke();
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
                        bool s = t != null && t.gameObject.activeInHierarchy && TopHit(t.image.rectTransform);
                        if (!s) hidden++;
                        parts.Add($"{name} {(s ? "보임" : "안 보임")}");
                    }
                    return (hidden, string.Join(" · ", parts));
                }
                bool UnderHidden() => !_tray.gameObject.activeInHierarchy && (_thermoBtn == null || !_thermoBtn.gameObject.activeInHierarchy) && (_stethoBtn == null || !_stethoBtn.gameObject.activeInHierarchy);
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
                    while (_talking) { _talkSkip = true; yield return null; }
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
                    yield return Shot($"day{d}_closed", 0.2f);
                }
                log.AppendLine($"닫은 뒤 안 보인 것 합계 {hiddenTotal}");
                log.AppendLine($"FAIL {fails}");
                File.WriteAllText(Path.Combine(dir, "dragcheck_log.txt"), log.ToString());
                if (Array.IndexOf(Environment.GetCommandLineArgs(), "-stay") >= 0) yield break;
                yield return new WaitForSeconds(0.5f);
                Application.Quit();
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
            yield return Shot("00_drag_before", 0.1f);
            string atHeld = "";
            yield return Drag(a, a + step, "01_drag_holding", () => { scaleHeld = _smallDocs[0].localScale.x; dragging = Dm(0).Dragging; atHeld = At(); });
            log.AppendLine($"  끄는 중 서류 중심 {atHeld} / 놓은 뒤 {At()}");
            yield return new WaitForSeconds(ZoomTime + 0.1f);
            Check("끄는 동안 확대", dragging && Mathf.Approximately(scaleHeld, GrabScale), $"끄는 중 {dragging}, 배율 {scaleHeld:0.00}");
            Check("놓은 자리 유지", Pos(0) != p0 && !DocOpen && Mathf.Approximately(_smallDocs[0].localScale.x, 1f), $"자리 {p0} → {Pos(0)}, 놓은 뒤 배율 {_smallDocs[0].localScale.x:0.00}, 확대 열림 {DocOpen}");
            yield return Shot("02_drag_dropped", 0.2f);
            // 칸 밖으로 멀리 끌어도 서류 검토 칸 안에 남음
            a = Scr(0);
            yield return Drag(a, a + new Vector2(Screen.width, Screen.height));
            var tr = _tray.rect; var dr = _smallDocs[0];
            Vector3 lp = dr.localPosition;
            bool inside = lp.x + dr.rect.xMax <= tr.xMax + 1f && lp.y + dr.rect.yMax <= tr.yMax + 1f;
            Check("칸 밖으로 안 나감", inside && !DocOpen, $"자리 {Pos(0)}, 서류 오른쪽 위 {lp.x + dr.rect.xMax:0},{lp.y + dr.rect.yMax:0} / 칸 {tr.xMax:0},{tr.yMax:0}");
            yield return Shot("03_drag_clamped", 0.2f);
            // 2) 짧게 누르기 → 지금처럼 확대 (옮긴 자리에서 커짐)
            string p1 = Pos(0);
            yield return Click(Scr(0));
            yield return new WaitForSeconds(ZoomTime + 0.1f);
            Check("짧게 누르면 확대", DocOpen && Pos(0) == p1, $"확대 열림 {DocOpen}, 자리 {p1} → {Pos(0)}");
            yield return Shot("04_click_open", 0.1f);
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
            yield return Shot("06_grab_art_dropped", 0.1f);
            Ui.PutArt("doc_grab", null);
            // 4) 새 방문자: 내려오는 중에는 안 끌림 → 다 내려오면 처음 자리
            Decide(V.Correct);
            Next();
            yield return null;
            a = Scr(0);
            yield return Drag(a, a + step);
            yield return new WaitForSeconds(DropTime + DropStagger * 2 + 0.2f);
            Check("새 방문자 다시 내려옴 (내려오는 중 안 끌림)", Pos(0) == "0,0", $"{_counter.text} 자리 {Pos(0)}");
            yield return Shot("07_new_visitor_redrop", 0.1f);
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
                yield return Shot("10_day3_multi_docs_dragged", 0.2f);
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
                    yield return Shot("08_talking_drag_blocked", 0f);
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
                yield return Shot("09_settlement_drag_blocked", 0.1f);
            }
            else log.AppendLine($"  정산 창 확인 못 함: 창 {_overlay != null}, 서류 {_smallDocs.Count}");
            if (!multiChecked) { fails++; log.AppendLine("  3일차 서류 여러 장 끌기: FAIL / 서류 2장 이상인 방문자 못 만남"); }
            log.AppendLine($"FAIL {fails}");
            File.WriteAllText(Path.Combine(dir, "dragcheck_log.txt"), log.ToString());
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
                return $"색 ({c.r:0.00},{c.g:0.00},{c.b:0.00}) 자리 x {h.anchoredPosition.x:0} y {h.anchoredPosition.y:0}";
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
            log.AppendLine($"조정값 (VisitorWalk.cs): 입장 {VisitorWalk.EnterTime}초 걸음 {VisitorWalk.Steps}번 / 퇴장 검정 {VisitorWalk.FadeOutTime}초 · 왼쪽 {VisitorWalk.ExitTime}초 / 제거 멈춤 {VisitorWalk.ShotPause}초 · 아래 {VisitorWalk.DropTime}초");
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
            File.WriteAllText(Path.Combine(dir, "walkcheck_log.txt"), log.ToString());
            yield return new WaitForSeconds(0.5f);
            Application.Quit();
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
            File.WriteAllText(Path.Combine(dir, "portraitcheck_log.txt"), log.ToString());
            yield return new WaitForSeconds(0.5f);
            Application.Quit();
        }

        // ───────────── C146 2주차(6~10일차) 검사 시스템 확인 (-week2check <폴더>) ─────────────
        // 전체: ① 규칙표 항목마다 그 오류를 심은 방문자 → 원문 판정으로 눌러 맞음 · 다른 판정으로 눌러 틀림 (week2_rules_table.txt)
        //       ② 새 서류 · 도구가 처음 나오는 일차 (간이 6 · 온도계 7 · 범죄DB 9 · 정밀 · 청진기 10) + 일차마다 캡처
        //       ③ 5일차부터 맞게 처리하며 10일차 정산까지 진행
        // 한 장면만 (E9): -day N -visitor K [-kind 오류이름] [-stay]
        //   N일차 K번째 방문자를 띄우고 (kind를 주면 그 오류를 심은 방문자로 바꿈) 방문자 · 서류마다 · 도구 · 범죄 DB 캡처. -stay면 끄지 않고 그대로 둠
        IEnumerator Week2CheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var log = new StringBuilder();
            int n = 0, fails = 0;
            float settle = DropTime + DropStagger * 3 + 0.25f;
            IEnumerator Shot(string name, float wait = 0.3f)
            {
                yield return new WaitForSeconds(wait);
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, $"{++n:00}_{name}.png"));
                log.AppendLine($"shot {n:00}_{name}");
                yield return null;
            }
            void Expect(bool ok, string what) { if (!ok) fails++; log.AppendLine($"  {(ok ? "통과" : "실패")} — {what}"); }
            void Press(string name) => _overlay.GetComponentsInChildren<Button>().First(b => b.name == name).onClick.Invoke();
            Visitor Make(ErrorKind kind, int seed, Func<Visitor, bool> want = null)
            {
                var gen = new VisitorGenerator(_db, seed);
                for (int i = 0; i < 300; i++) { var v = gen.Generate(Day, kind); if (want == null || want(v)) return v; }
                return null;
            }
            void Show(Visitor v) { StopTalk(); _visitors[_vi] = v; ShowVisitor(); }
            void Enter(int day) { ChooseDay(day - 1); StartDay(); }
            // 화면에 그려진 글자 크기 (px): 자동 줄임 뒤 크기 × 화면 배율 (C153)
            static Text FindText(Transform root, string name, string parent = null) =>
                root == null ? null : root.GetComponentsInChildren<Text>(true).FirstOrDefault(t => t.name == name && (parent == null || t.transform.parent.name == parent));
            static string Px(Text t)
            {
                if (t == null) return "없음";
                int size = t.resizeTextForBestFit ? t.cachedTextGenerator.fontSizeUsedForBestFit : t.fontSize;
                return $"{Mathf.RoundToInt(size * t.transform.lossyScale.y)}px";
            }
            string Info(Visitor v) =>
                $"{Who(v)} 심은 오류 {v.Planted} → 정답 {Name(v.Correct)} ({Fmt.ErrorText(v.Reason)})" +
                (v.Cert != null && Day.HasVitals ? $" / 소견서 체온 {Fmt.Temp(v.Cert.TempX10)} · 다시 잰 체온 {Fmt.Temp(v.BodyTempX10)}" : "") +
                (v.Detail != null ? $" / 정밀: 폐활량 {v.Detail.Lung} · 청진기 다시 들으면 {(v.LungRecheckNormal ? "정상" : "그대로")}" : "") +
                (v.Violent ? $" / 폭력: \"{v.Line}\"" : "");

            yield return null;
            log.AppendLine($"[{DateTime.Now:HH:mm:ss}] seed {_seed} / 화면 {Screen.width}x{Screen.height} / 일차 {_days.Count}개");

            // ── 한 장면만 (-day N -visitor K [-kind]) ──
            int argDay = ArgInt("-day", 0);
            if (argDay >= 1 && argDay <= _days.Count)
            {
                // 시작 화면(일차 버튼) · 그 일차 안내 화면도 캡처 (C149)
                yield return Shot("start_screen", 0.3f);
                ChooseDay(argDay - 1);
                yield return Shot($"day{argDay}_intro", 0.3f);
                log.AppendLine($"  글자 크기 (C153): 안내 설명 {Px(FindText(_overlay, "Brief"))} · 안내 규칙 줄 {Px(FindText(_overlay, "Rule"))} · 위쪽 날짜 칸 {Px(_header)} \"{_header.text}\"");
                StartDay();
                _vi = Mathf.Clamp(ArgInt("-visitor", 1) - 1, 0, _visitors.Count - 1);
                string kindArg = ArgStr("-kind");
                if (kindArg != null && Enum.TryParse(kindArg, out ErrorKind kk)) _visitors[_vi] = Make(kk, _seed + _vi) ?? _visitors[_vi];
                ShowVisitor();
                while (_talking) { _talkSkip = true; yield return null; }
                string tag = $"day{Day.Day}_visitor{_vi + 1}";
                log.AppendLine($"{Day.DayLabel} {_counter.text}: {Info(V)}");
                yield return Shot(tag, settle);
                for (int i = 0; i < _docKinds.Count; i++)
                {
                    OpenDoc(i);
                    yield return Shot($"{tag}_doc_{GrabKey(_docKinds[i])}", ZoomTime + 0.3f);
                    if (_docKinds[i] == Doc.Cert)
                        log.AppendLine($"  글자 크기 (C153): 소견서 간이 칸 라벨 {Px(FindText(_docView, "Name", "Level0"))} · 간이 칸 값 {Px(FindText(_docView, "Soon", "Level0"))}");
                    bool toolShown = (_thermoBtn != null && _thermoBtn.gameObject.activeInHierarchy) || (_stethoBtn != null && _stethoBtn.gameObject.activeInHierarchy);
                    if (_thermoBtn != null || _stethoBtn != null) Expect(!toolShown, $"C156: {DocName(_docKinds[i])} 연 동안 온도계·청진기 숨김");
                    CloseDoc();
                    if (_thermoBtn != null) Expect(_thermoBtn.gameObject.activeInHierarchy, "C156: 서류 닫은 뒤 온도계 다시 보임");
                    if (_stethoBtn != null) Expect(_stethoBtn.gameObject.activeInHierarchy, "C156: 서류 닫은 뒤 청진기 다시 보임");
                }
                if (_thermoBtn != null)
                {
                    _thermoBtn.onClick.Invoke(); log.AppendLine($"  온도계: {_thermoText.text}"); yield return Shot($"{tag}_thermometer");
                    log.AppendLine($"  글자 크기 (C153): 온도계 버튼 제목 {Px(FindText(_thermoBtn.transform, "Title"))} · 결과 {Px(_thermoText)}" + (_stethoBtn != null ? $" · 청진기 버튼 제목 {Px(FindText(_stethoBtn.transform, "Title"))}" : ""));
                }
                if (_stethoBtn != null) { _stethoBtn.onClick.Invoke(); log.AppendLine($"  청진기: {_stethoText.text}"); yield return Shot($"{tag}_stethoscope"); }
                if (Day.HasCrimeDb) { _termTab = 2; RebuildTerminal(); yield return Shot($"{tag}_crimedb"); _termTab = 0; RebuildTerminal(); }
                log.AppendLine($"한 장면 실패 {fails}건");
                File.WriteAllText(Path.Combine(dir, "week2check_log.txt"), log.ToString());
                if (Array.IndexOf(Environment.GetCommandLineArgs(), "-stay") >= 0) yield break;
                yield return new WaitForSeconds(0.5f);
                Application.Quit();
                yield break;
            }

            // ── ① 규칙표: 항목마다 원문 판정 채점 ──
            var table = new StringBuilder();
            table.AppendLine("| 일차 | 항목 (심은 오류) | 원문 판정 | 게임 정답 | 원문 판정으로 누름 | 다른 판정으로 누름 | 결과 |");
            table.AppendLine("|:-:|---|:-:|:-:|:-:|:-:|:-:|");
            Verdict Want(ErrorKind k, Visitor v) => k switch
            {
                ErrorKind.None => Verdict.Pass,
                ErrorKind.OutsiderAppearance or ErrorKind.TempKill or ErrorKind.CriminalViolent => Verdict.Kill,
                ErrorKind.ForgedStamp or ErrorKind.CertStampForged => Verdict.Report,
                ErrorKind.TempFever => Day.Thermometer && Rules.TempNormal(v.BodyTempX10) ? Verdict.Pass : Verdict.Deny,
                ErrorKind.LungNoise => Day.Stethoscope && v.LungRecheckNormal ? Verdict.Pass : Verdict.Deny,
                _ => Verdict.Deny,
            };
            int rows = 0, rowFails = 0;
            for (int d = 6; d <= 10; d++)
            {
                Enter(d);
                var cases = new List<(ErrorKind k, string label, Func<Visitor, bool> want)> { (ErrorKind.None, "문제 없음", null) };
                foreach (var k in Day.Rules)
                {
                    if (k == ErrorKind.TempFever && Day.Thermometer)
                    {
                        cases.Add((k, "체온 37.1~40 · 온도계 다시 재면 정상", v => Rules.TempNormal(v.BodyTempX10)));
                        cases.Add((k, "체온 37.1~40 · 온도계 다시 재도 그대로", v => !Rules.TempNormal(v.BodyTempX10)));
                    }
                    else if (k == ErrorKind.LungNoise)
                    {
                        cases.Add((k, "폐잡음 애매 · 청진기 다시 들으면 정상", v => v.LungRecheckNormal));
                        cases.Add((k, "폐잡음 애매 · 청진기 다시 들어도 그대로", v => !v.LungRecheckNormal));
                    }
                    else cases.Add((k, k == ErrorKind.TempFever ? "체온 37.1~40 (온도계 없음)" : Fmt.ErrorText(k), null));
                }
                foreach (var (k, label, want) in cases)
                {
                    var v = Make(k, 1460 + d * 50 + rows, want);
                    if (v == null) { rowFails++; table.AppendLine($"| {d} | {label} | - | 방문자 못 만듦 | - | - | 실패 |"); continue; }
                    var w = Want(k, v);
                    Show(v);
                    Decide(w);
                    bool rightOk = _decided && _ledger.Entries.Last().Visitor == v && _ledger.Entries.Last().Correct;
                    var wrong = w == Verdict.Pass ? Verdict.Deny : Verdict.Pass;
                    Show(v);
                    Decide(wrong);
                    bool wrongOk = _decided && _ledger.Entries.Last().Visitor == v && !_ledger.Entries.Last().Correct;
                    bool reasonOk = w == Verdict.Pass ? v.Correct == Verdict.Pass : v.Reason == k;
                    bool ok = v.Correct == w && rightOk && wrongOk && reasonOk;
                    if (!ok) rowFails++;
                    rows++;
                    table.AppendLine($"| {d} | {label} | {Name(w)} | {Name(v.Correct)} | {(rightOk ? "맞음" : "틀림")} | {Name(wrong)} → {(wrongOk ? "틀림" : "맞음")} | {(ok ? "통과" : "실패")} |");
                }
                yield return null;
            }
            fails += rowFails;
            log.AppendLine($"① 규칙표 {rows}줄 · 실패 {rowFails} (week2_rules_table.txt)");
            File.WriteAllText(Path.Combine(dir, "week2_rules_table.txt"), table.ToString());

            // ── ② 새 서류 · 도구가 처음 나오는 일차 ──
            for (int d = 5; d <= 10; d++)
            {
                ChooseDay(d - 1);
                yield return Shot($"day{d}_intro", 0.3f);
                StartDay();
                Show(Make(ErrorKind.None, 7000 + d, v => d < 10 || v.Detail != null));
                yield return new WaitForSeconds(settle);
                bool vitals = Day.HasVitals && V.Cert != null, thermo = _thermoBtn != null, crime = _termTabs[2].gameObject.activeSelf, detail = _docKinds.Contains(Doc.Detail), stetho = _stethoBtn != null;
                log.AppendLine($"② {Day.DayLabel}: 간이 체온 칸 {vitals} · 온도계 {thermo} · 범죄 DB 탭 {crime} · 정밀 검역 소견서 {detail} · 청진기 {stetho} / 서류 [{string.Join(", ", _docKinds.Select(DocName))}]");
                Expect(vitals == d >= 6 && thermo == d >= 7 && crime == d >= 9 && detail == d >= 10 && stetho == d >= 10, $"{d}일차 처음 나오는 것 (간이 6 · 온도계 7 · 범죄DB 9 · 정밀 · 청진기 10)");
                if (d == 6)
                {
                    OpenDoc(_docKinds.IndexOf(Doc.Cert));
                    yield return Shot("day6_cert_simple", ZoomTime + 0.3f);
                    log.AppendLine($"  {Info(V)} / 소견서 칸 [{string.Join(", ", _cells.Where(c => c.Src == Source.Quarantine).Select(c => Fmt.FieldName(c.Field)))}]");
                    CloseDoc();
                }
                if (d == 7)
                {
                    foreach (bool normal in new[] { true, false })
                    {
                        Show(Make(ErrorKind.TempFever, 7100 + (normal ? 1 : 2), v => Rules.TempNormal(v.BodyTempX10) == normal));
                        yield return new WaitForSeconds(settle);
                        if (normal) { OpenDoc(_docKinds.IndexOf(Doc.Cert)); yield return Shot("day7_cert_fever", ZoomTime + 0.3f); CloseDoc(); }
                        _thermoBtn.onClick.Invoke();
                        log.AppendLine($"  {Info(V)} → 온도계 \"{_thermoText.text}\" / 안내 줄 \"{_inspectLine.text}\"");
                        Expect(_thermoText.text.Contains(normal ? "(정상)" : "(그대로)") && V.Correct == (normal ? Verdict.Pass : Verdict.Deny), $"7일차 온도계 다시 재기 → {(normal ? "정상 · 통과" : "그대로 · 거부")}");
                        yield return Shot(normal ? "day7_thermometer_normal" : "day7_thermometer_same");
                    }
                }
                if (d == 8) yield return Shot("day8_visitor");
                if (d == 9)
                {
                    Show(Make(ErrorKind.CriminalRecord, 9101));
                    yield return new WaitForSeconds(settle);
                    _termTab = 2; RebuildTerminal();
                    log.AppendLine($"  {Info(V)} / 범죄 DB: {Record?.CriminalRecord} · {Record?.Disposition}");
                    yield return Shot("day9_crimedb");
                    Show(Make(ErrorKind.CriminalViolent, 9102));
                    yield return new WaitForSeconds(settle);
                    log.AppendLine($"  {Info(V)}");
                    Expect(V.Correct == Verdict.Kill, "9일차 폭력적인 행동 → 사살");
                    _termTab = 2; RebuildTerminal();
                    yield return Shot("day9_violent");
                }
                if (d == 10)
                {
                    OpenDoc(_docKinds.IndexOf(Doc.Detail));
                    log.AppendLine($"  {Info(V)} / 주소 {Record?.Address}");
                    yield return Shot("day10_detail_cert", ZoomTime + 0.3f);
                    CloseDoc();
                    foreach (bool normal in new[] { true, false })
                    {
                        Show(Make(ErrorKind.LungNoise, 10100 + (normal ? 1 : 2), v => v.LungRecheckNormal == normal));
                        yield return new WaitForSeconds(settle);
                        if (normal) { OpenDoc(_docKinds.IndexOf(Doc.Detail)); yield return Shot("day10_detail_lung_ambiguous", ZoomTime + 0.3f); CloseDoc(); }
                        _stethoBtn.onClick.Invoke();
                        log.AppendLine($"  {Info(V)} → 청진기 \"{_stethoText.text}\"");
                        Expect(_stethoText.text == (normal ? "정상" : "폐잡음 그대로") && V.Correct == (normal ? Verdict.Pass : Verdict.Deny), $"10일차 청진기 다시 검사 → {(normal ? "정상 · 통과" : "그대로 · 거부")}");
                        yield return Shot(normal ? "day10_stethoscope_normal" : "day10_stethoscope_same");
                    }
                    // 서울 사람: 정밀 없음
                    Show(Make(ErrorKind.None, 10200, v => ResidentDatabase.IsSeoul(v.Pass.Address)));
                    yield return new WaitForSeconds(settle);
                    log.AppendLine($"  서울 사람 {Info(V)} / 서류 [{string.Join(", ", _docKinds.Select(DocName))}]");
                    Expect(!_docKinds.Contains(Doc.Detail) && V.Correct == Verdict.Pass, "10일차 서울 사람은 간이만 → 통과");
                }
            }

            // ── ③ 5일차부터 맞게 처리하며 10일차 정산까지 ──
            log.AppendLine("③ 5일차 → 10일차 진행");
            Enter(5);
            int lastDay = -1;
            bool reached = false;
            for (float until = Time.time + 240f; Time.time < until;)
            {
                yield return null;
                if (_overlay != null)
                {
                    var names = _overlay.GetComponentsInChildren<Button>().Select(b => b.name).ToList();
                    if (names.Contains("Start"))
                    {
                        if (Day.Day == 6 && lastDay != 6) yield return Shot("flow_day6_intro_after_day5", 0.2f);
                        lastDay = Day.Day;
                        Press("Start");
                        continue;
                    }
                    if (names.Contains("Next"))
                    {
                        string btn = OverlayButtons();
                        log.AppendLine($"  {Day.Day}일차 정산: 처리 {_ledger.Entries.Count}명 · 실수 {_ledger.Mistakes} · 버튼 \"{btn}\"");
                        if (Day.Day == _days[_days.Count - 1].Day)
                        {
                            reached = true;
                            Expect(btn.Contains("처음부터 다시"), "10일차 정산 = 마지막 (처음부터 다시)");
                            yield return Shot("flow_day10_settlement", 0.2f);
                            break;
                        }
                        Press("Next");
                        continue;
                    }
                    log.AppendLine($"  예상 못 한 창: {OverlayTexts()}");
                    break;
                }
                if (_talking) { _talkSkip = true; continue; }
                if (!_decided) Decide(IsStory(V) ? Verdict.Deny : V.Correct);
                else Next();
            }
            Expect(reached, "5일차 끝 → 6일차 시작 → 10일차 끝까지 진행");
            log.AppendLine($"실패 {fails}건");
            log.AppendLine(OverflowLog());
            File.WriteAllText(Path.Combine(dir, "week2check_log.txt"), log.ToString());
            yield return new WaitForSeconds(0.5f);
            Application.Quit();
        }

        // ───────────── C147 2주차 스토리 이벤트 확인 (-storycheck <폴더>) ─────────────
        // 전체: 경로 A~E를 6일차부터 10일차 정산까지 실제로 진행 (일반 방문자는 맞게 처리, 스토리 인물은 선택지 버튼을 눌러 고름)
        //       분기마다 캡처 · 정산마다 식량 · 엔딩 조건 · 저장 파일(save.json) 값 확인 → story_branch_table.txt
        //       경로 C는 9일차 시작 화면에서 저장 파일로 이어 하기(불러오기) 후 계속
        // 한 장면만 (E9): -day N [-han6 trade|refuse] [-kim7 1~3] [-park8 hide|nohide] [-food F] [-pick K] [-stay]
        //   N일차를 그 상태로 시작해 스토리 인물을 바로 띄움. -pick K면 K번째 선택지를 눌러 결과까지. -stay면 끄지 않음 (-pick 없이 -stay = 직접 고름)
        IEnumerator StoryCheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var log = new StringBuilder();
            int n = 0, fails = 0;
            IEnumerator Shot(string name, float wait = 0.3f)
            {
                yield return new WaitForSeconds(wait);
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, $"{++n:00}_{name}.png"));
                log.AppendLine($"shot {n:00}_{name}");
                yield return null;
            }
            void Expect(bool ok, string what) { if (!ok) fails++; log.AppendLine($"  {(ok ? "통과" : "실패")} — {what}"); }
            void Press(string name) => _overlay.GetComponentsInChildren<Button>().First(b => b.name == name).onClick.Invoke();
            void PressChoice(int k) => _choicePanel.GetComponentsInChildren<Button>().First(b => b.name == $"Choice{k}").onClick.Invoke();
            string Band() => _verdictWhy != null ? $"{_verdictText.text} / {_verdictWhy.text}" : _verdictText.text.Replace("\n", " / ");
            string BranchKey(string id) => id switch
            {
                Week2Story.Han6 => _w2.HanTrade == 1 ? "trade" : "refuse",
                Week2Story.Kim7 => "pick" + _w2.KimAnswer,
                Week2Story.Park8 => _w2.ParkHide == 1 ? "hide" : "nohide",
                Week2Story.Han9 => _w2.HanShare == 1 ? "share" : _w2.HanShare == 0 ? "noshare" : "reward",
                _ => "talk",
            };

            yield return null;
            log.AppendLine($"[{DateTime.Now:HH:mm:ss}] seed {_seed} / 화면 {Screen.width}x{Screen.height} / 일차 {_days.Count}개 / 저장 {_savePath}");

            // ── 한 장면만 ──
            int argDay = ArgInt("-day", 0);
            if (argDay >= 6 && argDay <= _days.Count)
            {
                ChooseDay(argDay - 1);
                var s = new Week2State();
                string h = ArgStr("-han6");
                if (h == "trade") { s.HanTrade = 1; s.Food += Week2Temp.HanTradeFood; } else if (h == "refuse") s.HanTrade = 0;
                int kim = ArgInt("-kim7", 0);
                if (kim >= 1 && kim <= 3) s.KimAnswer = kim;
                string p = ArgStr("-park8");
                if (p == "hide") s.ParkHide = 1; else if (p == "nohide") s.ParkHide = 0;
                s.Food = ArgInt("-food", s.Food);
                _w2 = s;
                StartDay();
                int at = _visitors.FindIndex(IsWeek2);
                log.AppendLine($"{Day.DayLabel} 시작 상태: {_w2} / 스토리 인물 {(at >= 0 ? $"{at + 1}번째 {_visitors[at].Pass.Name}" : "없음 (9일차 한00은 -han6 trade일 때만)")}");
                if (at >= 0)
                {
                    StopTalk(); _vi = at; ShowVisitor();
                    string tag = $"scene_day{Day.Day}_{V.Story}";
                    while (_talking && !ChoiceOpen && !_leaving) { _talkSkip = true; yield return null; }
                    int pick = ArgInt("-pick", 0);
                    if (ChoiceOpen)
                    {
                        yield return Shot(tag + "_choice");
                        if (pick >= 1)
                        {
                            PressChoice(pick);
                            yield return null;
                            while (_talking) { _talkSkip = true; yield return null; }
                            yield return Shot($"{tag}_{BranchKey(V.Story)}");
                        }
                    }
                    else yield return Shot($"{tag}_{BranchKey(V.Story)}", 0.2f);
                    log.AppendLine($"  띠 \"{Band()}\" / 상태: {_w2}");
                }
                File.WriteAllText(Path.Combine(dir, "storycheck_log.txt"), log.ToString());
                if (Array.IndexOf(Environment.GetCommandLineArgs(), "-stay") >= 0) yield break;
                yield return new WaitForSeconds(0.5f);
                Application.Quit();
                yield break;
            }

            // ── 경로 A~E: 6일차 → 10일차 정산 ──
            var table = new StringBuilder();
            table.AppendLine("| 경로 | 일차 | 인물 | 고른 선택 | 띠 (기록) | 정산 식량 | 정산 엔딩 조건 | 저장 파일 (식량 · 조건) | 결과 |");
            table.AppendLine("|:-:|:-:|---|---|---|:-:|---|---|:-:|");
            var paths = new (string name, int[] picks, int food, string cond)[]
            {
                ("A", new[] { 1, 1, 1, 1 }, 6, "동맹 1 · 벙커 1"),
                ("B", new[] { 1, 2, 1, 2 }, 8, "동맹 1 · 벙커 1 · 한00 사망"),
                ("C", new[] { 1, 3, 2, 0 }, 12, "동맹 1 · 동맹 2"),
                ("D", new[] { 2, 1, 2, 0 }, 10, "동맹 2"),
                ("E", new[] { 2, 2, 1, 0 }, 10, "벙커 1"),
            };
            var shotDone = new HashSet<string>();
            foreach (var (pname, picks, food, cond) in paths)
            {
                log.AppendLine($"── 경로 {pname} (6·7·8·9일차 선택 {string.Join("-", picks)}, 기대 식량 {food} · 조건 {cond})");
                ChooseDay(5);
                string lastPick = "", lastBand = "";
                bool done = false, loaded = false;
                for (float until = Time.time + 300f; Time.time < until;)
                {
                    yield return null;
                    if (_overlay != null)
                    {
                        var names = _overlay.GetComponentsInChildren<Button>().Select(b => b.name).ToList();
                        if (names.Contains("Start"))
                        {
                            if (pname == "C" && Day.Day == 9 && !loaded)
                            {
                                // 게임을 끄고 다시 켠 것처럼 상태를 비운 뒤 저장 파일로 이어 하기
                                loaded = true;
                                string before = _w2.ToString();
                                _w2 = new Week2State();
                                var save = SaveData.Load(_savePath);
                                Expect(save != null && !save.InDay && save.DayIndex == 8, "경로 C 9일차 시작 저장 파일 있음");
                                if (save != null) LoadGame(save);
                                log.AppendLine($"  9일차 시작에서 이어 하기: 전 [{before}] / 후 [{_w2}]");
                                Expect(_w2.ToString() == before, "경로 C 이어 하기 뒤 2주차 상태(식량 · 선택 · 조건) 같음");
                                continue;
                            }
                            lastPick = lastBand = "";
                            Press("Start");
                            if (Day.Day == 9)
                            {
                                bool han = _visitors.Any(v => v.Story == Week2Story.Han9);
                                log.AppendLine($"  9일차 방문자 {_visitors.Count}명, 한00 있음 {han}");
                                Expect(han == (_w2.HanTrade == 1), $"경로 {pname} 9일차 한00 등장 = 6일차 교환 ({_w2.HanTrade == 1})");
                            }
                            continue;
                        }
                        if (names.Contains("Next"))
                        {
                            int d = Day.Day;
                            bool last = d == _days[_days.Count - 1].Day;
                            bool shown = _overlay.GetComponentsInChildren<Text>().Any(x => x.name == "Week2" && x.text.Contains($"식량 {_w2.Food} ") && x.text.Contains(_w2.ConditionText));
                            Expect(shown, $"경로 {pname} {d}일차 정산에 식량 · 엔딩 조건 줄");
                            if (pname == "A" || (pname == "C" && d == 9)) yield return Shot($"{pname}_day{d}_settlement", 0.2f);
                            var sv = SaveData.Load(_savePath); // 마지막 방문자 뒤 자동 저장
                            bool saveOk = sv?.Week2 != null && sv.Week2.ToString() == _w2.ToString();
                            if (!last)
                            {
                                Press("Next"); // 다음 날 안내 화면 → 자동 저장
                                var sv2 = SaveData.Load(_savePath);
                                saveOk &= sv2?.Week2 != null && !sv2.InDay && sv2.DayIndex == d && sv2.Week2.ToString() == _w2.ToString();
                            }
                            Expect(saveOk, $"경로 {pname} {d}일차 저장 파일 2주차 상태 = 게임 상태{(last ? "" : " (다음 날 시작 저장 포함)")}");
                            string who = Week2Story.Speaker(Week2Story.Ids[d - 6]);
                            if (lastPick == "") { lastPick = "(오지 않음)"; lastBand = "-"; }
                            table.AppendLine($"| {pname} | {d} | {who} | {lastPick} | {lastBand} | {_w2.Food} | {_w2.ConditionText} | {(sv?.Week2 == null ? "없음" : $"{sv.Week2.Food} · {sv.Week2.ConditionText}")} | {(saveOk && shown ? "통과" : "실패")} |");
                            if (last)
                            {
                                Expect(_w2.Food == food && _w2.ConditionText == cond, $"경로 {pname} 10일차 끝 식량 {_w2.Food} (기대 {food}) · 조건 {_w2.ConditionText} (기대 {cond})");
                                done = true;
                                break;
                            }
                            continue;
                        }
                        log.AppendLine($"  예상 못 한 창: {OverlayTexts()}");
                        break;
                    }
                    if (ChoiceOpen)
                    {
                        int pk = picks[Day.Day - 6];
                        string key = $"day{Day.Day}_{V.Story}_choice";
                        Expect(!_passBtn.interactable && !_denyBtn.interactable && !_killBtn.interactable && !_nextBtn.gameObject.activeSelf, $"{Day.Day}일차 {V.Pass.Name} 선택지 동안 판정 · 다음 버튼 잠김");
                        if (shotDone.Add(key)) yield return Shot(key);
                        lastPick = $"{pk}) {Week2Story.Get(V.Story, _w2).Choices[pk - 1]}";
                        PressChoice(pk);
                        continue;
                    }
                    if (_leaving && IsWeek2(V))
                    {
                        // 10일차 정부여자: 선택 없이 말한 뒤 스스로 나감
                        if (lastPick == "")
                        {
                            lastPick = "(선택 없음)"; lastBand = "홍보 후 스스로 나감";
                            log.AppendLine($"  {Day.Day}일차 {V.Pass.Name}: 대사 {_logContent.childCount}줄 → 스스로 나감 / {_w2}");
                            if (shotDone.Add("day10_gov10")) yield return Shot("day10_gov10_talk", 0.2f);
                        }
                        continue;
                    }
                    if (_talking) { _talkSkip = true; continue; }
                    if (IsWeek2(V) && _decided && _nextBtn.gameObject.activeSelf)
                    {
                        if (lastPick == "") lastPick = "(선택 없음)";
                        lastBand = Band();
                        string key = $"day{Day.Day}_{V.Story}_{BranchKey(V.Story)}";
                        log.AppendLine($"  {Day.Day}일차 {V.Pass.Name}: {lastPick} → {lastBand} / {_w2}");
                        if (shotDone.Add(key)) yield return Shot(key);
                        Next();
                        continue;
                    }
                    if (!_decided) Decide(V.Correct);
                    else Next();
                }
                Expect(done, $"경로 {pname} 6일차 → 10일차 정산까지 진행");
            }
            File.WriteAllText(Path.Combine(dir, "story_branch_table.txt"), table.ToString());
            log.AppendLine($"실패 {fails}건");
            log.AppendLine(OverflowLog());
            File.WriteAllText(Path.Combine(dir, "storycheck_log.txt"), log.ToString());
            yield return new WaitForSeconds(0.5f);
            Application.Quit();
        }

        // ───────────── C151 스토리 인물 DB 칸 · 예약 초상 확인 (-storydbcheck <폴더>) ─────────────
        // ① 1·2주차 스토리 인물마다 그 장면을 띄워 주민등록 DB 칸(9일차~ 범죄 DB 칸도)에 "검색 결과 없음" 글자가 없는지 + 캡처
        // ② 1~10일차 일반 방문자를 seed 여러 개(기본 100, -seeds K)로 뽑아 스토리 초상 번호가 나온 횟수 (얼굴 · 통행증 사진 · 주민 DB)
        // 한 장면만 (E9): -day N [-story kang|jin|kang_thanks|kang_forged|han6|kim7|park8|han9|gov10] [-stay]
        //   N일차 그 스토리 인물을 띄워 DB 칸을 보여 줌 (뽑기 확인도 N일차만). -stay면 끄지 않음
        IEnumerator StoryDbCheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var log = new StringBuilder();
            int n = 0, fails = 0;
            IEnumerator Shot(string name, float wait = 0.3f)
            {
                yield return new WaitForSeconds(wait);
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, $"{++n:00}_{name}.png"));
                log.AppendLine($"shot {n:00}_{name}");
                yield return null;
            }
            void Expect(bool ok, string what) { if (!ok) fails++; log.AppendLine($"  {(ok ? "통과" : "실패")} — {what}"); }
            string TermText() => string.Join(" / ", _termContent.GetComponentsInChildren<Text>().Select(x => x.text.Replace("\n", " ")).Where(x => x != ""));
            bool NoneShown() => _termContent.GetComponentsInChildren<Text>().Any(x => x.text.Contains("검색 결과 없음"));

            yield return null;
            int argDay = ArgInt("-day", 0);
            string argStory = ArgStr("-story");
            bool stay = Array.IndexOf(Environment.GetCommandLineArgs(), "-stay") >= 0;
            log.AppendLine($"[{DateTime.Now:HH:mm:ss}] 화면 {Screen.width}x{Screen.height} / 일차 {_days.Count}개 / 예약 초상 [{string.Join(", ", Portraits.Reserved.OrderBy(x => x))}]");

            // ── ① 스토리 인물 장면 DB 칸 ──
            var scenes = new (int day, string jin, int hanTrade, string story)[]
            {
                (3, null, -1, "kang"), (3, null, -1, "jin"),
                (4, "거부", -1, VisitorGenerator.KangThanks), (4, "통과", -1, VisitorGenerator.KangForged),
                (6, null, -1, Week2Story.Han6), (7, null, -1, Week2Story.Kim7), (8, null, -1, Week2Story.Park8),
                (9, null, 1, Week2Story.Han9), (10, null, -1, Week2Story.Gov10),
            };
            var storyPortraits = new HashSet<int>();
            log.AppendLine("── ① 스토리 인물 장면 DB 칸");
            foreach (var (day, jin, hanTrade, story) in scenes)
            {
                if (argDay > 0 && day != argDay) continue;
                if (argStory != null && story != argStory) continue;
                if (day > _days.Count) continue;
                StopTalk();
                ChooseDay(day - 1);
                _jinChoice = jin;
                _w2 = new Week2State();
                if (hanTrade == 1) { _w2.HanTrade = 1; _w2.Food += Week2Temp.HanTradeFood; }
                StartDay();
                int at = _visitors.FindIndex(v => v.Story == story);
                if (at < 0) { Expect(false, $"{day}일차 {story} 없음"); continue; }
                StopTalk(); _vi = at; ShowVisitor();
                storyPortraits.Add(V.Face.Portrait);
                string who = V.Pass.Name;
                _termTab = 0; RebuildTerminal();
                yield return Shot($"day{day}_{story}_db", 0.4f); // 지운 칸이 실제로 사라진 뒤 (캡처한 화면의 글자로 확인)
                bool none = NoneShown();
                string text = TermText();
                Expect(V.Story == story && !none, $"{day}일차 {who} ({story}, 초상 p{V.Face.Portrait:00}) 주민등록 DB 칸 \"검색 결과 없음\" 없음 [{text}]");
                if (Day.HasCrimeDb)
                {
                    _termTab = 2; RebuildTerminal();
                    yield return Shot($"day{day}_{story}_crimedb", 0.2f);
                    none = NoneShown(); text = TermText();
                    Expect(V.Story == story && !none, $"{day}일차 {who} ({story}) 범죄 DB 칸 \"검색 결과 없음\" 없음 [{text}]");
                    _termTab = 0; RebuildTerminal();
                }
            }
            if (argDay > 0 && stay) { File.WriteAllText(Path.Combine(dir, "storydbcheck_log.txt"), log.ToString()); yield break; }

            // ── ② 예약 초상: 스토리 인물 초상 번호 = 예약 목록, 일반 방문자 · 주민 DB에 0회 ──
            log.AppendLine("── ② 예약 초상");
            var story2 = new HashSet<int> { _db.FindByName(ResidentDatabase.KangName).Face.Portrait, _db.FindByName(ResidentDatabase.JinName).Face.Portrait };
            foreach (var id in Week2Story.Ids) story2.Add(Week2Story.Portrait(id));
            story2.UnionWith(storyPortraits);
            log.AppendLine($"  스토리 인물 초상 [{string.Join(", ", story2.OrderBy(x => x))}]");
            Expect(story2.IsSubsetOf(Portraits.Reserved), "스토리 인물 초상 번호가 모두 예약 목록에 있음");
            var dbHit = _db.All.Where(r => r.Name != ResidentDatabase.KangName && r.Name != ResidentDatabase.JinName && story2.Contains(r.Face.Portrait)).ToList();
            Expect(dbHit.Count == 0, $"주민 DB(스토리 인물 빼고 {_db.All.Count() - 2}명) 스토리 초상 {dbHit.Count}명 {string.Join(" ", dbHit.Select(r => $"{r.Name}:p{r.Face.Portrait:00}"))}");
            // 예약 전(빈 목록) DB와 비교: 초상이 바뀐 주민 수 · 나이 범위 밖 초상을 받은 주민
            var savedRes = Portraits.Reserved.ToList();
            Portraits.Reserved.Clear();
            var db0 = ResidentDatabase.Generate(seed: 2050);
            Portraits.Reserved.UnionWith(savedRes);
            var changed = _db.All.Where(r => db0.FindByName(r.Name).Face.Portrait != r.Face.Portrait).ToList();
            log.AppendLine($"  예약 전과 초상이 바뀐 주민 {changed.Count}명: {string.Join(" ", changed.Select(r => $"{r.Name}({Portraits.Age(r.BirthDate)}{(Portraits.IsMale(r.ResidentId) ? "남" : "여")}) p{db0.FindByName(r.Name).Face.Portrait:00}→p{r.Face.Portrait:00}"))}");
            var off = _db.All.Where(r => { var e = Portraits.Get(r.Face.Portrait); int a = Portraits.Age(r.BirthDate); return a < e.MinAge || a > e.MaxAge; }).ToList();
            var off0 = db0.All.Where(r => { var e = Portraits.Get(r.Face.Portrait); int a = Portraits.Age(r.BirthDate); return a < e.MinAge || a > e.MaxAge; }).ToList();
            log.AppendLine($"  나이 범위 밖 초상 주민: 예약 전 {off0.Count}명 → 지금 {off.Count}명 {string.Join(" ", off.Select(r => $"{r.Name}({Portraits.Age(r.BirthDate)}) p{r.Face.Portrait:00}"))}");

            int seeds = Mathf.Max(1, ArgInt("-seeds", 100));
            int total = 0, faceHit = 0, photoHit = 0;
            var perDay = new StringBuilder();
            foreach (var d in _days)
            {
                if (argDay > 0 && d.Day != argDay) continue;
                int dayTotal = 0, dayHit = 0;
                for (int s = 1; s <= seeds; s++)
                    foreach (var (jinPassed, jinDenied, trade) in new[] { (false, false, -1), (true, false, 1), (false, true, 0) })
                    {
                        var w2 = new Week2State { HanTrade = trade };
                        var list = new VisitorGenerator(_db, s * 31 + d.Day) { JinPassed = jinPassed, JinDenied = jinDenied, Story = w2 }.GenerateDay(d);
                        foreach (var v in list.Where(v => v.Story == null))
                        {
                            dayTotal++;
                            bool f = story2.Contains(v.Face.Portrait), p = story2.Contains(v.Pass.Photo.Portrait);
                            if (f) faceHit++;
                            if (p) photoHit++;
                            if (f || p) dayHit++;
                        }
                    }
                total += dayTotal;
                perDay.AppendLine($"  {d.Day}일차: 일반 방문자 {dayTotal}명, 스토리 초상 {dayHit}회");
            }
            log.Append(perDay);
            Expect(total > 0 && faceHit == 0 && photoHit == 0, $"일반 방문자 {total}명 (seed 1~{seeds} × 진00·한00 분기 3가지) 스토리 초상: 얼굴 {faceHit}회 · 통행증 사진 {photoHit}회");

            log.AppendLine($"실패 {fails}건");
            log.AppendLine(OverflowLog());
            File.WriteAllText(Path.Combine(dir, "storydbcheck_log.txt"), log.ToString());
            if (stay) yield break;
            yield return new WaitForSeconds(0.5f);
            Application.Quit();
        }

        static string ArgStr(string key)
        {
            var a = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(a, key);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
        }

        static int ArgInt(string key, int def) => int.TryParse(ArgStr(key), out int v) ? v : def;
    }
}
