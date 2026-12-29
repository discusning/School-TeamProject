namespace ProtocolSeoul
{
    // 2주차(6~10일차) 임시값 (기획 답 대기) — C146.
    // 2주차 기획 원문 261130의 빈칸(C145 3절)·애매한 곳(4절)을 채운 값을 이 파일 한 곳에 모음.
    // 기획 답이 오면 여기 값만 바꿈. 판정 순서·규칙 켜짐은 Rules.cs · DayConfig.cs.
    public static class Week2Temp
    {
        // ───── 일차별 방문자 수 · 오류 비율 (빈칸 11 · 16) ─────
        // 6~9일차: 5일차와 같은 8명, 오류 비율은 0.05씩 올림. 10일차 "갑자기 일이 바빠진 검역소" → 10명
        public static readonly int[] VisitorCount = { 8, 8, 8, 8, 10 };          // 6 · 7 · 8 · 9 · 10일차
        public static readonly float[] ErrorRate = { 0.55f, 0.55f, 0.6f, 0.6f, 0.6f };

        // 11~15일차 (C276): 원문에 없어 10일차 값을 그대로 씀
        public const int Week3VisitorCount = 10;
        public const float Week3ErrorRate = 0.6f;

        // ───── 체온 판정 경계 (확정: 윤신재 회신 261202 "검역 소견서 판정 기준", C178) ─────
        // 0.1도 단위 정수. 36.0~37.0 통과 / 35.0~35.9 · 37.1~39.9 거부 / 34.9 이하 · 40.0 이상 사살
        public const int NormalMin = 360, NormalMax = 370, KillFrom = 400;
        public const int FeverMax = 399;   // 발열 거부 구간 37.1~39.9 (온도계 쓸 수 있는 구간)
        public const int LowMin = 350;     // 저체온 거부 구간 35.0~35.9. 34.9 이하 사살
        // 생성 범위 (임시값): 사살 40.0~41.5 · 33.0~34.9
        public const int KillMax = 415, LowKillMin = 330;

        // ───── 온도계 다시 재기 (7일차~. 1명당 1회, 37.1~39.9일 때만 — 회신 261202) ─────
        // 방문자마다 정해진 결과. 비율은 임시값: 정상으로 돌아옴 0.5 · 40.0 이상으로 오름 0.2 · 그대로 0.3
        public const double FeverRecheckNormalRate = 0.5, FeverRecheckKillRate = 0.2;

        // ───── 맥박 · 혈압 판정 경계 (확정: 회신 261202, C178). 혈압은 수축기(앞 숫자)만 판정 ─────
        public const int PulsePassMin = 60, PulsePassMax = 100, PulseDenyMin = 40, PulseDenyMax = 140;   // 39 이하 · 141 이상 사살
        public const int SysPassMin = 90, SysPassMax = 139, SysDenyMin = 70, SysDenyMax = 179;           // 69 이하 · 180 이상 사살
        // 생성 범위 (임시값). 문제 없는 방문자: 맥박 60~100 · 혈압 100~130/65~85 (C146 그대로)
        public const int PulseMin = 60, PulseMax = 100;
        public const int SysMin = 100, SysMax = 130, DiaMin = 65, DiaMax = 85;
        // 사살 값: 맥박 25~39 · 141~170 · 0(없음), 수축기 50~69 · 180~210 · 0(측정 불가)
        public const int PulseKillLow = 25, PulseKillHigh = 170, SysKillLow = 50, SysKillHigh = 210;

        // ───── 정밀 검역 소견서 (10일차. 빈칸 3 · 4 · 5 · 10) ─────
        // 서울지역 외 사람 = 주소가 "서울 "로 시작하지 않는 사람 (DB 주소 기준. 1일차 "서울사람" 판정과 같은 기준)
        // 채혈: 판정 없음, 모두 같은 값
        public const string BloodNormal = "붉은색 · 보통 점도";
        // 폐활량 (폐 잡음): 정상 / 애매 두 값. 애매하면 청진기로 다시 검사
        public const string LungNormal = "정상", LungAmbiguous = "잡음 애매";
        // 청진기 다시 검사: 방문자마다 정해진 결과. 애매한 사람의 절반이 정상
        public const double LungRecheckNormalRate = 0.5;

        // ───── 범죄DB (9일차~. 빈칸 8 · 9, X11) ─────
        // 처분 결과: "혐의없음"처럼 판정이 갈릴 값은 넣지 않음 (원문 "범죄 이력이 있는 모든 시민 거부")
        public static readonly string[] Dispositions = { "징역 1년 (만기 출소)", "벌금 300만 원", "징역 6개월 집행유예 1년", "징역 2년 (가석방)" };
        // 폭력적인 행동: 범죄 이력이 있는 방문자가 첫마디로 위협함 (대화창 · 대화 로그). 판정 사살 (원문) = 제거 버튼 (X8)
        //   C293: 임시 대사 3줄 → 윤신재 초안 4차 과제 "방문자 유형별 말투" 원문 그대로 (성별 × 나이 6유형. 청년 ~29세 / 중년 30~59세 / 노년 60세~)
        //   유형마다 첫 줄 = 어미 변환 표 "난동" 줄, 둘째 줄 = 대사 예시 "난동형" 칸. 예시가 "종이 쪼가리"(서류 누락) 문장인 청년 · 남, 중년 · 남은 첫 줄만
        static readonly string[] YoungMan = { "밖에서 죽느니 여기서 죽겠어! 비켜!" };
        static readonly string[] YoungWoman = { "들여보내 달라고요!", "들여보내 달라고요! 밖에 있으면 죽는다고요!" };
        static readonly string[] MiddleMan = { "들여보내!" };
        static readonly string[] MiddleWoman = { "우리 애들 죽으면 책임질 거야?!", "우리 애들 굶어 죽으면 당신이 책임질 거야?!" };
        static readonly string[] OldMan = { "이놈! 어른 앞길을 막아서다니!", "이놈! 어른 앞길을 막아서다니, 고얀 놈 같으니!" };
        static readonly string[] OldWoman = { "이 늙은이를 밖에서 죽으라는 거야?!", "이 늙은이를 밖에서 죽으라는 거야?! 비켜!" };
        public static string[] ViolentLines(int age, bool male) =>
            age < 30 ? (male ? YoungMan : YoungWoman) : age < 60 ? (male ? MiddleMan : MiddleWoman) : male ? OldMan : OldWoman;

        // ═════ 2주차 스토리 이벤트 임시값 (C147, 기획 답 대기). 대사 · 선택 처리는 Week2Story.cs ═════
        // 식량: 배급 포인트(DayLedger)와 따로 세는 값 (C145 5-1 "해석: 다른 값"). 시작 값은 임시
        public const int FoodStart = 10;
        public const int HanTradeFood = -2;   // 6일차 한00 교환 (원문 "주인공 식량 - 2")
        public const int HanShareFood = -2;   // 9일차 한00에게 나눠줌 (원문에 양 없음, 빈칸 12 → 6일차 교환과 같은 양)
        public const int HanRewardFood = 4;   // 9일차 한00 보상 (원문 "식량 + 4")
        // 이벤트 인물 초상 (기존 초상 번호. 이벤트 캐릭터 그림 · 대응표가 오면 번호만 바꿈)
        public const int HanPortrait = 25;    // 20대 후반 남성 (기획서 한00 26세 남, C280. 전에는 p16 40대 남성)
        public const int KimPortrait = 1;     // 10대 후반 남자 (기획서 김00 15세에 가장 가까운 그림)
        public const int ParkPortrait = 5;    // 30대 여성 (기획서 박00 30세 여, C280. 전에는 p14 30대 남성)
        public const int GovPortrait = 27;    // 30대 초반 여성 (기획서 최00 31세 여와 같은 인물로 봄)
        // 하루 중 등장 자리 (0부터): 박00은 "문을 닫기 전" → 맨 끝, 정부여자는 "중간쯤" → 가운데, 나머지는 3번째
        public static int StorySlot(string id, int count) => id switch
        {
            Week2Story.Park8 => count,
            Week2Story.Gov10 => count / 2,
            _ => System.Math.Min(2, count),
        };
    }
}
