using UnityEngine;

namespace ProtocolSeoul.Game
{
    // 11/29 받은 그림 중 C123에서 뺀 것 (C128). 사용자 결정 11/30: 받은 그대로 넣고 12/01 회의 뒤 고침.
    // 같은 항목이 여러 장 온 것은 여기 숫자 하나만 바꾸면 다른 그림으로 바뀜 (파일은 Art/UI/Resources/UI, 원본 그대로 이름만 영문).
    public static class ReceivedArt
    {
        // ───── 택일 (가정) ─────
        public const int Dialog = 1;   // 07 대화창: 1 꼬리 왼쪽 위 (dialog_1) · 2 꼬리 오른쪽 아래 (dialog_2)
        public const int Cert = 1;     // 12 검역 소견서: 1 (cert_1) · 2 전체 반투명 (cert_2)
        public const int Manual = 4;   // 17 규칙 및 매뉴얼: 1·2 두 묶음 글머리 3개씩(1은 회색 글줄 표시) · 3·4 한 묶음 글머리 6개(3은 회색 글줄 표시) (manual_N)
        public const int TermTab = 2;  // 15 단말기 탭: 1 회색 글줄 표시 · 2 빈 칸 (term_tab_N)
        public const int NextBtn = 2;  // 23 다음 방문자 버튼: 1 회색 글줄 표시 · 2 빈 칸 (btn_next_N)
        public const int DayStart = 2; // 25 하루 시작 창: 1 회색 글줄 표시 · 2 빈 칸 (day_start_N)
        public const int DocTab = 2;   // 10 서류 탭 (C161): 1 회색 글줄 표시 · 2 빈 칸 (doc_tab_N). 활성 탭 그림(doc_tab_on)이 빈 칸이라 같은 모양 (가정)

        // ───── 10 서류 탭 (C161). 미제출 활성·비활성 그림은 안 씀 (11/23: 안 낸 서류는 칸 없음) ─────
        // doc_tab_N (2172×724): 탭 4개 + 받침. 비활성 탭 = 두 번째 탭 한 칸, 받침 = 앞판 (양 끝 막이 포함). 가로로 늘릴 때 양옆 테두리는 지킴
        public static readonly RectInt DocTabOff = new(596, 262, 498, 186), DocTabShelf = new(20, 440, 2132, 82);
        public static readonly Vector4 DocTabOffBorder = new(40, 0, 40, 0), DocTabShelfBorder = new(110, 0, 110, 0);
        // doc_tab_on (1774×887, 서류 활성화): 그림 범위 x 150~1625 · y 155~745
        public static readonly RectInt DocTabOn = new(150, 155, 1475, 590);
        public static readonly Vector4 DocTabOnBorder = new(140, 0, 140, 0);

        // ───── 16 주민등록 DB (C161, 1448×1086 불투명 3장): 정상 db_found · 잠금(검색 중) db_search · 결과 없음 db_noresult ─────
        // 칸 자리 (원본 왼쪽 위 기준 px, x0, y0, x1, y1): 검색 칸 글자 (돋보기 오른쪽) · 사진 칸 (모서리 꺾쇠 안) · 글줄 막대 4개 (가운데 y) · 범죄 이력 칸 (바깥 틀) · "no result" 아래 (C203: 두 줄 28px가 들어가게 위아래로 30px씩 넓힘, 가운데 705 그대로)
        public const float DbW = 1448f, DbH = 1086f;
        public static readonly Vector4 DbSearch = new(215, 100, 1360, 226), DbPhoto = new(105, 298, 531, 721), DbCrime = new(66, 786, 1384, 927), DbNone = new(100, 580, 1348, 830), DbFoot = new(40, 927, 1408, 1008);
        public const float DbRowX0 = 592, DbRowX1 = 1362, DbRowHalf = 46; // 글줄 칸 = 막대 ± 46px (막대 66px보다 위아래로 조금 큼. 글자 줄 높이 자리)
        public static readonly float[] DbRowY = { 339, 452, 564, 678 };
        // C167 틀 넓힘 띠 (y0, y1, 왼쪽 끝 x, 오른쪽 끝 x. 원본 px, 초록 값 실측): 위 띠 y 0~60 · 가운데 y 60~990 · 아래 띠 y 990~1086.
        //   끝 x 바깥은 둥근 모서리·틀 선 (크기 그대로), 끝 x 안쪽 8px(DbFill) 세로줄만 가로로 늘림. 위·아래 띠는 모서리가 x 100·1340 까지라 118·1330, 가운데 띠는 틀 선(x 14~35·1410~1419)과 글 칸(x 66~1384) 사이 56·1392
        public static readonly Vector4[] DbBands = { new(0, 60, 118, 1330), new(60, 990, 56, 1392), new(990, 1086, 118, 1330) };
        public const float DbFill = 8f;
        public static readonly Vector4 DbInner = new(70, 60, 70, 56); // 빈 틀 안쪽 여백 (왼·위·오른·아래 px). 범죄 DB 글줄 자리
        // 그림 px 칸 → 그림 기준 비율 (x0, y0, x1, y1. y는 아래가 0)
        public static Vector4 DbBox(Vector4 px) => new(px.x / DbW, 1f - px.w / DbH, px.z / DbW, 1f - px.y / DbH);
        // C212 (사용자 12/20 "주민등록DB에서 범죄 이력 칸 제거, 창 크기 키움"): 주민등록 DB 화면은 그림의 범죄 이력 칸 띠(y 770~1002)를 잘라 낸 짧은 그림으로 씀.
        //   띠 3개 = 위 0~60 · 가운데 60~770 (검색 칸 · 사진 · 글줄 4개) · 아래 1002~1086 (맨 아래 틀). 높이 1086 → 854 → 같은 단말기 칸에서 그림이 약 1.27배 커짐
        //   짧은 그림 기준 y = 원본 y (770 이하) 또는 원본 y - 232 (1002 이상). 범죄 DB 탭 빈 틀은 원래 띠(DbBands) 그대로
        public const float DbCutY0 = 770f, DbCutY1 = 1002f, DbHC = DbH - (DbCutY1 - DbCutY0);
        public static readonly Vector4[] DbBandsC = { new(0, 60, 118, 1330), new(60, DbCutY0, 56, 1392), new(DbCutY1, 1086, 118, 1330) };
        // C280 결과 없음 화면: 가운데 띠를 검색 칸(60~250)과 영어 "no result"가 있는 빈 화면(250~770)으로 나눔 (뒤 띠는 빈 바탕으로 채움)
        public static readonly Vector4[] DbBandsNone = { new(0, 60, 118, 1330), new(60, 250, 56, 1392), new(250, DbCutY0, 56, 1392), new(DbCutY1, 1086, 118, 1330) };
        // 짧은 그림 기준 칸 (y는 짧은 그림 px): 결과 없음 글 (빈 화면 가운데) · 맨 아래 안내 (틀 선 y 813 위)
        public static readonly Vector4 DbNoneC = new(100, 260, 1348, 760), DbFootC = new(40, 742, 1408, 808);
        public static Vector4 DbBoxC(Vector4 px) => new(px.x / DbW, 1f - px.w / DbHC, px.z / DbW, 1f - px.y / DbHC);

        // ───── 03 검역 소견서 양식 (C212, 12/19 받은 그림. 보라 단색 배경 투명 처리 · 잘라 냄 → cert_form 1018×1446, 세로) ─────
        // 칸 자리 (원본 왼쪽 위 기준 px, 실측): 사진 칸 · 제목 막대 · 도장 원 · 도장 덮개용 빈 종이 · 표 줄 경계 (줄 i = RowY[i]~RowY[i+1], 선 두께 제외)
        public const string CertForm = "cert_form";
        public const float CertFormW = 1018f, CertFormH = 1446f;
        public static readonly Vector4 CertFormPhoto = new(76, 130, 347, 438), CertFormTitle = new(363, 323, 913, 392), CertFormStamp = new(735, 100, 945, 305), CertFormBlank = new(420, 105, 630, 310);
        public static readonly float[] CertFormRowY0 = { 471, 563, 657, 750, 836, 923, 1015 }, CertFormRowY1 = { 558, 651, 745, 830, 918, 1010, 1161 };
        public const float CertFormLabelX0 = 89, CertFormLabelX1 = 344, CertFormValueX0 = 349, CertFormValueX1 = 930;
        // 이름 칸 어두운 막대 (x 120~307, 줄마다 가운데 ±21) · 혈압 줄 두 막대 (x 388~590 / 659~818, 가운데 / 617~626) · 결과 줄 네모 2개 (x 384~442 / 658~715, y 1056~1114) 와 옆 글줄 (x 456~610 / 730~890)
        public static readonly Vector4 CertFormLabelBar = new(120, 0, 307, 0);
        public static readonly Vector2 CertFormBp1 = new(388, 600), CertFormBp2 = new(645, 830);
        public static readonly Vector4 CertFormCheck1 = new(384, 1056, 442, 1114), CertFormCheck2 = new(658, 1056, 715, 1114);
        public static readonly Vector2 CertFormCheckText1 = new(452, 650), CertFormCheckText2 = new(726, 925);
        // 서명줄 (x 469~891, y 1296~1304) 위 = 검사일 값, 줄 왼쪽 = "검사일" 이름
        public static readonly Vector4 CertFormSign = new(300, 1200, 900, 1294); // 위 = 표 아래 빈 종이 (24px 글자 줄 높이 자리)
        // C276 정밀 · 심층 소견서: 같은 종이에서 안 쓰는 줄(줄 3~6, y 750~1166)을 빼고 위 · 아래 띠를 붙인 짧은 종이 (이름 · 생년월일 · 검사일 세 줄, 빈 줄 없음)
        public const float CertCutY0 = 750f, CertCutY1 = 1166f, CertFormShortH = CertFormH - (CertCutY1 - CertCutY0);
        public static Vector4 CertFormBox(Vector4 px, float h = CertFormH) => new(px.x / CertFormW, 1f - px.w / h, px.z / CertFormW, 1f - px.y / h);

        // ───── 한 장에 여러 칸이 있는 그림의 칸 자리 (원본 왼쪽 위 기준 px, 알파 실측) ─────
        // 02-04 위쪽 바 (2172×724): 날짜 · 방문자 번호 · 오늘의 규칙 칸 3개가 붙어 있음 → 칸마다 잘라 각 글자 자리에 둠
        public static readonly RectInt TopDay = new(37, 298, 488, 133), TopCount = new(525, 298, 430, 133), TopRule = new(955, 298, 1180, 133);
        // 각 칸의 초록 글자 칸 (원본 px, x0·x1). 세로는 세 칸 모두 y 322~399
        public static readonly Vector2 TopDaySlot = new(187, 487), TopCountSlot = new(637, 927), TopRuleSlot = new(1076, 2089);
        public const float TopSlotY0 = 322, TopSlotY1 = 399;

        // 07 대화창 (2172×724): 그림 범위 x 15~2156 · y 17~690. 종이 칸 x 68~2100, 이름표(초록) x 379~777
        public static readonly RectInt DialogRect = new(15, 17, 2142, 674);
        public static Vector2 DialogPaperY => Dialog == 1 ? new Vector2(196, 631) : new Vector2(158, 596);
        public static Vector2 DialogPlateY => Dialog == 1 ? new Vector2(91, 156) : new Vector2(50, 132);

        // 08 대화 로그 버튼 (2172×724): 기본 · 올림 · 클릭 3칸 나란히
        public static readonly RectInt[] LogBtn = { new(65, 246, 595, 230), new(789, 246, 595, 230), new(1512, 246, 595, 230) };

        // 12 검역 소견서 (1536×1024): 그림 범위 x 14~1522 · y 81~942 (cert_2는 전체 반투명, 같은 배치)
        public static readonly RectInt CertRect = new(14, 81, 1509, 862);

        // 15 단말기 탭 (2172×724): 왼쪽 선택됨(밝은 테두리) · 오른쪽 선택 안 됨
        public static readonly RectInt TabOn = new(53, 207, 1024, 306), TabOff = new(1098, 207, 1024, 306);

        // 23 다음 방문자 버튼 (1774×887): 세로 3칸 기본 · 올림 · 클릭
        public static readonly RectInt[] NextStates = { new(95, 27, 1584, 262), new(95, 314, 1584, 262), new(95, 599, 1584, 262) };

        public static string Name(string baseName, int pick) => $"{baseName}_{pick}";
    }
}
