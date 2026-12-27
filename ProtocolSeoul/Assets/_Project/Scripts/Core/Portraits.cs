using System;
using System.Collections.Generic;
using System.Linq;

namespace ProtocolSeoul
{
    // 방문자 초상 30장 목록 (디자인 노션 「방문자 npc」 캡션 기준). 그림 파일: Art/Portraits/Resources/Portraits/pNN.png
    // 주민은 나이(2050 − 출생 연도)·성별(주민번호 뒷자리 첫 숫자: 홀수 남, 짝수 여)이 맞는 초상을 받는다.
    // C229 (받은 QA 261213 김도경 4): Unity 6.7 경고 UAL0010 · UAL0013 없앰. 정적 값은 지금처럼 남김 (자동 정리 안 함, 동작 그대로)
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class Portraits
    {
        public const int GameYear = 2050;

        public struct Entry
        {
            public int Id, MinAge, MaxAge;
            public bool? Male;      // null = 캡션에 성별 없음 (지금은 없음. p10 노인은 그림이 남성이라 C284에서 남)
            public string Caption;
        }

        static Entry E(int id, int min, int max, bool? male, string cap) => new() { Id = id, MinAge = min, MaxAge = max, Male = male, Caption = cap };

        public static readonly Entry[] All =
        {
            E(1, 16, 19, true, "10대 후반 남자, 마른 체형"),
            E(2, 20, 29, true, "20대 남성, 키 크고 마름 (시선 회피, 비틀린 자세)"),
            E(3, 20, 23, false, "20대 초반 여성, 마른 체형"),
            E(4, 30, 39, true, "30대 남성, 근육질"),
            E(5, 30, 39, false, "30대 여성, 탄탄한 체형"),
            E(6, 50, 59, true, "50대 남성, 덩치 큰 체형"),
            E(7, 50, 59, false, "50대 여성, 다부진 형"),
            E(8, 40, 69, true, "60-40대 남성, 보통 체형, 안경"),
            E(9, 60, 69, true, "60대 남성, 뚱뚱한 체형"),
            E(10, 70, 79, true, "70대 노인, 구부정한 자세"),
            E(11, 60, 89, false, "80-60대 여성, 통통한 체형"),
            E(12, 20, 29, false, "20대 여성, 큰"),
            E(13, 24, 29, false, "20대 중후반 여성, 주근깨"),
            E(14, 30, 39, true, "30대 남성, 보통 키, 보통 체형"),
            E(15, 30, 39, false, "30대 어머니"),
            E(16, 40, 49, true, "40대 남성, 매우 큰 키, 수척함"),
            E(17, 40, 49, false, "40대 여성, 보통 키, 마름"),
            E(18, 40, 49, false, "40대 여성, 작은 키, 통통함"),
            E(19, 60, 69, true, "60대 남성, 매우 마름, 보통 키"),
            E(20, 5, 7, true, "6살 남자아이"),
            E(21, 90, 99, false, "90대 여성, 작은 키"),
            E(22, 8, 10, false, "9살 여자아이"),
            E(23, 10, 12, true, "11살 남자아이"),
            E(24, 20, 23, false, "20대 초반 여성, 마름, 작은 키"),
            E(25, 26, 29, true, "20대 후반 남성, 보통 키"),
            E(26, 26, 29, true, "20대 후반 남성, 덩치 큼, 키 큼"),
            E(27, 30, 33, false, "30대 초반 여성, 작은 키, 듬직한 체형"),
            E(28, 40, 49, false, "40대 여성, 보통 키"),
            E(29, 3, 5, false, "4살쯤 여자아이"),
            E(30, 53, 57, true, "50대 중반 남성, 보통 키"),
        };

        // 나이 = 2050 − 출생 연도 (생일 무관). 서류·판정·DB·초상 모두 이 함수만 씀 (C082, 4차 회의 D5)
        public static int Age(DateTime birth) => GameYear - birth.Year;

        // 주민번호 "yyMMdd-g......" 의 g: 1·3 남, 2·4 여
        public static bool IsMale(string residentId) => residentId != null && residentId.Length > 7 && (residentId[7] - '0') % 2 == 1;

        public static Entry Get(int id) => All.FirstOrDefault(e => e.Id == id);

        // 이벤트 캐릭터 전용 초상 번호 (4차 회의 안건 1, C113 F2). 여기 든 번호는 일반 입성자에게 안 나옴.
        // 스토리 방문자(강00·진00 등)는 써도 됨. 노단비 대응표가 오면 번호만 바꿈.
        // 주민 DB를 만들기 전에 정해져 있어야 함 (DB 생성 때 초상을 고름)
        // C151: 1·2주차 스토리 인물이 지금 쓰는 초상 번호를 예약 (강00 · 진00 · 한00 · 김00 · 박00 · 정부여자).
        //   번호 자체는 그대로 (강00·진00은 나이·성별 첫 후보, 2주차는 Week2Temp 값)
        public static readonly HashSet<int> Reserved = new()
        {
            Pick(ResidentDatabase.KangBirth, ResidentDatabase.KangId, 0, allowReserved: true), // 강00
            Pick(ResidentDatabase.JinBirth, ResidentDatabase.JinId, 0, allowReserved: true),   // 진00
            Week2Temp.HanPortrait, Week2Temp.KimPortrait, Week2Temp.ParkPortrait, Week2Temp.GovPortrait,
        };

        public static bool IsReserved(int id) => Reserved.Contains(id);

        // C280: 한00 · 박00 초상을 바꿔도 날마다 나오는 방문자(사람 · 순서 · 오류)는 그대로여야 함 (같은 seed · 하루 중간 저장 파일).
        //   방문자 뽑기는 초상 번호로 겹침을 거르므로, 뽑기용 번호(Resident.DrawKey)는 바꾸기 전 예약 번호로 만듦 (새 번호 → 전 번호)
        static readonly Dictionary<int, int> DrawReservedAs = new() { { Week2Temp.HanPortrait, 16 }, { Week2Temp.ParkPortrait, 14 } };
        public static HashSet<int> DrawReserved() => new(Reserved.Select(id => DrawReservedAs.TryGetValue(id, out int old) ? old : id));

        // C284 (C282 QA): 나이 · 성별이 그림과 안 맞는 주민의 화면 초상을 바꿈 (주민 7명). 뽑기용 번호(Resident.DrawKey)는 그대로 → 얼굴이 겹치지 않는 날의 방문자는 전과 같음. 겹치는 날은 방문자가 다른 주민으로 바뀜 (VisitorGenerator, 2026-12-27 답)
        //   여성 p10(노인 남성 그림) → p11 / 10대 여성 p24(남자아이처럼 보임) → p03 / 20~25세 남성 p26(30~40대로 보임) → p14
        //   30대 남성 p14 → p04 (주민 1명, 나이 맞음): p14로 온 3명과 같은 날 같은 얼굴이 되는 일을 줄임
        public static int ScreenFor(int portrait, int age, bool male) => portrait switch
        {
            10 when !male => 11,
            24 when !male && age < 20 => 3,
            26 when male && age is >= 20 and <= 25 => 14,
            14 when male && age is >= 30 and <= 39 => 4,
            _ => portrait,
        };

        // 뽑기용 성별: p10은 전처럼 성별 없음 (뽑기용 번호가 안 바뀌게, C284)
        public static bool? DrawMale(Entry e) => e.Id == 10 ? null : e.Male;

        // 12세 이하 아이 초상 (p20 6살 · p22 9살 · p23 11살 · p29 4살). C207 윤신재 확정 초안 건의: 일반 방문자로 쓰지 않음
        public const int KidMaxAge = 12;
        public static bool IsKid(int id) { var e = Get(id); return e.Id != 0 && e.MaxAge <= KidMaxAge; }

        // 나이·성별이 맞는 초상 후보 (없으면 같은 성별에서 나이가 가장 가까운 것)
        // allowReserved = false: 일반 입성자용. 예약 초상 · 아이 초상을 뺀 뒤 고름 (다 빠지면 원래 후보). 13~15세는 나이가 가장 가까운 초상 (전과 같은 방식)
        // forDraw = true: 뽑기용 번호를 만들 때 (C284, DrawMale)
        public static List<Entry> Candidates(int age, bool male, bool allowReserved = false, HashSet<int> reserved = null, bool forDraw = false)
        {
            var sex = All.Where(e => (forDraw ? DrawMale(e) : e.Male) is not bool m || m == male).ToList();
            if (!allowReserved)
            {
                var open = sex.Where(e => !(reserved ?? Reserved).Contains(e.Id) && !IsKid(e.Id)).ToList();
                if (open.Count > 0) sex = open;
            }
            var fit = sex.Where(e => age >= e.MinAge && age <= e.MaxAge).ToList();
            if (fit.Count > 0) return fit;
            int Dist(Entry e) => age < e.MinAge ? e.MinAge - age : age - e.MaxAge;
            int best = sex.Min(Dist);
            return sex.Where(e => Dist(e) == best).ToList();
        }

        // pick: 같은 DB면 같은 초상이 나오게 정해진 수 (생성기의 난수에서 받음)
        // allowReserved = true: 스토리 방문자용 (예약 초상도 후보)
        public static int Pick(DateTime birth, string residentId, int pick, bool allowReserved = false, HashSet<int> reserved = null, bool forDraw = false)
        {
            var c = Candidates(Age(birth), IsMale(residentId), allowReserved, reserved, forDraw);
            return c[Math.Abs(pick) % c.Count].Id;
        }
    }
}
