using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR;

namespace WizardChess.Player
{
    /// <summary>
    /// 플레이 영역(Quest에서 Guardian으로 그린 바닥 공간). 월드 좌표의 직사각형으로 다룬다.
    /// </summary>
    /// <remarks>
    /// <para>기기에서는 XRInputSubsystem의 경계 점으로 읽는다. 경계가 다각형이어도 트래킹 공간 축에 맞춘 사각형으로 감싼다.</para>
    /// <para>에디터·시뮬레이터처럼 경계가 없으면 트래킹 원점을 중심으로 대체 크기(기본 2m × 2m)를 쓴다.</para>
    /// <para>기획 #3: 칸 크기는 짧은 변 ÷ 8. 2m × 2m면 칸 25cm.</para>
    /// </remarks>
    public struct PlayArea
    {
        /// <summary>영역 중앙 (바닥 높이)</summary>
        public Vector3 Center;
        /// <summary>영역의 가로 방향 (트래킹 공간 X축)</summary>
        public Vector3 Right;
        /// <summary>영역의 세로 방향 (트래킹 공간 Z축)</summary>
        public Vector3 Forward;
        /// <summary>가로 길이 (m)</summary>
        public float Width;
        /// <summary>세로 길이 (m)</summary>
        public float Depth;
        /// <summary>기기에서 실제 경계를 읽었는지 (false면 대체 크기)</summary>
        public bool FromDevice;

        public float ShortSide => Mathf.Min(Width, Depth);

        /// <summary>바닥 위 점이 영역 안쪽(가장자리에서 margin 이상 안)에 있는지</summary>
        public bool Contains(Vector3 world, float margin)
        {
            Vector3 d = world - Center;
            float x = Vector3.Dot(d, Right), z = Vector3.Dot(d, Forward);
            return Mathf.Abs(x) <= Width * 0.5f - margin && Mathf.Abs(z) <= Depth * 0.5f - margin;
        }

        /// <summary>바닥에서 영역 중앙까지 수평 거리</summary>
        public float HorizontalDistanceToCenter(Vector3 world)
        {
            Vector3 d = world - Center;
            return new Vector2(Vector3.Dot(d, Right), Vector3.Dot(d, Forward)).magnitude;
        }

        static readonly List<XRInputSubsystem> subsystems = new List<XRInputSubsystem>();
        static readonly List<Vector3> points = new List<Vector3>();

        /// <summary>현재 플레이 영역을 읽는다.</summary>
        /// <param name="origin">XR Origin</param>
        /// <param name="fallbackSize">경계를 못 읽을 때 쓸 크기 (가로, 세로 m)</param>
        public static PlayArea Read(XROrigin origin, Vector2 fallbackSize)
        {
            Transform root = origin.Origin != null ? origin.Origin.transform : origin.transform;
            // 트래킹 공간 = 카메라의 부모(Camera Offset). 경계 점은 이 공간 좌표로 나온다.
            Transform tracking = origin.CameraFloorOffsetObject != null ? origin.CameraFloorOffsetObject.transform : root;
            float floorY = root.position.y;

            var area = new PlayArea
            {
                Right = Flat(tracking.right),
                Forward = Flat(tracking.forward),
            };

            points.Clear();
            SubsystemManager.GetSubsystems(subsystems);
            foreach (var s in subsystems)
            {
                if (s != null && s.running && s.TryGetBoundaryPoints(points) && points.Count >= 3) break;
                points.Clear();
            }

            if (points.Count >= 3)
            {
                float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
                foreach (var p in points)
                {
                    minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x);
                    minZ = Mathf.Min(minZ, p.z); maxZ = Mathf.Max(maxZ, p.z);
                }
                Vector3 c = tracking.TransformPoint(new Vector3((minX + maxX) * 0.5f, 0f, (minZ + maxZ) * 0.5f));
                area.Center = new Vector3(c.x, floorY, c.z);
                area.Width = maxX - minX;
                area.Depth = maxZ - minZ;
                area.FromDevice = true;
            }
            else
            {
                Vector3 c = tracking.position;
                area.Center = new Vector3(c.x, floorY, c.z);
                area.Width = fallbackSize.x;
                area.Depth = fallbackSize.y;
                area.FromDevice = false;
            }
            return area;
        }

        static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward;
        }
    }
}
