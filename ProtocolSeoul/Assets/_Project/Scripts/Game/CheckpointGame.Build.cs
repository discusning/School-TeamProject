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
    // 화면 만들기 · 작은 서류 칸 · 소품 상자 도구 (C218에서 CheckpointGame.cs에서 옮김, 내용 그대로)
    public partial class CheckpointGame
    {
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
                // 날짜 칸 (C153): 그림 비율대로면 글자 칸이 좁아 "10일차-2050.03.12"이 12px 안팎 → 규칙 칸처럼 달력 아이콘(왼쪽)·끝(오른쪽)은 그대로 두고
                //   가운데만 늘려 방문자 번호 칸 왼쪽 빈 곳(x 0.2)까지 넓힘
                var dr = ReceivedArt.TopDay;
                float dL = ReceivedArt.TopDaySlot.x - dr.x, dR = dr.x + dr.width - ReceivedArt.TopDaySlot.y;
                // C191: 방문자 수 칸을 빼서 (4차 회의 261201 안건 2) 날짜 칸을 x 0.28까지 ("2주차 5일-2050.03.12"이 "10일차-…"보다 김)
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
            // C235 (12/22 사용자 · 6차 회의 "날짜 대조가 안 됨"): 위쪽 날짜 칸 = 검사 모드 비교 칸 (오늘 날짜 ↔ 통행증 발급일 · 검역 소견서 검사일).
            //   날짜 칸 전체를 덮는 투명 칸. 고르면 노랗게 · 불일치면 빨갛게 반투명 (글자는 그 위)
            {
                var host = _header.transform.parent == bar ? _header.transform : _header.transform.parent;
                _todayCell = new FieldCell { Src = Source.TopDate, Field = Field.Today, Normal = Color.clear, Tints = new[] { Color.clear, new Color(1f, 0.85f, 0.2f, 0.45f), new Color(1f, 0.4f, 0.3f, 0.5f) } };
                var tb = Ui.Button(host, "TodayCell", 0, 0, 1, 1, "", Color.clear, Ui.Light, 20, () => OnCellClicked(_todayCell), 0);
                Destroy(tb.GetComponentInChildren<Text>().gameObject);
                var tcb = tb.colors; tcb.normalColor = Color.white; tb.colors = tcb;
                _todayCell.Bg = tb.image;
                if (host != _header.transform) tb.transform.SetAsFirstSibling(); // 날짜 글자는 칸 색 위
                _header.raycastTarget = false;
            }

            // ① NPC 영역 (좌측): 인물 창 · 첫마디 · 테이블 (소품 상자 · 대화 로그) · 벽시계
            // C211 (12/20 사용자 요청 UI 재배치): 아래부터 테이블(07) → 대화창 → 인물 창(01, 크기 줄임) → 벽시계(05, 날짜 아래). 빈 곳은 벽 타일(06).
            //   비 내리는 검문소 그림은 인물 창 유리 안에서만 보임 (창 뒤). 유리는 반투명하게 어둡게 (받은 그림의 유리 칸 알파 80/255)
            var npcImg = Ui.Box(root, "NpcArea", 0, 0, 0.4f, 0.95f, Ui.Booth);
            var npc = npcImg.transform;
            _npc = npc;
            npcImg.gameObject.AddComponent<RectMask2D>();
            var wallArt = Ui.Art("wall_tile");
            if (wallArt != null)
            {
                var wall = Ui.Picture(npc, "Wall", 0, 0, 1, 1, wallArt);
                wall.type = Image.Type.Tiled;
                wall.pixelsPerUnitMultiplier = 3f; // 타일 1254px → 화면 약 418px
                wall.color = new Color(0.8f, 0.8f, 0.8f); // 벽은 조금 어둡게 (인물 창 · 대화창이 앞에 보이게, 가정)
            }
            Ui.Label(npc, "Zone", 0.03f, 0.955f, 0.64f, 0.995f, "NPC 영역 — 방문자 얼굴 · 대화", 20, Soon).gameObject.SetActive(ZoneNames);
            // 자리 값은 NpcLayout.cs 한 곳 (C211, 배치안이 바뀌면 그 파일만 고침)
            const float TableTop = NpcLayout.TableTop, BubbleBottom = NpcLayout.BubbleBottom, BubbleTop = NpcLayout.BubbleTop, WinBottom = NpcLayout.WinBottom, WinTop = NpcLayout.WinTop, ClockBottom = NpcLayout.ClockBottom;

            // 테이블 (07): NPC 영역 맨 아래 가로 전체. 받은 그림의 위판 · 금속 띠 · 앞판 윗부분만 (납작하게 자름)
            var tableArt = Ui.Art("desk_table");
            var tableBox = tableArt != null ? Ui.Picture(npc, "Table", 0, 0, 1, TableTop, tableArt) : Ui.Box(npc, "Table", 0, 0, 1, TableTop, Ui.Desk);
            tableBox.raycastTarget = false;
            _table = Ui.Rect(npc, "TableItems", 0, 0, 1, TableTop);

            // 벽시계 (05): 날짜 아래 (NPC 영역 왼쪽 위). 숫자 칸에 게임 시각 글자 (원본 1398×571 중 숫자 칸 x 321~1076 · y 239~334)
            var clockArt = Ui.Art("wall_clock");
            if (clockArt != null)
            {
                var cfit = Ui.Fit(npc, "ClockArea", NpcLayout.ClockX0, ClockBottom, NpcLayout.ClockX1, NpcLayout.ClockTop, clockArt.rect.width / clockArt.rect.height);
                Ui.Picture(cfit, "Art", 0, 0, 1, 1, clockArt);
                // 글자 상자는 숫자 칸보다 위아래로 넓게 (28px 글자가 잘리지 않게). 글자 크기 고정
                _clock = Ui.Label(cfit, "Time", 300f / 1398f, 1f - 420f / 571f, 1098f / 1398f, 1f - 150f / 571f, "", 24, new Color(0.62f, 0.95f, 0.6f), TextAnchor.MiddleCenter);
            }
            else
                _clock = Ui.Label(npc, "Time", NpcLayout.ClockX0, ClockBottom, NpcLayout.ClockX1, NpcLayout.ClockTop, "", 30, Ui.TermText, TextAnchor.MiddleLeft);
            _clock.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.6f);

            // 인물 창 (01 왼쪽 빈 창, 606×843, 노션 배치안 261220): NPC 영역 위쪽 거의 전체에 틀을 늘려 깔고 (9칸 그림, 모서리 · 테두리 두께 유지),
            //   사람(초상 칸)은 창 가운데에 작게 (NpcLayout.WinFace, 창 폭의 52% — C216 노션 배치안 비율) · 창 아래쪽에 여유. 유리(반투명 어둡게, 알파 80/255)는 초상 위에 얹힘
            _boothBg = Ui.Art("bg_checkpoint_rain");
            var winArt = Ui.ArtPartSliced("booth_window", 0, 0, 606, 843, new Vector4(40, 130, 37, 47)); // 테두리 왼 · 아래(종이 틈 포함) · 오른 · 위 px
            var winFit = Ui.Rect(npc, "BoothWindow", NpcLayout.WinX0, WinBottom, NpcLayout.WinX1, WinTop);
            Ui.Box(winFit, "Behind", 0.03f, 0.03f, 0.97f, 0.97f, new Color(0.1f, 0.11f, 0.1f)).raycastTarget = false; // 창 뒤 어두운 곳
            var wf = NpcLayout.WinFace;
            // 선택됨 · 불일치 띠 (초상 칸 바깥 6px)
            var glow = Ui.Box(winFit, "Glow", wf.x, wf.y, wf.z, wf.w, Ui.Pick);
            glow.rectTransform.offsetMin = new Vector2(-6f, -6f); glow.rectTransform.offsetMax = new Vector2(6f, 6f);
            glow.raycastTarget = false;
            glow.gameObject.SetActive(false);
            _boothCell = MakeCell(winFit, wf.x, wf.y, wf.z, wf.w, Source.Booth, Field.Photo, null, _boothBg != null ? Color.clear : Ui.Booth * 1.2f, Ui.Light, out _);
            _boothCell.Bg.rectTransform.offsetMin = _boothCell.Bg.rectTransform.offsetMax = Vector2.zero; // 칸 여백 없이
            _boothCell.Bg.gameObject.AddComponent<RectMask2D>();
            if (_boothBg != null)
            {
                var bg = Ui.Picture(_boothCell.Bg.transform, "Backdrop", 0, 0, 1, 1, _boothBg);
                var env = bg.gameObject.AddComponent<AspectRatioFitter>();
                env.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                env.aspectRatio = _boothBg.rect.width / _boothBg.rect.height;
                bg.color = new Color(0.85f, 0.85f, 0.85f);
            }
            _boothFace = Ui.Rect(_boothCell.Bg.transform, "Face", 0, 0, 1, 1);
            if (winArt != null)
            {
                var frameImg = Ui.Box(winFit, "Frame", 0, 0, 1, 1, Color.white);
                frameImg.raycastTarget = false;
                Ui.Sliced(frameImg, winArt);
                _boothCell.Frame = frameImg;
            }
            _boothCell.Glow = glow;
            (clockArt != null ? _clock.transform.parent.parent : _clock.transform).SetAsLastSibling(); // 벽시계는 인물 창 왼쪽 위 모서리 위에 겹침

            // 판정 결과 띠: 대화창 자리에 뜸 (첫마디는 대화 로그에 남음). 그림 비율 유지, 글자는 그림의 글줄 칸 2개에 씀
            _bandOk = Ui.Art("band_ok");
            _bandBad = Ui.Art("band_bad");
            if (_bandOk != null)
            {
                var band = Ui.Fit(npc, "VerdictBandArea", NpcLayout.BubbleX0, BubbleBottom, NpcLayout.BubbleX1, BubbleTop, _bandOk.rect.width / _bandOk.rect.height);
                _verdictBand = band.gameObject.AddComponent<Image>();
                _verdictBand.sprite = _bandOk;
                _verdictBand.raycastTarget = false;
                // 글줄 칸 (원본 1724×362): 위 칸 x 414~1589 · y 109~178, 아래 칸 x 414~1049 · y 203~272 (C059)
                _verdictText = Ui.Label(band, "Text", 424f / 1724f, 1f - 178f / 362f, 1579f / 1724f, 1f - 109f / 362f, "", 22, Color.white, TextAnchor.MiddleLeft);
                // C226 (받은 QA 261222 글자): 이유 글이 길면 아래 칸(x ~1049)에서 12px까지 줄고 잘림 → 글자 칸만 위 칸 오른쪽 끝(x 1579)까지 넓힘 (20px 유지)
                // C234 재작업 (C236 QA): Neo둥근모에서 "놓친 것: 임시통행증의 날짜가 잘못됨 · 받은 날만 입성 가능"이 한 줄에 안 들어가 17px로 줄었음
                //   → 글자 칸을 아래 칸 가운데(y 237.5) 기준 위아래로 넓힘 (y 180~295, 위 칸 아래 · 아래 테두리 위). 한 줄에 들어가면 가운데 한 줄, 안 들어가면 20px 두 줄. 최소 20px
                // C252 (C247 QA): 이유 글이 아래 어두운 칸 밖으로 넘침 → 글 길이에 맞춰 어두운 칸(위 칸과 같은 그림)을 넓히고 글자는 그 안에만 (LayoutWhy)
                _whyPlate = Ui.Box(band, "WhyPlate", 0, 0, 1, 1, Color.white);
                Ui.Sliced(_whyPlate, Ui.ArtPartSliced("band_bad", 414, 107, 1176, 72, new Vector4(10, 10, 10, 10)));
                _whyPlate.raycastTarget = false;
                _verdictWhy = Ui.Label(band, "Why", 424f / 1724f, 1f - 271f / 362f, 1579f / 1724f, 1f - 201f / 362f, "", 20, Color.white, TextAnchor.MiddleLeft);
                Ui.Shrink(_verdictText, 12);
            }
            else
            {
                _verdictBand = Ui.Box(npc, "VerdictBand", NpcLayout.BubbleX0, BubbleBottom, NpcLayout.BubbleX1, BubbleTop, Ui.PassGreen);
                _verdictBand.raycastTarget = false;
                _verdictText = Ui.Label(_verdictBand.transform, "Text", 0.02f, 0, 0.98f, 1, "", 22, Color.white, TextAnchor.MiddleCenter);
            }
            _verdictBand.gameObject.SetActive(false);

            // 대화창: 테이블 바로 위 (C211). 하단 버튼 줄 없음
            _who = Ui.Label(npc, "Who", 0.03f, BubbleTop - 0.04f, 0.97f, BubbleTop, "대화창 — 방문자의 첫마디", 20, new Color(0.7f, 0.7f, 0.7f));
            _who.enabled = ZoneNames; // 개발용 머리글 (C125)
            // 대화창 그림 (07번, C128): 그림 비율대로, 글자는 그림의 종이 칸 안. 이름표(초록 칸)는 비워 둠
            var dialogArt = Ui.ArtPart(ReceivedArt.Name("dialog", ReceivedArt.Dialog), ReceivedArt.DialogRect.x, ReceivedArt.DialogRect.y, ReceivedArt.DialogRect.width, ReceivedArt.DialogRect.height);
            if (dialogArt != null)
            {
                var bubbleImg = Ui.Box(npc, "Bubble", NpcLayout.BubbleX0, BubbleBottom, NpcLayout.BubbleX1, BubbleTop, Color.clear);
                _bubble = bubbleImg.gameObject;
                var r = ReceivedArt.DialogRect;
                var fit = Ui.Fit(bubbleImg.transform, "Dialog", 0, 0, 1, 1, r.width / (float)r.height);
                Ui.Picture(fit, "Art", 0, 0, 1, 1, dialogArt);
                Vector2 py = ReceivedArt.DialogPaperY;
                _speech = Ui.Shrink(Ui.Label(fit, "Text", (68f - r.x) / r.width, 1f - (py.y - r.y) / r.height, (2100f - r.x) / r.width, 1f - (py.x - r.y) / r.height, "", 30, Ui.Ink, TextAnchor.MiddleLeft, 12), 16);
                // C262: 위아래 여백만 12 → 6. 가장 긴 대사(3일차 강00 귓속말)가 19px로 줄던 것을 20px 이상으로
                var sr = _speech.rectTransform;
                sr.offsetMin = new Vector2(sr.offsetMin.x, 6f); sr.offsetMax = new Vector2(sr.offsetMax.x, -6f);
                // C262: 이름표(초록 칸 x 379~777)에 누가 말하는지. 칸 높이가 17px이라 글자(20px)는 이름표 틀 안에서 위아래로 조금 넘침
                Vector2 ny = ReceivedArt.DialogPlateY;
                _speaker = Ui.Label(fit, "Speaker", (360f - r.x) / r.width, 1f - (ny.y - r.y) / r.height, (796f - r.x) / r.width, 1f - (ny.x - r.y) / r.height, "", 20, Ui.Light, TextAnchor.MiddleCenter);
                _speaker.horizontalOverflow = HorizontalWrapMode.Overflow;
            }
            else
            {
                var bubble = Ui.Box(npc, "Bubble", NpcLayout.BubbleX0, BubbleBottom, NpcLayout.BubbleX1, BubbleTop, Ui.Light).transform;
                _bubble = bubble.gameObject;
                _speech = Ui.Shrink(Ui.Label(bubble, "Text", 0, 0, 1, 1, "", 30, Ui.Ink, TextAnchor.MiddleLeft, 20), 18);
            }
            // 스토리 대사 중 대화창 클릭 → 다음 줄 (C085, C262 TalkPress)
            var skip = _bubble.AddComponent<Button>();
            skip.transition = Selectable.Transition.None;
            skip.onClick.AddListener(() => { if (_talking) TalkPress(); else if (SpeechRule) OnTableClicked(); }); // C259: 방문자의 말을 보는 항목을 골랐으면 대조

            // 대화 로그 (C211, 노션 배치안 261220): 테이블 위 오른쪽 = 갈색 책 (빨간 책갈피). 책 그림이 아직 없어 색 칸으로 책 모양을 만듦 (가정 — 그림 오면 교체).
            //   누르면 로그가 테이블 위 NPC 영역에 펼쳐짐. 다시 누르면 닫힘. 단축키 [Tab] 유지
            var bookFit = TableSlot(2, "LogOpenArea", 0.75f);
            var logBtn = Ui.Button(bookFit, "LogOpen", 0, 0, 1, 1, "", new Color(0.45f, 0.29f, 0.16f), Ui.Light, 24, () => { SetLog(!LogOpen); Play(_tick); });
            _logBook = logBtn;
            DestroyImmediate(logBtn.GetComponentInChildren<Text>().gameObject);
            Ui.Box(logBtn.transform, "Pages", 0.9f, 0.03f, 1f, 0.97f, new Color(0.86f, 0.8f, 0.66f)).raycastTarget = false;   // 종이 옆면
            Ui.Box(logBtn.transform, "Spine", 0f, 0f, 0.12f, 1f, new Color(0.3f, 0.18f, 0.09f)).raycastTarget = false;        // 책등
            Ui.Box(logBtn.transform, "Plate", 0.22f, 0.5f, 0.82f, 0.86f, new Color(0.82f, 0.72f, 0.5f)).raycastTarget = false; // 표지 이름표
            Ui.Box(logBtn.transform, "Bookmark", 0.55f, -0.08f, 0.66f, 0.12f, new Color(0.72f, 0.12f, 0.1f)).raycastTarget = false; // 빨간 책갈피
            Ui.Label(logBtn.transform, "Text", 0.22f, 0.5f, 0.82f, 0.86f, "대화\n로그", 24, Ui.Ink, TextAnchor.MiddleCenter).lineSpacing = Ui.Spacing(0.85f);
            Ui.Label(logBtn.transform, "Key", 0.12f, 0.18f, 0.9f, 0.4f, "[Tab]", 20, Ui.Light, TextAnchor.MiddleCenter);
            var logTop = _table;
            // 소품 상자 (02, C211): 테이블 위 왼쪽 자리. 온도계 · 청진기가 있는 날만 보임. 누르면 열린 상자가 테이블 위에 크게 펼쳐짐 (BuildToolBox)
            BuildToolBox(npc, NpcLayout.InspectTop); // C216: 펼친 상자는 대화창 위에서 시작 (전: 테이블 위 → 상자 앞판 글자가 대화창 글자와 겹침). C220: 안내 줄 위에서 시작 (전: 대화창 위 → "(1회 사용함)" 라벨이 안내 줄을 덮음)
            // 검사 모드 안내 줄: 인물 창 아래쪽(창 아래 종이 틈 자리)에 겹쳐 띄움 (기획 원문에 자리 없음 — 가정)
            // 안내 줄 그림 (09번, C123): 같은 자리에 그림 비율대로 띠를 깔고 글자는 그림의 글줄 칸 (x 267~2018 / 2081 기준)에 씀
            var lineArt = InspectLineArtSet;
            Transform lineBox = null;
            if (lineArt != null)
            {
                var lineFit = Ui.Fit(npc, "InspectArea", 0.02f, WinBottom, 0.98f, NpcLayout.InspectTop, lineArt[0].rect.width / lineArt[0].rect.height);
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
                _inspectLine = Ui.Label(npc, "Inspect", 0.04f, WinBottom, 0.96f, WinBottom + 0.067f, "", 24, Ui.Pick, TextAnchor.MiddleLeft);
            _inspectLine.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.9f);
            _inspectLine.raycastTarget = false;
            (_bandOk != null ? _verdictBand.transform.parent : _verdictBand.transform).SetAsLastSibling(); // 띠는 대화창 위에 뜸
            BuildLog(npc, WinBottom, NpcLayout.InspectTop); // C269: 덮개는 인물 창 아래 끝부터 (대화창을 안 덮음), 글은 안내 줄 위부터
            BuildThermoHand(npc); // C260 재는 온도계: 인물 창 위 · 말풍선 뒤 (C266), 안내 줄 · 테이블 위 상자 아래
            (lineBox != null ? lineBox : _inspectLine.transform).SetAsLastSibling(); // 대화 로그를 연 채 비교해도 안내 줄이 덮개 위에 보임 (C061)
            _toolBox.SetAsLastSibling(); // 펼친 상자는 로그 · 안내 줄 위
            logTop.SetAsLastSibling(); // 테이블 위 물건(로그 · 상자)은 로그 덮개 · 펼친 상자 위에도 보임. 다시 누르면 닫힘

            // ② 서류 검토 영역 (우측 상단): 방문자가 낸 작은 서류가 위에서 내려옴 → 클릭하면 확대 (닫기 · Esc)
            //    그날 필요한 서류 중 방문자가 낸 것만 칸이 생김. 안 낸 서류는 칸·글자 없음
            var deskImg = Ui.Box(root, "DocArea", 0.405f, 0.455f, 0.8f, 0.95f, Ui.Desk);
            deskImg.gameObject.AddComponent<RectMask2D>(); // 위에서 내려오는 서류가 영역 밖에서는 안 보이게
            _desk = deskImg.rectTransform;
            _talkGroups.Add(deskImg.gameObject.AddComponent<CanvasGroup>()); // C191 스토리 대사 중 비활성
            var desk = _desk.transform;
            Ui.Label(desk, "Zone", 0.03f, 0.9f, 0.97f, 0.99f, "서류 검토", 20, Soon).gameObject.SetActive(ZoneNames);
            _tray = Ui.Rect(desk, "Tray", 0, 0, 1, 0.9f);
            _docView = (RectTransform)Ui.Box(desk, "OpenDoc", 0.02f, 0.02f, 0.98f, 0.98f, Ui.Paper).transform;
            // 확대된 서류를 다시 클릭 → 작은 서류 자리로 축소 (칸·닫기 버튼 클릭은 각자 처리)
            var reclick = _docView.gameObject.AddComponent<Button>();
            reclick.transition = Selectable.Transition.None;
            reclick.onClick.AddListener(ShrinkDoc);
            _docContent = Ui.Rect(_docView, "Content", 0, 0, 1, 1);
            Ui.Button(_docView, "Close", 0.8f, 0.9f, 0.98f, 0.985f, "닫기 [Esc]", new Color(0.3f, 0.27f, 0.22f), Color.white, 20, () => { CloseDoc(); Play(_tick); });
            _docView.gameObject.SetActive(false);
            // C190 대조 상호작용: 매뉴얼 항목을 고른 동안만 테이블 전체를 덮는 투명 칸. 클릭 = 테이블 클릭. C255: 노란 색 뺌
            _contrastCatch = Ui.Box(desk, "ContrastCatch", 0, 0, 1, 1, new Color(1f, 1f, 1f, 0f));
            var catchBtn = _contrastCatch.gameObject.AddComponent<Button>();
            catchBtn.transition = Selectable.Transition.None;
            catchBtn.onClick.AddListener(OnTableClicked);
            _contrastCatch.gameObject.AddComponent<HoleHit>().Hole = () => _aiBtn != null ? (RectTransform)_aiBtn.transform : null; // C277: 항목을 고른 채로도 AI 버튼은 눌림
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
                _tabSlots.Add(TabArt != null ? (RectTransform)tabParent.parent : tab.image.rectTransform);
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
            BuildDim(root); // C262: 작업 영역 전부 위에
            SetInspect(false);
        }

        // 검역 소견서를 보는 날인지 (규칙에 검역 항목이 켜진 날부터 칸이 생김)
        bool CertDay => Day.HasCert;
        // 입성 사유서를 보는 날인지 (3일차~, 1주차 스토리 261122)
        bool PermitDay => Day.HasPermit;
        static bool IsDocSrc(Source s) => s == Source.TravelPass || s == Source.Quarantine || s == Source.EntryPermit || s == Source.QuarantineDetail || s == Source.QuarantineDeep;
        bool Missing(Doc d) => d switch { Doc.Pass => V.PassMissing, Doc.Cert => V.Cert == null, Doc.Detail => V.Detail == null, Doc.Deep => V.Deep == null, _ => V.Permit == null };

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
            if (Day.HasDetail && !Missing(Doc.Detail)) _docKinds.Add(Doc.Detail); // 11일차~ (C276)
            if (Day.HasDeep && !Missing(Doc.Deep)) _docKinds.Add(Doc.Deep); // 13일차~ 서울지역 외 사람 (C276)
            for (int i = 0; i < _docKinds.Count; i++) _smallDocs.Add(MakeSmallDoc(i, _docKinds[i]));
            _dropCo = StartCoroutine(DropDocs(new List<RectTransform>(_smallDocs)));
            BuildTools();
        }

        // ───────────── 도구: 온도계 · 청진기 — 2주차 원문 261130, C146 ─────────────
        // C211 (12/20 사용자 요청): 테이블 위 소품 상자(02)에 담음. 상자를 누르면 열린 상자가 테이블 위 NPC 영역에 크게 펼쳐짐 →
        //   안의 온도계 · 청진기를 누르면 그 방문자를 다시 재고 결과를 상자 뚜껑 안 · 안내 줄 · 대화 로그에 띄움. 결과는 방문자마다 정해짐 (Week2Temp).
        //   온도계 결과는 적외선 온도계 그림(04) 화면 색: 초록 정상 · 주황 정상 아님(40.0 미만) · 빨강 40.0 이상. 화면 숫자는 게임 글자.
        //   상자는 온도계 · 청진기가 있는 날만 테이블에 보임 (전에 도구 버튼이 그날부터 보이던 것과 같게 — 가정).
        //   그날 없는 도구는 상자 안에서 어둡게 덮고 "(준비 중)" (잠긴 검사 칸과 같은 방식 — 가정)
        Text _thermoText, _stethoText, _clock, _thermoLcd;
        Button _thermoBtn, _stethoBtn, _boxBtn, _thermoHot, _stethoHot;
        RectTransform _table, _toolBox, _boxArea;
        Image _thermoPic;
        GameObject _thermoLock, _stethoLock;
        Sprite _boxClosed, _boxOpen;
        readonly List<RectTransform> _tabSlots = new();
        bool ToolBoxOpen => _toolBox != null && _toolBox.gameObject.activeSelf;
        const string ThermoTitle = "온도계", StethoTitle = "청진기"; // C235: "(클릭: 다시 검사)" 안내 뺌

        RectTransform TableSlot(int i, string name, float aspect) => Ui.Fit(_table, name, NpcLayout.TableSlots[i].x, NpcLayout.TableSlots[i].y, NpcLayout.TableSlots[i].z, NpcLayout.TableSlots[i].w, aspect); // 자리 값: NpcLayout.TableSlots

        // C211 벽시계 시각: 게임에 시간 기능이 없어 근무 시작 08:00, 방문자 1명마다 30분 (가정 — 사용자 질문 기록함)
        const int ClockStartMin = 8 * 60, ClockStepMin = 30;
        static string ClockText(int visitor) { int m = ClockStartMin + visitor * ClockStepMin; return $"{m / 60 % 24:00}:{m % 60:00}"; }

        // C211 (12/20 사용자 요청 5): 범죄 DB 탭과 규칙 및 매뉴얼 탭 자리를 바꿈 → 주민등록 DB · 범죄 DB · 규칙 및 매뉴얼.
        //   주민등록 DB 자리는 그대로 (1일차는 빈 자리). 범죄 DB가 없는 날(1~8일차)은 매뉴얼이 두 번째 자리 (전과 같음)
        void LayoutTabs()
        {
            int slot = 1;
            foreach (int i in new[] { 2, 1 })
            {
                if (i >= _tabSlots.Count || !_termTabs[i].gameObject.activeSelf) continue;
                var r = _tabSlots[i];
                r.anchorMin = new Vector2(0.02f + slot * 0.33f, r.anchorMin.y);
                r.anchorMax = new Vector2(0.34f + slot * 0.33f, r.anchorMax.y);
                slot++;
            }
        }

        // 상자 그림(862×832) 속 도구 모양 (마우스를 받는 곳). 테두리 그림 toolbox_thermo_line · toolbox_stetho_line 과 같은 윤곽을 조금 넉넉히
        static readonly Vector2[] ThermoShape = { new(196, 336), new(300, 336), new(420, 356), new(420, 474), new(380, 496), new(318, 500), new(318, 540), new(264, 540), new(248, 636), new(180, 630), new(100, 616), new(130, 540), new(158, 460), new(150, 436) };
        static readonly Vector2[] StethoShape = { new(392, 540), new(392, 500), new(422, 456), new(470, 428), new(520, 424), new(526, 386), new(560, 366), new(640, 366), new(700, 378), new(756, 416), new(752, 470), new(702, 566), new(690, 606), new(646, 646), new(600, 654), new(594, 684), new(550, 684), new(544, 646), new(480, 628), new(462, 656), new(400, 662), new(356, 636), new(346, 590), new(362, 556) };

        void BuildToolBox(Transform npc, float tableTop)
        {
            _boxClosed = Ui.Art("toolbox_closed");
            _boxOpen = Ui.Art("toolbox_open");
            // 테이블 위 상자 (닫힘 그림). 누르면 열림 · 다시 누르면 닫힘
            var fit = TableSlot(0, "ToolBoxArea", _boxClosed != null ? _boxClosed.rect.width / _boxClosed.rect.height : 1.3f);
            _boxArea = (RectTransform)fit.parent;
            _boxBtn = Ui.Button(fit, "ToolBox", 0, 0, 1, 1, _boxClosed != null ? "" : "소품 상자", _boxClosed != null ? Color.white : new Color(0.3f, 0.25f, 0.2f), Color.white, 22,
                () => { if (_talking || _dimOn) { TalkBlocked(); return; } if (ToolBoxOpen) CloseToolBox(); else OpenToolBox(); Play(_tick); }); // C262: 스토리 대사 중에는 상자도 안 열림
            if (_boxClosed != null) { _boxBtn.image.sprite = _boxClosed; DestroyImmediate(_boxBtn.GetComponentInChildren<Text>().gameObject); }

            // 펼친 상자: 테이블 위 NPC 영역을 어둡게 덮고 열린 상자 그림 (862×832). 상자 밖(어두운 곳)을 누르면 닫힘
            var pop = Ui.Box(npc, "ToolBoxOpen", 0, tableTop, 1, 1, new Color(0f, 0f, 0f, 0.6f));
            _toolBox = pop.rectTransform;
            var closeBtn = pop.gameObject.AddComponent<Button>();
            closeBtn.transition = Selectable.Transition.None;
            closeBtn.onClick.AddListener(() => { CloseToolBox(); Play(_tick); });
            const float BW = 862f, BH = 832f;
            var bfit = Ui.Fit(pop.transform, "Box", 0.02f, 0.01f, 0.98f, 0.99f, BW / BH);
            if (_boxOpen != null) Ui.Picture(bfit, "Art", 0, 0, 1, 1, _boxOpen).raycastTarget = true; // C255: 도구 옆 빈 곳을 눌러도 상자가 닫히지 않게
            else Ui.Box(bfit, "Art", 0, 0, 1, 1, new Color(0.3f, 0.25f, 0.2f)).raycastTarget = false;
            // 그림 px 칸 (왼쪽 위 기준 x0, y0, x1, y1) → 비율 (y는 아래가 0)
            static Vector4 P(float x0, float y0, float x1, float y1) => new(x0 / BW, 1f - y1 / BH, x1 / BW, 1f - y0 / BH);
            // C255 (12/24 사용자): 마우스를 대면 네모 칸이 아니라 물건 윤곽을 따라 노란 테두리(toolbox_*_line, 열린 상자 그림에서 딴 것)만. 이름 글도 그때만 보임
            //   shape = 물건 모양 (그림 px). 마우스는 이 안에서만 받음
            Button Hot(string name, Vector4 r, Vector2[] shape, string lineArt, string title, Action use, out GameObject lockGo)
            {
                var b = Ui.Button(bfit, name, r.x, r.y, r.z, r.w, "", new Color(1f, 1f, 1f, 0f), Color.white, 20, () => use());
                b.transition = Selectable.Transition.None;
                b.gameObject.AddComponent<ShapeHit>().Points = shape.Select(p => new Vector2((p.x / BW - r.x) / (r.z - r.x), (1f - p.y / BH - r.y) / (r.w - r.y))).ToArray();
                DestroyImmediate(b.GetComponentInChildren<Text>().gameObject);
                // 도구 이름 · 클릭 안내: 상자 앞판 (도구 아래)
                Ui.Shrink(Ui.Label(b.transform, "Title", 0.02f, 0.0f, 0.98f, 0.2f, title, 24, Color.white, TextAnchor.MiddleCenter), 20).lineSpacing = Ui.Spacing(0.85f);
                var lk = Ui.Box(b.transform, "Lock", 0, 0, 1, 1, new Color(0f, 0f, 0f, 0.6f));
                lk.raycastTarget = false;
                Ui.Label(lk.transform, "Soon", 0, 0.4f, 1, 0.65f, "(준비 중)", 24, Soon, TextAnchor.MiddleCenter);
                lockGo = lk.gameObject;
                foreach (var t in b.GetComponentsInChildren<Text>()) t.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.85f);
                var la = Ui.Art(lineArt);
                var line = la != null ? Ui.Picture(bfit, name + "Line", 0, 0, 1, 1, la).gameObject : null;
                var hs = b.gameObject.AddComponent<HoverShow>();
                hs.Line = line; hs.Label = b.transform.Find("Title").gameObject;
                hs.Show(false);
                return b;
            }
            // 온도계 x 100~425 · 청진기 x 345~775 (천 위 y 340~680) + 그 아래 앞판 (y 700~790) = 이름 글
            _thermoHot = Hot("ToolThermo", P(100, 340, 425, 790), ThermoShape, "toolbox_thermo_line", ThermoTitle, UseThermometer, out _thermoLock);
            _stethoHot = Hot("ToolStetho", P(345, 350, 775, 790), StethoShape, "toolbox_stetho_line", StethoTitle, UseStethoscope, out _stethoLock);
            // 뚜껑 안 (y 40~330): 왼쪽 = 다시 잰 온도계 화면 (04 그림, 쓴 뒤에만), 오른쪽 = 결과 글
            var thermoArt = Ui.Art("thermo_normal");
            float ta = thermoArt != null ? thermoArt.rect.width / thermoArt.rect.height : 0.875f;
            var tfit = Ui.Fit(bfit, "ThermoReading", P(120, 30, 440, 335).x, P(120, 30, 440, 335).y, P(120, 30, 440, 335).z, P(120, 30, 440, 335).w, ta);
            _thermoPic = tfit.gameObject.AddComponent<Image>();
            _thermoPic.sprite = thermoArt;
            _thermoPic.raycastTarget = false;
            _thermoLcd = ThermoLcd(tfit, 20); // C266: 숫자가 색 화면 안에 (전: 24px, 좌우로 넘침)
            _thermoPic.gameObject.SetActive(false);
            Vector4 a = P(445, 60, 790, 185), s = P(445, 190, 790, 315);
            _thermoText = Ui.Shrink(Ui.Label(bfit, "ThermoResult", a.x, a.y, a.z, a.w, "", 26, Ui.Pick, TextAnchor.MiddleLeft, 4), 20);
            _stethoText = Ui.Shrink(Ui.Label(bfit, "StethoResult", s.x, s.y, s.z, s.w, "", 26, Ui.Pick, TextAnchor.MiddleLeft, 4), 20);
            foreach (var t in new[] { _thermoText, _stethoText }) { t.raycastTarget = false; t.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.9f); }
            pop.gameObject.SetActive(false);
            _boxArea.gameObject.SetActive(false);
        }

        void OpenToolBox()
        {
            if (_toolBox == null || !_boxArea.gameObject.activeSelf || Measuring) return;
            SetLog(false);
            _toolBox.gameObject.SetActive(true);
            if (_boxOpen != null) _boxBtn.image.sprite = _boxOpen;
        }

        void CloseToolBox()
        {
            if (_toolBox == null) return;
            foreach (var h in _toolBox.GetComponentsInChildren<HoverShow>(true)) h.Show(false); // C255
            _toolBox.gameObject.SetActive(false);
            if (_boxClosed != null) _boxBtn.image.sprite = _boxClosed;
        }

        // 새 방문자마다: 상자 닫음 · 결과 지움 · 그날 쓰는 도구만 누를 수 있음
        void BuildTools()
        {
            StopThermo(); // C260
            _thermoUsed = false;
            _boxArea.gameObject.SetActive(Day.Thermometer || Day.Stethoscope);
            _thermoBtn = Day.Thermometer ? _thermoHot : null;
            _stethoBtn = Day.Stethoscope ? _stethoHot : null;
            foreach (var (hot, on, lk, title) in new[] { (_thermoHot, Day.Thermometer, _thermoLock, ThermoTitle), (_stethoHot, Day.Stethoscope, _stethoLock, StethoTitle) })
            {
                hot.interactable = on;
                lk.SetActive(!on);
                // C226 (받은 QA 261222 버그 8): 그날 없는 도구는 상자에서 뺌 (전에는 어둡게 덮고 "(준비 중)"). 이름 · 클릭 칸 · 잠금 덮개 모두 숨김.
                //   열린 상자 그림(toolbox_open)에 청진기가 그려져 있어 그림 속 청진기는 남음 — 청진기 없는 상자 그림은 디자인 요청 필요
                hot.gameObject.SetActive(on);
                var tt = hot.transform.Find("Title")?.GetComponent<Text>();
                if (tt != null) tt.text = title;
            }
            _thermoText.text = _stethoText.text = "";
            _thermoPic.gameObject.SetActive(false);
            CloseToolBox();
            ShowTools();
        }

        // C156: 확대한 서류 그림의 테두리 바깥(투명한 곳)으로 아래 작은 서류가 비침 → 서류를 연 동안 숨기고 닫으면 다시 보임.
        //   C211: 온도계 · 청진기는 NPC 영역 테이블 위 상자로 옮겨 서류 아래에 없음
        void ShowTools()
        {
            // C235 (12/22 사용자 · 6차 회의 "서류를 펼칠 때 뒤 배경이 영향을 받지 않게"): 서류를 펼쳐도 탁자 위 서류는 원래 자리에 그대로 (펼친 서류만 위에 겹쳐 뜸)
            bool on = true;
            if (_tray != null) _tray.gameObject.SetActive(on);
        }

        // 온도계 화면 색 (04 그림): 정상 초록 · 40.0 이상 빨강 · 나머지 주황
        string ThermoArtName => Rules.TempNormal(V.BodyTempX10) ? "thermo_normal" : V.BodyTempX10 >= Week2Temp.KillFrom ? "thermo_fever" : "thermo_high";
        string ThermoNumber => (V.BodyTempX10 / 10f).ToString("0.0");
        void ShowThermoReading()
        {
            var s = Ui.Art(ThermoArtName);
            if (s != null) _thermoPic.sprite = s;
            _thermoLcd.text = ThermoNumber;
            _thermoPic.gameObject.SetActive(true);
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
            StartThermo(); // C260: 상자가 닫히고 재는 움직임. 결과는 ThermoResultShown
        }

        // 재는 움직임에서 숫자가 나올 때 (C260)
        void ThermoResultShown()
        {
            ShowToolResult("온도계로 다시 잰 체온", ThermometerResult(), _thermoText);
            ShowThermoReading(); // C211 온도계 그림 화면 색 · 숫자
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
            ShowToolResult(what, result, label);
        }

        void ShowToolResult(string what, string result, Text label)
        {
            if (label != null) label.text = (label == _thermoText ? "온도계: " : label == _stethoText ? "청진기: " : "") + result; // C211 상자 뚜껑 안 결과 글 (도구 이름을 붙임)
            _inspectLine.text = $"{what}: {result}";
            _inspectLine.color = Ui.Pick;
            LineKind(0);
            AddBubble(true, "플레이어", $"({what}) {result}");
            Play(_tick);
        }
    }
}
