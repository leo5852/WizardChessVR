using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace WizardChess.Lobby
{
    /// <summary>
    /// 메뉴 버튼의 상태 모양 (기획 #4 스타일 가이드): 포인터를 올리면 살짝 앞으로 떠오름 + 짧은 진동 (뒤에 덧대는 테두리는 쓰지 않는다),
    /// 눌리면 다시 들어감, 비활성은 회색(포인터를 올려도 반응 없음).
    /// 고른 카드·진영은 뒤에 테두리를 까는 대신 양피지 면 자체가 금빛으로 물들고 살짝 커진다 (지휘 패널이 고른 칸 색을 바꾸는 것처럼).
    /// </summary>
    public class LobbyButton : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
    {
        public Button Button { get; private set; }
        Image border, face;
        Graphic[] dimmed;
        Color borderIdle;
        bool hovered, pressed, selected;
        Vector3 restPosition;
        const float LiftPixels = 12f;   // 떠오르는 거리 (캔버스 픽셀)
        const float SelectedScale = 1.06f;
        /// <summary>고른 버튼의 양피지 면 색 (흰색 = 원래 그림. 곱해지므로 금빛으로 물든다)</summary>
        public static Color SelectedFace = new Color(1f, 0.74f, 0.32f);

        public void Init(Button button, Image border, Image face, Color borderIdle, Graphic[] dimmed)
        {
            Button = button;
            this.border = border;
            this.face = face;
            this.borderIdle = borderIdle;
            this.dimmed = dimmed;
            restPosition = transform.localPosition;
            Refresh();
        }

        /// <summary>고른 카드·진영 표시 (양피지 면이 금빛으로, 살짝 크게)</summary>
        public bool Selected
        {
            get => selected;
            set { selected = value; Refresh(); }
        }

        /// <summary>누를 수 있는지. 끄면 회색이 되고 포인터에 반응하지 않는다</summary>
        public bool Interactable
        {
            get => Button.interactable;
            set { Button.interactable = value; if (!value) { hovered = pressed = false; } Refresh(); }
        }

        public void OnPointerEnter(PointerEventData e)
        {
            if (!Button.interactable) return;
            hovered = true;
            WizardChess.Player.PlayerHaptics.Pulse(true, WizardChess.Player.PlayerHaptics.Weak, 0.03f);
            Refresh();
        }

        public void OnPointerExit(PointerEventData e) { hovered = pressed = false; Refresh(); }
        public void OnPointerDown(PointerEventData e) { if (Button.interactable) { pressed = true; Refresh(); } }
        public void OnPointerUp(PointerEventData e) { pressed = false; Refresh(); }

        void OnDisable()
        {
            hovered = pressed = false;
            transform.localPosition = restPosition;
        }

        void Refresh()
        {
            if (Button == null) return;
            bool on = Button.interactable;
            // 뒤에 까는 노란 테두리는 쓰지 않는다. 포인터는 떠오름·진동·면 밝기로, 고른 상태는 면 색으로 보여 준다
            if (border != null) border.color = borderIdle;
            if (face != null) face.color = selected ? SelectedFace : Color.white;   // Button의 색(호버·눌림·회색)이 이 위에 곱해진다
            transform.localScale = Vector3.one * (selected ? SelectedScale : 1f);
            // 떠오름: 캔버스 정면이 -Z
            float lift = on && hovered && !pressed ? LiftPixels : 0f;
            transform.localPosition = restPosition + Vector3.back * lift;
            if (dimmed != null)
                foreach (var g in dimmed)
                    if (g != null) g.canvasRenderer.SetAlpha(on ? 1f : 0.45f);
        }
    }
}
