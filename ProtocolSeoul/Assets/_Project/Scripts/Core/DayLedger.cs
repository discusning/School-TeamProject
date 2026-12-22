using System.Collections.Generic;
using System.Linq;

namespace ProtocolSeoul
{
    // 하루 정산 (보고서 P4). 숫자는 임시 — 기획서의 물자 배급·페널티가 정해지면 여기만 바꿈.
    public class DayLedger
    {
        public const int RationPerCorrect = 5;   // 맞게 처리한 1명당 배급 포인트
        public const int FreeWarnings = 2;       // 하루 실수 2번까지는 경고만 (페이퍼 플리즈 방식)
        public const int PenaltyPerMistake = 5;  // 3번째 실수부터 차감

        public class Entry
        {
            public Visitor Visitor;
            public Verdict Chosen;
            public bool Correct => Chosen == Visitor.Correct;
        }

        public readonly List<Entry> Entries = new();

        public void Record(Visitor v, Verdict chosen) => Entries.Add(new Entry { Visitor = v, Chosen = chosen });
        // 진00 · 4일차 강00(대본 선택)은 실수로 세지 않음 — 플레이어의 선택으로 기록 (가정)
        public static bool IsChoice(Visitor v) => v.Story == "jin" || v.Story == VisitorGenerator.KangForged;
        static bool Scored(Entry e) => !IsChoice(e.Visitor);
        public int CorrectCount => Entries.Count(e => Scored(e) && e.Correct);
        public int Mistakes => Entries.Count(e => Scored(e) && !e.Correct);
        public int Earned => CorrectCount * RationPerCorrect;
        public int Penalty => System.Math.Max(0, Mistakes - FreeWarnings) * PenaltyPerMistake;

        // 실수 단계 (1주차 스토리 261122 프롤로그): 2번까진 경고, 3번부터 식량 감소, 4번부터 식량 미지급, 5번부터 퇴출(배드엔딩).
        // 하루 단위로 셈 · 감소량 = 3번째 실수부터 건당 PenaltyPerMistake (가정)
        public const int RationCutAt = 3, RationStopAt = 4, FiredAt = 5;
        public bool Fired => Mistakes >= FiredAt;
        public bool RationStopped => Mistakes >= RationStopAt;
        // 강00의 사례 (분기 A, 원문 "물질적인 감사"): 그날 배급에 더함. 숫자는 가정 (배급 숫자 자체가 임시)
        public const int KangThanksBonus = 10;
        public int Bonus;
        public int Total => (RationStopped ? 0 : Earned - Penalty) + Bonus;
        // 자폭 배드 엔딩 (1주차 스토리 261122 분기 B): 3일차 진00 통과 → 4일차 강00 통과. 4일차 일이 끝난 밤에 일어남
        public static bool BombEnding(bool jinPassed, Verdict kangChoice) => jinPassed && kangChoice == Verdict.Pass;
        // 강00의 자살 (분기 C): 3일차 진00 통과 → 4일차 강00 반려/무시 (통과 말고 모두)
        public static bool KangSuicide(bool jinPassed, Verdict kangChoice) => jinPassed && kangChoice != Verdict.Pass;

        // C235: 정산 화면 글 — "퇴출 (배드엔딩)" 괄호 뺌
        public string Stage => Mistakes >= FiredAt ? "퇴출" : Mistakes >= RationStopAt ? "식량 미지급" : Mistakes >= RationCutAt ? "식량 감소" : Mistakes > 0 ? "경고" : "실수 없음";
    }
}
