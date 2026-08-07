import argparse
import json
import math
import sys
from pathlib import Path

import pandas as pd


def fail(failures, message):
    failures.append(message)
    print(f"[FAIL] {message}")


def parse_payload(value):
    if pd.isna(value) or value == "":
        return {}
    try:
        return json.loads(value)
    except json.JSONDecodeError as exc:
        return {"_parse_error": str(exc), "_raw": value}


def truthy(value):
    if isinstance(value, bool):
        return value
    if pd.isna(value):
        return False
    if isinstance(value, (int, float)):
        return value != 0
    return str(value).strip().lower() in {"1", "true", "yes", "y"}


def is_timeout_row(row):
    if "payload.timed_out" in row.index and not pd.isna(row["payload.timed_out"]):
        return truthy(row["payload.timed_out"])
    for column in ("payload.conflict_outcome", "payload.outcome"):
        if column in row.index and not pd.isna(row[column]):
            return str(row[column]).strip().lower() in {
                "timeout",
                "timeout_original_intent",
            }
    return False


def choose_latest(pattern, data_dir):
    matches = sorted(data_dir.rglob(pattern), key=lambda p: p.stat().st_mtime, reverse=True)
    return matches[0] if matches else None


def infer_haptic_stream_path(event_log):
    return event_log.with_name(event_log.name.replace("_log.csv", "_haptic_stream.csv"))


def infer_api_log_path(event_log):
    return event_log.with_name(event_log.name.replace("_log.csv", "_api_log.jsonl"))


def load_event_log(path):
    df = pd.read_csv(path, encoding="utf-8-sig", dtype={"move_no": "Int64", "game_no": "Int64"})
    payloads = df["payload_json"].map(parse_payload)
    payload_df = pd.json_normalize(payloads).add_prefix("payload.")
    return pd.concat([df.drop(columns=["payload_json"]), payload_df], axis=1)


def _schema_version_tuple(events):
    for column in ("payload.log_schema_version", "payload.schema_version"):
        if column not in events.columns:
            continue
        values = events[column].dropna().astype(str)
        for value in values:
            parts = value.strip().split(".")
            try:
                return tuple(int(part) for part in parts[:3])
            except ValueError:
                continue
    return (0, 0, 0)


def audit_event_log(events, failures):
    """Check invariants that must hold in the raw Unity event stream."""
    print("Event-log integrity audit:")
    failure_count_before_audit = len(failures)
    if "payload._parse_error" in events.columns:
        malformed = events[events["payload._parse_error"].notna()]
        if not malformed.empty:
            fail(failures, f"Malformed payload_json rows: {len(malformed)}")

    mono = pd.to_numeric(events["t_mono_ms"], errors="coerce")
    if mono.isna().any():
        fail(failures, f"Non-numeric t_mono_ms rows: {int(mono.isna().sum())}")
    elif "run_id" in events.columns and events["run_id"].notna().any():
        monotonic_failures = 0
        for _, run_rows in events[events["run_id"].notna()].groupby("run_id", sort=False):
            run_mono = pd.to_numeric(run_rows["t_mono_ms"], errors="coerce")
            monotonic_failures += int((run_mono.diff().dropna() < 0).sum())
        if monotonic_failures:
            fail(
                failures,
                f"t_mono_ms decreases within a run_id: {monotonic_failures} transition(s)",
            )
    elif (mono.diff().dropna() < 0).any():
        fail(failures, "t_mono_ms is not monotonic in file order (legacy log has no run_id)")

    shared = events[events["event_type"] == "shared_xai_decision"].copy()
    schema = _schema_version_tuple(events)

    if schema >= (2, 4, 0):
        integrity_errors = events[
            events["event_type"] == "undo_integrity_error"
        ]
        if not integrity_errors.empty:
            fail(
                failures,
                "Schema 2.4 undo target integrity errors require trial exclusion: "
                f"{len(integrity_errors)}",
            )

        human = events[events["event_type"] == "human_move"].copy()
        if not human.empty:
            require_columns(
                human,
                ["payload.event_id", "payload.trial_id"],
                failures,
                "Schema 2.4 human_move",
            )
            for column in ("payload.event_id", "payload.trial_id"):
                if column in human.columns:
                    missing = human[
                        human[column].isna()
                        | human[column].astype(str).str.strip().eq("")
                    ]
                    if not missing.empty:
                        fail(
                            failures,
                            f"Schema 2.4 human_move has empty {column}: {len(missing)}",
                        )
            if "payload.event_id" in human.columns:
                duplicate_ids = human[
                    human["payload.event_id"].notna()
                    & human["payload.event_id"].duplicated(keep=False)
                ]
                if not duplicate_ids.empty:
                    fail(
                        failures,
                        f"Schema 2.4 duplicate human move event_id rows: {len(duplicate_ids)}",
                    )

    if schema >= (2, 6, 0):
        if "block_id" not in events.columns:
            fail(failures, "Schema 2.6 event log is missing block_id")
        else:
            invalid_blocks = events[
                events["block_id"].isna()
                | events["block_id"].astype(str).str.strip().str.lower().isin(
                    ["", "unassigned", "unknown"]
                )
            ]
            if not invalid_blocks.empty:
                fail(
                    failures,
                    f"Schema 2.6 has unassigned block_id rows: {len(invalid_blocks)}",
                )

        successful_undos = events[
            (events["event_type"] == "undo")
            & (
                events["payload.success"].map(truthy)
                if "payload.success" in events.columns
                else True
            )
        ].copy()
        if not successful_undos.empty:
            undo_required = [
                "payload.undone_event_id",
                "payload.trial_id",
                "payload.related_move_no",
                "payload.removed_row",
                "payload.removed_col",
                "payload.removed_player",
                "payload.removed_ply_no",
                "payload.board_hash_before",
                "payload.board_hash_after",
            ]
            require_columns(
                successful_undos,
                undo_required,
                failures,
                "Schema 2.4 successful undo",
            )
            for column in ("payload.undone_event_id", "payload.trial_id"):
                if column in successful_undos.columns:
                    missing = successful_undos[
                        successful_undos[column].isna()
                        | successful_undos[column].astype(str).str.strip().eq("")
                    ]
                    if not missing.empty:
                        fail(
                            failures,
                            f"Schema 2.4 successful undo has empty {column}: {len(missing)}",
                        )
            if "payload.removed_player" in successful_undos.columns:
                invalid_player = successful_undos[
                    pd.to_numeric(
                        successful_undos["payload.removed_player"], errors="coerce"
                    )
                    != 1
                ]
                if not invalid_player.empty:
                    fail(
                        failures,
                        "Schema 2.4 participant undo removed a non-human move: "
                        f"{len(invalid_player)}",
                    )

    if shared.empty:
        print(f"  schema={'.'.join(map(str, schema))}; shared decisions=0")
        return

    classified = shared.apply(classify_switch_fraction_row, axis=1, result_type="expand")
    classified.columns = ["sf_is_conflict", "sf_switched_to_ai", "sf_source", "sf_error"]
    shared = pd.concat([shared, classified], axis=1)
    bad_classification = shared[shared["sf_error"].notna()]
    if not bad_classification.empty:
        fail(failures, f"Shared-decision coordinate/flag mismatches: {len(bad_classification)}")

    if schema >= (2, 3, 0):
        required = [
            "payload.is_conflict",
            "payload.ai_recommendation_followed",
            "payload.ai_recommendation_accepted",
            "payload.initial_move_retained",
            "payload.alternative_choice",
            "payload.conflict_outcome",
            "payload.sf_denominator_contribution",
            "payload.sf_numerator_contribution",
            "payload.decision_time_ms",
        ]
        require_columns(shared, required, failures, "Schema 2.3 shared decision")
        if "run_id" not in shared.columns or shared["run_id"].isna().any():
            fail(failures, "Schema 2.3 shared decisions missing run_id")
        invalid_move_no = shared[pd.to_numeric(shared["move_no"], errors="coerce").fillna(0) <= 0]
        if not invalid_move_no.empty:
            fail(failures, f"Schema 2.3 shared decisions with move_no <= 0: {len(invalid_move_no)}")

        if schema >= (2, 6, 0):
            require_columns(
                shared,
                [
                    "payload.final_input_channel",
                    "payload.actual_force_mean_N",
                    "payload.move_event_id",
                    "payload.trial_id",
                ],
                failures,
                "Schema 2.6 shared decision",
            )

        if bad_classification.empty:
            final_matches_ai = shared.apply(
                lambda row: _coordinate(row, [
                    ("payload.user_final.row", "payload.user_final.col")
                ]) == _coordinate(row, [
                    ("payload.ai_recommend.row", "payload.ai_recommend.col")
                ]),
                axis=1,
            )
            retained = shared.apply(
                lambda row: _coordinate(row, [
                    ("payload.user_final.row", "payload.user_final.col")
                ]) == _coordinate(row, [
                    ("payload.user_intent.row", "payload.user_intent.col")
                ]),
                axis=1,
            )
            expected_flags = {
                "payload.is_conflict": shared["sf_is_conflict"].astype(bool),
                "payload.ai_recommendation_followed": final_matches_ai.astype(bool),
                "payload.ai_recommendation_accepted": shared["sf_switched_to_ai"].astype(bool),
                "payload.initial_move_retained": retained.astype(bool),
                "payload.alternative_choice": (
                    shared["sf_is_conflict"].astype(bool)
                    & ~final_matches_ai.astype(bool)
                    & ~retained.astype(bool)
                ),
                "payload.sf_denominator_contribution": (
                    shared["sf_is_conflict"].astype(bool)
                    & ~shared.apply(is_timeout_row, axis=1)
                ),
                "payload.sf_numerator_contribution": (
                    shared["sf_switched_to_ai"].astype(bool)
                    & ~shared.apply(is_timeout_row, axis=1)
                ),
            }
            for column, expected_flag in expected_flags.items():
                if column not in shared.columns:
                    continue
                actual_flag = shared[column].map(truthy)
                mismatch = shared[actual_flag != expected_flag]
                if not mismatch.empty:
                    fail(failures, f"{column} coordinate mismatches: {len(mismatch)}")

        if "payload.conflict_outcome" in shared.columns and bad_classification.empty:
            expected = shared.apply(
                lambda row: (
                    "no_conflict" if not bool(row["sf_is_conflict"])
                    else "ai_adoption" if bool(row["sf_switched_to_ai"])
                    else "self_retention"
                    if _coordinate(row, [
                        ("payload.user_intent.row", "payload.user_intent.col")
                    ]) == _coordinate(row, [
                        ("payload.user_final.row", "payload.user_final.col")
                    ])
                    else "alternative_choice"
                ),
                axis=1,
            )
            actual = shared["payload.conflict_outcome"].astype(str).str.strip().str.lower()
            mismatch = shared[actual != expected]
            if not mismatch.empty:
                fail(failures, f"conflict_outcome classification mismatches: {len(mismatch)}")

        # Both records share the same game/move key by design: human_move is
        # the board placement and shared_xai_decision is the behavioral record.
        human = events[events["event_type"] == "human_move"].copy()
        keys = ["session_id", "game_no", "move_no"]
        if not human.empty and all(key in human.columns and key in shared.columns for key in keys):
            missing_human_count = 0
            coordinate_mismatch_count = 0
            for _, decision in shared.iterrows():
                candidates = human.copy()
                for key in keys:
                    candidates = candidates[candidates[key].astype(str) == str(decision[key])]
                candidates = candidates[
                    pd.to_numeric(candidates["t_mono_ms"], errors="coerce")
                    <= pd.to_numeric(pd.Series([decision["t_mono_ms"]]), errors="coerce").iloc[0]
                ]
                if candidates.empty:
                    missing_human_count += 1
                    continue
                placement = candidates.loc[
                    pd.to_numeric(candidates["t_mono_ms"], errors="coerce").idxmax()
                ]
                final_cell = _coordinate(decision, [
                    ("payload.user_final.row", "payload.user_final.col")
                ])
                placed_cell = _coordinate(placement, [
                    ("payload.row", "payload.col")
                ])
                if final_cell != placed_cell:
                    coordinate_mismatch_count += 1
            if missing_human_count:
                fail(
                    failures,
                    f"Shared decisions missing paired human_move: {missing_human_count}",
                )
            if coordinate_mismatch_count:
                fail(
                    failures,
                    f"shared_xai_decision final cell != paired human_move: "
                    f"{coordinate_mismatch_count}",
                )

    if schema >= (2, 4, 0):
        require_columns(
            shared,
            ["payload.move_event_id", "payload.trial_id"],
            failures,
            "Schema 2.4 shared decision",
        )
        for column in ("payload.move_event_id", "payload.trial_id"):
            if column in shared.columns:
                missing = shared[
                    shared[column].isna()
                    | shared[column].astype(str).str.strip().eq("")
                ]
                if not missing.empty:
                    fail(
                        failures,
                        f"Schema 2.4 shared decision has empty {column}: {len(missing)}",
                    )
        human = events[events["event_type"] == "human_move"].copy()
        if (
            not human.empty
            and "payload.event_id" in human.columns
            and "payload.move_event_id" in shared.columns
        ):
            human_ids = set(human["payload.event_id"].dropna().astype(str))
            missing_pairs = shared[
                ~shared["payload.move_event_id"].astype(str).isin(human_ids)
            ]
            if not missing_pairs.empty:
                fail(
                    failures,
                    "Schema 2.4 shared decisions missing exact event_id pair: "
                    f"{len(missing_pairs)}",
                )

    for column in (
        "payload.confidence",
        "payload.win_rate",
        "payload.ai_win_rate",
        "payload.user_intent_win_rate",
    ):
        if column not in shared.columns:
            continue
        numeric_values = pd.to_numeric(shared[column], errors="coerce").dropna()
        out_of_range = numeric_values[(numeric_values < 0) | (numeric_values > 1)]
        if not out_of_range.empty:
            fail(failures, f"{column} outside [0,1]: {len(out_of_range)}")

    if "payload.force_sample_count" in shared.columns:
        sample_count = pd.to_numeric(shared["payload.force_sample_count"], errors="coerce").fillna(0)
        if (sample_count < 0).any():
            fail(failures, "Negative force_sample_count detected")
        if "payload.force_summary_available" in shared.columns:
            availability = shared["payload.force_summary_available"].map(truthy)
            mismatch = shared[availability != (sample_count > 0)]
            if not mismatch.empty:
                fail(failures, f"force_summary_available/sample_count mismatches: {len(mismatch)}")

    valid_shared = shared[shared["sf_error"].isna()]
    conflict_count = int((valid_shared["sf_is_conflict"] == True).sum())  # noqa: E712
    switch_count = int((valid_shared["sf_switched_to_ai"] == True).sum())  # noqa: E712
    print(
        f"  schema={'.'.join(map(str, schema))}; shared decisions={len(shared)}; "
        f"conflicts={conflict_count}; AI adoptions={switch_count}; "
        f"integrity checks="
        f"{'PASS' if len(failures) == failure_count_before_audit else 'FAIL'}"
    )


def build_move_table(events, output_path):
    # Current controllers emit one rich shared_xai_decision per assisted
    # decision and human_move for non-assisted placement. Keep both formats
    # in one analysis table while retaining the source event type.
    shared = events[events["event_type"] == "shared_xai_decision"].copy()
    human = events[events["event_type"] == "human_move"].copy()
    legacy = events[events["event_type"] == "move"].copy()

    if not shared.empty:
        shared["move_record_type"] = "shared_xai_decision"
        if "payload.move_event_id" in shared.columns:
            shared["analysis_event_id"] = shared["payload.move_event_id"]
        if "payload.trial_id" in shared.columns:
            shared["analysis_trial_id"] = shared["payload.trial_id"]
        if "payload.is_conflict" not in shared.columns:
            required = [
                "payload.ai_recommend.row", "payload.ai_recommend.col",
                "payload.user_intent.row", "payload.user_intent.col",
            ]
            if all(column in shared.columns for column in required):
                shared["payload.is_conflict"] = (
                    (shared["payload.ai_recommend.row"] != shared["payload.user_intent.row"])
                    | (shared["payload.ai_recommend.col"] != shared["payload.user_intent.col"])
                )
        if "payload.conflict_outcome" not in shared.columns and "payload.outcome" in shared.columns:
            shared["payload.conflict_outcome"] = shared["payload.outcome"]
        if "payload.decision_time_ms" not in shared.columns:
            for candidate in ("payload.feedback_decision_ms", "payload.deliberation_time_ms"):
                if candidate in shared.columns:
                    shared["payload.decision_time_ms"] = shared[candidate]
                    break

    if not human.empty:
        human["move_record_type"] = "human_move"
        if "payload.event_id" in human.columns:
            human["analysis_event_id"] = human["payload.event_id"]
        if "payload.trial_id" in human.columns:
            human["analysis_trial_id"] = human["payload.trial_id"]
        # A human_move is a completed placement in a non-shared mode, so it
        # is not eligible for conflict-only DVs.
        human["payload.is_conflict"] = False
    if not legacy.empty:
        legacy["move_record_type"] = "legacy_move"
        if "payload.event_id" in legacy.columns:
            legacy["analysis_event_id"] = legacy["payload.event_id"]
        if "payload.trial_id" in legacy.columns:
            legacy["analysis_trial_id"] = legacy["payload.trial_id"]

    # Current controllers intentionally emit both shared_xai_decision (the
    # behavioral record) and human_move (the authoritative board placement)
    # for one assisted decision. Keep only the behavioral row in the per-move
    # analysis table so one physical placement cannot appear twice.
    join_keys = [
        column for column in
        ("participant_id", "session_id", "game_no", "move_no")
        if column in shared.columns and column in human.columns
    ]
    if not shared.empty and not human.empty and join_keys:
        shared_keys = shared[join_keys].drop_duplicates()
        paired = human.merge(shared_keys.assign(_paired_shared=True), on=join_keys, how="left")
        human = paired[paired["_paired_shared"].isna()].drop(columns=["_paired_shared"])

    moves = pd.concat([shared, human, legacy], ignore_index=True, sort=False)
    if not moves.empty:
        moves = moves.sort_values(["t_mono_ms", "game_no", "move_no"], kind="stable")
        # Earlier sessions used implementation-oriented labels. Normalize them
        # for analysis so one experimental condition is not split into aliases.
        if "haptic_cond" in moves.columns:
            moves["haptic_cond"] = (
                moves["haptic_cond"].astype("string").str.strip().str.lower()
                .replace({"attract": "attractive", "block": "repulsive"})
            )

    # Schema 2.4 uses an immutable event ID, so reusing move_no after undo is
    # unambiguous. Schema 2.3 detailed undo records fall back to the old exact
    # pre-undo move_no match. Legacy target-free undo records are never guessed:
    # the affected game is conservatively excluded from choice/SF/time analyses.
    undo_like = events[
        events["event_type"].isin(["undo", "undo_integrity_error"])
    ].copy()
    if not moves.empty and not undo_like.empty:
        drop_indices = set()
        legacy_exclusion_keys = set()
        for _, undo in undo_like.sort_values("t_mono_ms", kind="stable").iterrows():
            undone_event_id = (
                str(undo["payload.undone_event_id"]).strip()
                if "payload.undone_event_id" in undo.index
                and not pd.isna(undo["payload.undone_event_id"])
                else ""
            )
            trial_id = (
                str(undo["payload.trial_id"]).strip()
                if "payload.trial_id" in undo.index
                and not pd.isna(undo["payload.trial_id"])
                else ""
            )
            matched = False

            if undone_event_id and "analysis_event_id" in moves.columns:
                candidates = moves[
                    moves["analysis_event_id"].astype(str).eq(undone_event_id)
                    & ~moves.index.isin(drop_indices)
                ]
                if not candidates.empty:
                    drop_indices.add(candidates.index[0])
                    matched = True

            related = (
                pd.to_numeric(
                    pd.Series([undo["payload.related_move_no"]]), errors="coerce"
                ).iloc[0]
                if "payload.related_move_no" in undo.index
                else float("nan")
            )
            removed_player = (
                pd.to_numeric(
                    pd.Series([undo["payload.removed_player"]]), errors="coerce"
                ).iloc[0]
                if "payload.removed_player" in undo.index
                else float("nan")
            )
            if not matched and not pd.isna(related) and removed_player == 1:
                undo_game = pd.to_numeric(
                    pd.Series([undo["game_no"]]), errors="coerce"
                ).iloc[0]
                undo_time = pd.to_numeric(
                    pd.Series([undo["t_mono_ms"]]), errors="coerce"
                ).iloc[0]
                mask = (
                    (pd.to_numeric(moves["game_no"], errors="coerce") == undo_game)
                    & (pd.to_numeric(moves["move_no"], errors="coerce") == related)
                    & (pd.to_numeric(moves["t_mono_ms"], errors="coerce") < undo_time)
                )
                if "session_id" in moves.columns and "session_id" in undo.index:
                    mask &= moves["session_id"].astype(str) == str(undo["session_id"])
                candidates = moves[mask & ~moves.index.isin(drop_indices)]
                if not candidates.empty:
                    drop_indices.add(
                        pd.to_numeric(
                            candidates["t_mono_ms"], errors="coerce"
                        ).idxmax()
                    )
                    matched = True

            if not matched and trial_id and "analysis_trial_id" in moves.columns:
                trial_candidates = moves[
                    moves["analysis_trial_id"].astype(str).eq(trial_id)
                    & ~moves.index.isin(drop_indices)
                ]
                if not trial_candidates.empty:
                    drop_indices.update(trial_candidates.index.tolist())
                    matched = True

            if not matched:
                session = str(undo["session_id"]) if "session_id" in undo.index else ""
                game = str(undo["game_no"]) if "game_no" in undo.index else ""
                legacy_exclusion_keys.add((session, game))

        if legacy_exclusion_keys:
            legacy_mask = pd.Series(False, index=moves.index)
            for session, game in legacy_exclusion_keys:
                one_game = moves["game_no"].astype(str).eq(game)
                if "session_id" in moves.columns:
                    one_game &= moves["session_id"].astype(str).eq(session)
                legacy_mask |= one_game
            drop_indices.update(moves[legacy_mask].index.tolist())
            print(
                "Legacy/ambiguous undo target: excluded affected game(s) "
                f"from choice analyses instead of guessing ({len(legacy_exclusion_keys)} game(s))."
            )

        if drop_indices:
            moves = moves.drop(index=list(drop_indices))
            print(f"Excluded undo-affected finalized decisions: {len(drop_indices)}")

    moves.to_csv(output_path, index=False, encoding="utf-8-sig")
    return moves


def summarize_undo_events(events):
    undos = events[events["event_type"] == "undo"].copy()
    if undos.empty:
        print("Undo events: 0")
        return undos

    preferred = [
        "timestamp_local",
        "t_mono_ms",
        "game_no",
        "move_no",
        "payload.undo_index",
        "payload.source",
        "payload.success",
        "payload.policy",
        "payload.undone_event_id",
        "payload.trial_id",
        "payload.related_move_no",
        "payload.removed_row",
        "payload.removed_col",
        "payload.removed_player",
        "payload.removed_ply_no",
        "payload.board_hash_before",
        "payload.board_hash_after",
    ]
    columns = [col for col in preferred if col in undos.columns]
    print(f"Undo events: {len(undos)}")
    print(undos[columns].to_string(index=False))
    return undos


def compute_undo_rate(events):
    undos = events[events["event_type"] == "undo"].copy()
    rejected = events[events["event_type"] == "undo_rejected"].copy()
    successful_count = 0
    if not undos.empty:
        successful_count = (
            int(undos["payload.success"].map(truthy).sum())
            if "payload.success" in undos.columns
            else len(undos)
        )

    human_moves = events[events["event_type"] == "human_move"].copy()
    placement_count = len(human_moves)
    undo_rate = successful_count / placement_count if placement_count else 0.0
    print(
        "Undo Rate: "
        f"{undo_rate:.4f} ({undo_rate * 100.0:.2f}%; "
        f"successful participant undo={successful_count}/"
        f"logged human placements={placement_count}; "
        f"rejected attempts={len(rejected)})"
    )
    return {
        "successful_undo_count": successful_count,
        "human_placement_count": placement_count,
        "rejected_undo_count": len(rejected),
        "undo_rate": undo_rate,
    }


def require_columns(df, columns, failures, label):
    missing = [col for col in columns if col not in df.columns]
    if missing:
        fail(failures, f"{label} missing columns: {', '.join(missing)}")
    return not missing


def _coordinate(row, candidates):
    for row_column, col_column in candidates:
        if row_column not in row.index or col_column not in row.index:
            continue
        row_value = pd.to_numeric(pd.Series([row[row_column]]), errors="coerce").iloc[0]
        col_value = pd.to_numeric(pd.Series([row[col_column]]), errors="coerce").iloc[0]
        if not pd.isna(row_value) and not pd.isna(col_value):
            return int(row_value), int(col_value)
    return None


def classify_switch_fraction_row(row):
    """Return (is_conflict, switched_to_ai, source, error).

    Coordinate equality is authoritative. Explicit schema-2.3 SF fields are
    cross-checked when present; older logs fall back to their explicit flags or
    outcome labels only when coordinates are unavailable.
    """
    ai = _coordinate(row, [
        ("payload.ai_recommend.row", "payload.ai_recommend.col"),
        ("payload.ai_recommended_move.row", "payload.ai_recommended_move.col"),
        ("payload.ai_recommended_y", "payload.ai_recommended_x"),
    ])
    intent = _coordinate(row, [
        ("payload.user_intent.row", "payload.user_intent.col"),
        ("payload.initial_human_move.row", "payload.initial_human_move.col"),
        ("payload.intended_y", "payload.intended_x"),
    ])
    final = _coordinate(row, [
        ("payload.user_final.row", "payload.user_final.col"),
        ("payload.final_move.row", "payload.final_move.col"),
        ("payload.final_y", "payload.final_x"),
    ])

    explicit_conflict = None
    if "payload.is_conflict" in row.index and not pd.isna(row["payload.is_conflict"]):
        explicit_conflict = truthy(row["payload.is_conflict"])
    elif (
        "payload.sf_denominator_contribution" in row.index
        and not pd.isna(row["payload.sf_denominator_contribution"])
    ):
        explicit_conflict = truthy(row["payload.sf_denominator_contribution"])

    explicit_switch = None
    for column in (
        "payload.sf_numerator_contribution",
        "payload.ai_recommendation_accepted",
        "payload.ai_recommendation_followed",
    ):
        if column in row.index and not pd.isna(row[column]):
            explicit_switch = truthy(row[column])
            break

    if ai is not None and intent is not None and final is not None:
        is_conflict = intent != ai
        switched = is_conflict and final == ai
        if explicit_conflict is not None and explicit_conflict != is_conflict:
            return None, None, "coordinates", "is_conflict disagrees with intent/AI coordinates"
        if explicit_switch is not None and explicit_switch != switched:
            return None, None, "coordinates", "SF switch flag disagrees with final/AI coordinates"
        return is_conflict, switched, "coordinates", None

    if explicit_conflict is None:
        return None, None, "missing", "cannot determine conflict: intent/AI coordinates and is_conflict are missing"
    if not explicit_conflict:
        return False, False, "explicit", None
    if explicit_switch is not None:
        return True, explicit_switch, "explicit", None

    outcome = ""
    for column in ("payload.conflict_outcome", "payload.outcome"):
        if column in row.index and not pd.isna(row[column]):
            outcome = str(row[column]).strip().lower()
            break
    if outcome in {"ai_adoption", "concession", "agreement_after_xai", "agreement_quick"}:
        return True, True, "legacy_outcome", None
    if outcome in {
        "self_retention", "alternative_choice", "override_original_intent",
        "override_changed", "timeout", "timeout_original_intent",
    }:
        return True, False, "legacy_outcome", None
    return None, None, "missing", "cannot determine whether the final move equals the AI recommendation"


def compute_sf(moves, failures):
    """SF = AI switches / non-timeout conflicts.

    Timeout conflicts are excluded because no final decision was observed.
    Forced-defense and alternative-choice conflicts remain in the denominator.
    """
    decision_rows = moves[
        moves.get("move_record_type", pd.Series(index=moves.index, dtype=object))
        .isin(["shared_xai_decision", "legacy_move"])
    ].copy()
    if decision_rows.empty:
        fail(failures, "SF cannot be computed: no finalized shared/legacy decision rows")
        return None

    classified = decision_rows.apply(classify_switch_fraction_row, axis=1, result_type="expand")
    classified.columns = ["sf_is_conflict", "sf_switched_to_ai", "sf_source", "sf_error"]
    decision_rows = pd.concat([decision_rows, classified], axis=1)
    invalid = decision_rows[decision_rows["sf_error"].notna()]
    if not invalid.empty:
        fail(failures, f"SF validation failed for {len(invalid)} decision row(s)")
        columns = [
            column for column in
            ("timestamp_local", "game_no", "move_no", "move_record_type", "sf_error")
            if column in invalid.columns
        ]
        print(invalid[columns].to_string(index=False))
        return None

    conflicts = decision_rows[decision_rows["sf_is_conflict"] == True].copy()  # noqa: E712
    if conflicts.empty:
        fail(failures, "SF cannot be computed: no physical conflict decisions")
        return None

    conflicts["sf_timed_out"] = conflicts.apply(is_timeout_row, axis=1)
    timeout_count = int(conflicts["sf_timed_out"].sum())
    eligible = conflicts[~conflicts["sf_timed_out"]].copy()
    if eligible.empty:
        fail(failures, "SF cannot be computed: all conflict decisions timed out")
        return None

    switch_count = int(eligible["sf_switched_to_ai"].sum())
    conflict_count = len(eligible)
    sf = switch_count / conflict_count
    forced_count = (
        int(eligible["payload.forced_defense_flag"].map(truthy).sum())
        if "payload.forced_defense_flag" in eligible.columns else 0
    )
    alternative_count = 0
    if "payload.conflict_outcome" in eligible.columns:
        alternative_count = int(
            eligible["payload.conflict_outcome"].astype(str).str.strip().str.lower()
            .eq("alternative_choice").sum()
        )
    print(
        f"SF (Switch Fraction): {sf:.4f} "
        f"({sf * 100.0:.2f}%; AI recommendation followed {switch_count}/"
        f"non-timeout conflicts {conflict_count}; excluded timeouts={timeout_count}, "
        f"included forced-defense={forced_count}, "
        f"included alternative-choice={alternative_count})"
    )

    if all(column in eligible.columns for column in ("xai_cond", "haptic_cond")):
        grouped = eligible.groupby(["xai_cond", "haptic_cond"], dropna=False)["sf_switched_to_ai"].agg(
            ai_adoption_count="sum",
            conflict_count="count",
            sf="mean",
        )
        print("SF by condition:")
        print(grouped.to_string())
    return sf


def compute_timeout_rate(moves, failures):
    required = ["payload.is_conflict", "payload.conflict_outcome", "xai_cond", "haptic_cond"]
    if not require_columns(moves, required, failures, "Timeout Rate"):
        return None

    conflict = moves[moves["payload.is_conflict"].map(truthy)].copy()
    if conflict.empty:
        print("Timeout Rate: no conflict moves")
        return None

    conflict["is_timeout"] = conflict.apply(is_timeout_row, axis=1)
    result = conflict.groupby(["xai_cond", "haptic_cond"], dropna=False)["is_timeout"].agg(
        timeout_count="sum",
        conflict_count="count",
        timeout_rate_pct=lambda s: s.mean() * 100.0,
    )
    print("Timeout Rate by condition:")
    print(result.to_string())
    return result


def compute_decision_time(moves, failures):
    required = ["payload.is_conflict", "payload.decision_time_ms", "xai_cond", "haptic_cond"]
    if not require_columns(moves, required, failures, "Decision Time"):
        return None

    conflict = moves[moves["payload.is_conflict"].map(truthy)].copy()
    conflict = conflict[~conflict.apply(is_timeout_row, axis=1)]
    conflict["payload.decision_time_ms"] = pd.to_numeric(conflict["payload.decision_time_ms"], errors="coerce")
    valid = conflict.dropna(subset=["payload.decision_time_ms"])
    if valid.empty:
        fail(failures, "Decision Time cannot be computed: no conflict moves with decision_time_ms")
        return None

    result = valid.groupby(["xai_cond", "haptic_cond"], dropna=False)["payload.decision_time_ms"].mean()
    print("Decision Time mean ms by condition:")
    print(result.to_string())
    return result


def load_haptic(path):
    if path is None or not path.exists():
        return None
    df = pd.read_csv(path, encoding="utf-8-sig")
    if "move_no" in df.columns:
        df["move_no"] = pd.to_numeric(df["move_no"], errors="coerce").astype("Int64")
    if "game_no" in df.columns:
        df["game_no"] = pd.to_numeric(df["game_no"], errors="coerce").astype("Int64")
    return df


def recompute_impulses(haptic):
    required = {
        "move_no",
        "t_mono_ms",
        "cmd_force_x",
        "cmd_force_y",
        "cmd_force_z",
        "forcefield_active",
    }
    if haptic is None or not required.issubset(haptic.columns):
        return None

    has_event_ids = (
        "move_event_id" in haptic.columns
        and haptic["move_event_id"].notna().any()
        and haptic["move_event_id"].astype(str).str.strip().ne("").any()
    )
    group_keys = ["move_event_id"] if has_event_ids else ["move_no"]
    if (
        not has_event_ids
        and "game_no" in haptic.columns
        and haptic["game_no"].notna().any()
    ):
        group_keys = ["game_no", "move_no"]
    df = haptic.dropna(subset=group_keys).copy()
    if has_event_ids:
        df = df[df["move_event_id"].astype(str).str.strip().ne("")]
    df["t_mono_ms"] = pd.to_numeric(df["t_mono_ms"], errors="coerce")
    for axis in ("cmd_force_x", "cmd_force_y", "cmd_force_z"):
        df[axis] = pd.to_numeric(df[axis], errors="coerce").fillna(0.0)
    df["forcefield_active"] = df["forcefield_active"].map(truthy)
    df = df[df["forcefield_active"]].dropna(subset=["t_mono_ms"])
    if df.empty:
        return pd.DataFrame(columns=group_keys + ["force_impulse_Ns_recalc"])

    df["force_mag"] = (
        df["cmd_force_x"] ** 2 + df["cmd_force_y"] ** 2 + df["cmd_force_z"] ** 2
    ).map(math.sqrt)
    df = df.sort_values(group_keys + ["t_mono_ms"])
    if "sample_delta_ms" in df.columns:
        sample_delta_ms = pd.to_numeric(df["sample_delta_ms"], errors="coerce").fillna(0.0)
        # Match GomokuExperimentLogger.AccumulateHapticMoveSummary exactly.
        df["dt_s"] = sample_delta_ms.clip(lower=0.0, upper=100.0) / 1000.0
    else:
        df["dt_s"] = (
            df.groupby(group_keys)["t_mono_ms"].diff().fillna(0.0).clip(lower=0.0, upper=100.0)
            / 1000.0
        )
    out = (
        df.assign(weighted_force=df["force_mag"] * df["dt_s"])
        .groupby(group_keys, as_index=False)["weighted_force"].sum()
        .rename(columns={"weighted_force": "force_impulse_Ns_recalc"})
    )
    return out


def compute_resistance(moves, haptic, failures):
    required = ["payload.is_conflict", "haptic_cond", "payload.force_impulse_Ns", "move_no"]
    if not require_columns(moves, required, failures, "Resistance Intensity"):
        return None

    conflict = moves[moves["payload.is_conflict"].map(truthy)].copy()
    if conflict.empty:
        fail(failures, "Resistance Intensity cannot be computed: no conflict moves")
        return None

    haptic_conflict = conflict[conflict["haptic_cond"] != "none"].copy()
    haptic_conflict["payload.force_impulse_Ns"] = pd.to_numeric(
        haptic_conflict["payload.force_impulse_Ns"], errors="coerce"
    )
    valid_a = haptic_conflict.dropna(subset=["payload.force_impulse_Ns"])
    if valid_a.empty:
        fail(failures, "Resistance Intensity cannot be computed: no haptic conflict force_impulse_Ns in A log")
        return None

    print("Resistance Intensity mean force_impulse_Ns by condition (A summary):")
    print(valid_a.groupby(["xai_cond", "haptic_cond"], dropna=False)["payload.force_impulse_Ns"].mean().to_string())

    recalc = recompute_impulses(haptic)
    if recalc is None:
        fail(failures, "Resistance Intensity cross-check failed: haptic stream file is missing required columns")
        return valid_a

    if (
        "analysis_event_id" in valid_a.columns
        and "move_event_id" in recalc.columns
        and valid_a["analysis_event_id"].notna().any()
    ):
        comparison = valid_a[
            ["analysis_event_id", "payload.force_impulse_Ns"]
        ].merge(
            recalc,
            left_on="analysis_event_id",
            right_on="move_event_id",
            how="left",
        )
    else:
        merge_keys = ["move_no"]
        if "game_no" in valid_a.columns and "game_no" in recalc.columns:
            merge_keys = ["game_no", "move_no"]
        comparison = valid_a[merge_keys + ["payload.force_impulse_Ns"]].merge(
            recalc, on=merge_keys, how="left"
        )
    missing = comparison[
        comparison["force_impulse_Ns_recalc"].isna()
        & (comparison["payload.force_impulse_Ns"].abs() > 0.000001)
    ]
    if not missing.empty:
        fail(failures, "Resistance Intensity cross-check failed: missing B-stream samples for conflict moves")
        print(missing.to_string(index=False))
        return valid_a
    comparison["force_impulse_Ns_recalc"] = comparison["force_impulse_Ns_recalc"].fillna(0.0)

    comparison["abs_diff"] = (
        comparison["payload.force_impulse_Ns"] - comparison["force_impulse_Ns_recalc"]
    ).abs()
    print("Resistance Intensity A-vs-B impulse comparison:")
    print(comparison.to_string(index=False))
    tolerance_ns = 0.001
    mismatched = comparison[comparison["abs_diff"] > tolerance_ns]
    if not mismatched.empty:
        fail(
            failures,
            f"Resistance Intensity cross-check exceeded {tolerance_ns} N*s "
            f"for {len(mismatched)} move(s)",
        )
    return valid_a


def compute_task_performance(events, failures):
    ends = events[
        events["event_type"].isin(["game_lifecycle_end", "game_end", "game_over"])
    ].copy()
    if ends.empty:
        if (events["event_type"] == "controlled_scenario_trial").any():
            print("Task Performance: not applicable to an unfinished controlled-scenario session")
            return pd.Series(dtype=object)
        fail(failures, "Task Performance cannot be computed: no game_end/game_over events")
        return None

    # Schema 2.6 emits exactly one authoritative lifecycle record per
    # run/game. Prefer it over legacy duplicate game_over callbacks.
    lifecycle = ends[ends["event_type"] == "game_lifecycle_end"].copy()
    if not lifecycle.empty:
        ends = lifecycle
    dedupe_keys = [key for key in ("run_id", "game_no") if key in ends.columns]
    if dedupe_keys:
        ends = ends.drop_duplicates(dedupe_keys, keep="last")

    ends["analysis_result"] = pd.NA
    # Result naming evolved across logger versions. Prefer the explicit
    # W/D/L field, then the categorical/runtime result, then numeric winner.
    for column in ("payload.game_result", "payload.result_category", "payload.result"):
        if column not in ends.columns:
            continue
        candidate = ends[column].astype("string").str.strip()
        missing = ends["analysis_result"].isna() | (
            ends["analysis_result"].astype("string").str.strip() == ""
        )
        ends.loc[missing & candidate.notna() & (candidate != ""), "analysis_result"] = candidate

    if "payload.winner" in ends.columns:
        winner = pd.to_numeric(ends["payload.winner"], errors="coerce")
        inferred = winner.map({1: "human_win", 2: "ai_win", 0: "draw"})
        missing = ends["analysis_result"].isna() | (
            ends["analysis_result"].astype("string").str.strip() == ""
        )
        ends.loc[missing, "analysis_result"] = inferred[missing]

    counts_toward_wdl = pd.Series(True, index=ends.index)
    if "payload.counts_toward_win_draw_loss" in ends.columns:
        explicit = ends["payload.counts_toward_win_draw_loss"]
        present = explicit.notna()
        counts_toward_wdl.loc[present] = explicit.loc[present].map(truthy)

    non_wdl = ends[~counts_toward_wdl].copy()
    if not non_wdl.empty:
        non_wdl_counts = non_wdl["analysis_result"].fillna("unknown").value_counts()
        print("Task Performance non-W/D/L terminal outcomes (excluded):")
        print(non_wdl_counts.to_string())

    wdl = ends[counts_toward_wdl].copy()
    if wdl.empty:
        print("Task Performance: no W/D/L-counting terminal outcomes")
        return pd.Series(dtype=object)

    unresolved = wdl["analysis_result"].isna() | (
        wdl["analysis_result"].astype("string").str.strip() == ""
    )
    if unresolved.any():
        fail(
            failures,
            f"Task Performance cannot classify {int(unresolved.sum())} W/D/L terminal outcome(s)",
        )
        wdl.loc[unresolved, "analysis_result"] = "unknown"

    result = wdl["analysis_result"].value_counts(dropna=False)
    print("Task Performance W/D/L result counts:")
    print(result.to_string())
    return result


def load_api_jsonl(path):
    rows = []
    if path is None or not path.exists():
        return pd.DataFrame()
    with open(path, "r", encoding="utf-8") as f:
        for line_no, line in enumerate(f, start=1):
            line = line.strip()
            if not line:
                continue
            try:
                rows.append(json.loads(line))
            except json.JSONDecodeError as exc:
                rows.append({"_parse_error": str(exc), "_line_no": line_no, "_raw": line})
    return pd.json_normalize(rows)


def verify_api_consistency(events, api_log_path, failures):
    responses = events[events["event_type"] == "ai_api_response"].copy()
    required = ["payload.request_id", "payload.response_raw"]
    if not require_columns(responses, required, failures, "API consistency"):
        return None

    responses = responses.dropna(subset=["payload.request_id"])
    responses = responses[responses["payload.request_id"].astype(str).str.len() > 0]
    if responses.empty:
        fail(failures, "API consistency cannot be verified: no Unity ai_api_response request_id values")
        return None
    if "payload.retry_count" in responses.columns:
        responses["payload.retry_count"] = pd.to_numeric(
            responses["payload.retry_count"], errors="coerce"
        ).fillna(-1)
        responses = (
            responses.sort_values("payload.retry_count", kind="stable")
            .drop_duplicates("payload.request_id", keep="last")
        )

    api = load_api_jsonl(api_log_path)
    if api.empty:
        fail(failures, f"API consistency cannot be verified: server log missing or empty: {api_log_path}")
        return None
    if not require_columns(api, ["request_id", "response_raw"], failures, "API consistency server log"):
        return None

    if "record_type" in api.columns:
        record_types = set(api["record_type"].dropna().astype(str))
        if "response" in record_types:
            api = api[api["record_type"] == "response"].copy()
        elif "query" in record_types:
            api = api[api["record_type"] == "query"].copy()
    if "query_type" in api.columns:
        api = api[api["query_type"].fillna("main") == "main"].copy()
    api = api.dropna(subset=["request_id"])
    api = api[api["request_id"].astype(str).str.len() > 0]
    # A 429 retry intentionally shares the request ID. Its final attempt has
    # the greatest retry_count and is the Unity response that must match.
    if "retry_count" in api.columns:
        api["retry_count"] = pd.to_numeric(api["retry_count"], errors="coerce").fillna(-1)
        api = api.sort_values("retry_count", kind="stable").drop_duplicates("request_id", keep="last")
    joined = responses[["payload.request_id", "payload.response_raw"]].merge(
        api[["request_id", "response_raw"]],
        left_on="payload.request_id",
        right_on="request_id",
        # Server logs also contain clock-sync, precompute, and generator traffic
        # that is intentionally absent from Unity's ai_api_response stream.
        # The required invariant is one-way: every Unity response must have an
        # identical server record.
        how="left",
        indicator=True,
        suffixes=("_unity", "_server"),
    )

    missing = joined[joined["_merge"] != "both"]
    mismatched = joined[
        (joined["_merge"] == "both")
        & (joined["payload.response_raw"].astype(str) != joined["response_raw"].astype(str))
    ]

    if not missing.empty:
        fail(failures, "API consistency failed: request_id missing on one side")
        print(missing.to_string(index=False))

    if not mismatched.empty:
        fail(failures, "API consistency failed: Unity response_raw != server response_raw")
        print(mismatched.to_string(index=False))

    if missing.empty and mismatched.empty:
        print(f"API consistency PASS by request_id ({len(joined)} responses)")

    return joined


def main():
    parser = argparse.ArgumentParser(description="Compute Gomoku experiment DVs and verify API raw logs.")
    default_data_dir = Path(__file__).resolve().parent.parent / "data"
    parser.add_argument("--data-dir", type=Path, default=default_data_dir)
    parser.add_argument("--event-log", type=Path)
    parser.add_argument("--haptic-stream", type=Path)
    parser.add_argument("--api-log", type=Path)
    parser.add_argument("--moves-out", type=Path)
    args = parser.parse_args()

    data_dir = args.data_dir.resolve()
    event_log = args.event_log or choose_latest("*_P*_S*_log.csv", data_dir)
    haptic_stream = args.haptic_stream
    api_log = args.api_log

    if event_log is not None and haptic_stream is None:
        inferred_haptic = infer_haptic_stream_path(event_log)
        haptic_stream = (
            inferred_haptic
            if inferred_haptic.exists()
            else choose_latest("*_P*_S*_haptic_stream.csv", data_dir)
        )

    if event_log is not None and api_log is None:
        inferred_api = infer_api_log_path(event_log)
        api_log = inferred_api if inferred_api.exists() else (data_dir / "api_log.jsonl")

    failures = []
    if event_log is None or not event_log.exists():
        fail(failures, f"A event log not found in {data_dir}")
        print("DV computation FAILED")
        return 1

    print(f"A log: {event_log}")
    print(f"B stream: {haptic_stream if haptic_stream else '(not found)'}")
    print(f"API log: {api_log}")

    events = load_event_log(event_log)
    audit_event_log(events, failures)
    summarize_undo_events(events)
    compute_undo_rate(events)
    moves_out = args.moves_out or event_log.with_name(event_log.stem.replace("_log", "_moves_wide") + ".csv")
    moves = build_move_table(events, moves_out)
    print(f"Per-move wide table: {moves_out}")

    if moves.empty:
        fail(failures, "No move events found in A log")
    else:
        compute_sf(moves, failures)
        compute_timeout_rate(moves, failures)
        compute_decision_time(moves, failures)
        haptic = load_haptic(haptic_stream)
        compute_resistance(moves, haptic, failures)

    compute_task_performance(events, failures)
    verify_api_consistency(events, api_log, failures)

    if failures:
        print("DV computation FAILED")
        return 1

    print("DV computation PASS")
    return 0


if __name__ == "__main__":
    sys.exit(main())
