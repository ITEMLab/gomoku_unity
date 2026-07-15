"""Build a de-identified DV + conflict descriptive report for Exp1 P002-P004."""

from __future__ import annotations

import math
import statistics
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont
from reportlab.lib import colors
from reportlab.lib.enums import TA_CENTER
from reportlab.lib.pagesizes import letter
from reportlab.lib.styles import ParagraphStyle, getSampleStyleSheet
from reportlab.lib.units import inch
from reportlab.pdfbase import pdfmetrics
from reportlab.pdfbase.ttfonts import TTFont
from reportlab.platypus import (
    Image as PdfImage,
    PageBreak,
    Paragraph,
    SimpleDocTemplate,
    Spacer,
    Table,
    TableStyle,
)


OUT = Path(__file__).resolve().parents[1] / "output" / "pdf" / "dv_conflict_p002_p004"
OUT.mkdir(parents=True, exist_ok=True)
FONT = r"C:\Windows\Fonts\malgun.ttf"
FONT_BOLD = r"C:\Windows\Fonts\malgunbd.ttf"

PARTICIPANTS = ("P002", "P003", "P004")
CONDITIONS = ("무촉각", "유인 촉각", "반발 촉각")
COLORS = {"무촉각": "#4E79A7", "유인 촉각": "#59A14F", "반발 촉각": "#E15759"}

# 21 item answers per game, copied after removal of all direct identifiers.
# Item order: 8 agency/ownership, 5 AI attitude, 6 NASA-TLX, 2 explanation clarity.
RESPONSES = {
    "P002": [
        [2, 7, 3, 4, 5, 5, 5, 5, 7, 3, 3, 4, 5, 7, 5, 0, 3, 7, 7, 2, 2],
        [1, 1, 1, 7, 7, 1, 1, 7, 4, 5, 2, 3, 6, 1, 9, 0, 6, 3, 0, 6, 6],
        [7, 7, 7, 1, 1, 7, 7, 1, 5, 3, 4, 5, 1, 8, 0, 0, 4, 7, 3, 3, 3],
    ],
    "P003": [
        [6, 6, 6, 2, 2, 3, 3, 6, 5, 3, 6, 6, 5, 9, 8, 0, 0, 8, 2, 5, 5],
        [7, 7, 7, 1, 2, 7, 7, 1, 5, 2, 7, 7, 2, 9, 1, 0, 7, 9, 6, 4, 3],
        [5, 5, 6, 2, 5, 3, 3, 6, 3, 5, 5, 6, 3, 6, 10, 0, 6, 7, 4, 5, 6],
    ],
    "P004": [
        [7, 7, 6, 1, 5, 7, 6, 1, 7, 6, 6, 6, 2, 8, 3, 2, 7, 8, 3, 6, 6],
        [3, 4, 5, 2, 5, 3, 5, 5, 4, 5, 3, 3, 5, 3, 7, 2, 4, 7, 6, 6, 7],
        [6, 5, 6, 2, 3, 5, 5, 3, 6, 5, 5, 5, 3, 8, 6, 2, 6, 7, 6, 6, 6],
    ],
}
CONDITION_ORDER = {
    "P002": ["반발 촉각", "유인 촉각", "무촉각"],
    "P003": ["반발 촉각", "무촉각", "유인 촉각"],
    "P004": ["무촉각", "유인 촉각", "반발 촉각"],
}
CONFLICT_RATE = {
    ("P002", "유인 촉각"): 69.2, ("P002", "무촉각"): 80.6, ("P002", "반발 촉각"): 72.4,
    ("P003", "유인 촉각"): 75.0, ("P003", "무촉각"): 70.4, ("P003", "반발 촉각"): 78.9,
    ("P004", "유인 촉각"): 85.7, ("P004", "무촉각"): 75.0, ("P004", "반발 촉각"): 83.7,
}
PREFERENCE = {"P002": ("첫 번째", "두 번째"), "P003": ("세 번째", "첫 번째"), "P004": ("세 번째", "두 번째")}


def mean(values):
    return sum(values) / len(values)


def sample_sd(values):
    return statistics.stdev(values) if len(values) > 1 else 0.0


def r2(value):
    return round(value, 2)


def build_scores():
    rows = []
    for pid in PARTICIPANTS:
        for game, answers in enumerate(RESPONSES[pid], start=1):
            # Reverse-coded: three loss-of-control/ownership items and AI unpleasantness.
            agency = mean([answers[0], answers[1], answers[2], 8 - answers[3], 8 - answers[4]])
            ownership = mean([answers[5], answers[6], 8 - answers[7]])
            acceptance = mean([answers[8], answers[9], answers[10], answers[11], 8 - answers[12]])
            workload = mean([answers[13], answers[14], answers[15], answers[17], answers[18]])
            rows.append({
                "pid": pid,
                "game": game,
                "condition": CONDITION_ORDER[pid][game - 1],
                "agency": agency,
                "ownership": ownership,
                "acceptance": acceptance,
                "workload": workload,
                "performance": answers[16],
                "clarity": mean([answers[19], answers[20]]),
                "conflict": CONFLICT_RATE[(pid, CONDITION_ORDER[pid][game - 1])],
            })
    return rows


def condition_stats(rows):
    result = {}
    for condition in CONDITIONS:
        subset = [r for r in rows if r["condition"] == condition]
        result[condition] = {
            k: (mean([r[k] for r in subset]), sample_sd([r[k] for r in subset]))
            for k in ("agency", "ownership", "acceptance", "workload", "performance", "clarity", "conflict")
        }
    return result


def pil_font(size, bold=False):
    return ImageFont.truetype(FONT_BOLD if bold else FONT, size)


def make_subjective_chart(stats):
    width, height = 1500, 830
    image = Image.new("RGB", (width, height), "white")
    draw = ImageDraw.Draw(image)
    title, label, small = pil_font(34, True), pil_font(22), pil_font(19)
    draw.text((90, 45), "조건별 주관적 DV 평균 (1-7점, 오차막대 = 표준편차)", font=title, fill="#0B2545")
    left, right, top, bottom = 110, 80, 135, 675
    draw.line((left, top, left, bottom), fill="#374151", width=2)
    draw.line((left, bottom, width - right, bottom), fill="#374151", width=2)
    for value in range(1, 8):
        y = bottom - (bottom - top) * value / 7
        draw.line((left, y, width - right, y), fill="#E5E7EB", width=1)
        draw.text((left - 40, y - 11), str(value), font=small, fill="#4B5563")
    measures = [("agency", "행위 주체감"), ("ownership", "신체 소유감"), ("acceptance", "AI 수용성"), ("clarity", "설명 명확성")]
    group_w = (width - right - left) / len(measures)
    bar_w = 65
    for g, (key, name) in enumerate(measures):
        center = left + (g + 0.5) * group_w
        for c, condition in enumerate(CONDITIONS):
            value, spread = stats[condition][key]
            x0 = center + (c - 1) * (bar_w + 10) - bar_w / 2
            x1 = x0 + bar_w
            y0 = bottom - (bottom - top) * value / 7
            draw.rectangle((x0, y0, x1, bottom), fill=COLORS[condition])
            xmid = (x0 + x1) / 2
            err_top = bottom - (bottom - top) * min(7, value + spread) / 7
            err_bottom = bottom - (bottom - top) * max(0, value - spread) / 7
            draw.line((xmid, err_top, xmid, err_bottom), fill="#1F2937", width=2)
            draw.line((xmid - 8, err_top, xmid + 8, err_top), fill="#1F2937", width=2)
            draw.line((xmid - 8, err_bottom, xmid + 8, err_bottom), fill="#1F2937", width=2)
        bbox = draw.textbbox((0, 0), name, font=label)
        draw.text((center - (bbox[2] - bbox[0]) / 2, bottom + 22), name, font=label, fill="#111827")
    legend_y = 760
    for i, condition in enumerate(CONDITIONS):
        x = 345 + i * 275
        draw.rectangle((x, legend_y, x + 28, legend_y + 28), fill=COLORS[condition])
        draw.text((x + 42, legend_y - 1), condition, font=label, fill="#374151")
    path = OUT / "dv_condition_comparison.png"
    image.save(path)
    return path


def make_conflict_chart(stats):
    width, height = 1500, 760
    image = Image.new("RGB", (width, height), "white")
    draw = ImageDraw.Draw(image)
    title, label, small = pil_font(34, True), pil_font(22), pil_font(19)
    draw.text((90, 42), "조건별 workload 및 conflict 비율", font=title, fill="#0B2545")
    panels = [(110, 710, "workload", "Workload (0-10점)"), (820, 1420, "conflict", "Conflict 비율 (%)")]
    for left, right, key, heading in panels:
        top, bottom = 145, 610
        max_value = 10 if key == "workload" else 100
        draw.text((left, 105), heading, font=label, fill="#374151")
        draw.line((left, top, left, bottom), fill="#374151", width=2)
        draw.line((left, bottom, right, bottom), fill="#374151", width=2)
        tick = 2 if key == "workload" else 20
        for value in range(0, max_value + 1, tick):
            y = bottom - (bottom - top) * value / max_value
            draw.line((left, y, right, y), fill="#E5E7EB", width=1)
            draw.text((left - 45, y - 10), str(value), font=small, fill="#4B5563")
        span = (right - left) / 3
        for i, condition in enumerate(CONDITIONS):
            value, spread = stats[condition][key]
            x0 = left + i * span + 60
            x1 = left + (i + 1) * span - 60
            y0 = bottom - (bottom - top) * value / max_value
            draw.rectangle((x0, y0, x1, bottom), fill=COLORS[condition])
            text = f"{value:.1f}"
            box = draw.textbbox((0, 0), text, font=label)
            draw.text(((x0 + x1) / 2 - (box[2] - box[0]) / 2, y0 - 33), text, font=label, fill="#111827")
            name = condition.replace(" ", "\n")
            for j, line in enumerate(name.split("\n")):
                box = draw.textbbox((0, 0), line, font=small)
                draw.text(((x0 + x1) / 2 - (box[2] - box[0]) / 2, bottom + 20 + j * 24), line, font=small, fill="#374151")
    path = OUT / "workload_conflict_comparison.png"
    image.save(path)
    return path


def paragraph(text, style):
    return Paragraph(text.replace("\n", "<br/>"), style)


def page_number(canvas, doc):
    canvas.saveState()
    canvas.setFont("Malgun", 8)
    canvas.setFillColor(colors.HexColor("#6B7280"))
    canvas.drawString(0.75 * inch, 0.44 * inch, "Exp1 P002-P004 | DV + Conflict 보충 분석")
    canvas.drawRightString(7.75 * inch, 0.44 * inch, f"{doc.page}")
    canvas.restoreState()


def build_pdf(rows, stats, chart1, chart2):
    pdfmetrics.registerFont(TTFont("Malgun", FONT))
    pdfmetrics.registerFont(TTFont("Malgun-Bold", FONT_BOLD))
    pdf = OUT / "Exp1_P002_P004_DV_conflict_descriptive_report.pdf"
    document = SimpleDocTemplate(
        str(pdf), pagesize=letter, rightMargin=0.65 * inch, leftMargin=0.65 * inch,
        topMargin=0.6 * inch, bottomMargin=0.7 * inch,
    )
    base = getSampleStyleSheet()
    title = ParagraphStyle("KTitle", parent=base["Title"], fontName="Malgun-Bold", fontSize=22,
                           leading=29, textColor=colors.HexColor("#0B2545"), alignment=TA_CENTER, spaceAfter=8)
    subtitle = ParagraphStyle("KSub", parent=base["Normal"], fontName="Malgun", fontSize=9.5,
                              leading=14, textColor=colors.HexColor("#4B5563"), alignment=TA_CENTER, spaceAfter=14)
    h1 = ParagraphStyle("KH1", parent=base["Heading1"], fontName="Malgun-Bold", fontSize=14,
                        leading=19, textColor=colors.HexColor("#0B2545"), spaceBefore=11, spaceAfter=6)
    body = ParagraphStyle("KBody", parent=base["BodyText"], fontName="Malgun", fontSize=9.5,
                          leading=14, spaceAfter=6)
    small = ParagraphStyle("KSmall", parent=body, fontSize=8.1, leading=11, textColor=colors.HexColor("#4B5563"))
    cell = ParagraphStyle("KCell", parent=body, fontSize=8.4, leading=10.5, spaceAfter=0, alignment=TA_CENTER)
    cell_left = ParagraphStyle("KCellLeft", parent=cell, alignment=0)
    story = []
    story += [paragraph("Exp1 P002-P004: DV와 conflict 결합 기술분석", title),
              paragraph("Google Forms의 게임 후 설문 DV와 Exp1 이벤트 로그를 결합한 탐색적 보고서 | 2026-07-15", subtitle)]

    story.append(paragraph("핵심 요약", h1))
    summary = [
        [paragraph("관찰", cell_left), paragraph("기술통계 결과", cell_left)],
        [paragraph("자기 통제감", cell_left), paragraph("무촉각 조건에서 행위 주체감 6.60/7, 신체 소유감 6.89/7로 가장 높았다. 유인 촉각은 각각 3.40, 2.45로 가장 낮았다.", cell_left)],
        [paragraph("설명의 명확성", cell_left), paragraph("유인 촉각이 6.00/7로 가장 높았지만, 통제감·소유감·AI 수용성은 가장 낮았다. 설명을 이해하는 것과 개입을 선호하는 것은 분리될 수 있다.", cell_left)],
        [paragraph("부담 및 conflict", cell_left), paragraph("반발 촉각은 workload 5.47/10, conflict 비율 78.33%로 세 조건 중 가장 높았다. 다만 conflict 비율의 조건 간 범위는 75.33-78.33%로 작았다.", cell_left)],
    ]
    table = Table(summary, colWidths=[1.28 * inch, 5.1 * inch])
    table.setStyle(TableStyle([
        ("BACKGROUND", (0, 0), (-1, 0), colors.HexColor("#E8EEF5")),
        ("TEXTCOLOR", (0, 0), (-1, 0), colors.HexColor("#0B2545")),
        ("GRID", (0, 0), (-1, -1), 0.35, colors.HexColor("#CBD5E1")),
        ("VALIGN", (0, 0), (-1, -1), "MIDDLE"),
        ("LEFTPADDING", (0, 0), (-1, -1), 7), ("RIGHTPADDING", (0, 0), (-1, -1), 7),
        ("TOPPADDING", (0, 0), (-1, -1), 6), ("BOTTOMPADDING", (0, 0), (-1, -1), 6),
    ]))
    story += [table, Spacer(1, 8), paragraph("분석 설계", h1)]
    story.append(paragraph(
        "대상은 P002-P004의 설문 응답 3건과 각 참여자의 XAI-on move 로그다. 각 참여자는 무촉각·유인 촉각·반발 촉각 조건을 한 번씩 경험했다. "
        "행위 주체감·신체 소유감·AI 수용성·설명 명확성은 1-7점(높을수록 긍정), workload는 NASA-TLX의 정신/신체/시간 요구·노력·좌절감 평균 0-10점(높을수록 부담)으로 산출했다. "
        "부정 문항은 역채점했다. 개인식별 열은 분석에 사용하지 않았다.", body))
    story.append(paragraph("<b>해석 범위:</b> 반복측정 n=3이므로 평균과 개인별 방향을 요약한 탐색적 결과다. p값, 효과크기, 일반화 결론은 제시하지 않는다.", small))

    story += [PageBreak(), paragraph("1. 조건별 DV 비교", h1), PdfImage(str(chart1), width=7.1 * inch, height=3.92 * inch)]
    table_data = [[paragraph("조건", cell), paragraph("행위 주체감", cell), paragraph("신체 소유감", cell), paragraph("AI 수용성", cell), paragraph("명확성", cell)]]
    for condition in CONDITIONS:
        table_data.append([paragraph(condition, cell)] + [paragraph(f"{stats[condition][key][0]:.2f} ({stats[condition][key][1]:.2f})", cell) for key in ("agency", "ownership", "acceptance", "clarity")])
    table = Table(table_data, colWidths=[1.0 * inch, 1.35 * inch, 1.35 * inch, 1.35 * inch, 1.25 * inch])
    table.setStyle(TableStyle([
        ("BACKGROUND", (0, 0), (-1, 0), colors.HexColor("#E8EEF5")), ("GRID", (0, 0), (-1, -1), 0.35, colors.HexColor("#CBD5E1")),
        ("VALIGN", (0, 0), (-1, -1), "MIDDLE"), ("LEFTPADDING", (0, 0), (-1, -1), 5), ("RIGHTPADDING", (0, 0), (-1, -1), 5),
        ("TOPPADDING", (0, 0), (-1, -1), 5), ("BOTTOMPADDING", (0, 0), (-1, -1), 5),
    ]))
    story += [table, Spacer(1, 7), paragraph("표의 값은 평균(표준편차)이다. 무촉각은 통제감과 소유감에서 일관되게 우세했으며, 유인 촉각은 설명 명확성만 가장 높았다.", body)]

    story += [PageBreak(), paragraph("2. 부담, conflict, 개인별 패턴", h1), PdfImage(str(chart2), width=7.1 * inch, height=3.00 * inch)]
    detailed = [[paragraph("참여자", cell), paragraph("조건", cell), paragraph("주체감", cell), paragraph("소유감", cell), paragraph("수용성", cell), paragraph("부담", cell), paragraph("conflict", cell)]]
    for row in rows:
        detailed.append([paragraph(row["pid"], cell), paragraph(row["condition"], cell), paragraph(f"{row['agency']:.1f}", cell), paragraph(f"{row['ownership']:.1f}", cell), paragraph(f"{row['acceptance']:.1f}", cell), paragraph(f"{row['workload']:.1f}", cell), paragraph(f"{row['conflict']:.1f}%", cell)])
    table = Table(detailed, colWidths=[0.7 * inch, 1.15 * inch, 0.78 * inch, 0.78 * inch, 0.78 * inch, 0.72 * inch, 0.9 * inch], repeatRows=1)
    table.setStyle(TableStyle([
        ("BACKGROUND", (0, 0), (-1, 0), colors.HexColor("#E8EEF5")), ("GRID", (0, 0), (-1, -1), 0.35, colors.HexColor("#CBD5E1")),
        ("VALIGN", (0, 0), (-1, -1), "MIDDLE"), ("LEFTPADDING", (0, 0), (-1, -1), 4), ("RIGHTPADDING", (0, 0), (-1, -1), 4),
        ("TOPPADDING", (0, 0), (-1, -1), 4), ("BOTTOMPADDING", (0, 0), (-1, -1), 4),
    ]))
    story += [table, PageBreak(), paragraph("3. 해석과 후속 권고", h1)]
    story.append(paragraph(
        "조건별 conflict 비율은 무촉각 75.33%, 유인 촉각 76.63%, 반발 촉각 78.33%로 모두 높은 범위에 모였다. 따라서 유인 촉각에서 관찰된 낮은 주체감·소유감·수용성을 단순히 conflict가 더 자주 발생했기 때문이라고 보기는 어렵다. "
        "9개의 참여자-조건 관측치에서 conflict 비율과 주체감/부담의 상관은 각각 r=.34, r=.38이었지만, 표본이 매우 작고 독립 관측이 아니므로 탐색적 참고값일 뿐이다.", body))
    story.append(paragraph(
        "선호 조건 투표(게임 순서를 조건으로 환산)에서는 반발 촉각 2명, 유인 촉각 1명, 무촉각 0명이 가장 선호로 선택됐다. 반대로 가장 방해된 조건은 유인 촉각 2명, 반발 촉각 1명이었다. 동일 조건이 일부 참여자에게 선호·방해 모두로 나타나 개인차가 크다는 점을 시사한다.", body))
    story.append(paragraph("후속 권고", h1))
    story.append(paragraph(
        "다음 표본에서는 조건 순서를 완전 균형화하고, 각 조건에 동등한 수의 유효 게임을 확보할 것을 권장한다. 또한 유인 촉각의 강도·타이밍을 조정한 세부 조건을 두어 ‘설명은 명확하지만 통제감은 낮은’ 패턴이 촉각 설계 자체에서 재현되는지 검증할 필요가 있다.", body))
    story.append(Spacer(1, 4))
    story.append(paragraph("출처: 사용자 제공 Google Sheets(게임 후 설문) 및 C:/Users/hitlab/Desktop/dys-gomoku-unity-2026/data/Exp1의 P002-P004 로그. 분석 기준일 2026-07-15.", small))
    document.build(story, onFirstPage=page_number, onLaterPages=page_number)
    return pdf


if __name__ == "__main__":
    score_rows = build_scores()
    stat_rows = condition_stats(score_rows)
    subjective_chart = make_subjective_chart(stat_rows)
    conflict_chart = make_conflict_chart(stat_rows)
    result = build_pdf(score_rows, stat_rows, subjective_chart, conflict_chart)
    print(result)
