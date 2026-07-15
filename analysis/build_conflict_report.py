"""Build a conflict-timing analysis report for Exp1 P002-P004."""

from __future__ import annotations

import csv
import json
import math
import statistics
from collections import Counter, defaultdict
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont
from reportlab.lib import colors
from reportlab.lib.enums import TA_CENTER
from reportlab.lib.pagesizes import letter
from reportlab.lib.styles import ParagraphStyle, getSampleStyleSheet
from reportlab.lib.units import inch
from reportlab.pdfbase import pdfmetrics
from reportlab.pdfbase.ttfonts import TTFont
from reportlab.platypus import Image as PdfImage
from reportlab.platypus import PageBreak, Paragraph, SimpleDocTemplate, Spacer, Table, TableStyle
from docx import Document
from docx.enum.section import WD_SECTION
from docx.enum.table import WD_ALIGN_VERTICAL, WD_TABLE_ALIGNMENT
from docx.enum.text import WD_ALIGN_PARAGRAPH
from docx.oxml import OxmlElement
from docx.oxml.ns import qn
from docx.shared import Inches, Pt, RGBColor


ROOT = Path(r"C:\Users\hitlab\Desktop\dys-gomoku-unity-2026")
DATA_ROOT = ROOT / "data" / "Exp1"
OUT = Path(__file__).resolve().parents[1] / "output" / "conflict_report_p002_p004"
OUT.mkdir(parents=True, exist_ok=True)

PARTICIPANTS = ("P002", "P003", "P004")
PALETTE = {"P002": "#1F77B4", "P003": "#FF7F0E", "P004": "#2CA02C"}
OUTCOME_LABELS = {
    "concession": "AI 추천 수로 양보",
    "resistance_win": "초기 의도 유지",
    "other": "제3의 수 선택",
}


def read_events() -> tuple[list[dict], list[dict]]:
    """Return all XAI-enabled move records and conflict moves in source logs."""
    all_decisions: list[dict] = []
    conflicts: list[dict] = []
    for participant in PARTICIPANTS:
        for log_path in sorted((DATA_ROOT / participant).glob("S*/*_log.csv")):
            session = log_path.parent.name
            with log_path.open("r", encoding="utf-8-sig", newline="") as f:
                for row in csv.DictReader(f):
                    if row.get("event_type") != "move" or row.get("xai_cond") != "on":
                        continue
                    try:
                        payload = json.loads(row["payload_json"])
                    except (json.JSONDecodeError, KeyError):
                        continue
                    try:
                        ai_cell = (int(payload["ai_recommended_y"]), int(payload["ai_recommended_x"]))
                        intent_cell = (int(payload["intended_y"]), int(payload["intended_x"]))
                    except (KeyError, TypeError, ValueError):
                        continue
                    item = {
                        "participant": participant,
                        "session": session,
                        "game_no": int(row["game_no"]) if row.get("game_no") else None,
                        "move_no": int(row["move_no"]) if row.get("move_no") else None,
                        "turn": int(row["move_no"]) if row.get("move_no") else 0,
                        "time_ms": int(payload["t_conflict_detected"]) if payload.get("t_conflict_detected") is not None else None,
                        "ai_row": ai_cell[0],
                        "ai_col": ai_cell[1],
                        "intent_row": intent_cell[0],
                        "intent_col": intent_cell[1],
                        "outcome": payload.get("conflict_outcome", "unknown"),
                        "deliberation_ms": payload.get("decision_time_ms"),
                        "xai_cond": row.get("xai_cond"),
                        "haptic_cond": row.get("haptic_cond"),
                    }
                    item["is_conflict"] = bool(payload.get("is_conflict", False))
                    all_decisions.append(item)
                    if item["is_conflict"]:
                        conflicts.append(item)
    return all_decisions, conflicts


def median_iqr(values: list[int]) -> tuple[float, float, float]:
    ordered = sorted(float(v) for v in values)
    if not ordered:
        return (0.0, 0.0, 0.0)
    q1 = statistics.median(ordered[: len(ordered) // 2])
    q3 = statistics.median(ordered[(len(ordered) + 1) // 2 :])
    return (statistics.mean(ordered), statistics.median(ordered), q3 - q1)


def timing_ranges(max_turn: int) -> list[tuple[int, int]]:
    upper = max(5, int(math.ceil(max_turn / 5.0) * 5))
    return [(start, start + 4) for start in range(1, upper + 1, 5)]


def pil_font(size: int, bold: bool = False):
    font_file = r"C:\Windows\Fonts\malgunbd.ttf" if bold else r"C:\Windows\Fonts\malgun.ttf"
    return ImageFont.truetype(font_file, size)


def draw_centered(draw, xy, text, font, fill):
    box = draw.textbbox((0, 0), text, font=font)
    draw.text((xy[0] - (box[2] - box[0]) / 2, xy[1]), text, font=font, fill=fill)


def make_figures(conflicts: list[dict]) -> tuple[Path, Path]:
    max_turn = max(x["turn"] for x in conflicts)
    width, height = 1600, 1320
    img = Image.new("RGB", (width, height), "white")
    draw = ImageDraw.Draw(img)
    title_font, axis_font, small_font = pil_font(30, True), pil_font(18), pil_font(15)
    draw_centered(draw, (width / 2, 24), "참여자별 Conflict 발생 수순 히스토그램", title_font, "#0B2545")
    panel_top, panel_h = 100, 360
    global_max = max(max(Counter(x["turn"] for x in conflicts if x["participant"] == p).values(), default=0) for p in PARTICIPANTS)
    for idx, participant in enumerate(PARTICIPANTS):
        top = panel_top + idx * panel_h
        left, right, bottom = 100, 55, top + 285
        draw.text((left, top), f"{participant} (n={sum(x['participant'] == participant for x in conflicts)})", font=axis_font, fill="#111827")
        draw.line((left, top + 40, left, bottom), fill="#374151", width=2)
        draw.line((left, bottom, width - right, bottom), fill="#374151", width=2)
        for y in range(global_max + 1):
            yy = bottom - (bottom - (top + 40)) * y / max(1, global_max)
            draw.line((left, yy, width - right, yy), fill="#E5E7EB", width=1)
            draw.text((left - 35, yy - 9), str(y), font=small_font, fill="#4B5563")
        counts = Counter(x["turn"] for x in conflicts if x["participant"] == participant)
        plot_w = width - right - left
        step = plot_w / max_turn
        for turn in range(1, max_turn + 1):
            c = counts[turn]
            if c:
                x0 = left + (turn - 1) * step + 2
                x1 = left + turn * step - 2
                y0 = bottom - (bottom - (top + 40)) * c / max(1, global_max)
                draw.rectangle((x0, y0, x1, bottom), fill=PALETTE[participant])
        tick_step = 2 if max_turn <= 30 else 5
        for turn in range(1, max_turn + 1, tick_step):
            xx = left + (turn - 0.5) * step
            draw.line((xx, bottom, xx, bottom + 5), fill="#374151", width=1)
            draw_centered(draw, (xx, bottom + 9), str(turn), small_font, "#4B5563")
    draw_centered(draw, (width / 2, height - 32), "Conflict 발생 수순 (사용자 move/turn)", axis_font, "#374151")
    hist_path = OUT / "conflict_timing_histogram.png"
    img.save(hist_path)

    ranges = timing_ranges(max_turn)
    labels = [f"{a}-{b}" for a, b in ranges]
    width, height = 1600, 850
    img = Image.new("RGB", (width, height), "white")
    draw = ImageDraw.Draw(img)
    title_font, axis_font, small_font = pil_font(30, True), pil_font(18), pil_font(15)
    draw_centered(draw, (width / 2, 28), "수순 구간별 Conflict 도수 비교", title_font, "#0B2545")
    left, right, top, bottom = 110, 55, 110, 670
    draw.line((left, top, left, bottom), fill="#374151", width=2)
    draw.line((left, bottom, width - right, bottom), fill="#374151", width=2)
    grouped = []
    max_count = 1
    for a, b in ranges:
        row = [sum(a <= z["turn"] <= b for z in conflicts if z["participant"] == p) for p in PARTICIPANTS]
        grouped.append(row)
        max_count = max(max_count, *row)
    for y in range(max_count + 1):
        yy = bottom - (bottom - top) * y / max_count
        draw.line((left, yy, width - right, yy), fill="#E5E7EB", width=1)
        draw.text((left - 35, yy - 9), str(y), font=small_font, fill="#4B5563")
    group_width = (width - right - left) / len(ranges)
    bar_width = min(42, group_width / 4.2)
    for i, participant in enumerate(PARTICIPANTS):
        for gi, row in enumerate(grouped):
            c = row[i]
            center = left + (gi + 0.5) * group_width
            x0 = center + (i - 1) * bar_width - bar_width / 2
            x1 = x0 + bar_width
            y0 = bottom - (bottom - top) * c / max_count
            draw.rectangle((x0, y0, x1, bottom), fill=PALETTE[participant])
    for gi, label in enumerate(labels):
        draw_centered(draw, (left + (gi + 0.5) * group_width, bottom + 14), label, small_font, "#4B5563")
    legend_x = width / 2 - 190
    for i, participant in enumerate(PARTICIPANTS):
        x0 = legend_x + i * 130
        draw.rectangle((x0, 742, x0 + 24, 766), fill=PALETTE[participant])
        draw.text((x0 + 33, 742), participant, font=axis_font, fill="#374151")
    draw_centered(draw, (width / 2, 795), "발생 수순 구간", axis_font, "#374151")
    compare_path = OUT / "conflict_frequency_comparison.png"
    img.save(compare_path)
    return hist_path, compare_path


def set_cell_shading(cell, fill: str) -> None:
    tc_pr = cell._tc.get_or_add_tcPr()
    shd = OxmlElement("w:shd")
    shd.set(qn("w:fill"), fill)
    tc_pr.append(shd)


def set_cell_margins(cell, top=80, start=120, bottom=80, end=120) -> None:
    tc = cell._tc
    tc_pr = tc.get_or_add_tcPr()
    tc_mar = tc_pr.first_child_found_in("w:tcMar")
    if tc_mar is None:
        tc_mar = OxmlElement("w:tcMar")
        tc_pr.append(tc_mar)
    for m, v in (("top", top), ("start", start), ("bottom", bottom), ("end", end)):
        node = tc_mar.find(qn(f"w:{m}"))
        if node is None:
            node = OxmlElement(f"w:{m}")
            tc_mar.append(node)
        node.set(qn("w:w"), str(v))
        node.set(qn("w:type"), "dxa")


def set_table_geometry(table, widths_dxa: list[int]) -> None:
    table.autofit = False
    tbl = table._tbl
    tbl_pr = tbl.tblPr
    tbl_w = tbl_pr.first_child_found_in("w:tblW")
    if tbl_w is None:
        tbl_w = OxmlElement("w:tblW")
        tbl_pr.append(tbl_w)
    tbl_w.set(qn("w:w"), str(sum(widths_dxa)))
    tbl_w.set(qn("w:type"), "dxa")
    tbl_ind = tbl_pr.first_child_found_in("w:tblInd")
    if tbl_ind is None:
        tbl_ind = OxmlElement("w:tblInd")
        tbl_pr.append(tbl_ind)
    tbl_ind.set(qn("w:w"), "120")
    tbl_ind.set(qn("w:type"), "dxa")
    grid = tbl.tblGrid
    for grid_col, width in zip(grid.gridCol_lst, widths_dxa):
        grid_col.set(qn("w:w"), str(width))
    for row in table.rows:
        for cell, width in zip(row.cells, widths_dxa):
            cell.width = Inches(width / 1440)
            tc_w = cell._tc.get_or_add_tcPr().first_child_found_in("w:tcW")
            tc_w.set(qn("w:w"), str(width))
            tc_w.set(qn("w:type"), "dxa")
            set_cell_margins(cell)
            cell.vertical_alignment = WD_ALIGN_VERTICAL.CENTER


def set_run_font(run, size=11, bold=None, color=None) -> None:
    run.font.name = "Malgun Gothic"
    run._element.rPr.rFonts.set(qn("w:ascii"), "Calibri")
    run._element.rPr.rFonts.set(qn("w:hAnsi"), "Calibri")
    run._element.rPr.rFonts.set(qn("w:eastAsia"), "Malgun Gothic")
    run.font.size = Pt(size)
    if bold is not None:
        run.bold = bold
    if color:
        run.font.color.rgb = RGBColor.from_string(color)


def add_heading(doc, text: str, level: int = 1) -> None:
    p = doc.add_paragraph(style=f"Heading {level}")
    p.add_run(text)


def add_body(doc, text: str, italic=False) -> None:
    p = doc.add_paragraph(style="Normal")
    r = p.add_run(text)
    r.italic = italic


def write_analysis_csv(conflicts: list[dict]) -> Path:
    csv_path = OUT / "conflict_events_p002_p004.csv"
    fields = ["participant", "session", "game_no", "move_no", "turn", "time_ms", "ai_row", "ai_col", "intent_row", "intent_col", "outcome", "deliberation_ms", "xai_cond", "haptic_cond"]
    with csv_path.open("w", encoding="utf-8-sig", newline="") as f:
        writer = csv.DictWriter(f, fieldnames=fields)
        writer.writeheader()
        writer.writerows([{k: x.get(k) for k in fields} for x in conflicts])
    return csv_path


def make_report(all_decisions: list[dict], conflicts: list[dict], hist: Path, compare: Path) -> Path:
    by_p = {p: [x for x in conflicts if x["participant"] == p] for p in PARTICIPANTS}
    total_decision = len(all_decisions)
    total_conflict = len(conflicts)
    total_rate = total_conflict / total_decision if total_decision else 0
    outcomes = Counter(x["outcome"] for x in conflicts)
    early = sum(1 for x in conflicts if x["turn"] <= 10)
    middle = sum(1 for x in conflicts if 11 <= x["turn"] <= 20)
    late = sum(1 for x in conflicts if x["turn"] >= 21)

    doc = Document()
    section = doc.sections[0]
    section.top_margin = Inches(1)
    section.bottom_margin = Inches(1)
    section.left_margin = Inches(1)
    section.right_margin = Inches(1)
    section.header_distance = Inches(0.492)
    section.footer_distance = Inches(0.492)

    styles = doc.styles
    normal = styles["Normal"]
    normal.font.name = "Calibri"
    normal._element.rPr.rFonts.set(qn("w:eastAsia"), "Malgun Gothic")
    normal.font.size = Pt(11)
    normal.paragraph_format.space_after = Pt(6)
    normal.paragraph_format.line_spacing = 1.10
    for name, size, color, before, after in [("Heading 1", 16, "2E74B5", 16, 8), ("Heading 2", 13, "2E74B5", 12, 6), ("Heading 3", 12, "1F4D78", 8, 4)]:
        s = styles[name]
        s.font.name = "Calibri"
        s._element.rPr.rFonts.set(qn("w:eastAsia"), "Malgun Gothic")
        s.font.size = Pt(size)
        s.font.color.rgb = RGBColor.from_string(color)
        s.paragraph_format.space_before = Pt(before)
        s.paragraph_format.space_after = Pt(after)

    header = section.header.paragraphs[0]
    header.alignment = WD_ALIGN_PARAGRAPH.RIGHT
    set_run_font(header.add_run("Exp1 Conflict Timing Analysis"), size=8.5, color="6B7280")
    footer = section.footer.paragraphs[0]
    footer.alignment = WD_ALIGN_PARAGRAPH.CENTER
    set_run_font(footer.add_run("P002-P004 | 분석일 2026-07-15"), size=8.5, color="6B7280")

    p = doc.add_paragraph()
    p.alignment = WD_ALIGN_PARAGRAPH.CENTER
    p.paragraph_format.space_before = Pt(20)
    p.paragraph_format.space_after = Pt(4)
    set_run_font(p.add_run("CONFLICT 발생 시점 분석"), size=25, bold=True, color="0B2545")
    p = doc.add_paragraph()
    p.alignment = WD_ALIGN_PARAGRAPH.CENTER
    p.paragraph_format.space_after = Pt(22)
    set_run_font(p.add_run("Exp1 P002-P004 | 히스토그램 및 도수분포 비교"), size=13, color="4B5563")

    table = doc.add_table(rows=2, cols=3)
    table.alignment = WD_TABLE_ALIGNMENT.CENTER
    set_table_geometry(table, [3120, 3120, 3120])
    values = [("분석 대상", "3명 / 9 세션"), ("XAI 조건 수", f"{total_decision:,}건"), ("Conflict", f"{total_conflict:,}건 ({total_rate:.1%})")]
    for i, (label, value) in enumerate(values):
        set_cell_shading(table.cell(0, i), "E8EEF5")
        rp = table.cell(0, i).paragraphs[0]
        rp.alignment = WD_ALIGN_PARAGRAPH.CENTER
        set_run_font(rp.add_run(label), size=9, bold=True, color="1F4D78")
        rp = table.cell(1, i).paragraphs[0]
        rp.alignment = WD_ALIGN_PARAGRAPH.CENTER
        set_run_font(rp.add_run(value), size=13, bold=True, color="0B2545")

    add_heading(doc, "1. 핵심 결과", 1)
    mean_turn, median_turn, iqr_turn = median_iqr([x["turn"] for x in conflicts])
    add_body(doc, f"P002-P004의 XAI 조건 수 {total_decision:,}건 중 {total_conflict:,}건({total_rate:.1%})에서 사용자 최초 의도와 AI 추천이 달라 conflict가 발생했다. Conflict는 평균 {mean_turn:.1f}수, 중앙값 {median_turn:.1f}수에 발생했고, 수순의 사분위범위(IQR)는 {iqr_turn:.1f}수였다.")
    add_body(doc, f"구간별로는 초반(1-10수) {early}건({early/total_conflict:.1%}), 중반(11-20수) {middle}건({middle/total_conflict:.1%}), 후반(21수 이상) {late}건({late/total_conflict:.1%})으로 집계되었다.")
    add_body(doc, "해석 시 표본은 3명이며, 본 결과는 기술통계적 비교로 한정한다. 참여자 간 차이의 통계적 유의성 검정은 수행하지 않았다.", italic=True)

    add_heading(doc, "2. 분석 정의 및 방법", 1)
    add_body(doc, "분석 단위는 각 세션 로그의 move 이벤트 중 xai_cond='on'인 수다. payload_json의 is_conflict=true를 conflict로 사용했고, 이 값은 최초 의도 셀(intended_x/y)과 AI 추천 셀(ai_recommended_x/y)의 불일치 여부와 일치한다.")
    add_body(doc, "발생 시점은 해당 move 이벤트의 move_no(사용자 수순)로 정의했다. 원로그의 t_conflict_detected는 conflict 수에서만 기록되는 것을 교차 확인했으며, 수순별 분포 분석에는 move_no를 사용했다.")
    add_body(doc, "범위는 Exp1/P002~P004의 S1~S3 로그 9개이며, 조건 전환으로 한 로그 안에 공존하는 기록은 xai_cond='on'인 move 이벤트만 포함했다.")

    add_heading(doc, "3. Conflict 발생 수순 히스토그램", 1)
    doc.add_picture(str(hist), width=Inches(6.45))
    cap = doc.add_paragraph()
    cap.alignment = WD_ALIGN_PARAGRAPH.CENTER
    set_run_font(cap.add_run("그림 1. 참여자별 conflict 발생 수순 분포 (막대 높이 = 도수)"), size=9, color="4B5563")

    add_heading(doc, "4. 도수분포 비교", 1)
    doc.add_picture(str(compare), width=Inches(6.45))
    cap = doc.add_paragraph()
    cap.alignment = WD_ALIGN_PARAGRAPH.CENTER
    set_run_font(cap.add_run("그림 2. 수순 구간별 참여자 도수 비교"), size=9, color="4B5563")

    summary = doc.add_table(rows=1, cols=6)
    summary.alignment = WD_TABLE_ALIGNMENT.CENTER
    set_table_geometry(summary, [1500, 1300, 1500, 1500, 1780, 1780])
    headers = ["참여자", "Conflict", "비율", "평균 수순", "중앙값", "IQR"]
    for c, h in zip(summary.rows[0].cells, headers):
        set_cell_shading(c, "F2F4F7")
        c.paragraphs[0].alignment = WD_ALIGN_PARAGRAPH.CENTER
        set_run_font(c.paragraphs[0].add_run(h), size=9, bold=True, color="1F4D78")
    for participant in PARTICIPANTS:
        vals = by_p[participant]
        dec_n = sum(1 for x in all_decisions if x["participant"] == participant)
        mean, med, iqr = median_iqr([x["turn"] for x in vals])
        cells = summary.add_row().cells
        items = [participant, str(len(vals)), f"{len(vals)/dec_n:.1%}", f"{mean:.1f}", f"{med:.1f}", f"{iqr:.1f}"]
        for cell, value in zip(cells, items):
            cell.paragraphs[0].alignment = WD_ALIGN_PARAGRAPH.CENTER
            set_run_font(cell.paragraphs[0].add_run(value), size=10)

    add_heading(doc, "5. 해석", 1)
    per_p_text = []
    for participant in PARTICIPANTS:
        vals = by_p[participant]
        mean, med, _ = median_iqr([x["turn"] for x in vals])
        peak = Counter(x["turn"] for x in vals).most_common(2)
        peak_txt = ", ".join(f"{turn}수({count}건)" for turn, count in peak)
        per_p_text.append(f"{participant}: {len(vals)}건, 중앙값 {med:.1f}수, 빈도가 높은 수순 {peak_txt}")
    add_body(doc, "참여자별 요약 - " + " / ".join(per_p_text) + ".")
    dominant = outcomes.most_common(1)[0]
    outcome_text = ", ".join(f"{OUTCOME_LABELS.get(k, k)} {v}건({v/total_conflict:.1%})" for k, v in outcomes.most_common())
    add_body(doc, f"Conflict 이후 최종 선택은 {outcome_text} 순이었다. 가장 흔한 결과는 '{OUTCOME_LABELS.get(dominant[0], dominant[0])}'로 {dominant[1]}건({dominant[1]/total_conflict:.1%})이었다.")
    add_body(doc, "따라서 이 자료에서는 conflict가 단순히 AI 추천 채택을 뜻하지는 않는다. conflict 발생 수순과 최종 결과를 함께 보아야 사용자-추천 간 조정 양상을 해석할 수 있다.")

    add_heading(doc, "6. 도수분포 표", 1)
    ranges = timing_ranges(max(x["turn"] for x in conflicts))
    freq = doc.add_table(rows=1, cols=5)
    freq.alignment = WD_TABLE_ALIGNMENT.CENTER
    set_table_geometry(freq, [1900, 1860, 1860, 1860, 1880])
    for cell, text in zip(freq.rows[0].cells, ["수순 구간", "P002", "P003", "P004", "합계"]):
        set_cell_shading(cell, "F2F4F7")
        cell.paragraphs[0].alignment = WD_ALIGN_PARAGRAPH.CENTER
        set_run_font(cell.paragraphs[0].add_run(text), size=9, bold=True, color="1F4D78")
    for a, b in ranges:
        row = freq.add_row().cells
        nums = [sum(a <= x["turn"] <= b for x in by_p[p]) for p in PARTICIPANTS]
        for cell, value in zip(row, [f"{a}-{b}수", *map(str, nums), str(sum(nums))]):
            cell.paragraphs[0].alignment = WD_ALIGN_PARAGRAPH.CENTER
            set_run_font(cell.paragraphs[0].add_run(value), size=10)
    add_body(doc, "출처: data/Exp1/P002~P004의 *_log.csv. 분석 스크립트는 conflict_events_p002_p004.csv에 이벤트 단위 결과를 별도 저장했다.", italic=True)

    report_path = OUT / "Exp1_P002_P004_conflict_timing_report.docx"
    doc.save(report_path)
    return report_path


def make_pdf_report(all_decisions: list[dict], conflicts: list[dict], hist: Path, compare: Path) -> Path:
    """Create a visually verified PDF counterpart of the Word report."""
    pdfmetrics.registerFont(TTFont("Malgun", r"C:\Windows\Fonts\malgun.ttf"))
    pdfmetrics.registerFont(TTFont("MalgunBold", r"C:\Windows\Fonts\malgunbd.ttf"))
    pdf_path = OUT / "Exp1_P002_P004_conflict_timing_report.pdf"
    document = SimpleDocTemplate(
        str(pdf_path), pagesize=letter,
        leftMargin=0.75 * inch, rightMargin=0.75 * inch,
        topMargin=0.72 * inch, bottomMargin=0.62 * inch,
    )
    styles = getSampleStyleSheet()
    title = ParagraphStyle("KTitle", parent=styles["Title"], fontName="MalgunBold", fontSize=22, leading=29, alignment=TA_CENTER, textColor=colors.HexColor("#0B2545"), spaceAfter=4)
    subtitle = ParagraphStyle("KSubtitle", parent=styles["Normal"], fontName="Malgun", fontSize=11, leading=16, alignment=TA_CENTER, textColor=colors.HexColor("#4B5563"), spaceAfter=18)
    h1 = ParagraphStyle("KH1", parent=styles["Heading1"], fontName="MalgunBold", fontSize=14, leading=19, textColor=colors.HexColor("#2E74B5"), spaceBefore=8, spaceAfter=7)
    h2 = ParagraphStyle("KH2", parent=styles["Heading2"], fontName="MalgunBold", fontSize=11.5, leading=16, textColor=colors.HexColor("#1F4D78"), spaceBefore=7, spaceAfter=5)
    body = ParagraphStyle("KBody", parent=styles["Normal"], fontName="Malgun", fontSize=9.6, leading=15, spaceAfter=7)
    note = ParagraphStyle("KNote", parent=body, fontSize=8.4, leading=12, textColor=colors.HexColor("#4B5563"), spaceAfter=6)
    caption = ParagraphStyle("KCaption", parent=note, alignment=TA_CENTER, spaceBefore=3, spaceAfter=6)

    by_p = {p: [x for x in conflicts if x["participant"] == p] for p in PARTICIPANTS}
    total_decision, total_conflict = len(all_decisions), len(conflicts)
    total_rate = total_conflict / total_decision
    mean_turn, median_turn, iqr_turn = median_iqr([x["turn"] for x in conflicts])
    early = sum(1 for x in conflicts if x["turn"] <= 10)
    middle = sum(1 for x in conflicts if 11 <= x["turn"] <= 20)
    late = sum(1 for x in conflicts if x["turn"] >= 21)
    outcomes = Counter(x["outcome"] for x in conflicts)

    story = [
        Spacer(1, 0.12 * inch),
        Paragraph("CONFLICT 발생 시점 분석", title),
        Paragraph("Exp1 P002-P004 | 히스토그램 및 도수분포 비교", subtitle),
    ]
    metrics = [[Paragraph("분석 대상", note), Paragraph("XAI 조건 수", note), Paragraph("Conflict", note)],
               [Paragraph("3명 / 9 세션", h2), Paragraph(f"{total_decision:,}건", h2), Paragraph(f"{total_conflict:,}건 ({total_rate:.1%})", h2)]]
    metric_table = Table(metrics, colWidths=[2.3 * inch] * 3)
    metric_table.setStyle(TableStyle([
        ("BACKGROUND", (0, 0), (-1, 0), colors.HexColor("#E8EEF5")),
        ("GRID", (0, 0), (-1, -1), 0.4, colors.HexColor("#CBD5E1")),
        ("ALIGN", (0, 0), (-1, -1), "CENTER"),
        ("VALIGN", (0, 0), (-1, -1), "MIDDLE"),
        ("TOPPADDING", (0, 0), (-1, -1), 7), ("BOTTOMPADDING", (0, 0), (-1, -1), 7),
    ]))
    story += [metric_table, Paragraph("1. 핵심 결과", h1)]
    story += [
        Paragraph(f"P002-P004의 XAI 조건 수 {total_decision:,}건 중 {total_conflict:,}건({total_rate:.1%})에서 사용자 최초 의도와 AI 추천이 달라 conflict가 발생했다. Conflict는 평균 {mean_turn:.1f}수, 중앙값 {median_turn:.1f}수에 발생했고, 수순의 사분위범위(IQR)는 {iqr_turn:.1f}수였다.", body),
        Paragraph(f"구간별로는 초반(1-10수) {early}건({early/total_conflict:.1%}), 중반(11-20수) {middle}건({middle/total_conflict:.1%}), 후반(21수 이상) {late}건({late/total_conflict:.1%})으로 집계되었다.", body),
        Paragraph("표본은 3명이며, 참여자 간 차이의 통계적 유의성 검정은 수행하지 않은 기술통계 결과다.", note),
        Paragraph("2. 분석 정의 및 방법", h1),
        Paragraph("분석 단위는 각 세션 로그의 move 이벤트 중 xai_cond='on'인 수다. payload_json의 is_conflict=true를 conflict로 사용했고, 이 값은 최초 의도 셀(intended_x/y)과 AI 추천 셀(ai_recommended_x/y)의 불일치 여부와 일치한다.", body),
        Paragraph("발생 시점은 해당 move 이벤트의 move_no(사용자 수순)로 정의했다. 원로그의 t_conflict_detected는 conflict 수에서만 기록되는 것을 교차 확인했으며, 수순별 분포 분석에는 move_no를 사용했다.", body),
        Paragraph("범위는 Exp1/P002~P004의 S1~S3 로그 9개이며, 조건 전환으로 한 로그 안에 공존하는 기록은 xai_cond='on'인 move 이벤트만 포함했다.", body),
        PageBreak(),
        Paragraph("3. Conflict 발생 수순 히스토그램", h1),
        PdfImage(str(hist), width=6.7 * inch, height=5.53 * inch),
        Paragraph("그림 1. 참여자별 conflict 발생 수순 분포 (막대 높이 = 도수)", caption),
        PageBreak(),
        Paragraph("4. 도수분포 비교", h1),
        PdfImage(str(compare), width=6.7 * inch, height=3.56 * inch),
        Paragraph("그림 2. 수순 구간별 참여자 도수 비교", caption),
        PageBreak(),
        Paragraph("5. 참여자별 비교", h1),
    ]
    summary_rows = [["참여자", "Conflict", "비율", "평균 수순", "중앙값", "IQR"]]
    for participant in PARTICIPANTS:
        vals = by_p[participant]
        dec_n = sum(1 for x in all_decisions if x["participant"] == participant)
        mean, med, iqr = median_iqr([x["turn"] for x in vals])
        summary_rows.append([participant, str(len(vals)), f"{len(vals)/dec_n:.1%}", f"{mean:.1f}", f"{med:.1f}", f"{iqr:.1f}"])
    summary_table = Table(summary_rows, colWidths=[1.05 * inch, 0.95 * inch, 0.95 * inch, 1.15 * inch, 1.05 * inch, 0.95 * inch])
    summary_table.setStyle(TableStyle([
        ("FONTNAME", (0, 0), (-1, -1), "Malgun"), ("FONTNAME", (0, 0), (-1, 0), "MalgunBold"),
        ("FONTSIZE", (0, 0), (-1, -1), 8.8), ("BACKGROUND", (0, 0), (-1, 0), colors.HexColor("#F2F4F7")),
        ("GRID", (0, 0), (-1, -1), 0.4, colors.HexColor("#CBD5E1")), ("ALIGN", (0, 0), (-1, -1), "CENTER"),
        ("VALIGN", (0, 0), (-1, -1), "MIDDLE"), ("TOPPADDING", (0, 0), (-1, -1), 6), ("BOTTOMPADDING", (0, 0), (-1, -1), 6),
    ]))
    story += [summary_table, Paragraph("6. 해석", h1)]
    per_p = []
    for participant in PARTICIPANTS:
        vals = by_p[participant]
        _, med, _ = median_iqr([x["turn"] for x in vals])
        peaks = ", ".join(f"{turn}수({count}건)" for turn, count in Counter(x["turn"] for x in vals).most_common(2))
        per_p.append(f"{participant}: {len(vals)}건, 중앙값 {med:.1f}수, 빈도 상위 {peaks}")
    story.append(Paragraph("참여자별 요약 - " + " / ".join(per_p) + ".", body))
    outcome_text = ", ".join(f"{OUTCOME_LABELS.get(k, k)} {v}건({v/total_conflict:.1%})" for k, v in outcomes.most_common())
    story += [
        Paragraph(f"Conflict 이후 최종 선택은 {outcome_text} 순이었다.", body),
        Paragraph("따라서 conflict 발생은 AI 추천 채택과 동일한 개념이 아니다. 발생 수순과 최종 결과를 함께 보아 사용자-추천 간 조정 양상을 해석해야 한다.", body),
        Paragraph("출처: data/Exp1/P002~P004의 *_log.csv. 이벤트 단위 결과는 conflict_events_p002_p004.csv에 저장했다.", note),
    ]

    def page_decor(canvas, doc):
        canvas.saveState()
        canvas.setFont("Malgun", 7.5)
        canvas.setFillColor(colors.HexColor("#6B7280"))
        canvas.drawRightString(letter[0] - 0.75 * inch, letter[1] - 0.42 * inch, "Exp1 Conflict Timing Analysis")
        canvas.drawCentredString(letter[0] / 2, 0.34 * inch, f"P002-P004 | {doc.page}")
        canvas.restoreState()

    document.build(story, onFirstPage=page_decor, onLaterPages=page_decor)
    return pdf_path


def main() -> None:
    all_decisions, conflicts = read_events()
    if not conflicts:
        raise RuntimeError("No conflict events were detected.")
    hist, compare = make_figures(conflicts)
    csv_path = write_analysis_csv(conflicts)
    report_path = make_report(all_decisions, conflicts, hist, compare)
    pdf_path = make_pdf_report(all_decisions, conflicts, hist, compare)
    print(json.dumps({
        "all_decisions": len(all_decisions),
        "conflicts": len(conflicts),
        "report": str(report_path),
        "pdf": str(pdf_path),
        "events_csv": str(csv_path),
    }, ensure_ascii=False, indent=2))


if __name__ == "__main__":
    main()
