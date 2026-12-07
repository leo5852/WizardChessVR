using System.Collections.Generic;
using UnityEngine;

namespace WizardChess.Player
{
    /// <summary>
    /// 걷다가 다른 기물 가까이 가면 그 기물만 흐리게 한다 (기획 #3 "걷다가 다른 기물을 지나감", 기획 #4 탑승 고르기 중에도 같은 규칙).
    /// </summary>
    /// <remarks>
    /// <para>지금은 "흐리게" 대신 렌더러를 잠시 끈다(숨김). 기물 머티리얼이 불투명이라 반투명으로 바꾸려면 아트 쪽 머티리얼이 필요하다.
    /// 반투명 머티리얼이 준비되면 Hide/Show만 바꾸면 된다.</para>
    /// <para>내 탑승 기물(PlayerBoarding이 숨김)과 캡처 연출 대역은 건드리지 않는다.</para>
    /// </remarks>
    public class NearPieceFader : MonoBehaviour
    {
        [SerializeField] PlayerBoarding boarding;
        [Tooltip("머리에서 기물까지 수평 거리가 이보다 가까우면 숨긴다 (칸 한 변 = 1)")]
        [SerializeField] float radiusInSquares = 0.6f;
        [Tooltip("검사 주기 (초)")]
        [SerializeField] float interval = 0.1f;

        readonly HashSet<Renderer> hiddenByUs = new HashSet<Renderer>();
        float nextCheck;

        void Awake()
        {
            if (boarding == null) boarding = GetComponent<PlayerBoarding>();
            if (boarding == null) boarding = FindAnyObjectByType<PlayerBoarding>();
        }

        void OnDisable()
        {
            RestoreAll();
        }

        void Update()
        {
            if (Time.time < nextCheck) return;
            nextCheck = Time.time + interval;
            if (boarding == null || boarding.Head == null || !boarding.Geometry.IsValid || boarding.IsTransitioning)
            {
                RestoreAll();
                return;
            }

            BoardGeometry geo = boarding.Geometry;
            float radius = radiusInSquares * geo.SquareSizeWorld;
            Vector3 head = boarding.Head.position;

            var stillNear = new HashSet<Renderer>();
            var boardedRenderers = new HashSet<Renderer>();
            foreach (var cell in boarding.View.GetComponentsInChildren<BoardCell>())
            {
                if (cell.name.StartsWith("Square_")) continue;
                if (boarding.IsBoardedSquare(cell.X, cell.Y))
                {
                    // 내 기물은 PlayerBoarding이 관리. 우리가 숨겼던 기물에 막 탔다면 다시 켜지 않고 넘겨준다.
                    foreach (var r in cell.GetComponentsInChildren<Renderer>(true)) boardedRenderers.Add(r);
                    continue;
                }

                Vector3 d = geo.SquareTopWorld(cell.X, cell.Y) - head;
                d.y = 0f;
                if (d.magnitude > radius) continue;

                foreach (var r in cell.GetComponentsInChildren<Renderer>())
                {
                    stillNear.Add(r);
                    if (r.enabled)
                    {
                        r.enabled = false;
                        hiddenByUs.Add(r);
                    }
                }
            }

            // 멀어진 기물은 다시 보이게
            var toRestore = new List<Renderer>();
            foreach (var r in hiddenByUs) if (r == null || !stillNear.Contains(r)) toRestore.Add(r);
            foreach (var r in toRestore)
            {
                if (r != null && !boardedRenderers.Contains(r)) r.enabled = true;
                hiddenByUs.Remove(r);
            }
        }

        void RestoreAll()
        {
            foreach (var r in hiddenByUs) if (r != null) r.enabled = true;
            hiddenByUs.Clear();
        }
    }
}
