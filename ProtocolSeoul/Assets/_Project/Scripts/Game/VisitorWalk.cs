using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace ProtocolSeoul.Game
{
    // 방문자 입장·퇴장 실루엣 연출 (C120, 노단비 11/26 답 2·3·4·10번).
    //   입장: 오른쪽 밖에서 검정 실루엣으로 걸어 들어옴. 걸음 2번. 첫 걸음까지 검정, 둘째 걸음부터 서서히 원래 색, 선 자리에서 완전히 원래 색
    //   통과·거부(·신고): 서서히 다시 검정 → 왼쪽으로 걸어 나감
    //   제거: 서서히 검정 → 총소리 자리 → 아래로 빠르게 내려감
    // 실루엣 = 각 방문자 초상(배경 제거본)에 검정 색을 곱함 (Image.color). 투명 부분은 그대로 투명
    // C229 (받은 QA 261213 김도경 4): Unity 6.7 경고 UAL0010 · UAL0013 없앰. 정적 값은 지금처럼 남김 (자동 정리 안 함, 동작 그대로)
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class VisitorWalk
    {
        // ───── 조정값 (초) ─────
        public const float EnterTime = 1.8f;   // 입장 걸음 2번 전체 시간. 노단비 2번 "1.5~2초, 만들어 보며 조정" — 이 값 하나만 바꾸면 됨
        public const int Steps = 2;            // 걸음 수 (노단비 2번 "2발자국")
        public const float FadeOutTime = 0.6f; // 퇴장 때 원래 색 → 검정 (가정)
        public const float ExitTime = 0.9f;    // 왼쪽으로 걸어 나가는 시간 (가정)
        public const float ShotPause = 0.35f;  // 제거: 총소리 뒤 멈춤 (가정)
        public const float DropTime = 0.3f;    // 제거: 아래로 빠르게 내려가는 시간 (가정)
        public const float StepBob = 0.02f;    // 걸음마다 아래로 내려가는 폭 (초상 높이 대비, 가정)

        static readonly Color Black = new(0f, 0f, 0f, 1f);

        // 입장 색: 첫 걸음(앞 절반)까지 검정, 둘째 걸음 동안 검정 → 원래 색
        public static Color EnterColor(float u) => u <= 0.5f ? Black : Color.Lerp(Black, Color.white, (u - 0.5f) / 0.5f);

        static float Bob(float u, float h) => -Mathf.Abs(Mathf.Sin(Mathf.PI * Steps * u)) * StepBob * h;

        // C191 (4차 회의 261201 안건 2): 왼쪽으로 걸을 때 뒷걸음질처럼 보임 → 완전히 검정인 동안만 그림을 좌우 반전.
        //   입장: 첫 걸음(검정) 동안 반전, 색이 돌아오기 시작할 때(검정 끝) 원래 방향. 퇴장: 검정이 된 뒤 반전하고 걸어 나감. 제거(아래로)는 반전 없음
        //   색이 보일 때는 늘 원래 방향 → 외부인 좌우 반전(얼굴 대조)은 그대로. 어색하면 새 이미지 (회의 결정)
        public static bool MirrorWalk = true; // false면 수정 전 (반전 없음)

        public static void Mirror(Image img, bool walking)
        {
            if (img == null || img != FaceView.LastTopImage) return;
            var s = FaceView.LastTopScale;
            img.rectTransform.localScale = walking && MirrorWalk ? new Vector3(-s.x, s.y, s.z) : s;
        }

        public static bool Mirrored(Image img) => img != null && img == FaceView.LastTopImage && img.rectTransform.localScale.x * FaceView.LastTopScale.x < 0f;

        public static IEnumerator Enter(RectTransform holder, Image img, float width)
        {
            if (holder == null || img == null) yield break;
            Mirror(img, true);
            for (float t = 0f; t < EnterTime; t += Time.deltaTime)
            {
                if (holder == null || img == null) yield break;
                float h = holder.rect.height; // 새로 그린 초상은 첫 프레임 뒤에 높이가 정해짐
                float u = t / EnterTime;
                float move = 1f - (1f - u) * (1f - u); // 다가와 멈추며 느려짐
                holder.anchoredPosition = new Vector2(width * (1f - move), Bob(u, h));
                img.color = EnterColor(u);
                if (u > 0.5f) Mirror(img, false); // 검정이 끝나고 색이 돌아오기 시작 → 원래 방향
                yield return null;
            }
            if (holder == null || img == null) yield break;
            holder.anchoredPosition = Vector2.zero;
            img.color = Color.white;
            Mirror(img, false);
        }

        // kill: 제거 퇴장. onShot = 총소리 자리 (소리 파일이 없으면 부르기만 함)
        public static IEnumerator Exit(RectTransform holder, Image img, float width, bool kill, Action onShot)
        {
            if (holder == null || img == null) yield break;
            Color from = img.color;
            Vector2 at = holder.anchoredPosition;
            float h = holder.rect.height;
            for (float t = 0f; t < FadeOutTime; t += Time.deltaTime)
            {
                if (holder == null || img == null) yield break;
                img.color = Color.Lerp(from, Black, t / FadeOutTime);
                yield return null;
            }
            if (holder == null || img == null) yield break;
            img.color = Black;
            Mirror(img, !kill); // C191: 검정이 된 뒤 걸어 나갈 쪽(왼쪽)으로 반전
            if (kill)
            {
                onShot?.Invoke();
                yield return new WaitForSeconds(ShotPause);
                for (float t = 0f; t < DropTime; t += Time.deltaTime)
                {
                    if (holder == null) yield break;
                    float u = t / DropTime;
                    holder.anchoredPosition = new Vector2(at.x, at.y - h * 1.05f * u * u); // 점점 빨라지며 아래로
                    yield return null;
                }
                if (holder != null) holder.anchoredPosition = new Vector2(at.x, at.y - h * 1.05f);
                yield break;
            }
            for (float t = 0f; t < ExitTime; t += Time.deltaTime)
            {
                if (holder == null) yield break;
                float u = t / ExitTime;
                holder.anchoredPosition = new Vector2(Mathf.Lerp(at.x, -width * 1.05f, u * u * 0.5f + u * 0.5f), Bob(u, h));
                yield return null;
            }
            if (holder != null) holder.anchoredPosition = new Vector2(-width * 1.05f, 0f);
        }
    }
}
