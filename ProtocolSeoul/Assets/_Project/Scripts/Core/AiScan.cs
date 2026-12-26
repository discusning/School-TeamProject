using System;
using System.Collections.Generic;
using System.Linq;

namespace ProtocolSeoul
{
    // 임시통행증 AI 검사 (C277, 받은 기획 3주차 원문 "임시통행증 AI도구"): 통행증에서 문제 있는 칸을 찾음.
    //   판정은 Contrast(= Rules.Judge를 그 규칙만 켠 날로)를 그대로 씀 — 따로 기준을 두지 않음. 그날 켜진 규칙만 봄
    public static class AiScan
    {
        // 통행증에서 볼 수 있는 오류 → 빨갛게 표시할 칸
        static readonly (ErrorKind kind, Field field)[] PassKinds =
        {
            (ErrorKind.PassDateWrong, Field.IssueDate),
            (ErrorKind.NotInDatabase, Field.Name),
            (ErrorKind.IdDigitMismatch, Field.ResidentId),
            (ErrorKind.BirthMismatch, Field.BirthDate),
            (ErrorKind.AddressMismatch, Field.Address),
            (ErrorKind.OutsiderAppearance, Field.Photo), // 서 있는 사람의 얼굴 이상 = 통행증 사진과 다름 (가정)
            (ErrorKind.PhotoMismatch, Field.Photo),
            (ErrorKind.ForgedStamp, Field.Stamp),
            (ErrorKind.CriminalRecord, Field.CriminalRecord),
        };

        // 문제 있는 칸 (없으면 빈 목록). 통행증을 안 냈으면 볼 것이 없음
        public static List<Field> PassProblems(Visitor v, DayConfig day, ResidentDatabase db)
        {
            if (v.PassMissing || v.Pass == null) return new List<Field>();
            return PassKinds.Where(x => day.Has(x.kind) && Contrast.Check(v, day, db, new[] { x.kind }, false, false).Found)
                .Select(x => x.field).Distinct().ToList();
        }
    }

    // 하루치 AI 사용 기록 (C277). 화면에는 안 보임 — 저장 파일에만 남음
    [Serializable]
    public class AiDay
    {
        public int Day;              // 게임 전체 일차 (12~)
        public int Presses;          // AI 버튼을 누른 횟수
        public int UsedVisitors;     // AI를 쓴 방문자 수 (같은 방문자에게 여러 번 눌러도 1)
        public int Visitors;         // 그날 방문자 수
        public int LastVisitor = -1; // 마지막으로 AI를 쓴 방문자 번호 (0부터). 불러온 뒤 같은 방문자를 두 번 세지 않게
    }

    [Serializable]
    public class AiUse
    {
        public List<AiDay> Days = new();

        public AiDay Get(int day) => Days.FirstOrDefault(d => d.Day == day);

        // 하루 준비 (불러오기 포함): 기록이 있으면 이어 씀
        public AiDay Begin(int day, int visitors)
        {
            var d = Get(day);
            if (d == null) Days.Add(d = new AiDay { Day = day });
            d.Visitors = visitors;
            return d;
        }

        // 방문자는 차례로만 오므로 마지막 방문자 번호만 견주면 됨
        public void Press(int day, int visitor)
        {
            var d = Get(day);
            if (d == null) return;
            d.Presses++;
            if (d.LastVisitor == visitor) return;
            d.LastVisitor = visitor;
            d.UsedVisitors++;
        }

        public AiUse Clone() => new() { Days = Days.Select(d => new AiDay { Day = d.Day, Presses = d.Presses, UsedVisitors = d.UsedVisitors, Visitors = d.Visitors, LastVisitor = d.LastVisitor }).ToList() };
        public override string ToString() => Days.Count == 0 ? "없음" : string.Join(" · ", Days.Select(d => $"{d.Day}일차 누름 {d.Presses} / 쓴 방문자 {d.UsedVisitors} / 방문자 {d.Visitors}"));
    }
}
