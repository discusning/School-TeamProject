using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProtocolSeoul.Game
{
    // 임시 UI 도구 (보고서 9장: 회색 상자·도형 임시 그림). 디자인 시안이 오면 같은 자리에 그림만 바꿔 끼운다.
    // 위치는 부모 기준 비율(0~1)로 준다.
    // C229 (받은 QA 261213 김도경 4): Unity 6.7 경고 UAL0010 · UAL0013 없앰. 정적 값은 지금처럼 남김 (자동 정리 안 함, 동작 그대로)
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class Ui
    {
        public static Font Font;
        static Sprite _circle;

        // ───── 게임 글꼴 (C234, 2026-12-22 사용자 "Neo둥근모 사용해 보는 것으로") ─────
        // 되돌리기: 이 한 줄만 바꿈. "Fonts/NotoSansKR" = 원래 글꼴 (크기 맞춤 · 점 필터도 함께 꺼짐). 둥근모꼴은 ttf를 Resources/Fonts에 넣고 그 이름으로
        // Neo둥근모에 없는 글자는 NotoSansKR로 대체 (NeoDunggeunmo.ttf.meta fallbackFontReferences)
        public const string FontPath = "Fonts/NeoDunggeunmo";
        public static bool PixelFont => FontPath.EndsWith("NeoDunggeunmo");

        public static Font LoadFont()
        {
            var f = Resources.Load<Font>(FontPath) ?? Resources.Load<Font>("Fonts/NotoSansKR");
            if (PixelFont && f != null)
            {
                // 픽셀 글꼴이 흐리지 않게 글자 그림을 점 필터로 (글자 그림이 다시 만들어질 때마다)
                static void Point(Font x) { if (x == Font && x.material != null && x.material.mainTexture != null) x.material.mainTexture.filterMode = FilterMode.Point; }
                UnityEngine.Font.textureRebuilt -= Point;
                UnityEngine.Font.textureRebuilt += Point;
                Font = f;
                Point(f);
            }
            return f;
        }

        // 픽셀 글꼴 크기 (C234): Neo둥근모 원래 크기 16px의 배수 우선. 20px 기준(X23)과 겹치는 20~28 → 24, 29~39 → 32, 40~55 → 48, 그 위 16 배수.
        //   20 미만(탁자 위 작은 서류처럼 줄여 그리는 칸)과 0은 그대로. 원래 글꼴이면 그대로
        public static int Size(int s)
        {
            if (!PixelFont || s < 20) return s;
            if (s <= 28) return 24;
            if (s < 40) return 32;
            if (s < 56) return 48;
            return Mathf.RoundToInt(s / 16f) * 16;
        }

        // 줄 간격 (C234): 원래 글꼴 NotoSansKR 줄 높이 1.448em, Neo둥근모 1.0em → 코드에 적힌 간격(NotoSansKR 기준)에 1.45를 곱해 줄 사이 거리를 그대로 둠.
        //   간격을 적지 않은 글은 Label에서 1.2 (Neo둥근모 글자가 위아래로 붙지 않게)
        public static float Spacing(float s) => PixelFont ? s * 1.45f : s;
        public static float DefaultSpacing => PixelFont ? 1.2f : 1f;


        // 색 (2050 통제 구역 느낌 — 임시)
        public static readonly Color Bg = new(0.11f, 0.12f, 0.13f);
        public static readonly Color Booth = new(0.17f, 0.19f, 0.22f);
        public static readonly Color Desk = new(0.24f, 0.2f, 0.16f);
        public static readonly Color Paper = new(0.91f, 0.88f, 0.79f);
        public static readonly Color Ink = new(0.15f, 0.13f, 0.11f);
        public static readonly Color Terminal = new(0.03f, 0.07f, 0.05f);
        public static readonly Color TermText = new(0.45f, 0.9f, 0.55f);
        public static readonly Color PassGreen = new(0.18f, 0.49f, 0.2f);
        public static readonly Color DenyRed = new(0.72f, 0.11f, 0.11f);
        public static readonly Color Disabled = new(0.3f, 0.3f, 0.3f);
        public static readonly Color Pick = new(1f, 0.85f, 0.2f);
        public static readonly Color Light = new(0.92f, 0.92f, 0.9f);
        public static readonly Color Dim = new(0f, 0f, 0f, 0.82f);

        public static Color Solid(Color c) { c.a = 1f; return c; }

        public static RectTransform Rect(Transform parent, string name, float x0, float y0, float x1, float y1, float pad = 0f)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = new Vector2(x0, y0);
            rt.anchorMax = new Vector2(x1, y1);
            rt.offsetMin = new Vector2(pad, pad);
            rt.offsetMax = new Vector2(-pad, -pad);
            return rt;
        }

        public static Image Box(Transform parent, string name, float x0, float y0, float x1, float y1, Color c, float pad = 0f)
        {
            var img = Rect(parent, name, x0, y0, x1, y1, pad).gameObject.AddComponent<Image>();
            img.color = c;
            return img;
        }

        public static Image Circle(Transform parent, string name, float x0, float y0, float x1, float y1, Color c)
        {
            var img = Box(parent, name, x0, y0, x1, y1, c);
            img.sprite = CircleSprite();
            img.preserveAspect = false;
            return img;
        }

        public static Text Label(Transform parent, string name, float x0, float y0, float x1, float y1, string text, int size, Color c, TextAnchor align = TextAnchor.MiddleLeft, float pad = 0f)
        {
            var t = Rect(parent, name, x0, y0, x1, y1, pad).gameObject.AddComponent<Text>();
            t.font = Font;
            t.fontSize = Size(size);
            t.lineSpacing = DefaultSpacing;
            t.color = c;
            t.alignment = align;
            t.text = text;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            return t;
        }

        public static Button Button(Transform parent, string name, float x0, float y0, float x1, float y1, string text, Color bg, Color fg, int size, Action onClick, float pad = 0f)
        {
            var img = Box(parent, name, x0, y0, x1, y1, bg, pad);
            var b = img.gameObject.AddComponent<Button>();
            var colors = b.colors;
            colors.highlightedColor = new Color(1.15f, 1.15f, 1.15f);
            colors.pressedColor = new Color(0.8f, 0.8f, 0.8f);
            colors.disabledColor = new Color(0.45f, 0.45f, 0.45f);
            b.colors = colors;
            if (onClick != null) b.onClick.AddListener(() => onClick());
            Label(img.transform, "Text", 0, 0, 1, 1, text, size, fg, TextAnchor.MiddleCenter, 4);
            return b;
        }

        // 가로 슬라이더 0~1 (C214 설정 창 음량). 바탕 · 채움 · 손잡이는 색 상자
        public static Slider Slider(Transform parent, string name, float x0, float y0, float x1, float y1, float value, Color fill, Action<float> onChange)
        {
            var root = Rect(parent, name, x0, y0, x1, y1);
            var bg = Box(root, "Background", 0f, 0.35f, 1f, 0.65f, new Color(0.08f, 0.09f, 0.1f));
            var fillArea = Rect(root, "Fill Area", 0f, 0.35f, 1f, 0.65f);
            var fillImg = Box(fillArea, "Fill", 0f, 0f, 0f, 1f, fill);
            fillImg.raycastTarget = false;
            var handleArea = Rect(root, "Handle Slide Area", 0f, 0f, 1f, 1f);
            var handle = Box(handleArea, "Handle", 0f, 0f, 0f, 1f, Light);
            handle.rectTransform.sizeDelta = new Vector2(24f, 0f);
            var s = root.gameObject.AddComponent<Slider>();
            s.fillRect = fillImg.rectTransform;
            s.handleRect = handle.rectTransform;
            s.targetGraphic = handle;
            s.direction = UnityEngine.UI.Slider.Direction.LeftToRight;
            s.minValue = 0f; s.maxValue = 1f;
            s.SetValueWithoutNotify(value);
            bg.raycastTarget = true;
            if (onChange != null) s.onValueChanged.AddListener(v => onChange(v));
            return s;
        }

        // ───── 받은 UI 그림 (Art/UI/Resources/UI, C037) ─────
        static readonly System.Collections.Generic.Dictionary<string, Sprite> _art = new();

        // 한 번 만든 그림은 key로 다시 씀. 파일이 없으면 null도 기억 (C218: Art · ArtPart · ArtPartSliced에 같은 코드가 3번 있던 것을 모음)
        static Sprite Cached(string key, string name, System.Func<Texture2D, Sprite> make)
        {
            if (_art.TryGetValue(key, out var s)) return s;
            var tex = Resources.Load<Texture2D>("UI/" + name);
            if (tex != null) s = make(tex);
            _art[key] = s;
            return s;
        }

        // 그림 불러오기. border > 0 이면 테두리를 지키며 늘어나는(9칸) 그림. 파일이 없으면 null → 부르는 쪽이 색 상자로 대신함.
        public static Sprite Art(string name, float border = 0f) => Cached(name + "|" + border, name,
            tex => Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(border, border, border, border)));

        // 여러 칸이 한 장에 그려진 그림에서 한 칸만 잘라 씀 (C123). x·y는 원본 왼쪽 위 기준 px. 원본 파일은 그대로. 파일이 없으면 null
        public static Sprite ArtPart(string name, int x, int y, int w, int h) => Cached($"{name}|{x},{y},{w},{h}", name, tex =>
        {
            var s = Sprite.Create(tex, new Rect(x, tex.height - y - h, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            s.name = $"{name}_{x}_{y}";
            return s;
        });

        // ArtPart와 같되 테두리(왼·아래·오른·위 px)를 지키고 가운데만 늘어나는 그림 (C149). Sliced와 함께 씀
        public static Sprite ArtPartSliced(string name, int x, int y, int w, int h, Vector4 border) => Cached($"{name}|{x},{y},{w},{h}|{border}", name, tex =>
        {
            var s = Sprite.Create(tex, new Rect(x, tex.height - y - h, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
            s.name = $"{name}_{x}_{y}_sliced";
            return s;
        });

        // 한 장 안의 상태 칸들 (rects: x, y, w, h). 하나라도 없으면 null
        public static Sprite[] ArtParts(string name, params RectInt[] rects)
        {
            var a = new Sprite[rects.Length];
            for (int i = 0; i < rects.Length; i++) { a[i] = ArtPart(name, rects[i].x, rects[i].y, rects[i].width, rects[i].height); if (a[i] == null) return null; }
            return a;
        }

        // 그림 한 장 (색 곱하기 없음)
        public static Image Picture(Transform parent, string name, float x0, float y0, float x1, float y1, Sprite sprite)
        {
            var img = Box(parent, name, x0, y0, x1, y1, Color.white);
            img.sprite = sprite;
            img.raycastTarget = false;
            return img;
        }

        // 부모 칸 안에 그림 비율(가로/세로)을 지키는 가운데 칸. 그림 위 글자 칸 위치를 그림 기준 비율로 줄 수 있음.
        public static RectTransform Fit(Transform parent, string name, float x0, float y0, float x1, float y1, float aspect)
        {
            var box = Rect(parent, name, x0, y0, x1, y1);
            var inner = Rect(box, "Fit", 0, 0, 1, 1);
            var f = inner.gameObject.AddComponent<AspectRatioFitter>();
            f.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            f.aspectRatio = aspect;
            return inner;
        }

        // 테두리 그림(9칸)을 칸 높이에 맞춰 테두리 두께도 같이 줄임
        public static void Sliced(Image img, Sprite sprite)
        {
            img.sprite = sprite;
            img.type = Image.Type.Sliced;
            img.color = Color.white;
            if (img.GetComponent<SliceFit>() == null) img.gameObject.AddComponent<SliceFit>();
        }

        // 그림 버튼: 기본·마우스 올림·클릭·비활성 4장을 바꿔 끼움. 글자는 게임 글꼴로 그림 위에 씀.
        public static Button SpriteButton(Transform parent, string name, float x0, float y0, float x1, float y1, string text, Sprite[] states, Color fg, int size, Action onClick)
        {
            var b = Button(parent, name, x0, y0, x1, y1, text, Color.white, fg, size, onClick);
            SetSprites(b, states);
            return b;
        }

        // states: 0 기본 · 1 마우스 올림 · 2 클릭 · 3 비활성 (없으면 기본)
        public static void SetSprites(Button b, Sprite[] states)
        {
            if (states == null || states[0] == null) return;
            b.image.sprite = states[0];
            b.image.color = Color.white;
            b.transition = Selectable.Transition.SpriteSwap;
            b.spriteState = new SpriteState
            {
                highlightedSprite = states[1],
                pressedSprite = states[2],
                selectedSprite = states[0],
                disabledSprite = states.Length > 3 ? states[3] : states[0],
            };
        }

        // 칸에 안 들어가면 글자 크기를 줄임 (fontSize가 최대)
        public static Text Shrink(Text t, int min)
        {
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = min;
            t.resizeTextMaxSize = t.fontSize;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            return t;
        }

        public static Sprite[] ArtSet(params string[] names)
        {
            var a = new Sprite[names.Length];
            for (int i = 0; i < names.Length; i++) a[i] = Art(names[i]);
            return a;
        }

        // 칸 가장자리 안쪽에 선 4개로 그린 테두리 (C255 대조 대상 서류). 두께 w = 화면 기준 px. 클릭은 받지 않음
        public static GameObject LineFrame(Transform parent, string name, float w, Color c)
        {
            var f = Rect(parent, name, 0, 0, 1, 1);
            void Line(string n, float x0, float y0, float x1, float y1, Vector2 min, Vector2 max)
            {
                var img = Box(f, n, x0, y0, x1, y1, c);
                img.raycastTarget = false;
                img.rectTransform.offsetMin = min; img.rectTransform.offsetMax = max;
            }
            Line("Top", 0, 1, 1, 1, new Vector2(0, -w), Vector2.zero);
            Line("Bottom", 0, 0, 1, 0, Vector2.zero, new Vector2(0, w));
            Line("Left", 0, 0, 0, 1, Vector2.zero, new Vector2(w, 0));
            Line("Right", 1, 0, 1, 1, new Vector2(-w, 0), Vector2.zero);
            return f.gameObject;
        }

        public static void Clear(Transform t)
        {
            for (int i = t.childCount - 1; i >= 0; i--) UnityEngine.Object.Destroy(t.GetChild(i).gameObject);
        }

        // 둥근 모서리 칸 (9칸, 모서리 반지름 10px). Image.type = Sliced와 함께 씀 (C213 매뉴얼 표)
        static Sprite _round;
        public static Sprite RoundSprite()
        {
            if (_round != null) return _round;
            const int n = 32, r = 10;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float cx = Mathf.Clamp(x + 0.5f, r, n - r), cy = Mathf.Clamp(y + 0.5f, r, n - r);
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy));
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(r - d + 0.5f) * 255));
                }
            tex.SetPixels32(px);
            tex.Apply();
            _round = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(r, r, r, r));
            return _round;
        }

        static Sprite CircleSprite()
        {
            if (_circle != null) return _circle;
            const int n = 128;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            float r = n / 2f - 1f;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n / 2f, n / 2f));
                    byte a = (byte)(Mathf.Clamp01(r - d + 0.5f) * 255);
                    px[y * n + x] = new Color32(255, 255, 255, a);
                }
            tex.SetPixels32(px);
            tex.Apply();
            _circle = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
            return _circle;
        }
    }

    // 9칸 그림의 테두리 두께를 칸 높이 비율대로 맞춤 (원본 높이 ÷ 칸 높이)
    [RequireComponent(typeof(Image))]
    public class SliceFit : MonoBehaviour
    {
        Image _img;
        void OnEnable() => Apply();
        void OnRectTransformDimensionsChange() => Apply();
        void Apply()
        {
            if (_img == null) _img = GetComponent<Image>();
            if (_img == null || _img.sprite == null) return;
            float h = ((RectTransform)transform).rect.height;
            if (h <= 1f) return;
            float m = _img.sprite.rect.height / h;
            if (!Mathf.Approximately(_img.pixelsPerUnitMultiplier, m)) _img.pixelsPerUnitMultiplier = m;
        }
    }

    // 끌어 옮기기 (4차 회의 261124 안건 2, C114): 누른 채 끌면 Target이 부모 칸 안에서 따라 움직이고 놓은 자리에 남음.
    //   짧게 누르기만 하면 끌기가 시작되지 않음 → 같은 물체의 버튼 클릭이 그대로 됨. 끌기가 시작되면 그 누름의 클릭은 취소.
    //   집는 동안 GrabScale 배율로 커지고, 놓으면 원래 크기로 돌아옴.
    //   C255 (12/24 사용자): 집는 동안에도 탁자 위 서류 그림 그대로 (전에는 받은 집기 그림 doc_grab_* 으로 바뀌어 서류가 달라 보임)
    public class DragMove : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public RectTransform Target;
        // 끌 수 있는 범위. 비우면 부모 칸 (C188: 서류는 서류 검토 칸 전체. 전에는 부모 Tray가 칸 위 10%를 비워 둬 투명 벽처럼 막힘)
        public RectTransform Bounds;
        public Func<bool> CanDrag;      // false면 끌리지 않음 (누름은 클릭으로 처리)
        public Action Dropped;
        public float GrabScale = 1.15f;
        public bool Dragging { get; private set; }

        Vector2 _last;

        RectTransform Area => Target != null ? Target.parent as RectTransform : null;

        public void OnBeginDrag(PointerEventData e)
        {
            if (Target == null || Area == null || (CanDrag != null && !CanDrag())) { e.pointerDrag = null; return; }
            e.eligibleForClick = false; // 끈 누름은 클릭(확대)으로 치지 않음
            Dragging = true;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(Area, e.position, e.pressEventCamera, out _last);
            Target.SetAsLastSibling(); // 다른 서류 위로
            Target.localScale = new Vector3(GrabScale, GrabScale, 1f);
        }

        public void OnDrag(PointerEventData e)
        {
            if (!Dragging) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(Area, e.position, e.pressEventCamera, out var p)) return;
            Vector3 pos = Target.localPosition + (Vector3)(p - _last);
            _last = p;
            // 끌 수 있는 범위(Bounds, 없으면 부모 칸) 밖으로 나가지 않게 (원래 크기 기준)
            Rect a = BoundsInArea(), r = Target.rect;
            pos.x = Mathf.Clamp(pos.x, a.xMin - r.xMin, Mathf.Max(a.xMin - r.xMin, a.xMax - r.xMax));
            pos.y = Mathf.Clamp(pos.y, a.yMin - r.yMin, Mathf.Max(a.yMin - r.yMin, a.yMax - r.yMax));
            Target.localPosition = pos;
        }

        // Bounds 칸을 부모 칸(Area) 좌표로 (Target.localPosition과 같은 좌표)
        public Rect BoundsInArea()
        {
            if (Bounds == null || Bounds == Area) return Area.rect;
            var c = new Vector3[4];
            Bounds.GetWorldCorners(c);
            Vector2 lo = Area.InverseTransformPoint(c[0]), hi = Area.InverseTransformPoint(c[2]);
            return Rect.MinMaxRect(Mathf.Min(lo.x, hi.x), Mathf.Min(lo.y, hi.y), Mathf.Max(lo.x, hi.x), Mathf.Max(lo.y, hi.y));
        }

        public void OnEndDrag(PointerEventData e) => Release(true);

        void OnDisable() => Release(false);

        void Release(bool notify)
        {
            if (!Dragging) return;
            Dragging = false;
            if (Target != null) Target.localScale = Vector3.one;
            if (notify) Dropped?.Invoke();
        }
    }

    // 마우스를 댄 동안만 보이는 것 (C255 상자 속 도구 · C258 탁자 위 서류): 윤곽 테두리 (누를 수 있을 때만) · 이름 글
    public class HoverShow : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public GameObject Line, Label;
        bool _on;
        public void OnPointerEnter(PointerEventData e) => Show(true);
        public void OnPointerExit(PointerEventData e) => Show(false);
        void Update() { if (_on) Show(true); } // 댄 채로 도구를 쓰면 (한 번만 쓸 수 있음) 테두리가 꺼짐

        public void Show(bool on)
        {
            _on = on;
            var b = GetComponent<Button>();
            if (Line != null) Line.SetActive(on && b != null && b.IsInteractable());
            if (Label != null) Label.SetActive(on);
        }
    }

    // 네모 칸 안에서 다각형 모양 안쪽만 마우스를 받음 (C255). Points = 칸 기준 비율 (왼쪽 아래 0,0)
    public class ShapeHit : MonoBehaviour, ICanvasRaycastFilter
    {
        public Vector2[] Points;
        public bool IsRaycastLocationValid(Vector2 sp, Camera cam)
        {
            var rt = (RectTransform)transform;
            if (Points == null || !RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, sp, cam, out var l)) return true;
            var p = Rect.PointToNormalized(rt.rect, l);
            bool inside = false;
            for (int i = 0, j = Points.Length - 1; i < Points.Length; j = i++)
                if (Points[i].y > p.y != Points[j].y > p.y && p.x < (Points[j].x - Points[i].x) * (p.y - Points[i].y) / (Points[j].y - Points[i].y) + Points[i].x) inside = !inside;
            return inside;
        }
    }

    // 검사 안내 줄 그림 (C123, 09번 4종: 0 안내 · 1 일치 · 2 불일치 · 3 관련 없음). 글자가 비면 그림도 숨김.
    //   종류는 Set으로 정하고, 그 뒤 글자가 바뀌면(다른 안내) 0 안내로 돌아감. 글자색은 그림 위에서 읽히게 밝은 색으로 맞춤
    public class InspectLineArt : MonoBehaviour
    {
        public Text Label;
        public Image Band;
        public Sprite[] Kinds;
        int _kind;
        string _kindText;

        public void Set(int kind) { _kind = kind; _kindText = Label != null ? Label.text : null; }

        void LateUpdate()
        {
            if (Label == null || Band == null || Kinds == null) return;
            bool on = !string.IsNullOrEmpty(Label.text);
            if (Band.enabled != on) Band.enabled = on;
            int k = Label.text == _kindText ? _kind : 0;
            if (Band.sprite != Kinds[k]) Band.sprite = Kinds[k];
            if (Label.color != Ui.Light) Label.color = Ui.Light;
        }
    }

    // 버튼 그림 중 클릭 그림처럼 글줄 칸이 다른 자리에 있는 그림이 보일 때, 글자 칸도 같은 만큼 옮김
    public class LabelFollowSprite : MonoBehaviour
    {
        public Image Target;
        public RectTransform Label;
        public Vector2 BaseMin, BaseMax;               // 기본 그림에서 글자 칸 (그림 기준 비율)
        public System.Collections.Generic.List<Sprite> Moved = new System.Collections.Generic.List<Sprite>();
        public Vector2 Shift;                          // Moved 그림이 보일 때 더할 값 (그림 기준 비율)

        void LateUpdate()
        {
            if (Target == null || Label == null) return;
            bool moved = Moved.Contains(Target.overrideSprite);   // overrideSprite = 지금 보이는 그림
            var min = moved ? BaseMin + Shift : BaseMin;
            var max = moved ? BaseMax + Shift : BaseMax;
            if (Label.anchorMin != min || Label.anchorMax != max) { Label.anchorMin = min; Label.anchorMax = max; }
        }
    }
}
