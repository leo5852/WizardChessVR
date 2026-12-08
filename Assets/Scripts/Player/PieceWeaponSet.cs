using UnityEngine;
using WizardChess.Core;

namespace WizardChess.Player
{
    /// <summary>
    /// 탑승할 수 있는 기물 5종의 무기 프리팹. 폰은 탑승할 수 없어서 없다.
    /// </summary>
    /// <remarks>
    /// 프리팹은 실제 크기(m)로 만들고, 손잡이가 원점, 날 끝이 +Z 방향을 향하게 둔다.
    /// 비워 두면 회색 도형으로 임시 무기를 만든다.
    /// </remarks>
    [System.Serializable]
    public class PieceWeaponSet
    {
        public GameObject knight;
        public GameObject bishop;
        public GameObject rook;
        public GameObject queen;
        public GameObject king;

        public GameObject Get(PieceType type)
        {
            switch (type)
            {
                case PieceType.Knight: return knight;
                case PieceType.Bishop: return bishop;
                case PieceType.Rook: return rook;
                case PieceType.Queen: return queen;
                case PieceType.King: return king;
                default: return null;
            }
        }
    }
}
