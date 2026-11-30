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
