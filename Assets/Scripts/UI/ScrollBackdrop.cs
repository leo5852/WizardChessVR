using TMPro;
using UnityEngine;

namespace WizardChess.UI
{
    /// <summary>
    /// 이미 있는 글자(TMP) 뒤에 양피지 스크롤을 깔고 잉크로 쓴 것처럼 바꾼다. 글자가 바뀌면 스크롤 폭을 다시 맞추고 펼친다.
    /// 씬에 놓인 글자(예: 차례 표시)에 코드로 붙인다: <c>ScrollBackdrop.Attach(text)</c>.
    /// </summary>
    public class ScrollBackdrop : MonoBehaviour
    {
        TMP_Text text;
        ScrollPanel panel;
        string lastText;
        Vector2 lastSize;

        /// <summary>테마(UiTheme)가 없으면 아무것도 하지 않고 null</summary>
        public static ScrollBackdrop Attach(TMP_Text target, bool bold = true)
        {
            if (target == null) return null;
            var theme = UiTheme.Load();
            if (theme == null || theme.scrollMesh == null) return null;
            var b = target.GetComponent<ScrollBackdrop>();
            if (b == null) b = target.gameObject.AddComponent<ScrollBackdrop>();
            b.Init(target, theme, bold);
            return b;
        }

        void Init(TMP_Text target, UiTheme theme, bool bold)
        {
            text = target;
            TMP_FontAsset f = bold && theme.boldFont != null ? theme.boldFont : theme.font;
            if (f != null) text.font = f;
            text.color = theme.ink;
            text.outlineWidth = 0f;
            if (panel == null)
            {
                panel = ScrollPanel.Create("ScrollBackdrop", text.transform);
                panel.Text.gameObject.SetActive(false);   // 글자는 원래 것을 쓴다
            }
            lastText = null;
        }

        void LateUpdate()
        {
            if (text == null || panel == null) return;
            if (text.text == lastText && (Vector2)text.textBounds.size == lastSize) return;
            bool changed = lastText != null && text.text != lastText;
            lastText = text.text;
            text.ForceMeshUpdate();
            Bounds b = text.textBounds;
            lastSize = b.size;

            bool empty = string.IsNullOrWhiteSpace(text.text) || b.size.x <= 0f;
            panel.gameObject.SetActive(!empty);
            if (empty) return;

            // 글자 높이가 스크롤 글자 영역의 약 80%가 되게, 폭은 글자 폭 + 조금
            float h = b.size.y / (ScrollPanel.TextHeightRatio * 0.8f);
            panel.SetLayout(h, b.size.x + h * 0.15f);
            // 양피지 앞면이 글자 바로 뒤에 오게 (스크롤 정면은 -Z, 글자도 -Z 쪽에서 읽힌다)
            panel.transform.localPosition = new Vector3(b.center.x, b.center.y, -panel.FrontOffset + h * 0.02f);
            panel.transform.localRotation = Quaternion.identity;
            if (changed) panel.Unroll(0.3f);
        }
    }
}
