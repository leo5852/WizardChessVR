using TMPro;
using UnityEngine;

namespace WizardChess.UI
{
    /// <summary>
    /// 게임 UI 모양 한곳에 모음 (Resources/WizardChess/UiTheme): 양피지 스크롤 + 국립박물관문화재단 클래식 글꼴 + 잉크 색.
    /// 메뉴 "WizardChess/아트/스크롤 UI 만들기"가 채운다.
    /// </summary>
    /// <remarks>
    /// 스크롤 모델은 가운데(양피지)만 가로로 늘이고 양쪽 두루마리는 그대로 둔다(ScrollPanel). 지휘 패널처럼 휜 캔버스에는
    /// 정면에서 찍은 스크롤 그림(9-slice 스프라이트)을 배경으로 쓴다.
    /// </remarks>
    [CreateAssetMenu(menuName = "WizardChess/UI 테마", fileName = "UiTheme")]
    public class UiTheme : ScriptableObject
    {
        public const string ResourcePath = "WizardChess/UiTheme";

        [Header("글꼴")]
        public TMP_FontAsset font;
        public TMP_FontAsset boldFont;

        [Header("스크롤 (3D)")]
        [Tooltip("스크롤 모델 메쉬 (정면이 -Z, 양피지 가운데가 원점, 실제 크기 m)")]
        public Mesh scrollMesh;
        public Material scrollMaterial;
        [Tooltip("양쪽 두루마리가 시작되는 x (메쉬 기준, 이 안쪽만 늘인다)")]
        public float rollStartX = 0.205f;
        [Tooltip("양피지 가운데 부분의 높이 (m, 메쉬 기준)")]
        public float parchmentHeight = 0.26f;
        [Tooltip("양피지 앞면 z (메쉬 기준, 글자는 이보다 조금 앞에)")]
        public float frontZ = 0.006f;

        [Header("스크롤 (그림) — 휜 캔버스 배경용")]
        public Sprite scrollSprite;
        [Tooltip("스프라이트에서 두루마리 한쪽 폭 (픽셀)")]
        public float spriteRollPixels;

        [Header("잉크 색")]
        public Color ink = new Color(0.22f, 0.13f, 0.06f);
        public Color inkMuted = new Color(0.42f, 0.36f, 0.3f);
        public Color inkTask = new Color(0.55f, 0.28f, 0.02f);
        public Color inkAlert = new Color(0.62f, 0.08f, 0.05f);

        static UiTheme cached;
        static bool loaded;

        /// <summary>Resources에서 읽는다 (없으면 null → 각 UI는 예전 모양으로)</summary>
        public static UiTheme Load()
        {
            if (!loaded) { cached = Resources.Load<UiTheme>(ResourcePath); loaded = true; }
            return cached;
        }

        /// <summary>테마 글꼴 (없으면 fallback)</summary>
        public static TMP_FontAsset FontOr(TMP_FontAsset fallback)
        {
            var t = Load();
            return t != null && t.font != null ? t.font : fallback;
        }
    }
}
