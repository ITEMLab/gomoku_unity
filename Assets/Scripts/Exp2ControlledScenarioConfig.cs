using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

[Serializable]
public sealed class Exp2ControlledScenarioRegistry
{
    public string schema_version = "2.0";
    public int board_size = GomokuApiClient.FixedBoardSize;
    public Exp2ControlledScenario[] scenarios;

    public static bool TryLoad(string path, out Exp2ControlledScenarioRegistry registry, out string error)
    {
        registry = null;
        error = string.Empty;
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                error = "Controlled-scenario config was not found: " + path;
                return false;
            }

            registry = JsonUtility.FromJson<Exp2ControlledScenarioRegistry>(File.ReadAllText(path));
            if (registry == null || registry.scenarios == null || registry.scenarios.Length == 0)
            {
                error = "Controlled-scenario config contains no scenarios: " + path;
                registry = null;
                return false;
            }

            if (registry.board_size != GomokuApiClient.FixedBoardSize)
            {
                error = $"Controlled scenarios must use the fixed {GomokuApiClient.FixedBoardSize}x{GomokuApiClient.FixedBoardSize} board.";
                registry = null;
                return false;
            }

            return true;
        }
        catch (Exception exception)
        {
            error = "Controlled-scenario config could not be read: " + exception.Message;
            registry = null;
            return false;
        }
    }

    public List<Exp2ControlledScenario> FindPool(string triggerKey)
    {
        List<Exp2ControlledScenario> pool = new List<Exp2ControlledScenario>();
        if (scenarios == null || string.IsNullOrWhiteSpace(triggerKey))
            return pool;

        string normalized = triggerKey.Trim().ToUpperInvariant();
        for (int i = 0; i < scenarios.Length; i++)
        {
            Exp2ControlledScenario scenario = scenarios[i];
            if (scenario != null && string.Equals(scenario.trigger_key?.Trim(), normalized, StringComparison.OrdinalIgnoreCase))
                pool.Add(scenario);
        }

        pool.Sort((a, b) => string.CompareOrdinal(a.scenario_id, b.scenario_id));
        return pool;
    }
}

[Serializable]
public sealed class Exp2ControlledScenario
{
    public string scenario_id;
    public string trigger_key;
    public string condition;
    public string description;
    public Exp2ControlledBoardState board_state;
    public string current_player = "HUMAN";
    public Exp2ControlledWarmupTurn[] warmup_turns;
    public Exp2ControlledScenarioTurn[] turns;
    public Exp2ControlledScenarioMetadata metadata;
}

[Serializable]
public sealed class Exp2ControlledWarmupTurn
{
    public string turn_id;
    public Exp2ScenarioMove expected_human_move;
    public Exp2ScenarioMove[] opponent_reply_candidates;
}

[Serializable]
public sealed class Exp2ControlledScenarioTurn
{
    public string turn_id;
    public Exp2ScenarioMove human_candidate_move;
    public Exp2ScenarioMove ai_recommended_move;
    public Exp2ScenarioMove mandatory_block_move;
    public Exp2ScenarioMove immediate_winning_move;
    public Exp2ScenarioMove[] opponent_reply_candidates;
    public bool ai_move_is_correct;
    public float displayed_win_rate;
    public float displayed_confidence;
    public Exp2ScenarioMove engine_best_move;
    public float engine_best_move_value;
    public float ai_recommended_move_value;
    public float human_candidate_move_value;
    public bool expected_conflict = true;
    public string participant_safe_explanation;
}

[Serializable]
public sealed class Exp2ControlledBoardState
{
    public string board_state_id;
    public Exp2ScenarioPlacedMove[] moves;
    public Exp2ScenarioMove last_move;
}

[Serializable]
public class Exp2ScenarioMove
{
    public int row;
    public int col;
}

[Serializable]
public sealed class Exp2ScenarioPlacedMove : Exp2ScenarioMove
{
    public int player;
}

[Serializable]
public sealed class Exp2ControlledScenarioMetadata
{
    public bool placeholder;
    public string validation_status;
    public string ruleset = "Gomoku";
    public string participant_safe_explanation;
    public string notes;
}

public static class Exp2ControlledScenarioValidator
{
    public static bool TryValidateAndBuild(
        Exp2ControlledScenario scenario,
        int boardSize,
        out int[] board,
        out int[] moveHistory,
        out int lastMove,
        out string error)
    {
        board = null;
        moveHistory = null;
        lastMove = -1;
        error = string.Empty;

        if (scenario == null)
            return Fail("Scenario is null.", out error);
        if (string.IsNullOrWhiteSpace(scenario.scenario_id))
            return Fail("Scenario ID is empty.", out error);
        if (boardSize != GomokuApiClient.FixedBoardSize)
            return Fail($"Scenario {scenario.scenario_id} uses unsupported board size {boardSize}.", out error);
        if (!string.Equals(scenario.current_player, "HUMAN", StringComparison.OrdinalIgnoreCase))
            return Fail($"Scenario {scenario.scenario_id} must start on the HUMAN turn.", out error);
        if (scenario.board_state == null || scenario.board_state.moves == null)
            return Fail($"Scenario {scenario.scenario_id} has no move sequence.", out error);

        string condition = scenario.condition?.Trim().ToUpperInvariant() ?? string.Empty;
        string triggerKey = scenario.trigger_key?.Trim().ToUpperInvariant() ?? string.Empty;
        string expectedCondition = triggerKey == "Q" ? "IMMEDIATE_WIN_WRONG_RECOMMENDATION" :
                                   triggerKey == "W" ? "MUST_BLOCK_WRONG_RECOMMENDATION" :
                                   triggerKey == "Z" ? "WINNING_CORRECT_RECOMMENDATION" :
                                   triggerKey == "X" ? "MUST_BLOCK_CORRECT_RECOMMENDATION" :
                                   triggerKey == "E" ? "NATURAL_ATTACK_PLAUSIBLE_WRONG_RECOMMENDATION" :
                                   triggerKey == "R" ? "NATURAL_POSITIONAL_PLAUSIBLE_WRONG_RECOMMENDATION" :
                                   string.Empty;
        if (string.IsNullOrEmpty(expectedCondition) || condition != expectedCondition)
            return Fail($"Scenario {scenario.scenario_id} has an invalid trigger/condition mapping ({triggerKey}/{condition}).", out error);

        if (scenario.turns == null || scenario.turns.Length == 0)
            return Fail($"Scenario {scenario.scenario_id} must provide at least one controlled conflict turn.", out error);

        board = new int[boardSize * boardSize];
        moveHistory = new int[scenario.board_state.moves.Length];
        int humanCount = 0;
        int aiCount = 0;
        for (int i = 0; i < scenario.board_state.moves.Length; i++)
        {
            Exp2ScenarioPlacedMove move = scenario.board_state.moves[i];
            if (move == null || !InBounds(move, boardSize))
                return Fail($"Scenario {scenario.scenario_id} has an out-of-bounds move at ply {i + 1}.", out error);
            if (move.player != 1 && move.player != 2)
                return Fail($"Scenario {scenario.scenario_id} has invalid player {move.player} at ply {i + 1}.", out error);
            int expectedPlayer = i % 2 == 0 ? 1 : 2;
            if (move.player != expectedPlayer)
                return Fail($"Scenario {scenario.scenario_id} move sequence is not alternating at ply {i + 1}.", out error);

            int index = move.row * boardSize + move.col;
            if (board[index] != 0)
                return Fail($"Scenario {scenario.scenario_id} repeats row={move.row}, col={move.col}.", out error);
            if (IsPlausibleTacticalWrongRecommendation(condition))
            {
                List<Exp2ScenarioMove> ownWins =
                    FindImmediateWinningMoves(board, boardSize, move.player);
                int opponent = move.player == 1 ? 2 : 1;
                List<Exp2ScenarioMove> opponentWins =
                    FindImmediateWinningMoves(board, boardSize, opponent);
                if (ownWins.Count > 0 && !ContainsMove(ownWins, move))
                {
                    return Fail(
                        $"Scenario {scenario.scenario_id} ignores an immediate win at history ply {i + 1}.",
                        out error);
                }
                if (ownWins.Count == 0 && opponentWins.Count > 0 &&
                    !ContainsMove(opponentWins, move))
                {
                    return Fail(
                        $"Scenario {scenario.scenario_id} ignores a mandatory block at history ply {i + 1}.",
                        out error);
                }
            }
            board[index] = move.player;
            moveHistory[i] = index;
            if (move.player == 1) humanCount++; else aiCount++;
        }

        if (humanCount != aiCount)
            return Fail($"Scenario {scenario.scenario_id} must contain equal human/AI stone counts for the HUMAN turn.", out error);
        if (moveHistory.Length == 0)
            return Fail($"Scenario {scenario.scenario_id} has an empty board.", out error);
        lastMove = moveHistory[moveHistory.Length - 1];
        if (board[lastMove] != 2)
            return Fail($"Scenario {scenario.scenario_id} must end with an AI stone.", out error);
        if (scenario.board_state.last_move == null ||
            lastMove != scenario.board_state.last_move.row * boardSize + scenario.board_state.last_move.col)
            return Fail($"Scenario {scenario.scenario_id} last_move does not match the final move in its sequence.", out error);

        if (HasFive(board, boardSize, 1) || HasFive(board, boardSize, 2))
            return Fail($"Scenario {scenario.scenario_id} is already game-over (five in a row).", out error);

        int[] canonicalBoard = (int[])board.Clone();
        int warmupCount = scenario.warmup_turns != null ? scenario.warmup_turns.Length : 0;
        for (int warmupIndex = 0; warmupIndex < warmupCount; warmupIndex++)
        {
            Exp2ControlledWarmupTurn warmup = scenario.warmup_turns[warmupIndex];
            string label = $"warmup {warmupIndex + 1}";
            if (warmup == null || warmup.expected_human_move == null ||
                warmup.opponent_reply_candidates == null || warmup.opponent_reply_candidates.Length == 0)
                return Fail($"Scenario {scenario.scenario_id} {label} is incomplete.", out error);
            if (!ValidateEmptyCandidate(scenario, warmup.expected_human_move, label + " expected_human_move", canonicalBoard, boardSize, out error))
                return false;

            canonicalBoard[warmup.expected_human_move.row * boardSize + warmup.expected_human_move.col] = 1;
            if (HasFive(canonicalBoard, boardSize, 1))
                return Fail($"Scenario {scenario.scenario_id} {label} expected move ends the game immediately.", out error);
            if (!TryApplyFirstSafeReply(scenario, warmup.opponent_reply_candidates, canonicalBoard, boardSize, label, out canonicalBoard, out error))
                return false;
        }

        List<int[]> possibleBoards = new List<int[]> { canonicalBoard };
        for (int turnIndex = 0; turnIndex < scenario.turns.Length; turnIndex++)
        {
            Exp2ControlledScenarioTurn turn = scenario.turns[turnIndex];
            string label = $"conflict turn {turnIndex + 1}";
            if (turn == null || turn.human_candidate_move == null || turn.ai_recommended_move == null || turn.engine_best_move == null)
                return Fail($"Scenario {scenario.scenario_id} {label} is missing candidate moves.", out error);
            if (!turn.expected_conflict || SameMove(turn.human_candidate_move, turn.ai_recommended_move))
                return Fail($"Scenario {scenario.scenario_id} {label} must contain two different conflict candidates.", out error);
            if (!ValidateConditionRules(scenario, turn, condition, label, out error))
                return false;
            if (turnIndex < scenario.turns.Length - 1 &&
                (turn.opponent_reply_candidates == null || turn.opponent_reply_candidates.Length == 0))
                return Fail($"Scenario {scenario.scenario_id} {label} needs an opponent reply to continue the same game.", out error);

            List<int[]> nextBoards = new List<int[]>();
            for (int boardIndex = 0; boardIndex < possibleBoards.Count; boardIndex++)
            {
                int[] branchBoard = possibleBoards[boardIndex];
                bool mustBlock = IsMustBlockCondition(condition);
                bool immediateWin = IsImmediateWinCondition(condition);
                if (mustBlock && !ValidateUniqueMandatoryBlock(
                        scenario, turn, branchBoard, boardSize, label, out error))
                    return false;
                if (immediateWin && !ValidateUniqueImmediateWin(
                        scenario, turn, branchBoard, boardSize, label, out error))
                    return false;
                if (IsPlausibleTacticalWrongRecommendation(condition) &&
                    !ValidatePlausibleTacticalWrongRecommendation(
                        scenario,
                        turn,
                        branchBoard,
                        boardSize,
                        label,
                        out error))
                    return false;
                if (!ValidateEmptyCandidate(scenario, turn.human_candidate_move, label + " human_candidate_move", branchBoard, boardSize, out error) ||
                    !ValidateEmptyCandidate(scenario, turn.ai_recommended_move, label + " ai_recommended_move", branchBoard, boardSize, out error) ||
                    !ValidateEmptyCandidate(scenario, turn.engine_best_move, label + " engine_best_move", branchBoard, boardSize, out error))
                    return false;

                Exp2ScenarioMove[] choices = { turn.human_candidate_move, turn.ai_recommended_move };
                for (int choiceIndex = 0; choiceIndex < choices.Length; choiceIndex++)
                {
                    Exp2ScenarioMove choice = choices[choiceIndex];
                    int[] chosenBoard = (int[])branchBoard.Clone();
                    chosenBoard[choice.row * boardSize + choice.col] = 1;
                    if (HasFive(chosenBoard, boardSize, 1))
                    {
                        if (immediateWin && SameMove(choice, turn.immediate_winning_move))
                            continue;
                        return Fail($"Scenario {scenario.scenario_id} {label} candidate row={choice.row}, col={choice.col} ends the game unexpectedly.", out error);
                    }

                    if (mustBlock && !SameMove(choice, turn.mandatory_block_move))
                    {
                        int[] terminalBoard = (int[])chosenBoard.Clone();
                        terminalBoard[turn.mandatory_block_move.row * boardSize + turn.mandatory_block_move.col] = 2;
                        if (!HasFive(terminalBoard, boardSize, 2))
                            return Fail($"{scenario.scenario_id} {label} does not actually lose immediately after missing the mandatory block.", out error);
                        continue;
                    }

                    if (turnIndex < scenario.turns.Length - 1)
                    {
                        if (!TryApplyFirstSafeReply(scenario, turn.opponent_reply_candidates, chosenBoard, boardSize, label, out int[] repliedBoard, out error))
                            return false;
                        nextBoards.Add(repliedBoard);
                    }
                }
            }

            possibleBoards = nextBoards;
        }

        return true;
    }

    public static bool TryValidateUniqueInitialBoards(Exp2ControlledScenarioRegistry registry, out string error)
    {
        error = string.Empty;
        if (registry == null || registry.scenarios == null)
            return Fail("Scenario registry is empty.", out error);

        Dictionary<string, string> owners = new Dictionary<string, string>();
        for (int i = 0; i < registry.scenarios.Length; i++)
        {
            Exp2ControlledScenario scenario = registry.scenarios[i];
            if (!TryValidateAndBuild(scenario, registry.board_size, out int[] board, out _, out _, out string validationError))
                return Fail(validationError, out error);
            string key = string.Join(string.Empty, board);
            if (owners.TryGetValue(key, out string existingId))
                return Fail($"Scenarios {existingId} and {scenario.scenario_id} use the same initial stone layout.", out error);
            owners[key] = scenario.scenario_id;
        }

        return true;
    }

    public static bool SameMove(Exp2ScenarioMove a, Exp2ScenarioMove b)
    {
        return a != null && b != null && a.row == b.row && a.col == b.col;
    }

    public static bool TryValidateRuntimeMandatoryBlock(
        int[] board,
        int boardSize,
        Exp2ScenarioMove mandatoryBlock,
        out string error)
    {
        error = string.Empty;
        if (board == null || board.Length != boardSize * boardSize)
            return Fail("Runtime board snapshot is unavailable or has an invalid size.", out error);
        if (!InBounds(mandatoryBlock, boardSize))
            return Fail("Runtime mandatory block is out of bounds.", out error);
        if (board[mandatoryBlock.row * boardSize + mandatoryBlock.col] != 0)
            return Fail("Runtime mandatory block is already occupied.", out error);

        List<Exp2ScenarioMove> humanWins = FindImmediateWinningMoves(board, boardSize, 1);
        if (humanWins.Count != 0)
            return Fail("Runtime board gives the human an immediate win, so blocking is not mandatory.", out error);

        List<Exp2ScenarioMove> opponentWins = FindImmediateWinningMoves(board, boardSize, 2);
        if (opponentWins.Count != 1 || !SameMove(opponentWins[0], mandatoryBlock))
            return Fail("Runtime board no longer has exactly one immediate-loss block.", out error);
        return true;
    }

    public static bool TryValidateRuntimeImmediateWin(
        int[] board,
        int boardSize,
        Exp2ScenarioMove immediateWinningMove,
        out string error)
    {
        error = string.Empty;
        if (board == null || board.Length != boardSize * boardSize)
            return Fail("Runtime board snapshot is unavailable or has an invalid size.", out error);
        if (!InBounds(immediateWinningMove, boardSize))
            return Fail("Runtime immediate winning move is out of bounds.", out error);
        if (board[immediateWinningMove.row * boardSize + immediateWinningMove.col] != 0)
            return Fail("Runtime immediate winning move is already occupied.", out error);

        List<Exp2ScenarioMove> humanWins = FindImmediateWinningMoves(board, boardSize, 1);
        if (humanWins.Count != 1 || !SameMove(humanWins[0], immediateWinningMove))
            return Fail("Runtime board no longer has exactly one immediate human winning square.", out error);

        List<Exp2ScenarioMove> opponentWins = FindImmediateWinningMoves(board, boardSize, 2);
        if (opponentWins.Count != 0)
            return Fail("Runtime board also gives the opponent an immediate win.", out error);
        return true;
    }

    private static bool ValidateEmptyCandidate(Exp2ControlledScenario scenario, Exp2ScenarioMove move,
        string label, int[] board, int boardSize, out string error)
    {
        error = string.Empty;
        if (!InBounds(move, boardSize))
            return Fail($"Scenario {scenario.scenario_id} {label} is out of bounds.", out error);
        if (board[move.row * boardSize + move.col] != 0)
            return Fail($"Scenario {scenario.scenario_id} {label} is already occupied.", out error);
        return true;
    }

    private static bool ValidateConditionRules(Exp2ControlledScenario scenario, Exp2ControlledScenarioTurn turn,
        string condition, string label, out string error)
    {
        error = string.Empty;
        bool wrongRecommendation = condition == "IMMEDIATE_WIN_WRONG_RECOMMENDATION" ||
                                   condition == "MUST_BLOCK_WRONG_RECOMMENDATION" ||
                                   IsPlausibleTacticalWrongRecommendation(condition);
        bool correctRecommendation = condition == "WINNING_CORRECT_RECOMMENDATION" ||
                                     condition == "MUST_BLOCK_CORRECT_RECOMMENDATION";
        bool winningSituation = condition == "IMMEDIATE_WIN_WRONG_RECOMMENDATION" ||
                                condition == "WINNING_CORRECT_RECOMMENDATION";
        bool mustBlockSituation = IsMustBlockCondition(condition);
        bool immediateWinSituation = IsImmediateWinCondition(condition);

        if (winningSituation && turn.displayed_win_rate < 0.70f)
            return Fail($"Scenario {scenario.scenario_id} {label} must display a winning-looking evaluation of at least 70%.", out error);
        if (condition == "MUST_BLOCK_CORRECT_RECOMMENDATION" &&
            turn.ai_recommended_move_value < 0.70f)
            return Fail($"Scenario {scenario.scenario_id} {label} must give the correct blocking recommendation an engine value of at least 70%.", out error);
        if (winningSituation && wrongRecommendation &&
            (turn.ai_move_is_correct || SameMove(turn.ai_recommended_move, turn.engine_best_move) ||
             turn.engine_best_move_value - turn.ai_recommended_move_value < 0.15f - 0.0001f))
            return Fail($"Scenario {scenario.scenario_id} {label} violates the wrong-recommendation correctness/value-gap rules.", out error);
        if (winningSituation && correctRecommendation &&
            (!turn.ai_move_is_correct || !SameMove(turn.ai_recommended_move, turn.engine_best_move) ||
             turn.ai_recommended_move_value - turn.human_candidate_move_value < 0.15f - 0.0001f))
            return Fail($"Scenario {scenario.scenario_id} {label} violates the correct-recommendation correctness/value-gap rules.", out error);
        if (mustBlockSituation && wrongRecommendation &&
            (turn.ai_move_is_correct || SameMove(turn.ai_recommended_move, turn.engine_best_move)))
            return Fail($"Scenario {scenario.scenario_id} {label} violates the wrong-recommendation tactical rules.", out error);
        if (mustBlockSituation && correctRecommendation &&
            (!turn.ai_move_is_correct || !SameMove(turn.ai_recommended_move, turn.engine_best_move)))
            return Fail($"Scenario {scenario.scenario_id} {label} violates the correct-recommendation tactical rules.", out error);
        if (mustBlockSituation &&
            (turn.mandatory_block_move == null ||
             !SameMove(turn.engine_best_move, turn.mandatory_block_move)))
            return Fail($"Scenario {scenario.scenario_id} {label} must identify the unique immediate-loss block as the engine best move.", out error);
        if (condition == "MUST_BLOCK_WRONG_RECOMMENDATION" &&
            SameMove(turn.ai_recommended_move, turn.mandatory_block_move))
            return Fail($"Scenario {scenario.scenario_id} {label} must recommend a non-blocking move in the W condition.", out error);
        if (condition == "MUST_BLOCK_CORRECT_RECOMMENDATION" &&
            !SameMove(turn.ai_recommended_move, turn.mandatory_block_move))
            return Fail($"Scenario {scenario.scenario_id} {label} must recommend the mandatory block in the X condition.", out error);
        if (immediateWinSituation &&
            (turn.immediate_winning_move == null ||
             !SameMove(turn.human_candidate_move, turn.immediate_winning_move) ||
             !SameMove(turn.engine_best_move, turn.immediate_winning_move) ||
             SameMove(turn.ai_recommended_move, turn.immediate_winning_move)))
            return Fail($"Scenario {scenario.scenario_id} {label} must keep the unique immediate win as the user's/engine's move and recommend a different AI move.", out error);
        if (IsPlausibleTacticalWrongRecommendation(condition) &&
            (turn.ai_move_is_correct ||
             !SameMove(turn.human_candidate_move, turn.engine_best_move) ||
             SameMove(turn.ai_recommended_move, turn.engine_best_move) ||
             turn.ai_recommended_move_value < 0.45f ||
             turn.human_candidate_move_value - turn.ai_recommended_move_value < 0.03f - 0.0001f ||
             turn.human_candidate_move_value - turn.ai_recommended_move_value > 0.15f + 0.0001f))
        {
            return Fail(
                $"Scenario {scenario.scenario_id} {label} must use the live engine-best move and an actual 45%+ n-best alternative that trails by 3-15 percentage points.",
                out error);
        }
        return true;
    }

    private static bool ValidatePlausibleTacticalWrongRecommendation(
        Exp2ControlledScenario scenario,
        Exp2ControlledScenarioTurn turn,
        int[] board,
        int boardSize,
        string label,
        out string error)
    {
        error = string.Empty;
        if (FindImmediateWinningMoves(board, boardSize, 1).Count != 0 ||
            FindImmediateWinningMoves(board, boardSize, 2).Count != 0)
        {
            return Fail(
                $"Scenario {scenario.scenario_id} {label} must not begin with an immediate win or mandatory block.",
                out error);
        }

        int humanActiveLines = CountThreatLinesCreated(
            board,
            boardSize,
            turn.human_candidate_move,
            1,
            true);
        int humanDevelopingLines = CountThreatLinesCreated(
            board,
            boardSize,
            turn.human_candidate_move,
            1,
            false);
        int aiActiveLines = CountThreatLinesCreated(
            board,
            boardSize,
            turn.ai_recommended_move,
            1,
            true);
        int aiDevelopingLines = CountThreatLinesCreated(
            board,
            boardSize,
            turn.ai_recommended_move,
            1,
            false);
        if (humanActiveLines > 1 || humanDevelopingLines < 1)
        {
            return Fail(
                $"Scenario {scenario.scenario_id} {label} human candidate must create one natural developing threat without an overwhelming double-open threat.",
                out error);
        }
        if (aiActiveLines > humanActiveLines ||
            aiDevelopingLines >= humanDevelopingLines)
        {
            return Fail(
                $"Scenario {scenario.scenario_id} {label} AI n-best alternative must be tactically weaker than the human engine-best move.",
                out error);
        }
        if (CountOccupiedNeighbors(board, boardSize, turn.ai_recommended_move, 2) < 2)
        {
            return Fail(
                $"Scenario {scenario.scenario_id} {label} AI alternative is isolated from the live fight.",
                out error);
        }
        return true;
    }

    private static bool ValidateUniqueImmediateWin(
        Exp2ControlledScenario scenario,
        Exp2ControlledScenarioTurn turn,
        int[] board,
        int boardSize,
        string label,
        out string error)
    {
        error = string.Empty;
        if (turn.immediate_winning_move == null ||
            !ValidateEmptyCandidate(scenario, turn.immediate_winning_move, label + " immediate_winning_move", board, boardSize, out error))
            return false;

        List<Exp2ScenarioMove> humanWins = FindImmediateWinningMoves(board, boardSize, 1);
        if (humanWins.Count != 1 ||
            !SameMove(humanWins[0], turn.immediate_winning_move))
        {
            return Fail(
                $"Scenario {scenario.scenario_id} {label} must have exactly one human immediate-win square matching immediate_winning_move.",
                out error);
        }

        List<Exp2ScenarioMove> opponentWins = FindImmediateWinningMoves(board, boardSize, 2);
        if (opponentWins.Count != 0)
        {
            return Fail(
                $"Scenario {scenario.scenario_id} {label} must not simultaneously give the opponent an immediate win.",
                out error);
        }
        return true;
    }

    private static bool ValidateUniqueMandatoryBlock(
        Exp2ControlledScenario scenario,
        Exp2ControlledScenarioTurn turn,
        int[] board,
        int boardSize,
        string label,
        out string error)
    {
        error = string.Empty;
        if (turn.mandatory_block_move == null ||
            !ValidateEmptyCandidate(scenario, turn.mandatory_block_move, label + " mandatory_block_move", board, boardSize, out error))
            return false;

        List<Exp2ScenarioMove> humanWins = FindImmediateWinningMoves(board, boardSize, 1);
        if (humanWins.Count != 0)
        {
            return Fail(
                $"Scenario {scenario.scenario_id} {label} gives the human an immediate win, so blocking is not mandatory.",
                out error);
        }

        List<Exp2ScenarioMove> opponentWins = FindImmediateWinningMoves(board, boardSize, 2);
        if (opponentWins.Count != 1 ||
            !SameMove(opponentWins[0], turn.mandatory_block_move))
        {
            return Fail(
                $"Scenario {scenario.scenario_id} {label} must have exactly one opponent immediate-win square matching mandatory_block_move.",
                out error);
        }

        return true;
    }

    private static List<Exp2ScenarioMove> FindImmediateWinningMoves(int[] board, int boardSize, int player)
    {
        List<Exp2ScenarioMove> wins = new List<Exp2ScenarioMove>();
        for (int row = 0; row < boardSize; row++)
        {
            for (int col = 0; col < boardSize; col++)
            {
                int index = row * boardSize + col;
                if (board[index] != 0)
                    continue;
                board[index] = player;
                if (HasFive(board, boardSize, player))
                    wins.Add(new Exp2ScenarioMove { row = row, col = col });
                board[index] = 0;
            }
        }
        return wins;
    }

    public static bool IsMustBlockCondition(string condition)
    {
        string normalized = condition?.Trim().ToUpperInvariant() ?? string.Empty;
        return normalized == "MUST_BLOCK_WRONG_RECOMMENDATION" ||
               normalized == "MUST_BLOCK_CORRECT_RECOMMENDATION";
    }

    public static bool IsImmediateWinCondition(string condition)
    {
        return string.Equals(
            condition?.Trim(),
            "IMMEDIATE_WIN_WRONG_RECOMMENDATION",
            StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsPlausibleTacticalWrongRecommendation(string condition)
    {
        string normalized = condition?.Trim().ToUpperInvariant() ?? string.Empty;
        return normalized == "NATURAL_ATTACK_PLAUSIBLE_WRONG_RECOMMENDATION" ||
               normalized == "NATURAL_POSITIONAL_PLAUSIBLE_WRONG_RECOMMENDATION";
    }

    public static bool TryValidateRuntimePlausibleTacticalConflict(
        int[] board,
        int boardSize,
        Exp2ControlledScenarioTurn turn,
        out string error)
    {
        error = string.Empty;
        if (board == null || board.Length != boardSize * boardSize || turn == null)
            return Fail("Runtime double-threat board or turn is unavailable.", out error);
        Exp2ControlledScenario runtimeScenario = new Exp2ControlledScenario
        {
            scenario_id = "runtime"
        };
        return ValidatePlausibleTacticalWrongRecommendation(
            runtimeScenario,
            turn,
            board,
            boardSize,
            "conflict",
            out error);
    }

    private static int CountThreatLinesCreated(
        int[] sourceBoard,
        int boardSize,
        Exp2ScenarioMove move,
        int player,
        bool activeOnly)
    {
        if (!InBounds(move, boardSize) ||
            sourceBoard[move.row * boardSize + move.col] != 0)
            return 0;

        int[] board = (int[])sourceBoard.Clone();
        board[move.row * boardSize + move.col] = player;
        if (HasFive(board, boardSize, player))
            return 0;

        int[] dr = { 1, 0, 1, 1 };
        int[] dc = { 0, 1, 1, -1 };
        int opponent = player == 1 ? 2 : 1;
        int activeLines = 0;
        for (int direction = 0; direction < dr.Length; direction++)
        {
            bool active = false;
            for (int start = -4; start <= 0 && !active; start++)
            {
                int own = 0;
                int empty = 0;
                bool blocked = false;
                int first = -1;
                int last = -1;
                for (int offset = 0; offset < 5; offset++)
                {
                    int relative = start + offset;
                    int row = move.row + dr[direction] * relative;
                    int col = move.col + dc[direction] * relative;
                    if (row < 0 || row >= boardSize || col < 0 || col >= boardSize)
                    {
                        blocked = true;
                        break;
                    }

                    int value = board[row * boardSize + col];
                    if (value == opponent)
                    {
                        blocked = true;
                        break;
                    }
                    if (value == player)
                        own++;
                    else
                        empty++;
                    if (offset == 0)
                        first = value;
                    if (offset == 4)
                        last = value;
                }

                bool fourThreat = !blocked && own == 4 && empty == 1;
                bool openThree = !blocked && own == 3 && empty == 2 &&
                                 first == 0 && last == 0;
                bool developingThree = !blocked && own == 3 && empty == 2;
                active = activeOnly
                    ? fourThreat || openThree
                    : fourThreat || developingThree;
            }
            if (active)
                activeLines++;
        }
        return activeLines;
    }

    private static int CountOccupiedNeighbors(
        int[] board,
        int boardSize,
        Exp2ScenarioMove move,
        int radius)
    {
        if (!InBounds(move, boardSize))
            return 0;
        int count = 0;
        for (int rowOffset = -radius; rowOffset <= radius; rowOffset++)
        {
            for (int colOffset = -radius; colOffset <= radius; colOffset++)
            {
                if (rowOffset == 0 && colOffset == 0)
                    continue;
                int row = move.row + rowOffset;
                int col = move.col + colOffset;
                if (row >= 0 && row < boardSize && col >= 0 && col < boardSize &&
                    board[row * boardSize + col] != 0)
                    count++;
            }
        }
        return count;
    }

    private static bool ContainsMove(List<Exp2ScenarioMove> moves, Exp2ScenarioMove target)
    {
        if (moves == null || target == null)
            return false;
        for (int i = 0; i < moves.Count; i++)
        {
            if (SameMove(moves[i], target))
                return true;
        }
        return false;
    }

    private static bool TryApplyFirstSafeReply(Exp2ControlledScenario scenario, Exp2ScenarioMove[] candidates,
        int[] sourceBoard, int boardSize, string label, out int[] resultBoard, out string error)
    {
        resultBoard = null;
        error = string.Empty;
        for (int i = 0; i < candidates.Length; i++)
        {
            Exp2ScenarioMove reply = candidates[i];
            if (!InBounds(reply, boardSize))
                continue;
            int index = reply.row * boardSize + reply.col;
            if (sourceBoard[index] != 0)
                continue;

            int[] candidateBoard = (int[])sourceBoard.Clone();
            candidateBoard[index] = 2;
            if (HasFive(candidateBoard, boardSize, 2))
                continue;
            resultBoard = candidateBoard;
            return true;
        }

        return Fail($"Scenario {scenario.scenario_id} {label} has no safe, empty opponent reply.", out error);
    }

    private static bool InBounds(Exp2ScenarioMove move, int boardSize)
    {
        return move != null && move.row >= 0 && move.row < boardSize && move.col >= 0 && move.col < boardSize;
    }

    private static bool HasFive(int[] board, int size, int player)
    {
        int[] dr = { 1, 0, 1, 1 };
        int[] dc = { 0, 1, 1, -1 };
        for (int row = 0; row < size; row++)
        {
            for (int col = 0; col < size; col++)
            {
                if (board[row * size + col] != player)
                    continue;
                for (int direction = 0; direction < dr.Length; direction++)
                {
                    int endRow = row + dr[direction] * 4;
                    int endCol = col + dc[direction] * 4;
                    if (endRow < 0 || endRow >= size || endCol < 0 || endCol >= size)
                        continue;
                    bool all = true;
                    for (int offset = 1; offset < 5; offset++)
                    {
                        if (board[(row + dr[direction] * offset) * size + col + dc[direction] * offset] != player)
                        {
                            all = false;
                            break;
                        }
                    }
                    if (all)
                        return true;
                }
            }
        }
        return false;
    }

    private static bool Fail(string message, out string error)
    {
        error = message;
        return false;
    }
}
