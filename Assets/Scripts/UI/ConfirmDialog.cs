using System;
using TMPro;
using UnityEngine;
using WizardChess.Lobby;

namespace WizardChess.UI
{
    /// <summary>
    /// 확인 창 (기획 #4): 부른 화면 바로 앞에 작게 뜨는 패널. 질문 한 줄과 예·아니오 두 버튼만 둔다.
    /// 되돌릴 수 없는 쪽 버튼(기권 등)은 빨간 테두리.
    /// </summary>
    /// <remarks>
    /// <para>부른 화면(anchor)이 있으면 그 앞 12cm에, 없으면 머리 정면 1.5m 눈높이에 방 고정으로 뜬다.</para>
    /// <para>일시정지 중(Time.timeScale = 0)에도 동작한다. 한 번에 하나만 뜨고, 새로 부르면 앞의 것은 "아니오"로 닫힌다.</para>
    /// </remarks>
    public class ConfirmDialog : MonoBehaviour
    {
        const float Width = 700f, Height = 300f, MetersPerPixel = 0.0015f;

        static ConfirmDialog instance;

        Canvas canvas;
        TMP_Text question;
        LobbyButton yesButton, noButton;
        Action onYes, onNo;

        /// <summary>확인 창이 떠 있는지</summary>
        public static bool IsOpen => instance != null && instance.canvas != null && instance.canvas.gameObject.activeSelf;

        /// <summary>확인 창의 캔버스 (일시정지 메뉴가 입력을 막을 때 빼 둔다)</summary>
        public static Canvas CurrentCanvas => instance != null ? instance.canvas : null;

        /// <summary>
        /// 확인 창을 띄운다.
        /// </summary>
        /// <param name="text">질문 (길면 "\n"으로 두 줄)</param>
        /// <param name="yesLabel">예 쪽 글자 (예: "기권")</param>
        /// <param name="noLabel">아니오 쪽 글자</param>
        /// <param name="yesIsDanger">예가 되돌릴 수 없는 쪽이면 true (빨간 테두리)</param>
        /// <param name="yes">예를 눌렀을 때</param>
        /// <param name="no">아니오를 눌렀을 때 (닫히기만 하면 null)</param>
        /// <param name="anchor">부른 화면. 그 바로 앞에 뜬다 (null이면 머리 정면 1.5m)</param>
        public static void Show(string text, string yesLabel, string noLabel, bool yesIsDanger, Action yes, Action no = null, Transform anchor = null)
        {
            if (instance == null)
            {
                var go = new GameObject("ConfirmDialog");
                instance = go.AddComponent<ConfirmDialog>();
                instance.Build();
            }
            if (IsOpen) instance.Close(false);
            instance.Open(text, yesLabel, noLabel, yesIsDanger, yes, no, anchor);
        }

        /// <summary>떠 있는 확인 창을 "아니오"로 닫는다</summary>
        public static void Dismiss()
        {
            if (IsOpen) instance.Close(false);
        }

        void OnDestroy()
        {
            if (instance == this) instance = null;
        }

        void Build()
        {
            canvas = MenuUi.CreateCanvas("ConfirmDialogCanvas", transform, Width, Height, MetersPerPixel, 200);
            var rect = (RectTransform)canvas.transform;
            MenuUi.NewPaper("Paper", rect, 0f, 0f, Width, Height);
            question = MenuUi.NewText("Question", rect, 36f, true, MenuUi.Ink);
            MenuUi.Place(question.rectTransform, 0f, 32f, Width - 120f, 120f);   // 두 줄까지 ("\n"으로 나눈다)
            canvas.gameObject.SetActive(false);
        }

        void Open(string text, string yesLabel, string noLabel, bool danger, Action yes, Action no, Transform anchor)
        {
            onYes = yes;
            onNo = no;
            question.text = text;

            // 버튼은 열 때마다 새로 (빨간 테두리 여부가 바뀔 수 있다)
            if (yesButton != null) Destroy(yesButton.gameObject);
            if (noButton != null) Destroy(noButton.gameObject);
            var rect = (RectTransform)canvas.transform;
            yesButton = MenuUi.NewButton("Yes", rect, yesLabel, -150f, 175f, 240f, 80f, () => Close(true), danger);
            noButton = MenuUi.NewButton("No", rect, noLabel, 150f, 175f, 240f, 80f, () => Close(false));
            MenuUi.DrawOnTop(canvas.transform);

            Transform head = Camera.main != null ? Camera.main.transform : null;
            if (anchor != null && head != null)
            {
                // 부른 화면 바로 앞 (머리 쪽으로 12cm), 같은 방향
                Vector3 toHead = (head.position - anchor.position).normalized;
                canvas.transform.SetPositionAndRotation(anchor.position + toHead * 0.12f, anchor.rotation);
            }
            else MenuUi.PlaceInFront(canvas.transform, head, 1.5f, 0f);
            canvas.gameObject.SetActive(true);
        }

        void Close(bool yes)
        {
            canvas.gameObject.SetActive(false);
            var callback = yes ? onYes : onNo;
            onYes = onNo = null;
            callback?.Invoke();
        }
    }
}
