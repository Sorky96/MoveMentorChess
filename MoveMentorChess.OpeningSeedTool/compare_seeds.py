"""Read-only comparison of two MoveMentorChess opening seed databases."""

import argparse
from contextlib import closing
import hashlib
import json
from pathlib import Path
import sqlite3

# Representative openings, expressed as UCI routes from the initial position.
LINES = {
    "Ruy Lopez": "e2e4 e7e5 g1f3 b8c6 f1b5",
    "Sicilian Defense": "e2e4 c7c5 g1f3 d7d6",
    "French Defense": "e2e4 e7e6 d2d4 d7d5",
    "Caro-Kann Defense": "e2e4 c7c6 d2d4 d7d5",
    "Queen's Gambit": "d2d4 d7d5 c2c4",
    "King's Indian Defense": "d2d4 g8f6 c2c4 g7g6 b1c3 f8g7",
    "English Opening": "c2c4 e7e5",
    "Reti Opening": "g1f3 d7d5",
}


def line_depth(db, root_ids, moves, playable_only=False):
    nodes = root_ids
    depth = 0
    for move in moves.split():
        nodes = {
            child
            for node in nodes
            for (child,) in db.execute(
                "SELECT to_node_id FROM opening_move_edges "
                "WHERE from_node_id = ? AND move_uci = ? "
                "AND (NOT ? OR is_playable_move = 1)",
                (node, move, playable_only),
            )
        }
        if not nodes:
            break
        depth += 1
    return depth


def inspect(path):
    resolved = path.resolve(strict=True)
    wal = resolved.with_name(resolved.name + "-wal")
    if wal.exists() and wal.stat().st_size:
        raise OSError(f"{path} has a nonempty WAL. Close or checkpoint it before comparing.")
    with resolved.open("rb") as seed:
        digest = hashlib.file_digest(seed, "sha256").hexdigest()
    # Compare closed seed artifacts without writing lock or journal sidecars.
    with closing(sqlite3.connect(resolved.as_uri() + "?mode=ro&immutable=1", uri=True)) as db:
        integrity = [row[0] for row in db.execute("PRAGMA integrity_check")]
        positions, depth = db.execute(
            "SELECT count(*), max(ply) FROM opening_position_nodes"
        ).fetchone()
        edges, broken_edges = db.execute(
            "SELECT count(*), count(*) FILTER (WHERE src.id IS NULL OR dst.id IS NULL) "
            "FROM opening_move_edges e "
            "LEFT JOIN opening_position_nodes src ON src.id = e.from_node_id "
            "LEFT JOIN opening_position_nodes dst ON dst.id = e.to_node_id"
        ).fetchone()
        tags, ecos, names, broken_tags = db.execute(
            "SELECT count(*), count(DISTINCT nullif(trim(eco), '')), "
            "count(DISTINCT nullif(trim(opening_name), '')), "
            "count(*) FILTER (WHERE n.id IS NULL) FROM opening_node_tags t "
            "LEFT JOIN opening_position_nodes n ON n.id = t.node_id"
        ).fetchone()
        version = db.execute(
            "SELECT value FROM app_metadata WHERE key = 'opening_tree_seed_version'"
        ).fetchone()
        roots = db.execute(
            "SELECT id, distinct_game_count FROM opening_position_nodes WHERE ply = 0"
        ).fetchall()
        root_moves = [
            {"uci": move, "games": games}
            for move, games in db.execute(
                "SELECT move_uci, e.distinct_game_count FROM opening_move_edges e "
                "JOIN opening_position_nodes n ON n.id = e.from_node_id AND n.ply = 0 "
                "ORDER BY e.distinct_game_count DESC, move_uci"
            )
        ]
        return {
            "file": str(path),
            "sha256": digest,
            "bytes": resolved.stat().st_size,
            "seed_version": version[0] if version else None,
            "integrity": integrity,
            "positions": positions,
            "edges": edges,
            "tags": tags,
            "eco_codes": ecos,
            "opening_names": names,
            "max_ply": depth,
            "root_count": len(roots),
            "root_games": sum(games for _, games in roots),
            "root_moves": root_moves,
            "missing_edge_endpoints": broken_edges,
            "missing_tag_nodes": broken_tags,
            "saved_games": db.execute("SELECT count(*) FROM imported_games").fetchone()[0],
            "saved_analysis": db.execute("SELECT count(*) FROM analysis_results").fetchone()[0],
            "sample_lines": {
                name: {"matched": line_depth(db, {node for node, _ in roots}, line),
                       "total": len(line.split())}
                for name, line in LINES.items()
            },
            "sample_playable_lines": {
                name: {"matched": line_depth(db, {node for node, _ in roots}, line, playable_only=True),
                       "total": len(line.split())}
                for name, line in LINES.items()
            },
        }


def structurally_sound(seed):
    return (
        seed["integrity"] == ["ok"]
        and seed["root_count"] == 1
        and seed["positions"] > 0
        and seed["edges"] > 0
        and seed["missing_edge_endpoints"] == 0
        and seed["missing_tag_nodes"] == 0
        and seed["saved_games"] == 0
        and seed["saved_analysis"] == 0
    )


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("baseline", type=Path)
    parser.add_argument("candidate", type=Path)
    parser.add_argument("--require-all-playable", action="store_true",
                        help="fail if any representative route is not fully playable in the candidate")
    args = parser.parse_args()
    try:
        baseline, candidate = inspect(args.baseline), inspect(args.candidate)
    except (OSError, sqlite3.Error) as error:
        parser.exit(1, f"Could not inspect opening seed: {error}\n")
    print(json.dumps({"baseline": baseline, "candidate": candidate}, indent=2))
    if not all(map(structurally_sound, (baseline, candidate))):
        return 1
    if args.require_all_playable:
        missing = [name for name, result in candidate["sample_playable_lines"].items()
                   if result["matched"] != result["total"]]
        if missing:
            parser.exit(1, f"Incomplete playable routes: {', '.join(missing)}\n")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
