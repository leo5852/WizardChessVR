using UnityEngine;
using WizardChess.Audio;

namespace WizardChess.Player
{
    /// <summary>
    /// 걷기 소리 (기획 #9 FX-06): 탑승 기물로 실제로 걸을 때, 걸음에 맞춰 발밑에서 난다.
    /// </summary>
    /// <remarks>
    /// 머리가 바닥 위로 지난 걸음 소리 위치에서 <see cref="stepLength"/>만큼 멀어지면 한 걸음으로 친다.
    /// 지나온 길이가 아니라 "떨어진 거리"로 세서, 제자리에서 몸을 기울이거나 고개만 흔들 때는 소리가 나지 않는다.
    /// 블링크는 보드를 옮기고 머리는 그대로라 걸음으로 세지 않는다. 한 프레임에 크게 튀면(재중심 등) 다시 센다.
    /// </remarks>
    public class PlayerFootsteps : MonoBehaviour
    {
        [SerializeField] PlayerBoarding boarding;
        [Tooltip("한 걸음으로 칠 거리 (m)")]
        [SerializeField] float stepLength = 0.5f;
        [Tooltip("한 프레임에 이보다 많이 움직이면 걸음이 아니라 순간 이동으로 본다 (m)")]
        [SerializeField] float jumpThreshold = 0.4f;

        Vector3 lastStep, lastFrame;
        bool tracking;

        void Awake()
        {
            if (boarding == null) boarding = GetComponent<PlayerBoarding>();
            if (boarding == null) boarding = FindAnyObjectByType<PlayerBoarding>();
        }

        void Update()
        {
            Transform head = boarding != null ? boarding.Head : null;
            bool active = head != null && boarding.IsBoarded && !boarding.IsTransitioning
                          && boarding.Flow != null && boarding.Flow.IsGameStarted && !boarding.Flow.IsGameOver;
            if (!active) { tracking = false; return; }

            Vector3 p = head.position;
            p.y = 0f;
            if (!tracking || (p - lastFrame).magnitude > jumpThreshold)
            {
                tracking = true;
                lastStep = lastFrame = p;
                return;
            }
            lastFrame = p;

            if ((p - lastStep).magnitude < stepLength) return;
            lastStep = p;

            Transform floor = boarding.OriginRoot;
            Vector3 at = head.position;
            at.y = floor != null ? floor.position.y : 0f;
            GameSound.PlayAt(SoundId.Footstep, at);
        }
    }
}
