using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ProtocolSeoul.Game
{
    // 방문자 얼굴. 초상 그림(Art/Portraits/Resources/Portraits/pNN.png, C038)이 있으면 그림, 없으면 도형 얼굴.
    // 외부인: 같은 초상을 좌우 반전, 목 김(Neck = 1)은 반전 + 위로 늘림 — 보고서 9-6, C081.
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

        // C137: 인물이 그림 아래쪽에 작게 그려진 초상 (위 빈 벽이 큼). 위 맞춤이면 머리 윗부분만 보여 아래(어깨)를 칸 아래에 맞춤
        static readonly HashSet<int> BottomAlign = new() { 29 };
        public static bool IsBottomAlign(int portrait) => BottomAlign.Contains(portrait);

        // 부스 초상: 칸 폭을 꽉 채움 (3:4 유지). 위를 맞추고 넘치는 아래쪽을 자름 (BottomAlign은 아래를 맞추고 위를 자름)
        static void DrawPortraitTop(Transform area, Face f, Sprite s)
        {
            if (area.GetComponent<RectMask2D>() == null) area.gameObject.AddComponent<RectMask2D>();
            bool bottom = BottomAlign.Contains(f.Portrait);
            var holder = bottom ? Ui.Rect(area, "PortraitTop", 0, 0, 1, 0) : Ui.Rect(area, "PortraitTop", 0, 1, 1, 1);
            holder.pivot = new Vector2(0.5f, bottom ? 0f : 1f);
            var hf = holder.gameObject.AddComponent<AspectRatioFitter>();
            hf.aspectMode = AspectRatioFitter.AspectMode.WidthControlsHeight;
            hf.aspectRatio = s.rect.width / s.rect.height;
            var img = Ui.Picture(holder, "Portrait", 0, 0, 1, 1, s);
            img.raycastTarget = false;
            var rt = img.rectTransform;
            rt.pivot = new Vector2(0.5f, 1f); // 목 늘림(외부인)도 위 기준 → 머리 위가 잘리지 않음
            rt.anchoredPosition = Vector2.zero;
            rt.localScale = PortraitScale(f);
            LastTop = holder; LastTopImage = img; LastTopScale = rt.localScale;
        }

        // 마지막으로 그린 부스 초상 (입장·퇴장 움직임용, C120). holder를 옮기고 img 색으로 검정 실루엣 ↔ 원래 색
        public static RectTransform LastTop;
        public static Image LastTopImage;
        public static Vector3 LastTopScale = Vector3.one; // 서 있을 때 크기 (외부인 좌우 반전 포함). 걸을 때 반전은 VisitorWalk (C191)
    }
}
