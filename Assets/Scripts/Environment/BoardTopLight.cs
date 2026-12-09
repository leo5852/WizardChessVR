using UnityEngine;
using WizardChess.Player;

namespace WizardChess.Environment
{
    /// <summary>
    /// 체스판 정중앙 위 천장 쪽에서 아래로 떨어지는 스포트 조명. 판과 기물을 밝힌다.
    /// </summary>
    /// <remarks>
    /// <para>보드는 실행 중 방에 맞춰 놓이고 블링크로 옮겨질 수도 있어서, 씬에 고정된 조명 대신 매 프레임 판 중앙 위로 따라간다.</para>
    /// <para>빛 범위는 판 대각선 끝까지 닿도록 높이와 판 크기로 정한다. 그림자는 끈다 (Quest 성능).</para>
    /// <para>밝기·높이 등은 플레이로 맞춘 값을 상수로 고정했다.</para>
    /// </remarks>
    public class BoardTopLight : MonoBehaviour
    {
        [SerializeField] BoardView boardView;

        const float Intensity = 15f;
        static readonly Color LightColor = new Color(1f, 0.96f, 0.88f);   // 따뜻한 흰빛 #FFF5E0
        const float Height = 6.5f;        // 판 윗면에서 조명까지 (m). 천장은 바닥에서 10m
        const float EdgeMargin = 1.5f;    // 판 모서리 바깥으로 더 비추는 폭 (m)
        const float InnerRatio = 0.7f;    // 안쪽 원뿔(밝기가 다 차는 부분) / 바깥 원뿔

        Light spot;
        BoardGeometry geometry;

        void LateUpdate()
        {
            if (geometry == null || !geometry.IsValid)
            {
                if (boardView == null) boardView = GetComponent<BoardView>();
                geometry = new BoardGeometry(boardView);
                if (!geometry.IsValid) return;
            }
            if (spot == null) spot = CreateLight();

            Vector3 center = (geometry.SquareTopWorld(0, 0) + geometry.SquareTopWorld(7, 7)) * 0.5f;
            spot.transform.SetPositionAndRotation(center + Vector3.up * Height, Quaternion.LookRotation(Vector3.down, geometry.Forward));

            // 판 대각선 절반 + 여유까지 원뿔이 덮고, 범위는 모서리까지의 거리보다 넉넉하게 (URP는 범위 끝에서 빛이 0이 된다)
            float halfDiag = geometry.SquareSizeWorld * 4f * Mathf.Sqrt(2f) + EdgeMargin;
            float outer = 2f * Mathf.Atan2(halfDiag, Height) * Mathf.Rad2Deg;
            spot.spotAngle = outer;
            spot.innerSpotAngle = outer * InnerRatio;
            spot.range = Mathf.Sqrt(halfDiag * halfDiag + Height * Height) * 1.3f;
        }

        Light CreateLight()
        {
            var go = new GameObject("BoardTopLight");
            go.transform.SetParent(transform.parent, true);   // 보드 배율을 따라 커지지 않게 보드 형제로
            var l = go.AddComponent<Light>();
            l.type = LightType.Spot;
            l.shadows = LightShadows.None;
            l.renderMode = LightRenderMode.ForcePixel;   // 물체당 빛 개수 제한에서 횃불보다 먼저 받게
            l.color = LightColor;
            l.intensity = Intensity;
            return l;
        }

        void OnDisable()
        {
            if (spot != null) spot.enabled = false;
        }

        void OnEnable()
        {
            if (spot != null) spot.enabled = true;
        }
    }
}
