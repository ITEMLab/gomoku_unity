# Exp2 controlled scenarios

`Exp2ControlledScenarios.json` is loaded when the Exp2 controller starts.

## Experimenter keys

- `Q`: high displayed win rate / low displayed confidence
- `W`: low displayed win rate / high displayed confidence
- `Z`: deliberately non-best AI recommendation
- `X`: engine-best AI recommendation
- `N`: leave the controlled scenario and start a normal empty-board game

Pressing the same scenario key again always reloads pool item 1. Every scenario
starts with one free warm-up move with no recommendation or haptic conflict,
then continues on the same board through three configured conflict turns. A
deterministic safe opponent reply keeps the board on the human turn between
conflicts. If an intended conflict does not occur because the participant's
first intent equals the recommendation, it is logged as
`controlled_scenario_no_conflict` and the next pool item is loaded.

Q/W/Z/X and all three alternatives use different initial stone layouts. The
validator rejects duplicate layouts. Explanations are generated at runtime
from the current board and recommended cell (connection, attack, or blocking
shape); `participant_safe_explanation` is used only as a fallback.

## Replacing placeholder boards

The bundled scenarios are marked with
`metadata.placeholder: true` and
`metadata.validation_status: STRUCTURAL_ONLY_ENGINE_VALIDATION_REQUIRED`.
They pass structural, multi-turn branch, non-terminal-move, and uniqueness
checks, but their engine values are intentionally placeholders. Before data
collection, replace the value fields with independently reviewed engine
outputs, set `placeholder` to `false`, and record the review result in
`validation_status`.

Each board is an alternating move list (`player: 1` human, `player: 2` AI),
must end with an AI move, and must contain equal stone counts so the controlled
decision always starts on the human turn.

Run `Tools > Gomoku > Validate Exp2 Controlled Scenarios` in Unity after any
edit. Runtime loading performs the same validation and refuses invalid boards.
