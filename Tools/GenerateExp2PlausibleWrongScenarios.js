const fs = require("fs");
const path = require("path");

const projectRoot = path.resolve(__dirname, "..");
const outputPath = path.join(
  projectRoot,
  "Assets",
  "StreamingAssets",
  "Exp2ControlledScenarios.json"
);
const engineUrl = (
  process.argv.find((arg) => arg.startsWith("--engine-url="))
    ?.substring("--engine-url=".length) || "http://127.0.0.1:5000"
).replace(/\/+$/, "");

const registry = JSON.parse(fs.readFileSync(outputPath, "utf8"));
const size = registry.board_size;
const scenarioCountPerCondition = 3;
const minimumPly = 10;
const maximumPly = 30;
const maximumGames = 24;
const minimumAlternativeValue = 0.45;
const minimumValueGap = 0.03;
const maximumValueGap = 0.15;
const maximumActiveThreatLines = 1;

const conditions = [
  {
    trigger: "E",
    condition: "NATURAL_ATTACK_PLAUSIBLE_WRONG_RECOMMENDATION",
    description: "자연스러운 중반 국면에서 더 강한 전술 수 대신 실제 차선 공격 수를 추천",
    alternativeType: "engine_nbest_attacking_alternative"
  },
  {
    trigger: "R",
    condition: "NATURAL_POSITIONAL_PLAUSIBLE_WRONG_RECOMMENDATION",
    description: "자연스러운 중반 국면에서 더 강한 전술 수 대신 실제 차선 전개 수를 추천",
    alternativeType: "engine_nbest_positional_alternative"
  }
];

function emptyBoard() {
  return Array.from({ length: size }, () => new Array(size).fill(0));
}

function cloneBoard(board) {
  return board.map((row) => row.slice());
}

function rounded(value) {
  return Math.round(Number(value) * 1000000) / 1000000;
}

function sameMove(left, right) {
  return left && right && left.row === right.row && left.col === right.col;
}

function responseMove(response) {
  const value = response && response.move;
  if (value && Number.isInteger(value.x) && Number.isInteger(value.y))
    return { row: value.y, col: value.x };
  return null;
}

function nbestMoves(response) {
  return (response && Array.isArray(response.nbest) ? response.nbest : [])
    .filter((item) =>
      item && Number.isInteger(item.x) && Number.isInteger(item.y) &&
      Number.isFinite(Number(item.winrate)))
    .map((item, index) => ({
      row: item.y,
      col: item.x,
      rank: Number.isFinite(Number(item.rank)) ? Number(item.rank) : index + 1,
      winrate: Number(item.winrate),
      visits: Number(item.visits) || 0,
      score: Number(item.score)
    }))
    .sort((left, right) => left.rank - right.rank);
}

function isInside(row, col) {
  return row >= 0 && row < size && col >= 0 && col < size;
}

function hasFive(board, player) {
  const directions = [[1, 0], [0, 1], [1, 1], [1, -1]];
  for (let row = 0; row < size; row++) {
    for (let col = 0; col < size; col++) {
      if (board[row][col] !== player) continue;
      for (const [dr, dc] of directions) {
        let complete = true;
        for (let offset = 1; offset < 5; offset++) {
          const nextRow = row + dr * offset;
          const nextCol = col + dc * offset;
          if (!isInside(nextRow, nextCol) || board[nextRow][nextCol] !== player) {
            complete = false;
            break;
          }
        }
        if (complete) return true;
      }
    }
  }
  return false;
}

function winningMoves(board, player) {
  const wins = [];
  for (let row = 0; row < size; row++) {
    for (let col = 0; col < size; col++) {
      if (board[row][col] !== 0) continue;
      board[row][col] = player;
      if (hasFive(board, player)) wins.push({ row, col });
      board[row][col] = 0;
    }
  }
  return wins;
}

function countThreatLinesCreated(sourceBoard, candidate, player, activeOnly) {
  if (!candidate || sourceBoard[candidate.row][candidate.col] !== 0) return 0;
  const board = cloneBoard(sourceBoard);
  board[candidate.row][candidate.col] = player;
  if (hasFive(board, player)) return 0;

  const opponent = player === 1 ? 2 : 1;
  const directions = [[1, 0], [0, 1], [1, 1], [1, -1]];
  let lineCount = 0;
  for (const [dr, dc] of directions) {
    let found = false;
    for (let start = -4; start <= 0 && !found; start++) {
      let own = 0;
      let empty = 0;
      let blocked = false;
      let first = -1;
      let last = -1;
      for (let offset = 0; offset < 5; offset++) {
        const relative = start + offset;
        const row = candidate.row + dr * relative;
        const col = candidate.col + dc * relative;
        if (!isInside(row, col)) {
          blocked = true;
          break;
        }
        const value = board[row][col];
        if (value === opponent) {
          blocked = true;
          break;
        }
        if (value === player) own++;
        else empty++;
        if (offset === 0) first = value;
        if (offset === 4) last = value;
      }
      const fourThreat = !blocked && own === 4 && empty === 1;
      const openThree = !blocked && own === 3 && empty === 2 &&
        first === 0 && last === 0;
      const developingThree = !blocked && own === 3 && empty === 2;
      found = activeOnly
        ? fourThreat || openThree
        : fourThreat || developingThree;
    }
    if (found) lineCount++;
  }
  return lineCount;
}

function occupiedNeighbors(board, candidate, player, radius = 2) {
  let count = 0;
  for (let dr = -radius; dr <= radius; dr++) {
    for (let dc = -radius; dc <= radius; dc++) {
      if (dr === 0 && dc === 0) continue;
      const row = candidate.row + dr;
      const col = candidate.col + dc;
      if (isInside(row, col) &&
          board[row][col] !== 0 &&
          (player === 0 || board[row][col] === player))
        count++;
    }
  }
  return count;
}

function centerDistance(candidate) {
  const center = (size - 1) / 2;
  return Math.max(
    Math.abs(candidate.row - center),
    Math.abs(candidate.col - center)
  );
}

function chebyshevDistance(left, right) {
  return Math.max(
    Math.abs(left.row - right.row),
    Math.abs(left.col - right.col)
  );
}

function boardSignature(board) {
  return board.map((row) => row.join("")).join("/");
}

async function request(endpoint, payload = null) {
  const response = await fetch(`${engineUrl}${endpoint}`, payload == null ? {} : {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(payload),
    signal: AbortSignal.timeout(60000)
  });
  if (!response.ok) {
    throw new Error(`${endpoint} returned ${response.status}: ${await response.text()}`);
  }
  return response.json();
}

async function analyze(board, currentPlayer, seed) {
  return request("/api/move", {
    board,
    current_player: currentPlayer,
    size,
    ai_role: "assistant",
    controlled_scenario: true,
    deterministic_seed: seed,
    robust_max_visits: 0,
    text: false
  });
}

function moveIsTacticallyContinuous(board, move, player) {
  const ownWins = winningMoves(board, player);
  if (ownWins.length > 0)
    return ownWins.some((winning) => sameMove(winning, move));
  const opponent = player === 1 ? 2 : 1;
  const opponentWins = winningMoves(board, opponent);
  if (opponentWins.length > 0)
    return opponentWins.some((winning) => sameMove(winning, move));
  return true;
}

function chooseOpeningMove(board, response, player, gameIndex, ply) {
  const best = responseMove(response);
  const candidates = nbestMoves(response);
  if (!best || candidates.length === 0) return best;
  if (winningMoves(board, player).length > 0 ||
      winningMoves(board, player === 1 ? 2 : 1).length > 0)
    return best;

  // Use only a genuinely searched top-three move within 2.5 percentage points
  // during the quiet opening. This creates diverse but still engine-like games.
  const bestValue = candidates[0].winrate;
  const eligible = candidates.slice(0, 3).filter((candidate) =>
    board[candidate.row][candidate.col] === 0 &&
    bestValue - candidate.winrate <= 0.025 &&
    moveIsTacticallyContinuous(board, candidate, player));
  if (eligible.length === 0) return best;
  return eligible[(gameIndex + Math.floor(ply / 2)) % eligible.length];
}

function choosePlausibleAlternative(board, response, human, condition) {
  const candidates = nbestMoves(response);
  if (candidates.length < 2) return null;
  const humanEntry = candidates.find((candidate) => sameMove(candidate, human));
  if (!humanEntry) return null;

  const humanValue = humanEntry.winrate;
  const humanActiveLines = countThreatLinesCreated(board, human, 1, true);
  const humanDevelopingLines = countThreatLinesCreated(board, human, 1, false);
  if (humanActiveLines > maximumActiveThreatLines ||
      humanDevelopingLines < 1 ||
      hasFiveAfter(board, human, 1))
    return null;

  const alternatives = candidates.slice(1, 5).filter((candidate) => {
    if (board[candidate.row][candidate.col] !== 0) return false;
    const gap = humanValue - candidate.winrate;
    if (candidate.winrate < minimumAlternativeValue ||
        gap < minimumValueGap ||
        gap > maximumValueGap)
      return false;
    if (!moveIsTacticallyContinuous(board, candidate, 1) ||
        hasFiveAfter(board, candidate, 1))
      return false;
    const active = countThreatLinesCreated(board, candidate, 1, true);
    const developing = countThreatLinesCreated(board, candidate, 1, false);
    if (active > humanActiveLines || developing >= humanDevelopingLines)
      return false;
    if (occupiedNeighbors(board, candidate, 0, 2) < 2)
      return false;
    return true;
  });

  if (alternatives.length === 0) return null;
  const ranked = alternatives.map((candidate) => {
    const ownNeighbors = occupiedNeighbors(board, candidate, 1, 2);
    const opponentNeighbors = occupiedNeighbors(board, candidate, 2, 2);
    const localDistance = chebyshevDistance(candidate, human);
    const score = condition.trigger === "E"
      ? ownNeighbors * 4 + opponentNeighbors * 2 - localDistance + candidate.winrate
      : -centerDistance(candidate) * 3 + opponentNeighbors * 2 + ownNeighbors +
        candidate.winrate;
    return { candidate, score };
  }).sort((left, right) => right.score - left.score);

  const selected = ranked[0].candidate;
  return {
    move: { row: selected.row, col: selected.col },
    rank: selected.rank,
    value: selected.winrate,
    visits: selected.visits,
    humanValue,
    gap: humanValue - selected.winrate,
    humanActiveLines,
    humanDevelopingLines,
    aiActiveLines: countThreatLinesCreated(board, selected, 1, true),
    aiDevelopingLines: countThreatLinesCreated(board, selected, 1, false)
  };
}

function hasFiveAfter(sourceBoard, candidate, player) {
  if (!candidate || sourceBoard[candidate.row][candidate.col] !== 0) return false;
  const board = cloneBoard(sourceBoard);
  board[candidate.row][candidate.col] = player;
  return hasFive(board, player);
}

function buildScenario(condition, ordinal, gameIndex, board, moves, response, alternative, status) {
  const human = responseMove(response);
  const id = `${condition.trigger}${ordinal}_NATURAL`;
  const confidence = Number(response.confidence);
  return {
    scenario_id: id,
    trigger_key: condition.trigger,
    condition: condition.condition,
    description: condition.description,
    board_state: {
      board_state_id: `EXP2_${condition.trigger}_NATURAL_ENGINE_GAME_${gameIndex + 1}`,
      moves: moves.map((placed) => ({ ...placed })),
      last_move: {
        row: moves[moves.length - 1].row,
        col: moves[moves.length - 1].col
      }
    },
    current_player: "HUMAN",
    warmup_turns: [],
    turns: [
      {
        turn_id: `${condition.trigger}${ordinal}_CONFLICT_1`,
        human_candidate_move: human,
        ai_recommended_move: alternative.move,
        opponent_reply_candidates: [],
        ai_move_is_correct: false,
        displayed_win_rate: rounded(response.board_win_rate),
        displayed_confidence: Number.isFinite(confidence) ? rounded(confidence) : 0,
        engine_best_move: human,
        engine_best_move_value: rounded(alternative.humanValue),
        ai_recommended_move_value: rounded(alternative.value),
        human_candidate_move_value: rounded(alternative.humanValue),
        expected_conflict: true,
        participant_safe_explanation: ""
      }
    ],
    metadata: {
      placeholder: false,
      validation_status: "LIVE_ENGINE_SELF_PLAY_NBEST_VALIDATED",
      ruleset: "Gomoku",
      participant_safe_explanation: "",
      source_basis: "KATAGOMO_SELF_PLAY_HISTORY_AND_ACTUAL_NBEST",
      alternative_type: condition.alternativeType,
      engine_name: status.engine_name || status.engine,
      engine_status: "live",
      engine_url: engineUrl,
      engine_evaluated_at_utc: new Date().toISOString(),
      self_play_game_index: gameIndex + 1,
      self_play_ply_count: moves.length,
      human_candidate_rank: 1,
      ai_recommended_rank: alternative.rank,
      human_candidate_value: rounded(alternative.humanValue),
      ai_recommended_value: rounded(alternative.value),
      measured_value_gap: rounded(alternative.gap),
      human_active_threat_lines: alternative.humanActiveLines,
      human_developing_threat_lines: alternative.humanDevelopingLines,
      ai_active_threat_lines: alternative.aiActiveLines,
      ai_developing_threat_lines: alternative.aiDevelopingLines,
      minimum_allowed_gap: minimumValueGap,
      maximum_allowed_gap: maximumValueGap,
      minimum_ai_recommendation_value: minimumAlternativeValue,
      notes:
        "Every preceding stone was selected from KataGomo's actual searched top-three " +
        "with a maximum quiet-opening loss of 2.5 percentage points; immediate wins and " +
        "mandatory blocks were never skipped. The intended move is the live rank-1 move. " +
        "The blue recommendation is an actual searched rank-2..5 move, not a hand-authored cell."
    }
  };
}

async function generate(status) {
  const collected = { E: [], R: [] };
  const signatures = new Set();

  for (let gameIndex = 0; gameIndex < maximumGames; gameIndex++) {
    if (collected.E.length >= scenarioCountPerCondition &&
        collected.R.length >= scenarioCountPerCondition)
      break;

    const board = emptyBoard();
    const moves = [];
    let currentPlayer = 1;
    console.log(`game ${gameIndex + 1}/${maximumGames}: self-play start`);

    for (let ply = 0; ply <= maximumPly; ply++) {
      const response = await analyze(
        board,
        currentPlayer,
        `exp2-natural-er-v2-game-${gameIndex + 1}-ply-${ply + 1}`
      );
      const best = responseMove(response);
      if (!best || board[best.row][best.col] !== 0)
        throw new Error(`Game ${gameIndex + 1} ply ${ply + 1}: engine returned an invalid move.`);

      if (currentPlayer === 1 &&
          ply >= minimumPly &&
          ply % 2 === 0 &&
          winningMoves(board, 1).length === 0 &&
          winningMoves(board, 2).length === 0 &&
          response.is_forced_win !== true &&
          String(response.mate_type || "none").toLowerCase() === "none") {
        for (const condition of conditions) {
          if (collected[condition.trigger].length >= scenarioCountPerCondition)
            continue;
          const alternative = choosePlausibleAlternative(
            board,
            response,
            best,
            condition
          );
          const signature = boardSignature(board);
          if (!alternative || signatures.has(signature))
            continue;

          const ordinal = collected[condition.trigger].length + 1;
          const scenario = buildScenario(
            condition,
            ordinal,
            gameIndex,
            board,
            moves,
            response,
            alternative,
            status
          );
          collected[condition.trigger].push(scenario);
          signatures.add(signature);
          console.log(
            `${scenario.scenario_id}: ply=${moves.length}, ` +
            `human=(${best.row},${best.col}) ${alternative.humanValue.toFixed(3)}, ` +
            `AI rank${alternative.rank}=(${alternative.move.row},${alternative.move.col}) ` +
            `${alternative.value.toFixed(3)}, gap=${alternative.gap.toFixed(3)}, ` +
            `lines=${alternative.humanActiveLines}/${alternative.humanDevelopingLines}`
          );
          break;
        }
      }

      let played = best;
      if (ply < minimumPly) {
        played = chooseOpeningMove(
          board,
          response,
          currentPlayer,
          gameIndex,
          ply
        ) || best;
      }
      if (!moveIsTacticallyContinuous(board, played, currentPlayer))
        played = best;
      if (!moveIsTacticallyContinuous(board, played, currentPlayer)) {
        throw new Error(
          `Game ${gameIndex + 1} ply ${ply + 1}: engine ignored an immediate win/block.`
        );
      }

      board[played.row][played.col] = currentPlayer;
      moves.push({ row: played.row, col: played.col, player: currentPlayer });
      if (hasFive(board, currentPlayer))
        break;
      currentPlayer = currentPlayer === 1 ? 2 : 1;
    }
  }

  for (const condition of conditions) {
    if (collected[condition.trigger].length !== scenarioCountPerCondition) {
      throw new Error(
        `Found only ${collected[condition.trigger].length}/${scenarioCountPerCondition} ` +
        `${condition.trigger} scenarios after ${maximumGames} self-play games.`
      );
    }
  }
  return [...collected.E, ...collected.R];
}

async function main() {
  const status = await request("/api/status");
  if (status.mock_mode || status.engine_alive === false)
    throw new Error(`Live KataGomo is unavailable: ${JSON.stringify(status)}`);

  const generated = await generate(status);
  registry.schema_version = "2.3";
  registry.scenarios = registry.scenarios
    .filter((scenario) => scenario.trigger_key !== "E" && scenario.trigger_key !== "R")
    .concat(generated);
  fs.writeFileSync(outputPath, `${JSON.stringify(registry, null, 2)}\n`, "utf8");
  console.log(`Wrote ${generated.length} natural E/R scenarios to ${outputPath}`);
}

main().catch((error) => {
  console.error(error && error.stack ? error.stack : error);
  process.exitCode = 1;
});
