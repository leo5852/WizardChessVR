using UnityEngine;
using WizardChess.Core;

namespace WizardChess.Player
{
    /// <summary>
    /// 진영별 무기 프리팹 목록 (Resources/WizardChess/WeaponLibrary). 메뉴 "WizardChess/아트/무기 프리팹 다시 만들기"가 채운다.
    /// </summary>
    /// <remarks>
    /// 프리팹은 라이선스 서브모듈(Assets/_Licensed/Weapons)에 있다. SoundLibrary처럼 목록만 공개 레포에 두고,
    /// 서브모듈이 없으면 칸이 비어 WeaponFactory가 도형 무기를 만든다.
    /// 프리팹 규칙: 실제 크기(m), 손잡이가 원점, 날 끝이 +Z, 자식 "Tip"(날 끝). 활은 "BowTop"·"BowBottom"(시위 양 끝)도.
    /// </remarks>
    [CreateAssetMenu(menuName = "WizardChess/무기 목록", fileName = "WeaponLibrary")]
    public class WeaponLibrary : ScriptableObject
    {
        public const string ResourcePath = "WizardChess/WeaponLibrary";

        public PieceWeaponSet white = new PieceWeaponSet();
        public PieceWeaponSet black = new PieceWeaponSet();
        [Tooltip("룩의 화살. 기획 #5는 화살 없이 빛줄기라 지금은 쓰지 않는다")]
        public GameObject whiteArrow, blackArrow;

        public GameObject Get(PieceType type, PieceColor color) => (color == PieceColor.Black ? black : white)?.Get(type);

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
