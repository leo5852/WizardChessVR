using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Casters;

namespace WizardChess.Player
{
    /// <summary>
    /// 무기는 포인터를 겸한다 (기획 #5): 오른손 포인터의 빛줄기가 무기 끝에서 무기가 향한 방향으로 나가게 한다.
    /// </summary>
    /// <remarks>
    /// <para>스타터 리그의 오른손 Near-Far Interactor의 원거리 캐스터 시작점(castOrigin)을 무기 끝으로 바꾼다. 무기가 없으면 원래대로(빈 손 포인터).</para>
    /// <para>캡처 동작 중에는 포인터를 끈다(휘두르는 동안 빛줄기가 화면을 가로지르지 않게).</para>
    /// <para>"본인 이동 중에는 숨기고 화면·패널·아군 기물을 가리킬 때만 보이기"(기획 #4)는 지휘 패널과 함께 정리할 예정.</para>
    /// </remarks>
    public class WeaponPointer
    {
        readonly NearFarInteractor interactor;
        readonly InteractionCasterBase caster;
        readonly Transform originalOrigin;
        readonly bool ownObject;   // 인터랙터가 손 오브젝트와 따로 있으면 오브젝트째 끈다

        public bool IsValid => interactor != null;

        public WeaponPointer(Transform hand)
        {
            if (hand == null) return;
            interactor = hand.GetComponentInChildren<NearFarInteractor>(true);
            if (interactor == null) return;
            caster = interactor.farInteractionCaster as InteractionCasterBase;
            if (caster != null) originalOrigin = caster.castOrigin;
            ownObject = interactor.gameObject != hand.gameObject;
        }

        /// <summary>빛줄기가 tip에서 tip의 +Z 방향으로 나가게 한다. null이면 원래 손으로.</summary>
        public void AttachTo(Transform tip)
        {
            if (caster == null) return;
            caster.castOrigin = tip != null ? tip : originalOrigin;
        }

        /// <summary>포인터를 켜거나 끈다.</summary>
        public void SetEnabled(bool on)
        {
            if (interactor == null) return;
            if (ownObject) interactor.gameObject.SetActive(on);
            else interactor.enabled = on;
        }
    }
}
