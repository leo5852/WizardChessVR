using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;
using WizardChess.Audio;
using WizardChess.Lobby;

namespace WizardChess.UI
{
    /// <summary>
    /// 메뉴 화면(일시정지 메뉴, 확인 창, 튜토리얼 버튼)을 코드로 만드는 도구. 대기 공간 메뉴(LobbyMenu)와 같은 모양:
    /// 양피지 판 버튼 + 잉크 글자 + 게임 글꼴 (기획 #4).
    /// </summary>
    /// <remarks>좌표는 캔버스 픽셀. Place의 top은 위에서부터, x는 가운데 기준.</remarks>
    public static class MenuUi
    {
        public const float ButtonText = 30f;
        static Sprite rounded;
        static readonly Dictionary<Material, Material> onTop = new Dictionary<Material, Material>();
        static Material imageOnTop;

        public static UiTheme Theme => UiTheme.Load();
        public static Color Ink => Theme != null ? Theme.ink : new Color(0.22f, 0.13f, 0.06f);
        /// <summary>되돌릴 수 없는 쪽 버튼(기권 등)의 테두리</summary>
        public static readonly Color DangerBorder = new Color(0.78f, 0.12f, 0.08f);

        /// <summary>월드 공간 캔버스 (포인터 레이·에디터 마우스 모두 받음). 크기는 픽셀, 1픽셀 = metersPerPixel m</summary>
        public static Canvas CreateCanvas(string name, Transform parent, float width, float height, float metersPerPixel, int sortingOrder)
        {
            var go = new GameObject(name, typeof(RectTransform));
            if (parent != null) go.transform.SetParent(parent, false);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = Camera.main;
            canvas.overrideSorting = true;
            canvas.sortingOrder = sortingOrder;   // 다른 월드 캔버스(지휘 패널 등)보다 위에
            go.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 4f;
            go.AddComponent<GraphicRaycaster>();               // 에디터 마우스
            go.AddComponent<TrackedDeviceGraphicRaycaster>();  // XR 레이
            var rect = (RectTransform)go.transform;
            rect.sizeDelta = new Vector2(width, height);
            rect.localScale = Vector3.one * metersPerPixel;
            return canvas;
        }

        /// <summary>머리 정면 distance m, 눈높이에서 below m 아래에 세운다 (뜰 때 한 번, 그 뒤로는 방에 고정 — 기획 #4)</summary>
        public static void PlaceInFront(Transform target, Transform head, float distance, float below)
        {
            if (head == null || target == null) return;
            Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (forward.sqrMagnitude < 1e-4f) forward = Vector3.forward;
            forward.Normalize();
            target.SetPositionAndRotation(head.position + forward * distance + Vector3.down * below,
                                          Quaternion.LookRotation(forward, Vector3.up));
        }

        /// <summary>
        /// 양피지 판 버튼. 포인터를 올리면 떠오름·진동, 누르면 노란빛 (LobbyButton). danger면 뒤에 빨간 테두리.
        /// </summary>
        public static LobbyButton NewButton(string name, RectTransform parent, string label, float x, float top, float w, float h,
                                            System.Action onClick, bool danger = false)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            Place(rt, x, top, w, h);

            if (danger)
            {
                // 되돌릴 수 없는 쪽: 빨간 테두리 (기획 #4 "확인 창")
                var border = NewImage("DangerBorder", rt, DangerBorder, RoundedSprite());
                border.type = Image.Type.Sliced;
                border.pixelsPerUnitMultiplier = 48f / 16f;
                Stretch(border.rectTransform, 7f);
            }

            var theme = Theme;
            Image face;
            if (theme != null && theme.scrollSprite != null)
            {
                face = NewImage("Face", rt, Color.white, theme.scrollSprite);
                face.type = Image.Type.Sliced;
                face.pixelsPerUnitMultiplier = theme.scrollSprite.rect.height / (h * 1.1f);
            }
            else
            {
                face = NewImage("Face", rt, new Color(0.93f, 0.86f, 0.7f), RoundedSprite());
                face.type = Image.Type.Sliced;
                face.pixelsPerUnitMultiplier = 48f / 14f;
            }
            Stretch(face.rectTransform, 0f);
            face.raycastTarget = true;

            var button = go.AddComponent<Button>();
            button.targetGraphic = face;
            button.transition = Selectable.Transition.ColorTint;
            var colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1f, 0.97f, 0.85f);
            colors.pressedColor = new Color(1f, 0.85f, 0.45f);
            colors.selectedColor = Color.white;
            colors.disabledColor = new Color(0.6f, 0.6f, 0.6f, 1f);
            colors.fadeDuration = 0.08f;
            button.colors = colors;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(Sound.Click);
            button.onClick.AddListener(() => onClick?.Invoke());

            var lb = go.AddComponent<LobbyButton>();
            TMP_Text text = null;
            if (!string.IsNullOrEmpty(label))
            {
                text = NewText("Label", rt, ButtonText, true, danger ? new Color(0.5f, 0.06f, 0.03f) : Ink);
                text.text = label;
                Stretch(text.rectTransform, 0f);
            }
            lb.Init(button, null, face, Color.clear, text != null ? new Graphic[] { text } : null);
            return lb;
        }

        public static Image NewImage(string name, RectTransform parent, Color color, Sprite sprite)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        /// <summary>양피지 판 (버튼이 아닌 바탕). 스크롤 그림이 없으면 둥근 사각형</summary>
        public static Image NewPaper(string name, RectTransform parent, float x, float top, float w, float h)
        {
            var theme = Theme;
            Image paper;
            if (theme != null && theme.scrollSprite != null)
            {
                paper = NewImage(name, parent, Color.white, theme.scrollSprite);
                paper.type = Image.Type.Sliced;
                paper.pixelsPerUnitMultiplier = theme.scrollSprite.rect.height / (h * 1.1f);
            }
            else
            {
                paper = NewImage(name, parent, new Color(0.93f, 0.86f, 0.7f, 0.96f), RoundedSprite());
                paper.type = Image.Type.Sliced;
                paper.pixelsPerUnitMultiplier = 48f / 20f;
            }
            Place(paper.rectTransform, x, top, w, h);
            paper.raycastTarget = true;   // 패널 뒤로 레이가 새지 않게
            return paper;
        }

        public static TMP_Text NewText(string name, RectTransform parent, float size, bool bold, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<TextMeshProUGUI>();
            var theme = Theme;
            TMP_FontAsset f = theme != null ? (bold && theme.boldFont != null ? theme.boldFont : theme.font) : null;
            if (f != null) t.font = f;
            t.fontSize = size;
            t.color = color;
            t.alignment = TextAlignmentOptions.Center;
            t.textWrappingMode = TextWrappingModes.Normal;
            t.overflowMode = TextOverflowModes.Overflow;
            t.raycastTarget = false;
            return t;
        }

        public static CanvasGroup NewGroup(string name, RectTransform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            Stretch((RectTransform)go.transform, 0f);
            return go.AddComponent<CanvasGroup>();
        }

        /// <summary>가운데에서 x만큼 옆, 위에서 top만큼 아래에 w×h로 놓는다 (픽셀)</summary>
        public static void Place(RectTransform rt, float x, float top, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.sizeDelta = new Vector2(w, h);
            rt.anchoredPosition = new Vector2(x, -top);
        }

        public static void Stretch(RectTransform rt, float outset)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(-outset, -outset);
            rt.offsetMax = new Vector2(outset, outset);
        }

        /// <summary>
        /// 깊이 검사를 끈 재질로 바꿔 큰 기물 사이에서도 늘 위에 그린다 (지휘 패널·결과 화면과 같은 방법).
        /// </summary>
        public static void DrawOnTop(Transform root)
        {
            foreach (var g in root.GetComponentsInChildren<Graphic>(true))
            {
                if (g is TMP_Text t)
                {
                    var src = t.fontSharedMaterial;
                    if (src == null || src.name.EndsWith("(Always On Top)")) continue;
                    if (!onTop.TryGetValue(src, out var m) || m == null) onTop[src] = m = AlwaysOnTop(src);
                    t.fontSharedMaterial = m;
                }
                else
                {
                    if (imageOnTop == null) imageOnTop = AlwaysOnTop(Graphic.defaultGraphicMaterial);
                    g.material = imageOnTop;
                }
            }
        }

        static Material AlwaysOnTop(Material source)
        {
            var m = new Material(source) { name = source.name + " (Always On Top)" };
            m.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always);
            m.renderQueue = 3100;   // 일시정지 때 방을 어둡게 하는 막(2999)보다 뒤에 그린다
            return m;
        }

        /// <summary>9-slice용 둥근 사각형 (흰색, 색은 Image.color)</summary>
        public static Sprite RoundedSprite()
        {
            if (rounded != null) return rounded;
            const int size = 96;
            const float radius = 48f;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            float half = size / 2f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float qx = Mathf.Abs(x + 0.5f - half) - (half - radius);
                    float qy = Mathf.Abs(y + 0.5f - half) - (half - radius);
                    float outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude;
                    float d = outside + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(0.5f - d) * 255f));
                }
            tex.SetPixels32(pixels);
            tex.Apply();
            rounded = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                                    SpriteMeshType.FullRect, new Vector4(radius, radius, radius, radius));
            return rounded;
        }
    }
}
