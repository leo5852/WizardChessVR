using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using WizardChess.Core;
using WizardChess.DevTools;
using WizardChess.Player;

namespace WizardChess.EditorTools
{
    /// <summary>
    /// 메뉴 "WizardChess > 개발자 도구 (체스판 편집)".
    /// Play 전: 시작 배치를 편집해서 씬에 저장. Play 중: 판 바로 바꾸기, AI 수 직접 고르기, 내 수 바로 두기, 탑승 고르기·교체.
    /// </summary>
    public class DevBoardWindow : EditorWindow
    {
        const int Cell = 34;

        readonly char[,] grid = new char[8, 8];   // FEN 문자 (대문자 백, 소문자 흑), 빈 칸은 '\0'
        bool whiteToMove = true;
        string enPassant = "-";                    // 불러온 FEN의 앙파상 칸. 판을 직접 고치면 지운다
        char brush = 'Q';
        string fenInput = "";
        int presetIndex;
        string boardSquare = "e1";
        bool showPlayerMoves = true;
        Vector2 scroll;
        bool initialized;

        GUIStyle whiteStyle, blackStyle, emptyStyle;

        static readonly Color LightSquare = new Color(0.93f, 0.87f, 0.73f);
        static readonly Color DarkSquare = new Color(0.62f, 0.45f, 0.3f);
        static readonly Color WhitePieceBg = new Color(1f, 1f, 1f);
        static readonly Color BlackPieceBg = new Color(0.3f, 0.3f, 0.35f);

        [MenuItem("WizardChess/개발자 도구 (체스판 편집)")]
        static void Open()
        {
            GetWindow<DevBoardWindow>("체스판 개발자 도구");
        }

        void OnEnable()
        {
            if (initialized) return;
            LoadFen(DevBoardTools.StandardFen);
            initialized = true;
        }

        void OnInspectorUpdate()
        {
            if (Application.isPlaying) Repaint();   // AI 대기, 차례 변화 등을 바로 보여준다
        }

        // ───────────────────────── 화면 ─────────────────────────

        void OnGUI()
        {
            BuildStyles();
            scroll = EditorGUILayout.BeginScrollView(scroll);

            var tools = FindAnyObjectByType<DevBoardTools>();
            EditorGUILayout.LabelField(Application.isPlaying ? "실행 중: 판을 바로 바꿀 수 있어요" : "Play 전: 시작 배치를 정해요",
                EditorStyles.boldLabel);

            if (tools == null)
            {
                EditorGUILayout.HelpBox("이 씬에 DevBoardTools가 없어요.", MessageType.Warning);
                if (!Application.isPlaying && GUILayout.Button("이 씬에 개발자 도구 추가")) AddToolsToScene();
            }

            DrawPresets();
            EditorGUILayout.Space();
            DrawGrid();
            DrawPalette();

            int side = GUILayout.Toolbar(whiteToMove ? 0 : 1, new[] { "백 차례", "흑 차례" });
            if ((side == 0) != whiteToMove) { whiteToMove = side == 0; enPassant = "-"; }

            string fen = BuildFen();
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("FEN");
            EditorGUILayout.SelectableLabel(fen, EditorStyles.textField, GUILayout.Height(EditorGUIUtility.singleLineHeight));
            EditorGUILayout.BeginHorizontal();
            fenInput = EditorGUILayout.TextField(fenInput);
            if (GUILayout.Button("FEN 불러오기", GUILayout.Width(90))) LoadFen(fenInput);
            EditorGUILayout.EndHorizontal();

            bool valid = DevBoardTools.TryParseFen(fen, out _, out string error);
            if (!valid) EditorGUILayout.HelpBox(error, MessageType.Error);

            EditorGUILayout.Space();
            if (tools != null)
            {
                if (Application.isPlaying) DrawPlayMode(tools, fen, valid);
                else DrawEditMode(tools, fen, valid);
            }

            EditorGUILayout.EndScrollView();
        }

        void DrawPresets()
        {
            var names = new string[DevBoardPresets.All.Length];
            for (int i = 0; i < names.Length; i++) names[i] = DevBoardPresets.All[i].Name;

            EditorGUILayout.BeginHorizontal();
            presetIndex = EditorGUILayout.Popup("프리셋", presetIndex, names);
            if (GUILayout.Button("불러오기", GUILayout.Width(70))) LoadFen(DevBoardPresets.All[presetIndex].Fen);
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.LabelField(DevBoardPresets.All[presetIndex].Note, EditorStyles.wordWrappedMiniLabel);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("표준 배치")) LoadFen(DevBoardTools.StandardFen);
            if (GUILayout.Button("킹만 남기기")) LoadFen("4k3/8/8/8/8/8/8/4K3 w - - 0 1");
            EditorGUILayout.EndHorizontal();
        }

        void DrawGrid()
        {
            for (int y = 7; y >= 0; y--)
            {
                EditorGUILayout.BeginHorizontal();
                GUILayout.Label((y + 1).ToString(), GUILayout.Width(14), GUILayout.Height(Cell));
                for (int x = 0; x < 8; x++)
                {
                    char c = grid[x, y];
                    Color prev = GUI.backgroundColor;
                    GUIStyle style;
                    if (c == '\0')
                    {
                        GUI.backgroundColor = (x + y) % 2 == 0 ? DarkSquare : LightSquare;
                        style = emptyStyle;
                    }
                    else
                    {
                        bool white = char.IsUpper(c);
                        GUI.backgroundColor = white ? WhitePieceBg : BlackPieceBg;
                        style = white ? whiteStyle : blackStyle;
                    }
                    string label = c == '\0' ? "" : char.ToUpper(c).ToString();
                    if (GUILayout.Button(label, style, GUILayout.Width(Cell), GUILayout.Height(Cell))) Paint(x, y);
                    GUI.backgroundColor = prev;
                }
                EditorGUILayout.EndHorizontal();
            }

            EditorGUILayout.BeginHorizontal();
            GUILayout.Label("", GUILayout.Width(14));
            for (int x = 0; x < 8; x++)
                GUILayout.Label(((char)('a' + x)).ToString(), EditorStyles.centeredGreyMiniLabel, GUILayout.Width(Cell));
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.LabelField("K 킹 · Q 퀸 · R 룩 · B 비숍 · N 나이트 · P 폰 · 같은 기물을 다시 누르면 지워져요",
                EditorStyles.wordWrappedMiniLabel);
        }

        void DrawPalette()
        {
            DrawBrushRow("백", "KQRBNP");
            DrawBrushRow("흑", "kqrbnp");
            EditorGUILayout.BeginHorizontal();
            Color prev = GUI.backgroundColor;
            if (brush == ' ') GUI.backgroundColor = Color.yellow;
            if (GUILayout.Button("지우개", GUILayout.Height(22))) brush = ' ';
            GUI.backgroundColor = prev;
            if (GUILayout.Button("판 비우기", GUILayout.Height(22)))
            {
                System.Array.Clear(grid, 0, grid.Length);
                enPassant = "-";
            }
            EditorGUILayout.EndHorizontal();
        }

        void DrawBrushRow(string label, string pieces)
        {
            EditorGUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(20));
            foreach (char c in pieces)
            {
                Color prev = GUI.backgroundColor;
                GUI.backgroundColor = brush == c ? Color.yellow : (char.IsUpper(c) ? WhitePieceBg : BlackPieceBg);
                if (GUILayout.Button(char.ToUpper(c).ToString(), char.IsUpper(c) ? whiteStyle : blackStyle,
                        GUILayout.Width(30), GUILayout.Height(24)))
                    brush = c;
                GUI.backgroundColor = prev;
            }
            EditorGUILayout.EndHorizontal();
        }

        void DrawEditMode(DevBoardTools tools, string fen, bool valid)
        {
            var so = new SerializedObject(tools);
            var pFen = so.FindProperty("startFen");
            var pManual = so.FindProperty("manualAI");

            string current = string.IsNullOrWhiteSpace(pFen.stringValue) ? "표준 배치" : pFen.stringValue;
            EditorGUILayout.LabelField("씬의 시작 배치", current, EditorStyles.wordWrappedLabel);

            EditorGUILayout.BeginHorizontal();
            GUI.enabled = valid;
            if (GUILayout.Button("이 배치로 게임 시작", GUILayout.Height(26)))
            {
                pFen.stringValue = fen == DevBoardTools.StandardFen ? "" : fen;
                so.ApplyModifiedProperties();
                EditorSceneManager.MarkSceneDirty(tools.gameObject.scene);
            }
            GUI.enabled = true;
            if (GUILayout.Button("표준 배치로 되돌리기", GUILayout.Height(26)))
            {
                pFen.stringValue = "";
                so.ApplyModifiedProperties();
                EditorSceneManager.MarkSceneDirty(tools.gameObject.scene);
            }
            EditorGUILayout.EndHorizontal();
            if (GUILayout.Button("씬의 시작 배치를 판에 불러오기"))
                LoadFen(string.IsNullOrWhiteSpace(pFen.stringValue) ? DevBoardTools.StandardFen : pFen.stringValue);

            bool manual = EditorGUILayout.ToggleLeft("AI 수를 직접 고르기 (Play 중 F10으로도 전환)", pManual.boolValue);
            if (manual != pManual.boolValue)
            {
                pManual.boolValue = manual;
                so.ApplyModifiedProperties();
                EditorSceneManager.MarkSceneDirty(tools.gameObject.scene);
            }
            EditorGUILayout.HelpBox("씬을 저장(Ctrl+S)해야 다음 Play에도 유지돼요.", MessageType.Info);
        }

        void DrawPlayMode(DevBoardTools tools, string fen, bool valid)
        {
            if (!tools.IsReady)
            {
                EditorGUILayout.HelpBox(tools.LastError ?? "개발자 도구가 준비되지 않았어요", MessageType.Error);
                return;
            }
            GameFlow flow = tools.Flow;

            EditorGUILayout.BeginHorizontal();
            GUI.enabled = valid;
            if (GUILayout.Button("지금 판에 적용", GUILayout.Height(26))) tools.ApplyFen(fen);
            GUI.enabled = true;
            if (GUILayout.Button("현재 게임 판 가져오기", GUILayout.Height(26))) LoadFen(flow.ToFen());
            if (GUILayout.Button("시작 배치로 리셋 (F11)", GUILayout.Height(26)))
                tools.ApplyFen(string.IsNullOrWhiteSpace(tools.StartFen) ? DevBoardTools.StandardFen : tools.StartFen);
            EditorGUILayout.EndHorizontal();
            if (!string.IsNullOrEmpty(tools.LastError)) EditorGUILayout.HelpBox(tools.LastError, MessageType.Warning);

            // 상태
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("진행 상황", EditorStyles.boldLabel);
            string turn = (flow.SideToMove == PieceColor.White ? "백" : "흑") + (flow.SideToMove == flow.PlayerColor ? " (나)" : " (AI)");
            string state = flow.IsGameOver ? "게임 종료: " + flow.Result : (flow.IsBusy ? "진행 중" : "입력 대기");
            EditorGUILayout.LabelField("차례", turn + " · " + state);

            // AI 수동 모드
            bool manual = EditorGUILayout.ToggleLeft("AI 수를 직접 고르기 (F10)", tools.ManualAIMode);
            if (manual != tools.ManualAIMode) tools.ManualAIMode = manual;

            ManualAI ai = tools.ManualAI;
            if (ai != null && ai.IsWaiting && ai.PendingBoard != null)
            {
                EditorGUILayout.HelpBox("AI 차례예요. AI가 둘 수를 고르세요.", MessageType.Info);
                if (GUILayout.Button("AI에게 맡기기")) ai.Delegate();
                DrawMoveButtons(ai.PendingBoard, ai.PendingBoard.GetLegalMoves(), m => ai.Submit(m));
            }

            // 내 수 바로 두기 (헤드셋 없이 진행할 때)
            if (flow.IsPlayerTurn)
            {
                showPlayerMoves = EditorGUILayout.Foldout(showPlayerMoves, "내 수 바로 두기", true);
                if (showPlayerMoves) DrawMoveButtons(flow.GetBoardSnapshot(), flow.GetLegalMoves(), m => flow.TrySubmitPlayerMove(m));
            }

            // 탑승 테스트
            PlayerBoarding boarding = tools.Boarding;
            if (boarding != null)
            {
                EditorGUILayout.Space();
                EditorGUILayout.LabelField("탑승", EditorStyles.boldLabel);
                string status = boarding.IsSelecting
                    ? (boarding.CurrentSelectReason == PlayerBoarding.SelectReason.Initial ? "탑승 기물 고르는 중" : "갈아탈 기물 고르는 중")
                    : boarding.IsBoarded
                        ? PlayerBoarding.KoreanName(boarding.BoardedType) + " " + Board.SquareName(boarding.BoardedX, boarding.BoardedY)
                        : "탑승 안 함";
                status += boarding.IsTransitioning ? " (전환 중)" : "";
                status += boarding.SwapUsedThisTurn ? " · 이번 턴 교체 사용함" : "";
                status += boarding.RefitPending ? " · 보드 맞추기 대기" : "";
                EditorGUILayout.LabelField("상태", status);
                if (boarding.Placer != null && boarding.Placer.IsPlaced)
                {
                    PlayArea a = boarding.Placer.Area;
                    EditorGUILayout.LabelField("보드", "영역 " + a.Width.ToString("0.00") + "×" + a.Depth.ToString("0.00") + "m ("
                        + (a.FromDevice ? "기기 경계" : "대체 크기") + "), 칸 " + (boarding.Placer.SquareSize * 100f).ToString("0") + "cm");
                }

                EditorGUILayout.BeginHorizontal();
                boardSquare = EditorGUILayout.TextField("칸 (예: e4)", boardSquare);
                bool parsed = TryParseSquare(boardSquare, out int bx, out int by);
                if (GUILayout.Button("고르기/교체", GUILayout.Width(80)) && parsed)
                {
                    // 고르는 중이면 그 칸을 고른 것처럼, 아니면 탑승 교체 규칙(턴당 1회)대로
                    bool ok = boarding.IsSelecting ? boarding.TryBoard(bx, by) : boarding.TrySwap(bx, by);
                    if (!ok) Debug.LogWarning("[WizardChess 개발자 도구] 탑승 불가: "
                                              + (boarding.IsSelecting ? "후보가 아닌 칸" : boarding.WhyCannotSwap(bx, by)));
                }
                if (GUILayout.Button("강제 탑승", GUILayout.Width(70)) && parsed && !boarding.DebugForceBoard(bx, by))
                    Debug.LogWarning("[WizardChess 개발자 도구] 강제 탑승 불가: 내 기물(폰 제외)이 아니거나 전환 중");
                EditorGUILayout.EndHorizontal();
            }
        }

        void DrawMoveButtons(Board board, IReadOnlyList<Move> moves, System.Action<Move> onClick)
        {
            const int perRow = 5;
            int i = 0;
            EditorGUILayout.BeginHorizontal();
            foreach (Move m in moves)
            {
                if (i > 0 && i % perRow == 0)
                {
                    EditorGUILayout.EndHorizontal();
                    EditorGUILayout.BeginHorizontal();
                }
                if (GUILayout.Button(MoveLabel(board, m), GUILayout.Height(20)))
                {
                    onClick(m);
                    GUIUtility.ExitGUI();   // 클릭으로 상태가 바뀌었으므로 이번 그리기는 여기서 끝낸다
                }
                i++;
            }
            EditorGUILayout.EndHorizontal();
        }

        static string MoveLabel(Board board, Move m)
        {
            Piece p = board[m.FromX, m.FromY];
            bool capture = m.IsEnPassant || !board[m.ToX, m.ToY].IsEmpty;
            string s = Board.PieceChar(p.Type) + " " + Board.SquareName(m.FromX, m.FromY)
                       + (capture ? "x" : "→") + Board.SquareName(m.ToX, m.ToY);
            if (m.Promotion != PieceType.None) s += "=" + Board.PieceChar(m.Promotion);
            if (m.IsCastle) s += " (캐슬링)";
            return s;
        }

        // ───────────────────────── 편집 ─────────────────────────

        void Paint(int x, int y)
        {
            if (brush == ' ' || grid[x, y] == brush) grid[x, y] = '\0';
            else grid[x, y] = brush;
            enPassant = "-";
        }

        void LoadFen(string fen)
        {
            if (string.IsNullOrWhiteSpace(fen)) return;
            Board b;
            try
            {
                b = Board.FromFen(fen.Trim());
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[WizardChess 개발자 도구] FEN을 읽지 못했어요: " + e.Message);
                return;
            }

            for (int x = 0; x < 8; x++)
                for (int y = 0; y < 8; y++)
                {
                    Piece p = b[x, y];
                    if (p.IsEmpty) { grid[x, y] = '\0'; continue; }
                    char c = Board.PieceChar(p.Type);
                    grid[x, y] = p.Color == PieceColor.White ? c : char.ToLower(c);
                }
            whiteToMove = b.SideToMove == PieceColor.White;
            string[] parts = fen.Trim().Split(' ');
            enPassant = parts.Length > 3 ? parts[3] : "-";
            fenInput = "";
            GUI.FocusControl(null);
        }

        /// <summary>판 그림에서 FEN을 만든다. 캐슬링 권리는 킹·룩이 처음 자리에 있으면 준다.</summary>
        string BuildFen()
        {
            var sb = new System.Text.StringBuilder();
            for (int y = 7; y >= 0; y--)
            {
                int empty = 0;
                for (int x = 0; x < 8; x++)
                {
                    char c = grid[x, y];
                    if (c == '\0') { empty++; continue; }
                    if (empty > 0) { sb.Append(empty); empty = 0; }
                    sb.Append(c);
                }
                if (empty > 0) sb.Append(empty);
                if (y > 0) sb.Append('/');
            }

            string castling = "";
            if (grid[4, 0] == 'K' && grid[7, 0] == 'R') castling += "K";
            if (grid[4, 0] == 'K' && grid[0, 0] == 'R') castling += "Q";
            if (grid[4, 7] == 'k' && grid[7, 7] == 'r') castling += "k";
            if (grid[4, 7] == 'k' && grid[0, 7] == 'r') castling += "q";
            if (castling.Length == 0) castling = "-";

            return sb + (whiteToMove ? " w " : " b ") + castling + " " + enPassant + " 0 1";
        }

        static bool TryParseSquare(string s, out int x, out int y)
        {
            x = y = -1;
            if (string.IsNullOrEmpty(s) || s.Trim().Length != 2) return false;
            s = s.Trim().ToLower();
            x = s[0] - 'a';
            y = s[1] - '1';
            return x >= 0 && x < 8 && y >= 0 && y < 8;
        }

        void AddToolsToScene()
        {
            var go = GameObject.Find("PlayerExperience");
            if (go == null)
            {
                go = new GameObject("DevTools");
                Undo.RegisterCreatedObjectUndo(go, "개발자 도구 추가");
            }
            Undo.AddComponent<DevBoardTools>(go);
            EditorSceneManager.MarkSceneDirty(go.scene);
        }

        void BuildStyles()
        {
            if (whiteStyle != null) return;
            whiteStyle = new GUIStyle(GUI.skin.button) { fontStyle = FontStyle.Bold, fontSize = 15 };
            whiteStyle.normal.textColor = whiteStyle.hover.textColor = whiteStyle.active.textColor = Color.black;
            blackStyle = new GUIStyle(whiteStyle);
            blackStyle.normal.textColor = blackStyle.hover.textColor = blackStyle.active.textColor = Color.white;
            emptyStyle = new GUIStyle(GUI.skin.button);
        }
    }
}
