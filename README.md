# Phantom Touch X Gomoku Unity

Unity project for a haptic Gomoku experiment using the 3D Systems HapticsDirect plugin, Phantom Touch/Touch X hardware, and a local Rapfi-compatible Gomoku AI server.

The main experiment scenes present a fixed-size Gomoku board with haptic placement, AI recommendations, physical conflict feedback, controlled records, and shared XAI feedback modes. Korean and English UI scene variants are both included.

## Project Version

- Unity Editor: `6000.2.7f2`
- Input package: `com.unity.inputsystem`
- UI package: `com.unity.ugui`
- Haptic SDK assets: `Assets/3DSystems/HapticsDirect`
- Default AI server URL in scenes/scripts: `http://127.0.0.1:5000`

## Folder Structure

```text
.
|-- Assets/
|   |-- 3DSystems/
|   |   `-- HapticsDirect/
|   |       |-- Documentation/
|   |       |   `-- HapticsDirect_Unity.pdf
|   |       |-- FeaturesScenes/
|   |       |   |-- Exp1.unity
|   |       |   |-- Exp1_en.unity
|   |       |   |-- Exp2.unity
|   |       |   |-- Exp2_en.unity
|   |       |   |-- GomokuHapticScene.unity
|   |       |   |-- GomokuPilotTestScene.unity
|   |       |   |-- HapticCollisions.unity
|   |       |   |-- HapticMaterialBasic.unity
|   |       |   |-- HapticMaterialCombination.unity
|   |       |   `-- HapticPainting.unity
|   |       |-- HapticPlugin/
|   |       |   |-- HapticsDirect.dll
|   |       |   |-- hd.dll
|   |       |   `-- hdu.lib
|   |       |-- HapticScripts/
|   |       |-- Prefabs/
|   |       `-- Resources/
|   |-- Editor/
|   |   `-- GomokuHapticSceneSetup.cs
|   |-- Gomoku/
|   |   `-- Prefabs/
|   |       |-- BlackStone.prefab
|   |       |-- WhiteStone.prefab
|   |       `-- SuggestionStone.prefab
|   |-- Prefabs/
|   |   |-- BlackStone.prefab
|   |   `-- WhiteStone.prefab
|   |-- Scenes/
|   |   `-- SampleScene.unity
|   |-- Screenshots/
|   |   |-- gomoku_fullscreen_status_preview.png
|   |   `-- gomoku_haptic_setup_preview.png
|   |-- Scripts/
|   |   |-- CircleGraphic.cs
|   |   |-- DashedCircleGraphic.cs
|   |   |-- Exp2ControlledScenarioConfig.cs
|   |   |-- Exp2PhantomVirtualTouchGomoku.cs
|   |   |-- GomokuApiClient.cs
|   |   |-- GomokuExperimentLogger.cs
|   |   |-- GomokuExperimentSessionPrompt.cs
|   |   |-- GomokuGridDrawer.cs
|   |   |-- PhantomVirtualTouchGomoku.cs
|   |   |-- SharedCalibrationProfileStore.cs
|   |   |-- TipOffsetCalibration.cs
|   |   `-- UnityGomokuBoard.cs
|   |-- StreamingAssets/
|   |   |-- Exp2ControlledScenarios.json
|   |   |-- Exp2ControlledScenarios_en.json
|   |   |-- shared_calibration_best.json
|   |   `-- tip_calibration.json
|   |-- _Recovery/
|   |   |-- 0.unity
|   |   `-- 0 (1).unity
|   `-- InputSystem_Actions.inputactions
|-- Packages/
|   |-- manifest.json
|   `-- packages-lock.json
|-- ProjectSettings/
|-- UserSettings/
|-- Phantom Touch X.sln
|-- Assembly-CSharp.csproj
`-- Assembly-CSharp-Editor.csproj
```

Generated Unity folders such as `Library/`, `Temp/`, `Logs/`, and `obj/` are local build/editor artifacts and are ignored by Git.

## Main Scenes

- `Assets/3DSystems/HapticsDirect/FeaturesScenes/Exp1.unity`
  - Korean Exp1 scene for practice/manual/conflict-none/repulsive/attractive conditions and force testing.

- `Assets/3DSystems/HapticsDirect/FeaturesScenes/Exp1_en.unity`
  - English UI copy of Exp1. The scene uses the same objects and assets with the controller `uiLanguage` set to English.

- `Assets/3DSystems/HapticsDirect/FeaturesScenes/Exp2.unity`
  - Korean Exp2 scene for baseline touch, remote control, BE-HSC, HSC, selectable haptic feedback, and controlled records.

- `Assets/3DSystems/HapticsDirect/FeaturesScenes/Exp2_en.unity`
  - English UI copy of Exp2. The scene uses `Exp2ControlledScenarios_en.json` for participant-facing controlled-record explanations.

- `Assets/3DSystems/HapticsDirect/FeaturesScenes/GomokuHapticScene.unity`
  - Earlier primary haptic Gomoku setup scene.

- `Assets/3DSystems/HapticsDirect/FeaturesScenes/GomokuPilotTestScene.unity`
  - Pilot-test scene for the Gomoku haptic workflow.

- `Assets/_Recovery/0.unity` and `Assets/_Recovery/0 (1).unity`
  - Unity recovery scenes that also contain Gomoku/Phantom Touch objects.
  - Keep these only if they are still useful for recovering or comparing scene states.

- `Assets/Scenes/SampleScene.unity`
  - Default Unity sample scene.

## Key Scripts

- `GomokuApiClient.cs`
  - Talks to the Gomoku AI server.
  - Supports `RapfiStateless` and `LegacyStateful` API modes.
  - Enforces a fixed 13x13 board.
  - Uses `/api/status`, `/api/config`, `/api/move`, and `/api/evaluate_move` in Rapfi stateless mode.
  - Keeps local stateless board history and supports undo.

- `UnityGomokuBoard.cs`
  - Renders stones, suggestions, win state, and opponent-last-move markers.
  - Bridges UI board input to `GomokuApiClient`.
  - Can run with API-backed or local board state.

- `PhantomVirtualTouchGomoku.cs`
  - Exp1 controller. Maps the Phantom Touch stylus to Gomoku board cells.
  - Handles calibration, haptic button input, keyboard fallback, physical conflict modes, force testing, XAI force guidance, experiment logging, and Korean/English runtime UI text.

- `Exp2PhantomVirtualTouchGomoku.cs`
  - Exp2 controller. Handles baseline touch, remote control, BE-HSC, HSC, touch-source classification, controlled records, post calibration, coordinate overlay, experiment logging, and Korean/English runtime UI text.

- `GomokuExperimentSessionPrompt.cs`
  - Shared participant/session startup prompt used by experiment scenes.

- `Exp2ControlledScenarioConfig.cs`
  - Loads and validates Exp2 controlled-record JSON from `Assets/StreamingAssets`.

- `TipOffsetCalibration.cs`
  - Developer calibration utilities for Phantom tip offset collection, solving, validation, and on-screen status.

- `GomokuGridDrawer.cs`
  - Draws the fixed 13x13 UI grid in edit mode and play mode.

- `CircleGraphic.cs`
  - Lightweight UI circle renderer used for stones, markers, and previews.

- `GomokuHapticSceneSetup.cs`
  - Unity Editor setup utility available from `Tools > Gomoku > Setup Haptic Gomoku Scene`.
  - Rebuilds the primary Gomoku UI, prefabs, API object, board object, grid drawer, haptic controller, and event system.

## Controls

Keyboard fallback controls are defined in the experiment controllers.

### Exp1

| Key | Action |
| --- | --- |
| `0` | Practice mode |
| `1` | Manual mode |
| `2` | Conflict None |
| `3` | Conflict Repulsive |
| `4` | Conflict Attractive |
| `F11` | Force Test |
| `A` / `R` | Attractive / Repulsive force-test direction |
| `1`-`7` | Force-test maximum force selection |
| `Z` | Log discomfort during force testing |
| `E` | Toggle XAI information |
| `X` | Toggle confidence value |
| `M` | Toggle confidence force mapping / static force |
| `V` | Toggle force-field visualization |
| `F` | Toggle force output panel |
| `H` | Toggle mode guide |
| `C` | Restart calibration |
| `T` | Toggle stylus-button placement |
| `S` | Toggle stylus shadow |
| `N` | New game |

### Exp2

| Key | Action |
| --- | --- |
| `0` | Baseline Touch |
| `1` | Remote Control |
| `2` | BE-HSC |
| `3` | HSC |
| `A` / `P` / `M` | Attractive / Repulsive / Mixed haptic feedback |
| `Q`, `W`, `Z`, `X`, `E`, `R` | Load controlled-record condition pools |
| `Shift+1`-`Shift+3` | Directly select a board in the active controlled-record pool |
| `B` | Start selected controlled board immediately |
| `N` | New game, or replay the active controlled record from the first move |
| `F1` | Pen/Finger touch classification test |
| `F9` | Tip calibration |
| `F10` | Manual XY/post calibration flow |
| `V` | Toggle Remote coordinate overlay |
| `H` | Toggle mode guide |
| `C` | Restart calibration |
| `T` | Toggle stylus-button placement |
| `S` | Toggle stylus shadow |

The haptic button is enabled by default with `hapticButtonIndex = 0`.

## AI Server Contract

The default configuration expects a local HTTP server at:

```text
http://127.0.0.1:5000
```

In `RapfiStateless` mode, Unity calls:

- `GET /api/status`
- `GET /api/config`
- `POST /api/move`
- `POST /api/evaluate_move`

Legacy stateful mode still contains calls for:

- `POST /new_game`
- `POST /suggest`
- `POST /ai_move`

The Unity client expects move coordinates as row/column board positions and converts them to its fixed 13x13 board index internally.

## Setup

1. Open this folder as a Unity project with Unity `6000.2.7f2`.
2. Open one of the experiment scenes:
   - Korean UI: `Assets/3DSystems/HapticsDirect/FeaturesScenes/Exp1.unity` or `Assets/3DSystems/HapticsDirect/FeaturesScenes/Exp2.unity`
   - English UI: `Assets/3DSystems/HapticsDirect/FeaturesScenes/Exp1_en.unity` or `Assets/3DSystems/HapticsDirect/FeaturesScenes/Exp2_en.unity`
3. If the scene needs to be regenerated, run `Tools > Gomoku > Setup Haptic Gomoku Scene`.
4. Start the local Gomoku AI server on `http://127.0.0.1:5000`.
5. Connect and initialize the Phantom Touch/Touch X hardware supported by HapticsDirect.
6. Enter Play Mode.
7. Calibrate the board when prompted.

## Notes for Development

- The Gomoku board size is intentionally fixed through `GomokuApiClient.FixedBoardSize`.
- English UI scene variants are separate scene assets. Keep their `.meta` files committed with the `.unity` files.
- `Exp2_en.unity` points to `Assets/StreamingAssets/Exp2ControlledScenarios_en.json` so participant-facing scenario explanations are English.
- `Assets/Gomoku/Prefabs` contains the generated board stone prefabs used by the setup script.
- `Assets/3DSystems/HapticsDirect` contains vendor/plugin files and haptic demo scenes; avoid large refactors there unless updating the SDK.
- Unity-generated `.meta` files should stay committed with their matching assets.
- The recovery scenes under `Assets/_Recovery` are currently committed because they include Gomoku-specific scene states.
