# MoveMentor Chess

A chess training app built with Avalonia for manual play, PGN review, engine-assisted analysis, local coaching notes, player profiles, and opening training.

## Features

- manual move entry on the board
- legal move validation, including castling and promotion
- undo support
- PGN import
- batch PGN file import with player detection
- monthly import of public Chess.com games by username
- step-by-step replay of imported moves
- Stockfish-assisted game analysis and saved analysis history
- external engine top-move suggestions (`MultiPV`)
- evaluation bar showing which side is better and by how much
- move-quality labels for analysis:
  `Best`, `Excellent`, `Good`, `Inaccuracy`, `Mistake`, and `Blunder`
- planned future move-quality label: `Brilliant`
- Player Coach profile with recurring mistakes, trend signals, MoveMentor estimated strength, and weekly training plan
- Opening Trainer with daily recommendations, guided study, hints, session results, and next actions
- Opening Coverage dashboard for repertoire coverage, due review, weak branches, missing ECO signals, and direct practice launch
- local LLM advice runtime with heuristic fallback
- board rotation

## Install from a release

Download the Windows x64 self-contained ZIP from [GitHub Releases](https://github.com/Sorky96/MoveMentorChess/releases), extract it, and run `MoveMentorChess.App.exe`. No separate .NET runtime is required for a self-contained package.

For analysis, download Stockfish from its official site and select the executable in **Settings**. The app can open and replay PGN files without Stockfish. A local language model is optional.

See the [Code signing policy](CODE_SIGNING.md) and [privacy notice](PRIVACY.md).

Use **Import from Chess.com** to enter a username and choose a year and month. Public PGNs are downloaded via the [Chess.com Published-Data API](https://www.chess.com/news/view/published-data-api) and saved in the same local game library as imported PGN files. Games with custom starting positions and games that fail replay validation are reported as skipped. MoveMentorChess is an independent project with no affiliation with Chess.com.

For maintainers, see the [release checklist](RELEASING.md).

## Development requirements

- Windows
- .NET 10 SDK (see `global.json`)
- optional UCI chess engine executable placed next to the app at runtime for analysis
- optional local `llama.cpp` runtime and GGUF model for richer coaching text
- piece images from the `Images` folder copied to the output directory

## External engine setup

This repository does not include `stockfish.exe`.

MoveMentor Chess can use a local UCI-compatible engine for analysis. During development, `stockfish.exe` is the default executable name expected by the app; download Stockfish only from the official website and follow its license terms:

- [Stockfish Download](https://stockfishchess.org/download/)

For most Windows x64 systems, the recommended build is usually the `AVX2` version if your CPU supports it.

After downloading:

1. Extract the archive.
2. Place `stockfish.exe` in the application output directory, for example:
   `MoveMentorChess.App\bin\Debug\net10.0-windows\`
3. If the engine is missing, the app still starts, but analysis and evaluation stay disabled until `stockfish.exe` is available.

### Runtime executable paths

For a real local run, make the external executables available before starting the app:

- `stockfish.exe` is required for engine analysis, evaluation, and top-move suggestions.
- `llama-server.exe` is optional and enables the faster persistent local LLM advice runtime.
- `llama-cli.exe` is an optional fallback when `llama-server.exe` is not available.

Current executable resolution keeps the app portable:

- Stockfish and `llama-server.exe` paths can be selected in `Settings` with the `Browse` buttons.
- Stockfish is resolved from the app output folder first, then from development fallback locations.
- `llama-server.exe` and `llama-cli.exe` can be placed next to the app, under `.\llama.cpp`, or under `.\tools\llama.cpp`.
- `llama-server.exe` can also be provided with `MoveMentorChessServices_LLAMA_CPP_SERVER_PATH`.
- `llama-cli.exe` can also be provided with `MoveMentorChessServices_LLAMA_CPP_CLI_PATH`.
- The GGUF model path can be provided with `MoveMentorChessServices_LLAMA_CPP_MODEL_PATH`.

The intended production setup is to configure these paths once in Settings: Stockfish should be provided explicitly, while `llama-server.exe` remains optional because the app can fall back to heuristic coaching text.

## Local LLM advice setup

The project supports a fully local `llama.cpp` advice runtime for short coaching explanations. If the runtime or model is missing, the app falls back to local heuristic coaching text.

Recommended setup:

- runtime: `llama-cli.exe`
- model family: `Qwen2.5-3B-Instruct-GGUF`
- recommended file: `qwen2.5-3b-instruct-q4_k_m.gguf`

Supported locations:

- `MoveMentorChess.App\bin\Debug\net10.0-windows\llama-cli.exe`
- `MoveMentorChess.App\bin\Debug\net10.0-windows\Models\qwen2.5-3b-instruct-q4_k_m.gguf`
- `.\llama.cpp\llama-cli.exe`
- `.\llama.cpp\models\qwen2.5-3b-instruct-q4_k_m.gguf`
- `.\tools\llama.cpp\llama-cli.exe`
- `.\tools\llama.cpp\models\qwen2.5-3b-instruct-q4_k_m.gguf`

The analysis window shows the current advice-runtime status and includes a `Test Advice Model` button for a smoke test.

For the complete English setup guide, see [LOCAL_LLM_SETUP.md](LOCAL_LLM_SETUP.md).

## PGN import limits

Import standard chess games that start from the usual position. Games with custom `SetUp` or `FEN` tags are reported as unsupported and are not saved. File import accepts up to 8 MiB, pasted PGN up to 1,000,000 characters, and each game up to 4,096 half-moves. A batch saves the replayable games and reports how many were skipped. If local storage is unavailable, the first replayable game can still open, but the app warns that the import was not saved.

## Product flow

The current product loop is:

1. Import PGN games.
2. Analyze games with Stockfish.
3. Review saved analyses and coaching advice.
4. Open Player Coach to see recurring mistakes, trend, estimated strength, and a weekly plan.
5. Use Opening Coverage to inspect repertoire coverage and launch practice from weak or due lines.
6. Complete Opening Trainer sessions so results can feed future recommendations and profile priorities.

`MoveMentor estimated strength` is a coaching estimate based on local analysis signals and available game metadata. It is not an official chess rating.

## Run

```powershell
dotnet build .\MoveMentorChess.sln
dotnet run --project .\MoveMentorChess.App\MoveMentorChess.App.csproj
```

If the app is already running, a normal `dotnet build` may fail to overwrite `MoveMentorChess.App.exe`. In that case, close the app first or build to a different output directory.

## Project structure

- `MoveMentorChess.App/Views/MainWindow.axaml` - main Avalonia window
- `MoveMentorChess.App/ViewModels/MainWindowViewModel.cs` - main UI orchestration, import/replay, and analysis commands
- `MoveMentorChess.App/Views/OpeningCoverageWindow.axaml` - repertoire coverage dashboard
- `MoveMentorChess.App/ViewModels/OpeningTrainerWindowViewModel.cs` - opening trainer UI state and session orchestration
- `MoveMentorChess.Analysis` - analysis services, mistake classification, advice generation, and local runtime integration
- `MoveMentorChess.Engine/StockfishEngine.cs` - communication with Stockfish
- `MoveMentorChess.Profiles` - player profile and strength estimation services
- `MoveMentorChess.Training` - training plans, opening trainer, coverage, recommendations, telemetry, and next actions
- `MoveMentorChess.Persistence` - SQLite store, migrations, analysis cache, opening data, and training history
- `MoveMentorChessServices.Tests` - service and persistence regression tests

## Data reset and migration policy

The SQLite database separates authoritative user data from derived analysis data.

Authoritative data should be preserved across analysis model changes:

- imported PGN records in `imported_games`
- opening seed/tree data in the opening tables
- opening training history in `opening_training_session_results`
- opening review items and scheduled training actions
- manual advice feedback in `move_advice_feedbacks`

Derived data can be rebuilt and is versioned with the `derived_analysis_data_version` metadata key:

- serialized `GameAnalysisResult` payloads in `analysis_results`
- normalized move analysis rows in `analysis_moves`
- analysis window state in `analysis_window_states`

When `SqliteAnalysisStore.CurrentDerivedAnalysisDataVersion` changes, startup clears only the derived tables above and records the new version. Schema migrations that need broader cleanup should add an explicit policy and test before deleting authoritative data.

## Notes

- `Tracker.cs` still exists in the project for OCR-related work, but the main import flow uses PGN files.
- The larger Avalonia windows are feature-rich and should be split into smaller renderers/view models before adding more large UI flows.

