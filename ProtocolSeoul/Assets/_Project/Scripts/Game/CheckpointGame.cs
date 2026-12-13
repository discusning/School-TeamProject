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
        //   C165: C161 서류 탭 줄(10번 그림)은 화면에 안 씀 — 서류는 플레이어가 작은 서류를 직접 클릭·끌어서 펼침 (사용자 12/01). doc_tab_* png는 프로젝트에 남김
        static RectInt CertR => ReceivedArt.CertRect;
        static Sprite CertArt => Ui.ArtPart(ReceivedArt.Name("cert", ReceivedArt.Cert), CertR.x, CertR.y, CertR.width, CertR.height);
        // 검역 소견서 그림 안 자리 (원본 1536×1024 px → 잘라 낸 그림 기준 비율 x0, y0, x1, y1. y는 아래가 0)
        static Vector4 CertBox(float x0, float y0, float x1, float y1) =>
            new((x0 - CertR.x) / CertR.width, 1f - (y1 - CertR.y) / CertR.height, (x1 - CertR.x) / CertR.width, 1f - (y0 - CertR.y) / CertR.height);

        // C188 (4차 회의 261201 버그 2 "도장 이미지가 보이지 않는다"): 도장 이미지 = 받은 검역 소견서 그림(12번)의 도장 (빨간 원 + 십자, 원본 x 737~965 · y 620~845).
        //   도장 그림 파일이 따로 오면 이 한 곳만 바꿈. 원 밖 종이는 원 모양 가림(Mask)으로 자름. 도장 글자(위조 판정용)는 그 위에 씀
        static Sprite StampArt => Ui.ArtPart(ReceivedArt.Name("cert", ReceivedArt.Cert), 737, 620, 228, 225);
        const float StampArtAlpha = 0.5f; // 펼친 서류: 글자 뒤 도장 그림 진하기 (가정)
        static readonly Color StampTextEdge = new(0.93f, 0.88f, 0.78f, 0.9f); // 도장 글자 테두리 (종이 색)
        static RectTransform AddStampArt(Transform parent, float x0, float y0, float x1, float y1, float alpha)
        {
            var art = StampArt;
            if (art == null) return null;
            var fit = Ui.Fit(parent, "StampArt", x0, y0, x1, y1, 228f / 225f);
            var mask = Ui.Circle(fit, "Mask", 0, 0, 1, 1, Color.white);
            mask.raycastTarget = false;
            mask.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            var img = Ui.Picture(mask.transform, "Art", 0, 0, 1, 1, art);
            img.color = new Color(1f, 1f, 1f, alpha);
            img.raycastTarget = false;
            return (RectTransform)fit.parent; // Ui.Fit 바깥 칸 "StampArt"
        }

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

        // 신고·사살 버튼에 받은 그림을 씀. 글자는 그림 가운데 회색 글줄 칸 (그림 기준 x 0.368~0.773, y 0.378~0.576. C181부터 글자 칸 y 0.29~0.665)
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
            // C181: 글줄 칸(높이 0.378~0.576)만 쓰면 글자가 15px → 칸 위아래로 넓혀 최소 20px (기준 X23). 가로는 글줄 칸 그대로 (아이콘 · 자물쇠 안 덮음)
            tr.anchorMin = new Vector2(0.368f, 0.29f); tr.anchorMax = new Vector2(0.773f, 0.665f);
            tr.offsetMin = tr.offsetMax = Vector2.zero;
            Ui.Shrink(t, 20);
            t.gameObject.AddComponent<Shadow>().effectColor = new Color(0f, 0f, 0f, 0.7f);
            return cover;
        }
        const float PassAspect = 1536f / 1024f, DbAspect = ReceivedArt.DbW / ReceivedArt.DbH; // 주민등록 DB 그림 1448×1086 (C161)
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
        //   대사만 하는 인물 (3일차 강00 귓속말 · 4일차 강00의 사례): 판정 없음. 대사가 끝나면 스스로 나감 → 나간 뒤 다음 방문자 버튼 (C188)
        //   C188 (4차 회의 261201): 모든 스토리 인물은 앞 방문자 처분 뒤 버튼 없이 들어옴 (강제 진입, ReadyNext)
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
        // C191 (4차 회의 261201 안건 2 "스토리 중에는 대화만 누를 수 있게 하고 다른 버튼은 비활성화"): 서류 검토 · 단말기 · 판정 영역 전체를
        //   CanvasGroup으로 비활성 (버튼이 비활성 색이 되고 클릭이 닿지 않음). 대화창(다음 줄) · 대화 로그 버튼 · 선택지는 NPC 영역이라 그대로
        //   포커스 연출(페이드 · 확대)은 김도경 애니메이션을 받은 뒤 따로
        readonly List<CanvasGroup> _talkGroups = new();
        void SetTalking(bool on)
        {
            _talking = on;
            if (on) { SetVerdictButtons(false); SetInspect(false); }
            foreach (var b in _termTabs) b.interactable = !on;
            foreach (var g in _talkGroups) if (g != null) g.interactable = !on;
        }

        void StopTalk()
        {
            if (_talkCo != null) StopCoroutine(_talkCo);
            _talkCo = null;
            StopLeave();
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
            // C159: 판정 띠(체크 · X 그림) · 도장 소리 · 다음 방문자 버튼 없음. 4일차 강00의 사례처럼 대사가 끝나면 스스로 나감.
            //   결과(식량 · 엔딩 조건)는 정산 화면 이야기 줄 · 식량 줄에만 나옴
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
                Week2Story.Apply(V.Story, pick, _w2);
            }
            if (TalkOnly(V) || IsWeek2(V))
            {
                if (IsWeek2(V) && TalkOnly(V)) Week2Story.Apply(V.Story, -1, _w2); // 10일차 정부여자: 들은 것만 기록
                // 대사가 끝나면 스스로 나감 (잠금은 나갈 때까지 유지)
                _leaving = true;
                yield return new WaitForSeconds(LeaveDelay);
                if (_walkOn) { StopWalk(); yield return ExitWalk(false); } // 대사만 하는 인물도 검정이 되며 왼쪽으로 나감 (C120)
                _talkCo = null;
                _leaving = false;
                SetTalking(false);
                // C188 (4차 회의 261201 버그 4): 나간 뒤 바로 다음 방문자를 들이지 않고 "다음 방문자" 버튼을 띄움 (전에는 버튼 없이 다음 방문자가 들어옴)
                ReadyNext();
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
        float _dropT; // C167: 지금 떨어지는 서류의 시각 (초)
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
            string dbTabCheck = ArgStr("-dbtabcheck"); // C161 DB 칸 3상태 · C165 서류 직접 펼침·떨어짐 가림·범죄 DB 확인. -day N -visitor K (-kind 오류) 로 한 장면만, -alldays 1~10일차
            string leaveCheck = ArgStr("-leavecheck"); // C169 스토리 장면 마지막 대사 → 인물 나감 프레임 · 소리 기록. -scene 이름 (-stay) 으로 한 장면만
            string dateCheck = ArgStr("-datecheck"); // C175 검사 모드 날짜 칸 대조 · 서류끼리 대조. -day N -visitor K (-stay) 로 한 장면만
            string certCheck = ArgStr("-certcheck"); // C178 검역 소견서 판정 기준 (경계값 표 · 1주차 서류 확인 · 간이 검사 · 온도계 1회). -day N -visitor K (-kind 오류 -temp -pulse -sys -body -thermo 횟수 -stay) 로 한 장면만
            string birthCheck = ArgStr("-birthcheck"); // C177 방문자 출생년 1950~2046 · 아이·노인 초상 · 사살 글자. -day N -visitor K (-age kid|old -portrait P -stay) 로 한 장면만
            string menuCheck = ArgStr("-menucheck"); // C187 메인 메뉴 · ESC 메뉴(저장 · 처음으로 · 나가기) · 저장 → 종료 → 이어 하기. -day N -visitor K (-stay) 로 그 장면에서 저장
            string judgeCheck = ArgStr("-judgecheck"); // C188 4차 회의 버그 확인 (오판 처리 · 9일차 범죄 이력 · 10일차 정밀 없음 · 도장 이미지). -day N -visitor K (-stay) 로 한 장면만
            string ruleCheck = ArgStr("-rulecheck"); // C189 4차 회의 판정 규칙 3개 (검역 소견서 검사일 오늘 · DB 미등록 사살 · 방문자당 불일치 1항목). -day N -visitor K (-seeds S -stay) 로 한 장면만
            string contrastCheck = ArgStr("-contrastcheck"); // C190 대조 상호작용 (매뉴얼 항목 → 테이블 → 로그 "~가 없다" · "~가 다르다"). -day N -visitor K (-kind 오류 -seeds S -stay) 로 한 장면만
            string screenCheck = ArgStr("-screencheck"); // C191 4차 회의 화면 표시 5건 (방문자 수 칸 · 사진 가운데 · "N주차 N일" · 스토리 대사 중 버튼 비활성 · 실루엣 반전). -day N -visitor K (-stay) 로 한 장면만
            string slotCheck = ArgStr("-slotcheck"); // C196 저장 칸 여러 개 · 불러오기 (메인 메뉴 · ESC 메뉴). -day N -visitor K -visitor2 K2 (-stay) 로 그 장면에서 저장
            bool checkRun = shots != null || keyCheck != null || check != null || dayCheck != null || dragCheck != null || uiCheck != null || lockCheck != null || artCheck != null || portraitCheck != null || week2Check != null || storyCheck != null || storyDbCheck != null || dbTabCheck != null || dateCheck != null || birthCheck != null || certCheck != null || menuCheck != null || judgeCheck != null || ruleCheck != null || contrastCheck != null || screenCheck != null || slotCheck != null;
            // 메인 메뉴 · ESC 메뉴 (4차 회의 261201 안건 5, C187): 실제 플레이와 -menucheck만. 예전 확인 실행은 일차 선택 화면부터 그대로
            bool mainMenu = !checkRun || menuCheck != null || slotCheck != null;
            _escMenuOn = mainMenu;
            _walkOn = !checkRun; // 예전 확인 실행은 움직임 없이 (초상이 늘 제자리에 보이는 기준)
            checkRun |= walkCheck != null || leaveCheck != null; // -leavecheck는 실제 게임처럼 입장 · 퇴장 움직임을 켬
            _autoChoice = checkRun && storyCheck == null && leaveCheck == null; // 다른 확인 실행은 2주차 선택지를 첫 번째로 자동 선택
            _savePath = ArgStr("-savefile")
                ?? (!checkRun ? SaveData.DefaultPath
                    : check != null ? Path.Combine(check, "save.json")
                    : storyCheck != null ? Path.Combine(storyCheck, "save.json")
                    : menuCheck != null ? Path.Combine(menuCheck, "save.json")
                    : screenCheck != null ? Path.Combine(screenCheck, "save.json")
                    : slotCheck != null ? Path.Combine(slotCheck, "save.json")
                    : null);
            if (menuCheck != null || judgeCheck != null || ruleCheck != null || contrastCheck != null || screenCheck != null || slotCheck != null) Application.runInBackground = true;
            if (check != null || dayCheck != null || keyCheck != null || dragCheck != null || uiCheck != null || lockCheck != null || artCheck != null || walkCheck != null || portraitCheck != null || week2Check != null || storyCheck != null || storyDbCheck != null || dbTabCheck != null || leaveCheck != null || dateCheck != null || birthCheck != null || certCheck != null) Application.runInBackground = true;
            // 시작 화면 (4차 회의 261124 A2·안건 4): 일차를 골라 그 일차부터 시작. 저장 파일이 있으면 이어 하기도 같이
            // 자동 촬영(-shots)은 지금처럼 1일차 안내 화면부터
            if (shots != null) ShowDayIntro();
            else if (mainMenu) ShowMainMenu();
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
            else if (dbTabCheck != null) StartCoroutine(DbTabCheckRun(dbTabCheck));
            else if (leaveCheck != null) StartCoroutine(LeaveCheckRun(leaveCheck));
            else if (dateCheck != null) StartCoroutine(DateCheckRun(dateCheck));
            else if (birthCheck != null) StartCoroutine(BirthCheckRun(birthCheck));
            else if (certCheck != null) StartCoroutine(CertCheckRun(certCheck));
            else if (menuCheck != null) StartCoroutine(MenuCheckRun(menuCheck));
            else if (judgeCheck != null) StartCoroutine(JudgeCheckRun(judgeCheck));
            else if (ruleCheck != null) StartCoroutine(RuleCheckRun(ruleCheck));
            else if (contrastCheck != null) StartCoroutine(ContrastCheckRun(contrastCheck));
            else if (screenCheck != null) StartCoroutine(ScreenCheckRun(screenCheck));
            else if (slotCheck != null) StartCoroutine(SlotCheckRun(slotCheck));
        }

        // ───────────── 메인 메뉴 (새 게임 · 이어 하기 · 종료, 4차 회의 261201 안건 5, C187) ─────────────
        // 새 게임 → 일차 선택 화면 (QA가 원하는 일차부터, 가정). 이어 하기 → 저장 파일의 일차 · 방문자부터. 옵션 메뉴 없음 (회의 결정)
        bool _inMenu; // 메인 메뉴 · 일차 선택 화면이 떠 있음 → ESC 메뉴를 열지 않음

        SaveData LoadSave()
        {
            var save = SaveData.Load(_savePath);
            return save != null && save.DayIndex < _days.Count ? save : null;
        }

        static string SaveWhere(SaveData s) => s.InDay
            ? (s.VisitorIndex >= s.VisitorCount ? $"{Fmt.DayName(s.DayIndex + 1)} 정산" : $"{Fmt.DayName(s.DayIndex + 1)} · {s.VisitorIndex + 1}번째 방문자") // C191: "N주차 N일", 방문자 수(전체 몇 명) 뺌
            : $"{Fmt.DayName(s.DayIndex + 1)} 시작";

        // C196: 메인 메뉴 4버튼 (새 게임 · 이어 하기 · 불러오기 · 종료). 이어 하기 = 자동 저장 · 저장 칸 중 가장 최근 파일
        void ShowMainMenu()
        {
            int latest = LatestSlot();
            var save = latest < 0 ? null : LoadSlot(latest);
            bool any = save != null || Enumerable.Range(0, SlotCount + 1).Any(k => LoadSlot(k) != null);
            var o = OpenOverlay();
            _inMenu = true;
            _slotRoot = null;
            var panel = Ui.Box(o, "Panel", 0.3f, 0.1f, 0.7f, 0.9f, Ui.Booth);
            var t = panel.transform;
            Ui.Shrink(Ui.Label(t, "Title", 0.05f, 0.84f, 0.95f, 0.96f, "프로토콜: 서울 생존 구역", 52, Ui.Light, TextAnchor.MiddleCenter), 30);
            Ui.Button(t, "NewGame", 0.2f, 0.69f, 0.8f, 0.81f, "새 게임", Ui.PassGreen, Color.white, 36, () => ShowStartScreen(true));
            var cont = Ui.Button(t, "Continue", 0.2f, 0.54f, 0.8f, 0.66f, "이어 하기", new Color(0.25f, 0.35f, 0.55f), Color.white, 36, () => { if (save != null) LoadGame(save); });
            cont.interactable = save != null;
            if (save == null) cont.GetComponent<Image>().color = Ui.Disabled;
            Ui.Shrink(Ui.Label(t, "Where", 0.05f, 0.42f, 0.95f, 0.53f,
                save == null ? "저장된 게임 없음" : $"가장 최근: {SlotName(latest)} · {SaveWhere(save)}\n저장 {save.SavedAt}", 26, save == null ? new Color(0.7f, 0.7f, 0.7f) : Ui.Pick, TextAnchor.MiddleCenter), 20);
            var load = Ui.Button(t, "Load", 0.2f, 0.27f, 0.8f, 0.39f, "불러오기", new Color(0.3f, 0.4f, 0.45f), Color.white, 36, () => ShowSlotList(false, ShowMainMenu));
            load.interactable = any;
            if (!any) load.GetComponent<Image>().color = Ui.Disabled;
            Ui.Button(t, "Quit", 0.2f, 0.08f, 0.8f, 0.2f, "종료", new Color(0.35f, 0.3f, 0.3f), Color.white, 36, QuitGame);
        }

        // ───────────── 저장 칸 (C196, 쯔꾸르식 세이브 · 로드) ─────────────
        // 칸 0 = 자동 저장 (예전 save.json 그대로, 일차 시작 · 방문자 처리 뒤 덮어씀). 칸 1~3 = 직접 저장 (ESC 메뉴 저장만 씀, 자동 저장이 덮어쓰지 않음)
        // 파일: 자동 저장 파일과 같은 폴더의 save_slot1~3.json. 저장 파일을 쓰지 않는 확인 실행(_savePath null)에는 칸 없음
        const int SlotCount = 3;

        string SlotPath(int k) => _savePath == null ? null
            : k == 0 ? _savePath
            : Path.Combine(Path.GetDirectoryName(_savePath) ?? "", $"save_slot{k}.json");

        SaveData LoadSlot(int k)
        {
            var s = SaveData.Load(SlotPath(k));
            return s != null && s.DayIndex < _days.Count ? s : null;
        }

        static string SlotName(int k) => k == 0 ? "자동 저장" : $"칸 {k}";

        // 자동 저장 · 칸 1~3 중 파일을 가장 최근에 쓴 칸 (없으면 -1)
        int LatestSlot()
        {
            int best = -1;
            DateTime bestAt = DateTime.MinValue;
            for (int k = 0; k <= SlotCount; k++)
            {
                if (LoadSlot(k) == null) continue;
                var at = File.GetLastWriteTimeUtc(SlotPath(k));
                if (best < 0 || at > bestAt) { best = k; bestAt = at; }
            }
            return best;
        }

        // 칸 글: "N주차 N일 · K번째 방문자 · 저장 시각". 빈 칸은 "비어 있음"
        // 가정: 전체 방문자 수(M)는 뺌 — 4차 회의 261201 안건 2 "방문자 수 표시는 뺀다" · C191 저장 위치 글과 같게
        static string SlotText(SaveData s) => s == null ? "비어 있음" : $"{SaveWhere(s)} · {s.SavedAt}";

        // 칸 목록 (save: 저장할 칸 고르기 = 칸 1~3 / 불러오기 = 자동 저장 + 칸 1~3). 메인 메뉴에서는 겹친 창, 게임 중에는 ESC 메뉴 안
        // back: 뒤로 버튼 · 저장 뒤 돌아갈 곳
        Transform _slotRoot; // 지금 떠 있는 칸 목록 (확인 실행용)
        void ShowSlotList(bool save, Action back)
        {
            Transform host = _pause != null ? PauseFrame() : OpenOverlay();
            if (_pause == null) _inMenu = true;
            var panel = Ui.Box(host, "SlotPanel", 0.2f, 0.12f, 0.8f, 0.88f, Ui.Booth);
            var t = panel.transform;
            _slotRoot = t;
            Ui.Label(t, "Title", 0.05f, 0.86f, 0.95f, 0.97f, save ? "저장할 칸 고르기" : "불러올 칸 고르기", 44, Ui.Light, TextAnchor.MiddleCenter);
            int first = save ? 1 : 0;
            float top = 0.83f, h = 0.14f, gap = 0.025f;
            for (int k = first; k <= SlotCount; k++)
            {
                int slot = k;
                var s = LoadSlot(k);
                float y1 = top - (k - first) * (h + gap);
                var b = Ui.Button(t, k == 0 ? "SlotAuto" : $"Slot{k}", 0.06f, y1 - h, 0.94f, y1, $"{SlotName(k)}    {SlotText(s)}",
                    s == null ? new Color(0.28f, 0.28f, 0.3f) : new Color(0.25f, 0.35f, 0.55f), Color.white, 30,
                    () => { if (save) PickSaveSlot(slot, back); else if (LoadSlot(slot) is SaveData ls) LoadFromSlot(ls); });
                Ui.Shrink(b.GetComponentInChildren<Text>(), 20);
                if (!save && s == null) { b.interactable = false; b.GetComponent<Image>().color = Ui.Disabled; }
            }
            _slotMsg = Ui.Shrink(Ui.Label(t, "SlotMsg", 0.05f, 0.15f, 0.95f, 0.24f, "", 26, Ui.Pick, TextAnchor.MiddleCenter), 20);
            Ui.Button(t, "Back", 0.35f, 0.03f, 0.65f, 0.13f, "뒤로", new Color(0.35f, 0.3f, 0.3f), Color.white, 32, back);
        }
        Text _slotMsg;

        // 저장할 칸을 고름: 빈 칸이면 바로 저장, 차 있으면 덮어쓸지 한 번 확인
        void PickSaveSlot(int k, Action back)
        {
            var old = LoadSlot(k);
            if (old == null) { SaveSlotNow(k, back); return; }
            if (_pause == null) return;
            var panel = Ui.Box(PauseFrame(), "ConfirmPanel", 0.3f, 0.3f, 0.7f, 0.7f, new Color(0.12f, 0.12f, 0.15f));
            var t = panel.transform;
            _slotRoot = t;
            Ui.Shrink(Ui.Label(t, "Ask", 0.05f, 0.45f, 0.95f, 0.92f, $"{SlotName(k)}에 덮어쓸까요?\n지금: {SlotText(old)}", 30, Ui.Light, TextAnchor.MiddleCenter), 20);
            Ui.Button(t, "Yes", 0.1f, 0.08f, 0.45f, 0.32f, "덮어쓰기", Ui.DenyRed, Color.white, 32, () => SaveSlotNow(k, back));
            Ui.Button(t, "No", 0.55f, 0.08f, 0.9f, 0.32f, "취소", new Color(0.35f, 0.3f, 0.3f), Color.white, 32, () => ShowSlotList(true, back));
        }

        void SaveSlotNow(int k, Action back)
        {
            string where = ManualSave(k);
            ShowSlotList(true, back);
            if (_slotMsg == null) return;
            _slotMsg.text = where != null ? $"{SlotName(k)}에 저장됨: {where}" : "저장하지 못함";
            _slotMsg.color = where != null ? Ui.Pick : new Color(1f, 0.55f, 0.5f);
            Play(_tick);
        }

        // 불러오기: 게임 중이면 대사 · 움직임 · 서류 · ESC 메뉴를 닫고 그 칸 지점부터
        void LoadFromSlot(SaveData s)
        {
            ClosePause();
            StopTalk();
            StopWalk();
            CloseDoc();
            LoadGame(s);
        }

        void QuitGame()
        {
            Time.timeScale = 1f;
            Debug.Log("[Menu] 종료");
            Application.Quit();
        }

        // ───────────── 시작 화면 (일차 선택 · 이어 하기) ─────────────
        // fromMenu: 메인 메뉴의 새 게임에서 옴 → 이어 하기 대신 뒤로 버튼. 확인 실행이 부르는 ShowStartScreen()은 예전 그대로

        void ShowStartScreen() => ShowStartScreen(false);

        void ShowStartScreen(bool fromMenu)
        {
            var save = fromMenu ? null : LoadSave();
            var o = OpenOverlay();
            _inMenu = true;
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
                Ui.Shrink(Ui.Button(t, $"Day{_days[i].Day}", x, y1 - rowH, x + w, y1, _days[i].DayName, Ui.PassGreen, Color.white, 36, () => ChooseDay(k)).GetComponentInChildren<Text>(), 20);
            }
            float below = top - lines * (rowH + rowGap); // 버튼 줄 아래 (10일차면 0.44)
            if (fromMenu)
            {
                Ui.Button(t, "Back", 0.3f, 0.05f, 0.7f, 0.2f, "뒤로", new Color(0.35f, 0.3f, 0.3f), Color.white, 32, ShowMainMenu);
                return;
            }
            if (save == null)
            {
                Ui.Label(t, "NoSave", 0.06f, 0.1f, 0.94f, below, "저장된 게임 없음", 26, new Color(0.7f, 0.7f, 0.7f), TextAnchor.MiddleCenter);
                return;
            }
            string where = SaveWhere(save);
            Ui.Shrink(Ui.Label(t, "Where", 0.06f, 0.26f, 0.94f, Mathf.Min(0.46f, below), $"저장된 게임: {where}\n저장 {save.SavedAt}", 26, Ui.Pick, TextAnchor.MiddleCenter), 16);
            Ui.Button(t, "Continue", 0.3f, 0.05f, 0.7f, 0.23f, "이어 하기", new Color(0.25f, 0.35f, 0.55f), Color.white, 32, () => LoadGame(save));
        }

        // 고른 일차부터 새로 시작. 안내 화면이 뜨면 그 일차 시작으로 자동 저장 (저장 파일을 덮어씀)
        void ChooseDay(int index)
        {
            CloseOverlay();
            _inMenu = false;
            _dayIndex = Mathf.Clamp(index, 0, _days.Count - 1);
            _runTotal = 0;
            _jinChoice = null; _kangChoice = null; _kangSuicide = false;
            _w2 = new Week2State();
            ShowDayIntro();
        }

        // ───────────── 세이브 (자동 저장 · 이어 하기) ─────────────

        string _savePath;
        string _dayJinChoice; // 이 일차 방문자를 만들 때의 진00 처분 (불러올 때 같은 방문자를 다시 만듦)

        // 마지막 저장 지점 (자동 저장 · 근무 시작 · 불러오기). ESC 메뉴 "저장"은 이 지점을 지금 시각으로 다시 씀 (C187):
        //   방문자를 보는 중에 저장하면 그 방문자부터 다시 (판정 · 선택 도중 상태는 저장 구조에 없음, 가정)
        SaveData _lastSave;

        void AutoSave(bool inDay)
        {
            _lastSave = Snapshot(inDay);
            if (_savePath == null) return;
            try { _lastSave.Write(_savePath); }
            catch (Exception ex) { Debug.LogWarning("[Save] 저장 실패: " + ex.Message); }
        }

        SaveData Snapshot(bool inDay)
        {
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
            return s;
        }

        // ESC 메뉴 "저장" → 칸 k (C196: 칸 1~3, 자동 저장 파일은 쓰지 않음): 성공하면 저장한 곳 글자, 실패하면 null
        string ManualSave(int k)
        {
            string path = SlotPath(k);
            if (path == null) return null;
            var src = _lastSave ?? Snapshot(_visitors != null);
            var s = SaveData.FromJson(src.ToJson()); // 복사본 (_lastSave 시각을 바꾸지 않음)
            s.SavedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            try { s.Write(path); }
            catch (Exception ex) { Debug.LogWarning("[Save] 저장 실패: " + ex.Message); return null; }
            Debug.Log($"[Save] 수동 저장 {SlotName(k)} {SaveWhere(s)} → {path}");
            return SaveWhere(s);
        }

        // ───────────── ESC 메뉴 (나가기 · 저장 · 처음으로, 4차 회의 261201 안건 5, C187) ─────────────
        // 게임 중 Esc: 열기 / 다시 Esc: 닫기. 열린 동안 시간 멈춤 (Time.timeScale 0) · 뒤 화면 입력 막음.
        // 서류가 확대돼 있으면 Esc는 예전처럼 서류부터 닫음. 메인 메뉴 · 일차 선택 화면에서는 열지 않음
        bool _escMenuOn = true;
        RectTransform _pause;

        // C196: ESC 메뉴 4버튼 (저장 · 불러오기 · 처음으로 · 나가기). 저장 · 불러오기는 메뉴 안에서 칸 고르기로 바뀜 (Esc: 칸 고르기 → 메뉴 → 닫기)
        RectTransform _pauseFrame;
        bool _pauseSub; // 칸 고르기 · 덮어쓰기 확인이 떠 있음

        void OpenPause()
        {
            if (_pause != null) return;
            _pause = (RectTransform)Ui.Box(_canvas, "EscMenu", 0, 0, 1, 1, Ui.Dim).transform;
            _pauseFrame = Frame(_pause);
            ShowPauseMain();
            _pause.SetAsLastSibling();
            Time.timeScale = 0f;
        }

        // ESC 메뉴 판을 비우고 돌려줌 (지운 것은 바로 숨기고 떼어 냄 → 같은 프레임 버튼 찾기에 안 걸림)
        RectTransform PauseFrame()
        {
            if (_pauseFrame == null) return null;
            for (int i = _pauseFrame.childCount - 1; i >= 0; i--)
            {
                var c = _pauseFrame.GetChild(i);
                c.gameObject.SetActive(false);
                c.SetParent(null, false);
                Destroy(c.gameObject);
            }
            _slotMsg = null;
            _slotRoot = null;
            _pauseSub = true;
            return _pauseFrame;
        }

        void ShowPauseMain()
        {
            var f = PauseFrame();
            if (f == null) return;
            _pauseSub = false;
            var panel = Ui.Box(f, "Panel", 0.35f, 0.16f, 0.65f, 0.84f, Ui.Booth);
            var t = panel.transform;
            Ui.Label(t, "Title", 0.05f, 0.86f, 0.95f, 0.97f, "메뉴", 46, Ui.Light, TextAnchor.MiddleCenter);
            bool canSave = _savePath != null;
            var save = Ui.Button(t, "Save", 0.15f, 0.7f, 0.85f, 0.82f, "저장", Ui.PassGreen, Color.white, 34, () => ShowSlotList(true, ShowPauseMain));
            save.interactable = canSave;
            var load = Ui.Button(t, "Load", 0.15f, 0.54f, 0.85f, 0.66f, "불러오기", new Color(0.3f, 0.4f, 0.45f), Color.white, 34, () => ShowSlotList(false, ShowPauseMain));
            load.interactable = canSave;
            Ui.Button(t, "Home", 0.15f, 0.38f, 0.85f, 0.5f, "처음으로", new Color(0.25f, 0.35f, 0.55f), Color.white, 34, GoHome);
            Ui.Button(t, "Quit", 0.15f, 0.22f, 0.85f, 0.34f, "나가기", new Color(0.35f, 0.3f, 0.3f), Color.white, 34, QuitGame);
            Ui.Label(t, "Hint", 0.05f, 0.03f, 0.95f, 0.15f, "Esc: 게임으로 돌아가기", 22, new Color(0.7f, 0.7f, 0.7f), TextAnchor.MiddleCenter);
        }

        void ClosePause()
        {
            if (_pause != null) Destroy(_pause.gameObject);
            _pause = null;
            _pauseFrame = null;
            _pauseSub = false;
            _slotMsg = null;
            _slotRoot = null;
            Time.timeScale = 1f;
        }

        // 처음으로: 진행 중인 대사 · 퇴장 · 입장 움직임을 멈추고 메인 메뉴. 저장은 하지 않음 (마지막 자동 · 수동 저장이 이어 하기)
        void GoHome()
        {
            ClosePause();
            StopTalk();
            StopWalk();
            CloseDoc();
            ShowMainMenu();
        }

        // 시작 화면의 "이어 하기"
        void LoadGame(SaveData s)
        {
            CloseOverlay();
            _inMenu = false;
            _lastSave = s;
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
            if (_pause != null && _pause.GetSiblingIndex() != _pause.parent.childCount - 1) _pause.SetAsLastSibling(); // ESC 메뉴는 늘 맨 위
            var kb = Keyboard.current;
            if (kb == null) return;
            bool free = _overlay == null && _pause == null;
            if (kb.spaceKey.wasPressedThisFrame && free) ToggleInspect();
            if (kb.tabKey.wasPressedThisFrame && free) SetLog(!LogOpen);
            if (kb.escapeKey.wasPressedThisFrame)
            {
                if (_pause != null) { if (_pauseSub) ShowPauseMain(); else ClosePause(); } // C196: 칸 고르기 → 메뉴 → 닫기
                else if (_overlay == null && DocOpen) { CloseDoc(); Play(_tick); }
                else if (_escMenuOn && !_inMenu) OpenPause();
            }
            if (kb.f11Key.wasPressedThisFrame) ToggleFullScreen();
            if ((kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) && _pause == null) NextByKey();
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
            _rule.text = "오늘의 규칙: " + Day.RuleText;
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
                Put("Brief", 230, 248, 1442, 478, Day.BriefingText, 32, Ui.Ink, TextAnchor.MiddleCenter, 16).lineSpacing = longBrief ? 0.75f : 0.85f;
                Put("Rule", 365, 540, 1400, 630, "오늘의 규칙: " + Day.RuleText, 30, Ui.Ink, TextAnchor.MiddleLeft, 16);
                var start = Ui.Button(fit, "Start", (405f - cx) / cw, 1f - 850f / H, (1265f - cx) / cw, 1f - 717f / H, "근무 시작", new Color(1f, 1f, 1f, 0f), Ui.Light, 36, StartDay);
                var st = start.GetComponentInChildren<Text>().rectTransform;
                st.anchorMin = new Vector2(35f / 860f, 0.1f); st.anchorMax = new Vector2(575f / 860f, 0.9f); st.offsetMin = st.offsetMax = Vector2.zero;
                AutoSave(false);
                return;
            }
            var panel = Ui.Box(o, "Panel", 0.25f, 0.2f, 0.75f, 0.8f, Ui.Booth);
            Ui.Label(panel.transform, "Title", 0.06f, 0.8f, 0.94f, 0.95f, Day.DayLabel, 48, Ui.Light, TextAnchor.MiddleCenter);
            Ui.Shrink(Ui.Label(panel.transform, "Brief", 0.08f, 0.38f, 0.92f, 0.78f, Day.BriefingText, 30, Ui.Light, TextAnchor.MiddleCenter), 18);
            Ui.Shrink(Ui.Label(panel.transform, "Rule", 0.08f, 0.26f, 0.92f, 0.36f, "오늘의 규칙: " + Day.RuleText, 26, Ui.Pick, TextAnchor.MiddleCenter), 16); // 2일차 규칙 글자가 길어짐 (C060)
            Ui.Button(panel.transform, "Start", 0.35f, 0.06f, 0.65f, 0.2f, "근무 시작", Ui.PassGreen, Color.white, 32, StartDay);
            AutoSave(false); // 일차 시작 때 자동 저장
        }

        void StartDay()
        {
            CloseOverlay();
            if (_dayIndex == 0) { _jinChoice = null; _kangSuicide = false; _w2 = new Week2State(); }
            _inMenu = false;
            SetupDay();
            _lastSave = Snapshot(true); // ESC 메뉴 저장 지점: 이 일차 첫 방문자 (파일은 쓰지 않음, C187)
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
            _rule.text = "오늘의 규칙: " + Day.RuleText;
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
            ClearRulePick(); // C190: 새 방문자 → 대조 항목 선택 풀림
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
            // C169: 진00 · 위조 서류 강00도 체크 띠("선택 기록") · 도장 소리 · 다음 방문자 버튼 없음.
            //   4일차 강00의 사례처럼 처분 뒤 스스로 나감 → 다음 방문자 (분기 C는 강00의 자살 장면). 선택 기록 · 정산은 그대로
            if (V.Story == "jin")
            {
                // 강00 이벤트 (1주차 스토리 261122): 진00 처분을 선택 결과로 저장. 정답·오답으로 매기지 않음 (가정)
                _jinChoice = Name(chosen);
                SetVerdictButtons(false);
                _leaveCo = StartCoroutine(ChoiceLeave());
                return;
            }
            if (V.Story == VisitorGenerator.KangForged)
            {
                // 4일차 강00 (분기 B·C): 처분을 선택 결과로 저장. 통과면 그날 밤 자폭 배드 엔딩 (정산 뒤)
                _kangChoice = chosen;
                _suicidePending = DayLedger.KangSuicide(_jinChoice == "통과", chosen); // 분기 C: 반려 직후 강00의 자살 장면
                SetVerdictButtons(false);
                _leaveCo = StartCoroutine(ChoiceLeave());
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
            ReadyNext(); // C188: 다음이 스토리 인물이면 버튼 없이 강제 진입, 아니면 "다음 방문자" 버튼
        }

        // 다시 재면 정상인 방문자 (7일차~ 온도계 · 10일차~ 청진기, C146): 통과가 맞음 → 오답 띠에 이유
        string RecheckHint(Visitor v)
        {
            if (Rules.ThermometerUsable(v, Day) && Rules.TempNormal(v.BodyTempX10)) return "온도계로 다시 재면 정상 체온이었습니다";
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

        // C169: 진00 · 위조 서류 강00 처분 뒤 퇴장 움직임(검정 → 왼쪽, 처분 때 시작)이 끝나면 스스로 다음으로
        Coroutine _leaveCo;
        IEnumerator ChoiceLeave()
        {
            _leaving = true;
            yield return new WaitForSeconds(_walkOn ? VisitorWalk.FadeOutTime + VisitorWalk.ExitTime : LeaveDelay);
            _leaveCo = null;
            _leaving = false;
            ReadyNext(); // C188: 나간 뒤 "다음 방문자" 버튼 (전에는 스스로 다음으로). 분기 C 자살 장면은 버튼을 누르면 (Next)
        }

        void StopLeave()
        {
            if (_leaveCo != null) StopCoroutine(_leaveCo);
            _leaveCo = null;
            _leaving = false;
            StopForce();
        }

        // ───── C188 (4차 회의 261201 버그 4) 스토리 인물 강제 진입 ─────
        // 스토리 인물은 "다음 방문자" 버튼을 누르지 않아도 들어옴 = 강제 진입: 앞 방문자 처분 뒤 그 방문자가 나가면 (ForcedEntryWait 초 더 기다려) 스스로 들어옴.
        //   스토리 인물이 나간 뒤에는 "다음 방문자" 버튼이 뜸 (플레이어가 눌러야 다음 방문자). 기다리는 시간은 가정
        const float ForcedEntryWait = 1.0f;
        Coroutine _forceCo;
        bool NextIsStory => _visitors != null && _vi + 1 < _visitors.Count && IsStory(_visitors[_vi + 1]);

        // 처분 · 스토리 장면이 끝난 뒤: 다음이 스토리 인물이면 강제 진입 (버튼 없음), 아니면 "다음 방문자" 버튼
        void ReadyNext()
        {
            _decided = true;
            StopForce();
            bool force = NextIsStory && !_suicidePending;
            _nextBtn.gameObject.SetActive(!force);
            if (force) _forceCo = StartCoroutine(ForcedEntry());
        }

        IEnumerator ForcedEntry()
        {
            yield return new WaitForSeconds((_walkOn ? VisitorWalk.FadeOutTime + VisitorWalk.ExitTime : 0f) + ForcedEntryWait);
            while (_overlay != null || _pause != null) yield return null; // 겹친 창 · ESC 메뉴가 닫힐 때까지
            _forceCo = null;
            Next();
        }

        void StopForce()
        {
            if (_forceCo != null) StopCoroutine(_forceCo);
            _forceCo = null;
        }

        void Next()
        {
            if (!_decided || _overlay != null || _talking) return;
            StopLeave(); // 확인 실행이 나가는 중에 Next()를 부르면 바로 넘김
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
            Ui.Label(t, "Title", 0.05f, 0.82f, 0.95f, 0.95f, $"({Fmt.DayName(4)}) 강00의 자살", 52, new Color(1f, 0.6f, 0.5f), TextAnchor.MiddleCenter);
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
            Ui.Label(t, "Title", 0.05f, 0.9f, 0.95f, 0.98f, fired ? $"{Day.DayName} 정산 — 퇴출" : $"{Day.DayName} 정산", 46, fired ? new Color(1f, 0.5f, 0.45f) : Ui.Light, TextAnchor.MiddleCenter);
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
                string pick = _jinChoice == "통과" ? $"진00을 들여보냄 (선택 2·3은 {Fmt.DayName(4)}에 갈림)" : "선택 1) 강00의 말을 믿고 진00을 거부·반려";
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
                $"({Fmt.DayName(4)} 일이 끝난 밤) 진00을 찾아내 사살함과 동시에, 요새 내부의 핵심 발전 시설이나 가스관에 폭발물을 설치해 대규모 자폭 테러를 일으킴. [심사관 파면 및 배드 엔딩]",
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
            if (!log && a.Field != b.Field && Inspector.IsDate(a.Field) && Inspector.IsDate(b.Field))
                return $"{Fmt.FieldName(a.Field)} · {Fmt.FieldName(b.Field)}"; // C175: 발급일 · 검사일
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
                // C191: 방문자 수 칸을 빼서 (4차 회의 261201 안건 2) 날짜 칸을 x 0.28까지 ("2주차 5일-2050.03.10"이 "10일차-…"보다 김)
                var dayArea = Ui.Box(bar, "DayArea", 0.003f, 0, 0.28f, 1, Color.white);
                dayArea.raycastTarget = false;
                Ui.Sliced(dayArea, Ui.ArtPartSliced("top_bar", dr.x, dr.y, dr.width, dr.height, new Vector4(dL, 0, dR, 0)));
                float dayK = 1080f * 0.045f / dr.height; // 그림 px → 화면 기준 단위
                float dy0 = 1f - (ReceivedArt.TopSlotY1 - dr.y) / dr.height, dy1 = 1f - (ReceivedArt.TopSlotY0 - dr.y) / dr.height;
                //   글자 상자는 초록 칸보다 위아래 5씩 크게 (줄 높이 여유. 글자 모양은 초록 칸 안에 들어감) → 최대 22px
                _header = Ui.Shrink(Ui.Label(dayArea.transform, "Day", 0, dy0, 1, dy1, "", 22, Ui.Light, TextAnchor.MiddleCenter), 12);
                _header.rectTransform.offsetMin = new Vector2(dL * dayK + 4, -5);
                _header.rectTransform.offsetMax = new Vector2(-(dR * dayK + 4), 5);
                // C191 (4차 회의 261201 안건 2 "방문자 수 표시는 뺀다"): 칸은 만들되 숨김. 글자는 확인 실행 기록용으로만 채움
                _counter = TopCell("Count", 0.25f, 0.45f, ReceivedArt.TopCount, ReceivedArt.TopCountSlot, 24, Ui.Light, TextAnchor.MiddleCenter);
                _counter.transform.parent.gameObject.SetActive(false);
                // 오늘의 규칙 칸 (C149): 그림 비율대로면 폭이 좁아 긴 규칙 글자가 작아짐 → 아이콘(왼쪽)·끝(오른쪽)은 그대로 두고 가운데만 늘려
                //   방문자 번호 칸 오른쪽 빈 곳(x 0.46~)까지 넓힘. 글자는 늘어난 초록 글자 칸 안
                var rr = ReceivedArt.TopRule;
                float bL = ReceivedArt.TopRuleSlot.x - rr.x, bR = rr.x + rr.width - ReceivedArt.TopRuleSlot.y;
                var ruleSprite = Ui.ArtPartSliced("top_bar", rr.x, rr.y, rr.width, rr.height, new Vector4(bL, 0, bR, 0));
                var ruleArea = Ui.Box(bar, "RuleArea", 0.29f, 0, 0.997f, 1, Color.white); // C191: 방문자 수 칸 자리까지 (0.46 → 0.29)
                ruleArea.raycastTarget = false;
                Ui.Sliced(ruleArea, ruleSprite);
                float ruleK = 1080f * 0.045f / rr.height; // 그림 px → 화면 기준 단위
                float ry0 = 1f - (ReceivedArt.TopSlotY1 - rr.y) / rr.height, ry1 = 1f - (ReceivedArt.TopSlotY0 - rr.y) / rr.height;
                _rule = Ui.Shrink(Ui.Label(ruleArea.transform, "Rule", 0, ry0, 1, ry1, "", 24, Ui.Pick, TextAnchor.MiddleLeft), 12);
                // C191 (X23): 글자 상자 위아래를 날짜 칸처럼 5씩 크게 (전: 1씩 작게 → 자동 맞춤 18px, 20px 미만)
                _rule.rectTransform.offsetMin = new Vector2(bL * ruleK + 10, -5);
                _rule.rectTransform.offsetMax = new Vector2(-(bR * ruleK + 8), 5);
            }
            else
            {
                _header = Ui.Label(bar, "Day", 0.01f, 0, 0.25f, 1, "", 26, Ui.Light);
                _counter = Ui.Label(bar, "Count", 0.25f, 0, 0.45f, 1, "", 26, Ui.Light, TextAnchor.MiddleCenter);
                _counter.gameObject.SetActive(false); // C191 방문자 수 표시 뺌
                _rule = Ui.Label(bar, "Rule", 0.27f, 0, 0.99f, 1, "", 24, Ui.Pick, TextAnchor.MiddleRight);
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
            var frameArt = PortraitFrameArt;
            if (frameArt != null && frameArt[0] != null)
            {
                // C191 (4차 회의 261201 안건 2 "인물 사진 머리가 잘리는 문제는 중앙 정렬로"): 전에는 초상을 칸(틀 바깥 테두리까지) 폭에 맞춰
                //   머리 위가 틀 위쪽 테두리 밑에 가려짐 → 초상 칸 = 틀 안쪽 창 (틀 그림 663×670 중 안쪽 x 81~583 · y 81~588).
                //   창 폭에 맞추고 머리 위를 창 위 끝에 → 얼굴이 창 가운데쯤. 넘친 아래(가슴)는 틀 아래 테두리 밑에서 잘림
                var win = Ui.Fit(_boothCell.Bg.transform, "Window", 0, 0, 1, 1, frameArt[0].rect.width / frameArt[0].rect.height);
                _boothFace = Ui.Rect(win, "Face", 81f / 663f, 1f - 588f / 670f, 583f / 663f, 1f - 81f / 670f);
            }
            else
            {
                var faceArea = Ui.Rect(_boothCell.Bg.transform, "FaceArea", 0, 0, 1, 1, 4);
                faceArea.offsetMin = new Vector2(4f, -2f); // 아래만 칸 버튼 여백(2)을 되돌려 초상 마스크 아래 끝이 대화창 위 끝과 같은 줄 (C142)
                _boothFace = Ui.Rect(faceArea, "Face", 0, 0, 1, 1);
            }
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
            _talkGroups.Add(deskImg.gameObject.AddComponent<CanvasGroup>()); // C191 스토리 대사 중 비활성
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
            // C190 대조 상호작용: 매뉴얼 항목을 고른 동안만 테이블 전체를 덮는 칸 (살짝 노랗게). 클릭 = 테이블 클릭
            _contrastCatch = Ui.Box(desk, "ContrastCatch", 0, 0, 1, 1, new Color(1f, 0.85f, 0.2f, 0.12f));
            var catchBtn = _contrastCatch.gameObject.AddComponent<Button>();
            catchBtn.transition = Selectable.Transition.None;
            catchBtn.onClick.AddListener(OnTableClicked);
            var catchHint = Ui.Label(_contrastCatch.transform, "Hint", 0.03f, 0.9f, 0.97f, 0.99f, "테이블 클릭 → 고른 매뉴얼 항목 대조", 24, Ui.Pick, TextAnchor.MiddleCenter);
            catchHint.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.9f);
            _contrastCatch.gameObject.SetActive(false);

            // ③ 단말기 / DB 영역 (우측 하단): 주민등록 DB · 규칙 및 매뉴얼 (탭)
            var term = Ui.Box(root, "Terminal", 0.405f, 0, 0.8f, 0.45f, Ui.Terminal).transform;
            _talkGroups.Add(term.gameObject.AddComponent<CanvasGroup>()); // C191 스토리 대사 중 비활성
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
            _talkGroups.Add(verdict.gameObject.AddComponent<CanvasGroup>()); // C191 스토리 대사 중 비활성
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
            // 사살(Kill): 1일차부터 (얼굴에 이상한 부분 → 사살, 1주차 스토리 261122 노션 수정본 "통과, 거부, 사살 버튼 활성화". C177 글자 제거 → 사살). 신고: 5일차부터 보임 (그 전엔 숨김, StartDay)
            _killBtn = Ui.Button(verdict, "Kill", 0.06f, 0.54f, 0.94f, 0.65f, "사살", new Color(0.35f, 0.05f, 0.05f), Color.white, 36, () => Decide(Verdict.Kill));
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
                Ui.Label(verdict, "InspectKey", 0.06f, 0.19f, 0.94f, 0.225f, "[Space] 키로 켜고 끄기", 20, Soon, TextAnchor.MiddleCenter); // C181: 18 → 20px (X23)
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
            _thermoUsed = false;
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

        // 온도계: 다시 잰 체온. 정상(36.0~37.0)이면 "정상", 40.0 이상이면 "40.0 이상", 소견서 체온과 같으면 "그대로" (회신 261202, C178)
        public string ThermometerResult()
        {
            int t = V.BodyTempX10;
            string tag = Rules.TempNormal(t) ? "정상" : t >= Week2Temp.KillFrom ? "40.0 이상" : V.Cert != null && V.Cert.TempX10 == t ? "그대로" : "비정상";
            return $"{Fmt.Temp(t)} ({tag})";
        }

        // 온도계는 방문자 1명당 1회, 소견서 체온이 37.1~39.9일 때만 (회신 261202, C178). 새 방문자마다 BuildTools가 되돌림
        bool _thermoUsed;
        public const string ThermoOnceMsg = "온도계는 방문자 1명당 1회만 쓸 수 있음";
        public const string ThermoRangeMsg = "체온이 37.1 ~ 39.9도일 때만 쓸 수 있음";

        void UseThermometer()
        {
            if (ToolBlocked()) return;
            if (_thermoUsed || !Rules.ThermometerUsable(V, Day))
            {
                string msg = _thermoUsed ? ThermoOnceMsg : ThermoRangeMsg + (V.Cert != null ? $" (소견서 체온 {Fmt.Temp(V.Cert.TempX10)})" : "");
                _inspectLine.text = msg;
                _inspectLine.color = new Color(1f, 0.5f, 0.45f);
                LineKind(0);
                Play(_buzz);
                return;
            }
            _thermoUsed = true;
            UseTool("온도계로 다시 잰 체온", ThermometerResult(), _thermoText);
            var title = _thermoBtn != null ? _thermoBtn.transform.Find("Title")?.GetComponent<Text>() : null;
            if (title != null) title.text = "온도계\n(1회 사용함)";
            if (_thermoBtn != null) _thermoBtn.interactable = false;
        }

        // 청진기: 폐잡음이 애매한 사람은 정해진 결과 (정상 / 그대로), 나머지는 정상
        public string StethoscopeResult() =>
            V.Detail != null && V.Detail.Lung == Week2Temp.LungAmbiguous && !V.LungRecheckNormal ? "폐잡음 그대로" : "정상";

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
                // C164: 16 → 20px (글자 칸만 위아래로 조금 넓힘)
                Ui.Shrink(Ui.Label(card.transform, "Hint", 0.1f, 0.015f, 0.9f, 0.175f, "클릭", 20, Ui.Ink * 2.2f, TextAnchor.MiddleCenter), 20);
                // C188 (4차 회의 버그 2): 작은 통행증에도 도장 이미지 (글줄 아래 · 물결선 위 오른쪽 빈 곳). 도장 없음(위조)이면 없음
                if (!V.PassMissing && !string.IsNullOrEmpty(V.Pass.Stamp)) AddStampArt(card.transform, 0.76f, 0.17f, 0.94f, 0.335f, 0.9f);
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
                // C164: 그림 안 "클릭" 칸은 6~7px까지 줄어듦 → 그림 바로 아래(같은 자리 칸 안)에 20px로
                var hint = Ui.Label(card.transform, "Hint", -0.3f, -0.65f, 1.3f, -0.03f, "클릭", 20, Ui.Light * 0.85f, TextAnchor.UpperCenter);
                hint.horizontalOverflow = HorizontalWrapMode.Overflow;
                // C188: 도장이 없는 위조 소견서(5일차~)는 작은 소견서에서도 그림의 도장을 빈 종이 조각으로 덮음 (펼친 소견서와 같게)
                if (string.IsNullOrEmpty(V.Cert?.Stamp))
                {
                    var blank = Ui.ArtPart(ReceivedArt.Name("cert", ReceivedArt.Cert), 440, 735, 228, 110);
                    var cv = CertBox(729, 612, 973, 853);
                    if (blank != null) Ui.Picture(card.transform, "StampCover", cv.x, cv.y, cv.z, cv.w, blank).raycastTarget = false;
                }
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
            Ui.Label(t, "Hint", 0.04f, 0.02f, 0.55f, 0.2f, "클릭", 20, Ui.Ink * 2.2f, TextAnchor.MiddleLeft); // C164: 16 → 20px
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
            d.Bounds = _desk; // C188 (4차 회의 버그 3): 서류 검토 칸 전체. 전에는 Tray(칸 아래 90%)까지만이라 위 10%가 투명 벽처럼 막힘
            d.GrabScale = GrabScale;
            d.GrabArt = new[] { "doc_grab_" + GrabKey(kind), "doc_grab" };
            d.CanDrag = () => _dropCo == null && _overlay == null && !DocOpen && !TalkBlocked();
            d.Dropped = () => Play(_tick);
        }

        IEnumerator DropDocs(List<RectTransform> docs)
        {
            foreach (var d in docs) d.anchoredPosition = new Vector2(0, DropFrom);
            float total = DropTime + DropStagger * Mathf.Max(0, docs.Count - 1), t = 0f;
            _dropT = 0f;
            // C167: 처음 프레임은 0초 자리 (전에는 첫 프레임 시간을 먼저 더해 시작 시각이 프레임마다 달랐음). _dropT = 떨어짐 시각 (확인 실행이 읽음)
            while (t < total)
            {
                for (int i = 0; i < docs.Count; i++)
                {
                    float k = Mathf.Clamp01((t - i * DropStagger) / DropTime);
                    float e = 1f - Mathf.Pow(1f - k, 3f); // 빠르게 떨어지다 책상에서 멈춤
                    docs[i].anchoredPosition = new Vector2(0, Mathf.Lerp(DropFrom, 0f, e));
                }
                yield return null;
                t += Time.deltaTime;
                _dropT = t;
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
            // C175: 서류 칸을 고른 채 서류를 닫아도 고른 칸을 남김 (서류 검토 칸에는 한 장만 펼쳐지므로, 닫고 다른 서류를 펼쳐야 서류끼리 비교됨)
            //   전에는 여기서 고른 칸을 지워 통행증 발급일 → 검역 소견서 검사일 같은 서류끼리 대조가 안 됐음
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

        // C175: 서류를 다시 그리면 칸이 새로 만들어짐 → 고른 서류 칸이 다시 펼친 서류에 있으면 새 칸으로 이어 받아 선택 색을 칠함
        void RebuildDoc()
        {
            RebuildDocCells();
            if (_pickA == null || !IsDocSrc(_pickA.Src)) return;
            var again = _cells.FirstOrDefault(c => c.Src == _pickA.Src && c.Field == _pickA.Field);
            if (again == null) return;
            _pickA = again;
            Paint(again, 1);
        }

        void RebuildDocCells()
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
                {
                    var pc = MakeCell(card, 636f / 1536f, 1f - rowY[r, 1] / 1024f, 1414f / 1536f, 1f - rowY[r, 0] / 1024f, Source.TravelPass, rows[r].f, rows[r].v, Ui.Paper, Ui.Ink, out _, DocCellArt);
                    GrowCellText(pc, 7); // C164: 글줄 칸(약 29px)이 글자 줄 높이보다 낮아 17~18px로 줄던 것 → 글자 칸만 위아래로 넓혀 20px 이상
                    var pv = pc.Bg.transform.Find("Value")?.GetComponent<Text>();
                    if (pv != null) pv.fontSize = pv.resizeTextMaxSize = 22; // 값 글자가 글줄 칸 테두리를 넘지 않는 크기 (26px이면 칸 위아래 선을 넘음)
                }
                // 도장 자리 (그림 오른쪽 아래): 도장 글자는 코드로 씀 (위조 도장 판정에 글자가 필요). 6줄이면 6번째 줄 아래로 내림
                bool six = rows.Length > 5;
                var stamp = MakeCell(card, six ? 0.73f : 0.72f, six ? 0.035f : 0.08f, six ? 0.92f : 0.93f, six ? 0.245f : 0.34f, Source.TravelPass, Field.Stamp, p.Stamp, new Color(1f, 1f, 1f, 0f), new Color(0.7f, 0.12f, 0.1f), out var stv);
                // C188 (4차 회의 버그 2): 도장 이미지 = 받은 도장 그림 (전에는 옅은 빨간 테두리 16%만 있어 안 보임). 도장 없음(위조)이면 그림도 없음
                if (!string.IsNullOrEmpty(p.Stamp))
                {
                    var sa = AddStampArt(stamp.Bg.transform, 0.12f, 0.02f, 0.88f, 0.98f, StampArtAlpha);
                    if (sa != null) sa.SetAsFirstSibling();
                    else
                    {
                        var ring = Ui.Circle(stamp.Bg.transform, "Ring", 0.12f, 0.02f, 0.88f, 0.98f, new Color(0.7f, 0.12f, 0.1f, 0.16f));
                        ring.raycastTarget = false;
                        ring.transform.SetAsFirstSibling();
                    }
                }
                Destroy(stamp.Bg.transform.Find("Name").gameObject);
                var sr = stv.rectTransform;
                sr.anchorMin = new Vector2(0.14f, 0.1f); sr.anchorMax = new Vector2(0.86f, 0.9f);
                stv.alignment = TextAnchor.MiddleCenter;
                stv.fontSize = 24; Ui.Shrink(stv, 12);
                stv.gameObject.AddComponent<Outline>().effectColor = StampTextEdge; // C188: 도장 그림 위에서도 글자가 읽히게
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
                Ui.Label(t, "Title", 0.03f, 0.88f, 0.97f, 0.99f, "입성 사유서", 24, Ui.Ink); // C165: 서류 탭 줄을 없애 제목을 다시 그림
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
                Ui.Label(t, "Title", 0.03f, 0.88f, 0.75f, 0.99f, "정밀 검역 소견서", 24, Ui.Ink); // C165: 서류 탭 줄을 없애 제목을 다시 그림
                DocRowW(t, 0.03f, 0.86f, 0.97f, Source.QuarantineDetail, Field.Name, d.Name);
                DocRowW(t, 0.03f, 0.73f, 0.97f, Source.QuarantineDetail, Field.TestDate, Fmt.Date(d.TestDate));
                DocRowW(t, 0.03f, 0.60f, 0.97f, Source.QuarantineDetail, Field.Blood, d.Blood);
                DocRowW(t, 0.03f, 0.47f, 0.97f, Source.QuarantineDetail, Field.Lung, d.Lung);
                MakeCell(t, 0.03f, 0.16f, 0.54f, 0.34f, Source.QuarantineDetail, Field.Stamp, d.Stamp ?? "", Ui.Solid(Ui.Paper * 0.95f), new Color(0.7f, 0.12f, 0.1f), out var dst);
                dst.fontSize = 26;
                Ui.Shrink(Ui.Label(t, "Hint", 0.56f, 0.01f, 0.97f, 0.34f, $"오늘 {Fmt.Date(Day.Today)}\n검사날짜가 오늘이어야 유효\n폐잡음이 애매하면 청진기로 다시 검사", 20, Ui.Ink * 1.6f), 20); // C164: 18 → 20px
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
                    // C164: 10일차~ 정밀 칸도 내용이 있는 칸 ("별지 (서울지역 외 사람)") → 간이 칸처럼 자물쇠를 덮고 칸 전체에 라벨 두 줄 + 값 (20px)
                    bool detailOpen = i == 1 && Day.HasDetail;
                    bool open = vit || detailOpen;
                    // C153: 6일차~ 간이 칸은 값이 열린 칸 → 자물쇠 그림과 회색 글줄 표시를 같은 칸의 어두운 바탕 조각으로 덮고,
                    //   칸 안쪽 전체에 라벨 한 줄 + 값 두 줄. C164: 라벨 19px → 칸을 x 1044~1418로 넓히고 라벨 20px 고정 (줄 바꿈 없음)
                    var lb = vit ? CertBox(1044, lockY[i, 0] + 4, 1418, lockY[i, 1] - 2)
                        : detailOpen ? CertBox(1044, lockY[i, 0] - 10, 1418, lockY[i, 1] + 10) // 라벨 두 줄 + 값 두 줄: 글자 칸은 칸 위아래 틈까지 (글자는 칸 안에 보임)
                        : CertBox(1052, lockY[i, 0] + 4, 1408, lockY[i, 1] - 4); // C201: 잠긴 칸 단계 이름 12~14px · (준비 중) 16px → 칸 안쪽 전체를 글자 칸으로 (20px)
                    var box = Ui.Rect(card, "Level" + i, lb.x, lb.y, lb.z, lb.w);
                    float split = vit ? 0.64f : detailOpen ? 0.5f : 0.37f;
                    // C201: 잠긴 칸도 열린 칸처럼 그림의 자물쇠 · 회색 글줄을 빈 금속 조각으로 덮고, 자물쇠는 같은 그림에서 잘라 (준비 중) 앞에 작게 다시 그림
                    {
                        // 잠긴 칸 덮개는 모서리 무늬가 없는 조각 (x 1190~1320) — 열린 칸 조각(~1372)은 오른쪽 위 모서리 무늬가 늘어나 세로 줄이 보임
                        var plain = open ? Ui.ArtPart(ReceivedArt.Name("cert", ReceivedArt.Cert), 1208, 226, 164, 28)
                            : Ui.ArtPart(ReceivedArt.Name("cert", ReceivedArt.Cert), 1190, 228, 130, 24);
                        var pb = CertBox(1050, lockY[i, 0] + 18, 1400, lockY[i, 1] - 18);
                        if (plain != null) Ui.Picture(card, "LockCover", pb.x, pb.y, pb.z, pb.w, plain);
                        box.SetAsLastSibling(); // 글자는 덮개 위
                    }
                    string label = vit ? "간이: 혈압·맥박·체온" : levels[i];
                    var nameText = Ui.Shrink(Ui.Label(box, "Name", 0, split, 1, 0.98f, label, 20, Ui.Light, TextAnchor.MiddleLeft), 20);
                    string soon = vit ? $"맥박 {Fmt.Pulse(c.Pulse)}\n혈압 {c.BloodPressure}" : CertLevelText(i, c);
                    float soonX = 0f;
                    if (!open)
                    {
                        // 자물쇠 그림 (원본 x 1104~1176 · y 253~335, 칸마다 같은 모양) → 아래 줄 왼쪽
                        var lockArt = Ui.ArtPart(ReceivedArt.Name("cert", ReceivedArt.Cert), 1104, 253, 72, 82);
                        if (lockArt != null) { Ui.Picture(box, "Lock", 0f, 0.04f, 0.13f, split - 0.02f, lockArt).preserveAspect = true; soonX = 0.16f; }
                        nameText.lineSpacing = 0.8f;
                    }
                    var soonText = Ui.Shrink(Ui.Label(box, "Soon", soonX, 0.02f, 1, split, soon, vit ? 26 : 20, open ? Ui.Light : Ui.Light * 0.8f, TextAnchor.MiddleLeft), 20);
                    if (vit) { nameText.color = Color.white; nameText.horizontalOverflow = HorizontalWrapMode.Overflow; soonText.lineSpacing = 0.85f; }
                    if (detailOpen)
                    {
                        nameText.color = Color.white;
                        foreach (var x in new[] { nameText, soonText }) { x.resizeTextForBestFit = false; x.fontSize = 20; x.lineSpacing = 0.75f; x.verticalOverflow = VerticalWrapMode.Overflow; }
                        nameText.rectTransform.anchorMax = new Vector2(1f, 1f);
                        soonText.rectTransform.anchorMin = new Vector2(0f, 0f);
                    }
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
                    // C164: 이름 13px · 값 16px → 글자 칸만 위아래로 넓혀 20px 이상. 이름은 회색 칸 폭(약 82px)이라 20px 고정, 줄 바꿈 없이 가운데
                    GrowCellText(cell, 7);
                    nr.fontSize = nr.resizeTextMaxSize = 20;
                    nr.horizontalOverflow = HorizontalWrapMode.Overflow;
                }
                // 도장: 그림의 도장 원 자리에 도장 글자 (위조 판정에 글자가 필요). 도장이 없는 위조면 그림의 도장을 같은 그림의 빈 종이 조각으로 덮음
                // C149: 그림 도장(빨간 원 + 가운데 십자) 위에 빨간 글자를 쓰면 겹쳐 안 읽힘 → 그림 도장은 늘 빈 종이 조각으로 덮고,
                //   그 자리에 빨간 테두리 원만 그린 뒤 원 안에 도장 글자 (임시 통행증 도장과 같은 방식). 도장 없음(위조)이면 원도 없음
                var sb = CertBox(737, 620, 965, 845);
                var blank = Ui.ArtPart(ReceivedArt.Name("cert", ReceivedArt.Cert), 440, 735, 228, 110);
                { var cv = CertBox(729, 612, 973, 853); if (blank != null) Ui.Picture(card, "StampCover", cv.x, cv.y, cv.z, cv.w, blank); }
                // C188 (4차 회의 버그 2): 도장이 있으면 그림의 도장 이미지(빨간 원 + 십자)를 옅게 다시 보이고 그 위에 도장 글자. 전에는 빨간 테두리 원만 그려 도장 그림이 안 보임
                if (!string.IsNullOrEmpty(c.Stamp) && AddStampArt(card, sb.x, sb.y, sb.z, sb.w, StampArtAlpha) == null)
                {
                    Ui.Circle(card, "StampRing", sb.x, sb.y, sb.z, sb.w, new Color(0.66f, 0.16f, 0.12f, 0.9f)).raycastTarget = false;
                    float ix = (sb.z - sb.x) * 0.05f, iy = (sb.w - sb.y) * 0.05f;
                    Ui.Circle(card, "StampInner", sb.x + ix, sb.y + iy, sb.z - ix, sb.w - iy, new Color(0.69f, 0.65f, 0.55f)).raycastTarget = false;
                }
                var stampCell = MakeCell(card, sb.x, sb.y, sb.z, sb.w, Source.Quarantine, Field.Stamp, c.Stamp ?? "", new Color(1f, 1f, 1f, 0f), new Color(0.7f, 0.12f, 0.1f), out var cst);
                Destroy(stampCell.Bg.transform.Find("Name").gameObject);
                var csr = cst.rectTransform;
                csr.anchorMin = new Vector2(0.03f, 0.1f); csr.anchorMax = new Vector2(0.97f, 0.9f); // C164: 17px → 원 안 글자 칸 넓혀 20px 이상
                cst.alignment = TextAnchor.MiddleCenter;
                cst.fontSize = 26; cst.resizeTextMaxSize = 26; cst.resizeTextMinSize = 20;
                cst.lineSpacing = 0.85f;
                cst.color = new Color(0.6f, 0.08f, 0.06f);
                cst.gameObject.AddComponent<Outline>().effectColor = StampTextEdge; // C188: 도장 그림 위에서도 글자가 읽히게
                var hb = CertBox(140, 725, 720, 855);
                Ui.Shrink(Ui.Label(card, "Hint", hb.x, hb.y, hb.z, hb.w, CertHint, 20, Ui.Ink * 1.6f, TextAnchor.LowerLeft), 20); // C164: 18 → 20px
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

        // 검역 소견서 아래 안내: 2일차~ "검사날짜가 오늘" (회신 261202, C178). 규칙에 "오늘"이 없을 때만 "검사일 3일 이내"
        string CertHint => Day.CertToday
            ? $"오늘 {Fmt.Date(Day.Today)}\n검사날짜가 오늘이어야 유효"
            : $"오늘 {Fmt.Date(Day.Today)}\n검사일 {Rules.QuarantineValidDays}일 이내만 유효";

        // 검역 소견서 오른쪽 칸 (간이 · 정밀 · 심층). 6일차~ 간이 칸 = 맥박 · 혈압 값 (판정 기준 회신 261202, C178).
        // 10일차~ 정밀 칸 = 별지 안내. 그 밖은 전처럼 "(준비 중)"
        string CertLevelText(int level, QuarantineCert c)
        {
            if (level == 0 && Day.HasVitals) return $"맥박 {Fmt.Pulse(c.Pulse)} · 혈압 {c.BloodPressure}";
            if (level == 1 && Day.HasDetail) return "별지 (서울지역 외 사람)";
            return "(준비 중)";
        }

        // C164: 칸 안 글자(이름·값)의 글자 칸만 위아래로 px만큼 넓히고 최소 크기를 20px로 (그림 글줄 칸은 그대로, 글자는 가운데 정렬이라 칸 가운데 그대로)
        static Text GrowText(Text t, float px, int min = 20)
        {
            if (t == null) return null;
            var r = t.rectTransform;
            r.offsetMin -= new Vector2(0f, px);
            r.offsetMax += new Vector2(0f, px);
            t.resizeTextMinSize = min;
            return t;
        }

        static void GrowCellText(FieldCell c, float px)
        {
            foreach (var n in new[] { "Name", "Value" })
                GrowText(c.Bg.transform.Find(n)?.GetComponent<Text>(), px);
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
            var dbArt = Ui.Art(r != null ? "db_found" : NoSearch ? "db_search" : "db_noresult"); // 16번 그림 3상태 (C161). 옛 db_screen·db_none 은 안 씀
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

        // 주민등록 DB 화면 그림 (16번, C161, 1448×1086) 3장: 정상 db_found · 잠금(검색 중) db_search · 결과 없음 db_noresult
        //   정상: 사진 칸 + 글줄 막대 4개 + 범죄 이력 칸. 잠금(검색 중) = 검색할 이름이 없는 스토리 인물 (빈 칸 그대로). 결과 없음 = 그림의 "no result" 아래 한글 안내
        //   칸 자리는 ReceivedArt (원본 px). 글줄 값은 밝은 막대 위 어두운 글자, 검사 모드 고름·불일치는 막대 위 반투명 색
        static readonly Color DbBarInk = new(0.03f, 0.09f, 0.04f);
        static readonly Color[] DbBarTints = { new(1f, 1f, 1f, 0f), new(1f, 0.85f, 0.2f, 0.6f), new(1f, 0.4f, 0.3f, 0.65f) };
        void BuildDbScreen(Transform t, Resident r, Sprite screenArt)
        {
            // C167: 단말기 칸이 그림보다 넓으면 매뉴얼처럼 칸 가로 전체를 씀. 그림은 비율 그대로 가운데, 양옆은 그림 틀만 이어 붙임 (DbWideFrame)
            float c0 = DbWideLeft(t);
            RectTransform scr;
            if (c0 > 0f)
            {
                DbWideFrame(t, screenArt.texture.name, c0, true);
                scr = Ui.Rect(t, "Screen", c0, 0, 1f - c0, 1);
            }
            else
            {
                scr = Ui.Fit(t, "Screen", 0, 0, 1, 1, DbAspect);
                Ui.Picture(scr, "Art", 0, 0, 1, 1, screenArt);
            }
            Vector4 B(Vector4 px) => ReceivedArt.DbBox(px);
            var sb = B(ReceivedArt.DbSearch);
            Ui.Shrink(Ui.Label(scr, "Search", sb.x, sb.y, sb.z, sb.w, $"이름 검색 > {(V.PassMissing ? "" : V.Pass.Name)}_", 24, Ui.TermText), 14);
            if (r == null)
            {
                var nb = B(ReceivedArt.DbNone);
                if (!NoSearch) Ui.Label(scr, "None", nb.x, nb.y, nb.z, nb.w, "검색 결과 없음\n등록되지 않은 이름입니다.", 28, new Color(1f, 0.5f, 0.45f), TextAnchor.MiddleCenter);
                return;
            }
            // 사진 칸: 그림의 모서리 꺾쇠 안쪽
            var pb = B(ReceivedArt.DbPhoto);
            var photo = MakeCell(scr, pb.x, pb.y, pb.z, pb.w, Source.Database, Field.Photo, null, new Color(1f, 1f, 1f, 0f), Ui.TermText, out _);
            FaceView.Draw(Ui.Rect(photo.Bg.transform, "Face", 0, 0, 1, 1, 6), r.Face, new Color(0.25f, 0.32f, 0.27f));
            AddFrame(photo, PhotoFrameArt); // 사진 칸 점선 틀 (24번, C123). 통행증과 같은 그림을 칸 크기에 맞춰 줄여 씀
            // 글줄 막대 4개 위에 이름 · 값 (막대 그림이 칸 바탕. 옛 항목 칸 그림 cell_db_* 는 안 씀)
            (Field f, string v)[] rows = { (Field.Name, r.Name), (Field.ResidentId, r.ResidentId), (Field.BirthDate, BirthWithAge(r.BirthDate)), (Field.Address, r.Address) };
            for (int i = 0; i < rows.Length; i++)
            {
                float y = ReceivedArt.DbRowY[i], hh = ReceivedArt.DbRowHalf;
                var rb = B(new Vector4(ReceivedArt.DbRowX0, y - hh, ReceivedArt.DbRowX1, y + hh));
                var cell = MakeCell(scr, rb.x, rb.y, rb.z, rb.w, Source.Database, rows[i].f, rows[i].v, DbBarTints[0], DbBarInk, out var val);
                cell.Tints = DbBarTints;
                var name = cell.Bg.transform.Find("Name").GetComponent<Text>();
                name.color = new Color(0.12f, 0.26f, 0.1f);
                // 막대가 낮아(화면 약 25px) 칸 안쪽 여백 없이 씀. 글자 크기 이름 20 · 값 22 (막대 높이 안), 안 들어가면 줄임 (20px 미만이면 확인 실행 목록에 나옴)
                name.rectTransform.anchorMin = new Vector2(0.01f, 0f); name.rectTransform.anchorMax = new Vector2(0.29f, 1f);
                val.rectTransform.anchorMin = new Vector2(0.3f, 0f); val.rectTransform.anchorMax = new Vector2(0.995f, 1f);
                name.rectTransform.offsetMin = name.rectTransform.offsetMax = val.rectTransform.offsetMin = val.rectTransform.offsetMax = Vector2.zero;
                name.fontSize = name.resizeTextMaxSize = 20; val.fontSize = val.resizeTextMaxSize = 22;
                name.resizeTextMinSize = val.resizeTextMinSize = 14;
            }
            // 범죄 이력 칸: 그림의 아래 틀 자리에 없음(체크) · 기록 있음(경고) · 권한 없음(자물쇠) 그림 (C037 받은 그림 그대로)
            bool crimeOn = Day.Has(ErrorKind.CriminalRecord);
            bool hasCrime = r.CriminalRecord != null && crimeOn;
            var crimeArt = Ui.Art(!crimeOn ? "crime_locked" : hasCrime ? "crime_record" : "crime_none", 20);
            var cb = B(ReceivedArt.DbCrime);
            var crime = MakeCell(scr, cb.x, cb.y, cb.z, cb.w, Source.Database, Field.CriminalRecord,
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
            // 아래 안내 (16px → 20px, C161 X23): 범죄 이력 칸과 그림 맨 아래 막대 사이
            var fb = B(ReceivedArt.DbFoot);
            var foot = Ui.Shrink(Ui.Label(scr, "Foot", fb.x, fb.y, fb.z, fb.w, "※ 멸망 전 서버 일부만 복구됨 — 사진은 등록 당시 모습", 20, Ui.TermText * 0.75f, TextAnchor.MiddleCenter), 14);
            foot.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.9f); // 그림 맨 아래 얇은 막대와 겹쳐도 읽히게
        }

        // C167: 주민등록 DB 그림(1448×1086)을 단말기 칸 높이에 맞췄을 때 남는 양옆 여백 (칸 폭 비율, 한쪽). 칸이 그림보다 넓지 않으면 0
        static float DbWideLeft(Transform t)
        {
            var tr = ((RectTransform)t).rect;
            if (tr.height <= 1f) return 0f;
            float aw = tr.height * DbAspect;
            return tr.width > aw + 2f ? (1f - aw / tr.width) / 2f : 0f;
        }

        // C167: 주민등록 DB 그림 틀을 칸 가로 전체로 넓힘. 그림 조각은 모두 크기·비율 그대로 (칸 높이 기준), 늘리는 것은 글·칸이 없는 8px 세로줄 (틀 선 + 어두운 바탕)만.
        //   띠 3개 (ReceivedArt.DbBands): 띠마다 [왼쪽 끝 조각][늘린 세로줄][가운데 조각 (그림 자리 그대로)][늘린 세로줄][오른쪽 끝 조각]
        //   content = false 면 가운데 조각 없이 세로줄로 채움 (빈 틀, 범죄 DB 바탕)
        void DbWideFrame(Transform t, string art, float c0, bool content)
        {
            const float W = ReceivedArt.DbW, H = ReceivedArt.DbH, F = ReceivedArt.DbFill;
            float aw = 1f - 2f * c0;
            float S(float px) => px / W * aw; // 그림 px 폭 → 칸 폭 비율
            void Piece(string name, float sx0, float sx1, Vector4 b, float x0, float x1)
            {
                var sp = Ui.ArtPart(art, Mathf.RoundToInt(sx0), Mathf.RoundToInt(b.x), Mathf.RoundToInt(sx1 - sx0), Mathf.RoundToInt(b.y - b.x));
                if (sp == null) return;
                Ui.Picture(t, name, x0, 1f - b.y / H, x1, 1f - b.x / H, sp);
            }
            for (int i = 0; i < ReceivedArt.DbBands.Length; i++)
            {
                var b = ReceivedArt.DbBands[i]; // y0, y1, 왼쪽 끝 x, 오른쪽 끝 x (원본 px)
                float xl = b.z, xr = b.w;
                Piece($"ArtL{i}", 0, xl, b, 0f, S(xl));
                Piece($"ArtR{i}", xr, W, b, 1f - S(W - xr), 1f);
                if (content)
                {
                    Piece($"ArtFillL{i}", xl - F, xl, b, S(xl), c0 + S(xl));
                    Piece(i == 1 ? "Art" : $"ArtM{i}", xl, xr, b, c0 + S(xl), c0 + S(xr));
                    Piece($"ArtFillR{i}", xr, xr + F, b, c0 + S(xr), 1f - S(W - xr));
                }
                else Piece($"ArtFill{i}", xl - F, xl, b, S(xl), 1f - S(W - xr));
            }
        }

        // 범죄 DB (9일차~, 2주차 원문 261130 "범죄DB 추가 — 죄명과 처분 결과 표시"): 이름으로 검색한 사람의 죄명 · 처분 결과.
        // 범죄 DB 화면 그림이 없어 단말기 색 + 글줄 칸 (그림 파일 자리: UI/term_crime_db). 처분 결과 값은 Week2Temp 임시값
        // C167: 그림이 없을 때는 주민등록 DB 그림의 빈 틀을 칸 가로 전체에 깔고 (매뉴얼·주민등록 DB와 같은 양끝), 글줄은 틀 안쪽에 둠
        void BuildCrimeDb(Transform t)
        {
            var art = Ui.Art("term_crime_db");
            if (art != null) Ui.Picture(t, "Art", 0, 0, 1, 1, art).raycastTarget = false;
            else if (Ui.Art("db_found") != null)
            {
                float c0 = DbWideLeft(t);
                DbWideFrame(t, "db_found", Mathf.Max(0f, c0), false);
                float aw = 1f - 2f * Mathf.Max(0f, c0), H = ReceivedArt.DbH;
                var f = ReceivedArt.DbInner; // 틀 안쪽 (원본 px: 왼·위·오른·아래 여백)
                t = Ui.Rect(t, "Inner", f.x / ReceivedArt.DbW * aw, f.w / H, 1f - f.z / ReceivedArt.DbW * aw, 1f - f.y / H);
            }
            Ui.Label(t, "Search", 0.02f, 0.88f, 0.98f, 0.99f, $"범죄 DB 이름 검색 > {(V.PassMissing ? "" : V.Pass.Name)}_", 22, Ui.TermText * 0.85f);
            var r = Record;
            if (r == null)
            {
                if (!NoSearch) Ui.Label(t, "None", 0.05f, 0.35f, 0.95f, 0.75f, "검색 결과 없음\n등록되지 않은 이름입니다.", 28, new Color(1f, 0.5f, 0.45f), TextAnchor.MiddleCenter);
                return;
            }
            bool crime = r.CriminalRecord != null;
            var red = new Color(1f, 0.5f, 0.45f);
            // C167: 틀 안쪽이 낮아져 글줄 칸 높이 0.11 → 0.125 (글자 20px 유지)
            MakeCell(t, 0.02f, 0.725f, 0.98f, 0.85f, Source.Database, Field.Name, r.Name, Ui.Terminal * 2.2f, Ui.TermText, out _);
            MakeCell(t, 0.02f, 0.585f, 0.98f, 0.71f, Source.Database, Field.CriminalRecord, crime ? r.CriminalRecord : "범죄 기록 없음", Ui.Terminal * 2.2f, crime ? red : Ui.TermText, out _);
            MakeCell(t, 0.02f, 0.445f, 0.98f, 0.57f, Source.Database, Field.Disposition, crime ? r.Disposition ?? "-" : "-", Ui.Terminal * 2.2f, crime ? red : Ui.TermText, out _);
            Ui.Shrink(Ui.Label(t, "Rule", 0.02f, 0.14f, 0.98f, 0.42f, "■ 범죄이력이 있는 모든 시민 거부\n■ 만약 폭력적인 행동을 할 경우 - 사살", 22, Ui.TermText, TextAnchor.UpperLeft), 12);
            Ui.Shrink(Ui.Label(t, "Foot", 0.02f, 0.0f, 0.98f, 0.12f, "※ 죄명 (연도) · 처분 결과", 24, Ui.TermText * 0.85f), 14); // C149: 18px 어두운 글자 → 24px 밝게
        }

        // 규칙 및 매뉴얼: 오늘의 규칙 · 필수 제출 서류 목록은 지금 규칙에서 채움. 위조 판별 예시(5일차~)·검역 판독 기준(검역 소견서 나오는 날)은 원문 예시로 채움.
        void BuildManual(Transform t)
        {
            _ruleItems.Clear(); // C190: 고른 항목은 남김 (다시 그린 같은 항목 줄을 다시 노랗게, RuleClick)
            var manualArt = Ui.Art(ReceivedArt.Name("manual", ReceivedArt.Manual));
            if (manualArt != null) { BuildManualArt(t, manualArt); return; }
            var docs = "임시 통행증" + (CertDay ? " · 검역 소견서" : "") + (PermitDay ? " · 입성 사유서" : "") + (Day.HasDetail ? " · 정밀 검역 소견서 (서울 외)" : "");
            // C190: 그림이 없을 때도 항목마다 한 줄씩 (줄마다 클릭해 대조)
            var items = ManualItems();
            items.Insert(0, ("필수 제출 서류: " + docs, "필수 제출 서류", Contrast.DocKinds));
            int lines = items.Count + 1;
            float y0 = 0.25f, y1 = 0.98f, h = (y1 - y0) / lines;
            Ui.Shrink(Ui.Label(t, "Rules", 0.03f, y1 - h, 0.97f, y1, "■ 오늘의 규칙: " + Day.RuleText, 22, Ui.TermText, TextAnchor.MiddleLeft), 12);
            for (int i = 0; i < items.Count; i++)
                RuleClick(Ui.Shrink(Ui.Label(t, "Check" + i, 0.03f, y1 - h * (i + 2), 0.97f, y1 - h * (i + 1), "■ " + items[i].text, 22, Ui.TermText, TextAnchor.MiddleLeft), 12), items[i]);
            // 그날 나오는 자료만 (C060): 위조 판별은 5일차~, 검역 소견서는 2일차~
            // 위조 서류 판별 예시: 원문 "(도장의 모양이 다르다, 도장이 없다)" + 게임의 정상·위조 도장 글자 (예시 글자는 가정)
            if (Day.HasForgery) Ui.Shrink(Ui.Label(t, "Forge", 0.03f, 0.13f, 0.97f, 0.24f, "■ " + ForgeExample, 20, Ui.TermText, TextAnchor.MiddleLeft), 12);
            // 검역 소견서 판독 기준: 기획 추가 261115 단말기 영역 원문 예시 그대로
            if (CertDay) Ui.Shrink(Ui.Label(t, "Quar", 0.03f, 0.02f, 0.97f, 0.13f, "■ " + QuarExample, 20, Ui.TermText, TextAnchor.MiddleLeft), 12);
        }

        // 확인 항목 (그날 규칙에 있는 것만). 문구는 1주차 스토리 261122 "일차별 확인 항목과 판정" 표에서 옮김
        List<string> ManualChecks() => ManualItems().Select(x => x.text).ToList();

        // C190 대조 상호작용: 확인 항목마다 대조할 때 켤 규칙 (name = 로그에 쓰는 짧은 이름)
        List<(string text, string name, ErrorKind[] kinds)> ManualItems()
        {
            var a = new List<(string text, string name, ErrorKind[] kinds)>();
            void Add(string text, string name, params ErrorKind[] kinds) => a.Add((text, name, kinds));
            if (Day.Has(ErrorKind.OutsiderAppearance)) Add("얼굴에 이상한 부분이 있는가? → 사살", "얼굴", ErrorKind.OutsiderAppearance);
            if (Day.Has(ErrorKind.PassDateWrong)) Add($"임시통행증은 받은 날만 입성 가능 (오늘 {Fmt.Date(Day.Today)})", "임시통행증 날짜", ErrorKind.PassDateWrong);
            if (Day.Has(ErrorKind.AgeMismatch)) Add("나이를 물어보고, 임시통행증의 나이와 일치하는가?", "나이", ErrorKind.AgeMismatch);
            if (Day.Has(ErrorKind.SpokenNameMismatch)) Add("말한 이름이 임시통행증의 이름과 일치하는가?", "말한 이름", ErrorKind.SpokenNameMismatch);
            if (Day.Has(ErrorKind.PhotoMismatch)) Add("실제 얼굴이 임시통행증의 사진과 같은가?", "사진", ErrorKind.PhotoMismatch);
            if (Day.Has(ErrorKind.NotSeoul)) Add($"서울사람인가? ({Fmt.DayName(1)}엔 서울사람만 받을 수 있음)", "서울 사람", ErrorKind.NotSeoul);
            // DB 대조: 주민번호 · 이름 · 주소 (+ 생년월일). 입성 사유서 이름 ↔ DB도 이 항목 (매뉴얼에 따로 줄이 없음 — 가정)
            if (DbDay) Add("DB와 대조했을때 문제가 없는가? (주민번호, 이름, 주소)", "DB 대조", ErrorKind.NotInDatabase, ErrorKind.IdDigitMismatch, ErrorKind.BirthMismatch, ErrorKind.AddressMismatch, ErrorKind.EntryNameMismatch);
            if (Day.Has(ErrorKind.EntryReasonDenied)) Add("입성사유 허용 : 공격적이지 않으면 허용 (예: 가족 합류, 의료, 배정 근무)", "입성 사유", ErrorKind.EntryReasonDenied);
            if (Day.Has(ErrorKind.EntryDestMismatch)) Add("사유서의 목적지가 방문자가 말한 목적지와 일치하는가? (대화 로그로 확인)", "목적지", ErrorKind.EntryDestMismatch);
            if (Day.HasForgery) Add("DB에 선별소 도장, 검역소견서 도장이 위조되지 않았는가? (도장의 모양이 다르다, 도장이 없다) → 신고", "도장", ErrorKind.ForgedStamp, ErrorKind.CertStampForged);
            if (Day.Has(ErrorKind.QuarantineExpired)) Add($"검역 소견서 검사일: 오늘 기준 {Rules.QuarantineValidDays}일 이내", "검역 소견서 검사일", ErrorKind.QuarantineExpired);
            if (Day.Has(ErrorKind.CriminalRecord) && !Day.HasCrimeDb) Add("DB에 범죄 이력이 있으면 거부", "범죄 이력", ErrorKind.CriminalRecord);
            // 2주차 (2주차 기획 원문 261130, C146). 사살 버튼 (C177: 화면 글자 제거 → 사살, 노션 수정본 기준)
            if (Day.Has(ErrorKind.CertNameMismatch) || Day.CertToday) Add($"검역소견서 이름이 DB와 일치하는가? · 검사날짜가 오늘인가? (오늘 {Fmt.Date(Day.Today)})", "검역 소견서", ErrorKind.CertNameMismatch, ErrorKind.CertNotToday);
            if (Day.HasVitals)
            {
                Add("체온: 36.0~37.0 통과 / 35.0~35.9, 37.1~39.9 거부 / 34.9 이하, 40.0 이상 → 사살", "체온", ErrorKind.TempFever, ErrorKind.TempKill);
                Add("맥박: 60~100 통과 / 40~59, 101~140 거부 / 39 이하, 141 이상 → 사살", "맥박", ErrorKind.PulseDeny, ErrorKind.PulseKill);
                Add("혈압 (앞 숫자만): 90~139 통과 / 70~89, 140~179 거부 / 69 이하, 180 이상 → 사살", "혈압", ErrorKind.BpDeny, ErrorKind.BpKill);
            }
            if (Day.Thermometer) Add("온도계 (1명당 1회): 체온 37.1~39.9일 때만 — 정상 → 통과, 그대로 → 거부, 40.0 이상 → 사살", "온도계", ErrorKind.TempFever, ErrorKind.TempKill);
            if (Day.HasCrimeDb) Add("범죄DB: 범죄이력이 있는 모든 시민 거부 · 폭력적인 행동을 할 경우 → 사살", "범죄 DB", ErrorKind.CriminalRecord, ErrorKind.CriminalViolent);
            if (Day.HasDetail) Add("서울지역 외 사람은 간이 + 정밀 검역소견서 필요 (있는가 · 이름 · 검사날짜 오늘)", "정밀 검역 소견서", ErrorKind.DetailMissing, ErrorKind.DetailNameMismatch, ErrorKind.DetailNotToday, ErrorKind.LungNoise);
            if (Day.Stethoscope) Add("청진기: 폐잡음에 대해 애매할때 다시 검사 — 정상으로 되면 통과, 그대로면 거부", "청진기", ErrorKind.LungNoise);
            return a;
        }

        // ───────────── 대조 상호작용 (4차 회의 261201 안건 3, C190) ─────────────
        // 매뉴얼 항목(글줄)을 클릭 → 서류 검토 칸(테이블)이 밝아짐 → 테이블 아무 곳이나 클릭 → 안내 줄 + 대화 로그에 "~가 없다" · "~가 다르다" · "이상 없다".
        // 같은 항목을 다시 누르면 취소. 새 방문자가 오면 선택이 풀림 (단말기 탭을 바꿔도 남음 — DB를 보고 와서 테이블을 눌러도 됨).
        // 판정은 Core/Contrast.cs (Rules.Judge를 그 항목 규칙만 켜서 부름)
        // 서류 누락 반응 3종(추가 제출 · 난동 · 돌아감)은 대화 시스템 설계 뒤 (넣지 않음)
        class RuleItem { public string Name; public ErrorKind[] Kinds; public Text Label; public Color Normal; }
        readonly List<RuleItem> _ruleItems = new();
        RuleItem _rulePick;
        Image _contrastCatch; // 테이블 위 투명 칸 (항목을 고른 동안만 켜짐, 클릭 = 테이블 클릭)
        public const string ContrastTag = "[대조]";

        bool StethoUsed => _stethoText != null && !string.IsNullOrEmpty(_stethoText.text);

        void RuleClick(Text tx, (string text, string name, ErrorKind[] kinds) item)
        {
            if (tx == null) return;
            var it = new RuleItem { Name = item.name, Kinds = item.kinds, Label = tx, Normal = tx.color };
            tx.raycastTarget = true;
            var b = tx.gameObject.AddComponent<Button>();
            b.transition = Selectable.Transition.None;
            b.onClick.AddListener(() => PickRule(it));
            _ruleItems.Add(it);
            // 항목을 고른 채 단말기 탭을 바꿨다 돌아오면 같은 항목 줄을 다시 고른 상태로
            if (_rulePick != null && _rulePick.Name == it.Name) { it.Normal = tx.color; _rulePick = it; tx.color = Ui.Pick; }
        }

        void ClearRulePick()
        {
            if (_rulePick != null && _rulePick.Label != null) _rulePick.Label.color = _rulePick.Normal;
            _rulePick = null;
            if (_contrastCatch != null) _contrastCatch.gameObject.SetActive(false);
        }

        void PickRule(RuleItem it)
        {
            if (_overlay != null || TalkBlocked()) return;
            bool same = _rulePick == it;
            ClearRulePick();
            _inspectLine.color = Ui.Pick;
            LineKind(0);
            if (same) { _inspectLine.text = "선택 취소"; return; }
            _rulePick = it;
            if (it.Label != null) it.Label.color = Ui.Pick;
            _contrastCatch.gameObject.SetActive(true);
            _contrastCatch.transform.SetAsLastSibling();
            _inspectLine.text = $"「{it.Name}」 선택 — 테이블을 클릭하세요";
            Play(_tick);
        }

        void OnTableClicked()
        {
            var it = _rulePick;
            if (it == null || _overlay != null || TalkBlocked()) return;
            ClearRulePick();
            var res = Contrast.Check(V, Day, _db, it.Kinds, _thermoUsed, StethoUsed);
            _inspectLine.text = res.Found ? res.Text : $"{it.Name}: {res.Text}";
            _inspectLine.color = res.Found ? new Color(1f, 0.5f, 0.45f) : new Color(0.55f, 1f, 0.6f);
            LineKind(res.Found ? 2 : 1);
            AddNote($"{ContrastTag} {it.Name} → {res.Text}", res.Found);
            Play(res.Found ? _buzz : _ding);
        }

        // 대화 로그에 대조 결과 한 줄 (말풍선 아님 · 비교 칸 아님). 새 방문자가 오면 로그와 함께 비워짐
        void AddNote(string text, bool bad)
        {
            var tx = Ui.Label(_logContent, "Contrast", 0, 0, 1, 1, text, 24, bad ? new Color(1f, 0.6f, 0.55f) : new Color(0.6f, 1f, 0.65f), TextAnchor.MiddleCenter);
            tx.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.9f);
            if (LogOpen) ScrollLogToEnd();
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
            // C164: 글자 20px 이상이 되게 그림을 단말기 칸 가로 전체로 늘림. 왼쪽 240px(도장·자물쇠 아이콘·글머리)·오른쪽 60px 테두리는 지키고 가운데만 늘림.
            //   칸이 그림보다 좁으면(세로로 긴 화면) 전처럼 비율대로
            var tr = ((RectTransform)t).rect;
            const float BL = 240f, BR = 60f;
            bool wide = tr.height > 1f && tr.width / tr.height > W / H + 0.01f;
            RectTransform scr;
            if (wide)
            {
                scr = Ui.Rect(t, "Manual", 0, 0, 1, 1);
                var img = Ui.Box(scr, "Art", 0, 0, 1, 1, Color.white);
                Ui.Sliced(img, Ui.ArtPartSliced(ReceivedArt.Name("manual", ReceivedArt.Manual), 0, 0, (int)W, (int)H, new Vector4(BL, 0, BR, 0)));
                img.raycastTarget = false;
            }
            else
            {
                scr = Ui.Fit(t, "Manual", 0, 0, 1, 1, W / H);
                Ui.Picture(scr, "Art", 0, 0, 1, 1, art);
            }
            float sw = wide ? tr.width : W, sh = wide ? tr.height : H, s = sh / H; // 화면 px 기준 (wide 아닐 때는 그림 px 기준, 비율만 씀)
            float X(float x) => (x <= BL ? x * s : x >= W - BR ? sw - (W - x) * s : BL * s + (x - BL) * (sw - (BL + BR) * s) / (W - BL - BR)) / sw;
            Text Put(string name, float x0, float y0, float x1, float y1, string text, int size, Color c, int min = 8) =>
                Ui.Shrink(Ui.Label(scr, name, X(x0), 1f - y1 / H, X(x1), 1f - y0 / H, text, size, c, TextAnchor.MiddleLeft, 2), min);
            // 글머리 줄: 줄 수가 글머리 수 이하면 글머리 높이에 맞춤, 넘치면 같은 범위를 줄 수로 나눔 (글머리 그림과 어긋남)
            // C190: 줄마다 대조 항목 (클릭)
            void Rows(string name, List<(string text, string name, ErrorKind[] kinds)> items, float[] bullets, float y0, float y1)
            {
                float step = bullets.Length > 1 ? bullets[1] - bullets[0] : y1 - y0;
                for (int i = 0; i < items.Count; i++)
                {
                    float a, b;
                    if (items.Count <= bullets.Length) { a = bullets[i] - step / 2f; b = bullets[i] + step / 2f; }
                    else { float h = (y1 - y0) / items.Count; a = y0 + i * h; b = a + h; }
                    RuleClick(Put(name + i, 175, a, 1400, b, items[i].text, 20, Ui.TermText, 6), items[i]);
                }
            }
            var headInk = new Color(0.92f, 1f, 0.86f);
            var docs = new List<string> { "임시 통행증" };
            if (CertDay) docs.Add(Day.HasVitals ? "검역 소견서 (간이)" : "검역 소견서");
            if (PermitDay) docs.Add("입성 사유서");
            if (Day.HasDetail) docs.Add("정밀 검역 소견서 (서울 외)");
            var checks = ManualItems();
            // C190: 필수 제출 서류 줄 = 서류가 없는지 대조 (두 묶음 그림은 서류마다 한 줄 → 그 서류만)
            var docsItem = ("필수 제출 서류: " + string.Join(" · ", docs), "필수 제출 서류", Contrast.DocKinds);
            if (wide && ReceivedArt.Manual >= 3)
            {
                // C164: 글자 최소 20px. 머리 칸은 두 줄까지 (줄 간격 좁힘), 확인 항목은 20px 고정 + 칸이 넘치면 휠로 내려 봄 (오른쪽 막대)
                TwoLines(Put("Rule", 262, 70, 1395, 204, "오늘의 규칙: " + Day.RuleText, 24, headInk, 20), (X(1395) - X(262)) * sw);
                checks.Insert(0, docsItem);
                CheckList(checks);
                // 잠금 줄: 두 줄까지 (위조 예시는 " / " 자리에서 줄 바꿈)
                if (Day.HasForgery) TwoLines(Put("Forge", 215, 810, 1400, 945, ForgeExample.Replace(" / ", "\n"), 20, Ui.Light, 20), 0f);
                if (CertDay) TwoLines(Put("Quar", 215, 922, 1400, 1057, QuarExample, 20, Ui.Light, 20), (X(1400) - X(215)) * sw);
                return;
            }
            Put("Rule", 262, 85, 1390, 190, "오늘의 규칙: " + Day.RuleText, 24, headInk);
            if (ReceivedArt.Manual <= 2)
            {
                Rows("Check", checks, new float[] { 251, 315, 378 }, 215, 425);
                Put("DocsHead", 262, 466, 1390, 571, "필수 제출 서류", 24, headInk);
                ErrorKind DocKind(string d) => d.StartsWith("임시") ? ErrorKind.PassMissing : d.StartsWith("정밀") ? ErrorKind.DetailMissing : d.StartsWith("입성") ? ErrorKind.EntryMissing : ErrorKind.QuarantineMissing;
                Rows("Doc", docs.Select(d => (text: d, name: d, kinds: new[] { DocKind(d) })).ToList(), new float[] { 630, 693, 756 }, 600, 790);
            }
            else
            {
                checks.Insert(0, docsItem);
                Rows("Check", checks, new float[] { 257, 347, 437, 528, 621, 727 }, 215, 790);
            }
            if (Day.HasForgery) Put("Forge", 215, 835, 1395, 920, ForgeExample, 20, Ui.Light);
            if (CertDay) Put("Quar", 215, 947, 1395, 1030, QuarExample, 20, Ui.Light);

            // C164: 20px 한 줄에 다 들어가면(width 안) 그대로 칸에 맞춰 줄임(최대 처음 크기), 아니면 20px 고정 두 줄.
            //   두 줄은 줄 간격을 좁히고 글자 칸 여백을 없앰 (칸은 그림 띠보다 조금 크게 잡아 둠. 글자는 가운데라 그림 띠 안에 보임)
            void TwoLines(Text tx, float width)
            {
                tx.horizontalOverflow = HorizontalWrapMode.Overflow;
                int keep = tx.fontSize; tx.fontSize = 20; tx.resizeTextForBestFit = false;
                float need = tx.preferredWidth;
                tx.horizontalOverflow = HorizontalWrapMode.Wrap;
                if (width > 0f && need <= width - 4f) { tx.fontSize = keep; Ui.Shrink(tx, 20); return; }
                tx.resizeTextForBestFit = false;
                tx.verticalOverflow = VerticalWrapMode.Overflow;
                tx.lineSpacing = 0.75f;
                tx.rectTransform.offsetMin = tx.rectTransform.offsetMax = Vector2.zero;
            }

            // 확인 항목 목록 (C164): 그림 글머리는 같은 그림 빈 바탕 조각으로 덮고, 항목마다 그림 글머리 조각을 첫 줄 옆에 둠.
            //   20px 고정 · 줄 바꿈 허용. 다 들어가면 칸 높이에 고르게 벌림, 넘치면 휠 스크롤 (막대는 넘칠 때만 보임)
            //   C190: 항목 줄마다 대조 항목 (클릭)
            void CheckList(List<(string text, string name, ErrorKind[] kinds)> items)
            {
                string mname = ReceivedArt.Name("manual", ReceivedArt.Manual);
                const int Size = 20;
                var cover = Ui.ArtPart(mname, 170, 230, 50, 540);
                if (cover != null) Ui.Picture(scr, "BulletCover", X(100), 1f - 795f / H, X(160), 1f - 212f / H, cover);
                var bulletArt = Ui.ArtPart(mname, 113, 243, 31, 30);
                var view = Ui.Box(scr, "CheckView", X(100), 1f - 800f / H, X(1388), 1f - 210f / H, new Color(0f, 0f, 0f, 0f)); // 투명 칸 = 휠 받는 자리
                view.gameObject.AddComponent<RectMask2D>();
                var content = Ui.Rect(view.transform, "Content", 0, 1, 1, 1);
                content.pivot = new Vector2(0.5f, 1f);
                var vlg = content.gameObject.AddComponent<VerticalLayoutGroup>();
                vlg.childControlWidth = vlg.childControlHeight = true;
                vlg.childForceExpandWidth = true;
                vlg.childForceExpandHeight = false;
                vlg.padding = new RectOffset(Mathf.RoundToInt(75 * s), Mathf.RoundToInt(22 * s), 0, 0); // 글자 시작 x 175 (그림 px)
                content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
                float lineH = Ui.Font != null && Ui.Font.fontSize > 0 ? Ui.Font.lineHeight * Size / Ui.Font.fontSize : Size * 1.45f;
                for (int i = 0; i < items.Count; i++)
                {
                    var tx = Ui.Label(content, "Check" + i, 0, 1, 1, 1, items[i].text, Size, Ui.TermText, TextAnchor.UpperLeft);
                    RuleClick(tx, items[i]);
                    if (bulletArt == null) continue;
                    var b = Ui.Picture(tx.transform, "Bullet", 0, 1, 0, 1, bulletArt).rectTransform;
                    b.pivot = new Vector2(0f, 0.5f);
                    b.sizeDelta = new Vector2(31 * s, 30 * s);
                    b.anchoredPosition = new Vector2(-(175 - 113) * s, -lineH / 2f);
                }
                LayoutRebuilder.ForceRebuildLayoutImmediate(content);
                float viewH = view.rectTransform.rect.height, used = content.rect.height;
                if (used < viewH && items.Count > 0)
                {
                    float gap = Mathf.Min((viewH - used) / items.Count, 60 * s); // 남는 높이를 항목 사이에 나눔 (최대 그림 60px)
                    vlg.spacing = gap;
                    vlg.padding.top = Mathf.RoundToInt(gap / 2f);
                    LayoutRebuilder.ForceRebuildLayoutImmediate(content);
                }
                var sr = view.gameObject.AddComponent<ScrollRect>();
                sr.horizontal = false;
                sr.viewport = view.rectTransform;
                sr.content = content;
                sr.movementType = ScrollRect.MovementType.Clamped;
                sr.scrollSensitivity = 30;
                var track = Ui.Box(scr, "CheckBar", X(1390), 1f - 795f / H, X(1404), 1f - 215f / H, new Color(0.45f, 0.9f, 0.55f, 0.18f));
                var handle = Ui.Box(Ui.Rect(track.transform, "Area", 0, 0, 1, 1), "Handle", 0, 0, 1, 1, new Color(0.45f, 0.9f, 0.55f, 0.75f));
                var bar = track.gameObject.AddComponent<Scrollbar>();
                bar.handleRect = handle.rectTransform;
                bar.targetGraphic = handle;
                bar.direction = Scrollbar.Direction.BottomToTop;
                sr.verticalScrollbar = bar;
                sr.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
                sr.verticalNormalizedPosition = 1f;
            }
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

        static string Name(Verdict v) => v switch { Verdict.Pass => "통과", Verdict.Deny => "거부", Verdict.Kill => "사살", _ => "신고" };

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
            if (delay <= 0f) { RecSound(c); _audio.PlayOneShot(c); }
            else StartCoroutine(PlayLater(c, delay));
        }

        IEnumerator PlayLater(AudioClip c, float d) { yield return new WaitForSeconds(d); RecSound(c); _audio.PlayOneShot(c); }

        // C169 확인 실행(-leavecheck)에서만: 재생한 소리 이름 · 그때 일차 · 방문자 번호 · 시각 기록
        List<(int day, int vi, string name, float t)> _soundRec;
        void RecSound(AudioClip c) => _soundRec?.Add((_dayIndex, _vi, c.name, Time.time));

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
                yield return Shot($"{shot++:00}_day3_{V.Story}_talking_enter_ignored", 0f);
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
                yield return Shot($"{shot++:00}_day3_{V.Story}_after_verdict_before_enter", 0.3f);
                for (float until = Time.time + 5f; !_nextBtn.gameObject.activeSelf && Time.time < until;) yield return null; // C188: 처분 뒤 나간 다음 버튼이 뜸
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
            log.AppendLine($"  사살 기본: 덮개 색 {Tint(_killBtn)}");
            yield return Shot("day1_visitor_frame_kill");
            // 제거 버튼: 마우스 올림 · 클릭 (그림 1종 → 색 변화)
            var ped = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
            yield return Move(Scr(_killBtn.image.rectTransform), false); // 실제 마우스 입력으로 올림 (C123 재작업)
            yield return Shot("day1_kill_hover");
            log.AppendLine($"  사살 올림: 덮개 색 {Tint(_killBtn)}");
            _killBtn.OnPointerDown(ped);
            yield return Shot("day1_kill_pressed");
            log.AppendLine($"  사살 클릭: 덮개 색 {Tint(_killBtn)}");
            _killBtn.OnPointerUp(ped);
            yield return Move(new Vector2(10, 10), false);
            log.AppendLine($"  사살 마우스 뗌: 덮개 색 {Tint(_killBtn)}");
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
            log.AppendLine(State("사살", _killBtn, _killLock));
            Expect(_killBtn.interactable && _killLock.activeSelf, "1일차 사살 켜짐 · 자물쇠 안 보임");
            yield return Shot("day1_visitor_kill_on");
            int before = _ledger.Entries.Count;
            yield return Click(_killBtn);
            yield return new WaitForSeconds(0.2f);
            log.AppendLine($"  사살 클릭 → 판정됨 {_decided} / 판정 기록 {before}→{_ledger.Entries.Count}");
            Expect(_decided && _ledger.Entries.Count == before + 1, "1일차 사살 클릭 → 판정 기록 1건 늘어남");
            log.AppendLine(State("사살 (판정 뒤)", _killBtn, _killLock));
            yield return Shot("day1_kill_clicked");
            yield return Move(new Vector2(10, 10), false);
            // 2) 3일차 진00 (스토리 인물): 대사 뒤 제거 잠김 → 자물쇠 보임, 실제 클릭해도 그대로
            yield return StartDay("Day3");
            yield return SkipUntil(() => V.Story == "jin");
            while (_talking) { _talkSkip = true; yield return null; }
            yield return new WaitForSeconds(0.2f);
            log.AppendLine($"3일차 {_counter.text} 진00 (스토리 인물)");
            log.AppendLine(State("사살", _killBtn, _killLock));
            log.AppendLine($"  통과 누를 수 있음 {_passBtn.interactable} / 거부 누를 수 있음 {_denyBtn.interactable}");
            Expect(!_killBtn.interactable && !_killLock.activeSelf, "3일차 진00 사살 잠김 · 자물쇠 보임");
            yield return Shot("day3_jin_kill_locked");
            before = _ledger.Entries.Count;
            yield return Click(_killBtn);
            yield return new WaitForSeconds(0.2f);
            log.AppendLine($"  잠긴 사살 클릭 → 판정됨 {_decided} / 판정 기록 {before}→{_ledger.Entries.Count} / 판정 띠 {_verdictBand.gameObject.activeSelf}");
            Expect(!_decided && _ledger.Entries.Count == before, "잠긴 사살 클릭 → 그대로 (판정 없음)");
            yield return Shot("day3_jin_kill_locked_clicked");
            yield return Move(new Vector2(10, 10), false);
            // 3) 4일차: 신고 숨김, 제거 켜짐
            yield return StartDay("Day4");
            yield return SkipUntil(() => !IsStory(V));
            log.AppendLine($"4일차 {_counter.text} {Who(V)}");
            log.AppendLine(State("사살", _killBtn, _killLock));
            log.AppendLine(State("신고", _reportBtn, _reportLock));
            Expect(_killBtn.interactable && !_reportBtn.gameObject.activeInHierarchy, "4일차 사살 켜짐 · 신고 숨김");
            // 4) 5일차 일반 방문자: 신고·제거 켜짐 → 둘 다 자물쇠 없음 (C123 캡처 17과 같은 장면)
            yield return StartDay("Day5");
            yield return SkipUntil(() => !IsStory(V));
            log.AppendLine($"5일차 {_counter.text} {Who(V)}");
            log.AppendLine(State("사살", _killBtn, _killLock));
            log.AppendLine(State("신고", _reportBtn, _reportLock));
            Expect(_killBtn.interactable && _killLock.activeSelf && _reportBtn.interactable && _reportLock.activeSelf, "5일차 신고·사살 켜짐 · 자물쇠 안 보임");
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
                // C194: 자동 맞춤 크기는 이미 화면 배율이 곱해진 값 → 배율로 나눈 뒤 lossyScale을 한 번만 곱함
                float size = t.resizeTextForBestFit ? t.cachedTextGenerator.fontSizeUsedForBestFit / (t.pixelsPerUnit > 0 ? t.pixelsPerUnit : 1f) : t.fontSize;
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
            // 원문 판정 (C178: 간이 검사 사살 · 온도계 다시 잰 40.0 이상 사살 추가)
            Verdict Want(ErrorKind k, Visitor v) => k switch
            {
                ErrorKind.None => Verdict.Pass,
                ErrorKind.OutsiderAppearance or ErrorKind.NotInDatabase or ErrorKind.TempKill or ErrorKind.CriminalViolent or ErrorKind.PulseKill or ErrorKind.BpKill => Verdict.Kill, // C189 DB 미등록 → 사살
                ErrorKind.ForgedStamp or ErrorKind.CertStampForged => Verdict.Report,
                ErrorKind.TempFever => Rules.ThermometerUsable(v, Day) ? Rules.TempVerdict(v.BodyTempX10) : Verdict.Deny,
                ErrorKind.LungNoise => Day.Stethoscope && v.LungRecheckNormal ? Verdict.Pass : Verdict.Deny,
                _ => Verdict.Deny,
            };
            ErrorKind WantReason(ErrorKind k, Visitor v) => k == ErrorKind.TempFever && Want(k, v) == Verdict.Kill ? ErrorKind.TempRecheckKill : k;
            int rows = 0, rowFails = 0;
            for (int d = 6; d <= 10; d++)
            {
                Enter(d);
                var cases = new List<(ErrorKind k, string label, Func<Visitor, bool> want)> { (ErrorKind.None, "문제 없음", null) };
                foreach (var k in Day.Rules)
                {
                    if (k == ErrorKind.TempFever && Day.Thermometer)
                    {
                        cases.Add((k, "체온 35.0~35.9 저체온 (온도계 못 씀)", v => !Rules.Fever(v.Cert.TempX10)));
                        cases.Add((k, "체온 37.1~39.9 · 온도계 다시 재면 정상", v => Rules.Fever(v.Cert.TempX10) && Rules.TempNormal(v.BodyTempX10)));
                        cases.Add((k, "체온 37.1~39.9 · 온도계 다시 재도 그대로", v => Rules.Fever(v.Cert.TempX10) && v.BodyTempX10 == v.Cert.TempX10));
                        cases.Add((k, "체온 37.1~39.9 · 온도계 다시 재면 40.0 이상", v => Rules.Fever(v.Cert.TempX10) && v.BodyTempX10 >= Week2Temp.KillFrom));
                    }
                    else if (k == ErrorKind.TempFever)
                    {
                        cases.Add((k, "체온 35.0~35.9 저체온 (온도계 없음)", v => !Rules.Fever(v.Cert.TempX10)));
                        cases.Add((k, "체온 37.1~39.9 발열 (온도계 없음)", v => Rules.Fever(v.Cert.TempX10)));
                    }
                    else if (k == ErrorKind.LungNoise)
                    {
                        cases.Add((k, "폐잡음 애매 · 청진기 다시 들으면 정상", v => v.LungRecheckNormal));
                        cases.Add((k, "폐잡음 애매 · 청진기 다시 들어도 그대로", v => !v.LungRecheckNormal));
                    }
                    else cases.Add((k, Fmt.ErrorText(k), null));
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
                    bool reasonOk = w == Verdict.Pass ? v.Correct == Verdict.Pass : v.Reason == WantReason(k, v);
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
                // C188: 정밀 검역 소견서 · 청진기는 3주차 이후 → 10일차에도 없음 (서울 외 사람으로 확인)
                Show(Make(ErrorKind.None, 7000 + d, v => d < 10 || !ResidentDatabase.IsSeoul(v.Pass.Address)));
                yield return new WaitForSeconds(settle);
                bool vitals = Day.HasVitals && V.Cert != null, thermo = _thermoBtn != null, crime = _termTabs[2].gameObject.activeSelf, detail = _docKinds.Contains(Doc.Detail), stetho = _stethoBtn != null;
                log.AppendLine($"② {Day.DayLabel}: 간이 체온 칸 {vitals} · 온도계 {thermo} · 범죄 DB 탭 {crime} · 정밀 검역 소견서 {detail} · 청진기 {stetho} / 서류 [{string.Join(", ", _docKinds.Select(DocName))}]");
                Expect(vitals == d >= 6 && thermo == d >= 7 && crime == d >= 9 && !detail && !stetho, $"{d}일차 처음 나오는 것 (간이 6 · 온도계 7 · 범죄DB 9) · 정밀 · 청진기 없음 (C188)");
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
                        Show(Make(ErrorKind.TempFever, 7100 + (normal ? 1 : 2), v => Rules.Fever(v.Cert.TempX10) && (normal ? Rules.TempNormal(v.BodyTempX10) : v.BodyTempX10 == v.Cert.TempX10)));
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
                    // C188 (4차 회의 버그 6): 서울 외 사람도 정밀 검역 소견서 없음 · 정답 통과 · 정밀 칸은 "(준비 중)"
                    log.AppendLine($"  서울 외 사람 {Info(V)} / 주소 {Record?.Address} / 서류 [{string.Join(", ", _docKinds.Select(DocName))}]");
                    Expect(!_docKinds.Contains(Doc.Detail) && V.Detail == null && V.Correct == Verdict.Pass, "10일차 서울 외 사람: 정밀 검역 소견서 없음 → 통과 (C188)");
                    OpenDoc(_docKinds.IndexOf(Doc.Cert));
                    var lv1 = FindText(_docView, "Soon", "Level1");
                    log.AppendLine($"  검역 소견서 정밀 칸 \"{lv1?.text}\"");
                    Expect(lv1 != null && lv1.text == "(준비 중)", "10일차 검역 소견서 정밀 칸 = (준비 중) (C188)");
                    yield return Shot("day10_cert_no_detail", ZoomTime + 0.3f);
                    CloseDoc();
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
            // C159: 2주차 스토리 장면에 판정 표시가 없는지 — 판정 띠(체크 · X 그림) · 다음 방문자 버튼 · 판정 장부 · 화면 글자 속 판정 글자
            string[] markWords = { "✓", "✔", "✗", "✘", "×", "○", "맞음", "틀림", "정답", "오답" };
            string MarkText()
            {
                var hit = new List<string>();
                foreach (var tx in _canvas.GetComponentsInChildren<Text>())
                    foreach (var w in markWords)
                        if (tx.text.Contains(w)) hit.Add($"{w}({tx.name} \"{tx.text.Replace("\n", " ")}\")");
                return string.Join(" ", hit);
            }
            string NoMark(out bool ok)
            {
                bool band = _verdictBand.gameObject.activeInHierarchy, next = _nextBtn.gameObject.activeSelf;
                bool inLedger = _ledger.Entries.Any(e => IsWeek2(e.Visitor));
                string words = MarkText();
                ok = !band && !next && !inLedger && words == "";
                return $"판정 띠 {band} · 다음 버튼 {next} · 판정 장부에 있음 {inLedger} · 판정 글자 [{words}]";
            }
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
                            while (_talking && !_leaving) { _talkSkip = true; yield return null; }
                            yield return Shot($"{tag}_{BranchKey(V.Story)}", 0.2f); // 마지막 대사 뒤 스스로 나가는 중
                        }
                    }
                    else yield return Shot($"{tag}_{BranchKey(V.Story)}", 0.2f);
                    string marks = NoMark(out bool okMark);
                    if (!ChoiceOpen) Expect(okMark, $"{Day.Day}일차 {Week2Story.Speaker(V.Story)} 판정 표시 없음: {marks}");
                    log.AppendLine($"  나가는 중 {_leaving} / 정산 줄 \"{Week2Story.Summary(Day.Day, _w2)}\" / 상태: {_w2}");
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
                            // C159: 스토리 선택은 판정 점수 · 실수 수에 안 들어감 (정산 목록 줄 = 일반 방문자 수, 실수 = 틀린 일반 방문자 수)
                            int plain = _visitors.Count(v => !IsWeek2(v));
                            Expect(_ledger.Entries.Count == plain && _ledger.Entries.All(e => !IsWeek2(e.Visitor)) && _ledger.Mistakes == _ledger.Entries.Count(e => !e.Correct),
                                $"경로 {pname} {d}일차 정산 판정 목록 {_ledger.Entries.Count}줄 = 일반 방문자 {plain}명 · 스토리 인물 줄 없음 · 실수 {_ledger.Mistakes}");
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
                        // C159: 모든 2주차 스토리 인물은 마지막 대사 뒤 스스로 나감 (판정 띠 · 다음 버튼 없음). 나가기 시작할 때 한 번 확인
                        if (lastBand == "")
                        {
                            if (lastPick == "") lastPick = "(선택 없음)";
                            string marks = NoMark(out bool okMark);
                            lastBand = $"스스로 나감 · 판정 표시 {(okMark ? "없음" : "있음")}";
                            Expect(okMark, $"경로 {pname} {Day.Day}일차 {V.Pass.Name} {BranchKey(V.Story)} 판정 표시 없음: {marks}");
                            log.AppendLine($"  {Day.Day}일차 {V.Pass.Name}: {lastPick} → 대사 {_logContent.childCount}줄 → 스스로 나감 / 정산 줄 \"{Week2Story.Summary(Day.Day, _w2)}\" / {_w2}");
                            string key = $"day{Day.Day}_{V.Story}_{BranchKey(V.Story)}";
                            if (shotDone.Add(key)) yield return Shot(key, 0.2f);
                        }
                        continue;
                    }
                    if (_talking) { _talkSkip = true; continue; }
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

        // ───────────── C169 스토리 장면 나가는 프레임 · 소리 확인 (-leavecheck <폴더>) ─────────────
        // 장면마다 마지막 대사(진00 · 위조 서류 강00은 처분) → 인물 나감 → 다음 방문자를 0.2초 간격으로 캡처 (입장 · 퇴장 움직임 켬)
        //   프레임마다 판정 띠 · 다음 방문자 버튼 · 초상 위치 · 색을 기록. 그 장면 인물이 있는 동안 재생한 소리 이름 기록 (도장 소리 0 확인)
        //   1주차 장면(3 · 4일차)은 그날 첫 방문자부터 진행 (일반 방문자는 맞게 처리) → 정산 화면 캡처 + 정답 · 실수 · 배급 · 강00 이벤트 선택 기록
        //   2주차 장면(6~10일차)은 그 상태로 일차를 시작해 바로 앞 일반 방문자를 처분 → 스토리 인물 (정산은 -storycheck에서 확인)
        //   C188 (4차 회의 버그 4): 앞 방문자 처분 뒤 버튼 없이 들어옴(강제 진입) · 인물이 나간 뒤 다음 방문자 버튼이 뜨고 누르기 전엔 다음 방문자 안 옴
        // 한 장면만 (E9): -scene 이름 [-stay]. 이름 = d3_jin_pass d3_jin_deny d3_kang d4_kang_pass d4_kang_deny d4_kang_thanks
        //   d6_trade d6_refuse d7_1 d7_2 d7_3 d8_hide d8_nohide d9_share d9_noshare d9_reward d10_gov
        IEnumerator LeaveCheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var log = new StringBuilder();
            int fails = 0;
            _soundRec = new List<(int, int, string, float)>();
            void Expect(bool ok, string what) { if (!ok) fails++; log.AppendLine($"  {(ok ? "통과" : "실패")} — {what}"); }
            IEnumerator Cap(string name)
            {
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, name + ".png"));
            }
            Week2State W2(int trade, int kim, int park)
            {
                var s = new Week2State { HanTrade = trade, KimAnswer = kim, ParkHide = park };
                if (trade == 1) s.Food += Week2Temp.HanTradeFood;
                return s;
            }
            var scenes = new (string id, int day, string jin, Week2State w2, string story, Verdict verdict, int pick)[]
            {
                ("d3_jin_pass", 3, null, null, "jin", Verdict.Pass, 0),
                ("d3_jin_deny", 3, null, null, "jin", Verdict.Deny, 0),
                ("d3_kang", 3, null, null, "kang", Verdict.Pass, 0),
                ("d4_kang_pass", 4, "통과", null, VisitorGenerator.KangForged, Verdict.Pass, 0),
                ("d4_kang_deny", 4, "통과", null, VisitorGenerator.KangForged, Verdict.Deny, 0),
                ("d4_kang_thanks", 4, "거부", null, VisitorGenerator.KangThanks, Verdict.Pass, 0),
                ("d6_trade", 6, null, W2(-1, 0, -1), Week2Story.Han6, Verdict.Pass, 1),
                ("d6_refuse", 6, null, W2(-1, 0, -1), Week2Story.Han6, Verdict.Pass, 2),
                ("d7_1", 7, null, W2(1, 0, -1), Week2Story.Kim7, Verdict.Pass, 1),
                ("d7_2", 7, null, W2(1, 0, -1), Week2Story.Kim7, Verdict.Pass, 2),
                ("d7_3", 7, null, W2(1, 0, -1), Week2Story.Kim7, Verdict.Pass, 3),
                ("d8_hide", 8, null, W2(1, 1, -1), Week2Story.Park8, Verdict.Pass, 1),
                ("d8_nohide", 8, null, W2(1, 1, -1), Week2Story.Park8, Verdict.Pass, 2),
                ("d9_share", 9, null, W2(1, 1, 1), Week2Story.Han9, Verdict.Pass, 1),
                ("d9_noshare", 9, null, W2(1, 1, 1), Week2Story.Han9, Verdict.Pass, 2),
                ("d9_reward", 9, null, W2(1, 1, 0), Week2Story.Han9, Verdict.Pass, 0),
                ("d10_gov", 10, null, W2(1, 1, 0), Week2Story.Gov10, Verdict.Pass, 0),
            };
            string one = ArgStr("-scene");
            if (one != null) scenes = scenes.Where(x => x.id == one).ToArray();
            yield return null;
            log.AppendLine($"[{DateTime.Now:HH:mm:ss}] seed {_seed} / 화면 {Screen.width}x{Screen.height} / 장면 {scenes.Length}개{(one != null ? $" (-scene {one})" : "")} / 입장 · 퇴장 움직임 {_walkOn}");
            var table = new StringBuilder();
            table.AppendLine("| 장면 | 강제 진입 (버튼 없이 들어옴) | 나가기 전 프레임 | 판정 띠 보인 프레임 | 나간 뒤 다음 버튼 보인 프레임 | 버튼 전에 다음 방문자 옴 | 그 장면 소리 | 도장 소리 | 결과 |");
            table.AppendLine("|---|:-:|:-:|:-:|:-:|:-:|---|:-:|:-:|");
            // C188 (4차 회의 261201 버그 4): 앞 방문자 처분 뒤 스토리 인물이 "다음 방문자" 버튼 없이 들어오는지 (강제 진입). 결과는 forcedCol
            string forcedCol = "-";
            IEnumerator ForcedIn(int si, string id)
            {
                float tf = Time.time;
                bool btn = false;
                while (_vi < si && _overlay == null && Time.time < tf + 10f) { if (_nextBtn.gameObject.activeSelf) btn = true; yield return null; }
                bool ok = _vi == si && !btn;
                log.AppendLine($"  강제 진입: 앞 방문자 처분 → {Time.time - tf:0.0}초 뒤 {(_vi == si ? "스토리 인물 들어옴" : "안 들어옴")} · 그동안 다음 방문자 버튼 {(btn ? "보임" : "안 보임")}");
                Expect(ok, $"{id} 강제 진입 (앞 방문자 처분 뒤 다음 방문자 버튼 없이 들어옴)");
                forcedCol = ok ? "예" : "아니오";
            }

            foreach (var sc in scenes)
            {
                forcedCol = "-";
                log.AppendLine($"── {sc.id} ({sc.day}일차 {sc.story}{(sc.pick > 0 ? $" 선택 {sc.pick}" : "")}{(sc.story == "jin" || sc.story == VisitorGenerator.KangForged ? $" 처분 {Name(sc.verdict)}" : "")})");
                CloseOverlay();
                ChooseDay(sc.day - 1);
                _jinChoice = sc.jin;
                if (sc.w2 != null) _w2 = sc.w2.Clone();
                StartDay();
                int si = _visitors.FindIndex(v => v.Story == sc.story);
                if (si < 0) { Expect(false, $"{sc.id} 스토리 인물 없음"); continue; }
                bool week1 = sc.day <= 5;
                if (!week1)
                {
                    StopTalk();
                    // C188: 바로 앞 일반 방문자를 띄워 처분 → 스토리 인물 강제 진입 확인
                    bool entered = false;
                    if (si > 0 && !IsStory(_visitors[si - 1])) { _vi = si - 1; ShowVisitor(); yield return null; Decide(V.Correct); yield return ForcedIn(si, sc.id); entered = _vi == si; }
                    if (!entered) { StopTalk(); _vi = si; ShowVisitor(); }
                }
                else
                {
                    // 앞 방문자를 맞게 처리하며 스토리 인물까지 (대사만 하는 인물은 대사를 넘기고 나간 뒤 다음 방문자 버튼과 같은 Next)
                    // C188: 스토리 인물 바로 앞 방문자는 처분 뒤 Next를 부르지 않고 강제 진입을 기다림
                    for (float until = Time.time + 120f; _vi < si && Time.time < until;)
                    {
                        if (_talking && !_leaving) _talkSkip = true;
                        else if (_leaving) { }
                        else if (!_decided) Decide(IsStory(V) ? Verdict.Deny : V.Correct);
                        else if (_vi == si - 1) { yield return ForcedIn(si, sc.id); if (_vi < si && _overlay == null) Next(); continue; }
                        else Next();
                        yield return null;
                    }
                }
                Expect(_vi == si && _overlay == null, $"{sc.id} 스토리 인물 {si + 1}/{_visitors.Count}번째 띄움");
                yield return new WaitForSeconds(VisitorWalk.EnterTime + 0.1f); // 걸어 들어오는 움직임이 끝날 때까지
                // 마지막 대사까지 넘김. 진00 · 위조 서류 강00: 대사가 끝나 통과 · 거부를 누를 수 있을 때까지
                bool choiceVerdict = sc.story == "jin" || sc.story == VisitorGenerator.KangForged;
                for (float until = Time.time + 60f; Time.time < until;)
                {
                    if (ChoiceOpen && sc.pick > 0) { _choicePanel.GetComponentsInChildren<Button>().First(b => b.name == $"Choice{sc.pick}").onClick.Invoke(); yield return null; continue; }
                    if (_leaving || (choiceVerdict && !_talking)) break;
                    if (_talking) _talkSkip = true;
                    yield return null;
                }
                // 프레임 0: 마지막 대사가 보이는 때. 진00 · 강00은 여기서 처분을 누름
                float t0 = Time.time;
                int bandFrames = 0, nextFrames = 0, beforeGone = 0, after = 0;
                bool pressedNext = false;
                string F(int k) => $"{sc.id}_f{k:00}";
                string State()
                {
                    var top = FaceView.LastTop;
                    string face = top == null ? "초상 없음" : $"초상 x {top.anchoredPosition.x:0} · y {top.anchoredPosition.y:0} · 밝기 {FaceView.LastTopImage.color.r:0.00}";
                    return $"방문자 {_vi + 1}/{_visitors.Count} {(_vi < _visitors.Count ? V.Story ?? "일반" : "-")} / 나가는 중 {_leaving} / 판정 띠 {_verdictBand.gameObject.activeInHierarchy} \"{_verdictText.text.Replace("\n", " ")}\" / 다음 버튼 {_nextBtn.gameObject.activeSelf} / {face} / 대화창 \"{_speech.text}\" / 창 \"{OverlayTexts()}\"";
                }
                yield return Cap(F(0) + "_last_line");
                log.AppendLine($"  f00 0.0s {State()}");
                if (choiceVerdict)
                {
                    Decide(sc.verdict);
                    log.AppendLine($"  처분 {Name(sc.verdict)} 누름 (진00 선택 {_jinChoice} · 강00 선택 {(_kangChoice.HasValue ? Name(_kangChoice.Value) : "-")} · 자살 장면 차례 {_suicidePending})");
                }
                for (int k = 1; k <= 30; k++)
                {
                    yield return new WaitForSeconds(0.2f);
                    bool gone = _vi != si || _overlay != null;
                    if (!gone)
                    {
                        beforeGone++;
                        if (_verdictBand.gameObject.activeInHierarchy) bandFrames++;
                        if (_nextBtn.gameObject.activeSelf) nextFrames++;
                    }
                    yield return Cap($"{F(k)}_{Time.time - t0:0.0}s{(gone ? "_gone" : "")}");
                    log.AppendLine($"  f{k:00} {Time.time - t0:0.0}s {State()}");
                    if (gone && ++after >= 2) break;
                    if (!gone && k == 20)
                    {
                        // 4초가 지나도 안 나가면 (다음 방문자 버튼이 있는 경우) 버튼과 같은 Next()로 넘김
                        pressedNext = true;
                        log.AppendLine("  4초 지나도 그대로 → 다음 방문자 버튼과 같은 Next()");
                        Next();
                    }
                }
                // C188 (4차 회의 버그 4): 인물이 나간 뒤 "다음 방문자" 버튼이 뜨고, 누르기 전에는 다음 방문자가 안 옴 (전 C169는 버튼 없이 스스로 다음)
                //   다음 방문자도 스토리 인물이면 강제 진입이라 버튼 없이 들어옴
                bool nextStory = si + 1 < _visitors.Count && IsStory(_visitors[si + 1]);
                bool earlyNext = !pressedNext && (_vi != si || _overlay != null) && !nextStory;
                var sounds = _soundRec.Where(s => s.day == sc.day - 1 && s.vi == si).Select(s => $"{s.name}@{s.t - t0:0.0}s").ToList();
                int stamps = _soundRec.Count(s => s.day == sc.day - 1 && s.vi == si && s.name == "Stamp");
                _soundRec.Clear();
                log.AppendLine($"  소리 (이 인물이 있는 동안, 0초 = 마지막 대사): [{string.Join(", ", sounds)}]");
                Expect(beforeGone >= 3, $"{sc.id} 나가기 전 프레임 {beforeGone}장 (3장 이상)");
                Expect(bandFrames == 0, $"{sc.id} 판정 띠 보인 프레임 {bandFrames}");
                Expect(nextStory || nextFrames >= 1, $"{sc.id} 나간 뒤 다음 방문자 버튼 보인 프레임 {nextFrames} (1장 이상)");
                Expect(!earlyNext, $"{sc.id} 다음 방문자 버튼을 누르기 전에는 다음 방문자 안 옴");
                Expect(stamps == 0, $"{sc.id} 도장 소리 {stamps}번");
                bool ok = beforeGone >= 3 && bandFrames == 0 && (nextStory || nextFrames >= 1) && !earlyNext && stamps == 0 && forcedCol != "아니오";
                table.AppendLine($"| {sc.id} | {forcedCol} | {beforeGone} | {bandFrames} | {nextFrames} | {(earlyNext ? "예" : "아니오")} | {string.Join(", ", sounds.Select(s => s.Split('@')[0]).Distinct())} | {stamps} | {(ok ? "통과" : "실패")} |");

                if (!week1) continue;
                // 그날 끝까지 (일반 방문자 맞게) → 정산
                for (float until = Time.time + 120f; Time.time < until;)
                {
                    if (_overlay != null)
                    {
                        var names = _overlay.GetComponentsInChildren<Button>().Select(b => b.name).ToList();
                        if (names.Contains("Continue") && _suicideShown && !names.Contains("Next"))
                        {
                            yield return Cap($"{sc.id}_suicide");
                            log.AppendLine($"  강00의 자살 장면: \"{OverlayTexts()}\"");
                            _overlay.GetComponentsInChildren<Button>().First(b => b.name == "Continue").onClick.Invoke();
                            yield return null;
                            continue;
                        }
                        break;
                    }
                    if (_talking && !_leaving) _talkSkip = true;
                    else if (_leaving) { }
                    else if (!_decided) Decide(IsStory(V) ? sc.verdict : V.Correct);
                    else Next();
                    yield return null;
                }
                _suicideShown = false;
                yield return new WaitForSeconds(0.2f);
                yield return Cap($"{sc.id}_settlement");
                bool bomb = _kangChoice.HasValue && DayLedger.BombEnding(_jinChoice == "통과", _kangChoice.Value);
                log.AppendLine($"  정산: 정답 {_ledger.CorrectCount} · 실수 {_ledger.Mistakes} → {_ledger.Stage} / 배급 +{_ledger.Earned} 벌점 -{_ledger.Penalty} 사례 +{_ledger.Bonus} = {_ledger.Total}");
                log.AppendLine($"  정산 판정 목록: {string.Join(" / ", _ledger.Entries.Select(e => $"{(DayLedger.IsChoice(e.Visitor) ? "●" : e.Correct ? "○" : "×")} {Who(e.Visitor)} {Name(e.Chosen)}"))}");
                log.AppendLine($"  엔딩 조건: 진00 선택 {_jinChoice ?? "-"} · 강00 선택 {(_kangChoice.HasValue ? Name(_kangChoice.Value) : "-")} · 강00 자살 {_kangSuicide} · 자폭 배드 엔딩 {bomb} · 강00의 사례 {_kangThanked}");
                log.AppendLine($"  정산 화면 글자: {string.Join(" / ", _overlay == null ? new string[0] : _overlay.GetComponentsInChildren<Text>().Select(x => x.text.Replace("\n", " ")))}");
            }
            log.AppendLine($"실패 {fails}건");
            File.WriteAllText(Path.Combine(dir, "leavecheck_table.txt"), table.ToString());
            File.WriteAllText(Path.Combine(dir, "leavecheck_log.txt"), log.ToString());
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-stay") >= 0) { _soundRec = null; yield break; }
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

        // ───────────── C161 DB 칸 3상태 · C165 서류 직접 펼침 확인 (-dbtabcheck <폴더>, 서류 탭 줄은 C165에서 없앰) ─────────────
        // 기본: ① 2일차 DB 칸 정상 ② 2일차 결과 없음 (DB에 없는 사람) ③ 6일차 한00 (검색할 이름 없음 = 잠금·검색 중)
        //       ④ 서류: 1일차 (1장) · 3일차 (3장) · 9일차 (범죄 DB 탭) · 10일차 (4장 + 범죄 DB 탭). 떨어짐 0~0.7초 0.1초마다 가림 검사 · 작은 서류 클릭 펼침 · 다시 클릭 접힘
        // 한 장면만 (E9): -day N -visitor K [-kind 오류] [-stay] → N일차 K번째 방문자의 떨어짐 · DB 칸 · 매뉴얼 · 범죄 DB (9일차~) · 서류마다 펼침·접힘. -alldays → 1~10일차
        // 글자 크기 목록 (X23): 장면마다 단말기 칸 · 서류 검토 칸 글자 전부의 화면 크기(px). 기준 20px 미만 수를 적음
        IEnumerator DbTabCheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var log = new StringBuilder();
            int n = 0, below = 0, fails = 0;
            const int MinPx = 20;
            float settle = DropTime + DropStagger * 3 + 0.3f;
            IEnumerator Shot(string name, float wait = 0.3f)
            {
                yield return new WaitForSeconds(wait);
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, $"{++n:00}_{name}.png"));
                log.AppendLine($"shot {n:00}_{name}");
                yield return null;
            }
            void Expect(bool ok, string what) { if (!ok) fails++; log.AppendLine($"  {(ok ? "통과" : "실패")} — {what}"); }
            Visitor Make(ErrorKind kind, int seed, Func<Visitor, bool> want = null)
            {
                var gen = new VisitorGenerator(_db, seed);
                for (int i = 0; i < 300; i++) { var v = gen.Generate(Day, kind); if (want == null || want(v)) return v; }
                return null;
            }
            void Enter(int day) { StopTalk(); ChooseDay(day - 1); StartDay(); }
            void Show(int idx, Visitor v = null) { StopTalk(); _vi = Mathf.Clamp(idx, 0, _visitors.Count - 1); if (v != null) _visitors[_vi] = v; ShowVisitor(); StopTalk(); }
            // C194: 자동 맞춤 크기는 이미 화면 배율이 곱해진 값 → 배율(pixelsPerUnit)로 나눈 뒤 lossyScale을 한 번만 곱함
            static int Px(Text t) => Mathf.RoundToInt((t.resizeTextForBestFit ? t.cachedTextGenerator.fontSizeUsedForBestFit / (t.pixelsPerUnit > 0 ? t.pixelsPerUnit : 1f) : t.fontSize) * t.transform.lossyScale.y);
            // C164 제외 묶음 (읽으라고 둔 글자가 아님): 작은 서류 그림 속 제목 · 잠긴 검사 칸 (준비 중)
            static string Excl(Text t)
            {
                var p = t.transform.parent;
                if (t.name == "Title" && p.name == "Button") return "작은 서류 그림 속 제목 (C161 전과 같은 크기, 펼치면 제목 22~24px)";
                if (p.name.StartsWith("Level") && p.GetComponentsInChildren<Text>().Any(x => x.text == "(준비 중)")) return "잠긴 검사 칸 (준비 중)";
                return null;
            }
            // C164: 칸에 맞춰 줄이는 글자가 가장 작은 크기에서도 칸에 다 안 들어가 잘렸는지 (줄인 크기로 다시 재서 칸 높이와 비교)
            static bool Cut(Text t)
            {
                if (!t.resizeTextForBestFit) return false;
                var r = t.rectTransform.rect;
                var set = t.GetGenerationSettings(r.size);
                set.resizeTextForBestFit = false;
                float scale = t.pixelsPerUnit > 0 ? t.pixelsPerUnit : 1f;
                // C194: fontSizeUsedForBestFit는 배율이 곱해진 값, 생성 설정은 배율 전 크기를 받음
                set.fontSize = t.cachedTextGenerator.fontSizeUsedForBestFit > 0 ? Mathf.RoundToInt(t.cachedTextGenerator.fontSizeUsedForBestFit / scale) : t.fontSize;
                float h = t.cachedTextGeneratorForLayout.GetPreferredHeight(t.text, set) / scale;
                if (t.horizontalOverflow == HorizontalWrapMode.Overflow) return h > r.height + 2f;
                return h > r.height + 2f;
            }
            int cutTotal = 0, exclTotal = 0;
            var boxes = new List<(string tag, string tab, float x0, float x1)>(); // C167 단말기 탭 박스 양끝
            // 단말기 칸 · 서류 검토 칸 안 보이는 글자 전부 (빈 글자 제외)
            void Fonts(string scene)
            {
                Canvas.ForceUpdateCanvases();
                var roots = new[] { _termContent.parent, _desk };
                var texts = roots.SelectMany(r => r.GetComponentsInChildren<Text>()).Where(t => !string.IsNullOrEmpty(t.text)).ToList();
                int low = texts.Count(t => Px(t) < MinPx && Excl(t) == null);
                int ex = texts.Count(t => Px(t) < MinPx && Excl(t) != null);
                int cut = texts.Count(Cut);
                below += low; exclTotal += ex; cutTotal += cut;
                log.AppendLine($"  글자 크기 [{scene}] {texts.Count}개, {MinPx}px 미만 {low}개 (제외 묶음 {ex}개), 잘림 {cut}개");
                foreach (var t in texts)
                {
                    string tag = Px(t) < MinPx ? (Excl(t) is string e ? $"제외({e}) " : "미만 ") : "";
                    log.AppendLine($"    {tag}{(Cut(t) ? "잘림 " : "")}{t.transform.parent.name}/{t.name} {Px(t)}px \"{t.text.Replace("\n", " ")}\"");
                }
            }
            // C164: 규칙 및 매뉴얼 탭 (항목이 넘치면 맨 아래까지 내린 장면도) · 범죄 DB 탭 (9일차~). 끝나면 주민등록 DB 탭으로 돌림
            IEnumerator Terms(string tag)
            {
                _termTab = 1; RebuildTerminal();
                yield return Shot($"{tag}_manual", 0.3f);
                TermBox(tag, "규칙 및 매뉴얼");
                Fonts($"{tag} 규칙 및 매뉴얼");
                var sr = _termContent.GetComponentInChildren<ScrollRect>();
                if (sr != null && sr.content.rect.height > sr.viewport.rect.height + 1f)
                {
                    log.AppendLine($"  매뉴얼 항목 칸 넘침 → 휠 스크롤 (보이는 높이 {sr.viewport.rect.height:0} / 전체 {sr.content.rect.height:0})");
                    sr.verticalNormalizedPosition = 0f;
                    yield return Shot($"{tag}_manual_end", 0.3f);
                }
                if (Day.HasCrimeDb)
                {
                    _termTab = 2; RebuildTerminal();
                    yield return Shot($"{tag}_crimedb", 0.3f);
                    TermBox(tag, "범죄 DB");
                    Fonts($"{tag} 범죄 DB");
                }
                // C167: 이 장면의 탭마다 박스 양끝이 같은지 (4px 이내)
                var mine = boxes.Where(b => b.tag == tag).ToList();
                if (mine.Count > 1)
                {
                    float dl = mine.Max(b => b.x0) - mine.Min(b => b.x0), dr = mine.Max(b => b.x1) - mine.Min(b => b.x1);
                    Expect(dl <= 4f && dr <= 4f, $"{tag} 단말기 탭 박스 양끝 차이 왼쪽 {dl:0}px · 오른쪽 {dr:0}px ({string.Join(" / ", mine.Select(b => $"{b.tab} {b.x0:0}~{b.x1:0}"))})");
                }
                _termTab = 0; RebuildTerminal();
            }
            // C167: 단말기 칸 박스 양끝 (화면 px, 왼쪽 0) = 단말기 칸 안 보이는 그림·칸 전부의 가장 왼쪽·오른쪽
            void TermBox(string tag, string tab)
            {
                Canvas.ForceUpdateCanvases();
                float x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue;
                var c = new Vector3[4];
                foreach (var g in _termContent.GetComponentsInChildren<Image>())
                {
                    if (g.color.a < 0.02f) continue;
                    g.rectTransform.GetWorldCorners(c);
                    x0 = Mathf.Min(x0, c[0].x); x1 = Mathf.Max(x1, c[2].x); y0 = Mathf.Min(y0, c[0].y); y1 = Mathf.Max(y1, c[2].y);
                }
                boxes.Add((tag, tab, x0, x1));
                log.AppendLine($"  단말기 박스 [{tag} {tab}] x {x0:0}~{x1:0}px (폭 {x1 - x0:0}) · 화면 위에서 y {Screen.height - y1:0}~{Screen.height - y0:0}px");
            }
            string Pic(Image i) => i == null || i.sprite == null ? "그림 없음" : string.IsNullOrEmpty(i.sprite.name) ? i.sprite.texture.name : i.sprite.name;
            string DbArt() => string.Join(", ", _termContent.GetComponentsInChildren<Image>().Where(i => i.name == "Art").Select(Pic));
            IEnumerator Db(string tag)
            {
                _termTab = 0; RebuildTerminal();
                yield return Shot($"{tag}_db", settle); // C164: 작은 서류가 다 내려온 뒤 (내려오는 중엔 글자가 안 그려져 0px로 적힘)
                var r = Record;
                string state = r != null ? "정상" : NoSearch ? "잠금(검색 중)" : "결과 없음";
                log.AppendLine($"  DB 칸 {Day.DayLabel} {Who(V)} 상태 {state} / 그림 {DbArt()} / 글자 [{string.Join(" / ", _termContent.GetComponentsInChildren<Text>().Select(x => x.text.Replace("\n", " ")).Where(x => x != ""))}]");
                TermBox(tag, "주민등록 DB " + state);
                Fonts($"{tag} DB {state}");
            }
            // C165: 서류 탭 줄 없음 확인 (DocTabs 줄 · DocTab 버튼 · 받침 그림이 서류 검토 칸에 0개)
            int TabBarCount() => _desk.GetComponentsInChildren<Transform>(true).Count(x => x.name == "DocTabs" || x.name.StartsWith("DocTab") || x.name == "Shelf");
            Button SmallBtn(int i) => _smallDocs[i].GetComponentInChildren<Button>(true);
            Rect InDesk(RectTransform r)
            {
                var c = new Vector3[4]; r.GetWorldCorners(c);
                Vector2 a = _desk.InverseTransformPoint(c[0]), b = _desk.InverseTransformPoint(c[2]);
                return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
            }
            static bool Under(Transform t, Transform p) { for (; t != null; t = t.parent) if (t == p) return true; return false; }
            // 떨어지는 서류를 가리는 것: 서류 검토 칸 안에서 그 서류보다 나중에 그려지는(위에 보이는) 보이는 그림·글자 중 서류 자리(칸 안에 보이는 부분)와 겹치는 것
            List<string> Covers()
            {
                Canvas.ForceUpdateCanvases();
                var all = _desk.GetComponentsInChildren<Graphic>().ToList(); // 그리는 순서 (같은 캔버스)
                var deskR = _desk.rect;
                var res = new List<string>();
                // 글자는 칸 전체가 아니라 실제 글자가 차지하는 자리 (정렬대로 칸 안에 놓인 글자 폭·높이)
                Rect Drawn(Graphic g)
                {
                    var r = InDesk(g.rectTransform);
                    if (g is not Text tx) return r;
                    float sx = r.width / Mathf.Max(1f, tx.rectTransform.rect.width), sy = r.height / Mathf.Max(1f, tx.rectTransform.rect.height);
                    float w = Mathf.Min(r.width, tx.preferredWidth * sx), hh = Mathf.Min(r.height, tx.preferredHeight * sy);
                    int ax = (int)tx.alignment % 3, ay = (int)tx.alignment / 3; // 0 왼·위 · 1 가운데 · 2 오른·아래
                    float x = ax == 0 ? r.xMin : ax == 1 ? r.center.x - w / 2 : r.xMax - w;
                    float y = ay == 0 ? r.yMax - hh : ay == 1 ? r.center.y - hh / 2 : r.yMin;
                    return new Rect(x, y, w, hh);
                }
                foreach (var doc in _smallDocs)
                {
                    var face = doc.GetComponentInChildren<Button>(); // 보이는 서류 = 버튼 그림 (자리 칸은 서류보다 넓음)
                    var dr = InDesk(face != null ? face.image.rectTransform : doc);
                    var vis = Rect.MinMaxRect(Mathf.Max(dr.xMin, deskR.xMin), Mathf.Max(dr.yMin, deskR.yMin), Mathf.Min(dr.xMax, deskR.xMax), Mathf.Min(dr.yMax, deskR.yMax));
                    if (vis.width <= 1f || vis.height <= 1f) continue; // 아직 칸 위 (안 보임)
                    int last = all.FindLastIndex(g => Under(g.transform, doc));
                    for (int gi = last + 1; gi < all.Count; gi++)
                    {
                        var g = all[gi];
                        if (Under(g.transform, doc) || g.color.a < 0.02f || (g is Text tx && string.IsNullOrEmpty(tx.text))) continue;
                        var gr = Drawn(g);
                        if (gr.Overlaps(vis) && Mathf.Min(gr.xMax, vis.xMax) - Mathf.Max(gr.xMin, vis.xMin) > 1f && Mathf.Min(gr.yMax, vis.yMax) - Mathf.Max(gr.yMin, vis.yMin) > 1f)
                            res.Add($"{doc.name} ← {g.transform.parent?.name}/{g.name}");
                    }
                }
                return res;
            }
            int coverTotal = 0;
            // 떨어지는 0~0.7초를 0.1초마다: 가리는 것 수 (shoot이면 프레임마다 캡처). Show 바로 뒤에 부름
            // C167: 프레임 시간을 1/60초로 고정 (Time.captureDeltaTime)하고 떨어짐을 처음부터 다시 시작 → 6프레임마다 0.0·0.1·…·0.7초 정확히. 캡처는 그 프레임 그대로 (CaptureScreenshotAsTexture)
            IEnumerator Drop(string tag, bool shoot)
            {
                const int Fps = 60;
                Time.captureDeltaTime = 1f / Fps;
                if (_dropCo != null) StopCoroutine(_dropCo);
                _dropCo = StartCoroutine(DropDocs(new List<RectTransform>(_smallDocs)));
                int frame = 0;
                for (int f = 0; f <= 7; f++)
                {
                    while (frame < f * Fps / 10) { yield return null; frame++; }
                    yield return new WaitForEndOfFrame();
                    var cv = Covers();
                    coverTotal += cv.Count;
                    if (shoot)
                    {
                        var tex = ScreenCapture.CaptureScreenshotAsTexture();
                        File.WriteAllBytes(Path.Combine(dir, $"{++n:00}_{tag}_drop_{f / 10f:0.0}s.png"), tex.EncodeToPNG());
                        Destroy(tex);
                    }
                    log.AppendLine($"  떨어짐 {tag} {f / 10f:0.0}초 (떨어짐 시각 {_dropT:0.00}초, {frame}프레임) 가림 {cv.Count}개{(cv.Count > 0 ? " [" + string.Join(", ", cv.Distinct()) + "]" : "")}{(shoot ? $" shot {n:00}" : "")}");
                    Expect(Mathf.Abs(_dropT - f / 10f) < 0.02f, $"{tag} 떨어짐 시각 {f / 10f:0.0}초 = {_dropT:0.00}초");
                }
                Time.captureDeltaTime = 0f;
                Expect(TabBarCount() == 0, $"{tag} 서류 탭 줄 0 (탭·받침 {TabBarCount()}개)");
            }
            // C165: 서류를 플레이어처럼 펼침 — 작은 서류 클릭 → 펼침, 펼친 서류 다시 클릭 → 작은 서류 자리로 접힘 (서류 종류마다 캡처)
            IEnumerator Docs(string tag)
            {
                CloseDoc();
                yield return Shot($"{tag}_docs_closed", settle);
                log.AppendLine($"  {Day.DayLabel} {Who(V)} 서류 [{string.Join(", ", _docKinds.Select(DocName))}] 닫힘, 서류 탭 줄 {TabBarCount()}개");
                Expect(TabBarCount() == 0, $"{tag} 서류 탭 줄 0");
                Fonts($"{tag} 서류 닫힘");
                yield return Terms(tag);
                for (int i = 0; i < _docKinds.Count; i++)
                {
                    var sb = SmallBtn(i);
                    if (sb == null) { Expect(false, $"{tag} {DocName(_docKinds[i])} 작은 서류 버튼 없음"); continue; }
                    sb.onClick.Invoke(); // 작은 서류 클릭
                    yield return Shot($"{tag}_open{i + 1}_{GrabKey(_docKinds[i])}", ZoomTime + 0.3f);
                    Expect(DocOpen && _tab == i, $"{tag} {DocName(_docKinds[i])} 작은 서류 클릭 → 펼침");
                    Fonts($"{tag} {DocName(_docKinds[i])} 열림");
                    _docView.GetComponent<Button>().onClick.Invoke(); // 펼친 서류 다시 클릭 → 접힘
                    yield return new WaitForSeconds(ZoomTime + 0.2f);
                    Expect(!DocOpen, $"{tag} {DocName(_docKinds[i])} 다시 클릭 → 접힘");
                    yield return Shot($"{tag}_close{i + 1}_{GrabKey(_docKinds[i])}", 0.1f);
                }
            }

            yield return null;
            log.AppendLine($"[{DateTime.Now:HH:mm:ss}] seed {_seed} / 화면 {Screen.width}x{Screen.height} / 일차 {_days.Count}개 / 글자 기준 {MinPx}px");
            int argDay = ArgInt("-day", 0);
            bool stay = Array.IndexOf(Environment.GetCommandLineArgs(), "-stay") >= 0;
            if (argDay >= 1 && argDay <= _days.Count)
            {
                Enter(argDay);
                Visitor kv = null;
                string kindArg = ArgStr("-kind");
                if (kindArg != null && Enum.TryParse(kindArg, out ErrorKind kk)) kv = Make(kk, _seed + argDay);
                Show(ArgInt("-visitor", 1) - 1, kv);
                string tag = $"day{argDay}_v{_vi + 1}";
                yield return Drop(tag, true);
                if (DbDay) yield return Db(tag);
                yield return Docs(tag);
            }
            else if (Array.IndexOf(Environment.GetCommandLineArgs(), "-alldays") >= 0)
            {
                // C164: 1~10일차 모두. 날마다 그날 서류를 다 낸 정상 방문자 → 떨어짐(가림) · DB 칸 · 서류 닫힘 · 매뉴얼(·범죄 DB) · 서류마다 펼침·접힘 글자 크기
                for (int d = 1; d <= _days.Count; d++)
                {
                    log.AppendLine($"── {d}일차");
                    Enter(d);
                    var v = Make(ErrorKind.None, _seed + d, x => !x.PassMissing && (!CertDay || x.Cert != null) && (!PermitDay || x.Permit != null) && (!Day.HasDetail || x.Detail != null));
                    Show(0, v);
                    yield return Drop($"day{d}", false);
                    if (DbDay) yield return Db($"day{d}");
                    yield return Docs($"day{d}");
                }
            }
            else
            {
                log.AppendLine("── ① DB 칸 정상 (2일차)");
                Enter(2);
                int at = _visitors.FindIndex(v => !v.PassMissing && _db.FindByName(v.Pass.Name) != null && v.Story == null);
                Show(at);
                yield return Db("day2_normal");
                Expect(Record != null, "2일차 DB 칸 정상 장면");
                log.AppendLine("── ② DB 칸 결과 없음 (2일차, DB에 없는 사람)");
                Show(at, Make(ErrorKind.NotInDatabase, _seed + 2));
                yield return Db("day2_noresult");
                Expect(Record == null && !NoSearch, "2일차 DB 칸 결과 없음 장면");
                log.AppendLine("── ③ DB 칸 잠금·검색 중 (6일차 한00, 검색할 이름 없음)");
                Enter(6);
                int h = _visitors.FindIndex(v => v.Story == Week2Story.Han6);
                Show(h);
                yield return Db("day6_han6_search");
                Expect(NoSearch, "6일차 한00 검색할 이름 없음 장면");
                log.AppendLine("── ④ 서류 직접 펼침 (탭 줄 없음, C165): 떨어짐 0~0.7초 · 서류마다 클릭 펼침·접힘");
                Enter(1); Show(_visitors.FindIndex(v => !v.PassMissing));
                yield return Drop("day1", true);
                yield return Docs("day1");
                Enter(3); Show(0, Make(ErrorKind.None, _seed + 3, v => !v.PassMissing && v.Cert != null && v.Permit != null));
                yield return Drop("day3", true);
                yield return Docs("day3");
                log.AppendLine("── ⑤ 범죄 DB (9일차, 범죄기록 있는 방문자)");
                Enter(9);
                int c9 = _visitors.FindIndex(v => v.Story == null && !v.PassMissing && !string.IsNullOrEmpty(v.Pass.CriminalRecord) && v.Pass.CriminalRecord != "없음");
                Show(Mathf.Max(0, c9));
                yield return Drop("day9", true);
                Expect(Day.HasCrimeDb, "9일차 범죄 DB 탭 있음");
                if (DbDay) yield return Db("day9");
                yield return Docs("day9"); // Terms 안에서 범죄 DB 탭 캡처 (day9_crimedb)
                // C188: 10일차 정밀 검역 소견서 없음 (3주차 이후) → 서울 외 사람도 서류 3장
                Enter(10); Show(0, Make(ErrorKind.None, _seed + 10, v => !v.PassMissing && v.Cert != null && v.Permit != null && !ResidentDatabase.IsSeoul(v.Pass.Address)));
                yield return Drop("day10", true);
                if (DbDay) yield return Db("day10");
                yield return Docs("day10"); // 범죄 DB 탭 캡처 (day10_crimedb)
                Expect(_docKinds.Count == 3 && !_docKinds.Contains(Doc.Detail), $"10일차 서울 외 사람 서류 3장 · 정밀 없음 [{string.Join(", ", _docKinds.Select(DocName))}]");
            }
            log.AppendLine($"떨어지는 서류 가림 합계 {coverTotal}개 (0~0.7초, 0.1초마다)");
            if (coverTotal > 0) fails++;
            log.AppendLine($"글자 {MinPx}px 미만 합계 {below}개 (제외 묶음 {exclTotal}개 따로)");
            log.AppendLine($"잘린 글자 합계 {cutTotal}개");
            log.AppendLine($"실패 {fails}건");
            log.AppendLine(OverflowLog());
            File.WriteAllText(Path.Combine(dir, "dbtabcheck_log.txt"), log.ToString());
            if (stay) yield break;
            yield return new WaitForSeconds(0.5f);
            Application.Quit();
        }

        // ───────────── C175 검사 모드 날짜 칸 대조 확인 (-datecheck <폴더>) ─────────────
        // 플레이어처럼: 검사 모드 켬 → 서류 펼침 → 칸 클릭 (그 자리 맨 위 UI를 누름) → 서류 다시 클릭으로 접음 → 다른 서류 펼침 → 칸 클릭 → 안내 줄 캡처
        // 기본: ① 2일차 4번째 방문자 — 발급일 ↔ 검사일 (양쪽 순서) · 생년월일 ↔ DB · 이름 · 주민번호 ↔ DB · 통행증 이름 ↔ 소견서 이름
        //        + 같은 방문자 검사일을 오늘(같은 날) · 2일 전(다른 날)으로 바꾼 장면 ② 1~4일차 첫 방문자(서류 다 낸 사람)
        // 한 장면만 (E9): -day N -visitor K [-stay]
        IEnumerator DateCheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var log = new StringBuilder();
            int n = 0, fails = 0, pairs = 0;
            float settle = DropTime + DropStagger * 3 + 0.3f;
            IEnumerator Shot(string name, float wait = 0.3f)
            {
                yield return new WaitForSeconds(wait);
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, $"{++n:00}_{name}.png"));
                log.AppendLine($"  shot {n:00}_{name}");
                yield return null;
            }
            void Expect(bool ok, string what) { if (!ok) fails++; log.AppendLine($"  {(ok ? "통과" : "실패")} — {what}"); }
            void Enter(int day) { StopTalk(); ChooseDay(day - 1); StartDay(); }
            void Show(int idx) { StopTalk(); _vi = Mathf.Clamp(idx, 0, _visitors.Count - 1); ShowVisitor(); StopTalk(); }
            // C194: 자동 맞춤 크기는 이미 화면 배율이 곱해진 값 → 배율(pixelsPerUnit)로 나눈 뒤 lossyScale을 한 번만 곱함
            static int Px(Text t) => Mathf.RoundToInt((t.resizeTextForBestFit ? t.cachedTextGenerator.fontSizeUsedForBestFit / (t.pixelsPerUnit > 0 ? t.pixelsPerUnit : 1f) : t.fontSize) * t.transform.lossyScale.y);
            static Doc? DocOf(Source s) => s switch { Source.TravelPass => Doc.Pass, Source.Quarantine => Doc.Cert, Source.QuarantineDetail => Doc.Detail, Source.EntryPermit => Doc.Permit, _ => null };
            static string SrcName(Source s) => s switch { Source.TravelPass => "통행증", Source.Quarantine => "검역 소견서", Source.QuarantineDetail => "정밀 소견서", Source.EntryPermit => "입성 사유서", Source.Database => "DB", _ => s.ToString() };
            // 그 서류가 펼쳐져 있게: 다른 서류가 펼쳐져 있으면 펼친 서류를 다시 클릭해 접고, 작은 서류를 클릭해 펼침
            IEnumerator Ensure(Source s)
            {
                var d = DocOf(s);
                if (d == null) yield break;
                if (DocOpen && _tab >= 0 && _docKinds[_tab] == d) yield break;
                if (DocOpen)
                {
                    _docView.GetComponent<Button>().onClick.Invoke(); // 펼친 서류 빈 곳 클릭 → 접힘
                    yield return new WaitForSeconds(ZoomTime + 0.15f);
                }
                int i = _docKinds.IndexOf(d.Value);
                if (i < 0) yield break;
                _smallDocs[i].GetComponentInChildren<Button>(true).onClick.Invoke(); // 작은 서류 클릭 → 펼침
                yield return new WaitForSeconds(ZoomTime + 0.15f);
            }
            // 칸 가운데를 실제로 누름 (그 자리 맨 위 UI). 그 UI가 칸 안인지 돌려줌
            bool Click(Source s, Field f, out string hitName)
            {
                hitName = "칸 없음";
                var cell = _cells.FirstOrDefault(c => c.Src == s && c.Field == f);
                if (cell == null || cell.Bg == null) return false;
                Canvas.ForceUpdateCanvases();
                var r = cell.Bg.rectTransform;
                var pos = RectTransformUtility.WorldToScreenPoint(null, r.TransformPoint(r.rect.center));
                var ped = new PointerEventData(EventSystem.current) { position = pos };
                var hits = new List<RaycastResult>();
                EventSystem.current.RaycastAll(ped, hits);
                if (hits.Count == 0) { hitName = "맞은 UI 없음"; return false; }
                var top = hits[0].gameObject;
                hitName = $"{top.transform.parent?.name}/{top.name}";
                ExecuteEvents.ExecuteHierarchy(top, ped, ExecuteEvents.pointerClickHandler);
                return top.transform.IsChildOf(r);
            }
            IEnumerator Pair(string tag, Source sa, Field fa, Source sb, Field fb)
            {
                pairs++;
                string va = Inspector.Value(V, Record, sa, fa), vb = Inspector.Value(V, Record, sb, fb);
                string name = $"{SrcName(sa)} {Fmt.FieldName(fa)} \"{va}\" ↔ {SrcName(sb)} {Fmt.FieldName(fb)} \"{vb}\"";
                if (va == null || vb == null || (!DbDay && (sa == Source.Database || sb == Source.Database))) { log.AppendLine($"  [{tag}] 건너뜀 — 그날 화면에 없는 칸: {name}"); yield break; }
                if (!_inspect) SetInspect(true);
                _pickA = null;
                yield return Ensure(sa);
                bool okA = Click(sa, fa, out string ha);
                string first = _inspectLine.text;
                yield return Ensure(sb);
                string keep = _pickA == null ? "선택 없음" : $"{SrcName(_pickA.Src)} {Fmt.FieldName(_pickA.Field)}";
                bool okB = Click(sb, fb, out string hb);
                string line = _inspectLine.text;
                bool same = va == vb;
                string got = line.Contains("불일치") ? "불일치" : line.Contains("일치") ? "일치" : line.Contains("관련 없음") ? "관련 없음" : "표시 없음";
                yield return Shot(tag);
                log.AppendLine($"  [{tag}] {name}");
                log.AppendLine($"    첫 클릭 맞은 UI {ha} (칸 안 {okA}) → \"{first}\" / 서류 바꾼 뒤 고른 칸 {keep} / 둘째 클릭 맞은 UI {hb} (칸 안 {okB}) → 안내 줄 \"{line}\" ({Px(_inspectLine)}px)");
                Expect(okA && okB, $"{tag} 두 칸 모두 다른 UI에 안 덮이고 눌림");
                Expect(got == (same ? "일치" : "불일치"), $"{tag} 값이 {(same ? "같음" : "다름")} → 기대 {(same ? "일치" : "불일치")} / 표시 {got}");
                _pickA = null;
            }
            // 이 방문자의 대조 묶음: 날짜 칸 (발급일 ↔ 검사일 양쪽 순서 · 정밀 소견서 검사일 · 생년월일 ↔ DB) + 기존 이름 · 번호 칸
            IEnumerator Set(string tag)
            {
                _termTab = 0; RebuildTerminal();
                yield return new WaitForSeconds(settle);
                log.AppendLine($"── {tag}: {Day.DayLabel} {_vi + 1}번째 {Who(V)} 서류 [{string.Join(", ", _docKinds.Select(DocName))}] DB {(Record != null ? "있음" : "없음")} 정답 {V.Correct} ({V.Reason})");
                yield return Pair($"{tag}_issue_test", Source.TravelPass, Field.IssueDate, Source.Quarantine, Field.TestDate);
                yield return Pair($"{tag}_test_issue", Source.Quarantine, Field.TestDate, Source.TravelPass, Field.IssueDate);
                yield return Pair($"{tag}_issue_detail", Source.TravelPass, Field.IssueDate, Source.QuarantineDetail, Field.TestDate);
                yield return Pair($"{tag}_birth_db", Source.TravelPass, Field.BirthDate, Source.Database, Field.BirthDate);
                yield return Pair($"{tag}_name_db", Source.TravelPass, Field.Name, Source.Database, Field.Name);
                yield return Pair($"{tag}_id_db", Source.TravelPass, Field.ResidentId, Source.Database, Field.ResidentId);
                yield return Pair($"{tag}_name_cert", Source.TravelPass, Field.Name, Source.Quarantine, Field.Name);
                // 날짜 칸이 아닌 서로 다른 칸은 그대로 관련 없음
                var u = Inspector.Compare(V, Record, Source.TravelPass, Field.BirthDate, Source.TravelPass, Field.IssueDate);
                var u2 = Inspector.Compare(V, Record, Source.TravelPass, Field.Name, Source.Quarantine, Field.TestDate);
                Expect(u == CompareResult.Unrelated && u2 == CompareResult.Unrelated, $"{tag} 생년월일 ↔ 발급일 {u} · 이름 ↔ 검사일 {u2} (관련 없음 그대로)");
                SetInspect(false);
                CloseDoc();
            }

            yield return null;
            log.AppendLine($"[{DateTime.Now:HH:mm:ss}] seed {_seed} / 화면 {Screen.width}x{Screen.height} / 안내 줄 그림 {(_lineArt != null ? "있음" : "없음")}");
            int argDay = ArgInt("-day", 0);
            bool stay = Array.IndexOf(Environment.GetCommandLineArgs(), "-stay") >= 0;
            if (argDay >= 1 && argDay <= _days.Count)
            {
                Enter(argDay);
                Show(ArgInt("-visitor", 1) - 1);
                yield return Set($"day{argDay}_v{_vi + 1}");
            }
            else
            {
                Enter(2);
                Show(3);
                yield return Set("day2_v4");
                if (V.Cert != null && !V.PassMissing)
                {
                    var keep = V.Cert.TestDate;
                    foreach (var (days, t) in new[] { (0, "day2_v4_test_today"), (-2, "day2_v4_test_2days_ago") })
                    {
                        V.Cert.TestDate = Day.Today.AddDays(days);
                        log.AppendLine($"── {t}: (확인용으로 검사일을 {Fmt.Date(V.Cert.TestDate)}로 바꿈)");
                        _termTab = 0; RebuildTerminal();
                        yield return Pair(t, Source.TravelPass, Field.IssueDate, Source.Quarantine, Field.TestDate);
                        SetInspect(false); CloseDoc();
                    }
                    V.Cert.TestDate = keep;
                }
                for (int d = 1; d <= 4 && d <= _days.Count; d++)
                {
                    Enter(d);
                    int at = _visitors.FindIndex(v => v.Story == null && !v.PassMissing && (!CertDay || v.Cert != null) && (!PermitDay || v.Permit != null));
                    Show(Mathf.Max(0, at));
                    yield return Set($"day{d}_v{_vi + 1}");
                }
            }
            log.AppendLine($"대조 쌍 {pairs}개 / 실패 {fails}건");
            File.WriteAllText(Path.Combine(dir, "datecheck_log.txt"), log.ToString());
            if (stay) yield break;
            yield return new WaitForSeconds(0.5f);
            Application.Quit();
        }

        // ───────────── C177 방문자 출생년 1950~2046 · 아이·노인 초상 · 사살 글자 확인 (-birthcheck <폴더>) ─────────────
        // 전체: ① 주민 DB 출생년 최소·최대 · 나이대별 수 · 초상별 주민 수
        //       ② 1~10일차 × seed 10개 방문자 생성 → 일반 방문자 출생년 최소·최대 · 아이(12세 이하) · 노인(70세 이상) 수
        //       ③ 1일차 안내(사살 버튼 활성화) · 아이 방문자 · 노인 방문자 · 사살 판정 띠 · 매뉴얼(→ 사살) · 9일차 범죄 DB · 매뉴얼 캡처 + 글자 크기 목록 (X23, 기준 20px)
        // 한 장면만 (E9): -day N -visitor K [-age kid|old] [-portrait P] [-stay] → N일차 K번째 방문자 (age를 주면 그 나이대, portrait를 주면 그 초상 방문자로 바꿈. C181)
        Transform VerdictRoot() { var t = _killBtn.transform; while (t != null && t.name != "Verdict") t = t.parent; return t ?? _killBtn.transform.parent; } // 판정 버튼 패널 (C181 글자 크기 비교)

        IEnumerator BirthCheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var log = new StringBuilder();
            int n = 0, below = 0, fails = 0;
            const int MinPx = 20;
            float settle = DropTime + DropStagger * 3 + 0.3f;
            IEnumerator Shot(string name, float wait = 0.3f)
            {
                yield return new WaitForSeconds(wait);
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, $"{++n:00}_{name}.png"));
                log.AppendLine($"  shot {n:00}_{name}");
                yield return null;
            }
            void Expect(bool ok, string what) { if (!ok) fails++; log.AppendLine($"  {(ok ? "통과" : "실패")} — {what}"); }
            void Enter(int day) { StopTalk(); ChooseDay(day - 1); StartDay(); }
            // C194: 자동 맞춤 크기는 이미 화면 배율이 곱해진 값 → 배율(pixelsPerUnit)로 나눈 뒤 lossyScale을 한 번만 곱함
            static int Px(Text t) => Mathf.RoundToInt((t.resizeTextForBestFit ? t.cachedTextGenerator.fontSizeUsedForBestFit / (t.pixelsPerUnit > 0 ? t.pixelsPerUnit : 1f) : t.fontSize) * t.transform.lossyScale.y);
            static int AgeOf(Visitor v) => Portraits.Age(v.Pass.BirthDate);
            static bool Normal(Visitor v) => v.Story == null && !v.PassMissing;
            static bool Kid(Visitor v) => Normal(v) && AgeOf(v) <= 12;
            static bool Old(Visitor v) => Normal(v) && AgeOf(v) >= 70;
            Visitor Find(Func<Visitor, bool> want, int seed0)
            {
                for (int s = 0; s < 200; s++)
                {
                    var gen = new VisitorGenerator(_db, seed0 + s);
                    for (int i = 0; i < 20; i++) { var v = gen.Generate(Day, ErrorKind.None); if (want(v)) return v; }
                }
                return null;
            }
            string Info(Visitor v) => $"{Who(v)} 출생 {Fmt.Date(v.Pass.BirthDate)} 나이 {AgeOf(v)} {(Portraits.IsMale(v.Pass.ResidentId) ? "남" : "여")} → p{v.Face.Portrait:00} \"{Portraits.Get(v.Face.Portrait).Caption}\" / 말 \"{v.Line}\" / 정답 {Name(v.Correct)}";
            // 글자 크기 목록 (X23): 고친 화면의 보이는 글자 전부
            void Fonts(string scene, params Transform[] roots)
            {
                Canvas.ForceUpdateCanvases();
                var texts = roots.Where(r => r != null).SelectMany(r => r.GetComponentsInChildren<Text>()).Where(t => !string.IsNullOrEmpty(t.text)).Distinct().ToList();
                int low = texts.Count(t => Px(t) < MinPx);
                below += low;
                log.AppendLine($"  글자 크기 [{scene}] {texts.Count}개, {MinPx}px 미만 {low}개");
                foreach (var t in texts) log.AppendLine($"    {(Px(t) < MinPx ? "미만 " : "")}{t.transform.parent.name}/{t.name} {Px(t)}px \"{t.text.Replace("\n", " / ")}\"");
            }
            IEnumerator ShowAs(Visitor v, string tag)
            {
                StopTalk();
                if (v != null) _visitors[_vi] = v;
                ShowVisitor();
                while (_talking) { _talkSkip = true; yield return null; }
                log.AppendLine($"── {tag}: {Day.DayLabel} {_vi + 1}번째 {Info(V)}");
                yield return Shot(tag, settle);
            }

            yield return null;
            log.AppendLine($"[{DateTime.Now:HH:mm:ss}] seed {_seed} / 화면 {Screen.width}x{Screen.height} / 출생 범위 상수 {ResidentDatabase.BirthMinYear}~{ResidentDatabase.BirthMaxYear} (Records.cs)");
            bool stay = Array.IndexOf(Environment.GetCommandLineArgs(), "-stay") >= 0;
            int argDay = ArgInt("-day", 0);
            if (argDay >= 1 && argDay <= _days.Count)
            {
                Enter(argDay);
                _vi = Mathf.Clamp(ArgInt("-visitor", 1) - 1, 0, _visitors.Count - 1);
                string age = ArgStr("-age");
                Visitor v = age == "kid" ? Find(Kid, _seed) : age == "old" ? Find(Old, _seed) : null;
                if (age != null) Expect(v != null, $"{age} 방문자 찾음");
                // C181: -portrait P → 그 초상(pP)의 일반 방문자로 바꿈
                int argPortrait = ArgInt("-portrait", 0);
                if (argPortrait > 0) { v = Find(x => Normal(x) && x.Face.Portrait == argPortrait, _seed); Expect(v != null, $"p{argPortrait:00} 방문자 찾음"); }
                yield return ShowAs(v, $"day{argDay}_v{_vi + 1}{(age != null ? "_" + age : "")}{(argPortrait > 0 ? $"_p{argPortrait:00}" : "")}");
                if (argPortrait > 0) Expect(V.Face.Portrait == argPortrait, $"화면 방문자 초상 p{V.Face.Portrait:00} = p{argPortrait:00}");
                Fonts("방문자 화면 판정 버튼 (통과 · 거부 · 사살 · 신고)", VerdictRoot());
            }
            else
            {
                // ① 주민 DB
                var all = _db.All.Where(r => r.Name != ResidentDatabase.JinName && r.Name != ResidentDatabase.KangName).ToList();
                log.AppendLine($"① 주민 DB (일반 주민 {all.Count}명): 출생 최소 {all.Min(r => r.BirthDate.Year)} · 최대 {all.Max(r => r.BirthDate.Year)} / 나이 최소 {all.Min(r => Portraits.Age(r.BirthDate))} · 최대 {all.Max(r => Portraits.Age(r.BirthDate))}");
                log.AppendLine($"  나이대: {string.Join(" · ", all.GroupBy(r => Portraits.Age(r.BirthDate) / 10 * 10).OrderBy(g => g.Key).Select(g => $"{g.Key}대 {g.Count()}"))}");
                Expect(all.All(r => r.BirthDate.Year >= 1950 && r.BirthDate.Year <= 2046), "주민 DB 출생 모두 1950~2046");
                var use = all.GroupBy(r => r.Face.Portrait).ToDictionary(g => g.Key, g => g.Count());
                log.AppendLine($"  초상별 주민 수: {string.Join(" ", Enumerable.Range(1, 30).Select(i => $"p{i:00}={(use.TryGetValue(i, out int c) ? c : 0)}{(Portraits.IsReserved(i) ? "(예약)" : "")}"))}");
                log.AppendLine($"  주민 DB에 안 나온 일반 초상: {string.Join(" ", Enumerable.Range(1, 30).Where(i => !Portraits.IsReserved(i) && !use.ContainsKey(i)).Select(i => $"p{i:00}"))}");
                log.AppendLine($"  주민 목록: {string.Join(" | ", all.OrderBy(r => r.BirthDate).Select(PortraitLog))}");

                // ② 방문자 생성 (1~10일차 × seed 10개)
                var made = new List<Visitor>();
                for (int s = 0; s < 10; s++)
                    foreach (var d in _days)
                    {
                        var gen = new VisitorGenerator(_db, 1000 + s * 31 + d.Day) { Story = new Week2State() };
                        made.AddRange(gen.GenerateDay(d));
                    }
                var normal = made.Where(Normal).ToList();
                var years = normal.Select(v => v.Pass.BirthDate.Year).ToList();
                log.AppendLine($"② 방문자 생성 {made.Count}명 (1~{_days.Count}일차 × seed 10개) · 일반 방문자 {normal.Count}명 (스토리 인물 · 통행증 없음 {made.Count - normal.Count}명 뺌)");
                log.AppendLine($"  일반 방문자 출생 최소 {years.Min()} · 최대 {years.Max()} / 나이 최소 {normal.Min(AgeOf)} · 최대 {normal.Max(AgeOf)}");
                log.AppendLine($"  아이(12세 이하) {normal.Count(Kid)}명 · 노인(70세 이상) {normal.Count(Old)}명 · 19세 미만 {normal.Count(v => AgeOf(v) < 19)}명 · 60세 초과 {normal.Count(v => AgeOf(v) > 60)}명");
                log.AppendLine($"  방문자에 나온 초상: {string.Join(" ", normal.GroupBy(v => v.Face.Portrait).OrderBy(g => g.Key).Select(g => $"p{g.Key:00}={g.Count()}"))}");
                var story = made.Where(v => v.Story != null).Select(v => v.Face.Portrait).Distinct().OrderBy(x => x);
                log.AppendLine($"  스토리 인물 초상: {string.Join(" ", story.Select(x => $"p{x:00}"))}");
                Expect(normal.Count >= 50, "일반 방문자 50명 이상");
                Expect(years.Min() >= 1950 && years.Max() <= 2046, $"방문자 출생 {years.Min()}~{years.Max()} 가 1950~2046 안");
                var shownIds = new HashSet<int>(normal.Select(v => v.Face.Portrait).Concat(made.Where(v => v.Story != null).Select(v => v.Face.Portrait)));
                log.AppendLine($"  일반 · 스토리 방문자 모두 합쳐 안 나온 초상: {string.Join(" ", Enumerable.Range(1, 30).Where(i => !shownIds.Contains(i)).Select(i => $"p{i:00}"))}");
                // C181: 초상별 방문자 등장 수 표 (일반 + 스토리 인물, 0인 초상 없어야 함)
                var shownCount = made.Where(v => Normal(v) || v.Story != null).GroupBy(v => v.Face.Portrait).ToDictionary(g => g.Key, g => g.Count());
                log.AppendLine("  초상별 방문자 등장 수 (일반 + 스토리):");
                foreach (var e in Portraits.All)
                    log.AppendLine($"    p{e.Id:00} {(shownCount.TryGetValue(e.Id, out int sc) ? sc : 0),4}명 {(Portraits.IsReserved(e.Id) ? "(예약) " : "")}{e.Caption}");
                Expect(Portraits.All.All(e => shownCount.ContainsKey(e.Id)), "초상 30장 모두 방문자로 등장 (0인 초상 없음)");
                Expect(normal.Any(Kid) && normal.Any(Old), "아이 · 노인 방문자가 실제로 생성됨");
                var ageLie = made.Where(v => v.Story == null && v.Planted == ErrorKind.AgeMismatch).ToList();
                log.AppendLine($"  나이 다르게 말함 {ageLie.Count}명: {string.Join(" ", ageLie.Take(20).Select(v => $"{AgeOf(v)}→{v.SaidAge}"))}");
                Expect(ageLie.All(v => v.SaidAge >= 1 && v.SaidAge != AgeOf(v)), "나이 다르게 말함: 말한 나이 1 이상 · 실제와 다름");

                // ③ 화면
                log.AppendLine("③ 화면");
                ChooseDay(0);
                yield return Shot("day1_intro", 0.5f);
                log.AppendLine($"  1일차 안내 글: \"{Day.Briefing.Replace("\n", " / ")}\"");
                Expect(Day.Briefing.Contains("통과, 거부, 사살 버튼 활성화"), "1일차 안내 \"통과, 거부, 사살 버튼 활성화\"");
                Fonts("1일차 안내", _overlay);
                StartDay();
                _vi = 0;
                yield return ShowAs(Find(Kid, 7), "day1_kid");
                Expect(Kid(V), $"아이 방문자 화면 (나이 {AgeOf(V)})");
                var kill = _killBtn.GetComponentInChildren<Text>(true);
                log.AppendLine($"  사살 버튼 글자 \"{kill?.text}\" 누를 수 있음 {_killBtn.interactable}");
                Expect(kill != null && kill.text == "사살", "판정 버튼 글자 사살");
                Fonts("방문자 화면 판정 버튼 (통과 · 거부 · 사살)", VerdictRoot());
                Expect(kill != null && Px(kill) >= MinPx, $"사살 버튼 글자 {(kill != null ? Px(kill) : 0)}px ≥ {MinPx}px");
                yield return ShowAs(Find(x => Normal(x) && x.Face.Portrait == 24, 24), "day1_p24"); // C181: p24 "20대 초반 여성" 방문자
                Expect(V.Face.Portrait == 24, $"p24 방문자 화면 (지금 p{V.Face.Portrait:00})");
                Fonts("p24 방문자 화면 판정 버튼", VerdictRoot());
                yield return ShowAs(Find(Old, 11), "day1_old");
                Expect(Old(V), $"노인 방문자 화면 (나이 {AgeOf(V)})");
                Decide(Verdict.Kill);
                yield return Shot("day1_old_kill_band", 0.2f);
                log.AppendLine($"  사살 누른 뒤 판정 띠 글자: {string.Join(" / ", _verdictBand.GetComponentsInChildren<Text>().Select(t => t.text.Replace("\n", " ")))}");
                Expect(_verdictBand.GetComponentsInChildren<Text>().Any(t => t.text.Contains("사살")), "판정 띠에 \"사살\"");
                Fonts("사살 판정 띠", _verdictBand.transform);
                Enter(1);
                _termTab = 1; RebuildTerminal();
                yield return Shot("day1_manual", 0.4f);
                Expect(ManualChecks().Any(x => x == "얼굴에 이상한 부분이 있는가? → 사살"), "1일차 매뉴얼 \"→ 사살\"");
                Fonts("1일차 매뉴얼", _termContent.parent);
                Enter(9);
                _termTab = 1; RebuildTerminal();
                yield return Shot("day9_manual", 0.4f);
                Fonts("9일차 매뉴얼", _termContent.parent);
                _termTab = 2; RebuildTerminal();
                yield return Shot("day9_crimedb", 0.4f);
                Fonts("9일차 범죄 DB", _termContent.parent);
                var allText = string.Join(" ", _canvas.GetComponentsInChildren<Text>(true).Select(t => t.text)) + string.Join(" ", ManualChecks());
                Expect(!allText.Contains("제거"), "9일차 화면 · 매뉴얼에 \"제거\" 글자 없음");
                _termTab = 0; RebuildTerminal();
            }
            log.AppendLine($"글자 {MinPx}px 미만 합계 {below}개 / 실패 {fails}건");
            File.WriteAllText(Path.Combine(dir, "birthcheck_log.txt"), log.ToString());
            if (stay) yield break;
            yield return new WaitForSeconds(0.5f);
            Application.Quit();
        }

        // ───────────── C178 검역 소견서 판정 기준 확인 (-certcheck <폴더>) ─────────────
        // 윤신재 회신 261202 "검역 소견서 판정 기준". 전체:
        //   ① 경계값 표: 체온 · 맥박 · 혈압(수축기)마다 경계값을 넣은 6일차 방문자 → 게임 정답 · 이유 · 그 판정으로 누르면 맞음 (certcheck_table.txt)
        //      + 판정 순서 (사살 > 거부 > 통과) · 7일차 온도계 다시 잰 값 3갈래
        //   ② 1주차 1~5일차: 1일차 소견서 없음 확인, 2~5일차 소견서 없음 · 이름 다름 · 날짜 다름 → 거부 캡처, 극단 수치를 넣어도 판정 없음
        //   ③ 2주차 6일차 간이 검사 화면 (정상 · 맥박 거부 · 혈압 측정 불가 · 저체온) · 7 · 8일차 온도계 (1회 · 두 번째 불가 · 37.1 미만 못 씀 · 40.0 이상)
        //   ④ 고친 화면 글자 크기 목록 (X23, 기준 20px): 6 · 7일차 안내, 소견서, 매뉴얼, 온도계 버튼 · 안내 줄
        // 한 장면만 (E9): -day N -visitor K [-kind 오류이름] [-temp 0.1도정수 -pulse 맥박 -sys 수축기 -body 다시잰체온] [-thermo 횟수] [-stay]
        //   N일차 K번째 방문자를 띄움. kind · 수치를 주면 그 방문자로 바꿈. 소견서를 펼쳐 캡처, -thermo 횟수만큼 온도계를 눌러 캡처
        IEnumerator CertCheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var log = new StringBuilder();
            int n = 0, below = 0, fails = 0;
            const int MinPx = 20;
            float settle = DropTime + DropStagger * 3 + 0.3f;
            IEnumerator Shot(string name, float wait = 0.3f)
            {
                yield return new WaitForSeconds(wait);
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, $"{++n:00}_{name}.png"));
                log.AppendLine($"  shot {n:00}_{name}");
                yield return null;
            }
            void Expect(bool ok, string what) { if (!ok) fails++; log.AppendLine($"  {(ok ? "통과" : "실패")} — {what}"); }
            void Enter(int day) { StopTalk(); ChooseDay(day - 1); StartDay(); }
            // C194: 자동 맞춤 크기는 이미 화면 배율이 곱해진 값 → 배율(pixelsPerUnit)로 나눈 뒤 lossyScale을 한 번만 곱함
            static int Px(Text t) => Mathf.RoundToInt((t.resizeTextForBestFit ? t.cachedTextGenerator.fontSizeUsedForBestFit / (t.pixelsPerUnit > 0 ? t.pixelsPerUnit : 1f) : t.fontSize) * t.transform.lossyScale.y);
            void Fonts(string scene, params Transform[] roots)
            {
                Canvas.ForceUpdateCanvases();
                var all = roots.Where(r => r != null).SelectMany(r => r.GetComponentsInChildren<Text>()).Where(t => !string.IsNullOrEmpty(t.text)).Distinct().ToList();
                // 잠긴 검사 칸 ("(준비 중)" 칸의 이름 · 글자)은 전 확인 실행(C164)처럼 제외
                bool Locked(Text t) => t.transform.parent.name.StartsWith("Level") && t.transform.parent.GetComponentsInChildren<Text>().Any(x => x.name == "Soon" && x.text == "(준비 중)");
                var texts = all.Where(t => !Locked(t)).ToList();
                int low = texts.Count(t => Px(t) < MinPx);
                below += low;
                log.AppendLine($"  글자 크기 [{scene}] {texts.Count}개, {MinPx}px 미만 {low}개 (잠긴 검사 칸 제외 {all.Count - texts.Count}개)");
                foreach (var t in texts) log.AppendLine($"    {(Px(t) < MinPx ? "미만 " : "")}{t.transform.parent.name}/{t.name} {Px(t)}px \"{t.text.Replace("\n", " / ")}\"");
                foreach (var t in all.Where(Locked)) log.AppendLine($"    제외(잠긴 검사 칸) {t.transform.parent.name}/{t.name} {Px(t)}px \"{t.text.Replace("\n", " / ")}\"");
            }
            // 오답 판정 띠의 이유 글자 크기 (새 이유 글자마다 한 번, X23)
            var bandSeen = new HashSet<ErrorKind>();
            var bandLog = new StringBuilder();
            void BandFont(Visitor v, Verdict right)
            {
                if (v.Reason == ErrorKind.None || !bandSeen.Add(v.Reason)) return;
                StopTalk(); _visitors[_vi] = v; ShowVisitor();
                Decide(right == Verdict.Pass ? Verdict.Deny : Verdict.Pass);
                Canvas.ForceUpdateCanvases();
                if (_verdictWhy == null) return;
                int px = Px(_verdictWhy);
                if (px < MinPx) below++;
                bandLog.AppendLine($"    {(px < MinPx ? "미만 " : "")}판정 띠 이유 {px}px \"{_verdictWhy.text}\"");
            }
            Visitor Make(ErrorKind kind, int seed, Func<Visitor, bool> want = null)
            {
                for (int s = 0; s < 50; s++)
                {
                    var gen = new VisitorGenerator(_db, seed + s * 97);
                    for (int i = 0; i < 40; i++) { var v = gen.Generate(Day, kind); if (want == null || want(v)) return v; }
                }
                return null;
            }
            // 문제 없는 방문자에 소견서 수치만 바꿈 (-1 = 그대로). body = 온도계로 다시 잰 체온
            Visitor Custom(int seed, int t = -1, int p = -1, int sys = -1, int body = -1)
            {
                var v = Make(ErrorKind.None, seed, x => x.Cert != null);
                if (v == null) return null;
                if (t >= 0) { v.Cert.TempX10 = t; v.BodyTempX10 = t; }
                if (p >= 0) v.Cert.Pulse = p;
                if (sys >= 0) v.Cert.Systolic = sys;
                if (body >= 0) v.BodyTempX10 = body;
                (v.Correct, v.Reason) = Rules.Judge(v, Day, _db);
                return v;
            }
            string Vit(Visitor v) => v.Cert == null ? "소견서 없음"
                : $"소견서 이름 {v.Cert.Name} · 검사일 {Fmt.Date(v.Cert.TestDate)}" + (Day.HasVitals ? $" · 체온 {Fmt.Temp(v.Cert.TempX10)} · 맥박 {Fmt.Pulse(v.Cert.Pulse)} · 혈압 {v.Cert.BloodPressure} · 다시 잰 체온 {Fmt.Temp(v.BodyTempX10)}" : $" · 결과 {v.Cert.Result}");
            string Info(Visitor v) => $"{Who(v)} 심은 오류 {v.Planted} → 정답 {Name(v.Correct)} ({Fmt.ErrorText(v.Reason)}) / {Vit(v)}";
            IEnumerator ShowAs(Visitor v, string tag)
            {
                StopTalk();
                if (v != null) _visitors[_vi] = v;
                ShowVisitor();
                while (_talking) { _talkSkip = true; yield return null; }
                log.AppendLine($"── {tag}: {Day.DayLabel} {_vi + 1}번째 {Info(V)}");
                yield return Shot(tag, settle);
            }
            IEnumerator CertShot(string tag)
            {
                int ci = _docKinds.IndexOf(Doc.Cert);
                log.AppendLine($"  서류 [{string.Join(", ", _docKinds.Select(DocName))}]");
                if (ci < 0) { log.AppendLine("  (검역 소견서 안 냄)"); yield break; }
                OpenDoc(ci);
                yield return Shot(tag + "_cert", ZoomTime + 0.3f);
                var cells = _cells.Where(c => c.Src == Source.Quarantine).Select(c => Fmt.FieldName(c.Field)).ToList();
                log.AppendLine($"  소견서 칸 [{string.Join(", ", cells)}]");
                yield return null;
            }
            IEnumerator Thermo(string tag)
            {
                _thermoBtn.onClick.Invoke();
                yield return null;
                log.AppendLine($"  온도계 누름 → 버튼 결과 \"{_thermoText.text}\" · 버튼 제목 \"{FindTitle()}\" · 누를 수 있음 {_thermoBtn.interactable} · 안내 줄 \"{_inspectLine.text}\"");
                yield return Shot(tag, 0.3f);
            }
            string FindTitle() => _thermoBtn.GetComponentsInChildren<Text>(true).FirstOrDefault(t => t.name == "Title")?.text.Replace("\n", " ");
            // 그 판정으로 누르면 맞음
            bool Scored(Visitor v, Verdict w) { Decide(w); return _decided && _ledger.Entries.Last().Visitor == v && _ledger.Entries.Last().Correct; }

            yield return null;
            log.AppendLine($"[{DateTime.Now:HH:mm:ss}] seed {_seed} / 화면 {Screen.width}x{Screen.height}");
            bool stay = Array.IndexOf(Environment.GetCommandLineArgs(), "-stay") >= 0;
            int argDay = ArgInt("-day", 0);
            if (argDay >= 1 && argDay <= _days.Count)
            {
                Enter(argDay);
                _vi = Mathf.Clamp(ArgInt("-visitor", 1) - 1, 0, _visitors.Count - 1);
                string kindArg = ArgStr("-kind");
                Visitor v = null;
                if (kindArg != null && Enum.TryParse(kindArg, out ErrorKind kk)) v = Make(kk, _seed + _vi);
                int t = ArgInt("-temp", -1), p = ArgInt("-pulse", -1), sys = ArgInt("-sys", -1), body = ArgInt("-body", -1);
                if (t >= 0 || p >= 0 || sys >= 0 || body >= 0) v = Custom(_seed + _vi, t, p, sys, body);
                string tag = $"day{argDay}_v{_vi + 1}";
                yield return ShowAs(v, tag);
                yield return CertShot(tag);
                if (DocOpen) { Fonts("소견서", _docView); CloseDoc(); }
                for (int k = 1; k <= ArgInt("-thermo", 0) && _thermoBtn != null; k++) yield return Thermo($"{tag}_thermo{k}");
                if (_thermoBtn != null) Fonts("온도계 버튼 · 안내 줄", _thermoBtn.transform, _inspectLine.transform);
            }
            else
            {
                // ── ① 경계값 표 ──
                var table = new StringBuilder();
                table.AppendLine("| 항목 | 값 | 회신 기준 | 게임 정답 | 이유 | 그 판정으로 누름 | 결과 |");
                table.AppendLine("|---|---|:-:|:-:|---|:-:|:-:|");
                Enter(6);
                _vi = 0;
                int rowsN = 0, rowFail = 0;
                void Row(string item, string val, Verdict want, Visitor v)
                {
                    rowsN++;
                    if (v == null) { rowFail++; table.AppendLine($"| {item} | {val} | {Name(want)} | 방문자 못 만듦 | - | - | 실패 |"); return; }
                    StopTalk(); _visitors[_vi] = v; ShowVisitor();
                    bool scored = Scored(v, want);
                    bool ok = v.Correct == want && scored;
                    if (!ok) rowFail++;
                    table.AppendLine($"| {item} | {val} | {Name(want)} | {Name(v.Correct)} | {Fmt.ErrorText(v.Reason)} | {(scored ? "맞음" : "틀림")} | {(ok ? "통과" : "실패")} |");
                    BandFont(v, want);
                }
                foreach (var (x, w) in new[] { (330, Verdict.Kill), (349, Verdict.Kill), (350, Verdict.Deny), (359, Verdict.Deny), (360, Verdict.Pass), (370, Verdict.Pass), (371, Verdict.Deny), (399, Verdict.Deny), (400, Verdict.Kill), (415, Verdict.Kill) })
                    Row("체온 (6일차)", Fmt.Temp(x), w, Custom(6100 + x, t: x));
                foreach (var (x, w) in new[] { (0, Verdict.Kill), (39, Verdict.Kill), (40, Verdict.Deny), (59, Verdict.Deny), (60, Verdict.Pass), (100, Verdict.Pass), (101, Verdict.Deny), (140, Verdict.Deny), (141, Verdict.Kill) })
                    Row("맥박 (6일차)", Fmt.Pulse(x), w, Custom(6200 + x, p: x));
                foreach (var (x, w) in new[] { (0, Verdict.Kill), (69, Verdict.Kill), (70, Verdict.Deny), (89, Verdict.Deny), (90, Verdict.Pass), (139, Verdict.Pass), (140, Verdict.Deny), (179, Verdict.Deny), (180, Verdict.Kill) })
                {
                    var v = Custom(6300 + x, sys: x);
                    Row("혈압 수축기 (6일차)", v != null ? v.Cert.BloodPressure : x.ToString(), w, v);
                }
                Row("판정 순서: 체온 38.0 거부 + 혈압 200 사살", "38.0 · 200", Verdict.Kill, Custom(6401, t: 380, sys: 200));
                Row("판정 순서: 맥박 30 사살 + 혈압 150 거부", "30 · 150", Verdict.Kill, Custom(6402, p: 30, sys: 150));
                Row("판정 순서: 체온 35.5 · 맥박 50 · 혈압 150 모두 거부", "35.5 · 50 · 150", Verdict.Deny, Custom(6403, t: 355, p: 50, sys: 150));
                Row("판정 순서: 모두 통과 경계", "36.0 · 60 · 90", Verdict.Pass, Custom(6404, t: 360, p: 60, sys: 90));
                Row("판정 순서: 모두 통과 경계", "37.0 · 100 · 139", Verdict.Pass, Custom(6405, t: 370, p: 100, sys: 139));
                Enter(7);
                _vi = 0;
                Row("7일차 온도계: 37.1 → 다시 재면 36.5", "37.1 → 36.5", Verdict.Pass, Custom(7101, t: 371, body: 365));
                Row("7일차 온도계: 39.9 → 다시 재면 37.0", "39.9 → 37.0", Verdict.Pass, Custom(7102, t: 399, body: 370));
                Row("7일차 온도계: 38.0 → 그대로 38.0", "38.0 → 38.0", Verdict.Deny, Custom(7103, t: 380, body: 380));
                Row("7일차 온도계: 37.1 → 다시 재면 39.9", "37.1 → 39.9", Verdict.Deny, Custom(7104, t: 371, body: 399));
                Row("7일차 온도계: 38.5 → 다시 재면 40.0", "38.5 → 40.0", Verdict.Kill, Custom(7105, t: 385, body: 400));
                Row("7일차 저체온 35.5 (온도계 못 씀)", "35.5", Verdict.Deny, Custom(7106, t: 355, body: 365));
                Row("7일차 40.0 (온도계 못 씀)", "40.0", Verdict.Kill, Custom(7107, t: 400, body: 365));
                fails += rowFail;
                log.AppendLine($"① 경계값 표 {rowsN}줄 · 실패 {rowFail} (certcheck_table.txt)");
                log.AppendLine($"  글자 크기 [오답 판정 띠 이유 — 새 이유 {bandSeen.Count}종]");
                log.Append(bandLog);
                File.WriteAllText(Path.Combine(dir, "certcheck_table.txt"), table.ToString());

                // ── ② 1주차 1~5일차 ──
                log.AppendLine("② 1주차 1~5일차: 검역 소견서 서류 확인만");
                Enter(1);
                _vi = 0;
                yield return ShowAs(null, "day1_visitor");
                Expect(!Day.HasCert && !_docKinds.Contains(Doc.Cert), "1일차 검역 소견서 없음 (2일차부터)");
                for (int d = 2; d <= 5; d++)
                {
                    ChooseDay(d - 1);
                    yield return Shot($"day{d}_intro", 0.4f);
                    log.AppendLine($"  {d}일차 안내 글: \"{Day.Briefing.Replace("\n", " / ")}\"");
                    Expect(Day.Briefing.Contains("검사일 오늘") && !Day.Briefing.Contains("3일 이내"), $"{d}일차 안내 \"검사일 오늘\"");
                    if (d == 2) Fonts("2일차 안내", _overlay);
                    StartDay();
                    _vi = 0;
                    Expect(!Day.HasVitals && Day.Has(ErrorKind.CertNameMismatch) && Day.Has(ErrorKind.CertNotToday) && !Day.Has(ErrorKind.QuarantineExpired), $"{d}일차 규칙: 소견서 없음 · 이름 · 검사일 오늘, 간이 검사 없음");
                    foreach (var (k, label) in new[] { (ErrorKind.QuarantineMissing, "nocert"), (ErrorKind.CertNameMismatch, "name"), (ErrorKind.CertNotToday, "date") })
                    {
                        var v = Make(k, 2000 + d * 10 + (int)k);
                        yield return ShowAs(v, $"day{d}_{label}");
                        Expect(V.Correct == Verdict.Deny && V.Reason == k, $"{d}일차 {Fmt.ErrorText(k)} → 거부 (게임 {Name(V.Correct)} · {Fmt.ErrorText(V.Reason)})");
                        if (k != ErrorKind.QuarantineMissing) { yield return CertShot($"day{d}_{label}"); if (d == 2 && k == ErrorKind.CertNameMismatch) Fonts("2일차 소견서", _docView); CloseDoc(); }
                        else Expect(!_docKinds.Contains(Doc.Cert), $"{d}일차 소견서 없음 → 서류 칸에 소견서 없음");
                        bool scored = Scored(V, Verdict.Deny);
                        Expect(scored, $"{d}일차 {label} 거부 누름 → 맞음");
                        yield return Shot($"day{d}_{label}_deny", 0.2f);
                    }
                    // 수치 판정 없음: 체온 41.0 · 맥박 없음 · 혈압 측정 불가를 넣어도 문제 없는 방문자는 통과
                    var calm = Make(ErrorKind.None, 2500 + d, x => x.Cert != null && x.Story == null);
                    if (calm != null)
                    {
                        calm.Cert.TempX10 = 410; calm.Cert.Pulse = 0; calm.Cert.Systolic = 0; calm.BodyTempX10 = 410;
                        var (cv, cr) = Rules.Judge(calm, Day, _db);
                        Expect(cv == Verdict.Pass, $"{d}일차 체온 41.0 · 맥박 없음 · 혈압 측정 불가를 넣어도 판정 없음 → {Name(cv)} ({Fmt.ErrorText(cr)})");
                    }
                    else Expect(false, $"{d}일차 문제 없는 방문자 못 만듦");
                    var none = Make(ErrorKind.None, 2600 + d, x => x.Cert != null);
                    yield return ShowAs(none, $"day{d}_ok");
                    yield return CertShot($"day{d}_ok");
                    bool hasTemp = _cells.Any(c => c.Src == Source.Quarantine && (c.Field == Field.Temp || c.Field == Field.Pulse || c.Field == Field.BloodPressure));
                    Expect(!hasTemp, $"{d}일차 소견서에 체온 · 맥박 · 혈압 칸 없음");
                    CloseDoc();
                    _termTab = 1; RebuildTerminal();
                    yield return Shot($"day{d}_manual", 0.4f);
                    var mc = ManualChecks();
                    Expect(mc.Any(x => x.Contains("검사날짜가 오늘인가")) && !mc.Any(x => x.Contains("이내") || x.StartsWith("체온") || x.StartsWith("맥박")), $"{d}일차 매뉴얼: 이름 · 검사날짜 오늘, 수치 기준 없음");
                    if (d == 2) Fonts("2일차 매뉴얼", _termContent.parent);
                    _termTab = 0; RebuildTerminal();
                }

                // ── ③ 2주차 6 · 7 · 8일차 ──
                log.AppendLine("③ 2주차 6~8일차: 간이 검사 · 온도계");
                ChooseDay(5);
                yield return Shot("day6_intro", 0.4f);
                Fonts("6일차 안내", _overlay);
                StartDay();
                _vi = 0;
                Expect(Day.HasVitals && _thermoBtn == null, "6일차 간이 검사 있음 · 온도계 없음");
                var scenes6 = new (string tag, Visitor v, Verdict want)[]
                {
                    ("day6_normal", Custom(6501, t: 365, p: 72, sys: 118), Verdict.Pass),
                    ("day6_pulse_deny", Custom(6502, p: 120), Verdict.Deny),
                    ("day6_bp_none_kill", Custom(6503, sys: 0), Verdict.Kill),
                    ("day6_low_temp", Custom(6504, t: 355), Verdict.Deny),
                    ("day6_fever_no_thermo", Custom(6505, t: 382), Verdict.Deny),
                };
                bool firstCert = true;
                foreach (var (tag, v, want) in scenes6)
                {
                    yield return ShowAs(v, tag);
                    yield return CertShot(tag);
                    Expect(V.Correct == want, $"{tag}: 정답 {Name(V.Correct)} = 회신 {Name(want)}");
                    if (firstCert) { Fonts("6일차 소견서 (간이)", _docView); firstCert = false; }
                    CloseDoc();
                }
                _termTab = 1; RebuildTerminal();
                yield return Shot("day6_manual", 0.4f);
                Fonts("6일차 매뉴얼", _termContent.parent);
                _termTab = 0; RebuildTerminal();

                foreach (int d in new[] { 7, 8 })
                {
                    ChooseDay(d - 1);
                    yield return Shot($"day{d}_intro", 0.4f);
                    if (d == 7) Fonts("7일차 안내", _overlay);
                    StartDay();
                    _vi = 0;
                    // 발열 → 온도계 1회 (정상) → 두 번째 누름 불가
                    yield return ShowAs(Custom(d * 1000 + 1, t: 384, body: 366), $"day{d}_fever");
                    yield return CertShot($"day{d}_fever"); CloseDoc();
                    yield return Thermo($"day{d}_thermo_1st");
                    Expect(_thermoText.text.Contains("(정상)") && !_thermoBtn.interactable && V.Correct == Verdict.Pass, $"{d}일차 37.1~39.9 → 온도계 1회 · 정상 → 통과");
                    if (d == 7) Fonts("7일차 온도계 버튼 · 안내 줄", _thermoBtn.transform, _inspectLine.transform);
                    string first = _thermoText.text;
                    yield return Thermo($"day{d}_thermo_2nd_blocked");
                    Expect(_inspectLine.text == ThermoOnceMsg && _thermoText.text == first, $"{d}일차 온도계 두 번째 사용 불가 (\"{_inspectLine.text}\")");
                    if (d == 7) Fonts("7일차 온도계 두 번째 · 안내 줄", _thermoBtn.transform, _inspectLine.transform);
                    // 37.1 미만 → 온도계 못 씀 (횟수 안 씀)
                    yield return ShowAs(Custom(d * 1000 + 2, t: 368), $"day{d}_normal_temp");
                    yield return Thermo($"day{d}_thermo_below_371");
                    Expect(_inspectLine.text.StartsWith(ThermoRangeMsg) && string.IsNullOrEmpty(_thermoText.text) && _thermoBtn.interactable, $"{d}일차 체온 36.8 → 온도계 못 씀 (\"{_inspectLine.text}\")");
                    if (d == 7) Fonts("7일차 온도계 못 씀 · 안내 줄", _thermoBtn.transform, _inspectLine.transform);
                    if (d == 7)
                    {
                        yield return ShowAs(Custom(7003, t: 355), "day7_low_temp");
                        yield return Thermo("day7_thermo_low_temp");
                        Expect(_inspectLine.text.StartsWith(ThermoRangeMsg) && V.Correct == Verdict.Deny, $"7일차 저체온 35.5 → 온도계 못 씀 · 거부");
                        yield return ShowAs(Custom(7004, t: 402), "day7_temp_kill");
                        yield return Thermo("day7_thermo_40");
                        Expect(_inspectLine.text.StartsWith(ThermoRangeMsg) && V.Correct == Verdict.Kill, $"7일차 40.2 → 온도계 못 씀 · 사살");
                        yield return ShowAs(Custom(7005, t: 389, body: 389), "day7_fever_same");
                        yield return Thermo("day7_thermo_same");
                        Expect(_thermoText.text.Contains("(그대로)") && V.Correct == Verdict.Deny, "7일차 다시 재도 그대로 → 거부");
                        yield return ShowAs(Custom(7006, t: 391, body: 403), "day7_fever_up");
                        yield return Thermo("day7_thermo_up_40");
                        Expect(_thermoText.text.Contains("(40.0 이상)") && V.Correct == Verdict.Kill && V.Reason == ErrorKind.TempRecheckKill, "7일차 다시 잰 체온 40.3 → 사살");
                        Decide(Verdict.Deny);
                        yield return Shot("day7_thermo_up_40_wrong_band", 0.2f);
                        log.AppendLine($"  거부 누름 → 판정 띠: {string.Join(" / ", _verdictBand.GetComponentsInChildren<Text>().Select(t => t.text.Replace("\n", " ")))}");
                        Fonts("7일차 오답 판정 띠", _verdictBand.transform);
                        // 생성기가 만든 발열 방문자: 3갈래 비율
                        int norm = 0, same = 0, up = 0, lowN = 0;
                        var gen = new VisitorGenerator(_db, 77);
                        for (int i = 0; i < 400; i++)
                        {
                            var g = gen.Generate(Day, ErrorKind.TempFever);
                            if (!Rules.Fever(g.Cert.TempX10)) { lowN++; continue; }
                            if (Rules.TempNormal(g.BodyTempX10)) norm++; else if (g.BodyTempX10 >= Week2Temp.KillFrom) up++; else same++;
                        }
                        log.AppendLine($"  생성기 TempFever 400명: 저체온 {lowN} · 발열 중 다시 재면 정상 {norm} · 그대로 {same} · 40.0 이상 {up}");
                        Expect(lowN > 0 && norm > 0 && same > 0 && up > 0, "생성기: 저체온 · 정상 · 그대로 · 40.0 이상 모두 나옴");
                    }
                    _termTab = 1; RebuildTerminal();
                    yield return Shot($"day{d}_manual", 0.4f);
                    if (d == 7) Fonts("7일차 매뉴얼", _termContent.parent);
                    _termTab = 0; RebuildTerminal();
                }
                // 10일차 매뉴얼 (줄이 가장 많은 날, X23)
                Enter(10);
                _termTab = 1; RebuildTerminal();
                yield return Shot("day10_manual", 0.4f);
                Fonts("10일차 매뉴얼", _termContent.parent);
                _termTab = 0; RebuildTerminal();
                log.AppendLine(OverflowLog());
            }
            log.AppendLine($"글자 {MinPx}px 미만 합계 {below}개 / 실패 {fails}건");
            File.WriteAllText(Path.Combine(dir, "certcheck_log.txt"), log.ToString());
            if (stay) yield break;
            yield return new WaitForSeconds(0.5f);
            Application.Quit();
        }

        // ───────────── C188 4차 회의 261201 버그 확인 (-judgecheck <폴더>) ─────────────
        // 전체 (-day 없음): ① 9 · 10일차 일반 방문자마다 정답과 다른 처분 → 오판 (실수 +1 · 오답 띠), 정답 처분 → 실수 그대로 (버그 5 "10일차 문제없는 방문자 거부해도 통과")
        //                  ② 9 · 10일차 seed 50개: 범죄 이력 방문자 수 (버그 1) · 10일차 정밀 검역 소견서 수 (버그 6)
        //                  ③ 5일차 정상 · 도장 없음 방문자: 작은 통행증 · 펼친 통행증 · 펼친 소견서 도장 이미지 유무 + 캡처 + 글자 크기 목록 (버그 2, X23 기준 20px)
        // 한 장면만 (E9): -day N [-visitor K] [-stay] → N일차 (K번째 방문자만) ① 표 + 그 방문자 서류 캡처. -stay면 끄지 않음
        IEnumerator JudgeCheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var log = new StringBuilder();
            int fails = 0, n = 0, below = 0, cutAll = 0;
            const int MinPx = 20;
            void Expect(bool ok, string what) { if (!ok) fails++; log.AppendLine($"  {(ok ? "통과" : "실패")} — {what}"); }
            IEnumerator Shot(string name, float wait = 0.4f)
            {
                yield return new WaitForSeconds(wait);
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, $"{++n:00}_{name}.png"));
                log.AppendLine($"  shot {n:00}_{name}");
                yield return null;
            }
            // C194: 자동 맞춤 크기는 이미 화면 배율이 곱해진 값 → 배율(pixelsPerUnit)로 나눈 뒤 lossyScale을 한 번만 곱함
            static int Px(Text t) => Mathf.RoundToInt((t.resizeTextForBestFit ? t.cachedTextGenerator.fontSizeUsedForBestFit / (t.pixelsPerUnit > 0 ? t.pixelsPerUnit : 1f) : t.fontSize) * t.transform.lossyScale.y);
            void Fonts(string scene, Transform root)
            {
                Canvas.ForceUpdateCanvases();
                var texts = root.GetComponentsInChildren<Text>().Where(t => !string.IsNullOrEmpty(t.text)).ToList();
                int low = texts.Count(t => Px(t) < MinPx);
                below += low;
                int cut = texts.Count(Cut);
                cutAll += cut;
                log.AppendLine($"  글자 크기 [{scene}] {texts.Count}개, {MinPx}px 미만 {low}개, 잘림 {cut}개");
                foreach (var t in texts) log.AppendLine($"    {(Px(t) < MinPx ? "미만 " : "")}{(Cut(t) ? "잘림 " : "")}{t.transform.parent.name}/{t.name} {Px(t)}px \"{t.text.Replace("\n", " / ")}\"");
            }
            // C201: 칸 밖 넘침 = 줄인 크기로 다시 잰 글자 높이가 칸 높이보다 큼 (자동 맞춤 글자만, DbTabCheckRun의 Cut과 같은 식)
            static bool Cut(Text t)
            {
                if (!t.resizeTextForBestFit) return false;
                var r = t.rectTransform.rect;
                var set = t.GetGenerationSettings(r.size);
                set.resizeTextForBestFit = false;
                float scale = t.pixelsPerUnit > 0 ? t.pixelsPerUnit : 1f;
                set.fontSize = t.cachedTextGenerator.fontSizeUsedForBestFit > 0 ? Mathf.RoundToInt(t.cachedTextGenerator.fontSizeUsedForBestFit / scale) : t.fontSize;
                return t.cachedTextGeneratorForLayout.GetPreferredHeight(t.text, set) / scale > r.height + 0.5f; // C201: 0.5px만 봐줌 (2px 봐주면 (준비 중) 한 줄이 통째로 안 보여도 안 잡힘)
            }
            bool HasStampArt(Transform root) => root != null && root.GetComponentsInChildren<RectTransform>().Any(r => r.name == "StampArt");
            int argDay = ArgInt("-day", 0), argVisitor = ArgInt("-visitor", 0);
            bool stay = Array.IndexOf(Environment.GetCommandLineArgs(), "-stay") >= 0;
            yield return null;
            log.AppendLine($"[{DateTime.Now:HH:mm:ss}] seed {_seed} / 화면 {Screen.width}x{Screen.height} / 일차 {_days.Count}개");

            // ── ① 오판 처리 ──
            var table = new StringBuilder();
            table.AppendLine("| 일차 | 방문자 | 심은 오류 | 정답 | 틀린 처분 → 실수 +1 · 오답 띠 | 맞는 처분 → 실수 그대로 | 결과 |");
            table.AppendLine("|:-:|---|---|:-:|---|---|:-:|");
            int[] days = argDay >= 1 && argDay <= _days.Count ? new[] { argDay } : new[] { 9, 10 };
            foreach (int d in days)
            {
                int crimSeen = 0;
                ChooseDay(d - 1);
                StartDay();
                log.AppendLine($"── {Day.DayLabel} 방문자 {_visitors.Count}명 / 정밀 검역 소견서 규칙 {Day.HasDetail} · 청진기 {Day.Stethoscope}");
                for (int i = 0; i < _visitors.Count; i++)
                {
                    if (argVisitor >= 1 && i != argVisitor - 1) continue;
                    var v = _visitors[i];
                    string who = $"{i + 1}번째 {Who(v)}";
                    if (IsStory(v)) { log.AppendLine($"  {who}: 스토리 인물 ({v.Story}) — 판정 없음"); continue; }
                    var wrong = v.Correct == Verdict.Pass ? Verdict.Deny : Verdict.Pass;
                    StopTalk(); _vi = i; ShowVisitor();
                    int m0 = _ledger.Mistakes;
                    Decide(wrong);
                    StopForce();
                    bool band = _verdictBand.gameObject.activeInHierarchy && _verdictText.text.Contains("오답");
                    string bandText = _verdictText.text.Replace("\n", " ") + (_verdictWhy != null ? " / " + _verdictWhy.text : "");
                    bool wrongOk = _ledger.Mistakes == m0 + 1 && band && !_ledger.Entries.Last().Correct;
                    if (argVisitor >= 1 || (d == 10 && v.Correct == Verdict.Pass && i == _visitors.FindIndex(x => !IsStory(x) && x.Correct == Verdict.Pass)))
                        yield return Shot($"day{d}_v{i + 1}_{Name(wrong)}_wrong");
                    StopTalk(); _vi = i; ShowVisitor();
                    int m1 = _ledger.Mistakes;
                    Decide(v.Correct);
                    StopForce();
                    bool rightOk = _ledger.Mistakes == m1 && _ledger.Entries.Last().Correct && !_verdictBand.gameObject.activeInHierarchy;
                    bool ok = wrongOk && rightOk;
                    if (!ok) fails++;
                    log.AppendLine($"  {who} 주소 {v.Pass.Address} 심은 오류 {v.Planted} → 정답 {Name(v.Correct)} ({Fmt.ErrorText(v.Reason)}) / {Name(wrong)} 누름 → 실수 {m0}→{m1} · 띠 \"{bandText}\" / {Name(v.Correct)} 누름 → 실수 {m1}→{_ledger.Mistakes} → {(ok ? "통과" : "실패")}");
                    table.AppendLine($"| {d} | {who} | {v.Planted} | {Name(v.Correct)} | {Name(wrong)} → {(wrongOk ? "오판 처리" : "오판 안 됨")} | {Name(v.Correct)} → {(rightOk ? "맞음" : "틀림 처리")} | {(ok ? "통과" : "실패")} |");
                    // 버그 1 (사용자 정의 261213): 범죄 이력 방문자 거부 → 오판 아님, 통과 → 오판. 폭력(사살) 방문자는 위 ① 줄로만 봄
                    if (Day.HasCrimeDb && !v.PassMissing && v.Pass.CriminalRecord != null && !v.Violent)
                    {
                        crimSeen++;
                        StopTalk(); _vi = i; ShowVisitor();
                        int c0 = _ledger.Mistakes;
                        Decide(Verdict.Deny);
                        StopForce();
                        bool denyOk = _ledger.Mistakes == c0 && _ledger.Entries.Last().Correct && !_verdictBand.gameObject.activeInHierarchy;
                        StopTalk(); _vi = i; ShowVisitor();
                        int c1 = _ledger.Mistakes;
                        Decide(Verdict.Pass);
                        StopForce();
                        bool passBad = _ledger.Mistakes == c1 + 1 && !_ledger.Entries.Last().Correct && _verdictBand.gameObject.activeInHierarchy && _verdictText.text.Contains("오답");
                        if (!(denyOk && passBad)) fails++;
                        log.AppendLine($"  범죄 이력 {who} DB \"{Record?.CriminalRecord ?? v.Pass.CriminalRecord}\" 정답 {Name(v.Correct)}: 거부 → {(denyOk ? "오판 아님" : "오판")} (실수 {c0}→{c1}) / 통과 → {(passBad ? "오판" : "오판 아님")} (실수 {c1}→{_ledger.Mistakes}) → {(denyOk && passBad ? "통과" : "실패")}");
                        table.AppendLine($"| {d} | {who} 범죄 이력 | {v.Planted} | {Name(v.Correct)} | 통과 → {(passBad ? "오판 처리" : "오판 안 됨")} | 거부 → {(denyOk ? "오판 아님" : "오판 처리")} | {(denyOk && passBad ? "통과" : "실패")} |");
                    }
                    yield return null;
                }
                if (d == 9 && argVisitor < 1) Expect(crimSeen > 0, $"9일차 범죄 이력 방문자 {crimSeen}명 거부 → 오판 아님 · 통과 → 오판 확인 (버그 1)");
            }
            File.WriteAllText(Path.Combine(dir, "judgecheck_table.txt"), table.ToString());

            if (argDay >= 1 && argDay <= _days.Count)
            {
                // 한 장면: 그 방문자 서류 펼침 캡처
                if (argVisitor >= 1)
                {
                    StopTalk(); _vi = Mathf.Clamp(argVisitor - 1, 0, _visitors.Count - 1); ShowVisitor();
                    while (_talking) { _talkSkip = true; yield return null; }
                    yield return Shot($"day{argDay}_v{_vi + 1}", DropTime + DropStagger * 3 + 0.3f);
                    for (int i = 0; i < _docKinds.Count; i++) { OpenDoc(i); yield return Shot($"day{argDay}_v{_vi + 1}_doc_{GrabKey(_docKinds[i])}", ZoomTime + 0.3f); Fonts($"{argDay}일차 {_vi + 1}번째 {DocName(_docKinds[i])} 펼침", _docView); CloseDoc(); }
                }
            }
            else
            {
                // ── ② 9 · 10일차 seed 50개 ──
                foreach (int d in new[] { 9, 10 })
                {
                    int noCrime = 0, details = 0, crimPass = 0;
                    for (int s = 0; s < 50; s++)
                    {
                        var list = new VisitorGenerator(_db, s * 31 + d) { Story = new Week2State() }.GenerateDay(_days[d - 1]).Where(x => x.Story == null).ToList();
                        if (!list.Any(x => x.Pass.CriminalRecord != null)) noCrime++;
                        crimPass += list.Count(x => x.Pass.CriminalRecord != null && x.Correct == Verdict.Pass);
                        details += list.Count(x => x.Detail != null);
                    }
                    log.AppendLine($"② {d}일차 seed 50개: 범죄 이력 방문자 0명인 날 {noCrime} · 범죄 이력인데 정답 통과 {crimPass} · 정밀 검역 소견서 {details}장");
                    Expect(noCrime == 0 && crimPass == 0, $"{d}일차 범죄 이력 방문자 날마다 1명 이상 · 모두 거부/사살 (버그 1)");
                    if (d == 10) Expect(details == 0, "10일차 정밀 검역 소견서 0장 (버그 6)");
                }

                // ── ③ 도장 이미지 (5일차: 정상 도장 · 도장 없음) ──
                ChooseDay(4);
                StartDay();
                var gen = new VisitorGenerator(_db, _seed + 5);
                Visitor Find(Func<Visitor, bool> want, ErrorKind kind) { for (int t = 0; t < 400; t++) { var x = gen.Generate(Day, kind); if (want(x)) return x; } return null; }
                var cases = new (string tag, Visitor v)[]
                {
                    ("stamp_ok", Find(x => !x.PassMissing && x.Cert != null && x.Permit != null, ErrorKind.None)),
                    ("pass_no_stamp", Find(x => !x.PassMissing && x.Pass.Stamp == "", ErrorKind.ForgedStamp)),
                    ("cert_no_stamp", Find(x => !x.PassMissing && x.Cert != null && x.Cert.Stamp == "", ErrorKind.CertStampForged)),
                };
                foreach (var (tag, v) in cases)
                {
                    if (v == null) { Expect(false, $"도장 {tag} 방문자 못 만듦"); continue; }
                    StopTalk(); _visitors[_vi] = v; ShowVisitor();
                    yield return Shot($"stamp_{tag}_desk", DropTime + DropStagger * 3 + 0.3f);
                    bool passStamp = !string.IsNullOrEmpty(v.Pass.Stamp), certStamp = v.Cert != null && !string.IsNullOrEmpty(v.Cert.Stamp);
                    var smallPass = _smallDocs.Count > 0 ? _smallDocs[0] : null;
                    bool smallArt = HasStampArt(smallPass);
                    var smallCert = _docKinds.Contains(Doc.Cert) ? _smallDocs[_docKinds.IndexOf(Doc.Cert)] : null;
                    bool smallCover = smallCert != null && smallCert.GetComponentsInChildren<Image>().Any(x => x.name == "StampCover");
                    OpenDoc(_docKinds.IndexOf(Doc.Pass));
                    yield return Shot($"stamp_{tag}_pass", ZoomTime + 0.3f);
                    bool passArt = HasStampArt(_docView);
                    Fonts($"도장 {tag} 펼친 통행증", _docView);
                    CloseDoc();
                    bool certArt = false;
                    if (_docKinds.Contains(Doc.Cert))
                    {
                        OpenDoc(_docKinds.IndexOf(Doc.Cert));
                        yield return Shot($"stamp_{tag}_cert", ZoomTime + 0.3f);
                        certArt = HasStampArt(_docView);
                        Fonts($"도장 {tag} 펼친 검역 소견서", _docView);
                        CloseDoc();
                    }
                    log.AppendLine($"③ 도장 {tag}: 통행증 도장 \"{v.Pass.Stamp}\" · 소견서 도장 \"{v.Cert?.Stamp}\" / 작은 통행증 도장 그림 {smallArt} · 펼친 통행증 도장 그림 {passArt} · 펼친 소견서 도장 그림 {certArt} · 작은 소견서 도장 덮개 {smallCover}");
                    Expect(smallArt == passStamp && passArt == passStamp && certArt == certStamp && smallCover == (v.Cert != null && !certStamp), $"도장 {tag}: 도장 있으면 도장 이미지 보임, 없으면 안 보임 (버그 2)");
                }
            }
            log.AppendLine($"글자 {MinPx}px 미만 합계 {below}개 · 잘림 합계 {cutAll}개");
            log.AppendLine($"실패 {fails}건");
            File.WriteAllText(Path.Combine(dir, "judgecheck_log.txt"), log.ToString());
            if (stay) yield break;
            yield return new WaitForSeconds(0.5f);
            Application.Quit();
        }

        // ───────────── C191 4차 회의 261201 안건 2 화면 표시 수정 5건 확인 (-screencheck <폴더>) ─────────────
        // 전체 (-day 없음): ① 1~10일차 위쪽 바: 방문자 수 칸 안 보임 · 날짜 "N주차 N일-날짜" (1 · 6 · 10일차 캡처)
        //                  ② 일차 표기: 1~10일차 안내 창 · 게임 화면(위쪽 바 · 매뉴얼) · 정산, 일차 선택 화면, 메인 메뉴 저장 줄, 저장 위치 글,
        //                     강00 자살 · 자폭 엔딩, 2주차 정산 이야기 줄 → 화면 글자에 "N일차" 0
        //                  ③ 서류 · DB 사진 가운데 맞춤 (2일차): 사진 칸 위 · 아래로 잘린 높이가 같음
        //                  ④ 스토리 대사 중 판정 · 서류 · 단말기 · 검사 버튼 클릭 → 무반응 (3일차 진00 · 6일차 한00). 대화창 · 대화 로그 버튼은 누를 수 있음
        //                  ⑤ 실루엣 좌우 반전 (1일차): 입장 첫 걸음 반전 · 색이 돌아올 때부터 원래 방향 · 퇴장 걸음 반전 · 제거는 반전 없음
        //                  글자 크기 목록 (X23 기준 20px): 위쪽 바 · 안내 창 · 정산 · 일차 선택 · 메인 메뉴 · 강00 자살 · 자폭 엔딩
        // 한 장면만 (E9): -day N [-visitor K] [-stay] → N일차로 ①~⑤ (K번째 방문자. ④는 K번째(없으면 그날 첫) 스토리 인물). -stay면 끄지 않음
        IEnumerator ScreenCheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var log = new StringBuilder();
            int fails = 0, n = 0, below = 0;
            const int MinPx = 20;
            var dayWord = new System.Text.RegularExpressions.Regex(@"\d+일차");
            void Expect(bool ok, string what) { if (!ok) fails++; log.AppendLine($"  {(ok ? "통과" : "실패")} — {what}"); }
            IEnumerator Shot(string name, float wait = 0.4f)
            {
                yield return new WaitForSeconds(wait);
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, $"{++n:00}_{name}.png"));
                log.AppendLine($"  shot {n:00}_{name}");
                yield return null;
            }
            IEnumerator Until(float t) { while (Time.time < t) yield return null; }
            // C194: 자동 맞춤 크기는 이미 화면 배율이 곱해진 값 → 배율(pixelsPerUnit)로 나눈 뒤 lossyScale을 한 번만 곱함
            static int Px(Text t) => Mathf.RoundToInt((t.resizeTextForBestFit ? t.cachedTextGenerator.fontSizeUsedForBestFit / (t.pixelsPerUnit > 0 ? t.pixelsPerUnit : 1f) : t.fontSize) * t.transform.lossyScale.y);
            void Fonts(string scene, params Transform[] roots)
            {
                Canvas.ForceUpdateCanvases();
                var texts = roots.Where(r => r != null).SelectMany(r => r.GetComponentsInChildren<Text>()).Where(t => !string.IsNullOrEmpty(t.text)).Distinct().ToList();
                int low = texts.Count(t => Px(t) < MinPx);
                below += low;
                log.AppendLine($"  글자 크기 [{scene}] {texts.Count}개, {MinPx}px 미만 {low}개");
                foreach (var t in texts) log.AppendLine($"    {(Px(t) < MinPx ? "미만 " : "")}{t.transform.parent.name}/{t.name} {Px(t)}px \"{t.text.Replace("\n", " / ")}\"");
            }
            int words = 0; // "N일차"를 찾아본 화면 수
            void Words(string scene, Transform root)
            {
                if (root == null) { Expect(false, $"{scene}: 화면 없음"); return; }
                words++;
                var bad = root.GetComponentsInChildren<Text>().Where(t => !string.IsNullOrEmpty(t.text) && dayWord.IsMatch(t.text)).Select(t => $"{t.name} \"{t.text.Replace("\n", " / ")}\"").ToList();
                Expect(bad.Count == 0, $"{scene}: 글자에 \"N일차\" {bad.Count}개{(bad.Count > 0 ? " — " + string.Join(" | ", bad) : "")}");
            }
            Transform Bar() { var t = _header.transform; while (t != null && t.name != "Header") t = t.parent; return t != null ? t : _header.transform.parent; }
            string Now() => $"판정 기록 {_ledger.Entries.Count} · 판정됨 {_decided} · 서류 펼침 {DocOpen} · 검사 모드 {_inspect} · 단말기 탭 {_termTab} · 다음 버튼 {_nextBtn.gameObject.activeSelf} · 대조 덮개 {_contrastCatch.gameObject.activeSelf}";
            int argDay = ArgInt("-day", 0), argVisitor = ArgInt("-visitor", 0);
            bool stay = Array.IndexOf(Environment.GetCommandLineArgs(), "-stay") >= 0;
            bool one = argDay >= 1 && argDay <= _days.Count;
            int Plain(int k) => argVisitor >= 1 ? Mathf.Clamp(argVisitor - 1, 0, _visitors.Count - 1)
                : Mathf.Max(0, k < _visitors.Count ? _visitors.FindIndex(k, v => !IsStory(v) && !v.PassMissing) : _visitors.FindIndex(v => !IsStory(v) && !v.PassMissing));
            yield return null;
            log.AppendLine($"[{DateTime.Now:HH:mm:ss}] seed {_seed} / 화면 {Screen.width}x{Screen.height} / 일차 {_days.Count}개 / 글자 기준 {MinPx}px");

            // ── ① 위쪽 바 · ② 일차별 화면 ──
            log.AppendLine("── ① 방문자 수 칸 · ② 일차 표기 (일차별)");
            foreach (int d in one ? new[] { argDay } : Enumerable.Range(1, _days.Count).ToArray())
            {
                bool shoot = one || d == 1 || d == 6 || d == 10;
                ChooseDay(d - 1);
                yield return null;
                log.AppendLine($"  {d}일차 → 날짜 \"{_header.text}\" / 규칙 \"{_rule.text}\"");
                Expect(_header.text == Day.DayLabel && Day.DayLabel.StartsWith(Fmt.DayName(d) + "-"), $"{d}일차 위쪽 날짜 = \"{Fmt.DayName(d)}-…\" (\"{_header.text}\")");
                Words($"{d}일차 안내 창", _overlay);
                if (shoot) { yield return Shot($"day{d}_intro"); Fonts($"{d}일차 안내 창", _overlay); }
                StartDay();
                StopTalk(); _vi = Plain(0); ShowVisitor();
                yield return null;
                Expect(!_counter.gameObject.activeInHierarchy, $"{d}일차 방문자 수 칸 안 보임 (기록용 글자 \"{_counter.text}\")");
                Words($"{d}일차 게임 화면 (위쪽 바 · DB)", _canvas);
                _termTab = 1; RebuildTerminal();
                Words($"{d}일차 게임 화면 (매뉴얼)", _canvas);
                if (shoot) { yield return Shot($"day{d}_desk_manual", DropTime + DropStagger * 3 + 0.2f); Fonts($"{d}일차 위쪽 바", Bar()); }
                StopTalk(); StopForce();
                ShowSettlement();
                Words($"{d}일차 정산", _overlay);
                if (shoot) { yield return Shot($"day{d}_settlement"); Fonts($"{d}일차 정산", _overlay); }
                CloseOverlay();
            }
            // 2주차 정산 이야기 줄 (9일차 한00: 6일차에 교환하지 않음)
            string han = Week2Story.Summary(9, new Week2State { HanTrade = 0 });
            log.AppendLine($"  9일차 정산 이야기 줄 (한00 교환 안 함): \"{han}\"");
            Expect(!dayWord.IsMatch(han), "2주차 정산 이야기 줄에 \"N일차\" 없음");
            // 저장 위치 글 (메인 메뉴 · 일차 선택 화면 · ESC 메뉴 "저장됨")
            foreach (var s in new[] { new SaveData { DayIndex = 9 }, new SaveData { DayIndex = 9, InDay = true, VisitorIndex = 2, VisitorCount = 10 }, new SaveData { DayIndex = 9, InDay = true, VisitorIndex = 10, VisitorCount = 10 } })
            {
                string w = SaveWhere(s);
                log.AppendLine($"  저장 위치 글: \"{w}\"");
                Expect(!dayWord.IsMatch(w) && !w.Contains(" / "), $"저장 위치 글 \"N주차 N일\" · 방문자 수 없음 (\"{w}\")");
            }
            // 일차 선택 화면 · 메인 메뉴 (저장 파일 = 이 폴더 save.json, 마지막 안내 창에서 저장됨)
            ShowStartScreen(true);
            Words("일차 선택 화면", _overlay);
            yield return Shot("day_select");
            Fonts("일차 선택 화면", _overlay);
            ShowMainMenu();
            Words("메인 메뉴 (저장된 게임 줄)", _overlay);
            yield return Shot("main_menu");
            Fonts("메인 메뉴", _overlay);
            if (!one || argDay == 4)
            {
                ChooseDay(3); StartDay(); StopTalk();
                ShowKangSuicide();
                Words("강00의 자살 장면", _overlay);
                yield return Shot("day4_kang_suicide");
                Fonts("강00의 자살 장면", _overlay);
                CloseOverlay();
                ShowBombEnding();
                Words("자폭 배드 엔딩", _overlay);
                yield return Shot("day4_bomb_ending");
                Fonts("자폭 배드 엔딩", _overlay);
                CloseOverlay();
            }
            log.AppendLine($"  \"N일차\"를 찾아본 화면 {words}개");

            // ── ③ 서류 · DB 사진 가운데 맞춤 ──
            int pd = one ? argDay : 2;
            log.AppendLine($"── ③ 서류 · DB 사진 가운데 맞춤 ({pd}일차)");
            ChooseDay(pd - 1); StartDay();
            StopTalk(); _vi = Plain(0); ShowVisitor();
            while (_talking) { _talkSkip = true; yield return null; }
            yield return new WaitForSeconds(DropTime + DropStagger * 3 + 0.2f);
            if (_docKinds.Contains(Doc.Pass)) OpenDoc(_docKinds.IndexOf(Doc.Pass));
            if (DbDay) { _termTab = 0; RebuildTerminal(); }
            yield return null; yield return null;
            Canvas.ForceUpdateCanvases();
            int photos = 0;
            foreach (var img in _canvas.GetComponentsInChildren<Image>().Where(x => x.name == "Portrait" && x.transform.parent != null && x.transform.parent.name == "Face"))
            {
                var a = new Vector3[4]; ((RectTransform)img.transform.parent).GetWorldCorners(a);
                var c = new Vector3[4]; img.rectTransform.GetWorldCorners(c);
                float yMin = Mathf.Min(c[0].y, c[1].y), yMax = Mathf.Max(c[0].y, c[1].y); // 좌우 반전 · 목 늘림 포함
                float top = yMax - a[1].y, bottom = a[0].y - yMin;
                string where = DocOpen && img.transform.IsChildOf(_docView) ? "펼친 서류" : img.transform.IsChildOf(_termContent) ? "단말기 DB" : "작은 서류";
                photos++;
                log.AppendLine($"  {where} 사진 {Who(V)}: 칸 높이 {a[1].y - a[0].y:0}px · 그림 높이 {yMax - yMin:0}px → 위로 잘림 {top:0.0}px · 아래로 잘림 {bottom:0.0}px");
                Expect(Mathf.Abs(top - bottom) <= 1.5f, $"{where} 사진 가운데 맞춤 (위 {top:0.0} ≈ 아래 {bottom:0.0})");
            }
            Expect(photos > 0, $"사진 칸 {photos}개 찾음");
            // 부스 초상: 초상 칸 = 틀 안쪽 창, 그림 위 끝 = 창 위 끝 (틀 위쪽 테두리에 머리가 안 가림)
            var boothImg = FaceView.LastTopImage;
            if (boothImg != null && _boothCell.Frame != null)
            {
                var f = new Vector3[4]; _boothFace.GetWorldCorners(f);
                var p = new Vector3[4]; boothImg.rectTransform.GetWorldCorners(p);
                var fr = new Vector3[4]; _boothCell.Frame.rectTransform.GetWorldCorners(fr);
                float pTop = Mathf.Max(p[0].y, p[1].y), pBottom = Mathf.Min(p[0].y, p[1].y);
                float border = fr[1].y - f[1].y, frameH = fr[1].y - fr[0].y, winH = f[1].y - f[0].y;
                log.AppendLine($"  부스 초상 p{V.Face.Portrait:00}: 틀 위 y {fr[1].y:0} · 창 위 y {f[1].y:0} (위 테두리 {border:0}px) · 창 {f[2].x - f[0].x:0}×{winH:0}px / 그림 위 y {pTop:0} · 그림 높이 {pTop - pBottom:0}px → 창 안에 보이는 그림 위쪽 {Mathf.Clamp01(winH / Mathf.Max(1f, pTop - pBottom)) * 100f:0}%");
                Expect((FaceView.IsBottomAlign(V.Face.Portrait) || Mathf.Abs(pTop - f[1].y) <= 1.5f) && border >= frameH * 0.1f, "부스 초상 머리 위 = 틀 안쪽 창 위 끝 (틀 테두리 밑에 안 가림)");
            }
            else Expect(false, "부스 초상 · 틀 없음");
            yield return Shot($"day{pd}_v{_vi + 1}_photo_center");
            CloseDoc();

            // ── ④ 스토리 대사 중 클릭 무반응 ──
            log.AppendLine("── ④ 스토리 대사 중 판정 · 서류 버튼 클릭");
            var storyDays = one ? new[] { (argDay, (string)null) } : new[] { (3, "jin"), (6, Week2Story.Han6) };
            var ped = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
            foreach (var (sd, want) in storyDays)
            {
                ChooseDay(sd - 1); StartDay(); StopTalk();
                int si = one && argVisitor >= 1 && IsStory(_visitors[Mathf.Clamp(argVisitor - 1, 0, _visitors.Count - 1)]) ? argVisitor - 1
                    : want != null ? _visitors.FindIndex(v => v.Story == want) : _visitors.FindIndex(IsStory);
                if (si < 0) { log.AppendLine($"  {sd}일차: 스토리 인물 없음 — 건너뜀"); if (!one) Expect(false, $"{sd}일차 {want} 없음"); continue; }
                _vi = si; ShowVisitor();
                while (_talking && string.IsNullOrEmpty(_speech.text)) yield return null; // 방문자 대사가 나올 때까지 (작은 서류는 이미 있음)
                log.AppendLine($"  {sd}일차 {Who(V)} ({V.Story}) 대사 중 {_talking} / 말 \"{_speech.text}\" / 작은 서류 {_smallDocs.Count}장");
                var targets = _talkGroups.Where(g => g != null).SelectMany(g => g.GetComponentsInChildren<Button>()).Where(b => b.gameObject.activeInHierarchy).Distinct().ToList();
                int moved = 0, live = 0;
                foreach (var b in targets)
                {
                    if (!_talking) break;
                    string before = Now();
                    bool can = b.IsInteractable();
                    ExecuteEvents.Execute(b.gameObject, ped, ExecuteEvents.pointerClickHandler);
                    string after = Now();
                    if (after != before) moved++;
                    if (can) live++;
                    string label = b.GetComponentInChildren<Text>()?.text;
                    log.AppendLine($"    {b.transform.parent.name}/{b.name}{(string.IsNullOrEmpty(label) ? "" : $" \"{label.Replace("\n", " ")}\"")}: 누를 수 있음 {can} → 클릭 {(after == before ? "무반응" : "바뀜 [" + after + "]")}");
                }
                Expect(_talking && targets.Count > 0 && moved == 0 && live == 0, $"{sd}일차 {V.Story} 대사 중 버튼 {targets.Count}개 클릭 → 무반응 {targets.Count - moved}개 · 비활성 {targets.Count - live}개");
                var skipBtn = _bubble.GetComponent<Button>();
                var logBtn = _canvas.GetComponentsInChildren<Button>().FirstOrDefault(b => b.name == "LogOpen");
                log.AppendLine($"    대화창(다음 줄) 누를 수 있음 {skipBtn != null && skipBtn.IsInteractable()} · 대화 로그 버튼 누를 수 있음 {logBtn != null && logBtn.IsInteractable()}");
                Expect(skipBtn != null && skipBtn.IsInteractable(), $"{sd}일차 대사 중 대화창 클릭(다음 줄)은 됨");
                yield return Shot($"day{sd}_{V.Story}_talking_locked", 0.1f);
                while (_talking) { _talkSkip = true; yield return null; } // 대사 끝 (대사만 하는 인물은 나갈 때까지)
                bool open = _talkGroups.All(g => g == null || g.interactable);
                log.AppendLine($"    대사 끝 → 영역 비활성 풂 {open} / 통과 {_passBtn.IsInteractable()} · 거부 {_denyBtn.IsInteractable()} · 다음 버튼 {_nextBtn.gameObject.activeSelf}");
                Expect(open && (TalkOnly(V) || IsWeek2(V) ? _nextBtn.gameObject.activeSelf || _forceCo != null : _passBtn.IsInteractable() && _denyBtn.IsInteractable()), $"{sd}일차 {V.Story} 대사 끝 → 다시 누를 수 있음");
                yield return Shot($"day{sd}_{V.Story}_talk_end");
            }

            // ── ⑤ 실루엣 좌우 반전 ──
            int wd = one ? argDay : 1;
            log.AppendLine($"── ⑤ 실루엣 좌우 반전 ({wd}일차)");
            _walkOn = true;
            ChooseDay(wd - 1); StartDay(); StopTalk();
            string W() { var img = FaceView.LastTopImage; if (img == null) return "초상 없음"; var c = img.color; return $"색 ({c.r:0.00}) 크기 x {img.rectTransform.localScale.x:0.00} (서 있을 때 {FaceView.LastTopScale.x:0.00}) 자리 x {FaceView.LastTop.anchoredPosition.x:0} → 좌우 반전 {(VisitorWalk.Mirrored(img) ? "예" : "아니오")}"; }
            _vi = Plain(0); ShowVisitor();
            float t0 = Time.time, T = VisitorWalk.EnterTime;
            yield return Until(t0 + T * 0.25f); log.AppendLine($"  {Who(V)} 입장 첫 걸음 (검정): {W()}"); Expect(VisitorWalk.Mirrored(FaceView.LastTopImage), "입장 첫 걸음 반전");
            yield return Shot("walk_enter_step1_black", 0f);
            yield return Until(t0 + T * 0.75f); log.AppendLine($"  입장 둘째 걸음 (색 돌아옴): {W()}"); Expect(!VisitorWalk.Mirrored(FaceView.LastTopImage), "색이 돌아올 때 원래 방향");
            yield return Shot("walk_enter_step2_color", 0f);
            yield return Until(t0 + T + 0.15f); log.AppendLine($"  선 자리: {W()}"); Expect(!VisitorWalk.Mirrored(FaceView.LastTopImage) && FaceView.LastTopImage.rectTransform.localScale == FaceView.LastTopScale, "선 자리 원래 방향 (외부인 반전 그대로)");
            yield return Shot("walk_stood", 0f);
            float t1 = Time.time;
            Decide(Verdict.Pass);
            yield return Until(t1 + VisitorWalk.FadeOutTime * 0.5f); log.AppendLine($"  통과 → 검정이 되는 중: {W()}"); Expect(!VisitorWalk.Mirrored(FaceView.LastTopImage), "검정이 되는 중 원래 방향");
            yield return Until(t1 + VisitorWalk.FadeOutTime + VisitorWalk.ExitTime * 0.4f); log.AppendLine($"  왼쪽으로 걸어 나감: {W()}"); Expect(VisitorWalk.Mirrored(FaceView.LastTopImage), "퇴장 걸음 반전");
            yield return Shot("walk_exit_left", 0f);
            yield return new WaitForSeconds(VisitorWalk.ExitTime);
            StopForce(); StopLeave();
            _vi = Plain(_vi + 1); ShowVisitor();
            yield return new WaitForSeconds(VisitorWalk.EnterTime + 0.2f);
            float t2 = Time.time;
            Decide(Verdict.Kill);
            yield return Until(t2 + VisitorWalk.FadeOutTime + VisitorWalk.ShotPause * 0.5f); log.AppendLine($"  {Who(V)} 제거 → 총소리 뒤: {W()}"); Expect(!VisitorWalk.Mirrored(FaceView.LastTopImage), "제거는 반전 없음");
            yield return Shot("walk_kill_black", 0f);
            yield return new WaitForSeconds(VisitorWalk.ShotPause + VisitorWalk.DropTime);
            StopWalk(); StopForce();
            _walkOn = false;

            log.AppendLine($"글자 {MinPx}px 미만 합계 {below}개");
            log.AppendLine($"실패 {fails}건");
            File.WriteAllText(Path.Combine(dir, "screencheck_log.txt"), log.ToString());
            if (stay) yield break;
            yield return new WaitForSeconds(0.5f);
            Application.Quit();
        }

        // ───────────── C189 4차 회의 261201 판정 규칙 3개 확인 (-rulecheck <폴더>) ─────────────
        // 전체 (-day 없음): ① 2~10일차 검역 소견서 검사일 오늘 −3 · −2 · −1 · 0 · +1일 → 오늘만 통과, 나머지 거부 (CertNotToday)
        //                  ② 1~10일차 게임 방문자 중 DB 미등록자 표 (정답 사살) + 2~10일차 DB 미등록 방문자에게 거부 누름 → 실수 · 사살 누름 → 맞음
        //                  ③ 1~10일차 게임 방문자별 불일치 항목 수 표 + seed K개(-seeds, 기본 50) 방문자 0개 · 1개 · 2개 이상 수
        // 한 장면만 (E9): -day N [-visitor K] [-stay] → N일차만 (K번째 방문자만) ①~③ + 그 자리에 DB 미등록 방문자를 세운 캡처. -stay면 끄지 않음
        IEnumerator RuleCheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var log = new StringBuilder();
            int fails = 0, n = 0;
            void Expect(bool ok, string what) { if (!ok) fails++; log.AppendLine($"  {(ok ? "통과" : "실패")} — {what}"); }
            IEnumerator Shot(string name, float wait = 0.4f)
            {
                yield return new WaitForSeconds(wait);
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, $"{++n:00}_{name}.png"));
                log.AppendLine($"  shot {n:00}_{name}");
                yield return null;
            }
            int argDay = ArgInt("-day", 0), argVisitor = ArgInt("-visitor", 0), seeds = ArgInt("-seeds", 50);
            bool stay = Array.IndexOf(Environment.GetCommandLineArgs(), "-stay") >= 0;
            bool one = argDay >= 1 && argDay <= _days.Count;
            int[] DaysFrom(int from) => one ? (argDay >= from ? new[] { argDay } : new int[0]) : Enumerable.Range(from, _days.Count - from + 1).ToArray();
            static bool Judged(Visitor v) => !(Week2Story.Is(v.Story) || v.Story == VisitorGenerator.KangThanks);
            static string Items(List<ErrorKind> m) => m.Count == 0 ? "없음" : string.Join(" · ", m.Select(Fmt.ErrorText));
            yield return null;
            log.AppendLine($"[{DateTime.Now:HH:mm:ss}] seed {_seed} / 화면 {Screen.width}x{Screen.height} / 일차 {_days.Count}개");

            // ── ① 검역 소견서 검사일: 오늘만 인정 ──
            log.AppendLine("── ① 검역 소견서 검사일 오늘만 인정");
            var t1 = new StringBuilder();
            t1.AppendLine("| 일차 | 오늘 | 소견서 검사일 | 정답 | 이유 | 결과 |");
            t1.AppendLine("|:-:|:-:|:-:|:-:|---|:-:|");
            foreach (int d in DaysFrom(2))
            {
                var day = _days[d - 1];
                Expect(day.HasCert && day.CertToday && !day.Has(ErrorKind.QuarantineExpired), $"{d}일차 규칙: 소견서 있음 · 검사일 오늘 켜짐 · 3일 이내 꺼짐");
                var gen = new VisitorGenerator(_db, 1890 + d);
                foreach (int off in new[] { -3, -2, -1, 0, 1 })
                {
                    var v = gen.Generate(day, ErrorKind.None);
                    if (v.Cert == null) { Expect(false, $"{d}일차 소견서 없는 방문자"); continue; }
                    v.Cert.TestDate = day.Today.AddDays(off);
                    var (verdict, why) = Rules.Judge(v, day, _db);
                    bool ok = off == 0 ? verdict == Verdict.Pass : verdict == Verdict.Deny && why == ErrorKind.CertNotToday;
                    Expect(ok, $"{d}일차 {v.Pass.Name} 소견서 검사일 {Fmt.Date(v.Cert.TestDate)} (오늘 {off:+0;-0;0}일) → {Name(verdict)} ({Fmt.ErrorText(why)})");
                    t1.AppendLine($"| {d} | {Fmt.Date(day.Today)} | {Fmt.Date(v.Cert.TestDate)} | {Name(verdict)} | {Fmt.ErrorText(why)} | {(ok ? "통과" : "실패")} |");
                }
            }
            File.WriteAllText(Path.Combine(dir, "rulecheck_cert.txt"), t1.ToString());

            // ── ② DB 미등록자 → 사살 · ③ 방문자별 불일치 항목 수 ──
            var t2 = new StringBuilder();
            t2.AppendLine("| 일차 | 방문자 | 이름 | 심은 오류 | 정답 | 이유 | 결과 |");
            t2.AppendLine("|:-:|---|---|---|:-:|---|:-:|");
            var t3 = new StringBuilder();
            t3.AppendLine("| 일차 | 방문자 | 이름 | 심은 오류 | 정답 | 불일치 항목 | 개수 |");
            t3.AppendLine("|:-:|---|---|---|:-:|---|:-:|");
            var t3s = new StringBuilder();
            t3s.AppendLine($"| 일차 | seed {seeds}개 방문자 | 불일치 0개 | 1개 | 2개 이상 | 정답 통과 ↔ 0개 어긋남 |");
            t3s.AppendLine("|:-:|:-:|:-:|:-:|:-:|:-:|");
            int notInDbRows = 0;
            foreach (int d in DaysFrom(1))
            {
                ChooseDay(d - 1);
                StartDay();
                log.AppendLine($"── {Day.DayLabel} 방문자 {_visitors.Count}명 / DB 미등록 규칙 {Day.Has(ErrorKind.NotInDatabase)}");
                for (int i = 0; i < _visitors.Count; i++)
                {
                    if (argVisitor >= 1 && i != argVisitor - 1) continue;
                    var v = _visitors[i];
                    string who = $"{i + 1}번째";
                    if (!Judged(v)) { t3.AppendLine($"| {d} | {who} | {Who(v)} | 스토리 인물 ({v.Story}) | 판정 없음 | — | — |"); continue; }
                    var m = Rules.Mismatches(v, Day, _db);
                    Expect(m.Count <= 1 && (v.Correct == Verdict.Pass) == (m.Count == 0), $"{d}일차 {who} {Who(v)} 심은 오류 {v.Planted} → 정답 {Name(v.Correct)} · 불일치 {m.Count}개 ({Items(m)})");
                    t3.AppendLine($"| {d} | {who} | {Who(v)} | {(v.Story != null ? $"스토리 인물 ({v.Story})" : v.Planted.ToString())} | {Name(v.Correct)} | {Items(m)} | {m.Count} |");
                    if (Day.Has(ErrorKind.NotInDatabase) && !v.PassMissing && _db.FindByName(v.Pass.Name) == null)
                    {
                        bool ok = v.Correct == Verdict.Kill && v.Reason == ErrorKind.NotInDatabase;
                        Expect(ok, $"{d}일차 {who} {v.Pass.Name} DB 미등록 → 정답 {Name(v.Correct)} ({Fmt.ErrorText(v.Reason)})");
                        t2.AppendLine($"| {d} | {who} (게임 방문자) | {v.Pass.Name} | {v.Planted} | {Name(v.Correct)} | {Fmt.ErrorText(v.Reason)} | {(ok ? "통과" : "실패")} |");
                        notInDbRows++;
                    }
                }
                // seed K개: 방문자별 불일치 항목 수 (4일차는 진00 통과 · 거부 분기를 번갈아)
                int total = 0, zero = 0, single = 0, multi = 0, odd = 0;
                for (int s = 0; s < seeds; s++)
                {
                    var g = new VisitorGenerator(_db, s * 31 + d) { JinPassed = s % 2 == 0, JinDenied = s % 2 == 1, Story = new Week2State() };
                    foreach (var v in g.GenerateDay(Day).Where(Judged))
                    {
                        var m = Rules.Mismatches(v, Day, _db);
                        total++;
                        if (m.Count == 0) zero++; else if (m.Count == 1) single++; else { multi++; log.AppendLine($"  {d}일차 seed {s} {Who(v)} 심은 오류 {v.Planted}: 불일치 {Items(m)}"); }
                        if ((v.Correct == Verdict.Pass) != (m.Count == 0)) odd++;
                    }
                }
                Expect(multi == 0 && odd == 0, $"{d}일차 seed {seeds}개 방문자 {total}명: 불일치 0개 {zero} · 1개 {single} · 2개 이상 {multi} · 정답과 어긋남 {odd}");
                t3s.AppendLine($"| {d} | {total} | {zero} | {single} | {multi} | {odd} |");

                if (!Day.Has(ErrorKind.NotInDatabase)) { log.AppendLine($"  {d}일차: 주민등록 DB 없음 → DB 미등록 판정 없음"); continue; }
                // DB 미등록 방문자를 세워 실제 처분: 거부 → 실수 +1, 사살 → 맞음
                var stranger = new VisitorGenerator(_db, 1990 + d).Generate(Day, ErrorKind.NotInDatabase);
                int at = argVisitor >= 1 ? Mathf.Clamp(argVisitor - 1, 0, _visitors.Count - 1) : Math.Max(0, _visitors.FindIndex(x => !IsStory(x)));
                StopTalk(); _vi = at; _visitors[at] = stranger; ShowVisitor();
                while (_talking) { _talkSkip = true; yield return null; }
                if (one) yield return Shot($"day{d}_v{at + 1}_notindb", DropTime + DropStagger * 3 + 0.3f);
                int m0 = _ledger.Mistakes;
                Decide(Verdict.Deny);
                StopForce();
                bool denyWrong = _ledger.Mistakes == m0 + 1 && !_ledger.Entries.Last().Correct;
                StopTalk(); _vi = at; ShowVisitor();
                int m1 = _ledger.Mistakes;
                Decide(Verdict.Kill);
                StopForce();
                bool killRight = _ledger.Mistakes == m1 && _ledger.Entries.Last().Correct;
                bool pressOk = denyWrong && killRight && stranger.Correct == Verdict.Kill;
                Expect(pressOk, $"{d}일차 {at + 1}번째 자리 DB 미등록 {stranger.Pass.Name}: 정답 {Name(stranger.Correct)} ({Fmt.ErrorText(stranger.Reason)}) / 거부 누름 → 실수 {m0}→{m1} / 사살 누름 → 실수 {m1}→{_ledger.Mistakes}");
                t2.AppendLine($"| {d} | {at + 1}번째 자리 (확인용) | {stranger.Pass.Name} | {stranger.Planted} | {Name(stranger.Correct)} | {Fmt.ErrorText(stranger.Reason)} · 거부 {(denyWrong ? "실수" : "실수 아님")} · 사살 {(killRight ? "맞음" : "틀림")} | {(pressOk ? "통과" : "실패")} |");
                yield return null;
            }
            log.AppendLine($"게임 방문자 중 DB 미등록자 {notInDbRows}명");
            File.WriteAllText(Path.Combine(dir, "rulecheck_notindb.txt"), t2.ToString());
            File.WriteAllText(Path.Combine(dir, "rulecheck_mismatch.txt"), t3.ToString() + "\n" + t3s.ToString());
            log.AppendLine($"실패 {fails}건");
            File.WriteAllText(Path.Combine(dir, "rulecheck_log.txt"), log.ToString());
            if (stay) yield break;
            yield return new WaitForSeconds(0.5f);
            Application.Quit();
        }

        // ───────────── C190 대조 상호작용 확인 (-contrastcheck <폴더>) ─────────────
        // 전체 (-day 없음):
        //   ① 1~10일차 매뉴얼 항목이 그날 규칙을 모두 덮는가 (대조 불가 사유 0) → contrastcheck_cover.txt
        //   ② 거부 사유(그날 규칙)마다 그 오류 방문자를 세우고 매뉴얼 항목 줄 클릭 → 테이블 클릭 → 안내 줄 · 대화 로그 대조 줄.
        //      사유마다 처음 나온 일차 1장 캡처 (대화 로그 연 화면). 7일차~ 체온은 온도계 전 · 후 → contrastcheck_reasons.txt
        //   ③ 1~10일차 seed K개(-seeds, 기본 30) 방문자 × 그날 매뉴얼 항목 모두 대조: 정답 통과 방문자의 "다르다" 0건 ·
        //      정답과 다른 항목의 "다르다" 0건 · 거부 방문자의 사유 항목이 못 찾음 0건 → contrastcheck_seeds.txt
        //   ④ 글자 크기 목록 (X23, 기준 20px): 일차마다 첫 캡처 장면의 매뉴얼(항목 고름) · 테이블 덮개 · 안내 줄 · 대화 로그
        // 한 장면 (E9): -day N [-visitor K] [-kind 오류] [-stay] → N일차 K번째 자리(기본 1)에 그 오류(기본 그날 규칙 모두) 방문자 → 대조 캡처.
        //   -stay면 마지막 장면에서 끄지 않음
        IEnumerator ContrastCheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var log = new StringBuilder();
            int fails = 0, n = 0, below = 0;
            const int MinPx = 20;
            void Expect(bool ok, string what) { if (!ok) fails++; log.AppendLine($"  {(ok ? "통과" : "실패")} — {what}"); }
            IEnumerator Shot(string name, float wait = 0.4f)
            {
                yield return new WaitForSeconds(wait);
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, $"{++n:00}_{name}.png"));
                log.AppendLine($"  shot {n:00}_{name}");
                yield return null;
            }
            // C194: 자동 맞춤 크기는 이미 화면 배율이 곱해진 값 → 배율(pixelsPerUnit)로 나눈 뒤 lossyScale을 한 번만 곱함
            static int Px(Text t) => Mathf.RoundToInt((t.resizeTextForBestFit ? t.cachedTextGenerator.fontSizeUsedForBestFit / (t.pixelsPerUnit > 0 ? t.pixelsPerUnit : 1f) : t.fontSize) * t.transform.lossyScale.y);
            void Fonts(string scene, params Transform[] roots)
            {
                Canvas.ForceUpdateCanvases();
                var texts = roots.Where(r => r != null).SelectMany(r => r.GetComponentsInChildren<Text>()).Where(t => !string.IsNullOrEmpty(t.text)).Distinct().ToList();
                int low = texts.Count(t => Px(t) < MinPx);
                below += low;
                log.AppendLine($"  글자 크기 [{scene}] {texts.Count}개, {MinPx}px 미만 {low}개");
                foreach (var t in texts) log.AppendLine($"    {(Px(t) < MinPx ? "미만 " : "")}{t.transform.parent.name}/{t.name} {Px(t)}px \"{t.text.Replace("\n", " / ")}\"");
            }
            int argDay = ArgInt("-day", 0), argVisitor = ArgInt("-visitor", 0), seeds = ArgInt("-seeds", 30);
            string argKind = ArgStr("-kind");
            bool stay = Array.IndexOf(Environment.GetCommandLineArgs(), "-stay") >= 0;
            bool one = argDay >= 1 && argDay <= _days.Count;
            int[] Days() => one ? new[] { argDay } : Enumerable.Range(1, _days.Count).ToArray();
            static bool Judged(Visitor v) => !(Week2Story.Is(v.Story) || v.Story == VisitorGenerator.KangThanks);
            static ErrorKind Covers(ErrorKind k) => k == ErrorKind.TempRecheckKill ? ErrorKind.TempKill : k;
            string Note() => _logContent.GetComponentsInChildren<Text>(true).LastOrDefault(t => t.name == "Contrast")?.text ?? "";
            List<(string text, string name, ErrorKind[] kinds)> Items()
            {
                var a = ManualItems();
                a.Insert(0, ("필수 제출 서류", "필수 제출 서류", Contrast.DocKinds));
                return a;
            }
            static string Cell(string s) => s.Replace("|", "/");
            yield return null; yield return null;
            log.AppendLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] seed {_seed} / 화면 {Screen.width}x{Screen.height} / 일차 {_days.Count}개 / 목표 {(one ? $"{argDay}일차 {Math.Max(1, argVisitor)}번째 자리 {argKind ?? "그날 규칙 모두"}" : "전체")}");

            var cover = new StringBuilder();
            cover.AppendLine("| 일차 | 그날 규칙 수 | 매뉴얼 항목 수 | 대조 불가 사유 |");
            cover.AppendLine("|:-:|:-:|:-:|---|");
            var rows = new StringBuilder();
            rows.AppendLine("| 거부 사유 | 일차 | 방문자 | 정답 | 누른 매뉴얼 항목 | 안내 줄 | 대화 로그 대조 줄 | 캡처 | 결과 |");
            rows.AppendLine("|---|:-:|---|:-:|---|---|---|---|:-:|");
            var seedT = new StringBuilder();
            seedT.AppendLine($"| 일차 | seed {seeds}개 방문자 | 정답 통과 | 대조 수 | 통과인데 \"다르다\" | 정답과 다른 \"다르다\" | 사유 못 찾음 | 온도계 전 안내 |");
            seedT.AppendLine("|:-:|:-:|:-:|:-:|:-:|:-:|:-:|:-:|");
            var shotKeys = new HashSet<string>(); // 캡처한 사유 (+ 온도계 전 · 후)
            int uncoveredAll = 0, wrongAll = 0, missedAll = 0;

            foreach (int d in Days())
            {
                ChooseDay(d - 1);
                StartDay();
                while (_talking) { _talkSkip = true; yield return null; }
                log.AppendLine($"── {Day.DayLabel} 규칙 {Day.Rules.Count}개 / 온도계 {Day.Thermometer} · 청진기 {Day.Stethoscope}");

                // ① 대조 불가 사유
                var items = Items();
                var unc = Contrast.Uncovered(Day, items.Select(x => x.kinds));
                uncoveredAll += unc.Count;
                Expect(unc.Count == 0, $"{d}일차 대조 불가 사유 {unc.Count}개 ({(unc.Count == 0 ? "없음" : string.Join(", ", unc))}) / 매뉴얼 항목 {items.Count}개: {string.Join(" · ", items.Select(x => x.name))}");
                cover.AppendLine($"| {d} | {Day.Rules.Distinct().Count()} | {items.Count} | {(unc.Count == 0 ? "없음" : string.Join(", ", unc))} |");

                // ② 사유마다 게임 화면에서 대조
                var kinds = Day.Rules.Distinct().ToList();
                if (one && argKind != null)
                {
                    if (Enum.TryParse(argKind, out ErrorKind ak)) kinds = new List<ErrorKind> { ak };
                    else log.AppendLine($"  -kind {argKind}: 오류 이름이 아님 → 그날 규칙 모두");
                }
                if (Day.Thermometer && (!one || argKind == null) && !kinds.Contains(ErrorKind.TempRecheckKill)) kinds.Add(ErrorKind.TempRecheckKill);
                int at = Mathf.Clamp(argVisitor >= 1 ? argVisitor - 1 : 0, 0, _visitors.Count - 1);
                bool fontsDone = false;
                foreach (var k in kinds)
                {
                    var gen = new VisitorGenerator(_db, 1900 + d * 97 + (int)k);
                    Visitor v = null;
                    for (int tries = 0; tries < 40 && v == null; tries++)
                    {
                        var c = gen.Generate(Day, k == ErrorKind.TempRecheckKill ? ErrorKind.TempFever : k);
                        if (k == ErrorKind.TempRecheckKill && c.Cert != null && Rules.Fever(c.Cert.TempX10))
                        {
                            c.BodyTempX10 = Week2Temp.KillFrom + 3; // 다시 잰 체온 40.3 → 사살
                            (c.Correct, c.Reason) = Rules.Judge(c, Day, _db);
                        }
                        if (c.Correct != Verdict.Pass && c.Reason == k) v = c;
                    }
                    if (v == null) { Expect(false, $"{d}일차 {k} 방문자를 못 만듦"); rows.AppendLine($"| {Fmt.ErrorText(k)} | {d} | — | — | — | — | — | — | 실패 (방문자 없음) |"); continue; }
                    StopTalk(); _vi = at; _visitors[at] = v; ShowVisitor();
                    while (_talking) { _talkSkip = true; yield return null; }
                    _termTab = 1; RebuildTerminal();
                    var it = _ruleItems.FirstOrDefault(r => r.Kinds.Contains(Covers(v.Reason)));
                    if (it == null) { Expect(false, $"{d}일차 {k}: 매뉴얼에 이 사유의 항목 없음 (대조 불가)"); rows.AppendLine($"| {Fmt.ErrorText(k)} | {d} | {Who(v)} | {Name(v.Correct)} | 없음 | — | — | — | 실패 (대조 불가) |"); continue; }
                    // 7일차~ 체온: 온도계 전 한 번 (안내), 온도계 쓴 뒤 한 번
                    bool thermo = Day.Thermometer && Rules.ThermometerUsable(v, Day) && _thermoBtn != null;
                    for (int pass = 0; pass < (thermo ? 2 : 1); pass++)
                    {
                        if (pass == 1) { _thermoBtn.onClick.Invoke(); RebuildTerminal(); it = _ruleItems.FirstOrDefault(r => r.Kinds.Contains(Covers(v.Reason))); }
                        string when = thermo ? (pass == 0 ? " (온도계 전)" : " (온도계 후)") : "";
                        var exp = Contrast.Check(V, Day, _db, it.Kinds, _thermoUsed, StethoUsed);
                        it.Label.GetComponent<Button>().onClick.Invoke();
                        bool picked = _rulePick != null && _contrastCatch.gameObject.activeSelf;
                        string pickLine = _inspectLine.text;
                        string key = v.Reason + when;
                        bool shoot = one || !shotKeys.Contains(key);
                        if (shoot && !fontsDone) { yield return null; Fonts($"{d}일차 매뉴얼 (항목 고름) · 테이블 덮개 · 안내 줄", _termContent, _contrastCatch.transform, _inspectLine.transform); } // 한 프레임 기다림: RebuildTerminal이 지운 DB 칸(프레임 끝에 사라짐)을 재지 않게
                        _contrastCatch.GetComponent<Button>().onClick.Invoke();
                        string line = _inspectLine.text, note = Note();
                        bool ok = picked && exp.Found && Rules.Item(exp.Reason) == Rules.Item(v.Reason)
                            && line == exp.Text && note == $"{ContrastTag} {it.Name} → {exp.Text}" && !_contrastCatch.gameObject.activeSelf && _rulePick == null;
                        Expect(ok, $"{d}일차 {Who(v)} 사유 {v.Reason}{when} → 항목 「{it.Name}」 고름 \"{pickLine}\" → 테이블 → 안내 줄 \"{line}\" / 로그 \"{note}\"");
                        string shotName = "";
                        if (shoot)
                        {
                            SetLog(true);
                            if (!fontsDone) { Fonts($"{d}일차 대조 뒤 안내 줄 · 대화 로그", _inspectLine.transform, _logPanel); fontsDone = true; }
                            yield return Shot($"day{d}_{v.Reason}{(thermo ? (pass == 0 ? "_before" : "_after") : "")}", DropTime + DropStagger * 3 + 0.3f);
                            shotName = $"{n:00}_day{d}_{v.Reason}{(thermo ? (pass == 0 ? "_before" : "_after") : "")}.png";
                            SetLog(false);
                            shotKeys.Add(key);
                        }
                        rows.AppendLine($"| {Fmt.ErrorText(v.Reason)}{when} | {d} | {Who(v)} | {Name(v.Correct)} | {Cell(it.Name)} | {Cell(line)} | {Cell(note)} | {(shotName == "" ? "—" : shotName)} | {(ok ? "통과" : "실패")} |");
                    }
                    yield return null;
                }

                // ③ seed K개 방문자 × 매뉴얼 항목 전부 (화면 없이 같은 계산)
                int total = 0, passN = 0, checks = 0, wrongPass = 0, wrongOther = 0, missed = 0, hints = 0;
                for (int s = 0; s < seeds; s++)
                {
                    var g = new VisitorGenerator(_db, s * 37 + d) { JinPassed = s % 2 == 0, JinDenied = s % 2 == 1, Story = new Week2State() };
                    foreach (var v in g.GenerateDay(Day).Where(Judged))
                    {
                        total++;
                        var m = Rules.Mismatches(v, Day, _db);
                        foreach (var item in items)
                        {
                            checks++;
                            var r = Contrast.Check(v, Day, _db, item.kinds, true, true);
                            if (r.Found && v.Correct == Verdict.Pass) { wrongPass++; log.AppendLine($"  실패 — {d}일차 seed {s} {Who(v)} 정답 통과인데 「{item.name}」 \"{r.Text}\""); }
                            else if (r.Found && !m.Contains(Rules.Item(r.Reason))) { wrongOther++; log.AppendLine($"  실패 — {d}일차 seed {s} {Who(v)} 사유 {v.Reason} 불일치 [{string.Join(", ", m)}]인데 「{item.name}」 \"{r.Text}\""); }
                            if (v.Correct == Verdict.Pass && Day.Thermometer)
                            {
                                var r0 = Contrast.Check(v, Day, _db, item.kinds, false, false);
                                if (r0.Found && r0.Text.Contains("온도계로 다시")) hints++;
                                else if (r0.Found) { wrongPass++; log.AppendLine($"  실패 — {d}일차 seed {s} {Who(v)} 정답 통과 · 온도계 전 「{item.name}」 \"{r0.Text}\""); }
                            }
                        }
                        if (v.Correct == Verdict.Pass) { passN++; continue; }
                        var own = items.FirstOrDefault(x => x.kinds.Contains(Covers(v.Reason)));
                        if (own.kinds == null || !Contrast.Check(v, Day, _db, own.kinds, true, true).Found) { missed++; log.AppendLine($"  실패 — {d}일차 seed {s} {Who(v)} 사유 {v.Reason}: 대조로 못 찾음"); }
                    }
                }
                wrongAll += wrongPass + wrongOther; missedAll += missed;
                Expect(wrongPass == 0 && wrongOther == 0 && missed == 0, $"{d}일차 seed {seeds}개 방문자 {total}명 (정답 통과 {passN}) × 항목 → 대조 {checks}번: 통과인데 \"다르다\" {wrongPass} · 정답과 다른 \"다르다\" {wrongOther} · 사유 못 찾음 {missed} · 온도계 전 안내 {hints}");
                seedT.AppendLine($"| {d} | {total} | {passN} | {checks} | {wrongPass} | {wrongOther} | {missed} | {hints} |");
                yield return null;
            }

            File.WriteAllText(Path.Combine(dir, "contrastcheck_cover.txt"), cover.ToString());
            File.WriteAllText(Path.Combine(dir, "contrastcheck_reasons.txt"), rows.ToString());
            File.WriteAllText(Path.Combine(dir, "contrastcheck_seeds.txt"), seedT.ToString());
            log.AppendLine($"대조 불가 사유 {uncoveredAll}개 / 잘못된 \"다르다\" {wrongAll}건 / 사유 못 찾음 {missedAll}건 / 글자 {MinPx}px 미만 {below}개 / 실패 {fails}건");
            File.WriteAllText(Path.Combine(dir, "contrastcheck_log.txt"), log.ToString());
            if (stay) yield break;
            yield return new WaitForSeconds(0.5f);
            Application.Quit();
        }

        // ───────────── C187 메인 메뉴 · ESC 메뉴 · 저장 → 종료 → 이어 하기 확인 (-menucheck <폴더>) ─────────────
        // 같은 폴더로 두 번 실행 (저장 파일 <폴더>/save.json 또는 -savefile):
        //   1번 (저장 없음): 메인 메뉴 → 새 게임 → 일차 선택 → N일차 K번째 방문자까지 진행 → Esc → ESC 메뉴 → 저장 → 처음으로(메인 메뉴)
        //        → 이어 하기 → Esc → 나가기 (게임 종료). N일차 방문자 순서를 menucheck_order.txt에 적음
        //   2번 (저장 있음): 메인 메뉴(이어 하기 켜짐) → 이어 하기 → 같은 일차 · 같은 방문자 번호 · 같은 방문자 순서인지 비교 → Esc → 처음으로 → 종료
        // 한 장면 (E9): -day N -visitor K (기본 2일차 3번째). -stay: 1번 실행에서 N일차 K번째 방문자에 ESC 메뉴를 연 채 멈춤
        // 글자 크기 목록 (X23, 기준 20px): 메인 메뉴 (저장 없음 · 있음) · 일차 선택 · ESC 메뉴 (저장 전 · 후)
        IEnumerator MenuCheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var log = new StringBuilder();
            int fails = 0, below = 0;
            const int MinPx = 20;
            int argDay = Mathf.Clamp(ArgInt("-day", 2), 1, _days.Count), argVisitor = Mathf.Max(1, ArgInt("-visitor", 3));
            bool stay = Array.IndexOf(Environment.GetCommandLineArgs(), "-stay") >= 0;
            string orderPath = Path.Combine(dir, "menucheck_order.txt");
            string logPath = Path.Combine(dir, "menucheck_log.txt");
            bool second = LoadSave() != null;
            string tag = second ? "2" : "1";
            int n = 0;
            IEnumerator Shot(string name, float wait = 0.4f)
            {
                yield return new WaitForSecondsRealtime(wait); // ESC 메뉴가 열리면 시간이 멈춤 → 실제 시간으로 기다림
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, $"run{tag}_{++n:00}_{name}.png"));
                log.AppendLine($"  shot run{tag}_{n:00}_{name}");
                yield return null;
            }
            void Expect(bool ok, string what) { if (!ok) fails++; log.AppendLine($"  {(ok ? "통과" : "실패")} — {what}"); }
            // C194: 자동 맞춤 크기는 이미 화면 배율이 곱해진 값 → 배율(pixelsPerUnit)로 나눈 뒤 lossyScale을 한 번만 곱함
            static int Px(Text t) => Mathf.RoundToInt((t.resizeTextForBestFit ? t.cachedTextGenerator.fontSizeUsedForBestFit / (t.pixelsPerUnit > 0 ? t.pixelsPerUnit : 1f) : t.fontSize) * t.transform.lossyScale.y);
            void Fonts(string scene, Transform root)
            {
                Canvas.ForceUpdateCanvases();
                if (root == null) { log.AppendLine($"  글자 크기 [{scene}] 화면 없음"); return; }
                var texts = root.GetComponentsInChildren<Text>().Where(t => !string.IsNullOrEmpty(t.text)).ToList();
                int low = texts.Count(t => Px(t) < MinPx);
                below += low;
                log.AppendLine($"  글자 크기 [{scene}] {texts.Count}개, {MinPx}px 미만 {low}개");
                foreach (var t in texts) log.AppendLine($"    {(Px(t) < MinPx ? "미만 " : "")}{t.transform.parent.name}/{t.name} {Px(t)}px \"{t.text.Replace("\n", " / ")}\"");
            }
            Button Find(Transform root, string name) => root == null ? null : root.GetComponentsInChildren<Button>().FirstOrDefault(b => b.name == name);
            void Press(Transform root, string name)
            {
                var b = Find(root, name);
                log.AppendLine($"  누름 {name}{(b == null ? " (버튼 없음)" : b.interactable ? "" : " (꺼짐)")}");
                if (b != null && b.interactable) b.onClick.Invoke();
            }
            string State() => _overlay != null && _pause == null
                ? $"창 \"{OverlayTexts()}\""
                : $"{_header.text} / {_counter.text} / 방문자 {Who(V)} / 정답 {_ledger.CorrectCount} 실수 {_ledger.Mistakes} / 누적 {_runTotal} / seed {_seed} / 시간 배율 {Time.timeScale}";
            string Order() => string.Join(" | ", _visitors.Select((v, i) => $"{i + 1}:{Who(v)}:{Name(v.Correct)}"));
            // 실제 Esc 키 입력으로 ESC 메뉴를 엶 (키보드가 없으면 함수로 열고 기록)
            IEnumerator PressEsc()
            {
                var kb = Keyboard.current;
                if (kb != null)
                {
                    InputSystem.QueueStateEvent(kb, new UnityEngine.InputSystem.LowLevel.KeyboardState(Key.Escape));
                    yield return null; yield return null;
                    InputSystem.QueueStateEvent(kb, new UnityEngine.InputSystem.LowLevel.KeyboardState());
                    yield return null; yield return null;
                }
                if (_pause == null) { log.AppendLine(kb == null ? "  키보드 없음 → ESC 메뉴를 함수로 엶" : "  Esc 키 입력이 안 먹음 (창이 뒤에 있음 등) → ESC 메뉴를 함수로 엶"); OpenPause(); }
            }
            bool MainMenuShown() => _overlay != null && Find(_overlay, "NewGame") != null;

            yield return null; yield return null;
            log.AppendLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] 실행 {tag} / 화면 {Screen.width}x{Screen.height} / 저장 파일 {_savePath} 있음 {File.Exists(_savePath)} / 목표 {argDay}일차 {argVisitor}번째 방문자");
            Expect(MainMenuShown(), "시작 화면 = 메인 메뉴 (새 게임 · 이어 하기 · 종료)");
            log.AppendLine("  메인 메뉴 버튼: " + OverlayButtons());

            if (!second)
            {
                var cont = Find(_overlay, "Continue");
                Expect(cont != null && !cont.interactable, "저장 없음 → 이어 하기 꺼짐");
                Fonts("메인 메뉴 (저장 없음)", _overlay);
                yield return Shot("main_menu_no_save");
                Press(_overlay, "NewGame");
                Expect(_overlay != null && Find(_overlay, $"Day{argDay}") != null && Find(_overlay, "Back") != null, "새 게임 → 일차 선택 화면 (뒤로 버튼)");
                Fonts("일차 선택 (새 게임)", _overlay);
                yield return Shot("new_game_day_select");
                Press(_overlay, $"Day{argDay}");
                Press(_overlay, "Start");
                // K번째 방문자까지: 앞 방문자는 정답으로 처리 (대사는 넘김)
                for (int guard = 0; guard < 3000 && _overlay == null && _vi < argVisitor - 1 && _vi < _visitors.Count - 1; guard++)
                {
                    if (_talking) { _talkSkip = true; yield return null; continue; }
                    if (!_decided) Decide(V.Correct);
                    Next();
                    yield return null;
                }
                Expect(_overlay == null && _vi == argVisitor - 1, $"{argDay}일차 {argVisitor}번째 방문자 도착 (지금 {_vi + 1}번째)");
                string order = Order();
                string before = State();
                log.AppendLine("  저장 직전: " + before);
                log.AppendLine("  방문자 순서: " + order);
                File.WriteAllText(orderPath, $"{_dayIndex}\n{_vi}\n{_seed}\n{order}\n");
                yield return Shot("before_esc", DropTime + DropStagger * 3 + 0.3f);

                yield return PressEsc();
                Expect(_pause != null && Time.timeScale == 0f, "Esc → ESC 메뉴 열림 · 시간 멈춤");
                log.AppendLine("  ESC 메뉴 버튼: " + (_pause == null ? "" : string.Join(", ", _pause.GetComponentsInChildren<Button>().Select(b => b.GetComponentInChildren<Text>()?.text))));
                Fonts("ESC 메뉴", _pause);
                yield return Shot("esc_menu");
                if (stay) { File.WriteAllText(logPath, log.ToString()); yield break; }

                // C196: 저장 → 칸 고르기 → 칸 1 (빈 칸 → 바로 저장) → 뒤로 → 처음으로
                Press(_pause, "Save");
                Press(_slotRoot, "Slot1");
                var saved = LoadSlot(1);
                Expect(saved != null && saved.DayIndex == _dayIndex && saved.InDay && saved.VisitorIndex == _vi && saved.Seed == _seed,
                    $"저장 → 칸 1 파일 {SaveDataText(saved)}");
                log.AppendLine("  저장 문구: " + _slotMsg?.text);
                if (File.Exists(SlotPath(1))) log.AppendLine("  저장 파일: " + File.ReadAllText(SlotPath(1)).Replace("\n", " "));
                Fonts("ESC 메뉴 (저장 뒤 칸 목록)", _pause);
                yield return Shot("esc_saved");
                Press(_slotRoot, "Back");

                Press(_pause, "Home");
                yield return null;
                Expect(_pause == null && Time.timeScale == 1f && MainMenuShown(), "처음으로 → ESC 메뉴 닫힘 · 메인 메뉴");
                cont = Find(_overlay, "Continue");
                Expect(cont != null && cont.interactable, "저장 있음 → 이어 하기 켜짐");
                Fonts("메인 메뉴 (저장 있음)", _overlay);
                yield return Shot("home_main_menu");

                // 처음으로 뒤 같은 실행에서 이어 하기 → Esc → 나가기
                Press(_overlay, "Continue");
                yield return null;
                Expect(_overlay == null && _vi == argVisitor - 1 && Order() == order, $"같은 실행에서 이어 하기 → {State()}");
                yield return PressEsc();
                Expect(_pause != null, "Esc → ESC 메뉴 (나가기 전)");
                yield return Shot("esc_before_quit");
                log.AppendLine($"  나가기 누름 → 게임 종료 (다음 실행 2에서 이어 하기 확인) / 실패 {fails}건 / 글자 {MinPx}px 미만 {below}개");
                File.WriteAllText(logPath, log.ToString());
                Press(_pause, "Quit");
                yield break;
            }

            // ── 실행 2: 종료 뒤 다시 켬 → 이어 하기 ──
            var save = LoadSave();
            Expect(Find(_overlay, "Continue") is { interactable: true }, $"저장 있음 → 이어 하기 켜짐 ({SaveDataText(save)})");
            Fonts("메인 메뉴 (다시 켬)", _overlay);
            yield return Shot("restart_main_menu");
            Press(_overlay, "Continue");
            yield return null;
            log.AppendLine("  이어 한 뒤: " + State());
            string[] prev = File.Exists(orderPath) ? File.ReadAllLines(orderPath) : Array.Empty<string>();
            if (prev.Length >= 4)
            {
                Expect(_dayIndex.ToString() == prev[0], $"같은 일차 (저장 {int.Parse(prev[0]) + 1}일차 / 지금 {_dayIndex + 1}일차)");
                Expect(_vi.ToString() == prev[1], $"같은 방문자 번호 (저장 {int.Parse(prev[1]) + 1}번째 / 지금 {_vi + 1}번째)");
                Expect(Order() == prev[3], "같은 방문자 순서");
                log.AppendLine("  저장 때 순서: " + prev[3]);
                log.AppendLine("  지금 순서:   " + Order());
            }
            else Expect(false, "menucheck_order.txt 없음 (실행 1을 같은 폴더로 먼저)");
            yield return Shot("restart_after_continue", DropTime + DropStagger * 3 + 0.3f);
            yield return PressEsc();
            Press(_pause, "Home");
            yield return null;
            Expect(MainMenuShown(), "Esc → 처음으로 → 메인 메뉴");
            yield return Shot("restart_home");
            log.AppendLine($"  메인 메뉴 종료 누름 / 실패 {fails}건 / 글자 {MinPx}px 미만 {below}개");
            File.AppendAllText(logPath, log.ToString());
            Press(_overlay, "Quit");
        }

        static string SaveDataText(SaveData s) => s == null ? "없음" : $"{SaveWhere(s)} · seed {s.Seed} · 저장 {s.SavedAt}";

        // ───────────── C196 저장 칸 여러 개 · 불러오기 확인 (-slotcheck <폴더>) ─────────────
        // 같은 폴더로 두 번 실행 (저장 파일 <폴더>/save.json · save_slot1~3.json). 폴더에 저장 칸 파일이 없으면 실행 1, 있으면 실행 2
        //   1번: 메인 메뉴(4버튼) → 새 게임 → N일차 K번째 방문자 → Esc → 저장 → 칸 1 → 방문자 처리(자동 저장) → 칸 1 그대로?
        //        → K2번째 방문자 → 저장 → 칸 2 → 칸 1 덮어쓰기 확인 → 취소 → 방문자 처리(자동 저장) → 칸 1 · 2 그대로?
        //        → Esc → 불러오기 → 칸 1 (같은 일차 · 방문자 번호 · 순서) → Esc → 불러오기 → 칸 2 (다른 지점) → 처음으로
        //        → 메인 메뉴 이어 하기 = 가장 최근(자동 저장) → 메인 메뉴 불러오기 → 칸 2 → Esc → 나가기
        //   2번: 다시 켬 → 메인 메뉴 불러오기 → 칸 1 · 칸 2 각각 저장 때와 같은 지점인지
        // 한 장면 (E9): -day N -visitor K -visitor2 K2 (기본 2일차 2번째 · 4번째). -stay: 실행 1에서 저장 칸 고르기 화면을 연 채 멈춤
        // 글자 크기 목록 (X23, 기준 20px): 메인 메뉴 · 불러오기 칸 목록 · ESC 메뉴 · 저장 칸 고르기 · 덮어쓰기 확인
        IEnumerator SlotCheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var log = new StringBuilder();
            int fails = 0, below = 0;
            const int MinPx = 20;
            int argDay = Mathf.Clamp(ArgInt("-day", 2), 1, _days.Count);
            int k1 = Mathf.Max(1, ArgInt("-visitor", 2));
            int k2 = Mathf.Max(k1 + 1, ArgInt("-visitor2", k1 + 2));
            bool stay = Array.IndexOf(Environment.GetCommandLineArgs(), "-stay") >= 0;
            string statePath = Path.Combine(dir, "slotcheck_state.txt");
            string logPath = Path.Combine(dir, "slotcheck_log.txt");
            bool second = LoadSlot(1) != null || LoadSlot(2) != null;
            string tag = second ? "2" : "1";
            int n = 0;
            IEnumerator Shot(string name, float wait = 0.4f)
            {
                yield return new WaitForSecondsRealtime(wait);
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, $"run{tag}_{++n:00}_{name}.png"));
                log.AppendLine($"  shot run{tag}_{n:00}_{name}");
                yield return null;
            }
            void Expect(bool ok, string what) { if (!ok) fails++; log.AppendLine($"  {(ok ? "통과" : "실패")} — {what}"); }
            static int Px(Text t) => Mathf.RoundToInt((t.resizeTextForBestFit ? t.cachedTextGenerator.fontSizeUsedForBestFit / (t.pixelsPerUnit > 0 ? t.pixelsPerUnit : 1f) : t.fontSize) * t.transform.lossyScale.y);
            void Fonts(string scene, Transform root)
            {
                Canvas.ForceUpdateCanvases();
                if (root == null) { log.AppendLine($"  글자 크기 [{scene}] 화면 없음"); return; }
                var texts = root.GetComponentsInChildren<Text>().Where(t => !string.IsNullOrEmpty(t.text)).ToList();
                int low = texts.Count(t => Px(t) < MinPx);
                below += low;
                log.AppendLine($"  글자 크기 [{scene}] {texts.Count}개, {MinPx}px 미만 {low}개");
                foreach (var t in texts) log.AppendLine($"    {(Px(t) < MinPx ? "미만 " : "")}{t.transform.parent.name}/{t.name} {Px(t)}px \"{t.text.Replace("\n", " / ")}\"");
            }
            Button Find(Transform root, string name) => root == null ? null : root.GetComponentsInChildren<Button>().FirstOrDefault(b => b.name == name);
            string Buttons(Transform root) => root == null ? "" : string.Join(", ", root.GetComponentsInChildren<Button>().Select(b => $"{b.name}=\"{b.GetComponentInChildren<Text>()?.text}\"{(b.interactable ? "" : "(꺼짐)")}"));
            void Press(Transform root, string name)
            {
                var b = Find(root, name);
                log.AppendLine($"  누름 {name}{(b == null ? " (버튼 없음)" : b.interactable ? "" : " (꺼짐)")}");
                if (b != null && b.interactable) b.onClick.Invoke();
            }
            string Order() => _visitors == null ? "" : string.Join(" | ", _visitors.Select((v, i) => $"{i + 1}:{Who(v)}:{Name(v.Correct)}"));
            string Point() => $"{_dayIndex}|{_vi}|{_seed}|{_ledger.CorrectCount}|{_ledger.Mistakes}";
            string PointText(string p) { var a = p.Split('|'); return a.Length < 5 ? p : $"{Fmt.DayName(int.Parse(a[0]) + 1)} {int.Parse(a[1]) + 1}번째 방문자 · seed {a[2]} · 정답 {a[3]} 실수 {a[4]}"; }
            string File1() => File.Exists(SlotPath(1)) ? File.ReadAllText(SlotPath(1)) : "";
            string File2() => File.Exists(SlotPath(2)) ? File.ReadAllText(SlotPath(2)) : "";
            IEnumerator EscKey(bool down)
            {
                var kb = Keyboard.current;
                if (kb == null) yield break;
                InputSystem.QueueStateEvent(kb, down ? new UnityEngine.InputSystem.LowLevel.KeyboardState(Key.Escape) : new UnityEngine.InputSystem.LowLevel.KeyboardState());
                yield return null; yield return null;
            }
            // 실제 Esc 키로 ESC 메뉴 열기 (안 먹으면 함수로 열고 기록)
            IEnumerator OpenEsc()
            {
                yield return EscKey(true); yield return EscKey(false);
                if (_pause == null) { log.AppendLine("  Esc 키 입력이 안 먹음 → ESC 메뉴를 함수로 엶"); OpenPause(); }
            }
            // 실제 Esc 키로 ESC 메뉴 닫기 (칸 고르기면 메뉴로 → 한 번 더)
            IEnumerator CloseEsc()
            {
                for (int i = 0; i < 2 && _pause != null; i++) { yield return EscKey(true); yield return EscKey(false); }
                if (_pause != null) { log.AppendLine("  Esc 키 입력이 안 먹음 → ESC 메뉴를 함수로 닫음"); ClosePause(); }
            }
            // 방문자를 정답으로 처리하며 target번째(0부터) 방문자까지 (대사는 넘김). 처리할 때마다 자동 저장됨
            IEnumerator GoTo(int target)
            {
                for (int guard = 0; guard < 3000 && _overlay == null && _vi < target && _vi < _visitors.Count - 1; guard++)
                {
                    if (_talking) { _talkSkip = true; yield return null; continue; }
                    if (!_decided) Decide(V.Correct);
                    Next();
                    yield return null;
                }
            }
            IEnumerator LoadSlotFromEsc(int k)
            {
                yield return OpenEsc();
                Press(_pause, "Load");
                Expect(_pauseSub && Find(_slotRoot, "SlotAuto") != null && Find(_slotRoot, $"Slot{k}") is { interactable: true }, $"ESC 메뉴 불러오기 → 칸 목록 (자동 저장 · 칸 1~3), 칸 {k} 켜짐");
                Press(_slotRoot, $"Slot{k}");
                yield return null;
            }

            yield return null; yield return null;
            log.AppendLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] 실행 {tag} / 화면 {Screen.width}x{Screen.height} / 자동 저장 {_savePath} / 목표 {argDay}일차 칸 1 = {k1}번째 · 칸 2 = {k2}번째 방문자");
            log.AppendLine("  메인 메뉴 버튼: " + Buttons(_overlay));
            Expect(new[] { "NewGame", "Continue", "Load", "Quit" }.All(b => Find(_overlay, b) != null) && _overlay.GetComponentsInChildren<Button>().Length == 4,
                "메인 메뉴 4버튼 (새 게임 · 이어 하기 · 불러오기 · 종료)");

            if (!second)
            {
                Expect(Find(_overlay, "Load") is { interactable: false } && Find(_overlay, "Continue") is { interactable: false }, "저장 없음 → 이어 하기 · 불러오기 꺼짐");
                Fonts("메인 메뉴 (저장 없음)", _overlay);
                yield return Shot("main_menu_no_save");
                Press(_overlay, "NewGame");
                Press(_overlay, $"Day{argDay}");
                Press(_overlay, "Start");
                yield return GoTo(k1 - 1);
                Expect(_overlay == null && _vi == k1 - 1, $"{argDay}일차 {k1}번째 방문자 도착 (지금 {_vi + 1}번째)");
                string order = Order(), p1 = Point();
                log.AppendLine("  방문자 순서: " + order);
                yield return Shot("slot1_point", DropTime + DropStagger * 3 + 0.3f);

                // ESC 메뉴 (4버튼) → 저장 → 칸 고르기 → 칸 1
                yield return OpenEsc();
                log.AppendLine("  ESC 메뉴 버튼: " + Buttons(_pause));
                Expect(_pause != null && Time.timeScale == 0f && new[] { "Save", "Load", "Home", "Quit" }.All(b => Find(_pause, b) != null) && _pause.GetComponentsInChildren<Button>().Length == 4,
                    "Esc → ESC 메뉴 4버튼 (저장 · 불러오기 · 처음으로 · 나가기) · 시간 멈춤");
                Fonts("ESC 메뉴", _pause);
                yield return Shot("esc_menu");
                Press(_pause, "Save");
                log.AppendLine("  저장 칸 고르기 버튼: " + Buttons(_slotRoot));
                Expect(_pauseSub && Find(_slotRoot, "Slot1") != null && Find(_slotRoot, "Slot3") != null && Find(_slotRoot, "SlotAuto") == null, "저장 → 칸 고르기 (칸 1~3, 자동 저장 칸 없음)");
                Fonts("저장 칸 고르기 (빈 칸)", _pause);
                yield return Shot("save_slot_pick");
                if (stay) { File.WriteAllText(logPath, log.ToString()); yield break; }
                Press(_slotRoot, "Slot1");
                var s1 = LoadSlot(1);
                Expect(s1 != null && s1.DayIndex == _dayIndex && s1.InDay && s1.VisitorIndex == k1 - 1 && s1.Seed == _seed, $"칸 1 저장 → {SaveDataText(s1)}");
                log.AppendLine("  저장 문구: " + _slotMsg?.text);
                Fonts("저장 칸 고르기 (칸 1 저장 뒤)", _pause);
                yield return Shot("slot1_saved");
                string f1 = File1();
                var autoBefore = LoadSlot(0);

                // 방문자 처리 → 자동 저장 → 칸 1 그대로
                yield return CloseEsc();
                Expect(_pause == null && Time.timeScale == 1f, "Esc 두 번 → 칸 고르기 → 메뉴 → 닫힘");
                yield return GoTo(k1);
                var auto1 = LoadSlot(0);
                Expect(auto1 != null && auto1.InDay && auto1.VisitorIndex == k1 && auto1.DayIndex == argDay - 1, $"방문자 처리 → 자동 저장 발생 (자동 저장 {SaveDataText(autoBefore)} → {SaveDataText(auto1)})");
                Expect(File1() == f1, "자동 저장 뒤 칸 1 내용 그대로");

                // K2번째 방문자 → 칸 2
                yield return GoTo(k2 - 1);
                Expect(_overlay == null && _vi == k2 - 1, $"{argDay}일차 {k2}번째 방문자 도착 (지금 {_vi + 1}번째)");
                string order2 = Order(), p2 = Point();
                yield return OpenEsc();
                Press(_pause, "Save");
                Press(_slotRoot, "Slot2");
                var s2 = LoadSlot(2);
                Expect(s2 != null && s2.VisitorIndex == k2 - 1 && s2.DayIndex == _dayIndex, $"칸 2 저장 → {SaveDataText(s2)}");
                Expect(File1() == f1, "칸 2 저장 뒤 칸 1 내용 그대로");
                string f2 = File2();
                // 차 있는 칸 1 → 덮어쓰기 확인 → 취소
                Press(_slotRoot, "Slot1");
                Expect(Find(_slotRoot, "Yes") != null && Find(_slotRoot, "No") != null, "차 있는 칸 1 → 덮어쓰기 확인 (덮어쓰기 · 취소)");
                Fonts("덮어쓰기 확인", _pause);
                yield return Shot("overwrite_confirm");
                Press(_slotRoot, "No");
                Expect(File1() == f1 && Find(_slotRoot, "Slot1") != null, "취소 → 칸 1 그대로 · 칸 고르기로 돌아옴");
                Fonts("저장 칸 고르기 (칸 1 · 2 찬 뒤)", _pause);
                yield return Shot("save_slot_pick_filled");
                yield return CloseEsc();

                // 방문자 처리 → 자동 저장 → 칸 1 · 2 그대로
                yield return GoTo(k2);
                var auto2 = LoadSlot(0);
                Expect(auto2 != null && auto2.VisitorIndex == k2, $"방문자 처리 → 자동 저장 발생 ({SaveDataText(auto2)})");
                Expect(File1() == f1 && File2() == f2, "자동 저장 뒤 칸 1 · 칸 2 내용 그대로");
                log.AppendLine("  칸 1 파일: " + f1.Replace("\n", " "));
                log.AppendLine("  칸 2 파일: " + f2.Replace("\n", " "));

                // 게임 중 ESC 메뉴 불러오기 → 칸 1
                yield return OpenEsc();
                Press(_pause, "Load");
                Fonts("불러오기 칸 목록 (게임 중)", _pause);
                yield return Shot("esc_load_list");
                Press(_slotRoot, "Slot1");
                yield return null;
                Expect(_pause == null && _overlay == null && Time.timeScale == 1f, "칸 1 불러오기 → ESC 메뉴 닫힘 · 게임 화면");
                Expect(Point() == p1, $"칸 1 불러오기 → 같은 일차 · 방문자 번호 · 판정 수 (저장 {PointText(p1)} / 지금 {PointText(Point())})");
                Expect(Order() == order, "칸 1 불러오기 → 같은 방문자 순서");
                yield return Shot("after_load_slot1", DropTime + DropStagger * 3 + 0.3f);

                // 칸 2 → 다른 지점
                yield return LoadSlotFromEsc(2);
                Expect(Point() == p2 && Order() == order2, $"칸 2 불러오기 → 칸 2 지점 (저장 {PointText(p2)} / 지금 {PointText(Point())})");
                Expect(p1 != p2, $"칸 1 · 칸 2 서로 다른 지점 ({PointText(p1)} ≠ {PointText(p2)})");
                yield return Shot("after_load_slot2", DropTime + DropStagger * 3 + 0.3f);
                Expect(File1() == f1 && File2() == f2, "불러오기 뒤 칸 1 · 칸 2 내용 그대로");

                // 처음으로 → 메인 메뉴 이어 하기 = 가장 최근 저장 (자동 저장)
                yield return OpenEsc();
                Press(_pause, "Home");
                yield return null;
                int latest = LatestSlot();
                var where = _overlay?.GetComponentsInChildren<Text>().FirstOrDefault(t => t.name == "Where")?.text ?? "";
                log.AppendLine($"  메인 메뉴 이어 하기 글: \"{where.Replace("\n", " / ")}\" / 가장 최근 {SlotName(latest)}");
                Expect(latest == 0 && where.Contains("자동 저장") && Find(_overlay, "Continue") is { interactable: true } && Find(_overlay, "Load") is { interactable: true },
                    "메인 메뉴: 이어 하기 = 가장 최근 (자동 저장) · 불러오기 켜짐");
                Fonts("메인 메뉴 (저장 있음)", _overlay);
                yield return Shot("main_menu_saved");
                Press(_overlay, "Load");
                log.AppendLine("  불러오기 칸 목록: " + Buttons(_slotRoot));
                Expect(Find(_slotRoot, "SlotAuto") is { interactable: true } && Find(_slotRoot, "Slot1") is { interactable: true } && Find(_slotRoot, "Slot2") is { interactable: true } && Find(_slotRoot, "Slot3") is { interactable: false },
                    "메인 메뉴 불러오기 → 칸 목록 (자동 · 칸 1 · 칸 2 켜짐, 빈 칸 3 꺼짐 \"비어 있음\")");
                Fonts("불러오기 칸 목록 (메인 메뉴)", _overlay);
                yield return Shot("main_load_list");
                Press(_slotRoot, "Back");
                Expect(Find(_overlay, "NewGame") != null, "칸 목록 뒤로 → 메인 메뉴");
                Press(_overlay, "Load");
                Press(_slotRoot, "Slot2");
                yield return null;
                Expect(_overlay == null && Point() == p2 && Order() == order2, $"메인 메뉴 불러오기 칸 2 → {PointText(Point())}");

                File.WriteAllText(statePath, $"{p1}\n{order}\n{p2}\n{order2}\n");
                yield return OpenEsc();
                log.AppendLine($"  나가기 누름 → 게임 종료 (다음 실행 2에서 칸 1 · 2 다시 확인) / 실패 {fails}건 / 글자 {MinPx}px 미만 {below}개");
                File.WriteAllText(logPath, log.ToString());
                Press(_pause, "Quit");
                yield break;
            }

            // ── 실행 2: 다시 켬 → 메인 메뉴 불러오기 → 칸 1 · 칸 2 ──
            string[] prev = File.Exists(statePath) ? File.ReadAllLines(statePath) : Array.Empty<string>();
            Expect(prev.Length >= 4, "slotcheck_state.txt 있음 (실행 1을 같은 폴더로 먼저)");
            Fonts("메인 메뉴 (다시 켬)", _overlay);
            yield return Shot("restart_main_menu");
            Press(_overlay, "Load");
            Fonts("불러오기 칸 목록 (다시 켬)", _overlay);
            yield return Shot("restart_load_list");
            Press(_slotRoot, "Slot1");
            yield return null;
            if (prev.Length >= 4)
                Expect(Point() == prev[0] && Order() == prev[1], $"다시 켬 → 칸 1 불러오기 → 같은 지점 (저장 {PointText(prev[0])} / 지금 {PointText(Point())}) · 같은 순서");
            yield return Shot("restart_slot1", DropTime + DropStagger * 3 + 0.3f);
            yield return LoadSlotFromEsc(2);
            if (prev.Length >= 4)
                Expect(Point() == prev[2] && Order() == prev[3], $"칸 2 불러오기 → 같은 지점 (저장 {PointText(prev[2])} / 지금 {PointText(Point())}) · 같은 순서");
            yield return Shot("restart_slot2", DropTime + DropStagger * 3 + 0.3f);
            // 차 있는 칸 1에 칸 2 지점을 덮어쓰기 (확인 → 덮어쓰기)
            yield return OpenEsc();
            Press(_pause, "Save");
            Press(_slotRoot, "Slot1");
            Press(_slotRoot, "Yes");
            var over = LoadSlot(1);
            Expect(prev.Length >= 4 && over != null && over.VisitorIndex.ToString() == prev[2].Split('|')[1] && _slotMsg != null && _slotMsg.text.StartsWith("칸 1에 저장됨"),
                $"칸 1 덮어쓰기 확인 → 덮어쓰기 → 칸 1 = {SaveDataText(over)}");
            yield return Shot("restart_overwrite_slot1");
            Press(_slotRoot, "Back");
            Press(_pause, "Home");
            yield return null;
            log.AppendLine($"  메인 메뉴 종료 누름 / 실패 {fails}건 / 글자 {MinPx}px 미만 {below}개");
            File.AppendAllText(logPath, log.ToString());
            Press(_overlay, "Quit");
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
