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


def build_move_table(events, output_path):
    moves = events[events["event_type"] == "move"].copy()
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
        "payload.related_move_no",
        "payload.removed_x",
        "payload.removed_y",
        "payload.removed_player",
        "payload.removed_ply_no",
        "payload.board_hash_before",
        "payload.board_hash_after",
    ]
    columns = [col for col in preferred if col in undos.columns]
    print(f"Undo events: {len(undos)}")
    print(undos[columns].to_string(index=False))
    return undos


def require_columns(df, columns, failures, label):
    missing = [col for col in columns if col not in df.columns]
    if missing:
        fail(failures, f"{label} missing columns: {', '.join(missing)}")
    return not missing


def compute_ccr(moves, failures):
    required = ["payload.is_conflict", "payload.forced_defense_flag", "payload.conflict_outcome"]
    if not require_columns(moves, required, failures, "CCR"):
        return None

    conflict = moves[moves["payload.is_conflict"].map(truthy)]
    timeout = conflict["payload.conflict_outcome"].astype(str).str.lower() == "timeout"
    eligible = conflict[(~conflict["payload.forced_defense_flag"].map(truthy)) & (~timeout)]
    if eligible.empty:
        fail(failures, "CCR cannot be computed: no eligible conflict moves after forced-defense/timeout exclusion")
        return None

    concessions = (eligible["payload.conflict_outcome"] == "concession").sum()
    ccr = concessions / len(eligible) * 100.0
    print(f"CCR: {ccr:.2f}% ({concessions}/{len(eligible)}; excluded timeouts={int(timeout.sum())})")
    return ccr


def compute_timeout_rate(moves, failures):
    required = ["payload.is_conflict", "payload.conflict_outcome", "xai_cond", "haptic_cond"]
    if not require_columns(moves, required, failures, "Timeout Rate"):
        return None

    conflict = moves[moves["payload.is_conflict"].map(truthy)].copy()
    if conflict.empty:
        print("Timeout Rate: no conflict moves")
        return None

    conflict["is_timeout"] = conflict["payload.conflict_outcome"].astype(str).str.lower() == "timeout"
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
    if "payload.conflict_outcome" in conflict.columns:
        conflict = conflict[conflict["payload.conflict_outcome"].astype(str).str.lower() != "timeout"]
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

    df = haptic.dropna(subset=["move_no"]).copy()
    df["t_mono_ms"] = pd.to_numeric(df["t_mono_ms"], errors="coerce")
    for axis in ("cmd_force_x", "cmd_force_y", "cmd_force_z"):
        df[axis] = pd.to_numeric(df[axis], errors="coerce").fillna(0.0)
    df["forcefield_active"] = df["forcefield_active"].map(truthy)
    df = df[df["forcefield_active"]].dropna(subset=["t_mono_ms"])
    if df.empty:
        return pd.DataFrame(columns=["move_no", "force_impulse_Ns_recalc"])

    df["force_mag"] = (
        df["cmd_force_x"] ** 2 + df["cmd_force_y"] ** 2 + df["cmd_force_z"] ** 2
    ).map(math.sqrt)
    df = df.sort_values(["move_no", "t_mono_ms"])
    df["dt_s"] = df.groupby("move_no")["t_mono_ms"].diff().fillna(0.0).clip(lower=0.0) / 1000.0
    out = df.groupby("move_no", as_index=False).apply(
        lambda g: pd.Series({"force_impulse_Ns_recalc": (g["force_mag"] * g["dt_s"]).sum()})
    )
    return out.reset_index(drop=True)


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

    comparison = valid_a[["move_no", "payload.force_impulse_Ns"]].merge(recalc, on="move_no", how="left")
    missing = comparison[comparison["force_impulse_Ns_recalc"].isna()]
    if not missing.empty:
        fail(failures, "Resistance Intensity cross-check failed: missing B-stream samples for conflict moves")
        print(missing.to_string(index=False))
        return valid_a

    comparison["abs_diff"] = (
        comparison["payload.force_impulse_Ns"] - comparison["force_impulse_Ns_recalc"]
    ).abs()
    print("Resistance Intensity A-vs-B impulse comparison:")
    print(comparison.to_string(index=False))
    return valid_a


def compute_task_performance(events, failures):
    ends = events[events["event_type"] == "game_end"].copy()
    if "payload.game_result" not in ends.columns or ends.empty:
        fail(failures, "Task Performance cannot be computed: no game_end game_result events")
        return None

    result = ends["payload.game_result"].value_counts(dropna=False)
    print("Task Performance game_result counts:")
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

    api = load_api_jsonl(api_log_path)
    if api.empty:
        fail(failures, f"API consistency cannot be verified: server log missing or empty: {api_log_path}")
        return None
    if not require_columns(api, ["request_id", "response_raw"], failures, "API consistency server log"):
        return None

    api = api.dropna(subset=["request_id"])
    api = api[api["request_id"].astype(str).str.len() > 0]
    joined = responses[["payload.request_id", "payload.response_raw"]].merge(
        api[["request_id", "response_raw"]],
        left_on="payload.request_id",
        right_on="request_id",
        how="outer",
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
    event_log = args.event_log or choose_latest("P*_S*_log.csv", data_dir)
    haptic_stream = args.haptic_stream
    api_log = args.api_log

    if event_log is not None and haptic_stream is None:
        inferred_haptic = infer_haptic_stream_path(event_log)
        haptic_stream = inferred_haptic if inferred_haptic.exists() else choose_latest("P*_S*_haptic_stream.csv", data_dir)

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
    summarize_undo_events(events)
    moves_out = args.moves_out or event_log.with_name(event_log.stem.replace("_log", "_moves_wide") + ".csv")
    moves = build_move_table(events, moves_out)
    print(f"Per-move wide table: {moves_out}")

    if moves.empty:
        fail(failures, "No move events found in A log")
    else:
        compute_ccr(moves, failures)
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
