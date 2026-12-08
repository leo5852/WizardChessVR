using System.Collections;
using UnityEngine;

namespace WizardChess.Player
{
    /// <summary>
    /// 시점이 바뀔 때 화면을 잠깐 어둡게 만든다 (블링크). 멀미를 막는 가장 기본적인 방법이다.
    /// </summary>
    /// <remarks>
    /// <para>카메라 바로 앞에 검은 사각형을 두고 투명도를 바꾼다. 카메라 오브젝트에 붙는다(PlayerBoarding이 자동으로 붙임).</para>
    /// <para>반투명 머티리얼은 Resources/WizardChess/PlayerFade에서 읽는다. 메뉴 "WizardChess > 개발1: 탑승 테스트 씬 만들기"가 만들어 둔다.
    /// 없으면 불투명 검정으로 대신해서, 서서히 어두워지는 대신 순간적으로 깜빡인다.</para>
    /// </remarks>
    public class ScreenFader : MonoBehaviour
    {
        const string FadeMaterialPath = "WizardChess/PlayerFade";

        Camera cam;
        Transform quad;
        Material material;
        bool canBlend;
        float alpha;

        /// <summary>화면이 완전히 또는 일부 가려져 있는지</summary>
        public bool IsCovering => alpha > 0f;

        void Awake()
        {
            cam = GetComponent<Camera>();
        }

        void Build()
        {
            if (quad != null) return;

            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = "ScreenFader";
            Destroy(go.GetComponent<Collider>());   // 포인터 레이가 맞지 않게
            go.transform.SetParent(transform, false);
            quad = go.transform;

            var r = go.GetComponent<Renderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;

            var template = Resources.Load<Material>(FadeMaterialPath);
            if (template != null)
            {
                material = new Material(template);
                canBlend = true;
            }
            else
            {
                Debug.LogWarning("[WizardChess] " + FadeMaterialPath + " 머티리얼이 없어 블링크가 순간 전환으로 동작합니다. "
                                 + "메뉴 WizardChess > 개발1: 탑승 테스트 씬 만들기를 한 번 실행하세요.");
                material = new Material(r.sharedMaterial);
                canBlend = false;
            }
            r.sharedMaterial = material;
            SetAlpha(0f);
        }

        void LateUpdate()
        {
            if (quad == null || !quad.gameObject.activeSelf || cam == null) return;

            // near clip 바로 뒤에 두고, 양쪽 눈 시야를 다 덮을 만큼 크게 만든다.
            // 카메라가 축소된 XR Origin 아래에 있어도 맞도록 월드 길이를 로컬 단위로 바꿔서 쓴다.
            float worldDistance = cam.nearClipPlane * 3f;
            float worldSize = worldDistance * 12f;
            float s = transform.lossyScale.z;
            if (s <= 0f) s = 1f;
            quad.localPosition = new Vector3(0f, 0f, worldDistance / s);
            quad.localRotation = Quaternion.identity;
            quad.localScale = Vector3.one * (worldSize / s);
        }

        /// <summary>화면을 어둡게 한다.</summary>
        public IEnumerator FadeOut(float duration)
        {
            Build();
            quad.gameObject.SetActive(true);
            LateUpdate();
            if (!canBlend || duration <= 0f)
            {
                SetAlpha(1f);
                yield break;
            }
            for (float t = alpha * duration; t < duration; t += Time.deltaTime)
            {
                SetAlpha(t / duration);
                yield return null;
            }
            SetAlpha(1f);
        }

        /// <summary>화면을 다시 밝게 한다.</summary>
        public IEnumerator FadeIn(float duration)
        {
            Build();
            if (canBlend && duration > 0f)
            {
                for (float t = (1f - alpha) * duration; t < duration; t += Time.deltaTime)
                {
                    SetAlpha(1f - t / duration);
                    yield return null;
                }
            }
            else
            {
                // 불투명 대체 모드: 검은 화면을 아주 짧게 유지해 깜빡임처럼 보이게 한다
                yield return new WaitForSeconds(0.05f);
            }
            SetAlpha(0f);
            quad.gameObject.SetActive(false);
        }

        /// <summary>진행 중인 블링크와 상관없이 즉시 화면을 밝게 한다.</summary>
        public void ClearImmediate()
        {
            SetAlpha(0f);
            if (quad != null) quad.gameObject.SetActive(false);
        }

        void SetAlpha(float a)
        {
            alpha = Mathf.Clamp01(a);
            if (material == null) return;
            var c = new Color(0f, 0f, 0f, canBlend ? alpha : 1f);
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", c);
            if (material.HasProperty("_Color")) material.SetColor("_Color", c);
        }
    }
}
