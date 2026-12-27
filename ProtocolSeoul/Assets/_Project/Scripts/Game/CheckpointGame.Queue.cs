using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProtocolSeoul.Game
{
    // C280: 인물 창 안 장면 — 검문소 그림을 창 유리 전체에 깔아 바닥이 보이게 (6차 회의 12/22)
    //   + 뒤 오른쪽에 줄 선 다음 방문자들의 검은 실루엣 (노단비 11/26 답 1번 "뒤로 줄을 서 있는 사람들이 오른쪽에 보임, 검은 실루엣으로 다음에 올 시민을 보여주는 식").
    //   자리 · 크기 · 사람 수는 NpcLayout.QueueSpots. 층: 검문소 그림 → 줄 → 지금 인물 → 유리 · 틀 (인물 · 서류 · 글을 가리지 않음)
    public partial class CheckpointGame
    {
        RectTransform _queue;

        void BuildBoothScene(Transform win)
        {
            if (_boothBg == null) return;
            var g = NpcLayout.WinGlass;
            var glass = Ui.Rect(win, "Glass", g.x, g.y, g.z, g.w);
            glass.gameObject.AddComponent<RectMask2D>();
            var bg = Ui.Picture(glass, "Backdrop", 0, 0, 1, 1, _boothBg);
            bg.rectTransform.pivot = new Vector2(0.5f, 0f); // 아래(바닥) 맞춤, 넘치는 위(하늘)를 자름
            var env = bg.gameObject.AddComponent<AspectRatioFitter>();
            env.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            env.aspectRatio = _boothBg.rect.width / _boothBg.rect.height;
            bg.color = new Color(0.85f, 0.85f, 0.85f);
            // 줄 자리는 인물 창 비율로 적으므로 창과 같은 크기의 칸
            float w = g.z - g.x, h = g.w - g.y;
            _queue = Ui.Rect(glass, "Queue", -g.x / w, -g.y / h, (1f - g.x) / w, (1f - g.y) / h);
        }

        // 지금 방문자 다음 사람들. 남은 사람이 없으면 (마지막 방문자) 줄도 없음
        //   모두 정상 모습(반전 · 목 김 없음)으로 그림: 외부인인지 미리 알 수 없게
        void DrawQueue()
        {
            if (_queue == null) return;
            Ui.Clear(_queue);
            var spots = NpcLayout.QueueSpots;
            for (int n = spots.Length - 1; n >= 0; n--) // 먼 사람부터 (가까운 사람이 앞)
            {
                int k = _vi + 1 + n;
                if (k >= _visitors.Count) continue;
                int id = _visitors[k].Face.Portrait;
                var sprite = FaceView.Portrait(id);
                if (sprite == null) continue;
                var s = spots[n];
                var holder = Ui.Rect(_queue, $"Queue{n + 1}", s.x - s.z / 2f, s.y, s.x + s.z / 2f, s.y);
                holder.pivot = new Vector2(0.5f, 1f);
                var fit = holder.gameObject.AddComponent<AspectRatioFitter>();
                fit.aspectMode = AspectRatioFitter.AspectMode.WidthControlsHeight;
                fit.aspectRatio = sprite.rect.width / sprite.rect.height;
                var img = Ui.Picture(holder, "Silhouette", 0, 0, 1, 1, sprite);
                img.color = new Color(0f, 0f, 0f, NpcLayout.QueueAlpha[n]);
                var shape = img.gameObject.AddComponent<BoothPortrait>();
                shape.Rows = FaceView.RowsOf(id);
                shape.Down = 1f;
                shape.Slope = false;
            }
        }

        // 걸어 들어오고 나가는 거리: 선 자리(창 가운데) → 초상이 창 유리 밖으로 다 나가는 자리
        float BoothWalk => _boothFace.rect.width * (_boothBg == null ? 1f
            : (NpcLayout.WinGlass.z - (NpcLayout.WinFace.x + NpcLayout.WinFace.z) / 2f) / (NpcLayout.WinFace.z - NpcLayout.WinFace.x) + 0.5f + BoothPortrait.Skirt);

        // 선택됨 · 불일치 띠: 안을 비우고 바깥 6px만 그림
        static void RingOnly(Image glow)
        {
            const int B = 6;
            var tex = new Texture2D(B * 3, B * 3);
            var px = new Color[B * B * 9];
            for (int i = 0; i < px.Length; i++) px[i] = Color.white;
            tex.SetPixels(px);
            tex.Apply();
            glow.sprite = Sprite.Create(tex, new Rect(0, 0, B * 3, B * 3), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, Vector4.one * B);
            glow.type = Image.Type.Sliced;
            glow.fillCenter = false;
        }
    }

    // 초상 칸의 가림막을 양옆만 창 유리 끝까지 넓힘 (칸 크기가 바뀌면 다시 셈)
    [RequireComponent(typeof(RectMask2D))]
    public class BoothMask : UIBehaviour
    {
        protected override void OnEnable() { base.OnEnable(); Fit(); }
        protected override void OnRectTransformDimensionsChange() { base.OnRectTransformDimensionsChange(); Fit(); }

        void Fit()
        {
            var f = NpcLayout.WinFace; var g = NpcLayout.WinGlass;
            float win = ((RectTransform)transform).rect.width / (f.z - f.x);
            GetComponent<RectMask2D>().padding = new Vector4(-(f.x - g.x) * win, 0f, -(g.z - f.z) * win, 0f);
        }
    }
}
