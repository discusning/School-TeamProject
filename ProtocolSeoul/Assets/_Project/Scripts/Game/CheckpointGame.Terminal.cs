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
    // 단말기: 주민등록 DB · 범죄 DB · 규칙 및 매뉴얼 · 대조 상호작용 · 항목 칸 (C218에서 CheckpointGame.cs에서 옮김, 내용 그대로)
    public partial class CheckpointGame
    {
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
            if (_termTab == 2 && !CrimeTabDay) _termTab = 0;
            if (_termTab == 1) { BuildManual(t); return; }
            if (_termTab == 2) { BuildCrimeDb(t); return; }
            var r = Record;
            if (r == null && !NoSearch && BuildDbNone(t, "이름 검색")) return; // C280: 결과 없음 = 범죄 DB와 같은 화면
            var dbArt = Ui.Art(r != null ? "db_found" : "db_search"); // 16번 그림 3상태 (C161). 옛 db_screen·db_none 은 안 씀
            if (dbArt != null)
            {
                BuildDbScreen(t, r, dbArt);
                return;
            }
            Ui.Label(t, "Search", 0.02f, 0.88f, 0.98f, 0.99f, $"이름 검색 > {(V.PassMissing ? "" : V.Pass.Name)}_", 22, Ui.TermText * 0.85f);
            if (r == null)
            {
                NoResultLabel(t);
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
                // C212: 범죄 이력 칸 없음 (범죄 이력은 범죄 DB 탭에서만, 사용자 12/20)
            }
            // C235: 아래 안내 글 "※ 멸망 전 서버 일부만 복구됨 — 사진은 등록 당시 모습" 뺌 (기획에 없는 부가 설명)
        }

        // 주민등록 DB 화면 그림 (16번, C161, 1448×1086) 3장: 정상 db_found · 잠금(검색 중) db_search · 결과 없음 db_noresult (BuildDbNone, C280)
        //   정상: 사진 칸 + 글줄 막대 4개. 잠금(검색 중) = 검색할 이름이 없는 스토리 인물 (빈 칸 그대로).
        //   C212 (사용자 12/20): 범죄 이력 칸 없음 (범죄 이력은 범죄 DB 탭에서만). 그림의 범죄 이력 칸 띠를 잘라 낸 짧은 그림(ReceivedArt.DbBandsC)으로 그려
        //   같은 단말기 칸에서 화면이 약 1.27배 커짐. 칸 자리는 ReceivedArt (원본 px → 짧은 그림 px). 글줄 값은 밝은 막대 위 어두운 글자, 검사 모드 고름·불일치는 막대 위 반투명 색
        static readonly Color DbBarInk = new(0.03f, 0.09f, 0.04f);
        static readonly Color[] DbBarTints = { new(1f, 1f, 1f, 0f), new(1f, 0.85f, 0.2f, 0.6f), new(1f, 0.4f, 0.3f, 0.65f) };
        const float DbAspectC = ReceivedArt.DbW / ReceivedArt.DbHC;
        // C167: 단말기 칸이 그림보다 넓으면 매뉴얼처럼 칸 가로 전체를 씀. 그림은 비율 그대로 가운데, 양옆은 그림 틀만 이어 붙임 (DbWideFrame). 돌려주는 값 = 그림 자리
        Transform DbScreenFrame(Transform t, string art, Vector4[] bands, int blankBand = -1)
        {
            float c0 = DbWideLeft(t, DbAspectC);
            Transform frame = t;
            if (c0 <= 0f) { frame = Ui.Fit(t, "ScreenBox", 0, 0, 1, 1, DbAspectC); c0 = 0f; }
            DbWideFrame(frame, art, c0, true, bands, blankBand);
            return Ui.Rect(frame, "Screen", c0, 0, 1f - c0, 1);
        }

        void DbSearchLabel(Transform scr, string title)
        {
            var sb = ReceivedArt.DbBoxC(ReceivedArt.DbSearch);
            Ui.Shrink(Ui.Label(scr, "Search", sb.x, sb.y, sb.z, sb.w, $"{title} > {(V.PassMissing ? "" : V.Pass.Name)}_", 26, Ui.TermText), 20);
        }

        // C280 (6차 회의 12/22 "주민등록 DB와 범죄 DB는 같은 방식 · 두 줄씩 띄우지 않음 · 결과 없을 때 표시 통일"): 두 DB의 결과 없음 화면.
        //   받은 결과 없음 그림(검색 칸 + 빈 화면)에 글 한 줄. 그림에 박힌 영어 "no result"는 글과 겹쳐 두 줄이 되므로 그 띠만 빈 바탕으로. 그림이 없으면 false
        bool BuildDbNone(Transform t, string title)
        {
            if (Ui.Art("db_noresult") == null) return false;
            var scr = DbScreenFrame(t, "db_noresult", ReceivedArt.DbBandsNone, 2);
            DbSearchLabel(scr, title);
            var nb = ReceivedArt.DbBoxC(ReceivedArt.DbNoneC);
            NoResultLabel(scr, nb.x, nb.y, nb.z, nb.w);
            return true;
        }

        void BuildDbScreen(Transform t, Resident r, Sprite screenArt)
        {
            var scr = DbScreenFrame(t, screenArt.texture.name, ReceivedArt.DbBandsC);
            // 원본 px 칸 → 짧은 그림 기준 비율 (범죄 이력 칸 띠보다 위인 칸만)
            Vector4 B(Vector4 px) => ReceivedArt.DbBoxC(px);
            DbSearchLabel(scr, "이름 검색");
            if (r == null) return; // 검색할 이름이 없는 스토리 인물: 빈 화면 (C151). 결과 없음은 BuildDbNone
            // 사진 칸: 그림의 모서리 꺾쇠 안쪽
            var pb = B(ReceivedArt.DbPhoto);
            var photo = MakeCell(scr, pb.x, pb.y, pb.z, pb.w, Source.Database, Field.Photo, null, new Color(1f, 1f, 1f, 0f), Ui.TermText, out _);
            FaceView.Draw(Ui.Rect(photo.Bg.transform, "Face", 0, 0, 1, 1, 6), r.Face, new Color(0.25f, 0.32f, 0.27f));
            AddFrame(photo, PhotoFrameArt); // 사진 칸 점선 틀 (24번, C123). 통행증과 같은 그림을 칸 크기에 맞춰 줄여 씀
            // 글줄 막대 4개 위에 이름 · 값 (막대 그림이 칸 바탕. 항목 칸 그림 cell_db_* 는 범죄 DB에만 씀, C258)
            (Field f, string v)[] rows = { (Field.Name, r.Name), (Field.ResidentId, r.ResidentId), (Field.BirthDate, BirthWithAge(r.BirthDate)), (Field.Address, r.Address) };
            for (int i = 0; i < rows.Length; i++)
            {
                float y = ReceivedArt.DbRowY[i], hh = ReceivedArt.DbRowHalf;
                var rb = B(new Vector4(ReceivedArt.DbRowX0, y - hh, ReceivedArt.DbRowX1, y + hh));
                var cell = MakeCell(scr, rb.x, rb.y, rb.z, rb.w, Source.Database, rows[i].f, rows[i].v, DbBarTints[0], DbBarInk, out var val);
                cell.Tints = DbBarTints;
                var name = cell.Bg.transform.Find("Name").GetComponent<Text>();
                name.color = new Color(0.12f, 0.26f, 0.1f);
                // 칸 안쪽 여백 없이 씀. C212: 막대가 커져(화면 약 31px) 글자 이름 22 · 값 26, 안 들어가면 20까지 줄임
                name.rectTransform.anchorMin = new Vector2(0.01f, 0f); name.rectTransform.anchorMax = new Vector2(0.29f, 1f);
                val.rectTransform.anchorMin = new Vector2(0.3f, 0f); val.rectTransform.anchorMax = new Vector2(0.995f, 1f);
                name.rectTransform.offsetMin = name.rectTransform.offsetMax = val.rectTransform.offsetMin = val.rectTransform.offsetMax = Vector2.zero;
                name.fontSize = name.resizeTextMaxSize = Ui.Size(22); val.fontSize = val.resizeTextMaxSize = Ui.Size(26);
                name.resizeTextMinSize = val.resizeTextMinSize = 20;
            }
            // C235: 아래 안내 글 "※ 멸망 전 서버 일부만 복구됨 — 사진은 등록 당시 모습" 뺌 (기획에 없는 부가 설명)
        }

        // C167: 주민등록 DB 그림(1448×1086)을 단말기 칸 높이에 맞췄을 때 남는 양옆 여백 (칸 폭 비율, 한쪽). 칸이 그림보다 넓지 않으면 0
        static float DbWideLeft(Transform t, float aspect = DbAspect)
        {
            var tr = ((RectTransform)t).rect;
            if (tr.height <= 1f) return 0f;
            float aw = tr.height * aspect;
            return tr.width > aw + 2f ? (1f - aw / tr.width) / 2f : 0f;
        }

        // C167: 주민등록 DB 그림 틀을 칸 가로 전체로 넓힘. 그림 조각은 모두 크기·비율 그대로 (칸 높이 기준), 늘리는 것은 글·칸이 없는 8px 세로줄 (틀 선 + 어두운 바탕)만.
        //   띠 3개 (ReceivedArt.DbBands): 띠마다 [왼쪽 끝 조각][늘린 세로줄][가운데 조각 (그림 자리 그대로)][늘린 세로줄][오른쪽 끝 조각]
        //   content = false 면 가운데 조각 없이 세로줄로 채움 (빈 틀, 범죄 DB 바탕)
        //   C280: blankBand = 가운데 조각 없이 채울 띠 번호 (결과 없음 화면의 영어 글자 띠)
        //   C212: bands를 주면 그 띠들을 위에서부터 이어 붙임 (주민등록 DB = 범죄 이력 칸 띠를 뺀 DbBandsC). 띠 높이 합이 칸 높이
        void DbWideFrame(Transform t, string art, float c0, bool content, Vector4[] bands = null, int blankBand = -1)
        {
            bands ??= ReceivedArt.DbBands;
            const float W = ReceivedArt.DbW, F = ReceivedArt.DbFill;
            float H = 0f;
            foreach (var bb in bands) H += bb.y - bb.x;
            float aw = 1f - 2f * c0;
            float S(float px) => px / W * aw; // 그림 px 폭 → 칸 폭 비율
            float oy = 0f; // 지금 띠가 놓이는 자리 (칸 위에서부터 그림 px)
            void Piece(string name, float sx0, float sx1, Vector4 b, float x0, float x1)
            {
                var sp = Ui.ArtPart(art, Mathf.RoundToInt(sx0), Mathf.RoundToInt(b.x), Mathf.RoundToInt(sx1 - sx0), Mathf.RoundToInt(b.y - b.x));
                if (sp == null) return;
                Ui.Picture(t, name, x0, 1f - (oy + b.y - b.x) / H, x1, 1f - oy / H, sp);
            }
            for (int i = 0; i < bands.Length; oy += bands[i].y - bands[i].x, i++)
            {
                var b = bands[i]; // y0, y1, 왼쪽 끝 x, 오른쪽 끝 x (원본 px)
                float xl = b.z, xr = b.w;
                Piece($"ArtL{i}", 0, xl, b, 0f, S(xl));
                Piece($"ArtR{i}", xr, W, b, 1f - S(W - xr), 1f);
                if (content && i != blankBand)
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
        // "검색 결과 없음" 안내 (주민등록 DB 그림 · 그림 없을 때 · 범죄 DB 같은 글, C218에서 3곳을 모음). 검색할 이름이 없는 스토리 인물은 빈 화면 (C151) → null
        // C250 (받은 QA 261222 윤신재 결정 1): 통행증을 안 낸 방문자는 조회할 것이 없음 (전에는 DB에 있는 주민인데 "등록되지 않은 이름"이라고 나옴)
        const string NoPassText = "조회할 통행증 없음";
        Text NoResultLabel(Transform t, float x0 = 0.05f, float y0 = 0.35f, float x1 = 0.95f, float y1 = 0.75f) =>
            NoSearch ? null : Ui.Label(t, "None", x0, y0, x1, y1, V.PassMissing ? NoPassText : "검색 결과 없음", 28, new Color(1f, 0.5f, 0.45f), TextAnchor.MiddleCenter);

        void BuildCrimeDb(Transform t)
        {
            var art = Ui.Art("term_crime_db");
            if (art == null && Record == null && !NoSearch && BuildDbNone(t, "범죄 DB 이름 검색")) return; // C280: 결과 없음 = 주민등록 DB와 같은 화면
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
                NoResultLabel(t);
                return;
            }
            bool crime = r.CriminalRecord != null;
            var red = new Color(1f, 0.5f, 0.45f);
            // C258: 항목 칸 = 받은 초록 칸 그림 cell_db_normal · pick · bad (기본 · 고름 노랑 · 불일치 빨강). 주민등록 DB 화면은 그대로
            // C167: 틀 안쪽이 낮아져 글줄 칸 높이 0.11 → 0.125 (글자 20px 유지)
            MakeCell(t, 0.02f, 0.725f, 0.98f, 0.85f, Source.Database, Field.Name, r.Name, Ui.Terminal * 2.2f, Ui.TermText, out _, DbCellArt);
            MakeCell(t, 0.02f, 0.585f, 0.98f, 0.71f, Source.Database, Field.CriminalRecord, crime ? r.CriminalRecord : "범죄 기록 없음", Ui.Terminal * 2.2f, crime ? red : Ui.TermText, out _, DbCellArt);
            // C212: 4~8일차 (범죄 DB 탭을 앞당겨 엶)는 죄명만. 처분 결과 · 폭력 사살 줄은 범죄DB 규칙이 켜진 9일차~
            bool full = Day.HasCrimeDb;
            if (full) MakeCell(t, 0.02f, 0.445f, 0.98f, 0.57f, Source.Database, Field.Disposition, crime ? r.Disposition ?? "-" : "-", Ui.Terminal * 2.2f, crime ? red : Ui.TermText, out _, DbCellArt);
            // C258: 그림의 칸 나눔 선(가로 0.225 ~ 0.25)에 글자가 붙지 않게 이름 · 값 자리를 칸 안쪽으로
            if (DbCellArt != null)
                foreach (var c in _cells.Where(c => c.Src == Source.Database))
                {
                    if (c.Bg.transform.Find("Name") is RectTransform n) { n.anchorMin = new Vector2(0.01f, 0f); n.anchorMax = new Vector2(0.225f, 1f); }
                    if (c.Bg.transform.Find("Value") is RectTransform v) v.anchorMin = new Vector2(0.262f, 0f);
                }
            // C255 (12/24 사용자): 아래 규칙 글 2줄(범죄 이력 거부 · 폭력 사살) 뺌. 같은 규칙은 매뉴얼의 "범죄 DB" · "방문자" 줄에 있음 (ManualItems)
        }

        // 규칙 및 매뉴얼: 오늘의 규칙 · 필수 제출 서류 목록은 지금 규칙에서 채움. 위조 판별 예시(5일차~)·검역 판독 기준(검역 소견서 나오는 날)은 원문 예시로 채움.
        void BuildManual(Transform t)
        {
            _ruleItems.Clear(); // C190: 고른 항목은 남김 (다시 그린 같은 항목 줄을 다시 노랗게, RuleClick)
            var manualArt = Ui.Art(ReceivedArt.Name("manual", ReceivedArt.Manual));
            if (manualArt != null) { BuildManualArt(t, manualArt); return; }
            // C213: 그림이 없을 때도 오늘의 규칙 + 부분 · 설명 · 판단 3칸 표 (줄마다 클릭해 대조)
            Ui.Shrink(Ui.Label(t, "Rules", 0.03f, 0.88f, 0.97f, 0.98f, "■ " + Day.RuleLine, 22, Ui.TermText, TextAnchor.MiddleLeft), 12);
            ManualTable(t, 0.03f, 0.02f, 0.97f, 0.87f, ManualItems(), NewManualRows());
        }

        // 확인 항목 (그날 규칙에 있는 것만). C213: 한 줄 = "부분 | 설명 | 판단"
        List<string> ManualChecks() => ManualItems().Select(x => x.text).ToList();

        // C213 (12/20 사용자): 매뉴얼 줄 = 부분 · 설명 · 판단 3칸. 화면 글에 괄호 없음. 머리 줄 없음
        public const string ManualSep = " | ";
        static string MRow(string part, string desc, string verdict) => part + ManualSep + desc + ManualSep + verdict;

        // C190 대조 상호작용: 확인 항목마다 대조할 때 켤 규칙 (name = 로그에 쓰는 짧은 이름)
        // C213: d = 그 일차 (비우면 오늘). 전날 줄과 비교해 그날 추가된 줄을 강조 (NewManualRows)
        List<(string text, string name, ErrorKind[] kinds)> ManualItems(DayConfig d = null)
        {
            d ??= Day;
            var a = new List<(string text, string name, ErrorKind[] kinds)>();
            void Add(string part, string desc, string verdict, string name, params ErrorKind[] kinds) => a.Add((MRow(part, desc, verdict), name, kinds));
            // 필수 제출 서류 = 서류가 없는지 대조
            var docs = new List<string> { "임시통행증" };
            if (d.HasCert) docs.Add("검역 소견서");
            if (d.HasPermit) docs.Add("입성 사유서");
            Add("필수 서류", docs.Count == 1 ? docs[0] + "이 없는가?" : string.Join(" · ", docs) + " 중 없는 것이 있는가?", "거부", "필수 제출 서류", Contrast.DocKinds);
            if (d.Has(ErrorKind.OutsiderAppearance)) Add("임시통행증", "얼굴에 이상한 부분이 있나?", "사살", "얼굴", ErrorKind.OutsiderAppearance);
            if (d.Has(ErrorKind.PassDateWrong)) Add("임시통행증", "날짜가 오늘인가?", "거부", "임시통행증 날짜", ErrorKind.PassDateWrong);
            if (d.Has(ErrorKind.AgeMismatch)) Add("임시통행증", "나이를 물어보고, 임시통행증의 나이와 일치하는가?", "거부", "나이", ErrorKind.AgeMismatch);
            if (d.Has(ErrorKind.SpokenNameMismatch)) Add("임시통행증", "말한 이름이 임시통행증의 이름과 일치하는가?", "거부", "말한 이름", ErrorKind.SpokenNameMismatch);
            if (d.Has(ErrorKind.PhotoMismatch)) Add("임시통행증", "실제 얼굴이 임시통행증의 사진과 같은가?", "거부", "사진", ErrorKind.PhotoMismatch);
            if (d.Has(ErrorKind.NotSeoul)) Add("임시통행증", "서울사람인가?", "거부", "서울 사람", ErrorKind.NotSeoul);
            // DB 대조: 주민번호 · 이름 · 주소 (+ 생년월일)
            if (d.HasDatabase) Add("주민등록 DB", "DB와 대조했을 때 문제가 없는가?", "거부", "DB 대조", ErrorKind.IdDigitMismatch, ErrorKind.BirthMismatch, ErrorKind.AddressMismatch);
            // C226 (받은 QA 261222 버그 1): 입성 사유서 이름 ↔ DB는 따로 줄 (전에는 DB 대조 줄에 묶여 매뉴얼에 안 보임)
            if (d.Has(ErrorKind.EntryNameMismatch)) Add("입성 사유서", "사유서 이름이 DB와 다른가?", "거부", "사유서 이름", ErrorKind.EntryNameMismatch);
            // C207 초안 6-3: "주민등록 DB에 없는 사람인가? → 제거" (처분 이름은 사살, 12/19 사용자 확정)
            if (d.Has(ErrorKind.NotInDatabase)) Add("주민등록 DB", "주민등록 DB에 없는 사람인가?", "사살", "DB 미등록", ErrorKind.NotInDatabase);
            // C213 사용자 예: "입성 사유서 | 입성 사유가 공격적인가? | 거부" (허용 사유 5개는 일차 안내에 그대로)
            if (d.Has(ErrorKind.EntryReasonDenied)) Add("입성 사유서", "입성 사유가 공격적인가?", "거부", "입성 사유", ErrorKind.EntryReasonDenied);
            if (d.Has(ErrorKind.EntryDestMismatch)) Add("입성 사유서", "사유서의 목적지가 방문자가 말한 목적지와 일치하는가?", "거부", "목적지", ErrorKind.EntryDestMismatch);
            // 위조 도장: 5일차 선별소 도장 · 6일차~ 검역 소견서 도장도 (C207). C213: 잠금 줄의 정상 도장 글은 이 줄로 옮김
            if (d.HasForgery) Add(d.Has(ErrorKind.CertStampForged) ? "임시통행증 · 검역 소견서" : "임시통행증",
                    (d.Has(ErrorKind.CertStampForged) ? "선별소 도장, 검역 소견서 도장이 위조되지 않았는가?" : "선별소 도장이 위조되지 않았는가?") + $" 정상 도장: 「{Rules.GenuineStamp}」",
                    "신고", "도장", ErrorKind.ForgedStamp, ErrorKind.CertStampForged, ErrorKind.DetailStampForged, ErrorKind.DeepStampForged); // C293: 정밀 · 심층 도장도 이 줄
            if (d.Has(ErrorKind.QuarantineExpired)) Add("검역 소견서", $"검사일이 오늘 기준 {Rules.QuarantineValidDays}일 이내인가?", "거부", "검역 소견서 검사일", ErrorKind.QuarantineExpired);
            // C212 · C213: 범죄 이력은 범죄 DB 탭(4일차~)에서 봄
            if (d.Has(ErrorKind.CriminalRecord)) Add("범죄 DB", "범죄 이력이 있는가?", "거부", "범죄 이력", ErrorKind.CriminalRecord);
            if (d.Has(ErrorKind.CertNameMismatch)) Add("검역 소견서", "검역 소견서 이름이 DB와 일치하는가?", "거부", "검역 소견서 이름", ErrorKind.CertNameMismatch);
            if (d.CertToday) Add("검역 소견서", "검역 소견서 검사일이 오늘인가?", "거부", "검역 소견서 검사일", ErrorKind.CertNotToday);
            // C207 초안 6-1 · 6-3: 체온 7일차~ · 맥박 9일차~ · 혈압 10일차~. C213: 기준 = 거부 줄 · 사살 줄 (잠금 줄에서 표로 옮김)
            if (d.HasTemp) { Add("검역 소견서", DayConfig.TempDenyRow, "거부", TempItem, ErrorKind.TempFever, ErrorKind.TempKill); Add("검역 소견서", DayConfig.TempKillRow, "사살", TempItem, ErrorKind.TempFever, ErrorKind.TempKill); }
            if (d.Thermometer)
            {
                Add("온도계", "체온 37.1 ~ 39.9일 때 1명당 1회 다시 잰 체온이 정상인가?", "통과", "온도계", ErrorKind.TempFever, ErrorKind.TempKill);
                Add("온도계", "다시 잰 체온이 그대로인가?", "거부", "온도계", ErrorKind.TempFever, ErrorKind.TempKill);
                Add("온도계", "다시 잰 체온이 40.0 이상인가?", "사살", "온도계", ErrorKind.TempFever, ErrorKind.TempKill);
            }
            if (d.HasPulse) { Add("검역 소견서", DayConfig.PulseDenyRow, "거부", PulseItem, ErrorKind.PulseDeny, ErrorKind.PulseKill); Add("검역 소견서", DayConfig.PulseKillRow, "사살", PulseItem, ErrorKind.PulseDeny, ErrorKind.PulseKill); }
            if (d.HasBp) { Add("검역 소견서", DayConfig.BpDenyRow, "거부", BpItem, ErrorKind.BpDeny, ErrorKind.BpKill); Add("검역 소견서", DayConfig.BpKillRow, "사살", BpItem, ErrorKind.BpDeny, ErrorKind.BpKill); }
            // C255 재작업: 판정은 DB 죄명이 아니라 첫마디 위협(Visitor.Violent)이라 부분 이름을 "범죄 DB" → "방문자"로
            if (d.HasCrimeDb) Add("방문자", "폭력적인 행동을 하는가?", "사살", "폭력적인 행동", ErrorKind.CriminalViolent);
            // C276 (3주차 원문): 정밀 · 심층 검역 소견서 = 있는가 · 이름이 DB와 일치 · 검사날짜가 오늘
            if (d.HasDetail)
            {
                Add("정밀 검역 소견서", (d.DetailSeoul ? "서울사람은" : "서울지역 외 사람은") + " 정밀 검역 소견서도 있는가?", "거부", "정밀 검역 소견서", ErrorKind.DetailMissing);
                Add("정밀 검역 소견서", "정밀 검역 소견서 이름이 DB와 일치하는가?", "거부", "정밀 검역 소견서 이름", ErrorKind.DetailNameMismatch);
                Add("정밀 검역 소견서", "정밀 검역 소견서 검사날짜가 오늘인가?", "거부", "정밀 검역 소견서 검사날짜", ErrorKind.DetailNotToday);
            }
            if (d.HasDeep)
            {
                Add("심층 검역 소견서", "서울지역 외 사람은 심층 검역 소견서도 있는가?", "거부", "심층 검역 소견서", ErrorKind.DeepMissing);
                Add("심층 검역 소견서", "심층 검역 소견서 이름이 DB와 일치하는가?", "거부", "심층 검역 소견서 이름", ErrorKind.DeepNameMismatch);
                Add("심층 검역 소견서", "심층 검역 소견서 검사날짜가 오늘인가?", "거부", "심층 검역 소견서 검사날짜", ErrorKind.DeepNotToday);
            }
            if (d.Stethoscope) Add("청진기", "폐잡음이 애매할 때 다시 검사해도 그대로인가?", "거부", "청진기", ErrorKind.LungNoise);
            return a;
        }

        // C213: 그날 추가된 매뉴얼 줄 (전날에 없던 줄 글). 1일차는 없음
        HashSet<string> NewManualRows()
        {
            if (_dayIndex <= 0 || _dayIndex >= _days.Count) return new HashSet<string>();
            var before = new HashSet<string>(ManualItems(_days[_dayIndex - 1]).Select(x => x.text));
            return new HashSet<string>(ManualItems().Select(x => x.text).Where(x => !before.Contains(x)));
        }

        // C213: 매뉴얼 표 — 줄마다 둥근 칸 3개 (부분 좁게 · 설명 넓게 · 판단 좁게), 머리 줄 없음. 20px 고정, 줄 바꿈 허용, 넘치면 휠 스크롤.
        //   그날 추가된 줄은 맨 위 (C235: 갈색 칠 · 밝은 글자 강조는 뺌 — 모든 줄 같은 색). 줄 아무 곳이나 클릭 = 대조 항목 고름 (C190)
        static readonly Color ManualCell = new(0.08f, 0.22f, 0.1f, 0.92f), ManualPartCell = new(0.12f, 0.3f, 0.14f, 0.95f), ManualNewCell = new(0.42f, 0.27f, 0.04f, 0.95f), ManualNewText = new(1f, 0.93f, 0.75f);
        void ManualTable(Transform parent, float x0, float y0, float x1, float y1, List<(string text, string name, ErrorKind[] kinds)> items, HashSet<string> fresh)
        {
            const int Size = 20;
            var view = Ui.Box(parent, "CheckView", x0, y0, x1, y1, new Color(0f, 0f, 0f, 0f)); // 투명 칸 = 휠 받는 자리
            view.gameObject.AddComponent<RectMask2D>();
            var content = Ui.Rect(view.transform, "Content", 0, 1, 1, 1);
            content.pivot = new Vector2(0.5f, 1f);
            var vlg = content.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.childControlWidth = vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            vlg.spacing = 6;
            vlg.padding = new RectOffset(2, 18, 4, 4); // 오른쪽 = 스크롤 막대 자리
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            // 그날 추가된 줄을 맨 위로 (표가 넘쳐도 탭을 열면 바로 보임). 나머지 순서는 그대로
            items = items.OrderBy(x => fresh != null && fresh.Contains(x.text) ? 0 : 1).ToList();
            for (int i = 0; i < items.Count; i++)
            {
                var p = items[i].text.Split(new[] { ManualSep }, StringSplitOptions.None);
                bool hot = fresh != null && fresh.Contains(items[i].text);
                var row = Ui.Box(content, "Row" + i, 0, 1, 1, 1, new Color(0f, 0f, 0f, 0f));
                var hlg = row.gameObject.AddComponent<HorizontalLayoutGroup>();
                hlg.spacing = 6;
                hlg.childControlWidth = hlg.childControlHeight = true;
                hlg.childForceExpandWidth = false;
                hlg.childForceExpandHeight = true;
                Text Cell(string name, string text, float flex, TextAnchor align, Color fill)
                {
                    var box = Ui.Box(row.transform, name + "Box", 0, 0, 1, 1, fill); // C235: 그날 추가 줄도 같은 색 (갈색 강조 뺌, 6차 회의 "DB 화면 통일")
                    box.sprite = Ui.RoundSprite();
                    box.type = Image.Type.Sliced;
                    box.raycastTarget = false;
                    var le = box.gameObject.AddComponent<LayoutElement>();
                    le.minWidth = 0; le.preferredWidth = 0; le.flexibleWidth = flex;
                    var cv = box.gameObject.AddComponent<VerticalLayoutGroup>();
                    cv.padding = new RectOffset(10, 10, 6, 6);
                    cv.childControlWidth = cv.childControlHeight = true;
                    cv.childForceExpandWidth = cv.childForceExpandHeight = true;
                    return Ui.Label(box.transform, $"Check{i}{name}", 0, 0, 1, 1, text, Size, Ui.TermText, align);
                }
                var a = Cell("Part", p.Length > 0 ? p[0] : "", 2.3f, TextAnchor.MiddleCenter, ManualPartCell);
                var b = Cell("Desc", p.Length > 1 ? p[1] : "", 6f, TextAnchor.MiddleLeft, ManualCell);
                var c = Cell("Verdict", p.Length > 2 ? p[2] : "", 1.2f, TextAnchor.MiddleCenter, ManualPartCell);
                RuleClick(row, items[i], a, b, c);
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(content);
            var sr = view.gameObject.AddComponent<ScrollRect>();
            sr.horizontal = false;
            sr.viewport = view.rectTransform;
            sr.content = content;
            sr.movementType = ScrollRect.MovementType.Clamped;
            sr.scrollSensitivity = 30;
            var track = Ui.Box(view.transform, "CheckBar", 0.985f, 0f, 1f, 1f, new Color(0.45f, 0.9f, 0.55f, 0.18f));
            var handle = Ui.Box(Ui.Rect(track.transform, "Area", 0, 0, 1, 1), "Handle", 0, 0, 1, 1, new Color(0.45f, 0.9f, 0.55f, 0.75f));
            var bar = track.gameObject.AddComponent<Scrollbar>();
            bar.handleRect = handle.rectTransform;
            bar.targetGraphic = handle;
            bar.direction = Scrollbar.Direction.BottomToTop;
            sr.verticalScrollbar = bar;
            sr.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            sr.verticalNormalizedPosition = 1f;
        }

        // ───────────── 대조 상호작용 (4차 회의 261201 안건 3, C190) ─────────────
        // 검사 모드에서만 (C255). 매뉴얼 항목(글줄)을 클릭 → 그 항목이 보는 서류 테두리 · 칸만 노랗게 → 테이블 아무 곳이나 클릭 → 안내 줄 + 대화 로그에 "~가 없다" · "~가 다르다" · "이상 없다".
        // 같은 항목을 다시 누르면 취소. 새 방문자가 오면 선택이 풀림 (단말기 탭을 바꿔도 남음 — DB를 보고 와서 테이블을 눌러도 됨).
        // 판정은 Core/Contrast.cs (Rules.Judge를 그 항목 규칙만 켜서 부름)
        // 서류 누락 반응 3종(추가 제출 · 난동 · 돌아감)은 대화 시스템 설계 뒤 (넣지 않음)
        // C213: 한 줄 = 3칸 글자 (Labels). 고르면 3칸 모두 노랗게
        class RuleItem
        {
            public string Name, Row; public ErrorKind[] Kinds; public Text[] Labels; public Color[] Normals; public Graphic Hit;
            public Text Label => Labels.Length > 0 ? Labels[0] : null;
            public void Paint(bool on) { for (int i = 0; i < Labels.Length; i++) if (Labels[i] != null) Labels[i].color = on ? Ui.Pick : Normals[i]; }
        }
        readonly List<RuleItem> _ruleItems = new();
        RuleItem _rulePick;
        Image _contrastCatch; // 테이블 위 투명 칸 (항목을 고른 동안만 켜짐, 클릭 = 테이블 클릭). C255: 색 없음 — 강조는 대상 서류 테두리 · 대상 칸에만 (MarkRuleTargets)
        readonly List<FieldCell> _ruleMarks = new();      // 고른 항목 때문에 노랗게 칠한 칸
        readonly List<GameObject> _ruleFrames = new();    // 고른 항목 때문에 테두리를 그린 작은 서류
        public const string ContrastTag = "[대조]";

        bool StethoUsed => _stethoText != null && !string.IsNullOrEmpty(_stethoText.text);

        void RuleClick(Text tx, (string text, string name, ErrorKind[] kinds) item) => RuleClick(tx, item, tx);

        // hit = 클릭 받는 칸 (C213: 표 한 줄 전체), labels = 고르면 노랗게 될 글자
        void RuleClick(Graphic hit, (string text, string name, ErrorKind[] kinds) item, params Text[] labels)
        {
            if (hit == null) return;
            var it = new RuleItem { Name = item.name, Row = item.text, Kinds = item.kinds, Hit = hit, Labels = labels, Normals = labels.Select(l => l.color).ToArray() };
            hit.raycastTarget = true;
            var b = hit.gameObject.AddComponent<Button>();
            b.transition = Selectable.Transition.None;
            b.onClick.AddListener(() => PickRule(it));
            _ruleItems.Add(it);
            // 항목을 고른 채 단말기 탭을 바꿨다 돌아오면 같은 항목 줄을 다시 고른 상태로 (같은 이름 줄이 여럿이면 같은 글 줄)
            if (_rulePick != null && _rulePick.Name == it.Name && (_rulePick.Row == null || _rulePick.Row == it.Row)) { _rulePick = it; it.Paint(true); }
        }

        void ClearRulePick()
        {
            if (_rulePick != null) _rulePick.Paint(false);
            _rulePick = null;
            if (_contrastCatch != null) _contrastCatch.gameObject.SetActive(false);
            UnmarkRuleTargets();
        }

        // C255: 매뉴얼 항목이 보는 서류 · 칸 (대조할 때 노랗게 되는 곳). 서류가 없는지 보는 항목은 칸 없이 서류만
        //   doc이 null이면 서류를 보지 않는 항목 (C259 폭력적인 행동 = 방문자의 말, SpeechRule)
        static (Doc? doc, Field[] fields) RuleTarget(ErrorKind k) => k switch
        {
            ErrorKind.OutsiderAppearance or ErrorKind.PhotoMismatch => (Doc.Pass, new[] { Field.Photo }),
            ErrorKind.PassDateWrong => (Doc.Pass, new[] { Field.IssueDate, Field.Today }),
            ErrorKind.AgeMismatch or ErrorKind.BirthMismatch => (Doc.Pass, new[] { Field.BirthDate }),
            ErrorKind.SpokenNameMismatch or ErrorKind.NotInDatabase => (Doc.Pass, new[] { Field.Name }),
            ErrorKind.IdDigitMismatch => (Doc.Pass, new[] { Field.ResidentId }),
            ErrorKind.NotSeoul or ErrorKind.AddressMismatch => (Doc.Pass, new[] { Field.Address }),
            ErrorKind.CriminalRecord => (Doc.Pass, new[] { Field.CriminalRecord }),
            ErrorKind.CriminalViolent => (null, new Field[0]), // C259: 판정은 첫마디 위협(Visitor.Violent) → 통행증 범죄기록 칸이 아니라 방문자의 말
            ErrorKind.ForgedStamp => (Doc.Pass, new[] { Field.Stamp }),
            ErrorKind.EntryMissing => (Doc.Permit, new Field[0]),
            ErrorKind.EntryNameMismatch => (Doc.Permit, new[] { Field.Name }),
            ErrorKind.EntryReasonDenied => (Doc.Permit, new[] { Field.Reason }),
            ErrorKind.EntryDestMismatch => (Doc.Permit, new[] { Field.Destination }),
            ErrorKind.QuarantineMissing => (Doc.Cert, new Field[0]),
            ErrorKind.CertNameMismatch => (Doc.Cert, new[] { Field.Name }),
            ErrorKind.QuarantineExpired or ErrorKind.CertNotToday => (Doc.Cert, new[] { Field.TestDate, Field.Today }),
            ErrorKind.CertStampForged => (Doc.Cert, new[] { Field.Stamp }),
            ErrorKind.TempFever or ErrorKind.TempKill or ErrorKind.TempRecheckKill => (Doc.Cert, new[] { Field.Temp }),
            ErrorKind.PulseDeny or ErrorKind.PulseKill => (Doc.Cert, new[] { Field.Pulse }),
            ErrorKind.BpDeny or ErrorKind.BpKill => (Doc.Cert, new[] { Field.BloodPressure }),
            ErrorKind.DetailMissing => (Doc.Detail, new Field[0]),
            ErrorKind.DetailNameMismatch => (Doc.Detail, new[] { Field.Name }),
            ErrorKind.DetailNotToday => (Doc.Detail, new[] { Field.TestDate, Field.Today }),
            ErrorKind.DetailStampForged => (Doc.Detail, new[] { Field.Stamp }),
            ErrorKind.DeepStampForged => (Doc.Deep, new[] { Field.Stamp }),
            ErrorKind.LungNoise => (Doc.Detail, new[] { Field.Lung }),
            ErrorKind.DeepMissing => (Doc.Deep, new Field[0]),
            ErrorKind.DeepNameMismatch => (Doc.Deep, new[] { Field.Name }),
            ErrorKind.DeepNotToday => (Doc.Deep, new[] { Field.TestDate, Field.Today }),
            _ => (Doc.Pass, new Field[0]),
        };

        // C259: 방문자의 말을 보는 항목을 골랐는가. 강조 · 대조하는 곳 = 대화창(떠 있을 때) · 대화 로그의 방문자 말풍선
        bool SpeechRule => _rulePick != null && Day.Has(ErrorKind.CriminalViolent) && _rulePick.Kinds.Contains(ErrorKind.CriminalViolent);

        // 대화창이 사라지거나 대화 로그를 여닫을 때 강조 자리를 다시 맞춤
        void RefreshSpeechMarks() { if (SpeechRule) MarkRuleTargets(); }

        // 대화창이 보이면 대화창 테두리, 로그를 열면 그 말풍선, 둘 다 안 보이면 대화 로그 책 테두리 (로그를 열면 그 말이 있음)
        void MarkSpeech()
        {
            foreach (var c in _cells.Where(c => c.Src == Source.Log && c.Bg != null)) { Paint(c, 1); _ruleMarks.Add(c); }
            if (LogOpen) { if (!IsStory(V)) _logScroll.verticalNormalizedPosition = 1f; } // 첫마디는 로그 맨 위. 대조 줄이 쌓여 밀려 올라가도 보이게
            else _ruleFrames.Add(Ui.LineFrame(_bubble.activeSelf ? _speech.transform.parent : _logBook.transform, "PickFrame", 4f, Ui.Pick));
        }

        // 고른 항목의 대상만 강조: 탁자 위 그 서류의 테두리 + 펼친 서류 · 부스 초상 · 날짜 칸 중 그 항목이 보는 칸
        void MarkRuleTargets()
        {
            UnmarkRuleTargets();
            if (_rulePick == null) return;
            var targets = _rulePick.Kinds.Where(k => Day.Has(k) || k == ErrorKind.PassMissing).Select(RuleTarget).ToList();
            for (int i = 0; i < _docKinds.Count && i < _smallDocs.Count; i++)
            {
                if (!targets.Any(x => x.doc == _docKinds[i])) continue;
                var card = _smallDocs[i].GetComponentInChildren<Button>();
                if (card != null) _ruleFrames.Add(Ui.LineFrame(card.transform, "PickFrame", 4f, Ui.Pick));
            }
            bool Hit(FieldCell c) => c?.Bg != null && targets.Any(x => x.fields.Contains(c.Field) && (c.Src switch
            {
                Source.TravelPass => x.doc == Doc.Pass,
                Source.Quarantine => x.doc == Doc.Cert,
                Source.QuarantineDetail => x.doc == Doc.Detail,
                Source.QuarantineDeep => x.doc == Doc.Deep,
                Source.EntryPermit => x.doc == Doc.Permit,
                Source.Booth or Source.TopDate => true,
                _ => false,
            }));
            foreach (var c in AllCells.Where(Hit).ToList()) { Paint(c, 1); _ruleMarks.Add(c); }
            if (SpeechRule) MarkSpeech();
        }

        void UnmarkRuleTargets()
        {
            foreach (var c in _ruleMarks) Paint(c, 0);
            _ruleMarks.Clear();
            foreach (var g in _ruleFrames) if (g != null) Destroy(g);
            _ruleFrames.Clear();
        }

        void PickRule(RuleItem it)
        {
            if (_overlay != null || TalkBlocked()) return;
            if (!_inspect) return; // C255 (12/24 사용자): 검사 모드는 Space · 검사 모드 버튼으로만 켜짐. 꺼져 있으면 매뉴얼 글을 눌러도 아무 일 없음
            bool same = _rulePick == it;
            ClearRulePick();
            foreach (var c in AllCells) Paint(c, 0);
            _pickA = null; // 고르던 칸 비교는 풀림
            _inspectLine.color = Ui.Pick;
            LineKind(0);
            if (same) { _inspectLine.text = ""; return; }
            _rulePick = it;
            it.Paint(true);
            _contrastCatch.gameObject.SetActive(true);
            _contrastCatch.transform.SetAsLastSibling();
            MarkRuleTargets();
            _inspectLine.text = $"「{it.Name}」 선택"; // C235: 조작 안내 뺌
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

        // 대조 항목 이름 (로그에 씀). C213: 체온 · 맥박 · 혈압 기준은 표 줄 (잠금 줄 글자 없음)
        const string TempItem = "체온";
        const string PulseItem = "맥박", BpItem = "혈압";

        // 규칙 및 매뉴얼 그림 (17번, C128, 1448×1086 불투명 그대로): 단말기 칸 안에 그림 비율대로, 글자는 그림 자리대로 (원본 px)
        //   manual 1·2: 머리 칸 2개 (도장 아이콘 y 77~197 · 달력 아이콘 y 458~578), 글머리 3개씩, 잠금 줄 2개 (y 830~925 · 942~1035)
        //   manual 3·4: 머리 칸 1개 (y 77~197), 글머리 6개, 잠금 줄 2개 (같음)
        //   C213 (12/20 사용자): 머리 칸 1 = 오늘의 규칙 (그대로). 그 아래 = 부분 · 설명 · 판단 3칸 표 (ManualTable, 머리 줄 없음, 그날 추가된 줄 강조).
        //   C255 (12/24 사용자): 그림 아래 자물쇠 줄 2개를 덮개로 가리고 표를 그 자리까지 내림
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
            var headInk = new Color(0.92f, 1f, 0.86f);
            // C255: 오늘의 규칙 글이 길어져 두 줄이 띠(y 77~198) 위아래에 닿음 → 띠를 같은 그림 조각으로 위아래로 조금 키움 (y 64~212)
            string mart = ReceivedArt.Name("manual", ReceivedArt.Manual);
            foreach (var (x0, x1) in new[] { (44, 232), (232, 1404) })
            {
                var strip = Ui.ArtPart(mart, x0, 74, x1 - x0, 127);
                if (strip != null) Ui.Picture(scr, "HeadStrip", X(x0), 1f - 212f / H, X(x1), 1f - 62f / H, strip);
            }
            // 머리 칸 = 오늘의 규칙 (C164: 두 줄까지, 글자 최소 20px)
            if (wide) TwoLines(Put("Rule", 262, 70, 1395, 204, Day.RuleLine, 24, headInk, 20), (X(1395) - X(262)) * sw);
            else Put("Rule", 262, 85, 1390, 190, Day.RuleLine, 24, headInk);
            // 그림의 글머리(초록 네모) · 두 묶음 그림의 아래 머리 칸은 같은 그림 빈 바탕 조각으로 덮음 → 표만 보임
            string mname = ReceivedArt.Name("manual", ReceivedArt.Manual);
            var cover = Ui.ArtPart(mname, 300, 230, 1000, 540);
            if (cover != null) Ui.Picture(scr, "BulletCover", X(60), 1f - 800f / H, X(1404), 1f - 214f / H, cover);
            // C255: 가름줄 · 자물쇠 줄 2개 (y 805~1040)도 같은 바탕 조각으로 덮음
            var cover2 = Ui.ArtPart(mname, 300, 520, 1000, 250);
            if (cover2 != null) Ui.Picture(scr, "BulletCoverLock", X(36), 1f - 1044f / H, X(1412), 1f - 796f / H, cover2);
            ManualTable(scr, X(70), 1f - 1036f / H, X(1400), 1f - 220f / H, ManualItems(), NewManualRows());

            // C164: 20px 한 줄에 다 들어가면(width 안) 그대로 칸에 맞춰 줄임(최대 처음 크기), 아니면 20px 고정 두 줄.
            //   두 줄은 줄 간격을 좁히고 글자 칸 여백을 없앰 (칸은 그림 띠보다 조금 크게 잡아 둠. 글자는 가운데라 그림 띠 안에 보임)
            void TwoLines(Text tx, float width)
            {
                tx.horizontalOverflow = HorizontalWrapMode.Overflow;
                int keep = tx.fontSize; tx.fontSize = Ui.Size(20); tx.resizeTextForBestFit = false;
                float need = tx.preferredWidth;
                tx.horizontalOverflow = HorizontalWrapMode.Wrap;
                if (width > 0f && need <= width - 4f) { tx.fontSize = keep; Ui.Shrink(tx, 20); return; }
                tx.resizeTextForBestFit = false;
                tx.verticalOverflow = VerticalWrapMode.Overflow;
                tx.lineSpacing = Ui.Spacing(0.75f);
                tx.rectTransform.offsetMin = tx.rectTransform.offsetMax = Vector2.zero;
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
    }
}
