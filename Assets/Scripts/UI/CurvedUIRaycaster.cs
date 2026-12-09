using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace WizardChess.UI
{
    /// <summary>
    /// 휜 캔버스(CurvedCanvas)용 레이캐스터. XR 레이(TrackedDeviceEventData)와 에디터 마우스를 모두 받는다.
    /// </summary>
    /// <remarks>
    /// <para>기본 GraphicRaycaster / TrackedDeviceGraphicRaycaster는 평평한 사각형으로 판정해서
    /// 휜 가장자리에서는 보이는 곳과 눌리는 곳이 어긋난다. 그래서 이 레이캐스터 하나로 둘을 대신한다.</para>
    /// <para>레이를 원통 면과 교차시키고, 그 점을 평평한 캔버스 좌표로 되돌린 뒤 그래픽 사각형에 들어가는지 본다.
    /// 결과의 worldPosition은 보이는(휜) 면 위의 점이라 XR 레이 끝이 패널 표면에 정확히 닿는다.</para>
    /// <para>3D 가림 검사는 하지 않는다. 지휘 패널은 항상 위에 그리므로 보이는 대로 눌리는 게 맞다.</para>
    /// </remarks>
    [RequireComponent(typeof(Canvas), typeof(CurvedCanvas))]
    public class CurvedUIRaycaster : BaseRaycaster
    {
        Canvas canvas;
        CurvedCanvas curved;
        readonly List<Graphic> hitGraphics = new List<Graphic>();

        Canvas Canvas => canvas != null ? canvas : canvas = GetComponent<Canvas>();
        CurvedCanvas Curved => curved != null ? curved : curved = GetComponent<CurvedCanvas>();

        public override Camera eventCamera => Canvas != null && Canvas.worldCamera != null ? Canvas.worldCamera : Camera.main;

        public override void Raycast(PointerEventData eventData, List<RaycastResult> resultAppendList)
        {
            if (Canvas == null || Curved == null) return;
            Camera cam = eventCamera;

            if (eventData is TrackedDeviceEventData tracked)
            {
                // XR 레이는 꺾인 선(점 목록)으로 온다. 앞 구간부터 처음 닿는 곳을 찾는다.
                // 교차 한계는 구간 안으로 두고, 결과 거리에는 앞 구간 길이를 더해 다른 레이캐스터 결과와 비교되게 한다.
                List<Vector3> points = tracked.rayPoints;
                float travelled = 0f;
                for (int i = 1; i < points.Count; i++)
                {
                    Vector3 from = points[i - 1], to = points[i];
                    float length = Vector3.Distance(from, to);
                    if (length < 1e-5f) continue;
                    var ray = new Ray(from, (to - from) / length);
                    if (Cast(ray, length, travelled, tracked.layerMask, cam, null, resultAppendList))
                    {
                        tracked.rayHitIndex = i;
                        return;
                    }
                    travelled += length;
                }
                return;
            }

            // 마우스 등 화면 포인터
            if (cam == null) return;
            Cast(cam.ScreenPointToRay(eventData.position), float.PositiveInfinity, 0f, ~0, cam, eventData.position, resultAppendList);
        }

        bool Cast(Ray ray, float maxDistance, float distanceOffset, LayerMask layerMask, Camera cam, Vector2? screenPosition,
                  List<RaycastResult> results)
        {
            if (!Curved.Intersect(ray, maxDistance, out Vector3 worldHit, out Vector3 flatWorld, out float distance, out Vector3 normal))
                return false;

            // 필터(CanvasGroup, 마스크, 이미지 알파 판정)는 화면 좌표로 판정하므로, 평평한 캔버스 위의 같은 점을 화면에 투영해 넘긴다
            Vector2 flatScreen = cam != null ? (Vector2)cam.WorldToScreenPoint(flatWorld) : Vector2.zero;

            hitGraphics.Clear();
            IList<Graphic> graphics = GraphicRegistry.GetRaycastableGraphicsForCanvas(Canvas);
            for (int i = 0; i < graphics.Count; i++)
            {
                Graphic g = graphics[i];
                // depth -1은 아직 그려지지 않은 그래픽
                if (g.depth == -1 || !g.raycastTarget || g.canvasRenderer.cull) continue;
                if (((1 << g.gameObject.layer) & layerMask) == 0) continue;
                Vector3 local = g.rectTransform.InverseTransformPoint(flatWorld);
                if (!g.rectTransform.rect.Contains(local)) continue;
                if (cam != null && !g.Raycast(flatScreen, cam)) continue;
                hitGraphics.Add(g);
            }
            if (hitGraphics.Count == 0) return false;

            hitGraphics.Sort((x, y) => y.depth.CompareTo(x.depth));   // 위에 그려진 것부터
            Vector2 screen = screenPosition ?? (cam != null ? (Vector2)cam.WorldToScreenPoint(worldHit) : Vector2.zero);
            int display = cam != null ? cam.targetDisplay : 0;
            foreach (Graphic g in hitGraphics)
            {
                results.Add(new RaycastResult
                {
                    gameObject = g.gameObject,
                    module = this,
                    distance = distanceOffset + distance,
                    index = results.Count,
                    depth = g.depth,
                    sortingLayer = Canvas.sortingLayerID,
                    sortingOrder = Canvas.sortingOrder,
                    worldPosition = worldHit,
                    worldNormal = normal,
                    screenPosition = screen,
                    displayIndex = display,
                });
            }
            return true;
        }
    }
}
