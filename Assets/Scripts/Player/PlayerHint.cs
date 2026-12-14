using TMPro;
using UnityEngine;

namespace WizardChess.Player
{
    /// <summary>안내 문구 종류 (기획 #4 "대국 중 HUD" 안내 문구 표)</summary>
    public enum HintStyle
    {
        /// <summary>기본: 차례 알림, 규칙 안내, 상대 수</summary>
        Default,
        /// <summary>회색: 안 되는 조작 ("갈 수 없는 칸")</summary>
        Muted,
        /// <summary>노란색: 할 일 안내 ("보드 맞추기", "탈 기물을 고르세요")</summary>
        Task,
        /// <summary>빨간색: 체크, 탑승 기물을 잃음</summary>
        Alert,
    }

    /// <summary>
    /// 안내 바(임시): 시선 아래쪽에 한 줄로 떴다가 사라지는 안내 문구.
    /// </summary>
    /// <remarks>
    /// <para><b>기획 #4·#10</b>: 머리에 붙은 화면은 쓰지 않는다. 안내 바는 정면 약 1.5m, 눈높이에서 약 15° 아래에 놓이고,
    /// 고개를 크게(약 30° 넘게) 돌려 1초 이상 보거나 걸어서 멀어질 때만 약 0.5초에 걸쳐 앞으로 미끄러져 온다(느리게 따라오기).</para>
    /// <para>지휘 패널이 열려 있으면 패널(늘 위에 그려짐)이 안내 바를 가리므로, 안내 바는 패널 윗변 바로 위로 옮겨 가 패널을 따라간다.
    /// 패널을 닫으면 원래 자리(정면 15° 아래)로 미끄러져 돌아온다.</para>
    /// <para>HUD 담당(개발 2)의 안내 바가 생기면 그쪽으로 문구를 넘기도록 바꾼다. 지금은 개발 1 기능 테스트용.</para>
    /// </remarks>
    public class PlayerHint : MonoBehaviour
    {
        [Tooltip("한글이 들어 있는 TMP 폰트. 비워두면 씬의 다른 텍스트에서 Noto 폰트를 찾아 쓴다")]
        [SerializeField] TMP_FontAsset font;
        [Tooltip("눈에서 안내 바까지 거리 (m)")]
        [SerializeField] float distance = 1.5f;
        [Tooltip("눈높이에서 아래로 내리는 각도 (도)")]
        [SerializeField] float downAngle = 15f;
        [Tooltip("이 각도(도)보다 크게 고개를 돌린 채 followDelay초가 지나면 따라온다")]
        [SerializeField] float followAngle = 30f;
        [SerializeField] float followDelay = 1f;
        [SerializeField] float followDuration = 0.5f;

        [Tooltip("스크롤 높이 (m). 글자 한 줄은 이것의 약 절반")]
        [SerializeField] float scrollHeight = 0.085f;

        [Header("색 (스크롤이 없을 때)")]
        [SerializeField] Color defaultColor = new Color(1f, 0.96f, 0.86f);
        [SerializeField] Color mutedColor = new Color(0.75f, 0.75f, 0.75f);
        [SerializeField] Color taskColor = new Color(1f, 0.84f, 0.25f);
        [SerializeField] Color alertColor = new Color(1f, 0.45f, 0.4f);

        TextMeshPro text;
        WizardChess.UI.ScrollPanel scroll;   // 테마가 있으면 양피지 스크롤 위에 잉크로 쓴다
        Transform root;                      // 움직이는 쪽 (스크롤 또는 글자)
        float hideAt = -1f;
        float offAxisSince = -1f;
        bool sliding;
        Vector3 slideFrom, slideTo;
        Quaternion slideFromRot, slideToRot;
        float slideT;
        float currentHeight = 0.085f;        // 지금 스크롤 높이 (m, 여러 줄이면 높다)
        WizardChess.Command.CommandPanel panel;
        RectTransform panelRect;
        float nextPanelSearch;
        bool abovePanel;                     // 지휘 패널 위에 올라가 있는지

        /// <summary>문구를 띄운다. seconds가 0 이하면 Hide를 부를 때까지 계속 보인다.</summary>
        public void Show(string message, float seconds = 2f, HintStyle style = HintStyle.Default)
        {
            if (!Build()) return;
            bool wasHidden = !root.gameObject.activeSelf;
            root.gameObject.SetActive(true);
            if (scroll != null)
            {
                // 스크롤 높이 약 8.5cm (1.5m에서 글자 한 줄 약 4cm), 폭은 글자 길이에 맞춰 25cm~1.2m
                bool changed = text.text != message;
                // 여러 줄이면 스크롤을 줄 수만큼 높인다 (튜토리얼 안내 등)
                int lines = 1;
                foreach (char ch in message) if (ch == '\n') lines++;
                float h = lines == 1 ? scrollHeight : scrollHeight * (0.2f + 0.62f * lines);
                currentHeight = h;
                scroll.SetText(message, h, 0.25f, 1.2f, lines);
                scroll.Ink = InkFor(style);
                if (wasHidden || changed) scroll.Unroll(0.25f);   // 펼쳐지며 나타난다
            }
            else
            {
                text.text = message;
                text.color = ColorFor(style);
            }
            hideAt = seconds > 0f ? Time.time + seconds : -1f;
            if (wasHidden) SnapToFront();   // 새로 뜰 때는 지금 보는 방향 앞에 놓는다
        }

        /// <summary>같은 문구가 이미 떠 있으면 다시 그리지 않는다 (매 프레임 부르는 용도).</summary>
        public void ShowSteady(string message, HintStyle style = HintStyle.Default)
        {
            if (root != null && root.gameObject.activeSelf && text.text == message && hideAt < 0f) return;
            Show(message, 0f, style);
        }

        void OnEnable() => RoomBoardPlacer.PlayerShifted += HandlePlayerShifted;
        void OnDisable() => RoomBoardPlacer.PlayerShifted -= HandlePlayerShifted;

        // 플레이어가 옮겨지면(블링크·스틱) 안내 바도 같은 만큼 따라온다
        void HandlePlayerShifted(Vector3 delta)
        {
            if (root == null) return;
            root.position += delta;
            if (sliding) { slideFrom += delta; slideTo += delta; }
        }

        public void Hide()
        {
            if (root != null) root.gameObject.SetActive(false);
            hideAt = -1f;
        }

        public bool IsShowing(string message) => root != null && root.gameObject.activeSelf && text.text == message;

        /// <summary>지금 떠 있는(또는 마지막으로 띄운) 문구</summary>
        public string CurrentText => text != null ? text.text : null;

        /// <summary>
        /// 떠 있는 문구의 글자만 바꾼다 (다시 펼치거나 폭을 맞추지 않는다). 글자 수가 같은 짧은 변화(점 깜빡임 등)용.
        /// </summary>
        public void SetTextInPlace(string message)
        {
            if (!IsVisible) return;
            text.text = message;
        }

        /// <summary>무엇이든 문구가 떠 있는지</summary>
        public bool IsVisible => root != null && root.gameObject.activeSelf;

        /// <summary>안내 바가 놓인 자리 (튜토리얼의 "다음" 버튼을 그 아래에 둘 때). 아직 안 만들었으면 null</summary>
        public Transform Anchor => root;

        void Update()
        {
            if (hideAt > 0f && Time.time >= hideAt) Hide();
            if (root == null || !root.gameObject.activeSelf) return;
            Follow();
        }

        // ───────────────────────── 느리게 따라오기 ─────────────────────────

        void Follow()
        {
            var cam = Camera.main;
            if (cam == null) return;

            // 지휘 패널이 열려 있으면 패널 윗변 위에 붙어 따라간다 (패널에 가리지 않게)
            if (AbovePanel(out Vector3 panelPos, out Quaternion panelRot))
            {
                if (!abovePanel)
                {
                    abovePanel = true;
                    BeginSlide(panelPos, panelRot);
                }
                if (sliding) { slideTo = panelPos; slideToRot = panelRot; }   // 패널이 움직여도 목표를 따라간다
                else
                {
                    float k = 1f - Mathf.Exp(-12f * Time.unscaledDeltaTime);
                    root.SetPositionAndRotation(Vector3.Lerp(root.position, panelPos, k), Quaternion.Slerp(root.rotation, panelRot, k));
                }
            }
            else if (abovePanel)
            {
                // 패널을 닫음: 원래 자리(정면 아래)로 돌아온다
                abovePanel = false;
                ComputeFront(cam.transform, out Vector3 backPos, out Quaternion backRot);
                BeginSlide(backPos, backRot);
            }

            if (sliding)
            {
                slideT += Time.deltaTime / followDuration;
                float e = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(slideT));
                root.SetPositionAndRotation(Vector3.Lerp(slideFrom, slideTo, e), Quaternion.Slerp(slideFromRot, slideToRot, e));
                if (slideT >= 1f) sliding = false;
                return;
            }
            if (abovePanel) return;

            ComputeFront(cam.transform, out Vector3 pos, out _);
            Vector3 toHint = root.position - cam.transform.position;
            Vector3 flatLook = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
            float angle = Vector3.Angle(Vector3.ProjectOnPlane(toHint, Vector3.up), flatLook);
            float distanceError = Mathf.Abs(Vector3.ProjectOnPlane(toHint, Vector3.up).magnitude - distance);

            bool offAxis = angle > followAngle || distanceError > 0.5f;
            if (!offAxis) { offAxisSince = -1f; return; }
            if (offAxisSince < 0f) offAxisSince = Time.time;
            if (Time.time - offAxisSince < followDelay) return;

            offAxisSince = -1f;
            ComputeFront(cam.transform, out slideTo, out slideToRot);
            slideFrom = root.position;
            slideFromRot = root.rotation;
            slideT = 0f;
            sliding = true;
        }

        void BeginSlide(Vector3 to, Quaternion toRot)
        {
            slideFrom = root.position;
            slideFromRot = root.rotation;
            slideTo = to;
            slideToRot = toRot;
            slideT = 0f;
            sliding = true;
            offAxisSince = -1f;
        }

        /// <summary>
        /// 지휘 패널이 열려 있으면 그 윗변 바로 위 자리. 패널은 깊이 검사 없이 늘 위에 그려지므로, 화면에서 겹치지 않게 패널보다 위에 둔다.
        /// </summary>
        bool AbovePanel(out Vector3 pos, out Quaternion rot)
        {
            pos = Vector3.zero;
            rot = Quaternion.identity;
            if (panel == null)
            {
                if (Time.unscaledTime < nextPanelSearch) return false;
                nextPanelSearch = Time.unscaledTime + 1f;
                panel = FindAnyObjectByType<WizardChess.Command.CommandPanel>();
                panelRect = null;
                if (panel == null) return false;
            }
            if (!panel.IsOpen) return false;
            if (panelRect == null) panelRect = panel.transform.Find("CommandPanelCanvas") as RectTransform;
            var cam = Camera.main;
            if (panelRect == null || cam == null) return false;

            var corners = new Vector3[4];
            panelRect.GetWorldCorners(corners);          // 0 왼아래, 1 왼위, 2 오른위, 3 오른아래
            Vector3 top = (corners[1] + corners[2]) * 0.5f;
            // 윗변에서 7cm 띄우고 스크롤 높이의 절반만큼 더 올린다. 머리 쪽으로 살짝 당겨 패널 틀과 겹치지 않게
            pos = top + Vector3.up * (0.07f + currentHeight * 0.5f);
            Vector3 toHead = cam.transform.position - pos;
            pos += Vector3.ProjectOnPlane(toHead, Vector3.up).normalized * 0.03f;
            rot = Quaternion.LookRotation(pos - cam.transform.position, Vector3.up);
            return true;
        }

        void SnapToFront()
        {
            var cam = Camera.main;
            if (cam == null) return;
            if (AbovePanel(out Vector3 panelPos, out Quaternion panelRot))
            {
                abovePanel = true;
                root.SetPositionAndRotation(panelPos, panelRot);
                sliding = false;
                return;
            }
            abovePanel = false;
            ComputeFront(cam.transform, out Vector3 pos, out Quaternion rot);
            root.SetPositionAndRotation(pos, rot);
            sliding = false;
            offAxisSince = -1f;
        }

        void ComputeFront(Transform head, out Vector3 pos, out Quaternion rot)
        {
            Vector3 flat = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (flat.sqrMagnitude < 1e-4f) flat = Vector3.ProjectOnPlane(head.up, Vector3.up);
            flat.Normalize();
            float drop = Mathf.Tan(downAngle * Mathf.Deg2Rad) * distance;
            pos = head.position + flat * distance + Vector3.down * drop;
            rot = Quaternion.LookRotation(pos - head.position, Vector3.up);
        }

        // ───────────────────────── 생성 ─────────────────────────

        bool Build()
        {
            if (text != null) return true;

            // 테마(UiTheme)가 있으면 양피지 스크롤 위 잉크 글자
            var panel = WizardChess.UI.ScrollPanel.Create("GuideBar");
            if (panel.IsValid)
            {
                scroll = panel;
                text = panel.Text;
                root = panel.transform;
                panel.gameObject.SetActive(false);
                return true;
            }
            Destroy(panel.gameObject);

            var go = new GameObject("GuideBar_Temp");
            text = go.AddComponent<TextMeshPro>();
            root = go.transform;
            if (font == null) font = FindKoreanFont();
            if (font != null) text.font = font;
            // 본문 크기 약 1.4° (1.5m에서 약 3.7cm) 기준. 한 줄, 넘치면 자동으로 줄인다.
            text.rectTransform.sizeDelta = new Vector2(1.4f, 0.06f);
            text.enableAutoSizing = true;
            text.fontSizeMin = 0.05f;
            text.fontSizeMax = 0.45f;
            text.alignment = TextAlignmentOptions.Center;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.outlineWidth = 0.2f;
            text.outlineColor = new Color32(30, 20, 10, 230);
            go.SetActive(false);
            return true;
        }

        /// <summary>스크롤 위 잉크 색: 기본 = 갈색 잉크, 안 되는 조작 = 흐린 잉크, 할 일 = 황토색, 경고 = 붉은 잉크</summary>
        static Color InkFor(HintStyle s)
        {
            var theme = WizardChess.UI.UiTheme.Load();
            switch (s)
            {
                case HintStyle.Muted: return theme.inkMuted;
                case HintStyle.Task: return theme.inkTask;
                case HintStyle.Alert: return theme.inkAlert;
                default: return theme.ink;
            }
        }

        Color ColorFor(HintStyle s)
        {
            switch (s)
            {
                case HintStyle.Muted: return mutedColor;
                case HintStyle.Task: return taskColor;
                case HintStyle.Alert: return alertColor;
                default: return defaultColor;
            }
        }

        /// <summary>씬의 TMP 텍스트 중 Noto 폰트(한글)를 찾는다.</summary>
        public static TMP_FontAsset FindKoreanFont()
        {
            foreach (var t in FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (t.font != null && t.font.name.Contains("Noto")) return t.font;
            return null;
        }
    }
}
