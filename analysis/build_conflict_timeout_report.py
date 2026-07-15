"""Create a de-identified conflict timing report for timeout design decisions."""

from __future__ import annotations

import csv
import json
import math
import statistics
from collections import defaultdict
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont
from reportlab.lib import colors
from reportlab.lib.enums import TA_CENTER
from reportlab.lib.pagesizes import letter
from reportlab.lib.styles import ParagraphStyle, getSampleStyleSheet
from reportlab.lib.units import inch
from reportlab.pdfbase import pdfmetrics
from reportlab.pdfbase.ttfonts import TTFont
from reportlab.platypus import Image as PdfImage, PageBreak, Paragraph, SimpleDocTemplate, Spacer, Table, TableStyle


ROOT = Path(r"C:\Users\hitlab\Desktop\dys-gomoku-unity-2026")
DATA_ROOT = ROOT / "data" / "Exp1"
OUT = Path(__file__).resolve().parents[1] / "output" / "pdf" / "conflict_timeout_p002_p004"
OUT.mkdir(parents=True, exist_ok=True)
PARTICIPANTS = ("P002", "P003", "P004")
FONT = r"C:\Windows\Fonts\malgun.ttf"
FONT_BOLD = r"C:\Windows\Fonts\malgunbd.ttf"
PALETTE = {"P002": "#4E79A7", "P003": "#59A14F", "P004": "#E15759"}


def percentile(values: list[float], p: float) -> float:
    """Linear-interpolated percentile, where p is in [0, 1]."""
    ordered = sorted(values)
    if not ordered:
        return 0.0
    position = (len(ordered) - 1) * p
    low, high = math.floor(position), math.ceil(position)
    if low == high:
        return ordered[low]
    return ordered[low] + (ordered[high] - ordered[low]) * (position - low)


def mean(values: list[float]) -> float:
    return sum(values) / len(values) if values else 0.0


def sec(ms: int | float | None) -> float:
    return float(ms or 0) / 1000.0


def read_turns() -> list[dict]:
    turns = []
    for participant in PARTICIPANTS:
        for log_path in sorted((DATA_ROOT / participant).glob("S*/*_log.csv")):
            session = log_path.parent.name
            with log_path.open("r", encoding="utf-8-sig", newline="") as handle:
                for row in csv.DictReader(handle):
                    if row.get("event_type") != "move" or row.get("xai_cond") != "on":
                        continue
                    try:
                        payload = json.loads(row["payload_json"])
                        turn_start = int(payload["t_turn_start"])
                        intent_fixed = int(payload["t_intent_fixed"])
                        placed = int(payload["t_place"])
                    except (KeyError, TypeError, ValueError, json.JSONDecodeError):
                        continue
                    conflict = bool(payload.get("is_conflict", False))
                    detected = payload.get("t_conflict_detected")
                    detected = int(detected) if detected is not None else None
                    decision = payload.get("decision_time_ms")
                    decision = int(decision) if decision is not None else None
                    post_conflict = decision if decision is not None else (placed - detected if detected is not None else 0)
                    turns.append({
                        "participant": participant,
                        "session": session,
                        "condition": row.get("haptic_cond", ""),
                        "move_no": int(row["move_no"]) if row.get("move_no") else None,
                        "conflict": conflict,
                        "timed_out": bool(payload.get("timed_out", False)),
                        "timeout_limit_ms": payload.get("timeout_limit_ms"),
                        "intent_ms": intent_fixed - turn_start,
                        "post_conflict_ms": post_conflict if conflict else 0,
                        "turn_ms": placed - turn_start,
                        "detect_delay_ms": (detected - intent_fixed) if conflict and detected is not None else 0,
                    })
    return turns


def summarize(values: list[float]) -> dict:
    return {
        "n": len(values), "mean": mean(values), "median": percentile(values, 0.50),
        "p75": percentile(values, 0.75), "p90": percentile(values, 0.90),
        "p95": percentile(values, 0.95), "max": max(values) if values else 0.0,
    }


def session_rows(turns: list[dict]) -> list[dict]:
    grouped = defaultdict(list)
    for turn in turns:
        grouped[(turn["participant"], turn["session"], turn["condition"])].append(turn)
    result = []
    for (pid, session, condition), items in sorted(grouped.items()):
        full = [item["turn_ms"] for item in items]
        result.append({
            "participant": pid, "session": session, "condition": condition,
            "moves": len(items), "conflicts": sum(item["conflict"] for item in items),
            "active_min": sum(full) / 60000, "intent_min": sum(item["intent_ms"] for item in items) / 60000,
            "decision_min": sum(item["post_conflict_ms"] for item in items) / 60000,
            "turn_median": percentile(full, 0.50) / 1000, "turn_p90": percentile(full, 0.90) / 1000,
            "turn_max": max(full) / 1000,
        })
    return result


def make_decision_histogram(conflicts: list[dict]) -> Path:
    # 5-second bins through 30 sec, then 30-45 / 45-60 / 60+.
    ranges = [(0, 5), (5, 10), (10, 15), (15, 20), (20, 25), (25, 30), (30, 45), (45, 60), (60, 10_000)]
    labels = [f"{a}-{b}" if b < 100 else "60+" for a, b in ranges]
    counts = {pid: [] for pid in PARTICIPANTS}
    for pid in PARTICIPANTS:
        values = [sec(item["post_conflict_ms"]) for item in conflicts if item["participant"] == pid]
        for low, high in ranges:
            counts[pid].append(sum(low <= value < high for value in values))
    width, height = 1600, 830
    image = Image.new("RGB", (width, height), "white")
    draw = ImageDraw.Draw(image)
    title, label, small = pil_font(34, True), pil_font(21), pil_font(18)
    draw.text((90, 40), "Conflict 감지 후 수를 놓기까지의 시간 분포", font=title, fill="#0B2545")
    draw.text((90, 85), "단위: 초 | 막대는 참여자별 도수", font=small, fill="#4B5563")
    left, right, top, bottom = 105, 70, 140, 660
    maximum = max(sum(counts[pid][i] for pid in PARTICIPANTS) for i in range(len(ranges)))
    draw.line((left, top, left, bottom), fill="#374151", width=2)
    draw.line((left, bottom, width - right, bottom), fill="#374151", width=2)
    for y in range(0, maximum + 1, max(1, math.ceil(maximum / 7))):
        yy = bottom - (bottom - top) * y / max(1, maximum)
        draw.line((left, yy, width - right, yy), fill="#E5E7EB", width=1)
        draw.text((left - 40, yy - 10), str(y), font=small, fill="#4B5563")
    group_width = (width - right - left) / len(ranges)
    bar_width = group_width / 4.4
    for i, pid in enumerate(PARTICIPANTS):
        for group, count in enumerate(counts[pid]):
            x0 = left + (group + 0.5) * group_width + (i - 1) * bar_width - bar_width / 2
            x1 = x0 + bar_width
            y0 = bottom - (bottom - top) * count / max(1, maximum)
            draw.rectangle((x0, y0, x1, bottom), fill=PALETTE[pid])
    for i, item in enumerate(labels):
        box = draw.textbbox((0, 0), item, font=small)
        draw.text((left + (i + 0.5) * group_width - (box[2] - box[0]) / 2, bottom + 16), item, font=small, fill="#374151")
    for i, pid in enumerate(PARTICIPANTS):
        x = 520 + i * 185
        draw.rectangle((x, 755, x + 25, 780), fill=PALETTE[pid])
        draw.text((x + 35, 753), pid, font=label, fill="#374151")
    path = OUT / "post_conflict_time_histogram.png"
    image.save(path)
    return path


def make_session_time_chart(rows: list[dict]) -> Path:
    width, height = 1600, 980
    image = Image.new("RGB", (width, height), "white")
    draw = ImageDraw.Draw(image)
    title, label, small = pil_font(34, True), pil_font(21), pil_font(18)
    draw.text((90, 40), "세션별 능동 사용자 시간: 최초 의도 표현 vs. conflict 후 결정", font=title, fill="#0B2545")
    draw.text((90, 85), "각 막대 = 사용자 턴 시작부터 수를 놓을 때까지의 합계", font=small, fill="#4B5563")
    left, right, top, bottom = 370, 70, 150, 820
    max_total = max(row["active_min"] for row in rows)
    for tick in range(0, math.ceil(max_total / 5) * 5 + 1, 5):
        x = left + (width - right - left) * tick / max_total
        draw.line((x, top, x, bottom), fill="#E5E7EB", width=1)
        draw.text((x - 8, bottom + 12), str(tick), font=small, fill="#4B5563")
    for i, row in enumerate(rows):
        y0 = top + i * (bottom - top) / len(rows) + 9
        y1 = y0 + 48
        intent_w = (width - right - left) * row["intent_min"] / max_total
        decision_w = (width - right - left) * row["decision_min"] / max_total
        draw.rectangle((left, y0, left + intent_w, y1), fill="#4E79A7")
        draw.rectangle((left + intent_w, y0, left + intent_w + decision_w, y1), fill="#F28E2B")
        label_text = f"{row['participant']} {row['session']} [{row['condition']}] ({row['moves']} turns)"
        draw.text((90, y0 + 10), label_text, font=label, fill="#111827")
        draw.text((left + intent_w + decision_w + 10, y0 + 10), f"{row['active_min']:.1f} min", font=small, fill="#374151")
    draw.text((left, bottom + 52), "분", font=label, fill="#374151")
    legend = [("#4E79A7", "최초 의도 표현"), ("#F28E2B", "conflict 후 결정")]
    for i, (fill, text) in enumerate(legend):
        x = 570 + i * 285
        draw.rectangle((x, 895, x + 27, 922), fill=fill)
        draw.text((x + 40, 893), text, font=label, fill="#374151")
    path = OUT / "session_active_time_breakdown.png"
    image.save(path)
    return path


def pil_font(size: int, bold: bool = False):
    return ImageFont.truetype(FONT_BOLD if bold else FONT, size)


def p(text: str, style: ParagraphStyle) -> Paragraph:
    return Paragraph(text.replace("\n", "<br/>"), style)


def footer(canvas, document):
    canvas.saveState()
    canvas.setFont("Malgun", 8)
    canvas.setFillColor(colors.HexColor("#6B7280"))
    canvas.drawString(0.72 * inch, 0.43 * inch, "Exp1 P002-P004 | Conflict timing & timeout design")
    canvas.drawRightString(7.78 * inch, 0.43 * inch, str(document.page))
    canvas.restoreState()


def build_pdf(turns: list[dict], sessions: list[dict], hist: Path, session_chart: Path) -> Path:
    pdfmetrics.registerFont(TTFont("Malgun", FONT))
    pdfmetrics.registerFont(TTFont("Malgun-Bold", FONT_BOLD))
    output = OUT / "Exp1_P002_P004_conflict_timeout_design_report.pdf"
    doc = SimpleDocTemplate(str(output), pagesize=letter, leftMargin=0.62 * inch, rightMargin=0.62 * inch,
                            topMargin=0.58 * inch, bottomMargin=0.7 * inch)
    styles = getSampleStyleSheet()
    title = ParagraphStyle("title", parent=styles["Title"], fontName="Malgun-Bold", fontSize=21, leading=28,
                           alignment=TA_CENTER, textColor=colors.HexColor("#0B2545"), spaceAfter=6)
    sub = ParagraphStyle("sub", parent=styles["Normal"], fontName="Malgun", fontSize=9.2, leading=13,
                         alignment=TA_CENTER, textColor=colors.HexColor("#4B5563"), spaceAfter=12)
    h1 = ParagraphStyle("h1", parent=styles["Heading1"], fontName="Malgun-Bold", fontSize=13.5, leading=18,
                        textColor=colors.HexColor("#0B2545"), spaceBefore=9, spaceAfter=5)
    body = ParagraphStyle("body", parent=styles["BodyText"], fontName="Malgun", fontSize=9.1, leading=13.3, spaceAfter=5)
    note = ParagraphStyle("note", parent=body, fontSize=8.2, leading=11.2, textColor=colors.HexColor("#4B5563"))
    cell = ParagraphStyle("cell", parent=body, fontSize=7.8, leading=9.6, spaceAfter=0, alignment=TA_CENTER)
    cell_left = ParagraphStyle("cell_left", parent=cell, alignment=0)

    conflicts = [item for item in turns if item["conflict"]]
    intent_values = [sec(item["intent_ms"]) for item in turns]
    decision_values = [sec(item["post_conflict_ms"]) for item in conflicts]
    full_values = [sec(item["turn_ms"]) for item in turns]
    intent_stat, decision_stat, full_stat = map(summarize, (intent_values, decision_values, full_values))
    timeout_count = sum(item["timed_out"] for item in conflicts)
    thresholds = []
    for threshold in (15, 20, 25, 30, 45, 60):
        exceed = [value for value in decision_values if value > threshold]
        thresholds.append({"threshold": threshold, "count": len(exceed), "pct": 100 * len(exceed) / len(decision_values),
                           "saved": sum(value - threshold for value in exceed)})
    at_30 = next(item for item in thresholds if item["threshold"] == 30)
    at_60 = next(item for item in thresholds if item["threshold"] == 60)

    story = [p("Conflict 발생 타이밍 및 timeout 설계 보고서", title),
             p("P002-P004 | XAI-on 사용자 턴 로그 기반 | 2026-07-15", sub)]
    story.append(p("정의 정정과 결론", h1))
    correction = [
        [p("중요 정정", cell_left), p("conflict는 ‘사용자 최초 의도 수와 AI 추천 수가 불일치’할 때 이미 정의되는 이벤트다. 따라서 195/253은 발생률이 아니라, XAI-on 253개 사용자 턴 중 timing 분석에 포함되는 conflict 턴 195개의 표본 구성이다.", cell_left)],
        [p("60초 설정", cell_left), p(f"conflict 후 결정시간의 최대값은 {decision_stat['max']:.1f}초이며, 실제 60초 timeout 기록은 {timeout_count}건이다. 즉 현 설정은 이 표본에서 한 번도 hard cap으로 작동하지 않았다.", cell_left)],
        [p("권고", cell_left), p(f"conflict 감지 후 15초에 경고, 30초에 hard timeout을 권고한다. 30초를 넘긴 경우는 {at_30['count']}/{len(conflicts)}건({at_30['pct']:.1f}%)이며, 자동 확정 시 이론상 {at_30['saved']:.1f}초를 회수한다.", cell_left)],
    ]
    correction_table = Table(correction, colWidths=[1.12 * inch, 5.38 * inch])
    correction_table.setStyle(TableStyle([
        ("BACKGROUND", (0, 0), (0, -1), colors.HexColor("#E8EEF5")), ("GRID", (0, 0), (-1, -1), 0.35, colors.HexColor("#CBD5E1")),
        ("VALIGN", (0, 0), (-1, -1), "MIDDLE"), ("LEFTPADDING", (0, 0), (-1, -1), 7), ("RIGHTPADDING", (0, 0), (-1, -1), 7),
        ("TOPPADDING", (0, 0), (-1, -1), 6), ("BOTTOMPADDING", (0, 0), (-1, -1), 6),
    ]))
    story += [correction_table, Spacer(1, 7), p("측정한 시간축", h1)]
    definition_rows = [
        [p("지표", cell), p("산식", cell), p("timeout 설계에서의 의미", cell)],
        [p("최초 의도 표현", cell_left), p("t_intent_fixed - t_turn_start", cell_left), p("사용자가 최초 수를 정하는 데 걸린 시간", cell_left)],
        [p("conflict 후 결정", cell_left), p("t_place - t_conflict_detected (= decision_time_ms)", cell_left), p("현재 60초 timeout이 직접 제어하는 구간", cell_left)],
        [p("전체 사용자 턴", cell_left), p("t_place - t_turn_start", cell_left), p("게임/세션 총 소요를 결정하는 합산 시간", cell_left)],
    ]
    definition_table = Table(definition_rows, colWidths=[1.35 * inch, 2.45 * inch, 2.70 * inch])
    definition_table.setStyle(TableStyle([
        ("BACKGROUND", (0, 0), (-1, 0), colors.HexColor("#E8EEF5")), ("GRID", (0, 0), (-1, -1), 0.35, colors.HexColor("#CBD5E1")),
        ("VALIGN", (0, 0), (-1, -1), "MIDDLE"), ("LEFTPADDING", (0, 0), (-1, -1), 6), ("RIGHTPADDING", (0, 0), (-1, -1), 6),
        ("TOPPADDING", (0, 0), (-1, -1), 5), ("BOTTOMPADDING", (0, 0), (-1, -1), 5),
    ]))
    story += [definition_table, Spacer(1, 7), p("전체 분포 요약", h1)]
    stat_rows = [[p("구간", cell), p("n", cell), p("중앙값", cell), p("P90", cell), p("P95", cell), p("최대", cell)]]
    for name, metric in (("최초 의도 표현", intent_stat), ("conflict 후 결정", decision_stat), ("전체 사용자 턴", full_stat)):
        stat_rows.append([p(name, cell_left), p(str(metric["n"]), cell), p(f"{metric['median']:.1f}s", cell),
                          p(f"{metric['p90']:.1f}s", cell), p(f"{metric['p95']:.1f}s", cell), p(f"{metric['max']:.1f}s", cell)])
    stat_table = Table(stat_rows, colWidths=[1.65 * inch, 0.55 * inch, 1.05 * inch, 1.05 * inch, 1.05 * inch, 1.05 * inch])
    stat_table.setStyle(TableStyle([
        ("BACKGROUND", (0, 0), (-1, 0), colors.HexColor("#E8EEF5")), ("GRID", (0, 0), (-1, -1), 0.35, colors.HexColor("#CBD5E1")),
        ("VALIGN", (0, 0), (-1, -1), "MIDDLE"), ("LEFTPADDING", (0, 0), (-1, -1), 5), ("RIGHTPADDING", (0, 0), (-1, -1), 5),
        ("TOPPADDING", (0, 0), (-1, -1), 5), ("BOTTOMPADDING", (0, 0), (-1, -1), 5),
    ]))
    story += [stat_table, Spacer(1, 4), p("P90/P95는 선형 보간 백분위수다. 수식·표본의 직접식별자는 보고서와 부속 CSV에서 제외했다.", note)]

    story += [PageBreak(), p("1. Conflict 후 결정시간 분포", h1), PdfImage(str(hist), width=7.18 * inch, height=3.72 * inch)]
    story.append(p(
        f"195개 conflict 턴의 중앙값은 {decision_stat['median']:.1f}초, P90은 {decision_stat['p90']:.1f}초, P95는 {decision_stat['p95']:.1f}초다. "
        f"30초 초과는 {at_30['count']}건({at_30['pct']:.1f}%), 45초 초과는 {next(item for item in thresholds if item['threshold']==45)['count']}건, 60초 초과는 {at_60['count']}건이다.", body))
    story.append(p("timeout 후보별 영향", h1))
    threshold_rows = [[p("hard timeout", cell), p("초과 conflict 수", cell), p("비율", cell), p("이론상 회수 시간", cell), p("해석", cell_left)]]
    interpretations = {15: "상위 장기 결정에 경고 시작", 20: "P90 이후를 더 강하게 제한", 25: "P95 근방", 30: "예외 6건만 제한", 45: "아주 긴 3건만 제한", 60: "현 설정; 이 표본에서 제한 없음"}
    for item in thresholds:
        threshold_rows.append([p(f"{item['threshold']}초", cell), p(f"{item['count']} / {len(conflicts)}", cell), p(f"{item['pct']:.1f}%", cell),
                               p(f"{item['saved']:.1f}초", cell), p(interpretations[item["threshold"]], cell_left)])
    threshold_table = Table(threshold_rows, colWidths=[1.05 * inch, 1.15 * inch, 0.75 * inch, 1.22 * inch, 2.35 * inch])
    threshold_table.setStyle(TableStyle([
        ("BACKGROUND", (0, 0), (-1, 0), colors.HexColor("#E8EEF5")), ("GRID", (0, 0), (-1, -1), 0.35, colors.HexColor("#CBD5E1")),
        ("VALIGN", (0, 0), (-1, -1), "MIDDLE"), ("LEFTPADDING", (0, 0), (-1, -1), 5), ("RIGHTPADDING", (0, 0), (-1, -1), 5),
        ("TOPPADDING", (0, 0), (-1, -1), 5), ("BOTTOMPADDING", (0, 0), (-1, -1), 5),
    ]))
    story += [threshold_table, Spacer(1, 6)]
    story.append(p("권고안: 15초 시각·촉각 경고 → 20초부터 카운트다운/재확인 유도 → 30초 hard timeout. hard timeout의 동작은 자동으로 AI 추천 수를 확정하기보다, ‘AI 추천 수 확정’과 ‘사용자 최초 의도 유지’ 중 하나를 명시적으로 선택하도록 하는 편이 안전하다.", body))

    story += [PageBreak(), p("2. 세션 길이와 전체 사용자 턴", h1), PdfImage(str(session_chart), width=7.18 * inch, height=4.40 * inch)]
    story.append(p("P002 S1의 긴 세션은 conflict 후 결정만의 문제가 아니다. 능동 사용자 시간은 26.1분이며, 최초 의도 표현 18.5분(71%), conflict 후 결정 7.5분(29%)으로 분해된다. 따라서 post-conflict timeout을 60초에서 30초로 낮춰도 세션 전체는 제한적으로만 단축된다.", body))
    session_table_rows = [[p("참여자", cell), p("세션", cell), p("조건", cell), p("턴", cell), p("conflict", cell), p("능동 시간", cell), p("의도", cell), p("결정", cell)]]
    for row in sessions:
        session_table_rows.append([p(row["participant"], cell), p(row["session"], cell), p(row["condition"], cell), p(str(row["moves"]), cell),
                                   p(str(row["conflicts"]), cell), p(f"{row['active_min']:.1f}m", cell), p(f"{row['intent_min']:.1f}m", cell), p(f"{row['decision_min']:.1f}m", cell)])
    session_table = Table(session_table_rows, colWidths=[0.70 * inch, 0.52 * inch, 0.85 * inch, 0.42 * inch, 0.63 * inch, 0.80 * inch, 0.77 * inch, 0.77 * inch])
    session_table.setStyle(TableStyle([
        ("BACKGROUND", (0, 0), (-1, 0), colors.HexColor("#E8EEF5")), ("GRID", (0, 0), (-1, -1), 0.35, colors.HexColor("#CBD5E1")),
        ("VALIGN", (0, 0), (-1, -1), "MIDDLE"), ("LEFTPADDING", (0, 0), (-1, -1), 3), ("RIGHTPADDING", (0, 0), (-1, -1), 3),
        ("TOPPADDING", (0, 0), (-1, -1), 4), ("BOTTOMPADDING", (0, 0), (-1, -1), 4),
    ]))
    story += [session_table, Spacer(1, 6), p("세션 총시간을 실질적으로 관리하려면 별도의 전체 턴 시간 예산(예: 턴 시작 후 35-40초 경고, 45초 강제 진행) 또는 게임당 수 제한을 함께 설계해야 한다. 이 규칙은 최초 의도 표현 단계도 포함하며, post-conflict timeout과 분리해 기록해야 한다.", body)]
    story.append(p("출처: C:/Users/hitlab/Desktop/dys-gomoku-unity-2026/data/Exp1의 P002-P004 이벤트 로그. XAI-on move 이벤트만 사용. 분석 기준일 2026-07-15.", note))
    doc.build(story, onFirstPage=footer, onLaterPages=footer)
    return output


def export_csv(turns: list[dict]) -> Path:
    path = OUT / "deidentified_xai_turn_timing_p002_p004.csv"
    columns = ["participant", "session", "condition", "move_no", "conflict", "timed_out", "intent_ms", "post_conflict_ms", "turn_ms", "detect_delay_ms"]
    with path.open("w", encoding="utf-8-sig", newline="") as handle:
        writer = csv.DictWriter(handle, fieldnames=columns)
        writer.writeheader()
        writer.writerows([{key: item[key] for key in columns} for item in turns])
    return path


if __name__ == "__main__":
    data = read_turns()
    sessions = session_rows(data)
    conflicts = [item for item in data if item["conflict"]]
    histogram = make_decision_histogram(conflicts)
    session_plot = make_session_time_chart(sessions)
    report = build_pdf(data, sessions, histogram, session_plot)
    detail_csv = export_csv(data)
    print(report)
    print(detail_csv)
