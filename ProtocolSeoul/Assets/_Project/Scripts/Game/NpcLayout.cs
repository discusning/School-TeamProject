using UnityEngine;

namespace ProtocolSeoul.Game
{
    // C211 (12/20 UI 재배치, 노션 배치안 261220 = 결과\이미지\261220_노션배치안\1_메인화면_배치안.png) NPC 영역(화면 왼쪽 0~0.4 · 아래 0~0.95) 안 자리 값.
    //   배치가 바뀌면 이 파일 숫자만 고침. 값은 모두 비율 (x: 왼쪽 0 → 오른쪽 1, y: 아래 0 → 위 1)
    public static class NpcLayout
    {
        // 테이블 (07 그림): 아래 0 ~ TableTop, 가로 전체
        public const float TableTop = 0.21f;

        // 테이블 위 물건 자리 (테이블 칸 기준 x0, y0, x1, y1. y가 1을 넘으면 테이블 위로 솟음). 물건이 늘면 자리만 더함
        //   0 소품 상자 (왼쪽) · 1 빈 자리 (나중 물건) · 2 대화 로그 책 (오른쪽)
        public static readonly Vector4[] TableSlots = { new(0.03f, 0.25f, 0.32f, 1.1f), new(0.36f, 0.25f, 0.68f, 1.1f), new(0.72f, 0.12f, 0.94f, 1.03f) }; // C269: 책 위 끝 1.2 → 1.03 (대화창 모서리를 덮지 않게)

        // 대화창 · 판정 결과 띠 (같은 자리, 인물 창 아래)
        public const float BubbleX0 = 0.02f, BubbleX1 = 0.98f, BubbleBottom = 0.22f, BubbleTop = 0.395f;

        // 인물 창 (01 그림, 틀을 늘려 씀)
        public const float WinX0 = 0.01f, WinX1 = 0.99f, WinBottom = 0.4f, WinTop = 0.995f;
        // 검사 안내 줄 (09 그림): 인물 창 아래쪽 WinBottom ~ InspectTop
        public const float InspectTop = WinBottom + 0.072f;
        // 사람(초상 칸) = 인물 창 안 비율 (x0, y0, x1, y1). 폭을 줄이면 사람이 작아짐
        //   C216: 노션 배치안 그림 비율대로 창 폭의 52% (전 66%). 확인 실행 기준 50~55%
        public static readonly Vector4 WinFace = new(0.24f, 0.08f, 0.76f, 0.7f);

        // 창 유리 안 (인물 창 안 비율): 비 내리는 검문소 그림이 깔리는 곳. 아래 끝은 창 틀(종이 틈)에 가려짐. 그림은 아래(바닥)를 맞추고 위를 자름 (C280, 6차 회의 "바닥이 보이도록")
        public static readonly Vector4 WinGlass = new(0.03f, 0.13f, 0.97f, 0.955f);
        // 뒤에 줄 선 사람 (C280, 노단비 11/26 답 1번): 인물 창 안 비율 (가운데 x, 그림 위 끝 y, 폭). 앞 = 바로 다음 방문자. 뒤로 갈수록 오른쪽 · 작게
        public static readonly Vector3[] QueueSpots = { new(0.75f, 0.6f, 0.19f), new(0.855f, 0.565f, 0.155f), new(0.935f, 0.54f, 0.125f) };
        // 줄의 진하기: 바로 다음 사람은 완전 검정, 뒤로 갈수록 비 배경이 조금 비침 (사람끼리 구분되게)
        public static readonly float[] QueueAlpha = { 1f, 0.82f, 0.66f };

        // 벽시계 (05 그림): 날짜 칸 바로 아래, 인물 창 왼쪽 위 모서리에 겹침
        public const float ClockX0 = 0.01f, ClockX1 = 0.3f, ClockBottom = 0.875f, ClockTop = 0.993f;

        // 2주차 선택지 창 (C269): 대화창 · 이름표 바로 위에서 위로 쌓음 (전: 0.31에서 시작 → 대사 첫 줄과 이름표를 덮음). 얼굴을 덜 덮게 줄 높이 · 간격을 줄임
        public const float ChoiceBottom = 0.402f, ChoicePad = 0.01f, ChoiceH = 0.055f, ChoiceGap = 0.008f, ChoiceTitle = 0.04f;

        // 펼친 대화 로그: 인물 창 아래 끝 ~ NPC 영역 맨 위 (덮개 아래 끝 = WinBottom, 글 아래 끝 = InspectTop. C269: 전에는 TableTop → 대화창을 덮음)
        // 펼친 소품 상자: 안내 줄 위 ~ NPC 영역 맨 위 (아래 끝 = InspectTop. C216 대화창 글자, C220 안내 줄과 겹치지 않게)
    }
}
