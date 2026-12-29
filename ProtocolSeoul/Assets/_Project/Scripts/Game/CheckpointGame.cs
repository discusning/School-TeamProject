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
    //   좌측: NPC 영역 (C211: 벽시계 · 인물 창 · 첫마디 · 테이블 위 소품 상자 · 대화 로그 [Tab]. 자리 값은 NpcLayout.cs)
    //   우측 상단: 서류 검토 영역 (작은 서류가 위에서 내려옴 → 클릭하면 확대)
    //             그날 규칙에 없는 서류(예: 검역 소견서)는 칸 자체를 보이지 않음 (3차 회의 261117)
    //             방문자가 안 낸 서류도 칸이 없음 — 그 서류가 없는 것으로 처리 (2026-11-23)
    //   우측 하단: 단말기 (주민등록 DB · 규칙 및 매뉴얼)
    //   우측: 판정 버튼 (통과 · 거부 · 제거 · 신고[5일차부터 보임])
    // 기획에 있으나 로직이 없는 기능은 자리만 두고 "준비 중"으로 표시.
    // 흐름: 하루 시작 → 방문자 → (검사 모드로 서류 칸 ↔ DB 칸 비교) → 통과/거부 → 맞음·틀림 → 다음 → 하루 정산 → 다음 날
    // 판정 기준은 Core/Rules.cs 한 곳. 이 파일은 보여 주고 입력만 받는다.
    public partial class CheckpointGame : MonoBehaviour
    {
        // Art: 항목 칸 그림 3상태 (0 기본 · 1 선택됨 노랑 · 2 불일치 빨강). 없으면 색으로 표시.
        // Tints: 3상태 색을 따로 쓰는 칸 (대화 로그 말풍선 — 흰 글자가 읽히도록 어두운 색)
        // Frame·FrameArt: 칸 위에 얹는 틀 그림 3상태 (초상 칸 틀 05번 · 사진 칸 24번, C123). 있으면 칸 색은 칠하지 않고 틀만 바꿈
        // Glow (C211): 인물 창 틀 그림이 1상태라 선택됨·불일치는 틀 뒤 테두리 색 띠로 (기본은 숨김)
        class FieldCell { public Source Src; public Field Field; public Image Bg; public Color Normal; public Sprite[] Art; public Color[] Tints; public Image Frame; public Sprite[] FrameArt; public Image Glow; }

        static readonly Color BadColor = new(1f, 0.55f, 0.45f);
        static readonly Color[] LogTints = { new(0f, 0f, 0f, 0.55f), new(0.5f, 0.4f, 0.05f, 0.9f), new(0.6f, 0.12f, 0.1f, 0.9f) };

        static void Paint(FieldCell c, int state)
        {
            if (c?.Bg == null) return;
            if (c.Glow != null)
            {
                c.Glow.gameObject.SetActive(state != 0);
                c.Glow.color = state == 1 ? Ui.Pick : BadColor;
                if (c.Frame != null) c.Frame.color = state == 0 ? Color.white : state == 1 ? new Color(1f, 0.92f, 0.6f) : new Color(1f, 0.7f, 0.65f);
                return;
            }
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
        int? _fixedSeed; // -seed 인자 (있으면 새 게임도 늘 이 seed)
        // C250: 새 게임 · 엔딩 뒤 "처음부터 다시" → 방문자를 새로 뽑음. 이어 하기 · 불러오기는 저장된 seed (LoadGame)
        void NewGameSeed() => _seed = _fixedSeed ?? VisitorGenerator.NewSeed(_seed);

        bool _inspect, _decided;
        FieldCell _pickA;
        readonly List<FieldCell> _cells = new();
        FieldCell _boothCell;
        FieldCell _todayCell; // C235 위쪽 날짜 칸 (오늘 날짜)
        IEnumerable<FieldCell> AllCells => _cells.Append(_boothCell).Append(_todayCell); // 검사 모드 칸 전체 (서류 · DB · 로그 + 부스 초상 + 날짜 칸)
        int _tab, _termTab;

        Text _header, _counter, _rule, _speech, _inspectLine, _inspectBtnText, _verdictText, _verdictWhy;
        Button _inspectBtn;
        InspectLineArt _lineArt;
        void LineKind(int k) { if (_lineArt != null) _lineArt.Set(k); }
        Sprite[] _inspectArtOff, _inspectArtOn;
        Sprite _bandOk, _bandBad, _boothBg;
        Text _who;
        GameObject _bubble;
        Button _logBook; // 테이블 위 대화 로그 책

        // 판정 결과 띠를 띄우면 그 자리의 첫마디 칸은 숨김 (그림 띠일 때만. 첫마디는 대화 로그에 남음)
        void SetBand(bool on)
        {
            _verdictBand.gameObject.SetActive(on);
            if (_bandOk == null) return;
            _bubble.SetActive(!on && !_speechGone); // C235: 시간이 지나 사라진 첫마디는 띠를 내려도 다시 안 뜸
            _who.gameObject.SetActive(!on);
            RefreshSpeechMarks();
        }

        RectTransform _boothFace, _docContent, _termContent;
        Image _verdictBand, _whyPlate;

        // 대화 로그 (3차 회의 261117: 질문 선택창 대신, 왼쪽 화면을 검정 불투명으로 덮고 흰 글씨)
        RectTransform _logPanel, _logContent;
        ScrollRect _logScroll;
        bool LogOpen => _logPanel != null && _logPanel.gameObject.activeSelf;
        Button _passBtn, _denyBtn, _killBtn, _reportBtn, _nextBtn;
        const int ReportFromDay = 5; // 신고 버튼이 보이기 시작하는 날
        readonly List<Button> _termTabs = new();
        // 서류 종류 (작은 서류 칸 순서). 그날 규칙에 있는 서류만 칸이 생김
        enum Doc { Pass, Cert, Permit, Detail, Deep }
        readonly List<Doc> _docKinds = new();
        static string DocName(Doc d) => d switch { Doc.Pass => "임시 통행증", Doc.Cert => "검역 소견서", Doc.Detail => "정밀 검역 소견서", Doc.Deep => "심층 검역 소견서", _ => "입성 사유서" };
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
        // C262 (12/25 사용자): 대사는 시간이 지나도 안 넘어감. 대화창 클릭 · Space를 누를 때마다 한 줄 (CheckpointGame.StoryDim.cs). 아래 시간은 확인 실행 자동 진행(_autoTalk)만 씀
        bool _talking, _leaving, _talkSkip;
        Coroutine _talkCo;
        const float TalkPerChar = 0.07f, TalkMin = 1.6f, TalkMax = 7f, LeaveDelay = 1.2f;
        static bool IsStory(Visitor v) => v.Story != null;
        static bool TalkOnly(Visitor v) => v.Story == "kang" || v.Story == VisitorGenerator.KangThanks || Week2Story.TalkOnly(v.Story);
        static bool IsWeek2(Visitor v) => Week2Story.Is(v.Story);
        const string TalkLockHint = "대화창 클릭 또는 Space: 다음 대사";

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

        // C235 (12/22 사용자): 검문소 일반 방문자의 첫마디 말풍선은 대사 길이에 맞춘 몇 초 뒤 사라짐 (대화 로그에는 남음).
        //   걸어 들어오는 동안은 세지 않음. 스토리 장면 대사(StoryTalk, 클릭 진행)는 그대로. 설정 창 말풍선 속도(TalkScale)를 따름
        const float SpeechPerChar = 0.08f, SpeechMin = 2f, SpeechMax = 5f; // C255 (12/24 사용자 "사라지는 게 조금 길음"): 0.12초 · 3~8초 → 0.08초 · 2~5초 (가정값)
        Coroutine _speechCo;
        bool _speechGone;
        public static float SpeechHold(string line) => Mathf.Clamp((line ?? "").Length * SpeechPerChar, SpeechMin, SpeechMax) * GameSettings.TalkScale;

        IEnumerator HideSpeechLater(string line)
        {
            while (_entering) yield return null;
            float wait = SpeechHold(line);
            for (float t = 0f; t < wait; t += Time.deltaTime) yield return null;
            _speechCo = null;
            if (_speech.text != line || _talking) yield break;
            _speechGone = true;
            _bubble.SetActive(false);
            RefreshSpeechMarks(); // C259: 고른 채 말풍선이 사라지면 강조가 대화 로그로 옮겨 감
        }

        void StopSpeechTimer()
        {
            if (_speechCo != null) StopCoroutine(_speechCo);
            _speechCo = null;
            _speechGone = false;
        }

        void StopTalk()
        {
            StopThermo(); // C260: 방문자 바뀜 · 메뉴 · 불러오기에 온도계가 남지 않게
            if (_talkCo != null) StopCoroutine(_talkCo);
            _talkCo = null;
            StopLeave();
            _leaving = _talkSkip = false;
            EndLineWait();
            SetDim(false); // C262: 방문자 바뀜 · 메뉴 · 불러오기에 어두운 채로 남지 않게 (다음도 스토리 인물이면 같은 프레임에 ShowVisitor가 다시 켬)
            HideChoices();
            SetTalking(false);
        }

        // ───── 2주차 스토리 선택지 (C147) ─────
        void ShowChoices(string[] choices)
        {
            HideChoices();
            _choicePick = -1;
            _choiceAt = Time.unscaledTime;
            int n = choices.Length;
            const float h = NpcLayout.ChoiceH, gap = NpcLayout.ChoiceGap, y0 = NpcLayout.ChoiceBottom, title = NpcLayout.ChoiceTitle; // C269 자리 값
            float y1 = y0 + NpcLayout.ChoicePad + n * (h + gap) - gap + title;
            var panel = Ui.Box(_npc, "Choices", 0.04f, y0, 0.96f, y1, new Color(0f, 0f, 0f, 0.8f));
            _choicePanel = panel.gameObject;
            float th = title / (y1 - y0);
            Ui.Label(panel.transform, "Title", 0.03f, 1f - th, 0.97f, 1f, "선택", 22, Ui.Pick, TextAnchor.MiddleCenter);
            for (int i = 0; i < n; i++)
            {
                int k = i;
                float top = 1f - (title + i * (h + gap)) / (y1 - y0), bottom = top - h / (y1 - y0);
                var b = Ui.Button(panel.transform, $"Choice{i + 1}", 0.04f, bottom, 0.96f, top, $"{i + 1}) {choices[i]}", new Color(0.25f, 0.35f, 0.55f), Color.white, 26, () => { if (_choicePick < 0 && (_autoTalk || Time.unscaledTime - _choiceAt >= ChoiceGuard)) { _choicePick = k; Play(_tick); } });
                Ui.Shrink(b.GetComponentInChildren<Text>(), 14);
            }
            _choicePanel.transform.SetSiblingIndex(_logPanel.GetSiblingIndex()); // C269: 펼친 대화 로그 바로 아래 (맨 위면 로그 마지막 말을 덮음)
        }

        void HideChoices()
        {
            if (_choicePanel != null) Destroy(_choicePanel);
            _choicePanel = null;
        }

        // 잠긴 동안 누르면 안내 줄에 이유를 띄움
        bool TalkBlocked()
        {
            if (Measuring) return true; // C260: 온도계로 재는 동안 (안내 글 없음)
            if (!_talking) return false;
            if (_talkWaiting) ShowTalkHint(); // C262: 선택지 · 나가는 중에는 안내 없음
            return true;
        }

        IEnumerator StoryTalk(List<(bool player, string text)> lines)
        {
            SetTalking(true);
            string who = V.Pass.Name; // C226 (받은 QA 261222 버그 5): 통행증을 안 낸 인물도 이름 (전에는 "방문자")
            _speech.text = "";
            IEnumerator Say(List<(bool player, string text)> say)
            {
                foreach (var (player, text) in say)
                {
                    // "(" 로 시작하는 줄은 장면 설명 (2주차 스토리, C147)
                    AddBubble(player, player ? "플레이어" : text.StartsWith("(") ? "(장면)" : who, text);
                    // C262: 플레이어 말도 대화창에 (전에는 대화 로그에만 → 눌러도 화면이 안 바뀜). 누구 말인지는 이름표에
                    _speech.text = text;
                    SetSpeaker(player ? "플레이어" : text.StartsWith("(") ? "(장면)" : who);
                    yield return WaitLine(text);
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
                yield return new WaitForSeconds(_autoTalk ? LeaveDelay : PressLeaveDelay);
                SetDim(NextIsStory && !_suicidePending); // C262: 나갈 때 밝아짐. 바로 다음도 스토리 인물이면 어두운 채로
                if (_walkOn) { StopWalk(); yield return ExitWalk(false); } // 대사만 하는 인물도 검정이 되며 왼쪽으로 나감 (C120)
                _talkCo = null;
                _leaving = false;
                SetTalking(false);
                // C188 (4차 회의 261201 버그 4): 나간 뒤 바로 다음 방문자를 들이지 않고 "다음 방문자" 버튼을 띄움 (전에는 버튼 없이 다음 방문자가 들어옴)
                ReadyNext();
                yield break;
            }
            while (_entering) yield return null; // C229: 대사를 넘겨도 걸어 들어오는 동안은 판정 잠금
            _talkCo = null;
            SetTalking(false);
            SetDim(false); // C262: 판정할 차례
            _talkEndAt = Time.unscaledTime;
            _inspectLine.text = "";
            // 스토리 인물은 올바르게 들어온 사람인지만 판단: 통과 · 거부 (제거 · 신고는 누를 수 없음)
            _passBtn.interactable = _denyBtn.interactable = true;
        }
        static string Who(Visitor v) => v.Pass.Name; // C226 (받은 QA 261222): 통행증 없는 방문자도 이름 (전에는 "(통행증 없음)" 괄호 글. 이유 칸에 "임시통행증이 없음"이 나옴)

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

        // C229 (받은 QA 261213 김도경 7): 걸어 들어오는 동안(얼굴 · 첫 대사 전) 판정 버튼이 눌려 바로 처분됨 →
        //   입장 움직임이 끝날 때까지 판정 잠금 (_entering). 끝나면 일반 방문자는 판정 버튼 켬, 스토리 인물은 대사 잠금(SetTalking)이 이어서 막음.
        //   -noenterlock 으로 켜면 수정 전처럼 잠그지 않음 (확인 실행 비교용)
        bool _entering;
        bool _enterLock = true; // Start에서 -noenterlock 이면 false

        void StopWalk()
        {
            if (_walkCo != null) StopCoroutine(_walkCo);
            _walkCo = null;
            _entering = false;
        }

        void StartEnter()
        {
            StopWalk();
            if (!_walkOn || FaceView.LastTop == null) return;
            FaceView.LastTopImage.color = VisitorWalk.EnterColor(0f);
            FaceView.LastTop.anchoredPosition = new Vector2(BoothWalk, 0f);
            _entering = _enterLock;
            _walkCo = StartCoroutine(EnterThenUnlock());
        }

        IEnumerator EnterThenUnlock()
        {
            yield return VisitorWalk.Enter(FaceView.LastTop, FaceView.LastTopImage, BoothWalk);
            _walkCo = null;
            if (!_entering) yield break;
            _entering = false;
            if (_vi < _visitors.Count && !IsStory(V) && !_decided && _overlay == null) SetVerdictButtons(true);
        }

        IEnumerator ExitWalk(bool kill) => VisitorWalk.Exit(FaceView.LastTop, FaceView.LastTopImage, BoothWalk, kill, () => Play(_gunshot));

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
        // C212: 범죄 DB 탭이 있는 날 = 범죄 이력 거부가 켜진 4일차~ (주민등록 DB에 범죄 이력 칸이 없어짐, 사용자 12/20). 처분 결과 · 폭력 사살 줄은 9일차~ (Day.HasCrimeDb) 그대로
        bool CrimeTabDay => Day.HasCrimeDb || Day.Has(ErrorKind.CriminalRecord);

        void Awake()
        {
            Ui.Font = Ui.LoadFont(); // C234: 글꼴 지정은 Ui.FontPath 한 곳
            _days = Resources.LoadAll<DayConfig>("Days").OrderBy(d => d.Day).ToList();
            if (_days.Count == 0) _days = DayConfig.Defaults();
            _db = ResidentDatabase.Generate(seed: 2050);
            _fixedSeed = int.TryParse(ArgStr("-seed"), out int argSeed) ? argSeed : null;
            _seed = _fixedSeed ?? Environment.TickCount & 0xffff;
            // C214: ESC 설정 창 값 (음량 · 말풍선 속도 · 화면 모드 · 해상도)을 불러와 씀. 확인 실행은 -settingskey로 다른 키
            GameSettings.Prefix = SettingsCheckKey() ?? ArgStr("-settingskey") ?? (ArgStr("-c252check") != null ? "c252check." : ArgStr("-c255check") != null ? "c255check." : ArgStr("-c258check") != null ? "c258check." : "settings.");
            GameSettings.Load();
            // C229 (2026-12-22 사용자): 테스트 게임은 소리 끔. -mute 또는 확인 실행 인자(-...check)면 전체 소리 0.
            //   C246: -settingscheck도 소리 끔 (음량 숫자만 실제 값). 설정 창 음량 저장값은 그대로 (끄는 곳은 GameSettings.ApplyAudio)
            GameSettings.Mute = HasArg("-mute") || Environment.GetCommandLineArgs().Any(a => a.StartsWith("-") && a.EndsWith("check"));
            GameSettings.MuteKeepsVolume = HasArg("-settingscheck");
            // 화면: 설정 창의 화면 모드 · 해상도로 시작 (기본 = 모니터 크기 전체 화면, 예전 시연용 시작과 같음).
            // 자동 스크린샷(-shots)이나 -window 로 켜면 명령줄 크기를 그대로 쓴다 (설정 창에서 바꿔도 값만 저장)
            _screenLocked = ArgStr("-shots") != null || HasArg("-window");
            if (!_screenLocked) GameSettings.ApplyScreen();
            BuildAudio();
            BuildUi();
        }

        // 확인 실행 목록 (C218: Start 안 4곳에 따로 적던 목록을 한 표로 모음). 명령줄 "-이름 <폴더>"로 켬. 둘 이상 주면 위에 있는 것만 실행
        //   Mode: 0 예전 확인 실행 (일차 선택 화면부터, 움직임 없음) · 1 메인 메뉴부터 (ESC 메뉴 켬) · 2 실제 게임처럼 입장 · 퇴장 움직임 켬 (메인 메뉴부터)
        //   Save: 이 확인 실행은 <폴더>/save.json에 저장 (-savefile이 없을 때. 나머지 확인 실행은 저장하지 않음, C095)
        (string Arg, Func<string, IEnumerator> Run, int Mode, bool Save)[] CheckRuns() => new (string, Func<string, IEnumerator>, int, bool)[]
        {
            ("-shots", ShotRun, 0, false),               // 자동 스크린샷 (1일차 안내 화면부터)
            ("-savecheck", SaveCheckRun, 0, true),       // 세이브 확인 (-savefile <경로>)
            ("-daycheck", DayCheckRun, 0, false),        // 일차 선택 확인
            ("-keycheck", KeyCheckRun, 0, false),        // 다음 방문자 단축키 확인
            ("-dragcheck", DragCheckRun, 0, false),      // 서류 끌어 옮기기 확인
            ("-uicheck", UiCheckRun, 0, false),          // C123 받은 UI 그림 확인
            ("-lockcheck", LockCheckRun, 0, false),      // C125 제거·신고 잠김 확인
            ("-artcheck", ArtCheckRun, 0, false),        // C128 받은 그림 그대로 적용 확인
            ("-walkcheck", WalkCheckRun, 2, false),      // C120 입장·퇴장 실루엣 확인
            ("-portraitcheck", PortraitCheckRun, 0, false), // C135 초상 30장 게임 화면 확인
            ("-week2check", Week2CheckRun, 0, false),    // C146 2주차(6~10일차) 검사 시스템 확인. -day N -visitor K (-kind 오류) 로 한 장면만
            ("-storycheck", StoryCheckRun, 0, true),     // C147 2주차 스토리 이벤트 확인. -day N (-han6 trade|refuse -kim7 1~3 -park8 hide|nohide -pick K -stay) 로 한 장면만
            ("-storydbcheck", StoryDbCheckRun, 0, false), // C151 스토리 인물 DB 칸 · 예약 초상 확인. -day N (-story 이름) 으로 한 장면만, -seeds K 로 뽑기 seed 수
            ("-dbtabcheck", DbTabCheckRun, 0, false),    // C161 DB 칸 3상태 · C165 서류 직접 펼침·떨어짐 가림·범죄 DB 확인. -day N -visitor K (-kind 오류) 로 한 장면만, -alldays 1~10일차
            ("-leavecheck", LeaveCheckRun, 2, false),    // C169 스토리 장면 마지막 대사 → 인물 나감 프레임 · 소리 기록. -scene 이름 (-stay) 으로 한 장면만
            ("-datecheck", DateCheckRun, 0, false),      // C175 검사 모드 날짜 칸 대조 · 서류끼리 대조. -day N -visitor K (-stay) 로 한 장면만
            ("-birthcheck", BirthCheckRun, 0, false),    // C177 방문자 출생년 (C207: 1950~2037 · 13~100세, 아이 초상 안 씀) · 노인 초상 · 사살 글자. -day N -visitor K (-age kid|old -portrait P -stay) 로 한 장면만
            ("-certcheck", CertCheckRun, 0, false),      // C178 검역 소견서 판정 기준 (경계값 표 · 1주차 서류 확인 · 간이 검사 · 온도계 1회). -day N -visitor K (-kind 오류 -temp -pulse -sys -body -thermo 횟수 -certstage 0~2 -stay) 로 한 장면만
            ("-menucheck", MenuCheckRun, 1, true),       // C187 메인 메뉴 · ESC 메뉴(저장 · 처음으로 · 나가기) · 저장 → 종료 → 이어 하기. -day N -visitor K (-stay) 로 그 장면에서 저장
            ("-judgecheck", JudgeCheckRun, 0, false),    // C188 4차 회의 버그 확인 (오판 처리 · 9일차 범죄 이력 · 10일차 정밀 없음 · 도장 이미지). -day N -visitor K (-stay) 로 한 장면만
            ("-rulecheck", RuleCheckRun, 0, false),      // C189 4차 회의 판정 규칙 3개 (검역 소견서 검사일 오늘 · DB 미등록 사살 · 방문자당 불일치 1항목). -day N -visitor K (-seeds S -stay) 로 한 장면만
            ("-contrastcheck", ContrastCheckRun, 0, false), // C190 대조 상호작용 (매뉴얼 항목 → 테이블 → 로그 "~가 없다" · "~가 다르다"). -day N -visitor K (-kind 오류 -seeds S -stay) 로 한 장면만
            ("-screencheck", ScreenCheckRun, 0, true),   // C191 4차 회의 화면 표시 5건 (방문자 수 칸 · 사진 가운데 · "N주차 N일" · 스토리 대사 중 버튼 비활성 · 실루엣 반전). -day N -visitor K (-stay) 로 한 장면만
            ("-slotcheck", SlotCheckRun, 1, true),       // C196 저장 칸 여러 개 · 불러오기 (메인 메뉴 · ESC 메뉴). -day N -visitor K -visitor2 K2 (-stay) 로 그 장면에서 저장
            ("-splitcheck", SplitCheckRun, 0, false),    // C207 윤신재 확정 초안 일차 분배 · 매뉴얼 6-3 문구 · 입성 사유 6-2. -day N -visitor K (-reason 0~5 -stay) 로 한 장면만
            ("-tablecheck", TableCheckRun, 0, false),    // C211 12/20 UI 재배치 (인물 창 · 테이블 · 소품 상자 · 로그 아이콘 · 탭 순서 · 시계). -day N -visitor K (-stay) 로 한 장면만
            ("-manualcheck", ManualCheckRun, 0, false),  // C213 규칙 · 매뉴얼 3칸 표 · 괄호 0 · 잠금 줄 글자 0 · 추가 규칙 강조. -day N (-stay) 로 한 일차만
            ("-settingscheck", SettingsCheckRun, 1, false), // C214 ESC 설정 창 (음량 3종 · 말풍선 속도 · 화면 모드 · 해상도 · 껐다 켜도 유지 · Esc 순서 · 시간 멈춤). -day N -visitor K (-stay) 로 그 장면에서
            ("-qafixcheck", QaFixCheckRun, 0, false),     // C226 받은 QA 261222 바로 수정 (사유서 이름 줄 · 강00 대사 · 로그 이름 · 하루 시작 문구 · 새 게임 비움 · 소품 상자 · 소견서 · 괄호). -day N -visitor K (-stay) 로 한 일차만
            ("-qa261213check", Qa261213CheckRun, 2, false), // C229 받은 QA 261213 김도경 (입장 중 판정 잠금 · 바로 들어온 날 하루 시작 창 규칙 전체 · 창 크기). -scene enter|intro|window -day N -visitor K (-noenterlock 수정 전 비교 · -stay)
            ("-c235check", C235CheckRun, 0, false),      // C235 사용자 플레이 지적 7건 (날짜 칸 대조 · "클릭" 글 0 · 첫마디 사라짐 · 입성 사유서 크기 · 펼쳐도 탁자 서류 유지 · 부가 설명 삭제 · 매뉴얼 갈색 칸 0). -scene date|hint|speech|permit|keep|text|manual -day N -visitor K (-stay)
            ("-c239check", C239CheckRun, 0, false),      // C239 DB 검사 모드 탁자 전체 대상 · 온도계 재검 대상 방문자 · 통행증 도장 줄 바뀜. -scene db|temp|stamp -day N -visitor K (-seeds S -stay)
            ("-c250check", C250CheckRun, 0, false),      // C250 통행증 없음 DB 글 · 목 김 외부인 얼굴 · 엔딩 메모 0 · 새 게임 seed. -scene db|face|ending|seed -day N -visitor K (-seed S)
            ("-c252check", C252CheckRun, 2, false),      // C252 도장 · 오답 띠 줄바꿈, 실제 키 · 마우스 조작 (Tab · Space · F11 · ◀▶ · Enter · Esc · 말풍선 속도 · 매뉴얼 줄 · 미등록 거부). -scene 이름 -day N -visitor K
            ("-c255check", C255CheckRun, 2, false),      // C255 동환 QA 12/24 9건 (첫마디 시간 · 매뉴얼 누름과 검사 모드 · 소견서 단계 글자 · 도구 테두리 · 끄는 그림 · 자물쇠 줄 · 범죄 DB · 오늘의 규칙). -scene speech|inspect|cert|box|drag|manual|crime -day N -visitor K
            ("-c258check", C258CheckRun, 2, false),      // C258 서류 올림 노란 테두리 · 소견서 단계 색 · 범죄 DB 항목 칸. -scene doc|stage|crime -day N -visitor K
            ("-c259check", C259CheckRun, 2, false),      // C259 매뉴얼 "폭력적인 행동" 줄 → 방문자의 말 강조 · 대조. -day N -visitor K
            ("-c260check", C260CheckRun, 2, false),      // C260 온도계 재는 움직임 (상자 닫힘 · 이마 옆 · 결과 3색 · 못 씀 · 끊김). -scene motion|blocked|break|faces -day N -visitor K
            ("-c262check", C262CheckRun, 2, true),       // C262 스토리 대사 클릭 · Space 진행, 작업창 어둡게. -scene people|chain|state|levels -day N -visitor K (-pick 1~3)
            ("-c264check", C264CheckRun, 0, false),      // C264 날짜 (주말 이틀 건너뜀). -scene days|save -day N -visitor K (-oldsave <저장 파일;...>)
            ("-c276check", C276CheckRun, 0, false),      // C276 3주차 (11~15일차): 저장한 10일차 → 11일차 → 15일차 정산 = 끝. -oldsave <저장 파일;...> -to N (서류 판정 표는 -judgecheck -day 11~15)
            ("-c277check", C277CheckRun, 0, true),       // C277 임시통행증 AI 검사 버튼 (12일차~). -scene days|kinds|overlap|save -day N -visitor K -kind 오류 (-day · -visitor를 주면 한 장면만)
            ("-c280check", C280CheckRun, 0, false),      // C280 뒤에 줄 선 실루엣 · 창 안 바닥 · DB 결과 없음 통일 · 초상 띠. -scene queue|dbnone|glow -day N -visitor K (-kind 오류)
            ("-c293check", C293CheckRun, 0, false),      // C293 난동 대사 6유형 × 원문 줄 (대화창 글자 · 목적지 대조 · 처분). -day N -visitor K (-type 1~6)
            ("-fontcheck", FontCheckRun, 1, false),     // C234 게임 글꼴 Neo둥근모 (화면마다 글자 크기 · 칸 넘침 · 잘림 · 글꼴). -scene menu|intro|desk|docs|term|settle -day N -visitor K (-stay)
        };

        void Start()
        {
            // 저장 파일: 기본 persistentDataPath/save.json, -savefile <경로>로 바꿈. 확인 실행은 기본 save.json을 쓰지 않음 (C095, 위 표 Save 칸)
            var runs = CheckRuns().Select(c => (c.Arg, c.Run, c.Mode, c.Save, Dir: ArgStr(c.Arg))).Where(c => c.Dir != null).ToList();
            bool oldCheck = runs.Any(c => c.Mode != 2);
            // 메인 메뉴 · ESC 메뉴 (4차 회의 261201 안건 5, C187): 실제 플레이와 Mode 1 · 2 확인 실행만. 예전 확인 실행은 일차 선택 화면부터 그대로
            bool mainMenu = !oldCheck || runs.Any(c => c.Mode == 1);
            _escMenuOn = mainMenu;
            _walkOn = !oldCheck; // 예전 확인 실행은 움직임 없이 (초상이 늘 제자리에 보이는 기준)
            _enterLock = !HasArg("-noenterlock"); // C229
            bool checkRun = runs.Count > 0;
            _autoChoice = checkRun && ArgStr("-storycheck") == null && ArgStr("-leavecheck") == null; // 다른 확인 실행은 2주차 선택지를 첫 번째로 자동 선택
            _autoTalk = checkRun && ArgStr("-c262check") == null; // C262: 확인 실행은 대사를 시간으로도 넘김 (사용자 플레이는 클릭 · Space만)
            if (ArgStr("-c262check") != null) _autoChoice = false;
            var saveRun = runs.FirstOrDefault(c => c.Save);
            _savePath = ArgStr("-savefile") ?? (!checkRun ? SaveData.DefaultPath : saveRun.Dir != null ? Path.Combine(saveRun.Dir, "save.json") : null);
            if (checkRun) Application.runInBackground = true; // 창이 앞에 없어도 확인 실행이 멈추지 않게
            // 시작 화면 (4차 회의 261124 A2·안건 4): 일차를 골라 그 일차부터 시작. 저장 파일이 있으면 이어 하기도 같이
            // 자동 촬영(-shots)은 지금처럼 1일차 안내 화면부터
            if (ArgStr("-shots") != null) ShowDayIntro();
            else if (mainMenu) ShowMainMenu();
            else ShowStartScreen();
            if (checkRun) StartCoroutine(runs[0].Run(runs[0].Dir));
        }

        static string ArgStr(string key)
        {
            var a = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(a, key);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
        }

        static int ArgInt(string key, int def) => int.TryParse(ArgStr(key), out int v) ? v : def;
        static bool HasArg(string key) => Array.IndexOf(Environment.GetCommandLineArgs(), key) >= 0; // 값 없는 켜기 인자 (-stay · -window 등)

        // ───────────── 하루 진행 ─────────────

        // C229 (받은 QA 261213 김도경 6): 일차 선택 · 불러오기로 바로 들어온 날은 하루 시작 창 "N일차와 같음" 줄을 그 일차 안내 전체로 펼침
        //   (전날 창을 본 적이 없음). 정산 뒤 "다음 날"로 이어진 날은 지금처럼 원문 그대로
        bool _introDirect;
        bool FullIntro => _introDirect && Day.RefersEarlier;

        // 펼친 안내 글: 줄이 많아 (2주차 5일 21줄) 안내 글 칸 안에서 휠 · 막대로 내려 봄. 글자 26px 고정 (20px 기준 이상). 그날 새 줄이 맨 위
        void BriefScroll(Transform parent, float x0, float y0, float x1, float y1, string text)
        {
            var view = Ui.Box(parent, "BriefView", x0, y0, x1, y1, new Color(0f, 0f, 0f, 0f)); // 투명 칸 = 휠 받는 자리
            view.gameObject.AddComponent<RectMask2D>();
            var content = Ui.Rect(view.transform, "Content", 0, 1, 1, 1);
            content.pivot = new Vector2(0.5f, 1f);
            var vlg = content.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.childControlWidth = vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            vlg.padding = new RectOffset(8, 26, 4, 4); // 오른쪽 = 스크롤 막대 자리
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var t = Ui.Label(content, "Brief", 0, 0, 1, 1, text, 26, Ui.Ink, TextAnchor.UpperCenter);
            t.lineSpacing = Ui.Spacing(0.9f);
            LayoutRebuilder.ForceRebuildLayoutImmediate(content);
            var sr = view.gameObject.AddComponent<ScrollRect>();
            sr.horizontal = false;
            sr.viewport = view.rectTransform;
            sr.content = content;
            sr.movementType = ScrollRect.MovementType.Clamped;
            sr.scrollSensitivity = 30;
            var track = Ui.Box(view.transform, "BriefBar", 0.985f, 0f, 1f, 1f, new Color(Ui.Ink.r, Ui.Ink.g, Ui.Ink.b, 0.18f));
            var handle = Ui.Box(Ui.Rect(track.transform, "Area", 0, 0, 1, 1), "Handle", 0, 0, 1, 1, new Color(Ui.Ink.r, Ui.Ink.g, Ui.Ink.b, 0.7f));
            var bar = track.gameObject.AddComponent<Scrollbar>();
            bar.handleRect = handle.rectTransform;
            bar.targetGraphic = handle;
            bar.direction = Scrollbar.Direction.BottomToTop;
            sr.verticalScrollbar = bar;
            sr.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            sr.verticalNormalizedPosition = 1f;
        }

        void ShowDayIntro()
        {
            var o = OpenOverlay();
            // 왼쪽 위 날짜도 안내 화면부터 그날로 (전에는 근무 시작 전까지 전날 날짜가 남음, C060)
            _header.text = Day.DayLabel;
            _rule.text = Day.RuleLine;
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
                if (FullIntro) BriefScroll(fit, (230f - cx) / cw, 1f - 478f / H, (1442f - cx) / cw, 1f - 248f / H, DayConfig.FullBriefingText(_days, _dayIndex));
                else Put("Brief", 230, 248, 1442, 478, Day.BriefingText, 32, Ui.Ink, TextAnchor.MiddleCenter, 16).lineSpacing = Ui.Spacing(longBrief ? 0.75f : 0.85f);
                Put("Rule", 365, 540, 1400, 630, Day.RuleLine, 30, Ui.Ink, TextAnchor.MiddleLeft, 16);
                var start = Ui.Button(fit, "Start", (405f - cx) / cw, 1f - 850f / H, (1265f - cx) / cw, 1f - 717f / H, "근무 시작", new Color(1f, 1f, 1f, 0f), Ui.Light, 36, StartDay);
                var st = start.GetComponentInChildren<Text>().rectTransform;
                st.anchorMin = new Vector2(35f / 860f, 0.1f); st.anchorMax = new Vector2(575f / 860f, 0.9f); st.offsetMin = st.offsetMax = Vector2.zero;
                AutoSave(false);
                return;
            }
            var panel = Ui.Box(o, "Panel", 0.25f, 0.2f, 0.75f, 0.8f, Ui.Booth);
            Ui.Label(panel.transform, "Title", 0.06f, 0.8f, 0.94f, 0.95f, Day.DayLabel, 48, Ui.Light, TextAnchor.MiddleCenter);
            Ui.Shrink(Ui.Label(panel.transform, "Brief", 0.08f, 0.38f, 0.92f, 0.78f, FullIntro ? DayConfig.FullBriefingText(_days, _dayIndex) : Day.BriefingText, 30, Ui.Light, TextAnchor.MiddleCenter), 18);
            Ui.Shrink(Ui.Label(panel.transform, "Rule", 0.08f, 0.26f, 0.92f, 0.36f, Day.RuleLine, 26, Ui.Pick, TextAnchor.MiddleCenter), 16); // 2일차 규칙 글자가 길어짐 (C060)
            Ui.Button(panel.transform, "Start", 0.35f, 0.06f, 0.65f, 0.2f, "근무 시작", Ui.PassGreen, Color.white, 32, StartDay);
            AutoSave(false); // 일차 시작 때 자동 저장
        }

        void StartDay()
        {
            CloseOverlay();
            if (_dayIndex == 0) { _jinChoice = null; _kangSuicide = false; _w2 = new Week2State(); _ai = new AiUse(); }
            _inMenu = false;
            _draw = SaveData.CurrentDraw;
            SetupDay();
            _lastSave = Snapshot(true); // ESC 메뉴 저장 지점: 이 일차 첫 방문자 (파일은 쓰지 않음, C187)
            ShowVisitor();
        }

        // 그날 방문자·정산·화면 머리를 준비 (첫 방문자는 아직 안 띄움). 불러오기도 이 함수를 씀
        int _draw = SaveData.CurrentDraw; // 이 일차 방문자를 뽑은 방식 (C293, 예전 저장 파일을 이어 하는 날만 0)
        void SetupDay()
        {
            _kangChoice = null;
            _kangThanked = _suicidePending = false;
            _dayJinChoice = _jinChoice;
            // 4일차 강00: 3일차에 진00을 들여보냈으면 위조 서류로 옴 (분기 B·C), 거부·반려했으면 사례하러 옴 (분기 A)
            _visitors = new VisitorGenerator(_db, _seed * 31 + Day.Day) { JinPassed = _jinChoice == "통과", JinDenied = _jinChoice != null && _jinChoice != "통과", Story = _w2, OldDraw = _draw < 1 }.GenerateDay(Day);
            _ledger = new DayLedger();
            _vi = 0;
            if (Day.PassAi) _ai.Begin(Day.Day, _visitors.Count); // C277: 그날 AI 사용 기록 (불러오면 이어 씀)
            _header.text = Day.DayLabel;
            _rule.text = Day.RuleLine;
            _termTabs[0].gameObject.SetActive(DbDay); // 1일차: 주민등록 DB 없음 → DB 탭 숨김
            _termTabs[2].gameObject.SetActive(CrimeTabDay); // 범죄 DB 탭: 9일차~ (C146). C212: 범죄 이력 거부가 켜진 4일차~ (주민등록 DB에서 범죄 이력 칸을 뺌)
            LayoutTabs();
            _clock.text = ClockText(0);
            _reportBtn.gameObject.SetActive(Day.Day >= ReportFromDay); // 신고: 1~4일차엔 아예 안 보임
            // 대화 로그에 날짜 줄 없음 (대화로그 PDF 4·6쪽, C051)
        }

        void ShowVisitor()
        {
            StopTalk();
            _decided = false;
            _aiFound = null; // C277: 새 방문자 → AI 검사 결과 비움
            SetInspect(false);
            ClearRulePick(); // C190: 새 방문자 → 대조 항목 선택 풀림
            _counter.text = $"방문자 {_vi + 1} / {_visitors.Count}";
            _clock.text = ClockText(_vi);
            CloseToolBox();
            StopSpeechTimer();
            _speech.text = V.Line;
            SetSpeaker(""); // C262: 이름표는 스토리 대사에서만
            _bubble.SetActive(true);
            FaceView.Draw(_boothFace, V.Face, _boothBg != null ? Color.clear : Ui.Booth * 1.2f, true); // 배경 그림이 있으면 얼굴 뒤로 검문소가 보임. 폭을 꽉 채우고 아래를 자름 (C050)
            DrawQueue(); // C280: 뒤에 줄 선 다음 방문자들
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
                SetDim(true); // C262: 들어오기 시작할 때부터 작업창 어둡게
                _talkCo = StartCoroutine(StoryTalk(lines));
                return;
            }
            AddBubble(true, "플레이어", PlayerAsk);
            AddBubble(false, V.Pass.Name, V.Line); // C226: 통행증 없는 방문자도 로그에 이름 (전에는 "방문자")
            _speechCo = StartCoroutine(HideSpeechLater(V.Line)); // C235: 검문소 방문자 첫마디는 몇 초 뒤 사라짐 (대화 로그에는 남음)
            SetVerdictButtons(!_entering); // C229: 걸어 들어오는 중이면 입장이 끝난 뒤 켬 (EnterThenUnlock)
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
            if (_entering) return; // C229: 걸어 들어오는 중에는 처분 안 됨
            if (IsStory(V) && chosen is Verdict.Kill or Verdict.Report) return; // 스토리 인물은 통과 · 거부만 (C085)
            _decided = true;
            _ledger.Record(V, chosen);
            RefreshAiButton(); // C277: 처분 뒤에는 AI 버튼 꺼짐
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
            // 맞으면 띠 없음, 틀리면 오답 띠만. 띠에 "정답 ○○" 글자 없음 (노단비 1126 답 13번, C130). 머리 글은 "오답" 대신 "경고" (같은 답, C293)
            if (ok) SetBand(false);
            else ShowBand(false, $"경고 — 처리 {Name(chosen)}", why);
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
            if (_bandOk != null) LayoutWhy(); // 띠가 켜진 뒤 (칸 크기를 잼)
        }

        // C252: 오답 띠 이유 글 — 글자 24px 한 줄 → 20px 한 줄 → 20px 두 줄 순으로 고르고, 어두운 칸을 글에 맞춤 (band_bad 원본 1724×362 px 기준)
        //   그림의 아래 칸(x 414~1049 · y 201~271)에 들어가면 그대로, 아니면 위 칸과 같은 그림의 칸을 오른쪽 끝(x 1589)까지 넓혀 덮음. 두 줄이면 위아래로도 (y 187~304)
        void LayoutWhy()
        {
            var t = _verdictWhy;
            float k = ((RectTransform)t.transform.parent).rect.width / 1724f;
            const float X0 = 414f, Pad = 10f;
            float narrow = (1049f - X0 - Pad * 2) * k, wide = (1589f - X0 - Pad * 2) * k;
            float Width(int size) { t.fontSize = size; return t.preferredWidth * 1.03f; } // 3% = 창 크기마다 글자 폭이 조금씩 다름
            float w = Width(24);
            if (w > wide) w = Width(20);
            bool two = w > wide, plate = two || w > narrow;
            float x1 = plate ? 1589f : 1049f, y0 = two ? 187f : 201f, y1 = two ? 304f : 271f;
            t.lineSpacing = Ui.PixelFont ? 1.05f : 0.75f;
            _whyPlate.gameObject.SetActive(plate);
            void Put(RectTransform r, float pad) { r.anchorMin = new Vector2((X0 + pad) / 1724f, 1f - y1 / 362f); r.anchorMax = new Vector2((x1 - pad) / 1724f, 1f - y0 / 362f); }
            Put(_whyPlate.rectTransform, 0f);
            Put(t.rectTransform, Pad);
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

        // [분기 C] (4일차) 강00의 자살 — 1주차 스토리 261122 166~168행 원문 문장 (C250: 날짜 · 루트 괄호 메모는 뺌). 그림·연출은 받으면 넣음 (지금은 글만)
        bool _suicideShown;
        void ShowKangSuicide()
        {
            _suicideShown = true;
            _kangSuicide = true;
            var o = OpenOverlay();
            var panel = Ui.Box(o, "Panel", 0.18f, 0.12f, 0.82f, 0.88f, new Color(0.05f, 0.05f, 0.08f));
            var t = panel.transform;
            Ui.Label(t, "Title", 0.05f, 0.82f, 0.95f, 0.95f, "강00의 자살", 52, new Color(1f, 0.6f, 0.5f), TextAnchor.MiddleCenter);
            Ui.Shrink(Ui.Label(t, "Try", 0.07f, 0.6f, 0.93f, 0.8f,
                "강00도 위조서류를 만들어 진00과 같은 방식으로 요새로 들어오려고 시도하지만 반려함.",
                28, Ui.Light, TextAnchor.MiddleCenter), 16);
            Ui.Shrink(Ui.Label(t, "Scene", 0.07f, 0.24f, 0.93f, 0.58f,
                "아무 복수도 이루지 못한 강00은 망연자실하며 플레이어가 보는 앞에서 일부러 외곽의 '외부인 감지 레이더/자동 방어포탑' 사거리 안으로 걸어가 자살함.",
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

        // C250 (받은 QA 261222 윤신재 버그 10): 게임이 끝나는 화면 글에서 기획 메모를 뺌 — 괄호 설명 · "선택 N)" · 엔딩 조건 번호
        static string NoMemo(string s) => s == null ? null : System.Text.RegularExpressions.Regex.Replace(s, @"선택 \d\) |\s*\([^)]*\)|\s*[·:] (동맹|벙커) 엔딩 조건 \d", "");

        void ShowSettlement()
        {
            _runTotal += _ledger.Total;
            var o = OpenOverlay();
            var panel = Ui.Box(o, "Panel", 0.18f, 0.06f, 0.82f, 0.94f, Ui.Booth);
            var t = panel.transform;
            bool fired = _ledger.Fired;
            bool last = fired || _dayIndex >= _days.Count - 1; // 게임이 끝나는 정산 (퇴출 · 마지막 날)
            string Say(string s) => last ? NoMemo(s) : s;
            Ui.Label(t, "Title", 0.05f, 0.9f, 0.95f, 0.98f, fired ? $"{Day.DayName} 정산 — 퇴출" : $"{Day.DayName} 정산", 46, fired ? new Color(1f, 0.5f, 0.45f) : Ui.Light, TextAnchor.MiddleCenter);
            bool hasJin = _ledger.Entries.Any(e => e.Visitor.Story == "jin");
            bool hasKang = _ledger.Entries.Any(e => e.Visitor.Story == VisitorGenerator.KangForged);
            // 2주차 스토리 (C147): 그날 이벤트 결과 한 줄 (위) + 식량 · 엔딩 조건 한 줄 (합계 위)
            bool w2Day = Day.Day >= 6;
            string w2 = w2Day ? Week2Story.Summary(Day.Day, _w2) : null;
            float top = hasJin || hasKang || _kangThanked || w2 != null ? 0.8f : 0.86f;
            float bottom = w2Day ? 0.41f : 0.36f;
            float y = top, step = Mathf.Min(0.07f, (top - bottom) / Mathf.Max(1, _ledger.Entries.Count));
            if (w2 != null) Ui.Shrink(Ui.Label(t, "Story", 0.06f, 0.82f, 0.94f, 0.88f, Say(w2), 24, Ui.Pick, TextAnchor.MiddleCenter), 14);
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
                Ui.Shrink(Ui.Label(t, "Why", 0.5f, y - step, 0.95f, y, Say(why), 24, col), 14);
                y -= step;
            }
            // 강00 이벤트 선택 (원문 선택 1~3). 선택 2·3은 4일차 강00 처분으로 갈림
            if (hasJin && _jinChoice != null)
            {
                string pick = _jinChoice == "통과" ? $"진00을 들여보냄 (선택 2·3은 {Fmt.DayName(4)}에 갈림)" : "선택 1) 강00의 말을 믿고 진00을 거부·반려";
                Ui.Label(t, "Story", 0.06f, 0.82f, 0.94f, 0.88f, Say("강00 이벤트 — " + pick), 24, Ui.Pick, TextAnchor.MiddleCenter);
            }
            if (hasKang && _kangChoice != null)
            {
                string pick = _kangChoice == Verdict.Pass ? "선택 2) 진00을 들여보내고, 그 후에 강00을 들여보냄" : "선택 3) 진00을 들여보내고, 강00을 반려/무시 → 강00의 자살 (조직 엔딩으로 진입 가능)";
                Ui.Shrink(Ui.Label(t, "Story", 0.06f, 0.82f, 0.94f, 0.88f, Say("강00 이벤트 — " + pick), 24, Ui.Pick, TextAnchor.MiddleCenter), 16);
            }
            // 4일차 강00의 사례 (분기 A): 원문 "심사대 앞에서 고마움을 표한 후 사라짐.(물질적인 감사)"
            if (_kangThanked)
                Ui.Shrink(Ui.Label(t, "Story", 0.06f, 0.82f, 0.94f, 0.88f, Say("강00 이벤트 — 선택 1) 강00의 사례: 심사대 앞에서 고마움을 표한 후 사라짐.(물질적인 감사)"), 24, Ui.Pick, TextAnchor.MiddleCenter), 16);
            bool bomb = hasKang && _kangChoice.HasValue && DayLedger.BombEnding(_jinChoice == "통과", _kangChoice.Value);
            string bonus = _ledger.Bonus > 0 ? $"  강00의 사례 +{_ledger.Bonus}" : "";
            Ui.Label(t, "Sum", 0.06f, 0.2f, 0.94f, 0.34f,
                $"정답 {_ledger.CorrectCount} · 실수 {_ledger.Mistakes} → {_ledger.Stage}\n" +
                $"배급 +{_ledger.Earned}  벌점 −{_ledger.Penalty}{bonus}  =  {_ledger.Total}  ·  누적 {_runTotal}", 28, fired || _ledger.RationStopped ? new Color(1f, 0.55f, 0.5f) : Ui.Pick, TextAnchor.MiddleCenter);
            // C235: 원문(1주차 스토리 프롤로그) 문장만. 괄호 "(배드엔딩)" · "※ 배급·벌점 숫자는 임시입니다 (기획 확정 전)" 줄 뺌
            Ui.Label(t, "Note", 0.06f, 0.13f, 0.94f, 0.2f, "실수 2번까진 경고, 3번부터 식량 감소, 4번부터 식량 미지급, 5번부터 퇴출", 20, new Color(0.7f, 0.7f, 0.7f), TextAnchor.MiddleCenter);
            // 자폭 배드 엔딩: 4일차 일이 끝난 밤 (정산 뒤). 퇴출이 먼저면 퇴출로 끝남 (가정)
            if (bomb && !fired)
            {
                Ui.Button(t, "Next", 0.35f, 0.03f, 0.65f, 0.12f, "그날 밤 ▶", Ui.DenyRed, Color.white, 30, ShowBombEnding);
                return;
            }
            Ui.Button(t, "Next", 0.35f, 0.03f, 0.65f, 0.12f, last ? "처음부터 다시" : "다음 날 ▶", Ui.PassGreen, Color.white, 30, () =>
            {
                CloseOverlay();
                if (last) { _dayIndex = 0; _runTotal = 0; NewGameSeed(); } else _dayIndex++;
                _introDirect = false; // C229: 전날에서 이어진 날은 원문 안내 ("N일차와 같음")
                ShowDayIntro();
            });
        }

        // [자폭 배드 엔딩] 글은 1주차 스토리 261122 분기 B 원문 문장 (C250: 괄호 메모 · 대괄호 분기 이름은 뺌, 제목 = 원문 "강00의 자폭 테러"). 엔딩 그림·연출은 받으면 넣음 (지금은 글만)
        bool _bombShown;
        void ShowBombEnding()
        {
            _bombShown = true;
            var o = OpenOverlay();
            var panel = Ui.Box(o, "Panel", 0.18f, 0.12f, 0.82f, 0.88f, new Color(0.08f, 0.03f, 0.03f));
            var t = panel.transform;
            Ui.Label(t, "Title", 0.05f, 0.82f, 0.95f, 0.95f, "강00의 자폭 테러", 52, new Color(1f, 0.45f, 0.4f), TextAnchor.MiddleCenter);
            Ui.Shrink(Ui.Label(t, "Night", 0.07f, 0.52f, 0.93f, 0.8f,
                "진00을 찾아내 사살함과 동시에, 요새 내부의 핵심 발전 시설이나 가스관에 폭발물을 설치해 대규모 자폭 테러를 일으킴.",
                28, Ui.Light, TextAnchor.MiddleCenter), 16);
            Ui.Shrink(Ui.Label(t, "Scenes", 0.07f, 0.22f, 0.93f, 0.5f,
                "자폭테러로 인해 성벽이 뚫려 아비규환인 요새 내부\n구속복을 입고 끌려가는 주인공\n심사관 파면으로 총살당함",
                28, Ui.Light, TextAnchor.MiddleCenter), 16);
            Ui.Button(t, "Restart", 0.35f, 0.04f, 0.65f, 0.15f, "처음부터 다시", Ui.PassGreen, Color.white, 30, () =>
            {
                CloseOverlay();
                _dayIndex = 0; _runTotal = 0;
                NewGameSeed();
                ShowDayIntro();
            });
        }

        // ───────────── 검사 모드 (보고서 9-5) ─────────────

        void ToggleInspect() { if (TalkBlocked()) return; SetInspect(!_inspect); }

        void SetInspect(bool on)
        {
            _inspect = on;
            _pickA = null;
            ClearRulePick(); // 켤 때도 끌 때도 고른 매뉴얼 항목이 남지 않음 (C239 · C255)
            foreach (var c in AllCells) Paint(c, 0);
            if (_inspectArtOn != null) Ui.SetSprites(_inspectBtn, on ? _inspectArtOn : _inspectArtOff);
            if (_inspectBtnText != null) _inspectBtnText.text = "검사 모드 [Space]"; // 그림이 없을 때만 글자 버튼
            _inspectLine.text = ""; // C235: 조작 안내 글 없음 (6차 회의 "안내 문구 많이 넣지 않음")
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
            if (!_inspect) return; // C235: 안내 글 없음
            if (_rulePick != null)
            {
                // C255: 매뉴얼 항목을 고른 채 노랗게 된 칸(부스 초상 · 날짜 칸)을 누르면 대조, 다른 칸을 누르면 항목 선택을 풀고 칸 비교로
                if (_ruleMarks.Contains(cell)) { OnTableClicked(); return; }
                ClearRulePick();
            }
            if (_pickA == null)
            {
                foreach (var c in AllCells) Paint(c, 0);
                _pickA = cell;
                Paint(cell, 1);
                _inspectLine.text = $"「{CellName(cell)}」 선택";
                Play(_tick);
                return;
            }
            if (_pickA == cell) { Paint(cell, 0); _pickA = null; _inspectLine.text = ""; return; }

            var result = Inspector.Compare(V, Record, _pickA.Src, _pickA.Field, cell.Src, cell.Field, Day.Today);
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
                    _inspectLine.text = "관련 없음"; // C235: 뒤 설명 글 뺌
                    _inspectLine.color = Ui.Pick;
                    LineKind(3);
                    break;
            }
            _pickA = null;
        }

        // ───────────── 대화 로그 ─────────────
        // 대화로그 PDF 4쪽 수정안 (C051): NPC 영역을 반투명하게 어둡게 덮고, 지금 검사 중인 방문자의 대화만 말풍선으로 띄움.
        // 플레이어는 우측, 방문자는 좌측. 날짜 줄 · 판정 줄 없음. 스크롤바 없음 (휠 스크롤은 남김 — 가정).
        // 열기·닫기: 좌측 상단 "대화 로그 [Tab]" 버튼 또는 Tab. 새 방문자가 오면 닫히고 비워짐.

        // 플레이어 말: PDF 4쪽 수정안 그림 문구 그대로 (기획 대사 원문 없음 — 가정)
        const string PlayerAsk = "통행증 제출 부탁드립니다.";

        void BuildLog(Transform npc, float bottom, float textBottom)
        {
            // C211: 로그는 NPC 영역에 펼쳐짐 (테이블 위 로그 아이콘 · 소품 상자, C269 대화창은 덮지 않음)
            var panel = Ui.Box(npc, "Log", 0, bottom, 1, 1, new Color(0f, 0f, 0f, 0.78f)); // C211: 벽 타일 위라 0.6 → 0.78 (글이 읽히게)
            _logPanel = panel.rectTransform;
            var t = panel.transform;

            var view = Ui.Box(t, "View", 0.04f, (textBottom - bottom) / (1f - bottom) + 0.01f, 0.96f, 0.97f, new Color(0, 0, 0, 0));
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
            if (_logPanel == null || on && Measuring) return;
            _logPanel.gameObject.SetActive(on);
            if (on) CloseToolBox(); // C211 로그와 펼친 상자는 하나만
            if (on) ScrollLogToEnd();
            RefreshSpeechMarks();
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
            StopThermo(); // C260: 하루 끝 정산 · 엔딩 · 메인 메뉴 창
            SetDim(false); // C262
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
            GameSettings.ApplyAudio(_audio); // C214 전체 음량 · 효과음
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
    }
}
