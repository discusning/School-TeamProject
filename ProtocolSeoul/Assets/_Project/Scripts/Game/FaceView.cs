using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ProtocolSeoul.Game
{
    // 방문자 얼굴. 초상 그림(Art/Portraits/Resources/Portraits/pNN.png, C038)이 있으면 그림, 없으면 도형 얼굴.
    // 외부인: 같은 초상을 좌우 반전, 목 김(Neck = 1)은 반전 + 목 늘림 (부스는 BoothPortrait, C250) — 보고서 9-6, C081.
    // C229 (받은 QA 261213 김도경 4): Unity 6.7 경고 UAL0010 · UAL0013 없앰. 정적 값은 지금처럼 남김 (자동 정리 안 함, 동작 그대로)
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class FaceView
    {
        static readonly Color[] Skins = { new(0.96f, 0.82f, 0.68f), new(0.87f, 0.69f, 0.52f), new(0.72f, 0.53f, 0.38f), new(0.55f, 0.39f, 0.28f) };
        static readonly Color[] Hairs = { new(0.1f, 0.08f, 0.07f), new(0.38f, 0.24f, 0.12f), new(0.62f, 0.62f, 0.6f), new(0.55f, 0.15f, 0.12f) };
        static readonly Color Coat = new(0.28f, 0.33f, 0.3f);
        static readonly Color Eye = new(0.08f, 0.08f, 0.1f);
        public const float PortraitAspect = 0.75f; // 초상 그림 3:4
        const float NeckStretch = 1.2f; // C081: 1.12는 아래가 잘려 거의 안 보였음

        // C081: 외부인(얼굴 이상)은 모두 좌우 반전. 목 김(Neck = 1)은 반전 + 세로 늘림.
        // 전에는 Neck 외부인(절반)이 반전 없이 12%만 늘어나 부스에서 서류 사진과 같아 보였음 (4차 회의 시연 버그)
        public static Vector3 PortraitScale(Face f) =>
            new(f.EyeOffset != 0 || f.Neck != 0 ? -1f : 1f, f.Neck == 1 ? NeckStretch : 1f, 1f);

        // C250 재작업 (C251 ④): 부스 초상마다 머리 끝 · 턱 끝 · 목 끝(옷깃) 자리 (그림 높이 중 비율, 위 0 → 아래 1. 받은 그림 30장 실측). show = 겹턱처럼 턱 아래로 더 보여야 하는 끝
        //   그림이 바뀌면 이 표만 고침
        public readonly struct FaceRows
        {
            public readonly float Top, Chin, Collar, Show;
            public FaceRows(float top, float chin, float collar, float show = 0f) { Top = top; Chin = chin; Collar = collar; Show = Mathf.Max(chin, show); }
        }
        static readonly Dictionary<int, FaceRows> Rows = new()
        {
            { 1, new(0.015f, 0.555f, 0.66f) }, { 2, new(0.018f, 0.555f, 0.68f) }, { 3, new(0.047f, 0.56f, 0.66f) }, { 4, new(0.034f, 0.52f, 0.64f) }, { 5, new(0.028f, 0.55f, 0.62f) },
            { 6, new(0.034f, 0.555f, 0.63f) }, { 7, new(0.026f, 0.53f, 0.66f) }, { 8, new(0.021f, 0.57f, 0.68f) }, { 9, new(0.021f, 0.58f, 0.67f, 0.665f) }, { 10, new(0.069f, 0.61f, 0.68f) },
            { 11, new(0.02f, 0.55f, 0.62f) }, { 12, new(0f, 0.47f, 0.62f) }, { 13, new(0.032f, 0.555f, 0.67f) }, { 14, new(0f, 0.56f, 0.64f) }, { 15, new(0.029f, 0.525f, 0.61f) },
            { 16, new(0f, 0.45f, 0.62f) }, { 17, new(0.016f, 0.535f, 0.7f) }, { 18, new(0.193f, 0.665f, 0.74f) }, { 19, new(0.05f, 0.56f, 0.65f) }, { 20, new(0.141f, 0.535f, 0.61f) },
            { 21, new(0.164f, 0.665f, 0.76f) }, { 22, new(0.077f, 0.58f, 0.65f) }, { 23, new(0.287f, 0.75f, 0.83f) }, { 24, new(0.175f, 0.67f, 0.77f) }, { 25, new(0.027f, 0.545f, 0.62f) },
            { 26, new(0f, 0.495f, 0.58f) }, { 27, new(0.166f, 0.655f, 0.77f) }, { 28, new(0.034f, 0.575f, 0.68f) }, { 29, new(0.466f, 0.835f, 0.9f) }, { 30, new(0.126f, 0.585f, 0.66f) },
        };
        public static FaceRows RowsOf(int portrait) => Rows.TryGetValue(portrait, out var r) ? r : new FaceRows(0.02f, 0.56f, 0.66f);

        // C260 온도계 자리: 이마 높이(머리 끝 ~ 턱 끝의 40%)에서 머리(머리카락 포함)의 왼쪽 · 오른쪽 옆선 (그림 폭 비율, 측정구 높이 ±0.07 안에서 가장 바깥. 받은 그림 30장 실측)
        static readonly Dictionary<int, (float left, float right)> HeadSides = new()
        {
            { 1, (0.162f, 0.859f) }, { 2, (0.195f, 0.843f) }, { 3, (0.174f, 0.803f) }, { 4, (0.239f, 0.786f) }, { 5, (0.228f, 0.781f) },
            { 6, (0.194f, 0.796f) }, { 7, (0.140f, 0.842f) }, { 8, (0.165f, 0.806f) }, { 9, (0.194f, 0.821f) }, { 10, (0.201f, 0.787f) },
            { 11, (0.164f, 0.853f) }, { 12, (0.188f, 0.775f) }, { 13, (0.114f, 0.863f) }, { 14, (0.169f, 0.826f) }, { 15, (0.209f, 0.778f) },
            { 16, (0.191f, 0.856f) }, { 17, (0.187f, 0.845f) }, { 18, (0.209f, 0.880f) }, { 19, (0.146f, 0.810f) }, { 20, (0.247f, 0.746f) },
            { 21, (0.144f, 0.840f) }, { 22, (0.195f, 0.795f) }, { 23, (0.177f, 0.811f) }, { 24, (0.204f, 0.819f) }, { 25, (0.144f, 0.850f) },
            { 26, (0.208f, 0.778f) }, { 27, (0.171f, 0.831f) }, { 28, (0.203f, 0.801f) }, { 29, (0.137f, 0.860f) }, { 30, (0.208f, 0.772f) },
        };
        public const float ForeheadAt = 0.4f;
        public static (float left, float right, float row) HeadSide(int portrait)
        {
            var r = RowsOf(portrait);
            var (l, x) = HeadSides.TryGetValue(portrait, out var h) ? h : (0.15f, 0.85f);
            return (l, x, r.Top + ForeheadAt * (r.Chin - r.Top));
        }

        public const float NeckExtra = 0.07f;  // 목 김: 턱 끝 ~ 옷깃을 이만큼 길게 (그림 높이 비율). 얼굴 크기는 그대로
        const float HeadGap = 0.01f;           // 올릴 때 머리 위에 남기는 빈 곳
        const float ChinGap = 0.06f, ChinGapMin = 0.02f; // 일반: 턱 아래로 보이는 폭 (머리 위에 빈 곳이 있을 때 · 최소)
        const float NeckGap = 0.11f;           // 목 김: 턱 아래로 보이는 폭 (목이 보여야 함)
        // 초상 칸 아래쪽 중 인물 창 틀(아래 테두리 130/843)에 가리는 비율
        static readonly float FrameCover = Mathf.Max(0f, (130f / 843f - NpcLayout.WinFace.y) / (NpcLayout.WinFace.w - NpcLayout.WinFace.y));

        // 부스 초상 자리: 크기(1 = 칸 폭)와 위로 올림(그림 높이 비율). visible = 틀 위로 보이는 높이 ÷ 그림 높이
        //   턱 아래 폭이 모자라면 머리 위 빈 곳만큼 올리고, 그래도 모자라면 크기를 줄임 → 머리 끝 · 턱 끝이 늘 보임
        public static (float scale, float lift) BoothFit(Face f, float visible)
        {
            var r = RowsOf(f.Portrait);
            bool neck = f.Neck == 1;
            float want = neck ? Mathf.Max(r.Chin + NeckGap, BoothPortrait.MapRow(r.Show, r, NeckExtra) + ChinGapMin) : r.Show + ChinGap;
            float min = neck ? want : r.Show + ChinGapMin;
            float lift = Mathf.Clamp(want - visible, 0f, Mathf.Max(0f, r.Top - HeadGap));
            if (min - lift <= visible) return (1f, lift);
            float scale = (visible - HeadGap) / (min - r.Top);
            if (scale * r.Top < HeadGap) scale = visible / min;
            return (scale, Mathf.Max(0f, scale * r.Top - HeadGap));
        }

        static readonly Dictionary<int, Sprite> _portraits = new();

        public static Sprite Portrait(int id)
        {
            if (id <= 0) return null;
            if (_portraits.TryGetValue(id, out var s)) return s;
            var tex = Resources.Load<Texture2D>($"Portraits/p{id:00}");
            if (tex != null) s = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            _portraits[id] = s;
            return s;
        }

        // topAlign: 그림 폭을 칸 폭에 맞추고 위쪽(머리)을 칸 위에 붙임. 칸보다 길면 아래(가슴)가 잘림 — 부스 초상 (C050)
        public static void Draw(Transform area, Face f, Color bg, bool topAlign = false)
        {
            Ui.Clear(area);
            if (topAlign) { LastTop = null; LastTopImage = null; }
            var portrait = Portrait(f.Portrait);
            if (portrait != null) { if (topAlign) DrawPortraitTop(area, f, portrait); else DrawPortrait(area, f, portrait); return; }

            Ui.Box(area, "Bg", 0, 0, 1, 1, bg);
            Color skin = Skins[f.Skin % Skins.Length], hair = Hairs[f.Hair % Hairs.Length];
            float lift = f.Neck == 1 ? 0.1f : 0f;          // 목이 길면 머리가 올라감
            float hy0 = 0.28f + lift, hy1 = 0.84f + lift;   // 머리 위·아래

            Ui.Box(area, "Body", 0.12f, 0f, 0.88f, 0.17f, Coat);
            Ui.Box(area, "Neck", 0.42f, 0.15f, 0.58f, hy0 + 0.05f, skin * 0.92f);
            Ui.Circle(area, "Head", 0.25f, hy0, 0.75f, hy1, skin);

            switch (f.Hair % 4)
            {
                case 0: Ui.Box(area, "Hair", 0.27f, hy1 - 0.13f, 0.73f, hy1 + 0.01f, hair); break;              // 짧은 머리
                case 1: Ui.Circle(area, "Hair", 0.28f, hy1 - 0.15f, 0.72f, hy1 + 0.09f, hair); break;           // 둥근 머리
                case 2: Ui.Box(area, "Hair", 0.22f, hy0 + 0.2f, 0.33f, hy1, hair); Ui.Box(area, "Hair2", 0.67f, hy0 + 0.2f, 0.78f, hy1, hair); Ui.Box(area, "Hair3", 0.27f, hy1 - 0.08f, 0.73f, hy1 + 0.01f, hair); break; // 긴 머리
                default: Ui.Box(area, "Hat", 0.24f, hy1 - 0.1f, 0.76f, hy1 + 0.06f, new Color(0.2f, 0.22f, 0.26f)); break; // 모자
            }

            float h = hy1 - hy0;
            float ey = hy0 + h * 0.55f + f.EyeOffset * 0.07f; // 외부인: 눈이 위·아래로 어긋남
            Ui.Circle(area, "EyeL", 0.36f, ey - 0.035f, 0.43f, ey + 0.035f, Eye);
            Ui.Circle(area, "EyeR", 0.57f, ey - 0.035f, 0.64f, ey + 0.035f, Eye);
            Ui.Box(area, "Mouth", 0.44f, hy0 + h * 0.2f, 0.56f, hy0 + h * 0.24f, new Color(0.45f, 0.2f, 0.18f));
            foreach (var img in area.GetComponentsInChildren<Image>()) img.raycastTarget = false;
        }

        // 초상 그림을 칸에 꽉 채움 (비율 유지, 넘치는 쪽은 잘림). 서류·DB 사진.
        // C191 (4차 회의 261201 안건 2 "인물 사진 머리가 잘리는 문제는 중앙 정렬"): 전에는 그림 아래(어깨) 기준이라 칸이 넓으면
        //   넘친 높이가 모두 위(머리)에서 잘림 → 가운데 기준으로 위·아래를 같게 자름
        static void DrawPortrait(Transform area, Face f, Sprite s)
        {
            if (area.GetComponent<RectMask2D>() == null) area.gameObject.AddComponent<RectMask2D>();
            var img = Ui.Picture(area, "Portrait", 0, 0, 1, 1, s);
            var rt = img.rectTransform;
            rt.pivot = new Vector2(0.5f, 0.5f);
            var fit = img.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fit.aspectRatio = s.rect.width / s.rect.height;
            rt.localScale = PortraitScale(f);
        }

        // 부스 초상: 칸 폭을 꽉 채움 (3:4 유지), 넘치는 아래쪽은 잘림. 올림 · 크기는 BoothFit (C250 재작업. 전에는 위 맞춤 · p29만 아래 맞춤 C137)
        static void DrawPortraitTop(Transform area, Face f, Sprite s)
        {
            if (area.GetComponent<RectMask2D>() == null) area.gameObject.AddComponent<RectMask2D>();
            var holder = Ui.Rect(area, "PortraitTop", 0, 1, 1, 1);
            holder.pivot = new Vector2(0.5f, 1f);
            var hf = holder.gameObject.AddComponent<AspectRatioFitter>();
            hf.aspectMode = AspectRatioFitter.AspectMode.WidthControlsHeight;
            hf.aspectRatio = s.rect.width / s.rect.height;
            var size = ((RectTransform)area).rect.size;
            float visible = size.x > 1f && size.y > 1f ? size.y * (1f - FrameCover) / (size.x / hf.aspectRatio) : 0.638f; // 0.638 = 16:9 화면 값
            var (scale, lift) = BoothFit(f, visible);
            var img = Ui.Picture(holder, "Portrait", 0, lift, 1, 1 + lift, s);
            img.raycastTarget = false;
            var shape = img.gameObject.AddComponent<BoothPortrait>();
            shape.Rows = RowsOf(f.Portrait); shape.Extra = f.Neck == 1 ? NeckExtra : 0f; shape.Fill = 1f / scale;
            var rt = img.rectTransform;
            rt.pivot = new Vector2(0.5f, 1f); // 위 기준
            rt.anchoredPosition = Vector2.zero;
            rt.localScale = new Vector3(PortraitScale(f).x * scale, scale, 1f);
            LastTop = holder; LastTopImage = img; LastTopScale = rt.localScale;
        }

        // 마지막으로 그린 부스 초상 (입장·퇴장 움직임용, C120). holder를 옮기고 img 색으로 검정 실루엣 ↔ 원래 색
        public static RectTransform LastTop;
        public static Image LastTopImage;
        public static Vector3 LastTopScale = Vector3.one; // 서 있을 때 크기 (외부인 좌우 반전 포함). 걸을 때 반전은 VisitorWalk (C191)
    }

    // 부스 초상 모양 (C250 재작업): 목 김이면 턱 끝 ~ 옷깃 줄만 세로로 늘리고 그 아래는 그만큼 내림. 얼굴은 그대로.
    //   크기를 줄인 초상은 그림 양옆 끝 (폭 5%)을 칸 끝까지 늘려 어깨가 세로로 잘린 자국이 안 보이게 함
    public class BoothPortrait : BaseMeshEffect
    {
        public FaceView.FaceRows Rows;
        public float Extra;     // 늘리는 길이 (그림 높이 비율)
        public float Fill = 1f; // 칸 폭 ÷ 그림 폭 (1 이상)
        public float Down;      // 그림 맨 아래 줄을 아래로 더 늘리는 길이 (그림 높이 비율). 뒤에 줄 선 실루엣이 바닥에서 잘리지 않게 (C280)
        const float Side = 0.05f;
        // C280: 뒤 배경이 초상 칸 밖까지 이어져, 그림 양옆 끝에서 어깨가 세로로 잘려 보임 → 끝 줄을 바깥 아래로 비스듬히 늘려 어깨선이 이어지게 (폭 · 내려가는 길이, 그림 폭 비율)
        public const float Skirt = 0.3f, SkirtDrop = 0.36f;
        public bool Slope = true; // false: 비스듬히 늘리지 않음 (줄 선 실루엣은 팔처럼 곧게 내려감)
        const float Edge = 0.004f; // 맨 끝 픽셀 안쪽

        // 그림의 줄(위 0 → 아래 1)이 그려지는 자리
        public static float MapRow(float row, FaceView.FaceRows r, float extra) => row + extra * Mathf.InverseLerp(r.Chin, r.Collar, row);

        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive() || vh.currentVertCount != 4) return;
            var a = new UIVertex(); var b = new UIVertex();
            vh.PopulateUIVertex(ref a, 0); // 왼쪽 아래
            vh.PopulateUIVertex(ref b, 2); // 오른쪽 위
            float w = b.position.x - a.position.x, h = b.position.y - a.position.y, over = w * (Fill - 1f) * 0.5f;
            float side = Slope ? w * Skirt : 0f, fall = Slope ? w * SkirtDrop : 0f;
            // (그림 x, 옆으로 옮김, 아래로 내림)
            var xs = new[] { (Edge, -over - side, fall), (Edge, -over, 0f), (Side, 0f, 0f), (1f - Side, 0f, 0f), (1f - Edge, over, 0f), (1f - Edge, over + side, fall) };
            var ys = new[] { 0f, Rows.Chin, Rows.Collar, 1f, 1f + Down };
            vh.Clear();
            var v = a;
            foreach (float y in ys)
                foreach (var (x, move, drop) in xs)
                {
                    v.position = new Vector3(a.position.x + w * x + move, b.position.y - h * MapRow(y, Rows, Extra) - drop, a.position.z);
                    v.uv0 = new Vector4(Mathf.Lerp(a.uv0.x, b.uv0.x, x), Mathf.Lerp(b.uv0.y, a.uv0.y, Mathf.Min(y, 1f - Edge)), 0f, 0f);
                    vh.AddVert(v);
                }
            int n = xs.Length;
            for (int r = 0; r < ys.Length - 1; r++)
                for (int c = 0; c < n - 1; c++)
                {
                    int i = r * n + c;
                    vh.AddTriangle(i, i + 1, i + n + 1); vh.AddTriangle(i, i + n + 1, i + n);
                }
        }
    }
}
