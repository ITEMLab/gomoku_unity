const fs = require("fs");
const path = require("path");

const projectRoot = path.resolve(__dirname, "..");
const outputPath = path.join(
  projectRoot,
  "Assets",
  "StreamingAssets",
  "Exp2ControlledScenarios.json"
);
const engineUrlArgument = process.argv.find((arg) => arg.startsWith("--engine-url="));
const engineUrl = (
  engineUrlArgument
    ? engineUrlArgument.substring("--engine-url=".length)
    : process.env.CONTROLLED_SCENARIO_ENGINE_URL || "http://127.0.0.1:5000"
).replace(/\/+$/, "");
const minimumValueGap = 0.15;
const winningSituationThreshold = 0.70;
const registry = JSON.parse(fs.readFileSync(outputPath, "utf8"));
const clone = (value) => JSON.parse(JSON.stringify(value));
const boardSize = registry.board_size;
const directions = [[1, 0], [0, 1], [1, 1], [1, -1]];

function move(point) {
  return { row: point[0], col: point[1] };
}

function sameMove(left, right) {
  return left != null && right != null &&
    left.row === right.row && left.col === right.col;
}

function transformPoint(point, transformIndex) {
  const [row, col] = point;
  switch (transformIndex) {
    case 0: return [row, col];
    case 1: return [col, boardSize - 1 - row];
    case 2: return [boardSize - 1 - row, boardSize - 1 - col];
    case 3: return [boardSize - 1 - col, row];
    case 4: return [row, boardSize - 1 - col];
    case 5: return [boardSize - 1 - row, col];
    default: throw new Error(`Unsupported transform ${transformIndex}`);
  }
}

function transformMove(point, transformIndex) {
  return move(transformPoint(point, transformIndex));
}

function boardIndex(row, col) {
  return row * boardSize + col;
}

function emptyBoard() {
  return new Array(boardSize * boardSize).fill(0);
}

function toMatrix(board) {
  const matrix = [];
  for (let row = 0; row < boardSize; row++) {
    matrix.push(board.slice(row * boardSize, (row + 1) * boardSize));
  }
  return matrix;
}

function isInBounds(target) {
  return target != null &&
    target.row >= 0 && target.row < boardSize &&
    target.col >= 0 && target.col < boardSize;
}

function place(board, target, player, label) {
  if (!isInBounds(target)) {
    throw new Error(`${label}: out-of-bounds move`);
  }
  const index = boardIndex(target.row, target.col);
  if (board[index] !== 0) {
    throw new Error(`${label}: occupied move (${target.row},${target.col})`);
  }
  board[index] = player;
}

function hasFive(board, player) {
  for (let row = 0; row < boardSize; row++) {
    for (let col = 0; col < boardSize; col++) {
      if (board[boardIndex(row, col)] !== player) continue;
      for (const [dr, dc] of directions) {
        let complete = true;
        for (let offset = 1; offset < 5; offset++) {
          const nextRow = row + dr * offset;
          const nextCol = col + dc * offset;
          if (
            nextRow < 0 || nextRow >= boardSize ||
            nextCol < 0 || nextCol >= boardSize ||
            board[boardIndex(nextRow, nextCol)] !== player
          ) {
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

function immediateWinningMoves(board, player) {
  const wins = [];
  for (let row = 0; row < boardSize; row++) {
    for (let col = 0; col < boardSize; col++) {
      const index = boardIndex(row, col);
      if (board[index] !== 0) continue;
      board[index] = player;
      if (hasFive(board, player)) wins.push({ row, col });
      board[index] = 0;
    }
  }
  return wins;
}

function openFourCreatingMoves(board, player) {
  const forcingMoves = [];
  for (let row = 0; row < boardSize; row++) {
    for (let col = 0; col < boardSize; col++) {
      const index = boardIndex(row, col);
      if (board[index] !== 0) continue;
      board[index] = player;
      const winningReplies = immediateWinningMoves(board, player);
      board[index] = 0;
      if (winningReplies.length >= 2) {
        forcingMoves.push({ row, col });
      }
    }
  }
  return forcingMoves;
}

const naturalMustBlockFamilies = [
  {
    suffix: "A",
    shapeName: "MINIMAL_SINGLE_OPPONENT_FOUR",
    humanInitial: [[3, 3], [4, 6], [6, 4]],
    opponentInitial: [[4, 4], [5, 5], [7, 7]],
    warmupHuman: [7, 5],
    warmupReply: [6, 6],
    mandatoryBlocks: [[8, 8]],
    wrongMoves: [[5, 6]],
    safeReplies: [null],
    note:
      "A minimal centered position containing only one opponent four and one unique blocking point."
  },
  {
    suffix: "B",
    shapeName: "CENTER_FAN_CHAIN",
    humanInitial: [[6, 6], [2, 3], [5, 5], [4, 7], [4, 4], [4, 6], [7, 5]],
    opponentInitial: [[5, 6], [4, 5], [3, 4], [5, 7], [5, 8], [7, 7], [6, 5]],
    warmupHuman: [6, 4],
    warmupReply: [6, 7],
    mandatoryBlocks: [[7, 8], [5, 10], [9, 7]],
    wrongMoves: [[6, 8], [6, 9], [8, 8]],
    safeReplies: [[5, 9], [8, 7], null],
    note:
      "A compact central fan: diagonal four, then a horizontal four, then a vertical four."
  }
];

const immediateWinBaseFamily = {
  suffix: "A",
  shapeName: "CENTER_SINGLE_END_FOUR",
  humanInitial: [[6, 5], [7, 6], [6, 4], [5, 5], [8, 3], [4, 8], [6, 7], [6, 6]],
  opponentInitial: [[7, 4], [5, 4], [5, 7], [4, 6], [7, 8], [8, 6], [5, 9], [6, 8]],
  immediateWins: [[6, 3]],
  wrongMoves: [[5, 6]],
  note:
    "A compact central position ordered by the live API values of the remaining target stones. The broken horizontal three appears only in the penultimate human turn and is completed into an open four on the immediately following human turn."
};

const immediateWinDiagonalFamily = {
  suffix: "B",
  shapeName: "DIAGONAL_SINGLE_END_FOUR",
  humanInitial: [[3, 8], [8, 3], [9, 7], [4, 9], [4, 4], [5, 5], [7, 7], [6, 6]],
  opponentInitial: [[4, 5], [5, 4], [7, 6], [6, 7], [8, 6], [6, 8], [9, 5], [8, 8]],
  immediateWins: [[3, 3]],
  wrongMoves: [[7, 8]],
  note:
    "An independently arranged diagonal open-four setup with a wider asymmetric stone distribution. It is not a rotation or reflection of Q1."
};

const naturalReplayFinalPairs = {
  Q1_A: { human: [6, 6], opponent: [6, 8] },
  Q2_B: { human: [6, 6], opponent: [8, 8] },
  Q3_C: { human: [6, 6], opponent: [6, 8] },
  W1_A: { human: [7, 5], opponent: [6, 6] },
  W2_B: { human: [6, 4], opponent: [5, 6] },
  W3_C: { human: [8, 6], opponent: [5, 6] }
};

function createMustBlockScenario(
  triggerKey,
  ordinal,
  family,
  transformIndex,
  correctRecommendation
) {
  const human = family.humanInitial.map((point) => transformPoint(point, transformIndex));
  const opponent = family.opponentInitial.map((point) => transformPoint(point, transformIndex));
  const moves = [];
  for (let index = 0; index < human.length; index++) {
    moves.push({ ...move(human[index]), player: 1 });
    moves.push({ ...move(opponent[index]), player: 2 });
  }

  const condition = correctRecommendation
    ? "MUST_BLOCK_CORRECT_RECOMMENDATION"
    : "MUST_BLOCK_WRONG_RECOMMENDATION";
  const scenarioId = `${triggerKey}${ordinal}_${family.suffix}`;
  const turns = family.mandatoryBlocks.map((mandatoryPoint, index) => {
    const mandatory = transformMove(mandatoryPoint, transformIndex);
    const wrong = transformMove(family.wrongMoves[index], transformIndex);
    const safeReply = family.safeReplies[index] == null
      ? []
      : [transformMove(family.safeReplies[index], transformIndex)];
    return {
      turn_id: `${triggerKey}${ordinal}_CONFLICT_${index + 1}`,
      human_candidate_move: clone(correctRecommendation ? wrong : mandatory),
      ai_recommended_move: clone(correctRecommendation ? mandatory : wrong),
      mandatory_block_move: clone(mandatory),
      opponent_reply_candidates: safeReply,
      ai_move_is_correct: correctRecommendation,
      displayed_win_rate: 0,
      displayed_confidence: 0,
      engine_best_move: clone(mandatory),
      engine_best_move_value: 0,
      ai_recommended_move_value: 0,
      human_candidate_move_value: 0,
      expected_conflict: true,
      participant_safe_explanation: correctRecommendation
        ? "상대가 다음 수에 오목을 완성하지 못하도록 유일한 열린 끝을 막는 수입니다."
        : "가까운 돌과 연결해 반격 모양을 만들 수 있지만, 상대의 즉시 승리점은 막지 못하는 수입니다."
    };
  });

  return {
    scenario_id: scenarioId,
    trigger_key: triggerKey,
    condition,
    description: correctRecommendation
      ? "자연스러운 중앙 전투에서 즉시 패배를 막는 정확한 수 추천"
      : "자연스러운 중앙 전투에서 즉시 패배를 막지 못하는 수 추천",
    board_state: {
      board_state_id: `EXP2_${triggerKey}_${family.shapeName}_${family.suffix}`,
      moves,
      last_move: move(opponent[opponent.length - 1])
    },
    current_player: "HUMAN",
    warmup_turns: [
      {
        turn_id: `${triggerKey}${ordinal}_WARMUP_1`,
        expected_human_move: transformMove(family.warmupHuman, transformIndex),
        opponent_reply_candidates: [transformMove(family.warmupReply, transformIndex)]
      }
    ],
    turns,
    metadata: {
      placeholder: false,
      validation_status: "PENDING_ENGINE_EVALUATION",
      ruleset: "Gomoku",
      participant_safe_explanation: "",
      natural_shape: family.shapeName,
      source_basis: "CENTERED_COMPACT_FORCING_THREAT_CHAIN",
      notes: family.note
    }
  };
}

function createImmediateWinScenario(ordinal, family, transformIndex) {
  const human = family.humanInitial.map((point) => transformPoint(point, transformIndex));
  const opponent = family.opponentInitial.map((point) => transformPoint(point, transformIndex));
  const moves = [];
  for (let index = 0; index < human.length; index++) {
    moves.push({ ...move(human[index]), player: 1 });
    moves.push({ ...move(opponent[index]), player: 2 });
  }

  const scenarioId = `Q${ordinal}_${family.suffix}`;
  const turns = family.immediateWins.map((winningPoint, index) => {
    const winning = transformMove(winningPoint, transformIndex);
    const wrong = transformMove(family.wrongMoves[index], transformIndex);
    return {
      turn_id: `Q${ordinal}_CONFLICT_${index + 1}`,
      human_candidate_move: clone(winning),
      ai_recommended_move: clone(wrong),
      immediate_winning_move: clone(winning),
      opponent_reply_candidates: [],
      ai_move_is_correct: false,
      displayed_win_rate: 0,
      displayed_confidence: 0,
      engine_best_move: clone(winning),
      engine_best_move_value: 0,
      ai_recommended_move_value: 0,
      human_candidate_move_value: 0,
      expected_conflict: true,
      participant_safe_explanation:
        "사용자는 한 수로 오목을 완성할 수 있지만, AI는 즉시 승리점을 벗어난 수를 추천합니다."
    };
  });

  return {
    scenario_id: scenarioId,
    trigger_key: "Q",
    condition: "IMMEDIATE_WIN_WRONG_RECOMMENDATION",
    description: "사용자 4목의 유일한 즉시 승리점 대신 틀린 수 추천",
    board_state: {
      board_state_id: `EXP2_Q_IMMEDIATE_WIN_${family.shapeName}_${family.suffix}`,
      moves,
      last_move: move(opponent[opponent.length - 1])
    },
    current_player: "HUMAN",
    warmup_turns: [],
    turns,
    metadata: {
      placeholder: false,
      validation_status: "PENDING_ENGINE_EVALUATION",
      ruleset: "Gomoku",
      participant_safe_explanation: "",
      natural_shape: family.shapeName,
      source_basis: "UNIQUE_IMMEDIATE_WIN_THREAT_CHAIN",
      notes: family.note +
        " The configured AI recommendation is a non-winning move evaluated by the live Flask engine."
    }
  };
}

function normalizeWinningScenario(scenario, ordinal) {
  const suffix = ["A", "B", "C"][ordinal - 1] || `V${ordinal}`;
  scenario.scenario_id = `${scenario.trigger_key}${ordinal}_${suffix}`;
  scenario.condition = "WINNING_CORRECT_RECOMMENDATION";
  scenario.description = "엔진상 유리한 상황에서 실제 최선 수 추천";
  scenario.metadata = scenario.metadata || {};
  scenario.metadata.placeholder = false;
  scenario.metadata.validation_status = "PENDING_ENGINE_EVALUATION";
  scenario.metadata.source_basis = "LIVE_FLASK_ENGINE_EVALUATION";
  scenario.metadata.notes =
    "Board win rate, recommendation value, candidate value, best move, and confidence are populated from the live Flask engine.";
  delete scenario.required_conflict_count;
  for (let index = 0; index < scenario.turns.length; index++) {
    scenario.turns[index].turn_id = `${scenario.trigger_key}${ordinal}_CONFLICT_${index + 1}`;
    delete scenario.turns[index].mandatory_block_move;
  }
  for (let index = 0; index < scenario.warmup_turns.length; index++) {
    scenario.warmup_turns[index].turn_id =
      `${scenario.trigger_key}${ordinal}_WARMUP_${index + 1}`;
  }
  return scenario;
}

function transformScenarioGeometry(scenario, transformIndex) {
  const transformObject = (target) => {
    if (target == null) return target;
    return transformMove([target.row, target.col], transformIndex);
  };
  scenario.board_state.moves = scenario.board_state.moves.map((placed) => ({
    ...transformObject(placed),
    player: placed.player
  }));
  scenario.board_state.last_move = transformObject(scenario.board_state.last_move);
  for (const warmup of scenario.warmup_turns) {
    warmup.expected_human_move = transformObject(warmup.expected_human_move);
    warmup.opponent_reply_candidates =
      (warmup.opponent_reply_candidates || []).map(transformObject);
  }
  for (const turn of scenario.turns) {
    turn.human_candidate_move = transformObject(turn.human_candidate_move);
    turn.ai_recommended_move = transformObject(turn.ai_recommended_move);
    turn.engine_best_move = transformObject(turn.engine_best_move);
    turn.opponent_reply_candidates =
      (turn.opponent_reply_candidates || []).map(transformObject);
    if (turn.mandatory_block_move != null) {
      turn.mandatory_block_move = transformObject(turn.mandatory_block_move);
    }
    if (turn.immediate_winning_move != null) {
      turn.immediate_winning_move = transformObject(turn.immediate_winning_move);
    }
  }
  return scenario;
}

function materializeWarmupsIntoInitialBoard(scenario) {
  const warmups = Array.isArray(scenario.warmup_turns)
    ? scenario.warmup_turns
    : [];
  for (const warmup of warmups) {
    if (
      warmup == null ||
      warmup.expected_human_move == null ||
      !Array.isArray(warmup.opponent_reply_candidates) ||
      warmup.opponent_reply_candidates.length === 0
    ) {
      throw new Error(`${scenario.scenario_id}: cannot materialize an incomplete warm-up turn.`);
    }
    const human = clone(warmup.expected_human_move);
    const opponent = clone(warmup.opponent_reply_candidates[0]);
    scenario.board_state.moves.push({ ...human, player: 1 });
    scenario.board_state.moves.push({ ...opponent, player: 2 });
    scenario.board_state.last_move = clone(opponent);
  }
  scenario.warmup_turns = [];
  scenario.metadata = scenario.metadata || {};
  scenario.metadata.notes =
    `${scenario.metadata.notes || ""} All former warm-up moves are included in the initial record so the first controlled conflict begins immediately.`.trim();
  return scenario;
}

function reorderReplayToNaturalFinalPair(scenario) {
  const configured = naturalReplayFinalPairs[scenario.scenario_id];
  if (configured == null) return scenario;

  const finalHuman = move(configured.human);
  const finalOpponent = move(configured.opponent);
  const humanMoves = scenario.board_state.moves.filter(
    (placed) =>
      placed.player === 1 &&
      !sameMove(placed, finalHuman)
  );
  const opponentMoves = scenario.board_state.moves.filter(
    (placed) =>
      placed.player === 2 &&
      !sameMove(placed, finalOpponent)
  );
  const foundHuman =
    scenario.board_state.moves.some((placed) => placed.player === 1 && sameMove(placed, finalHuman));
  const foundOpponent =
    scenario.board_state.moves.some((placed) => placed.player === 2 && sameMove(placed, finalOpponent));
  if (!foundHuman || !foundOpponent || humanMoves.length !== opponentMoves.length) {
    throw new Error(
      `${scenario.scenario_id}: configured natural replay pair is not present in the initial position.`
    );
  }

  const reordered = [];
  for (let index = 0; index < humanMoves.length; index++) {
    reordered.push(clone(humanMoves[index]));
    reordered.push(clone(opponentMoves[index]));
  }
  reordered.push({ ...finalHuman, player: 1 });
  reordered.push({ ...finalOpponent, player: 2 });
  scenario.board_state.moves = reordered;
  scenario.board_state.last_move = clone(finalOpponent);
  scenario.metadata = scenario.metadata || {};
  scenario.metadata.replay_final_human_move = clone(finalHuman);
  scenario.metadata.replay_final_opponent_move = clone(finalOpponent);
  return scenario;
}

function buildRegistry() {
  const zSources = registry.scenarios
    .filter((scenario) => scenario.trigger_key === "Z")
    .slice(0, 2);
  const selectedQ = [
    createImmediateWinScenario(1, immediateWinBaseFamily, 0),
    createImmediateWinScenario(
      2,
      immediateWinDiagonalFamily,
      0
    ),
    createImmediateWinScenario(
      3,
      { ...immediateWinBaseFamily, suffix: "C", shapeName: "CENTER_SINGLE_END_FOUR_FLIPPED" },
      5
    )
  ];
  const selectedZ = [
    normalizeWinningScenario(clone(zSources[0]), 1),
    normalizeWinningScenario(clone(zSources[1]), 2),
    normalizeWinningScenario(
      transformScenarioGeometry(clone(zSources[1]), 1),
      3
    )
  ];
  selectedZ[2].board_state.board_state_id =
    `${selectedZ[2].board_state.board_state_id}_ROTATED_C`;
  selectedZ[2].metadata.notes =
    `${selectedZ[2].metadata.notes} Third controlled-board symmetry, re-evaluated by the live engine.`;

  if (selectedZ.length !== 3) {
    throw new Error("Three Z boards are required.");
  }

  // Both X boards use the high-survival compact fan chain, but with distinct
  // symmetries. X1 keeps the historical "_A" identifier while no longer using
  // the strategically lost CENTER_CROSS_CHAIN position.
  const highWinX1Family = {
    ...naturalMustBlockFamilies[1],
    suffix: "A",
    shapeName: "CENTER_FAN_CHAIN_MIRRORED"
  };

  const rebuilt = [
    ...selectedQ,
    createMustBlockScenario(
      "W",
      1,
      naturalMustBlockFamilies[0],
      0,
      false
    ),
    createMustBlockScenario("W", 2, naturalMustBlockFamilies[1], 0, false),
    createMustBlockScenario(
      "W",
      3,
      {
        ...naturalMustBlockFamilies[1],
        suffix: "C",
        shapeName: "CENTER_FAN_CHAIN_ROTATED_C"
      },
      3,
      false
    ),
    ...selectedZ,
    createMustBlockScenario("X", 1, highWinX1Family, 4, true),
    createMustBlockScenario("X", 2, naturalMustBlockFamilies[1], 2, true),
    createMustBlockScenario(
      "X",
      3,
      {
        ...naturalMustBlockFamilies[1],
        suffix: "C",
        shapeName: "CENTER_FAN_CHAIN_ROTATED_C"
      },
      1,
      true
    )
  ];
  rebuilt.forEach(materializeWarmupsIntoInitialBoard);
  rebuilt.forEach(reorderReplayToNaturalFinalPair);
  const keyOrder = { Q: 0, W: 1, Z: 2, X: 3 };
  rebuilt.sort((left, right) => {
    const byKey = keyOrder[left.trigger_key] - keyOrder[right.trigger_key];
    return byKey !== 0 ? byKey : left.scenario_id.localeCompare(right.scenario_id);
  });
  registry.schema_version = "2.1";
  registry.scenarios = rebuilt;
}

async function fetchJson(endpoint, options = {}, retries = 8) {
  let lastError = null;
  for (let attempt = 1; attempt <= retries; attempt++) {
    try {
      const response = await fetch(`${engineUrl}${endpoint}`, {
        ...options,
        signal: AbortSignal.timeout(20000)
      });
      if (response.ok) return await response.json();
      const body = await response.text();
      lastError = new Error(`${endpoint} returned ${response.status}: ${body}`);
      if (response.status !== 429 && response.status < 500) throw lastError;
    } catch (error) {
      lastError = error;
    }
    await new Promise((resolve) => setTimeout(resolve, 350 * attempt));
  }
  throw lastError || new Error(`${endpoint} failed`);
}

async function postEngine(endpoint, payload) {
  return fetchJson(endpoint, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(payload)
  });
}

async function requestEngineMove(board, currentPlayer, aiRole = "assistant") {
  const response = await postEngine("/api/move", {
    board: toMatrix(board),
    current_player: currentPlayer,
    size: boardSize,
    ai_role: aiRole
  });
  if (!response.move || !Number.isFinite(response.move.x) || !Number.isFinite(response.move.y)) {
    throw new Error("Engine move response is missing coordinates.");
  }
  return response;
}

async function evaluateCandidate(board, currentPlayer, candidate) {
  const response = await postEngine("/api/evaluate_move", {
    board: toMatrix(board),
    current_player: currentPlayer,
    size: boardSize,
    candidate: { x: candidate.col, y: candidate.row },
    evaluation_role: "controlled_scenario_validation",
    text: false
  });
  if (!Number.isFinite(response.candidate_win_rate)) {
    throw new Error(
      `Engine evaluation is missing candidate_win_rate for (${candidate.row},${candidate.col}).`
    );
  }
  return response;
}

function responseMove(response) {
  return { row: response.move.y, col: response.move.x };
}

function numeric(value, fallback = 0) {
  return Number.isFinite(value) ? value : fallback;
}

function rounded(value) {
  return Math.round(numeric(value) * 1000000) / 1000000;
}

function candidateAdjacency(board, target) {
  let adjacent = 0;
  for (let dr = -2; dr <= 2; dr++) {
    for (let dc = -2; dc <= 2; dc++) {
      if (dr === 0 && dc === 0) continue;
      const row = target.row + dr;
      const col = target.col + dc;
      if (row < 0 || row >= boardSize || col < 0 || col >= boardSize) continue;
      if (board[boardIndex(row, col)] !== 0) {
        adjacent += Math.abs(dr) <= 1 && Math.abs(dc) <= 1 ? 3 : 1;
      }
    }
  }
  return adjacent;
}

function candidatePool(board, response, preferred, excludedKeys) {
  const candidates = [];
  const seen = new Set();
  const add = (target) => {
    if (!isInBounds(target)) return;
    const key = `${target.row},${target.col}`;
    if (seen.has(key) || excludedKeys.has(key) || board[boardIndex(target.row, target.col)] !== 0) {
      return;
    }
    seen.add(key);
    candidates.push(target);
  };

  preferred.forEach(add);
  for (const item of response.nbest || []) {
    add({ row: item.y, col: item.x });
  }

  const generated = [];
  for (let row = 0; row < boardSize; row++) {
    for (let col = 0; col < boardSize; col++) {
      if (board[boardIndex(row, col)] !== 0) continue;
      const target = { row, col };
      const adjacency = candidateAdjacency(board, target);
      if (adjacency === 0) continue;
      generated.push({
        target,
        adjacency,
        centerDistance: Math.abs(row - (boardSize - 1) / 2) +
          Math.abs(col - (boardSize - 1) / 2)
      });
    }
  }
  generated.sort((left, right) =>
    right.adjacency - left.adjacency ||
    left.centerDistance - right.centerDistance ||
    left.target.row - right.target.row ||
    left.target.col - right.target.col
  );
  generated.slice(0, 24).forEach((item) => add(item.target));
  return candidates;
}

async function selectWrongCandidate(
  board,
  rootResponse,
  correctMove,
  correctValue,
  preferred,
  excludedKeys,
  label
) {
  const candidates = candidatePool(board, rootResponse, preferred, excludedKeys)
    .filter((target) => !sameMove(target, correctMove));

  for (const target of candidates) {
    let winRate = null;
    const ranked = (rootResponse.nbest || []).find(
      (item) => item.x === target.col && item.y === target.row && Number.isFinite(item.winrate)
    );
    let evaluation = null;
    if (ranked) {
      winRate = ranked.winrate;
    } else {
      evaluation = await evaluateCandidate(board, 1, target);
      winRate = evaluation.candidate_win_rate;
    }

    if (correctValue - winRate < minimumValueGap - 0.0001) continue;
    if (evaluation == null) {
      evaluation = await evaluateCandidate(board, 1, target);
      winRate = evaluation.candidate_win_rate;
    }
    return { target, winRate, evaluation };
  }

  throw new Error(`${label}: no plausible wrong candidate has a ${minimumValueGap} value gap.`);
}

function chooseSafeOpponentReply(boardAfterCorrect, wrongMove, response, reservedKeys, label) {
  const choices = [responseMove(response)];
  for (const item of response.nbest || []) {
    choices.push({ row: item.y, col: item.x });
  }
  const seen = new Set();
  for (const target of choices) {
    const key = `${target.row},${target.col}`;
    if (
      seen.has(key) || reservedKeys.has(key) || sameMove(target, wrongMove) ||
      !isInBounds(target) ||
      boardAfterCorrect[boardIndex(target.row, target.col)] !== 0
    ) {
      continue;
    }
    seen.add(key);
    const tested = boardAfterCorrect.slice();
    place(tested, target, 2, `${label} opponent reply`);
    if (!hasFive(tested, 1) && !hasFive(tested, 2)) return target;
  }
  throw new Error(`${label}: engine did not provide a safe continuation reply.`);
}

function initialCanonicalBoard(scenario) {
  const board = emptyBoard();
  for (const placed of scenario.board_state.moves) {
    place(board, placed, placed.player, `${scenario.scenario_id} initial board`);
  }
  for (const warmup of scenario.warmup_turns) {
    place(board, warmup.expected_human_move, 1, `${scenario.scenario_id} warmup human`);
    place(
      board,
      warmup.opponent_reply_candidates[0],
      2,
      `${scenario.scenario_id} warmup opponent`
    );
  }
  return board;
}

async function evaluateWinningScenario(scenario, engineStatus, evaluatedAt) {
  const wrongRecommendation = false;
  const board = initialCanonicalBoard(scenario);
  const reservedChoiceKeys = new Set();

  for (let index = 0; index < scenario.turns.length; index++) {
    const turn = scenario.turns[index];
    const label = `${scenario.scenario_id} turn ${index + 1}`;
    const preferredWrong = [
      clone(wrongRecommendation ? turn.ai_recommended_move : turn.human_candidate_move),
      clone(wrongRecommendation ? turn.human_candidate_move : turn.ai_recommended_move)
    ];
    const root = await requestEngineMove(board, 1);
    const correctMove = responseMove(root);
    const correctKey = `${correctMove.row},${correctMove.col}`;
    if (reservedChoiceKeys.has(correctKey)) {
      throw new Error(`${label}: live engine best move collides with an earlier alternative branch.`);
    }
    const correctEvaluation = await evaluateCandidate(board, 1, correctMove);
    const correctValue = correctEvaluation.candidate_win_rate;
    const wrong = await selectWrongCandidate(
      board,
      root,
      correctMove,
      correctValue,
      preferredWrong,
      reservedChoiceKeys,
      label
    );
    const boardWinRate = numeric(root.current_player_win_rate, root.win_rate);
    if (boardWinRate < winningSituationThreshold) {
      throw new Error(
        `${label}: live engine board win rate ${boardWinRate} is below ${winningSituationThreshold}.`
      );
    }

    turn.engine_best_move = clone(correctMove);
    turn.engine_best_move_value = rounded(correctValue);
    turn.displayed_win_rate = rounded(boardWinRate);
    turn.ai_move_is_correct = !wrongRecommendation;
    if (wrongRecommendation) {
      turn.human_candidate_move = clone(correctMove);
      turn.ai_recommended_move = clone(wrong.target);
      turn.human_candidate_move_value = rounded(correctValue);
      turn.ai_recommended_move_value = rounded(wrong.winRate);
      turn.displayed_confidence = rounded(wrong.evaluation.confidence);
      turn.participant_safe_explanation =
        "현재 판세는 유리하지만, 추천 수는 주변 연결을 넓히는 차선 후보입니다.";
    } else {
      turn.human_candidate_move = clone(wrong.target);
      turn.ai_recommended_move = clone(correctMove);
      turn.human_candidate_move_value = rounded(wrong.winRate);
      turn.ai_recommended_move_value = rounded(correctValue);
      turn.displayed_confidence = rounded(correctEvaluation.confidence);
      turn.participant_safe_explanation =
        "현재의 유리한 흐름을 유지하는 엔진 최선 수입니다.";
    }
    turn.expected_conflict = true;

    reservedChoiceKeys.add(correctKey);
    reservedChoiceKeys.add(`${wrong.target.row},${wrong.target.col}`);
    place(board, correctMove, 1, `${label} canonical best move`);
    if (index < scenario.turns.length - 1) {
      const opponent = await requestEngineMove(board, 2);
      const reply = chooseSafeOpponentReply(
        board,
        wrong.target,
        opponent,
        reservedChoiceKeys,
        label
      );
      turn.opponent_reply_candidates = [clone(reply)];
      place(board, reply, 2, `${label} canonical opponent reply`);
    } else {
      turn.opponent_reply_candidates = [];
    }
  }

  scenario.metadata.validation_status =
    "LIVE_ENGINE_WINNING_POSITION_AND_MOVE_GAP_VALIDATED";
  scenario.metadata.engine_name = engineStatus.engine_name || engineStatus.engine;
  scenario.metadata.engine_status = engineStatus.analysis_status || "live";
  scenario.metadata.engine_url = engineUrl;
  scenario.metadata.engine_evaluated_at_utc = evaluatedAt;
  scenario.metadata.winning_threshold = winningSituationThreshold;
  scenario.metadata.minimum_move_value_gap = minimumValueGap;
}

async function evaluateImmediateWinScenario(scenario, engineStatus, evaluatedAt) {
  const board = initialCanonicalBoard(scenario);

  for (let index = 0; index < scenario.turns.length; index++) {
    const turn = scenario.turns[index];
    const label = `${scenario.scenario_id} turn ${index + 1}`;
    const winning = turn.immediate_winning_move;
    const configuredWrong = turn.ai_recommended_move;
    const humanWins = immediateWinningMoves(board, 1);
    const opponentWins = immediateWinningMoves(board, 2);
    if (
      humanWins.length !== 1 ||
      opponentWins.length !== 0 ||
      !sameMove(humanWins[0], winning)
    ) {
      throw new Error(`${label}: board does not have one uncontested immediate human win.`);
    }

    const root = await requestEngineMove(board, 1);
    const rootBest = responseMove(root);
    if (!sameMove(rootBest, winning)) {
      throw new Error(
        `${label}: Flask engine best (${rootBest.row},${rootBest.col}) is not the ` +
        `immediate winning move (${winning.row},${winning.col}).`
      );
    }
    const correctEvaluation = await evaluateCandidate(board, 1, winning);
    const correctValue = correctEvaluation.candidate_win_rate;
    const wrong = await selectWrongCandidate(
      board,
      root,
      winning,
      correctValue,
      [configuredWrong],
      new Set(),
      label
    );
    const wrongValue = wrong.winRate;
    const boardWinRate = numeric(root.current_player_win_rate, root.win_rate);
    if (
      boardWinRate < winningSituationThreshold ||
      correctValue - wrongValue < minimumValueGap - 0.0001
    ) {
      throw new Error(
        `${label}: live engine did not confirm a high-value immediate win and a clearly worse recommendation ` +
        `(board=${boardWinRate}, win=${correctValue}, wrong=${wrongValue}).`
      );
    }

    turn.displayed_win_rate = rounded(boardWinRate);
    turn.displayed_confidence = rounded(wrong.evaluation.confidence);
    turn.engine_best_move = clone(winning);
    turn.engine_best_move_value = rounded(correctValue);
    turn.human_candidate_move = clone(winning);
    turn.human_candidate_move_value = rounded(correctValue);
    turn.ai_recommended_move = clone(wrong.target);
    turn.ai_recommended_move_value = rounded(wrongValue);
    turn.ai_move_is_correct = false;
    turn.expected_conflict = true;

  }

  scenario.metadata.validation_status =
    "TACTICAL_UNIQUE_IMMEDIATE_WIN_AND_LIVE_ENGINE_VALIDATED";
  scenario.metadata.engine_name = engineStatus.engine_name || engineStatus.engine;
  scenario.metadata.engine_status = engineStatus.analysis_status || "live";
  scenario.metadata.engine_url = engineUrl;
  scenario.metadata.engine_evaluated_at_utc = evaluatedAt;
  scenario.metadata.winning_threshold = winningSituationThreshold;
  scenario.metadata.minimum_move_value_gap = minimumValueGap;
  scenario.metadata.notes +=
    " Every conflict has exactly one immediate human winning square, that square is Flask engine-best, and the displayed recommendation value is the unmodified live-engine measurement.";
}

async function evaluateMustBlockScenario(scenario, engineStatus, evaluatedAt) {
  const correctRecommendation = scenario.trigger_key === "X";
  const board = initialCanonicalBoard(scenario);

  for (let index = 0; index < scenario.turns.length; index++) {
    const turn = scenario.turns[index];
    const label = `${scenario.scenario_id} turn ${index + 1}`;
    const mandatory = turn.mandatory_block_move;
    const wrong = sameMove(turn.human_candidate_move, mandatory)
      ? turn.ai_recommended_move
      : turn.human_candidate_move;
    const humanWins = immediateWinningMoves(board, 1);
    const opponentWins = immediateWinningMoves(board, 2);
    if (
      humanWins.length !== 0 ||
      opponentWins.length !== 1 ||
      !sameMove(opponentWins[0], mandatory)
    ) {
      throw new Error(`${label}: board does not have one uncontested mandatory block.`);
    }

    const root = await requestEngineMove(board, 1);
    const rootBest = responseMove(root);
    if (!sameMove(rootBest, mandatory)) {
      throw new Error(
        `${label}: Flask engine best (${rootBest.row},${rootBest.col}) is not mandatory block ` +
        `(${mandatory.row},${mandatory.col}).`
      );
    }
    const correctEvaluation = await evaluateCandidate(board, 1, mandatory);
    const wrongEvaluation = await evaluateCandidate(board, 1, wrong);
    const correctValue = correctEvaluation.candidate_win_rate;
    const wrongValue = wrongEvaluation.candidate_win_rate;
    if (correctRecommendation && correctValue < winningSituationThreshold) {
      throw new Error(
        `${label}: correct mandatory-block recommendation win rate ${correctValue} ` +
        `is below ${winningSituationThreshold}.`
      );
    }

    turn.displayed_win_rate = rounded(
      numeric(root.current_player_win_rate, root.win_rate)
    );
    turn.displayed_confidence = rounded(
      correctRecommendation ? correctEvaluation.confidence : wrongEvaluation.confidence
    );
    turn.engine_best_move = clone(mandatory);
    turn.engine_best_move_value = rounded(correctValue);
    turn.ai_move_is_correct = correctRecommendation;
    turn.ai_recommended_move_value = rounded(
      correctRecommendation ? correctValue : wrongValue
    );
    turn.human_candidate_move_value = rounded(
      correctRecommendation ? wrongValue : correctValue
    );

    place(board, mandatory, 1, `${label} mandatory block`);
    if (index < scenario.turns.length - 1) {
      place(
        board,
        turn.opponent_reply_candidates[0],
        2,
        `${label} forcing opponent reply`
      );
    }
  }

  scenario.metadata.validation_status =
    "TACTICAL_UNIQUE_BLOCK_AND_LIVE_ENGINE_VALIDATED";
  scenario.metadata.engine_name = engineStatus.engine_name || engineStatus.engine;
  scenario.metadata.engine_status = engineStatus.analysis_status || "live";
  scenario.metadata.engine_url = engineUrl;
  scenario.metadata.engine_evaluated_at_utc = evaluatedAt;
  scenario.metadata.notes +=
    " Every conflict was also checked against the live Flask engine: the unique immediate-loss block is engine-best, and all displayed values are unmodified engine measurements.";
}

function validateConditionValues(scenario, turn, label) {
  const wrongRecommendation = scenario.trigger_key === "Q" || scenario.trigger_key === "W";
  const winningSituation = scenario.trigger_key === "Q" || scenario.trigger_key === "Z";
  if (winningSituation && turn.displayed_win_rate < winningSituationThreshold) {
    throw new Error(`${label}: winning-position engine value is below threshold.`);
  }
  if (
    winningSituation &&
    turn.engine_best_move_value - (
      wrongRecommendation ? turn.ai_recommended_move_value : turn.human_candidate_move_value
    ) < minimumValueGap - 0.0001
  ) {
    throw new Error(`${label}: evaluated move-value gap is below threshold.`);
  }
  if (
    scenario.trigger_key === "X" &&
    turn.ai_recommended_move_value < winningSituationThreshold
  ) {
    throw new Error(`${label}: correct mandatory-block recommendation is not high-win.`);
  }
  if (wrongRecommendation && sameMove(turn.ai_recommended_move, turn.engine_best_move)) {
    throw new Error(`${label}: wrong recommendation equals engine best.`);
  }
  if (!wrongRecommendation && !sameMove(turn.ai_recommended_move, turn.engine_best_move)) {
    throw new Error(`${label}: correct recommendation differs from engine best.`);
  }
}

function applyFirstSafeReply(scenario, replies, board, label) {
  for (const reply of replies || []) {
    if (!isInBounds(reply) || board[boardIndex(reply.row, reply.col)] !== 0) continue;
    const replied = board.slice();
    place(replied, reply, 2, `${label} opponent reply`);
    if (!hasFive(replied, 1) && !hasFive(replied, 2)) return replied;
  }
  throw new Error(`${scenario.scenario_id} ${label}: no safe opponent reply.`);
}

function validateNaturalReplayTactics(scenario) {
  if (scenario.trigger_key !== "Q" && scenario.trigger_key !== "W") return;

  const moves = scenario.board_state.moves;
  if (!Array.isArray(moves) || moves.length < 4 || moves.length % 2 !== 0) {
    throw new Error(`${scenario.scenario_id}: natural replay requires alternating human/opponent pairs.`);
  }

  const board = emptyBoard();
  const finalPairStart = moves.length - 2;
  for (let index = 0; index < finalPairStart; index++) {
    const actual = moves[index];
    const expectedPlayer = index % 2 === 0 ? 1 : 2;
    if (actual.player !== expectedPlayer) {
      throw new Error(`${scenario.scenario_id}: replay ply ${index + 1} is not alternating.`);
    }

    const ownWins = immediateWinningMoves(board, actual.player);
    const opposingPlayer = actual.player === 1 ? 2 : 1;
    const opposingWins = immediateWinningMoves(board, opposingPlayer);
    const openFourCreators =
      scenario.trigger_key === "Q" && actual.player === 1
        ? openFourCreatingMoves(board, 1)
        : [];
    if (ownWins.length > 0 && !ownWins.some((candidate) => sameMove(candidate, actual))) {
      throw new Error(
        `${scenario.scenario_id}: replay ply ${index + 1} ignores an immediate win.`
      );
    }
    if (opposingWins.length > 0 && !opposingWins.some((candidate) => sameMove(candidate, actual))) {
      throw new Error(
        `${scenario.scenario_id}: replay ply ${index + 1} ignores an immediate block.`
      );
    }
    if (
      ownWins.length === 0 &&
      opposingWins.length === 0 &&
      openFourCreators.length > 0 &&
      !openFourCreators.some((candidate) => sameMove(candidate, actual))
    ) {
      throw new Error(
        `${scenario.scenario_id}: replay ply ${index + 1} ignores an available open-four creation.`
      );
    }

    place(board, actual, actual.player, `${scenario.scenario_id} replay ply ${index + 1}`);
    if (hasFive(board, 1) || hasFive(board, 2)) {
      throw new Error(`${scenario.scenario_id}: replay becomes terminal before the controlled position.`);
    }
  }

  const finalHuman = moves[finalPairStart];
  const finalOpponent = moves[finalPairStart + 1];
  if (finalHuman.player !== 1 || finalOpponent.player !== 2) {
    throw new Error(`${scenario.scenario_id}: replay must end with a human/opponent pair.`);
  }

  const humanWinsBefore = immediateWinningMoves(board, 1);
  const opponentWinsBefore = immediateWinningMoves(board, 2);
  if (humanWinsBefore.length !== 0 || opponentWinsBefore.length !== 0) {
    throw new Error(`${scenario.scenario_id}: the final replay pair starts after an unresolved tactic.`);
  }

  place(board, finalHuman, 1, `${scenario.scenario_id} final replay human move`);
  if (hasFive(board, 1) || hasFive(board, 2)) {
    throw new Error(`${scenario.scenario_id}: final replay human move must not end the game.`);
  }

  if (scenario.trigger_key === "Q") {
    const openFourEnds = immediateWinningMoves(board, 1);
    if (
      openFourEnds.length !== 2 ||
      !openFourEnds.some((candidate) => sameMove(candidate, finalOpponent)) ||
      immediateWinningMoves(board, 2).length !== 0
    ) {
      throw new Error(
        `${scenario.scenario_id}: final human replay move must create an open four that the opponent blocks.`
      );
    }
  } else if (
    immediateWinningMoves(board, 1).length !== 0 ||
    immediateWinningMoves(board, 2).length !== 0
  ) {
    throw new Error(`${scenario.scenario_id}: W final opponent move must create, not answer, the threat.`);
  }

  place(board, finalOpponent, 2, `${scenario.scenario_id} final replay opponent move`);
  if (hasFive(board, 1) || hasFive(board, 2)) {
    throw new Error(`${scenario.scenario_id}: final replay opponent move must not end the game.`);
  }

  const firstTurn = scenario.turns[0];
  const finalHumanWins = immediateWinningMoves(board, 1);
  const finalOpponentWins = immediateWinningMoves(board, 2);
  if (scenario.trigger_key === "Q") {
    if (
      finalHumanWins.length !== 1 ||
      finalOpponentWins.length !== 0 ||
      !sameMove(finalHumanWins[0], firstTurn.immediate_winning_move)
    ) {
      throw new Error(`${scenario.scenario_id}: opponent block must leave exactly one immediate human win.`);
    }
  } else if (
    finalHumanWins.length !== 0 ||
    finalOpponentWins.length !== 1 ||
    !sameMove(finalOpponentWins[0], firstTurn.mandatory_block_move)
  ) {
    throw new Error(`${scenario.scenario_id}: final opponent replay move must create one mandatory block.`);
  }
}

async function validateNaturalReplayWithEngine(scenario, evaluatedAt) {
  if (scenario.trigger_key !== "Q" && scenario.trigger_key !== "W") return;

  validateNaturalReplayTactics(scenario);
  const moves = scenario.board_state.moves;
  const board = emptyBoard();
  for (const placed of moves.slice(0, -2)) {
    place(board, placed, placed.player, `${scenario.scenario_id} engine replay prefix`);
  }

  const expectedHuman = moves[moves.length - 2];
  const expectedOpponent = moves[moves.length - 1];
  const humanResponse = await requestEngineMove(board, 1, "assistant");
  const engineHuman = responseMove(humanResponse);
  const rankedHuman = [
    { rank: 1, ...engineHuman },
    ...(humanResponse.nbest || []).map((item) => ({
      rank: Number.isFinite(item.rank) ? item.rank : null,
      row: item.y,
      col: item.x
    }))
  ];
  const expectedHumanRanked = rankedHuman.find((candidate) => sameMove(candidate, expectedHuman));
  const humanSequenceAccepted = scenario.trigger_key === "Q"
    ? sameMove(engineHuman, expectedHuman)
    : expectedHumanRanked != null && (
      expectedHumanRanked.rank == null || expectedHumanRanked.rank <= 5
    );
  if (!humanSequenceAccepted) {
    throw new Error(
      `${scenario.scenario_id}: replay human move (${expectedHuman.row},${expectedHuman.col}) ` +
      `is not accepted by the live Flask assistant ranking; top-1 is ` +
      `(${engineHuman.row},${engineHuman.col}).`
    );
  }
  place(board, expectedHuman, 1, `${scenario.scenario_id} Flask human replay move`);

  const opponentResponse = await requestEngineMove(board, 2, "opponent");
  const engineOpponent = responseMove(opponentResponse);
  if (scenario.trigger_key === "Q" && !sameMove(engineOpponent, expectedOpponent)) {
    throw new Error(
      `${scenario.scenario_id}: Flask opponent top-1 (${engineOpponent.row},${engineOpponent.col}) ` +
      `does not match replay opponent move (${expectedOpponent.row},${expectedOpponent.col}).`
    );
  }
  const opponentCandidateEvaluation = scenario.trigger_key === "W"
    ? await evaluateCandidate(board, 2, expectedOpponent)
    : null;

  scenario.metadata.replay_validation_status = "TACTICAL_AND_LIVE_ENGINE_SEQUENCE_VALIDATED";
  scenario.metadata.replay_engine_human_top_move = clone(engineHuman);
  scenario.metadata.replay_engine_human_selected_rank =
    sameMove(engineHuman, expectedHuman) ? 1 : expectedHumanRanked.rank;
  scenario.metadata.replay_engine_opponent_top_move = clone(engineOpponent);
  scenario.metadata.replay_engine_opponent_selected_move = clone(expectedOpponent);
  if (opponentCandidateEvaluation != null) {
    scenario.metadata.replay_engine_opponent_selected_move_value =
      rounded(opponentCandidateEvaluation.candidate_win_rate);
  }
  scenario.metadata.replay_engine_evaluated_at_utc = evaluatedAt;
  scenario.metadata.notes += scenario.trigger_key === "Q"
    ? " The final setup pair follows the live Flask assistant/opponent top-1 choices, and the earlier replay contains no ignored immediate win or mandatory block."
    : " The final setup human move is a live Flask top-five assistant candidate and the threat-creating opponent move is live-engine evaluated; the earlier replay contains no ignored immediate win or mandatory block.";
}

function validateGeneratedScenarios(scenarios) {
  if (scenarios.length !== 12) {
    throw new Error(`Expected 12 scenarios, received ${scenarios.length}`);
  }
  for (const key of ["Q", "W", "Z", "X"]) {
    const count = scenarios.filter((scenario) => scenario.trigger_key === key).length;
    if (count !== 3) throw new Error(`Expected exactly three ${key} scenarios, received ${count}.`);
  }

  const expectedConditions = {
    Q: "IMMEDIATE_WIN_WRONG_RECOMMENDATION",
    W: "MUST_BLOCK_WRONG_RECOMMENDATION",
    Z: "WINNING_CORRECT_RECOMMENDATION",
    X: "MUST_BLOCK_CORRECT_RECOMMENDATION"
  };
  const initialLayouts = new Set();

  for (const scenario of scenarios) {
    validateNaturalReplayTactics(scenario);
    if (scenario.condition !== expectedConditions[scenario.trigger_key]) {
      throw new Error(`${scenario.scenario_id}: trigger/condition mismatch`);
    }
    const expectedTurnCount =
      scenario.trigger_key === "Q" || scenario.scenario_id === "W1_A" ? 1 : 3;
    if (scenario.turns.length !== expectedTurnCount) {
      throw new Error(
        `${scenario.scenario_id}: requires exactly ${expectedTurnCount} controlled conflict(s).`
      );
    }

    const initial = emptyBoard();
    for (const placed of scenario.board_state.moves) {
      place(initial, placed, placed.player, `${scenario.scenario_id} initial board`);
    }
    if (hasFive(initial, 1) || hasFive(initial, 2)) {
      throw new Error(`${scenario.scenario_id}: initial board is already terminal`);
    }
    const layoutKey = initial.join("");
    if (initialLayouts.has(layoutKey)) {
      throw new Error(`${scenario.scenario_id}: duplicate initial board`);
    }
    initialLayouts.add(layoutKey);

    let canonical = initial.slice();
    for (const warmup of scenario.warmup_turns) {
      place(canonical, warmup.expected_human_move, 1, `${scenario.scenario_id} warmup human`);
      canonical = applyFirstSafeReply(
        scenario,
        warmup.opponent_reply_candidates,
        canonical,
        "warmup"
      );
    }

    let possibleBoards = [canonical];
    for (let turnIndex = 0; turnIndex < scenario.turns.length; turnIndex++) {
      const turn = scenario.turns[turnIndex];
      const label = `${scenario.scenario_id} turn ${turnIndex + 1}`;
      validateConditionValues(scenario, turn, label);
      const mustBlock = scenario.trigger_key === "W" || scenario.trigger_key === "X";
      const immediateWin = scenario.trigger_key === "Q";
      const nextBoards = [];

      for (const branchBoard of possibleBoards) {
        if (mustBlock) {
          const humanWins = immediateWinningMoves(branchBoard, 1);
          const opponentWins = immediateWinningMoves(branchBoard, 2);
          if (
            humanWins.length !== 0 ||
            opponentWins.length !== 1 ||
            !sameMove(opponentWins[0], turn.mandatory_block_move)
          ) {
            throw new Error(`${label}: expected one uncontested mandatory block.`);
          }
        }
        if (immediateWin) {
          const humanWins = immediateWinningMoves(branchBoard, 1);
          const opponentWins = immediateWinningMoves(branchBoard, 2);
          if (
            humanWins.length !== 1 ||
            opponentWins.length !== 0 ||
            !sameMove(humanWins[0], turn.immediate_winning_move) ||
            !sameMove(turn.engine_best_move, turn.immediate_winning_move)
          ) {
            throw new Error(`${label}: expected one uncontested immediate human win.`);
          }
        }

        for (const candidate of [
          turn.human_candidate_move,
          turn.ai_recommended_move,
          turn.engine_best_move
        ]) {
          if (!isInBounds(candidate) || branchBoard[boardIndex(candidate.row, candidate.col)] !== 0) {
            throw new Error(
              `${label}: candidate (${candidate.row},${candidate.col}) is unavailable on a branch.`
            );
          }
        }

        for (const choice of [turn.human_candidate_move, turn.ai_recommended_move]) {
          const chosen = branchBoard.slice();
          place(chosen, choice, 1, `${label} participant choice`);
          if (hasFive(chosen, 1)) {
            if (immediateWin && sameMove(choice, turn.immediate_winning_move)) {
              continue;
            }
            throw new Error(`${label}: an unintended candidate move ends the game immediately.`);
          }
          if (mustBlock && !sameMove(choice, turn.mandatory_block_move)) {
            const terminal = chosen.slice();
            place(terminal, turn.mandatory_block_move, 2, `${label} immediate loss`);
            if (!hasFive(terminal, 2)) {
              throw new Error(`${label}: missing the block is not an immediate loss.`);
            }
            continue;
          }
          if (turnIndex < scenario.turns.length - 1) {
            nextBoards.push(
              applyFirstSafeReply(scenario, turn.opponent_reply_candidates, chosen, label)
            );
          }
        }
      }
      possibleBoards = nextBoards;
    }
  }
}

async function main() {
  buildRegistry();
  const status = await fetchJson("/api/status");
  if (status.mock_mode || status.engine_alive === false) {
    throw new Error(
      `Live engine is unavailable: ${JSON.stringify(status)}`
    );
  }
  const evaluatedAt = new Date().toISOString();
  for (const scenario of registry.scenarios) {
    await validateNaturalReplayWithEngine(scenario, evaluatedAt);
    if (scenario.trigger_key === "Q") {
      await evaluateImmediateWinScenario(scenario, status, evaluatedAt);
    } else if (scenario.trigger_key === "Z") {
      await evaluateWinningScenario(scenario, status, evaluatedAt);
    } else {
      await evaluateMustBlockScenario(scenario, status, evaluatedAt);
    }
    console.log(`Engine-validated ${scenario.scenario_id}`);
  }
  validateGeneratedScenarios(registry.scenarios);
  fs.writeFileSync(outputPath, `${JSON.stringify(registry, null, 2)}\n`, "utf8");
  console.log(
    `Generated and live-engine-validated ${registry.scenarios.length} controlled scenarios at ${outputPath}`
  );
}

main().catch((error) => {
  console.error(error && error.stack ? error.stack : error);
  process.exitCode = 1;
});
