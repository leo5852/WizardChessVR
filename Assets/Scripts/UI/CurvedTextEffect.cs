using TMPro;
using UnityEngine;

namespace WizardChess.UI
{
    /// <summary>
    /// TMP 글자의 정점을 부모 CurvedCanvas의 원통 면으로 휜다.
    /// </summary>
    /// <remarks>
    /// TMP는 BaseMeshEffect를 거치지 않으므로, 메시를 올리기 직전에 부르는 OnPreRenderText에서 정점을 바꾼다.
    /// 글자 하나는 작아서 나누지 않고 정점만 옮긴다.
    /// </remarks>
    [RequireComponent(typeof(TMP_Text))]
    public class CurvedTextEffect : MonoBehaviour
    {
        TMP_Text text;
        CurvedCanvas curved;

        void OnEnable()
        {
            text = GetComponent<TMP_Text>();
            text.OnPreRenderText += Bend;
            Regenerate();
        }

        void OnDisable()
        {
            if (text == null) return;
            text.OnPreRenderText -= Bend;
            Regenerate();
        }

        void Regenerate()
        {
            text.havePropertiesChanged = true;
            text.SetVerticesDirty();
        }

        void Bend(TMP_TextInfo info)
        {
            if (curved == null) curved = GetComponentInParent<CurvedCanvas>();
            if (curved == null || !curved.isActiveAndEnabled) return;

            Matrix4x4 toRoot = curved.transform.worldToLocalMatrix * transform.localToWorldMatrix;
            Matrix4x4 fromRoot = toRoot.inverse;
            // meshInfo[1..]은 대체 폰트용 하위 메시. 같은 로컬 좌표를 쓴다.
            for (int m = 0; m < info.meshInfo.Length; m++)
            {
                Vector3[] verts = info.meshInfo[m].vertices;
                if (verts == null) continue;
                int count = Mathf.Min(info.meshInfo[m].vertexCount, verts.Length);
                for (int i = 0; i < count; i++)
                    verts[i] = fromRoot.MultiplyPoint3x4(curved.Bend(toRoot.MultiplyPoint3x4(verts[i])));
            }
        }
    }
}
