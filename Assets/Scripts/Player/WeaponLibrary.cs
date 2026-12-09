using UnityEngine;
using WizardChess.Core;

namespace WizardChess.Player
{
    /// <summary>
    /// 진영별 무기 프리팹 목록 (Resources/WizardChess/WeaponLibrary). 메뉴 "WizardChess/아트/무기 프리팹 다시 만들기"가 채운다.
    /// </summary>
    /// <remarks>
    /// 프리팹은 Assets/Art/Weapons에 있다 (기물 Assets/Art/Pieces처럼 원본 fbx·텍스처는 LFS).
    /// 칸이 비어 있으면 WeaponFactory가 도형 무기를 만든다.
    /// 프리팹 규칙: 실제 크기(m), 손잡이가 원점, 날 끝이 +Z, 자식 "Tip"(날 끝). 활은 "BowTop"·"BowBottom"(시위 양 끝)도.
    /// </remarks>
    [CreateAssetMenu(menuName = "WizardChess/무기 목록", fileName = "WeaponLibrary")]
    public class WeaponLibrary : ScriptableObject
    {
        public const string ResourcePath = "WizardChess/WeaponLibrary";

        public PieceWeaponSet white = new PieceWeaponSet();
        public PieceWeaponSet black = new PieceWeaponSet();
        [Tooltip("룩의 화살. 시위를 당기는 동안 걸려 보이고, 놓으면 빛줄기를 끌며 날아간다")]
        public GameObject whiteArrow, blackArrow;

        public GameObject Get(PieceType type, PieceColor color) => (color == PieceColor.Black ? black : white)?.Get(type);
        public GameObject Arrow(PieceColor color) => color == PieceColor.Black ? blackArrow : whiteArrow;

        static WeaponLibrary cached;
        static bool loaded;

        /// <summary>Resources에서 읽는다 (없으면 null)</summary>
        public static WeaponLibrary Load()
        {
            if (!loaded) { cached = Resources.Load<WeaponLibrary>(ResourcePath); loaded = true; }
            return cached;
        }
    }
}
