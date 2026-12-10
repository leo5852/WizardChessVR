using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using WizardChess.Audio;
using WizardChess.Command;
using WizardChess.Core;

namespace WizardChess.Player
{
    /// <summary>
    /// 상대(AI) 턴 연출 (기획 #8)에서 실제 보드 쪽: "상대가 무엇을, 어디로 옮겼고, 무엇을 잡았는지"를 놓치지 않게.
    /// </summary>
    /// <remarks>
    /// <para><b>생각</b>: 안내 바 "상대 차례" 뒤에 점 세 개가 차례로 깜빡인다 (상대 킹 위 마법진은 AiThinkingCircle).</para>
    /// <para><b>이동</b>: 기물 모양은 BoardView가 미끄러지게 움직인다. 움직이기 시작할 때 이동 소리(CH-01, 끌리는 소리)를 그 기물에서 내고
    /// 기물을 따라가다가, 내려앉는 순간 짧게 줄여 끊는다(원본이 7초라 그대로 두면 한참 늦게 끝난다). 내 수도 같다. 잡는 수는 잡기 연출 소리가 대신한다.
    /// 상대 기물이 도착하면 바닥에 작은 파동, 상대 캐슬링은 킹이 닿을 때 CH-04.
    /// 움직이는 기물이 시야 밖이면 시야 가장자리에 그쪽을 가리키는 작은 화살표 — 고개를 돌리게 할 뿐, 시점을 돌리지 않는다.</para>
    /// <para><b>마무리</b>: 떠난 칸과 도착한 칸이 노란색이 되어 다음 상대 수까지 남는다. 안내 바에 "상대: Bishop to C5." 약 2초.
    /// 수가 끝났을 때 킹이 체크면 그 킹 칸이 빨갛다 (다음 수가 정해지면 지운다). 경고음은 하늘 음성(SkyVoice)이 낸다.</para>
    /// <para>PlayerBoarding이 자기 오브젝트에 붙인다.</para>
    /// </remarks>
    public class OpponentTurnFx : MonoBehaviour
    {
        [Tooltip("상대 수 문장을 안내 바에 보여 주는 시간 (초)")]
        [SerializeField] float lastMoveHintSeconds = 2f;
        [Tooltip("움직이는 기물이 시선에서 이 각도(도)보다 벗어나 있으면 화살표를 띄운다")]
        [SerializeField] float offViewAngle = 40f;
        [Tooltip("생각 중 점이 깜빡이는 간격 (초)")]
        [SerializeField] float dotInterval = 0.4f;
        [SerializeField] Color rippleColor = new Color(1f, 0.92f, 0.7f, 0.55f);
        [SerializeField] Color arrowColor = new Color(1f, 0.86f, 0.4f, 0.9f);

        const string LastMoveLayer = "ai-last-move";
        const string CheckLayer = "check-king";

        PlayerBoarding boarding;
        GameFlow flow;
        BoardView view;
        Board before;          // 상대 수를 두기 전 보드 (문장·소리 판단)
        Move? pending;         // 연출 중인 상대 수
        string thinkingBase;   // 점을 붙이는 안내 문구
        Coroutine thinking, tracking;
        Transform arrow;
        Material rippleMaterial;
        // 지금 나는 이동 소리 (한 수의 기물은 차례로 움직이므로 하나면 된다)
        AudioSource slideSource;
        AudioClip slideClip;
        Transform slidePiece;
        [Tooltip("이동 소리 앞쪽의 무음을 건너뛰는 시간 (초)")]
        [SerializeField] float slideSkipLead = 0.12f;
        [Tooltip("기물이 내려앉을 때 이동 소리를 줄여 끄는 시간 (초)")]
        [SerializeField] float slideFadeOut = 0.15f;

        void Awake()
        {
            boarding = GetComponent<PlayerBoarding>();
        }

        void OnEnable()
        {
            flow = boarding != null ? boarding.Flow : FindAnyObjectByType<GameFlow>();
            view = boarding != null ? boarding.View : FindAnyObjectByType<BoardView>();
            if (flow != null)
            {
                flow.OnGameStarted += HandleGameStarted;
                flow.OnTurnStart += HandleTurnStart;
                flow.OnMoveDecided += HandleMoveDecided;
                flow.OnBoardChanged += HandleBoardChanged;
                flow.OnGameOver += HandleGameOver;
            }
            if (view != null)
            {
                view.PieceLanded += HandlePieceLanded;
                view.PieceMoveStarted += HandlePieceMoveStarted;
            }
        }

        void OnDisable()
        {
            if (flow != null)
            {
                flow.OnGameStarted -= HandleGameStarted;
                flow.OnTurnStart -= HandleTurnStart;
                flow.OnMoveDecided -= HandleMoveDecided;
                flow.OnBoardChanged -= HandleBoardChanged;
                flow.OnGameOver -= HandleGameOver;
            }
            if (view != null)
            {
                view.PieceLanded -= HandlePieceLanded;
                view.PieceMoveStarted -= HandlePieceMoveStarted;
            }
            StopAll();
            StopSlide(0f);
        }

        void OnDestroy()
        {
            if (rippleMaterial != null) Destroy(rippleMaterial);
        }

        FloorMarkers Markers => boarding != null ? boarding.Markers : null;
        PlayerHint Hint => boarding != null ? boarding.Hint : null;

        // ───────────────────────── 이벤트 ─────────────────────────

        void HandleGameStarted()
        {
            StopAll();
            Markers?.Clear(LastMoveLayer);
            Markers?.Clear(CheckLayer);
        }

        void HandleGameOver(GameResult result)
        {
            StopAll();
            Markers?.Clear(CheckLayer);
        }

        void HandleTurnStart(PieceColor side)
        {
            if (flow.IsGameOver) return;
            if (side == flow.PlayerColor)
            {
                // 상대 수 바로 뒤 내 턴: "내 차례"·"체크!"가 상대 수 문장을 덮지 않게 한 줄로 합친다
                if (lastLine != null) StartCoroutine(MergeWithTurnHint(lastLine));
                lastLine = null;
                return;
            }
            if (thinking != null) StopCoroutine(thinking);
            thinking = StartCoroutine(Thinking());
        }

        void HandleMoveDecided(Move m)
        {
            StopThinking();
            Markers?.Clear(CheckLayer);   // 체크 표시는 다음 수가 정해지면 지운다
            bool ai = flow.SideToMove != flow.PlayerColor;   // 보드는 아직 두기 전
            if (!ai) return;

            // 새 상대 수: 앞의 노란 칸을 지우고, 움직이는 기물이 시야 밖이면 화살표로 알린다
            Markers?.Clear(LastMoveLayer);
            before = flow.GetBoardSnapshot();
            pending = m;
            if (tracking != null) StopCoroutine(tracking);
            var mover = boarding != null && boarding.Geometry.IsValid ? boarding.Geometry.FindPieceObject(m.FromX, m.FromY) : null;
            if (mover != null) tracking = StartCoroutine(TrackOffView(mover.transform));
        }

        // 기물이 움직이기 시작: 이동 소리를 그 기물에서 낸다 (내 수·상대 수 모두, 잡는 수는 잡기 연출 소리가 대신)
        void HandlePieceMoveStarted(GameObject piece, MoveInfo info, float seconds)
        {
            StopSlide(slideFadeOut);
            if (piece == null || info.IsCapture) return;
            AudioSource source = Sound.PlayAt(SoundIds.Move, piece.transform.position + Vector3.up * 0.3f);
            if (source == null || source.clip == null) return;
            source.time = Mathf.Min(slideSkipLead, source.clip.length - 0.01f);   // 앞쪽 무음 건너뛰기
            slideSource = source;
            slideClip = source.clip;
            slidePiece = piece.transform;
        }

        void Update()
        {
            // 이동 소리가 움직이는 기물을 따라간다 (3D: 고개를 돌려 찾을 수 있게)
            if (slideSource != null && slidePiece != null && slideSource.clip == slideClip)
                slideSource.transform.position = slidePiece.position + Vector3.up * 0.3f;
        }

        void HandlePieceLanded(int x, int y, bool isPlayerMove)
        {
            StopSlide(slideFadeOut);   // 내려앉는 순간 이동 소리를 끊는다
            if (isPlayerMove || !pending.HasValue || boarding == null || !boarding.Geometry.IsValid) return;
            Move m = pending.Value;
            Vector3 pos = boarding.Geometry.SquareTopWorld(x, y);
            StartCoroutine(Ripple(pos, boarding.Geometry.SquareSizeWorld));
            // 상대 캐슬링: 킹이 닿을 때 캐슬링 소리 (기획 #9 CH-04)
            if (m.IsCastle && x == m.ToX && y == m.ToY) Sound.PlayAt(SoundIds.Castle, pos);
        }

        void StopSlide(float fade)
        {
            if (slideSource != null && slideSource.clip == slideClip && slideSource.isPlaying)
            {
                if (fade > 0f && isActiveAndEnabled) StartCoroutine(FadeOut(slideSource, slideClip, fade));
                else slideSource.Stop();
            }
            slideSource = null;
            slideClip = null;
            slidePiece = null;
        }

        static IEnumerator FadeOut(AudioSource source, AudioClip clip, float seconds)
        {
            float v0 = source.volume;
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                // 그 사이 다른 소리가 이 소스를 쓰기 시작했으면 손대지 않는다
                if (source == null || source.clip != clip || !source.isPlaying) yield break;
                source.volume = v0 * (1f - t / seconds);
                yield return null;
            }
            if (source != null && source.clip == clip) { source.Stop(); source.volume = v0; }
        }

        void HandleBoardChanged()
        {
            if (pending.HasValue && before != null)
            {
                Move m = pending.Value;
                // 떠난 칸과 도착한 칸이 노란색 (다음 상대 수까지 남는다)
                Markers?.Set(LastMoveLayer, new List<Vector2Int> { new Vector2Int(m.FromX, m.FromY), new Vector2Int(m.ToX, m.ToY) }, MarkKind.Yellow);
                // 안내 바에 상대 수 문장 (지휘 패널이 열려 있으면 패널 상단에도 남는다)
                string line = m.Promotion != PieceType.None
                    ? "상대: Promotion to " + VoiceLines.PieceWord(m.Promotion)
                    : "상대: " + VoiceLines.Full(before, m);
                // 내 탑승 기물을 잃어 탈 기물을 고르는 중이면 그 안내("탈 기물을 고르세요")를 덮지 않는다
                if (Hint != null && !CaptureCinematic.IsPlaying && !(boarding != null && boarding.IsSelecting))
                {
                    Hint.Show(line, lastMoveHintSeconds, HintStyle.Default);
                    lastLine = line;
                }
                pending = null;
                before = null;
                StopTracking();
            }

            // 수가 끝나는 순간 킹이 체크면 그 칸이 빨갛다
            PieceColor side = flow.SideToMove;
            if (!flow.IsInCheck(side)) return;
            for (int x = 0; x < 8; x++)
                for (int y = 0; y < 8; y++)
                {
                    Piece p = flow.GetPiece(x, y);
                    if (p.Type == PieceType.King && p.Color == side) { Markers?.Set(CheckLayer, new Vector2Int(x, y), MarkKind.Check); return; }
                }
        }

        string lastLine;   // 방금 띄운 상대 수 문장 (곧 이어지는 내 턴 안내와 합친다)

        IEnumerator MergeWithTurnHint(string line)
        {
            yield return null;   // PlayerBoarding이 "내 차례"·"체크!"를 먼저 띄운다
            var hint = Hint;
            if (hint == null || !hint.IsVisible) yield break;
            string now = hint.CurrentText;
            if (now == "내 차례") hint.Show(line + "   ·   내 차례", lastMoveHintSeconds + 0.5f, HintStyle.Default);
            else if (now == "체크!") hint.Show(line + "   ·   체크!", 3f, HintStyle.Alert);
            // 그 밖(튜토리얼 안내 등)은 그대로 둔다
        }

        // ───────────────────────── 생각 중: 점 세 개 ─────────────────────────

        IEnumerator Thinking()
        {
            // 다른 안내("상대 차례" 등)가 먼저 뜨게 한 프레임 기다린다
            yield return null;
            var hint = Hint;
            if (hint == null) yield break;
            thinkingBase = hint.IsVisible && !string.IsNullOrEmpty(hint.CurrentText) && !hint.CurrentText.Contains("\n") ? hint.CurrentText : "상대 차례";
            // 점 자리를 미리 넣어 폭을 맞춰 두고, 그 뒤로는 점의 진하기만 바꾼다 (글자 폭이 그대로라 스크롤이 다시 펼쳐지지 않는다)
            hint.Show(Dots(0), 0f, HintStyle.Default);
            for (int i = 1; ; i++)
            {
                yield return new WaitForSeconds(dotInterval);   // 일시정지 중에는 멈춘다
                if (!hint.IsVisible || hint.CurrentText == null || !hint.CurrentText.StartsWith(thinkingBase)) yield break;   // 다른 안내가 덮음
                hint.SetTextInPlace(Dots(i));
            }
        }

        string Dots(int i)
        {
            int lit = i % 4;   // 0: 모두 흐림, 1~3: 하나씩 켜짐
            var sb = new System.Text.StringBuilder(thinkingBase).Append(' ');
            for (int d = 0; d < 3; d++) sb.Append(d < lit ? "<alpha=#FF>·" : "<alpha=#33>·");
            return sb.ToString();
        }

        void StopThinking()
        {
            if (thinking != null) StopCoroutine(thinking);
            thinking = null;
            var hint = Hint;
            if (hint != null && thinkingBase != null && hint.IsVisible && hint.CurrentText != null && hint.CurrentText.StartsWith(thinkingBase + " <alpha"))
                hint.Hide();
            thinkingBase = null;
        }

        // ───────────────────────── 시야 밖 화살표 ─────────────────────────

        IEnumerator TrackOffView(Transform piece)
        {
            while (piece != null)
            {
                Transform head = boarding != null ? boarding.Head : null;
                // 보드 위에 서 있을 때만 (탈 기물을 고르는 중이거나 지휘 패널로 보고 있으면 패널 속 아이콘도 같이 움직인다)
                if (head == null || !boarding.IsBoarded || boarding.IsCommandPanelOpen) { ShowArrow(false); yield return null; continue; }
                Vector3 target = piece.position + Vector3.up * 0.8f;
                Vector3 dir = target - head.position;
                float angle = Vector3.Angle(head.forward, dir);
                if (angle > offViewAngle) PlaceArrow(head, dir);
                else if (angle < offViewAngle * 0.8f) ShowArrow(false);
                yield return null;
            }
            ShowArrow(false);
        }

        void PlaceArrow(Transform head, Vector3 dir)
        {
            if (arrow == null) BuildArrow();
            // 시야 가운데에서 그쪽으로 조금 벗어난 자리 (머리 앞 1m, 가장자리 쪽 약 17°)
            Vector3 side = Vector3.ProjectOnPlane(dir, head.forward);
            if (side.sqrMagnitude < 1e-6f) side = -head.up;   // 바로 뒤: 아래쪽을 가리킨다
            side.Normalize();
            arrow.position = head.position + head.forward * 1f + side * 0.3f;
            arrow.rotation = Quaternion.LookRotation(head.forward, side);   // 화살표 메시의 +Y가 가리키는 쪽
            arrow.gameObject.SetActive(true);
        }

        void ShowArrow(bool show)
        {
            if (arrow != null && arrow.gameObject.activeSelf != show) arrow.gameObject.SetActive(show);
        }

        void StopTracking()
        {
            if (tracking != null) StopCoroutine(tracking);
            tracking = null;
            ShowArrow(false);
        }

        void BuildArrow()
        {
            var go = new GameObject("OffViewArrow");
            var mesh = new Mesh { name = "OffViewArrow" };
            // 위(+Y)를 가리키는 작은 화살표 (머리 + 꼬리), 앞뒤 양면
            const float w = 0.045f, h = 0.05f, tail = 0.018f, tailLen = 0.04f;
            var v = new[]
            {
                new Vector3(0f, h, 0f), new Vector3(-w, 0f, 0f), new Vector3(w, 0f, 0f),
                new Vector3(-tail, 0f, 0f), new Vector3(tail, 0f, 0f), new Vector3(tail, -tailLen, 0f), new Vector3(-tail, -tailLen, 0f),
            };
            var tris = new List<int> { 0, 2, 1, 3, 4, 5, 3, 5, 6 };
            int n = tris.Count;
            for (int i = 0; i < n; i += 3) { tris.Add(tris[i]); tris.Add(tris[i + 2]); tris.Add(tris[i + 1]); }
            mesh.vertices = v;
            mesh.triangles = tris.ToArray();
            mesh.RecalculateBounds();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = MarkerMeshes.CreateMaterial(arrowColor, 3050);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            arrow = go.transform;
            go.SetActive(false);
        }

        // ───────────────────────── 착지 파동 ─────────────────────────

        IEnumerator Ripple(Vector3 pos, float square)
        {
            if (rippleMaterial == null) rippleMaterial = MarkerMeshes.CreateMaterial(rippleColor, 3000);
            var go = new GameObject("LandingRipple");
            go.AddComponent<MeshFilter>().sharedMesh = MarkerMeshes.Ring(0.42f, 0.5f);
            var r = go.AddComponent<MeshRenderer>();
            var mat = new Material(rippleMaterial);
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.transform.position = pos + Vector3.up * 0.012f;
            const float seconds = 0.6f;
            for (float t = 0f; t < 1f; t += Time.deltaTime / seconds)
            {
                float e = 1f - (1f - t) * (1f - t);
                go.transform.localScale = Vector3.one * square * Mathf.Lerp(0.5f, 1.3f, e);
                var c = rippleColor;
                c.a *= 1f - t;
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", c);
                yield return null;
            }
            Destroy(mat);
            Destroy(go);
        }

        void StopAll()
        {
            lastLine = null;
            StopThinking();
            StopTracking();
            pending = null;
            before = null;
        }
    }
}
