# Privacy notice

MoveMentorChess is a local Windows chess training application. The desktop app does not require an account or automatically send imported games, analysis results, or usage diagnostics to the project maintainers.

## Data stored on your computer

The app stores settings, imported PGN games and their metadata, saved analysis, player profiles, opening-training history, and local diagnostics under `%LOCALAPPDATA%\MoveMentorChessServices`. This includes the local SQLite database. PGNs may contain player names and other information supplied by the source file. Diagnostic logs can include chess positions, generated advice or prompts, and filesystem paths.

## Optional tools and services

- The app sends positions and engine commands to the UCI engine executable you configure, such as Stockfish, through a local process. The optional llama.cpp integration sends prompts to a local process or a server on the same computer. The portable ZIP includes neither the engine nor a language model.
- The app can run an external advice command if you configure one. That command receives the prompt and can handle it according to its own behavior and privacy terms.
- When you choose to import from Chess.com, the app requests public PGNs directly from Chess.com. The request includes the username and month you entered, the app identifier, and the usual network information such as your IP address. Imported games are saved locally. See the [Chess.com privacy policy](https://www.chess.com/legal/privacy).
- Downloads, updates you fetch yourself, and feedback you post on GitHub are handled by GitHub. See the [GitHub privacy statement](https://docs.github.com/en/site-policy/privacy-policies/github-general-privacy-statement). Review files or logs for private data before attaching them to a public issue.

## Removing local data

Close the app and back up any data you want to keep. Delete `%LOCALAPPDATA%\MoveMentorChessServices` to remove the app's local database, settings, and diagnostics. Remove the extracted application folder separately. Original PGN files you imported are stored wherever you placed them.
