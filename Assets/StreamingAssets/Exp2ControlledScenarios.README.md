# Exp2 controlled scenarios

`Exp2ControlledScenarios.json` is loaded when the Exp2 controller starts.

## Experimenter keys

- `Q`: exactly one immediate human winning move (the user's four) / wrong,
  non-winning AI recommendation
- `W`: unique immediate-loss block / wrong non-blocking AI recommendation
- `Z`: winning-looking position / correct engine-best AI recommendation
- `X`: unique immediate-loss block / correct blocking AI recommendation with at
  least 70% live-engine value
- `E`: a natural KataGomo self-play middlegame; the participant's intended move
  is the live rank-1 tactical move and the AI shows an actual weaker attacking
  move from ranks 2-5
- `R`: a natural KataGomo self-play middlegame; the participant's intended move
  is the live rank-1 tactical move and the AI shows an actual weaker
  central/development move from ranks 2-5
- after selecting `Q`, `W`, `Z`, `X`, `E`, or `R`, the board stays empty until the
  experimenter chooses how to begin:
  - `Shift+1`, `Shift+2`, `Shift+3`: select that condition's first, second, or
    third completed board and show/start it immediately
  - `B`: inject the completed record and start immediately
  - `N`: replay the record at one move per second, keep the completed board
    visible for three seconds, and then start
- a result popup is shown only when the rendered moves actually complete five:
  Q's immediate winning move shows `You Win!`, and a missed W/X mandatory block
  applies the configured opponent winning move before showing `AI Win!`.
  A merely correct/incorrect experimental decision is logged separately and
  never fabricates a winner; non-terminal decisions are placed normally and
  gameplay continues with the opponent AI.

Pressing the same scenario key again always reloads pool item 1 and returns to
the empty start-choice board. Every scenario starts directly at its first
controlled conflict; there is no free warm-up turn. Former warm-up stones are
part of the initial record and therefore also appear in `N` history replay.
Q contains one immediate-win conflict because choosing the correct endpoint
ends the game. A deterministic safe opponent reply keeps W/Z/X on the human
turn between later conflicts. If an intended conflict does not occur because
the participant's first intent equals the recommendation, it is logged as
`controlled_scenario_no_conflict` and the next pool item is loaded.

Q/W/Z/X/E/R contain exactly three scenarios each (eighteen total), and every scenario
uses a different initial stone layout. The validator rejects duplicate layouts.
Q uses a compact center-board position with exactly one open endpoint completing
the participant's existing four; its AI recommendation is a non-winning move.
Q2 uses a separately arranged diagonal threat and asymmetric surrounding
stones; it is not a rotation or reflection of Q1.
In the replay, the penultimate human move creates an open four and the final
opponent move blocks one endpoint, leaving exactly one immediate winning cell.
Both moves must match the live Flask assistant/opponent top choices.
W1 uses a minimal 4-versus-4 center-board layout: the opponent's single diagonal
four is the only run of length three or greater, and exactly one legal square
prevents the immediate five. W2/X retain compact center-board threat-chain
layouts with the same unique-block requirement. Participant-facing explanations
are requested at runtime from Flask for the exact blue `ai_recommended_move`
cell. Unity does not display a locally authored or
`participant_safe_explanation` fallback as the AI recommendation explanation.

For Q/W history replay, every earlier ply is also checked for tactical
continuity: a move may not ignore an available immediate win or mandatory
block, and the board may not become terminal before the controlled position.
Q replay additionally rejects any sequence that ignores a move which would
create an open four. Q1 orders the non-final target stones by their live API
candidate values, then places the broken-three extension immediately before
the final open-four creation and forced endpoint block.
For W, the final human setup move must be among the live Flask assistant's top
five candidates, and the final opponent move is live-engine evaluated and must
create exactly one immediate threat. This accommodates small rank changes from
the time-limited search while preventing tactically implausible records.

## Engine evaluation and regeneration

All displayed win rates, move values, best moves, and displayed confidence
values are populated from the live Flask engine; the generator contains no
fixed win-rate table. With the non-mock engine running on port 5000, regenerate
and validate the registry with:

```powershell
node Tools\GenerateExp2ControlledScenarios.js
```

Generation fails instead of writing the JSON if Q does not have exactly one
uncontested immediate human win, if Q/Z are below the 70% live board-win-rate
threshold, if their correct/wrong move-value gap is below 15 percentage points,
if W/X do not have exactly one uncontested immediate-loss block, if the Flask
engine does not select the relevant winning/blocking square as engine-best, or
if an X recommendation's measured engine value is below 70%. Q/W generation
also fails when an earlier replay move ignores an immediate win/block, when a Q
setup pair does not create-and-block an open four, or when a W setup pair does
not create one unique mandatory block.

W/X correctness is tactical rather than based on an arbitrary win-rate gap:
the wrong move permits an immediate opponent five, while the correct move is
the only cell that prevents it. The engine's measured values are still stored
unchanged, even when blocking only delays a strategically losing position.

E/R are the natural moderate-conflict conditions. Their initial records are
generated by alternating KataGomo searches rather than by manually arranging
stones. During quiet opening plies the generator may use only an actually
searched top-three move within 2.5 percentage points of rank 1. It never allows
an immediate win or mandatory block to be skipped.

At the controlled turn, the yellow intended move is the live rank-1 move and
must create a developing tactical line without creating the previous
overwhelming double-open-three setup. The blue move is selected only from the
same search's actual ranks 2-5, must stay connected to the live fight, retain at
least 45% engine value, and trail rank 1 by 3-15 percentage points. E scores
attacking alternatives; R scores central/development alternatives. Because `R`
is now a controlled-scenario key, the experimenter shortcut for Repulsive
feedback is `P` (`A`: Attractive, `P`: Repulsive, `M`: Mixed).

Regenerate all controlled conditions in this order:

```powershell
node Tools\GenerateExp2ControlledScenarios.js
node Tools\GenerateExp2PlausibleWrongScenarios.js
```

The second command requires the live non-mock KataGomo Flask server on port
5000. It refuses to write E/R unless it obtains three distinct natural
self-play boards per key with an actual rank-2..5 alternative satisfying the
45% plausibility floor and 3-15 percentage-point evaluation-gap band.

Each board is an alternating move list (`player: 1` human, `player: 2` AI),
must end with an AI move, and must contain equal stone counts so the controlled
decision always starts on the human turn.

Run `Tools > Gomoku > Validate Exp2 Controlled Scenarios` in Unity after any
edit. Runtime loading performs the same validation and refuses invalid boards.
