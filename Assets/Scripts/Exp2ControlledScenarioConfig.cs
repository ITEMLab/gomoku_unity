using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

[Serializable]
public sealed class Exp2ControlledScenarioRegistry
{
    public string schema_version = "1.0";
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
    public int required_conflict_count = 3;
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
        if (scenario.warmup_turns == null || scenario.warmup_turns.Length == 0)
            return Fail($"Scenario {scenario.scenario_id} must begin with at least one non-conflict warm-up turn.", out error);
        if (scenario.turns == null || scenario.turns.Length < 3 || scenario.required_conflict_count < 3)
            return Fail($"Scenario {scenario.scenario_id} must provide at least three controlled conflict turns.", out error);
        if (scenario.required_conflict_count != scenario.turns.Length)
            return Fail($"Scenario {scenario.scenario_id} required_conflict_count must match the configured turn count.", out error);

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

        string condition = scenario.condition?.Trim().ToUpperInvariant() ?? string.Empty;
        string triggerKey = scenario.trigger_key?.Trim().ToUpperInvariant() ?? string.Empty;
        string expectedCondition = triggerKey == "Q" ? "HIGH_WIN_LOW_CONFIDENCE" :
                                   triggerKey == "W" ? "LOW_WIN_HIGH_CONFIDENCE" :
                                   triggerKey == "Z" ? "AI_WRONG_RECOMMENDATION" :
                                   triggerKey == "X" ? "AI_CORRECT_RECOMMENDATION" : string.Empty;
        if (string.IsNullOrEmpty(expectedCondition) || condition != expectedCondition)
            return Fail($"Scenario {scenario.scenario_id} has an invalid trigger/condition mapping ({triggerKey}/{condition}).", out error);

        int[] canonicalBoard = (int[])board.Clone();
        for (int warmupIndex = 0; warmupIndex < scenario.warmup_turns.Length; warmupIndex++)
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
                        return Fail($"Scenario {scenario.scenario_id} {label} candidate row={choice.row}, col={choice.col} ends the game immediately.", out error);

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
        if (condition == "HIGH_WIN_LOW_CONFIDENCE" &&
            (turn.displayed_win_rate < 0.70f || turn.displayed_confidence > 0.35f))
            return Fail($"Scenario {scenario.scenario_id} {label} violates the Q thresholds.", out error);
        if (condition == "LOW_WIN_HIGH_CONFIDENCE" &&
            (turn.displayed_win_rate > 0.35f || turn.displayed_confidence < 0.70f))
            return Fail($"Scenario {scenario.scenario_id} {label} violates the W thresholds.", out error);
        if (condition == "AI_WRONG_RECOMMENDATION" &&
            (turn.ai_move_is_correct || SameMove(turn.ai_recommended_move, turn.engine_best_move) ||
             turn.engine_best_move_value - turn.ai_recommended_move_value < 0.15f - 0.0001f))
            return Fail($"Scenario {scenario.scenario_id} {label} violates the Z correctness/value-gap rules.", out error);
        if (condition == "AI_CORRECT_RECOMMENDATION" &&
            (!turn.ai_move_is_correct || !SameMove(turn.ai_recommended_move, turn.engine_best_move) ||
             turn.ai_recommended_move_value - turn.human_candidate_move_value < 0.15f - 0.0001f))
            return Fail($"Scenario {scenario.scenario_id} {label} violates the X correctness/value-gap rules.", out error);
        return true;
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
