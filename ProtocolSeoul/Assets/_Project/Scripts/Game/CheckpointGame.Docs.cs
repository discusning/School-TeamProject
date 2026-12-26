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
    // 서류: 작은 서류 · 펼친 서류 · 검역 소견서 양식 (C218에서 CheckpointGame.cs에서 옮김, 내용 그대로)
    public partial class CheckpointGame
    {
        // C235: 입성 사유서 종이 비율 (가로 1.42 : 세로 1 = 전에 펼친 사유서가 차지하던 서류 검토 칸 모양) · 글줄 위끝 (이름 · 사유 · 목적지)
        const float PermitAspect = 1.42f;
        static readonly float[] PermitRowTop = { 0.80f, 0.64f, 0.48f };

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
                // 제목: 회색 글줄 칸 가운데. C234: 전에는 칸 높이(약 15px)에 맞춰 11px로 줄임 → 20px 기준 이상 고정 (픽셀 글꼴 24px).
                //   글자가 회색 칸보다 조금 높아 위아래가 초록 띠(그림 y 60~195)에 걸침 — 띠 안에서 끝남
                var ptt = Ui.Label(card.transform, "Title", PassTitle.x, 1f - 195f / 1024f, PassTitle.z, 1f - 60f / 1024f, DocName(Doc.Pass), 20, Ui.Ink, TextAnchor.MiddleCenter);
                ptt.horizontalOverflow = HorizontalWrapMode.Overflow;
                // C235: 카드 아래 "클릭" 글 뺌 (조작 안내 글 없음)
                // C188 (4차 회의 버그 2): 작은 통행증에도 도장 이미지 (글줄 아래 · 물결선 위 오른쪽 빈 곳). 도장 없음(위조)이면 없음
                if (!V.PassMissing && !string.IsNullOrEmpty(V.Pass.Stamp)) AddStampArt(card.transform, 0.76f, 0.17f, 0.94f, 0.335f, 0.9f);
                AddDocDrag(card.gameObject, area, kind);
                return area;
            }
            // 통행증 칸은 왼쪽 큰 자리, 나머지 서류는 오른쪽에 나란히 (3장이면 폭을 줄임)
            float w = passArt != null && i > 0 ? (_docKinds.Count > 3 ? 0.145f : _docKinds.Count > 2 ? 0.2f : 0.22f) : 0.22f;
            float gap = _docKinds.Count > 3 ? 0.16f : _docKinds.Count > 2 ? 0.235f : 0.27f; // 4장 (10일차 정밀 검역 소견서, C146)
            float x0 = i == 0 ? (passArt != null ? 0.14f : 0.05f) : passArt != null ? 0.52f + (i - 1) * gap : 0.05f + i * 0.27f;
            // C276: 4장인 날(11일차~)은 사유서 자리를 넓혀 제목 "입성 사유서"가 종이 안에 들어오게 (소견서 · 사유서 · 정밀/심층)
            if (passArt != null && _docKinds.Count > 3 && i > 0) { w = i == 2 ? 0.185f : 0.14f; x0 = i == 1 ? 0.495f : i == 2 ? 0.645f : 0.84f; }
            var formArt = Ui.Art(ReceivedArt.CertForm);
            if (IsCert(kind) && formArt != null)
            {
                // C212: 03 검역 소견서 양식 (세로 그림). 같은 자리 안에 그림 비율대로. 단계(간이 · 정밀 · 심층)마다 종이 색 · 제목 막대 색이 다름
                int stage = CertStage(kind);
                var area = Ui.Rect(_tray, "SmallDoc" + i, x0, 0.08f, x0 + w, 0.86f);
                float formH = CertPaperH(kind);
                var fit = Ui.Fit(area, "Card", 0, 0, 1, 1, ReceivedArt.CertFormW / formH);
                var card = Ui.Button(fit, "Button", 0, 0, 1, 1, "", Color.white, Ui.Ink, 18, () => OpenDoc(k));
                if (CertShort(kind)) { card.image.color = Color.clear; CertShortPaper(card.transform, stage); } // C276 (버튼 그림 = 투명, 누르는 자리만)
                else { card.image.sprite = formArt; card.image.color = CertStageTint[stage]; }
                Destroy(card.GetComponentInChildren<Text>().gameObject);
                // C234: 제목 막대가 작아(화면 약 80×10px) "간이 검역 소견서"가 7px로 줄던 것 → 작은 소견서 막대에는 단계 이름("간이" · "정밀" · "심층")만 20px 기준 이상 (픽셀 글꼴 24px).
                //   C255 (12/24 사용자 "간이 글자 위치가 이상함"): 전에는 막대가 제목 칸의 왼쪽 2/3만 덮고 위로 밀려 뒤 회색 제목 칸이 삐져나옴
                //   → 그림 제목 칸(x 363~913 · y 323~392)과 같은 폭으로 다 덮고, 높이는 도장 아래(y 305) ~ 표 위(y 466) 사이. 글자는 막대 한가운데
                //   서류가 4장이라 종이가 더 작으면(정밀 소견서가 나오는 날) 글자 높이 24px은 남게 막대를 위아래로 조금 넓힘
                float half = Mathf.Max(76f, 12f * ReceivedArt.CertFormW / Mathf.Max(1f, w * _tray.rect.width));
                var tb = ReceivedArt.CertFormBox(new Vector4(ReceivedArt.CertFormTitle.x, 382f - half, ReceivedArt.CertFormTitle.z, 382f + half), formH);
                Ui.Box(card.transform, "TitleBar", tb.x, tb.y, tb.z, tb.w, CertStageBar[stage]).raycastTarget = false;
                var ctt = Ui.Label(card.transform, "Title", tb.x, tb.y, tb.z, tb.w, CertStageNames[stage], 20, Color.white, TextAnchor.MiddleCenter);
                ctt.horizontalOverflow = HorizontalWrapMode.Overflow;
                // C235: 그림 아래 "클릭" 글 뺌
                // C188: 도장이 없는 위조 소견서는 작은 소견서에서도 그림의 도장을 빈 종이 조각으로 덮음 (펼친 소견서와 같게)
                string st = kind == Doc.Detail ? V.Detail?.Stamp : kind == Doc.Deep ? V.Deep?.Stamp : V.Cert?.Stamp;
                if (string.IsNullOrEmpty(st)) CertStampCover(card.transform, stage, formH);
                AddDocDrag(card.gameObject, area, kind);
                return area;
            }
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
                // C235: 그림 아래 "클릭" 글 뺌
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
            if (kind == Doc.Permit)
            {
                // C235 (12/22 사용자): 탁자 위 입성 사유서가 펼친 모양과 달리 세로로 크게 나옴 → 펼친 사유서와 같은 비율(PermitAspect)의 작은 종이.
                //   다른 서류와 같은 자리 칸 안에 비율대로 (소견서 자리와 같은 폭). 제목 + 글줄 3개 (이름 · 사유 · 목적지 자리)
                var area = Ui.Rect(_tray, "SmallDoc" + i, x0, 0.08f, x0 + w, 0.86f);
                var fit = Ui.Fit(area, "Card", 0, 0, 1, 1, PermitAspect);
                var card = Ui.Button(fit, "Button", 0, 0, 1, 1, "", Ui.Paper, Ui.Ink, 18, () => OpenDoc(k));
                Destroy(card.GetComponentInChildren<Text>().gameObject);
                // 제목 20px 고정 (X23): 글자 칸이 종이 위쪽 띠라 줄 높이보다 낮음 → 칸 밖으로 넘쳐도 그림 (글자 모양은 띠 안)
                var ptl = Ui.Label(card.transform, "Title", 0.04f, 0.74f, 0.96f, 0.98f, DocName(kind), 20, Ui.Ink, TextAnchor.MiddleCenter, 0);
                ptl.verticalOverflow = VerticalWrapMode.Overflow; ptl.horizontalOverflow = HorizontalWrapMode.Overflow;
                var pl = Ui.Solid(Ui.Paper * 0.75f);
                for (int r = 0; r < 3; r++)
                {
                    float yc = 0.62f - r * 0.16f; // 펼친 사유서 글줄 3개와 같은 간격 (제목 띠 아래)
                    Ui.Box(card.transform, "Line" + r, 0.06f, yc - 0.035f, 0.94f, yc + 0.035f, pl).raycastTarget = false;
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
            string stampText = kind == Doc.Pass ? V.Pass.Stamp : kind == Doc.Cert ? V.Cert?.Stamp : kind == Doc.Detail ? V.Detail?.Stamp : kind == Doc.Deep ? V.Deep?.Stamp : null;
            if (kind != Doc.Permit && !string.IsNullOrEmpty(stampText)) Ui.Circle(t, "Stamp", 0.56f, 0.05f, 0.9f, 0.2f, new Color(0.7f, 0.12f, 0.1f, 0.75f));
            AddDocDrag(b.gameObject, b.image.rectTransform, kind);
            return b.image.rectTransform;
        }

        // 서류 끌어 옮기기 (4차 회의 261124 안건 2 "서류 드래그 이동 채택", C114): 누른 채 끌면 서류 검토 칸 안에서 옮겨지고 놓은 자리에 남음.
        //   짧게 누르면 지금처럼 확대. 내려오는 중 · 스토리 대사 중 · 겹친 창(정산 등) · 서류 확대 중에는 안 끌림. 새 방문자가 오면 칸을 새로 만들어 다시 위에서 내려옴
        // 집은 모습: 끄는 동안 GrabScale배 확대. C255 (12/24 사용자 "이동 상태가 테이블 UI와 아예 다름"): 서류 4종 모두 탁자 위 그림 그대로
        //   (통행증 = pass_card · 소견서 = cert_form · 사유서 = 탁자 · 펼침과 같은 1.42 종이). 받은 집기 그림 doc_grab_pass · cert · permit 은 안 씀 (파일은 남김)
        const float GrabScale = 1.15f;
        static string GrabKey(Doc d) => d switch { Doc.Pass => "pass", Doc.Cert => "cert", Doc.Detail => "detail", Doc.Deep => "deep", _ => "permit" };

        void AddDocDrag(GameObject handle, RectTransform target, Doc kind)
        {
            var hb = handle.GetComponent<Button>();
            if (hb != null)
            {
                // C258: 마우스를 대거나 눌러도 종이 색 그대로 (소견서 단계 색 유지). 올림 표시는 종이 바깥선을 따라 그린 노란 테두리만
                var cb = hb.colors; cb.highlightedColor = cb.pressedColor = cb.selectedColor = Color.white; hb.colors = cb;
                var hs = handle.AddComponent<HoverShow>();
                hs.Line = PaperLine(handle.transform, target, kind);
                hs.Show(false);
            }
            var d = handle.AddComponent<DragMove>();
            d.Target = target;
            d.Bounds = _desk; // C188 (4차 회의 버그 3): 서류 검토 칸 전체. 전에는 Tray(칸 아래 90%)까지만이라 위 10%가 투명 벽처럼 막힘
            d.GrabScale = GrabScale;
            d.CanDrag = () => _dropCo == null && _overlay == null && !DocOpen && !TalkBlocked();
            d.Dropped = () => Play(_tick);
        }

        // C258 (11/22 UI 제작 요청 "마우스 오버"): 작은 서류의 노란 바깥선. 받은 종이 그림은 그 그림에서 딴 윤곽 (pass_card_line · cert_form_line, 둘레 여백 12px 포함),
        //   사유서처럼 코드로 그린 네모 종이는 종이 바깥에 붙는 선 4개. 화면에서 약 4px
        const float PaperLineW = 4f, PaperLinePad = 12f;
        static readonly Color PaperLineColor = new Color32(255, 236, 130, 255); // 그림 윤곽 · 온도계 윤곽과 같은 노랑
        static GameObject PaperLine(Transform card, RectTransform target, Doc kind)
        {
            var parent = card == target ? card : card.parent; // 종이 그림과 같은 칸 (끌 때 함께 커짐)
            var img = card.GetComponent<Image>();
            string paper = img != null && img.sprite != null ? img.sprite.texture.name : null;
            var art = paper == "pass_card" || paper == ReceivedArt.CertForm ? Ui.Art(paper + "_line") : null;
            if (art != null)
            {
                float px = PaperLinePad / (art.rect.width - 2f * PaperLinePad), py = PaperLinePad / (art.rect.height - 2f * PaperLinePad);
                return Ui.Picture(parent, "HoverLine", -px, -py, 1f + px, 1f + py, art).gameObject;
            }
            var f = Ui.LineFrame(parent, "HoverLine", PaperLineW, PaperLineColor);
            var r = (RectTransform)f.transform;
            r.offsetMin = new Vector2(-PaperLineW, -PaperLineW); r.offsetMax = new Vector2(PaperLineW, PaperLineW);
            return f;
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
            if (_overlay != null || _talking || Measuring || !DocOpen || _docHome.HasValue) return;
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
            if (_rulePick != null) MarkRuleTargets(); // C255: 고른 매뉴얼 항목의 대상 칸을 새 칸에 다시 칠함
            if (_pickA == null || !IsDocSrc(_pickA.Src)) return;
            var again = _cells.FirstOrDefault(c => c.Src == _pickA.Src && c.Field == _pickA.Field);
            if (again == null) return;
            _pickA = again;
            Paint(again, 1);
        }

        void RebuildDocCells()
        {
            StopAiScan(); // C277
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
                    if (pv != null) pv.fontSize = pv.resizeTextMaxSize = Ui.Size(22); // 값 글자가 글줄 칸 테두리를 넘지 않는 크기 (26px이면 칸 위아래 선을 넘음)
                    // C234: 픽셀 글꼴은 한글 한 글자 폭 = 글자 크기 → 4글자 이름(주민번호 · 생년월일 · 범죄기록)이 이름 칸(약 75px)에서 3글자로 잘림.
                    //   이름 글자를 칸 나눔 선까지 넓히고 20px 한 줄 (모든 줄 같은 크기)
                    var pn = pc.Bg.transform.Find("Name")?.GetComponent<Text>();
                    if (pn != null && Ui.PixelFont) { pn.rectTransform.anchorMin = new Vector2(0f, pn.rectTransform.anchorMin.y); pn.rectTransform.offsetMin = new Vector2(0f, pn.rectTransform.offsetMin.y); pn.resizeTextForBestFit = false; pn.fontSize = 20; pn.horizontalOverflow = HorizontalWrapMode.Overflow; }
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
                stv.fontSize = Ui.Size(24); Ui.Shrink(stv, 20); // C234: 최소 12 → 20 (픽셀 글꼴에서 18px로 줄던 것)
                // C239 (C234 남은 문제): 원 안 글자 칸이 좁아 "제1선별/소 확인"처럼 낱말 중간에서 줄이 바뀜 → 낱말 단위 두 줄 ("제1선별소" / "확인"). 비교 값은 Inspector.Value라 그대로
                //   "제1선별소"(5글자 · 20px = 약 100px)도 원 안 칸(약 80px)보다 넓어 글자 칸을 도장 칸 가로 전체로 넓히고 줄은 낱말에서만 바뀌게 (가로 넘침 허용)
                if (!string.IsNullOrEmpty(p.Stamp))
                {
                    StampLines(stv, p.Stamp);
                    stv.lineSpacing = Ui.Spacing(0.85f);
                    sr.anchorMin = new Vector2(0f, 0.1f); sr.anchorMax = new Vector2(1f, 0.9f);
                }
                stv.gameObject.AddComponent<Outline>().effectColor = StampTextEdge; // C188: 도장 그림 위에서도 글자가 읽히게
                if (Day.PassAi) BuildAiButton(card); // C277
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
                st.fontSize = Ui.Size(28);
                if (Day.PassAi) BuildAiButton((RectTransform)t); // C277
            }
            else if (kind == Doc.Permit)
            {
                // 입성 사유서 (이름 · 사유 · 목적지). 목적지는 방문자가 말한 목적지와 대조 (대화 로그)
                var e = V.Permit;
                // C235: 펼친 사유서 = PermitAspect 비율 종이 (탁자 위 작은 사유서와 같은 비율). 종이 밖은 투명 → 탁자 위 다른 서류가 그대로 보임
                _docView.GetComponent<Image>().color = Color.clear;
                var card = Ui.Fit(t, "Card", 0, 0, 1, 0.9f, PermitAspect);
                Ui.Box(card, "Paper", 0, 0, 1, 1, Ui.Paper);
                Ui.Label(card, "Title", 0.03f, 0.88f, 0.97f, 0.99f, "입성 사유서", 24, Ui.Ink); // C165: 서류 탭 줄을 없애 제목을 다시 그림
                DocRowW(card, 0.03f, PermitRowTop[0], 0.97f, Source.EntryPermit, Field.Name, e.Name);
                DocRowW(card, 0.03f, PermitRowTop[1], 0.97f, Source.EntryPermit, Field.Reason, e.Reason);
                DocRowW(card, 0.03f, PermitRowTop[2], 0.97f, Source.EntryPermit, Field.Destination, e.Destination);
            }
            else if (IsCert(kind) && Ui.Art(ReceivedArt.CertForm) != null) BuildCertForm(t, kind); // C212: 03 양식
            else if (kind == Doc.Detail || kind == Doc.Deep)
            {
                // 정밀 · 심층 검역 소견서 (소견서 그림 cert_form이 없을 때만): 이름 · 검사날짜 · 도장. 채혈 · 폐활량은 LungNoise 규칙을 켠 날만 (C276)
                var d = kind == Doc.Deep ? V.Deep : V.Detail;
                var dsrc = kind == Doc.Deep ? Source.QuarantineDeep : Source.QuarantineDetail;
                bool lung = kind == Doc.Detail && Day.Has(ErrorKind.LungNoise);
                var detailArt = Ui.Art("doc_detail_cert");
                if (detailArt != null) Ui.Picture(t, "Art", 0, 0, 1, 1, detailArt).raycastTarget = false;
                Ui.Label(t, "Title", 0.03f, 0.88f, 0.75f, 0.99f, DocName(kind), 24, Ui.Ink); // C165: 서류 탭 줄을 없애 제목을 다시 그림
                DocRowW(t, 0.03f, 0.86f, 0.97f, dsrc, Field.Name, d.Name);
                DocRowW(t, 0.03f, 0.73f, 0.97f, dsrc, Field.TestDate, Fmt.Date(d.TestDate));
                if (lung) DocRowW(t, 0.03f, 0.60f, 0.97f, dsrc, Field.Blood, d.Blood);
                if (lung) DocRowW(t, 0.03f, 0.47f, 0.97f, dsrc, Field.Lung, d.Lung);
                MakeCell(t, 0.03f, 0.16f, 0.54f, 0.34f, dsrc, Field.Stamp, d.Stamp ?? "", Ui.Solid(Ui.Paper * 0.95f), new Color(0.7f, 0.12f, 0.1f), out var dst);
                dst.fontSize = Ui.Size(26);
                Ui.Shrink(Ui.Label(t, "Hint", 0.56f, 0.01f, 0.97f, 0.34f, $"오늘 {Fmt.Date(Day.Today)}\n검사날짜가 오늘이어야 유효{(lung ? "\n폐잡음이 애매하면 청진기로 다시 검사" : "")}", 20, Ui.Ink * 1.6f), 20); // C164: 18 → 20px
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
                    string soon = vit ? VitalsText(c, "\n") : CertLevelText(i, c);
                    float soonX = 0f;
                    if (!open)
                    {
                        // 자물쇠 그림 (원본 x 1104~1176 · y 253~335, 칸마다 같은 모양) → 아래 줄 왼쪽
                        var lockArt = Ui.ArtPart(ReceivedArt.Name("cert", ReceivedArt.Cert), 1104, 253, 72, 82);
                        if (lockArt != null) { Ui.Picture(box, "Lock", 0f, 0.04f, 0.13f, split - 0.02f, lockArt).preserveAspect = true; soonX = 0.16f; }
                        nameText.lineSpacing = Ui.Spacing(0.8f);
                    }
                    var soonText = Ui.Shrink(Ui.Label(box, "Soon", soonX, 0.02f, 1, split, soon, vit ? 26 : 20, open ? Ui.Light : Ui.Light * 0.8f, TextAnchor.MiddleLeft), 20);
                    if (vit) { nameText.color = Color.white; nameText.horizontalOverflow = HorizontalWrapMode.Overflow; soonText.lineSpacing = Ui.Spacing(0.85f); }
                    if (detailOpen)
                    {
                        nameText.color = Color.white;
                        foreach (var x in new[] { nameText, soonText }) { x.resizeTextForBestFit = false; x.fontSize = Ui.Size(20); x.lineSpacing = Ui.Spacing(0.75f); x.verticalOverflow = VerticalWrapMode.Overflow; }
                        nameText.rectTransform.anchorMax = new Vector2(1f, 1f);
                        soonText.rectTransform.anchorMin = new Vector2(0f, 0f);
                    }
                }
                // 6일차~ 세 번째 줄 = 체온 (2주차 원문 "체온확인"). 1~5일차는 검사 결과 그대로
                (Field f, string v)[] rows = { (Field.Name, c.Name), (Field.TestDate, Fmt.Date(c.TestDate)), Day.HasTemp ? (Field.Temp, Fmt.Temp(c.TempX10)) : (Field.TestResult, c.Result) };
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
                    nr.fontSize = nr.resizeTextMaxSize = Ui.Size(20);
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
                cst.fontSize = cst.resizeTextMaxSize = Ui.Size(26); cst.resizeTextMinSize = 20;
                StampLines(cst, c.Stamp);
                cst.lineSpacing = Ui.Spacing(0.85f);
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
                if (Day.HasTemp) DocRowW(t, 0.03f, 0.60f, 0.54f, Source.Quarantine, Field.Temp, Fmt.Temp(c.TempX10));
                else DocRowW(t, 0.03f, 0.60f, 0.54f, Source.Quarantine, Field.TestResult, c.Result);
                MakeCell(t, 0.03f, 0.2f, 0.54f, 0.38f, Source.Quarantine, Field.Stamp, c.Stamp, Ui.Solid(Ui.Paper * 0.95f), new Color(0.7f, 0.12f, 0.1f), out var st);
                st.fontSize = Ui.Size(26);
                Ui.Label(t, "Hint", 0.03f, 0.01f, 0.54f, 0.17f, CertHint, 18, Ui.Ink * 1.6f);
            }
        }

        // ───── C212 03 검역 소견서 양식 (사용자 12/20 "검역 소견서를 03 그림으로, 검역 단계마다 색을 다르게") ─────
        // 노션 배치안 261220: 서류 테이블 가운데 크게 · 사진 옆 제목 막대에 단계 이름 (예: 간이 검역 소견서) · 검사 날짜는 아래 서명줄 자리.
        // 줄 (위→아래, 노션 배치안 순서): 이름 · 생년월일 · 맥박 · 체온 · 혈압 (두 막대 = 수축기 / 이완기) · 빈 줄 · 결과 (정상 / 위험 네모). 정밀은 맥박 · 체온 · 혈압 자리에 채혈 · 폐활량
        // 단계 색 (가정): 간이 초록 · 정밀 파랑 · 심층 빨강. 종이는 옅게 곱하고 제목 막대는 진하게 칠함
        static readonly string[] CertStageNames = { "간이", "정밀", "심층" };
        static readonly Color[] CertStageTint = { new(0.86f, 1f, 0.86f), new(0.84f, 0.91f, 1f), new(1f, 0.84f, 0.82f) };
        static readonly Color[] CertStageBar = { new(0.2f, 0.45f, 0.22f), new(0.17f, 0.31f, 0.6f), new(0.62f, 0.15f, 0.13f) };
        static string CertTitle(int stage) => CertStageNames[stage] + " 검역 소견서";
        int _certStageOverride = -1; // 확인 실행 -certstage 0~2: 펼친 · 작은 소견서의 단계 색 · 제목만 바꿈 (정밀은 3주차~, 심층 서류는 아직 없음 → 색 확인용)
        int CertStage(Doc kind) => _certStageOverride >= 0 ? Mathf.Clamp(_certStageOverride, 0, 2) : kind == Doc.Deep ? 2 : kind == Doc.Detail ? 1 : 0;

        // C276 정밀 · 심층 소견서 종이: 채혈 · 폐활량 규칙(LungNoise)을 켜기 전까지 이름 · 생년월일 · 검사일 세 줄만 있는 짧은 종이 (같은 cert_form 그림의 위 · 아래 띠)
        static bool IsCert(Doc kind) => kind == Doc.Cert || kind == Doc.Detail || kind == Doc.Deep;
        bool CertShort(Doc kind) => kind == Doc.Deep || kind == Doc.Detail && !Day.Has(ErrorKind.LungNoise);
        float CertPaperH(Doc kind) => CertShort(kind) ? ReceivedArt.CertFormShortH : ReceivedArt.CertFormH;
        static void CertShortPaper(Transform card, int stage)
        {
            const float Y0 = ReceivedArt.CertCutY0, Y1 = ReceivedArt.CertCutY1, H = ReceivedArt.CertFormShortH;
            foreach (var (name, y, h, at) in new[] { ("PaperTop", 0f, Y0, 0f), ("PaperBottom", Y1, ReceivedArt.CertFormH - Y1, Y0) })
            {
                var part = Ui.ArtPart(ReceivedArt.CertForm, 0, (int)y, (int)ReceivedArt.CertFormW, (int)h);
                if (part != null) Ui.Picture(card, name, 0f, 1f - (at + h) / H, 1f, 1f - at / H, part).color = CertStageTint[stage];
            }
        }

        // 도장 글자: 낱말마다 한 줄 ("제1선별소" / "확인"). 칸보다 넓어도 낱말 중간에서 줄을 바꾸지 않음 (C239 통행증 · C252 소견서). 비교 값은 Inspector.Value라 그대로
        static void StampLines(Text t, string stamp)
        {
            t.text = (stamp ?? "").Replace(' ', '\n');
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
        }

        // 그림의 도장(빨간 원 + 십자)을 같은 그림의 빈 종이 조각으로 덮음 (단계 색도 같이 곱함)
        static void CertStampCover(Transform card, int stage, float h = ReceivedArt.CertFormH)
        {
            var bl = ReceivedArt.CertFormBlank;
            var blank = Ui.ArtPart(ReceivedArt.CertForm, (int)bl.x, (int)bl.y, (int)(bl.z - bl.x), (int)(bl.w - bl.y));
            if (blank == null) return;
            var s = ReceivedArt.CertFormStamp;
            var cv = ReceivedArt.CertFormBox(new Vector4(s.x - 4, s.y - 4, s.z + 4, s.w + 4), h);
            var img = Ui.Picture(card, "StampCover", cv.x, cv.y, cv.z, cv.w, blank);
            img.color = CertStageTint[stage];
        }

        void BuildCertForm(Transform t, Doc kind)
        {
            int stage = CertStage(kind);
            bool detail = kind != Doc.Cert, shortForm = CertShort(kind);
            var src = kind == Doc.Deep ? Source.QuarantineDeep : detail ? Source.QuarantineDetail : Source.Quarantine;
            var c = V.Cert; var d = kind == Doc.Deep ? V.Deep : V.Detail;
            float formH = CertPaperH(kind);
            _docView.GetComponent<Image>().color = Color.clear;
            // 세로 그림이라 펼친 칸 높이에 맞춤 (가운데). 양옆 빈 곳 왼쪽에 안내 글
            float half = 0.495f * formH / ReceivedArt.CertFormH; // 짧은 종이(C276)도 간이와 같은 배율
            var card = Ui.Fit(t, "Card", 0.2f, 0.5f - half, 0.8f, 0.5f + half, ReceivedArt.CertFormW / formH);
            if (shortForm) CertShortPaper(card, stage);
            else Ui.Picture(card, "Art", 0, 0, 1, 1, Ui.Art(ReceivedArt.CertForm)).color = CertStageTint[stage];
            Vector4 B(float x0, float y0, float x1, float y1) => ReceivedArt.CertFormBox(new Vector4(x0, y0, x1, y1), formH);
            // 제목 막대 (사진 옆): 단계 색으로 칠하고 흰 글자
            var tt = ReceivedArt.CertFormTitle;
            var tb = B(tt.x, tt.y, tt.z, tt.w);
            Ui.Box(card, "TitleBar", tb.x, tb.y, tb.z, tb.w, CertStageBar[stage]).raycastTarget = false;
            var tl = B(tt.x, tt.y - 23, tt.z, tt.w + 23); // 글자 줄 높이 자리 (막대 위아래로 조금 넓게)
            var title = Ui.Shrink(Ui.Label(card, "Title", tl.x, tl.y, tl.z, tl.w, CertTitle(stage), 26, Color.white, TextAnchor.MiddleCenter), 20);
            title.verticalOverflow = VerticalWrapMode.Overflow;
            // C226 (받은 QA 261222 버그 8): 사진 칸에 그림의 사람 모양 그림자 대신 방문자 사진 (임시 통행증 사진과 같은 얼굴). 칸 안쪽 회색 자리 x 97~328 · y 150~418
            {
                var face = V.Pass != null ? V.Pass.Photo : V.Face;
                var pb = B(97, 150, 328, 418);
                FaceView.Draw(Ui.Rect(card, "Photo", pb.x, pb.y, pb.z, pb.w), face, new Color(0.8f, 0.8f, 0.78f));
            }

            var barArt = Ui.ArtPart(ReceivedArt.CertForm, 130, 498, 160, 30); // 이름 칸 어두운 막대 (줄 0, 무늬 없는 가운데)
            Text Value(Transform parent, string name, float ax0, float ax1, string text, Color col, TextAnchor al)
            {
                var v = Ui.Shrink(Ui.Label(parent, name, ax0, -0.22f, ax1, 1.22f, text, 22, col, al), 20); // 22px: 낮은 줄(체온 · 혈압, 화면 약 28px)에서도 글자 줄 높이가 칸 안
                v.verticalOverflow = VerticalWrapMode.Overflow;
                return v;
            }
            // 줄 i 왼쪽 이름: 어두운 막대를 이름 칸 폭으로 넓혀 밝은 글자
            Text RowLabel(int i, string label)
            {
                float y0 = ReceivedArt.CertFormRowY0[i], y1 = ReceivedArt.CertFormRowY1[i], mid = (y0 + y1) / 2f;
                var lb = B(ReceivedArt.CertFormLabelX0 + 6, mid - 24, ReceivedArt.CertFormLabelX1 - 6, mid + 24);
                if (barArt != null) Ui.Picture(card, "LabelBar" + i, lb.x, lb.y, lb.z, lb.w, barArt).color = CertStageTint[stage];
                var ll = B(ReceivedArt.CertFormLabelX0, y0 - (y1 - y0) * 0.15f, ReceivedArt.CertFormLabelX1, y1 + (y1 - y0) * 0.15f); // 글자 칸은 줄 위아래로 15%씩 (글자 줄 높이 자리, 글자는 줄 가운데)
                return Ui.Shrink(Ui.Label(card, "Label" + i, ll.x, ll.y, ll.z, ll.w, label, 21, Ui.Light, TextAnchor.MiddleCenter), 20);
            }
            // 줄 i 오른쪽 값 칸 자리 · 검사 모드로 고를 수 있는 칸
            Vector4 RowBox(int i) => B(ReceivedArt.CertFormValueX0 + 8, ReceivedArt.CertFormRowY0[i], ReceivedArt.CertFormValueX1, ReceivedArt.CertFormRowY1[i]);
            FieldCell RowCell(int i, Field f) { var vb = RowBox(i); return MakeCell(card, vb.x, vb.y, vb.z, vb.w, src, f, null, new Color(1f, 1f, 1f, 0f), Ui.Ink, out _); }
            // 줄 i: 왼쪽 이름 + 오른쪽 값 칸. f가 있으면 검사 모드로 고를 수 있는 칸
            Transform Row(int i, string label, Field? f, string value)
            {
                var lt = RowLabel(i, label);
                lt.horizontalOverflow = HorizontalWrapMode.Overflow; lt.verticalOverflow = VerticalWrapMode.Overflow; // 줄이 낮은 칸(체온 · 혈압)에서 잘려 안 보이지 않게
                if (Ui.PixelFont) { lt.resizeTextForBestFit = false; lt.fontSize = 20; } // C234: 4글자 이름(생년월일)이 픽셀 글꼴 24px로 이름 칸(약 90px)을 넘음 → 이름은 모두 20px
                if (f == null)
                {
                    var vb = RowBox(i);
                    var box = Ui.Rect(card, "Row" + i, vb.x, vb.y, vb.z, vb.w);
                    if (value != null) Value(box, "Value", 0.06f, 0.98f, value, Ui.Ink, TextAnchor.MiddleLeft); // C242: 판정 전 값도 열린 값과 같은 글자색
                    return box;
                }
                var cell = RowCell(i, f.Value);
                if (value != null) Value(cell.Bg.transform, "Value", 0.06f, 0.98f, value, Ui.Ink, TextAnchor.MiddleLeft);
                return cell.Bg.transform;
            }
            string birth = V.Pass != null ? Fmt.Date(V.Pass.BirthDate) : "";
            if (!detail)
            {
                Row(0, "이름", Field.Name, c.Name);
                Row(1, "생년월일", Field.BirthDate, birth);
                // C242 (2026-12-22 사용자): 판정을 시작하기 전 날에도 "(준비 중)" 대신 숫자를 보임. 칸(Field)이 없어 검사 모드로 고를 수 없음 (맥박 9 · 체온 7 · 혈압 10일차~ 고를 수 있음)
                Row(2, "맥박", Day.HasPulse ? Field.Pulse : (Field?)null, Fmt.Pulse(c.Pulse));
                Row(3, "체온", Day.HasTemp ? Field.Temp : (Field?)null, Fmt.Temp(c.TempX10));
                // 혈압: 두 막대 (수축기 / 이완기). 칸은 혈압 하나 (판정은 수축기)
                {
                    var bp = Row(4, "혈압", Day.HasBp ? Field.BloodPressure : (Field?)null, null);
                    float vx0 = ReceivedArt.CertFormValueX0 + 8, vw = ReceivedArt.CertFormValueX1 - vx0;
                    Vector2 b1 = ReceivedArt.CertFormBp1, b2 = ReceivedArt.CertFormBp2;
                    Value(bp, "Value", (b1.x - vx0) / vw, (b1.y - vx0) / vw, c.Systolic > 0 ? c.Systolic.ToString() : "-", Ui.Ink, TextAnchor.MiddleCenter);
                    Value(bp, "Value2", (b2.x - vx0) / vw, (b2.y - vx0) / vw, c.Diastolic > 0 ? c.Diastolic.ToString() : "-", Ui.Ink, TextAnchor.MiddleCenter);
                }
                // 결과: 정상 · 위험 네모 (음성 = 정상에 V)
                {
                    RowLabel(6, "결과");
                    var cell = RowCell(6, Field.TestResult);
                    bool ok = c.Result == Rules.NegativeResult;
                    float vx0 = ReceivedArt.CertFormValueX0 + 8, vw = ReceivedArt.CertFormValueX1 - vx0;
                    foreach (var (box, txt, word, on) in new[] { (ReceivedArt.CertFormCheck1, ReceivedArt.CertFormCheckText1, "정상", ok), (ReceivedArt.CertFormCheck2, ReceivedArt.CertFormCheckText2, "위험", !ok) })
                    {
                        Value(cell.Bg.transform, word == "정상" ? "Value" : "Value2", (txt.x - vx0) / vw, (txt.y - vx0) / vw, word, Ui.Ink, TextAnchor.MiddleCenter);
                        if (!on) continue;
                        var mark = Ui.Label(cell.Bg.transform, "Check" + word, (box.x - 10 - vx0) / vw, 0f, (box.z + 10 - vx0) / vw, 1f, "V", 30, new Color(0.6f, 0.08f, 0.06f), TextAnchor.MiddleCenter);
                        mark.fontStyle = FontStyle.Bold;
                    }
                }
            }
            else
            {
                Row(0, "이름", Field.Name, d.Name);
                Row(1, "생년월일", Field.BirthDate, birth);
                if (!shortForm)
                {
                    Row(2, "채혈", Field.Blood, d.Blood);
                    Row(3, "폐활량", Field.Lung, d.Lung);
                }
            }
            // 검사일: C226 (받은 QA 261222 버그 8) 혈압 아래 이름 없는 빈 줄(줄 5)에 넣음. 전에는 표 아래 서명줄 (서명줄은 비움)
            Row(shortForm ? 2 : 5, "검사일", Field.TestDate, Fmt.Date(detail ? d.TestDate : c.TestDate));
            // 도장: 그림 도장은 빈 종이로 덮고, 도장이 있으면 도장 이미지(옅게) + 도장 글자 (위조 판정에 글자가 필요, C149 · C188과 같은 방식)
            string stampText = detail ? d.Stamp : c.Stamp;
            CertStampCover(card, stage, formH);
            var s = ReceivedArt.CertFormStamp;
            var sb2 = B(s.x, s.y, s.z, s.w);
            if (!string.IsNullOrEmpty(stampText)) AddStampArt(card, sb2.x, sb2.y, sb2.z, sb2.w, StampArtAlpha);
            var stb = B(s.x - 30, s.y + 5, Mathf.Min(s.z + 22, 967f), s.w - 5);
            var stampCell = MakeCell(card, stb.x, stb.y, stb.z, stb.w, src, Field.Stamp, null, new Color(1f, 1f, 1f, 0f), Ui.Ink, out _);
            var cst = Ui.Shrink(Ui.Label(stampCell.Bg.transform, "Value", 0f, 0f, 1f, 1f, stampText ?? "", 20, new Color(0.6f, 0.08f, 0.06f), TextAnchor.MiddleCenter), 20);
            // C252 (C249 QA): "제1선별 / 소 확인"처럼 낱말 중간에서 줄이 바뀜 → 통행증 도장과 같게 낱말 두 줄. 24px면 "제1선별소"가 종이 테두리에 닿아 20px 고정
            cst.resizeTextForBestFit = false; cst.fontSize = 20;
            cst.verticalOverflow = VerticalWrapMode.Overflow;
            StampLines(cst, stampText);
            cst.lineSpacing = Ui.Spacing(0.85f);
            cst.gameObject.AddComponent<Outline>().effectColor = StampTextEdge;
            // 안내: 소견서 왼쪽 빈 곳 (테이블 바탕 위 밝은 글자)
            string hintText = detail && !shortForm ? $"오늘 {Fmt.Date(Day.Today)}\n검사날짜가 오늘이어야 유효\n폐잡음이 애매하면 청진기로 다시 검사" : CertHint;
            var hint = Ui.Shrink(Ui.Label(t, "Hint", 0.01f, 0.02f, 0.245f, 0.6f, hintText, 22, Ui.Light, TextAnchor.LowerLeft), 20);
            hint.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.8f);
        }

        // 검역 소견서 아래 안내: "오늘 (날짜) / 오늘 검사한 소견서만 유효" (C207 초안 6-3 수정 문구). 규칙에 "오늘"이 없을 때만 "검사일 3일 이내"
        string CertHint => Day.CertToday
            ? $"오늘 {Fmt.Date(Day.Today)}\n오늘 검사한 소견서만 유효"
            : $"오늘 {Fmt.Date(Day.Today)}\n검사일 {Rules.QuarantineValidDays}일 이내만 유효";

        // 간이 칸 맥박 · 혈압 값. C242: 판정 전 날(맥박 9일차 · 혈압 10일차 전)에도 값을 보임 (전에는 "(준비 중)")
        string VitalsText(QuarantineCert c, string sep) =>
            $"맥박 {Fmt.Pulse(c.Pulse)}{sep}혈압 {c.BloodPressure}";

        // 검역 소견서 오른쪽 칸 (간이 · 정밀 · 심층). 간이 칸 = 맥박 · 혈압 값 (체온이 나오는 7일차~ 열림, C207).
        // 10일차~ 정밀 칸 = 별지 안내. 그 밖은 전처럼 "(준비 중)"
        string CertLevelText(int level, QuarantineCert c)
        {
            if (level == 0 && Day.HasVitals) return VitalsText(c, " · ");
            if (level == 1 && Day.HasDetail || level == 2 && Day.HasDeep) return "별지";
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
    }
}
