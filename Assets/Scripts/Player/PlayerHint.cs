using TMPro;
using UnityEngine;

namespace WizardChess.Player
{
    /// <summary>
    /// 시야 아래쪽에 짧은 안내 문구를 띄운다 ("A 버튼: e4로 이동", "앞으로 찔러 처치하세요!" 등).
    /// </summary>
    /// <remarks>
    /// 카메라의 자식으로 만들어서 고개를 돌려도 따라온다. XR Origin이 축소되면 같이 축소되므로
    /// 탑승 중에도 실제 공간 기준으로 같은 거리·크기로 보인다.
    /// 화면에 고정된 HUD가 아니라 월드 공간 텍스트라 VR에서도 읽힌다.
    /// </remarks>
    public class PlayerHint : MonoBehaviour
    {
        [Tooltip("한글이 들어 있는 TMP 폰트. 비워두면 씬의 다른 텍스트에서 Noto 폰트를 찾아 쓴다")]
        [SerializeField] TMP_FontAsset font;
        [Tooltip("눈에서 문구까지 거리 (실제 공간 m)")]
        [SerializeField] float distance = 0.7f;
        [Tooltip("시선보다 얼마나 아래에 둘지 (실제 공간 m)")]
        [SerializeField] float below = 0.18f;
        [SerializeField] Color color = new Color(1f, 0.95f, 0.75f);

        TextMeshPro text;
        float hideAt = -1f;

        /// <summary>문구를 띄운다. seconds가 0 이하면 Hide를 부를 때까지 계속 보인다.</summary>
        public void Show(string message, float seconds = 2.5f)
        {
            if (!Build()) return;
            text.text = message;
            text.gameObject.SetActive(true);
            hideAt = seconds > 0f ? Time.time + seconds : -1f;
        }

        /// <summary>같은 문구가 이미 떠 있으면 다시 그리지 않는다 (매 프레임 부르는 용도).</summary>
        public void ShowSteady(string message)
        {
            if (text != null && text.gameObject.activeSelf && text.text == message && hideAt < 0f) return;
            Show(message, 0f);
        }

        public void Hide()
        {
            if (text != null) text.gameObject.SetActive(false);
            hideAt = -1f;
        }

        void Update()
        {
            if (hideAt > 0f && Time.time >= hideAt) Hide();
        }

        bool Build()
        {
            if (text != null) return true;
            var cam = Camera.main;
            if (cam == null) return false;

            var go = new GameObject("PlayerHintText");
            go.transform.SetParent(cam.transform, false);
            go.transform.localPosition = new Vector3(0f, -below, distance);
            go.transform.localRotation = Quaternion.identity;

            text = go.AddComponent<TextMeshPro>();
            if (font == null) font = FindKoreanFont();
            if (font != null) text.font = font;
            text.rectTransform.sizeDelta = new Vector2(0.6f, 0.12f);
            text.enableAutoSizing = true;
            text.fontSizeMin = 0.05f;
            text.fontSizeMax = 0.6f;
            text.alignment = TextAlignmentOptions.Center;
            text.color = color;
            text.outlineWidth = 0.2f;
            text.outlineColor = new Color32(0, 0, 0, 200);
            go.SetActive(false);
            return true;
        }

        static TMP_FontAsset FindKoreanFont()
        {
            foreach (var t in FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (t.font != null && t.font.name.Contains("Noto")) return t.font;
            return null;
        }
    }
}
