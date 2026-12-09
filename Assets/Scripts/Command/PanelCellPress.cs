using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace WizardChess.Command
{
    /// <summary>
    /// 지휘 패널 칸의 누르기·떼기·벗어나기를 패널에 알린다 (길게 눌러 탑승 교체용, 기획 #4·#6).
    /// 클릭 자체는 같은 칸의 Button이 그대로 받는다.
    /// </summary>
    public class PanelCellPress : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        public int Col, Row;
        public Action<int, int> Down;
        public Action<int, int> Released;   // 떼거나 칸을 벗어남 (벗어나면 길게 누르기가 아니라 드래그로 본다)

        public void OnPointerDown(PointerEventData e) => Down?.Invoke(Col, Row);
        public void OnPointerUp(PointerEventData e) => Released?.Invoke(Col, Row);
        public void OnPointerExit(PointerEventData e) => Released?.Invoke(Col, Row);
    }
}
