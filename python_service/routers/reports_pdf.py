import io
from datetime import datetime
from typing import Any, Dict, List
from fastapi import APIRouter, Depends
from fastapi.responses import Response
from pydantic import BaseModel
from security import verify_internal_api_key
from reportlab.lib import colors
from reportlab.lib.pagesizes import A4, landscape
from reportlab.lib.styles import getSampleStyleSheet, ParagraphStyle
from reportlab.lib.units import mm
from reportlab.platypus import SimpleDocTemplate, Paragraph, Spacer, Table, TableStyle

router = APIRouter(
    prefix="/api/engine",
    tags=["PDF Export"],
    dependencies=[Depends(verify_internal_api_key)],
)


class PdfExportRequest(BaseModel):
    collegeName: str = "Institute of Engineering & Technology"
    reportTitle: str = "Smart Class Substitution Report"
    dateRangeLabel: str = "All Time"
    summary: Dict[str, Any]
    records: List[Dict[str, Any]]


@router.post("/export-pdf")
def export_pdf(payload: PdfExportRequest):
    buf = io.BytesIO()
    doc = SimpleDocTemplate(
        buf,
        pagesize=landscape(A4),
        leftMargin=14 * mm,
        rightMargin=14 * mm,
        topMargin=14 * mm,
        bottomMargin=14 * mm,
    )
    styles = getSampleStyleSheet()
    title_style = ParagraphStyle(
        "CollegeTitle",
        parent=styles["Heading1"],
        fontSize=16,
        textColor=colors.HexColor("#1e293b"),
        spaceAfter=2,
    )
    subtitle_style = ParagraphStyle(
        "ReportSubtitle",
        parent=styles["Heading2"],
        fontSize=12,
        textColor=colors.HexColor("#0d6efd"),
        spaceAfter=6,
    )
    meta_style = ParagraphStyle(
        "Meta",
        parent=styles["Normal"],
        fontSize=9,
        textColor=colors.HexColor("#475569"),
        spaceAfter=10,
    )
    cell_style = ParagraphStyle("Cell", parent=styles["Normal"], fontSize=8, leading=10)

    elements = []
    elements.append(Paragraph(payload.collegeName, title_style))
    elements.append(Paragraph(payload.reportTitle, subtitle_style))
    elements.append(
        Paragraph(
            f"<b>Generated Date:</b> {datetime.now().strftime('%d %b %Y %H:%M:%S')} &nbsp;&nbsp;|&nbsp;&nbsp; "
            f"<b>Selected Date Range:</b> {payload.dateRangeLabel}",
            meta_style,
        )
    )

    # Summary Statistics Table
    s = payload.summary
    sum_data = [
        [
            "Total Substitutions",
            "Successful",
            "Pending",
            "Failed / Unassigned",
            "Planned",
            "Emergency",
            "Re-substitutions",
            "Avg Acceptance",
            "Admin Interventions",
        ],
        [
            str(s.get("totalSubstitutions", 0)),
            str(s.get("successfulSubstitutions", 0)),
            str(s.get("pendingRequests", 0)),
            str(s.get("failedRequests", 0)),
            str(s.get("plannedSubstitutions", 0)),
            str(s.get("emergencySubstitutions", 0)),
            str(s.get("resubstitutionCount", 0)),
            f"{s.get('avgAcceptanceSeconds', 0)}s",
            str(s.get("adminInterventionCount", 0)),
        ],
    ]
    sum_table = Table(sum_data, repeatRows=1)
    sum_table.setStyle(
        TableStyle([
            ("BACKGROUND", (0, 0), (-1, 0), colors.HexColor("#1e293b")),
            ("TEXTCOLOR", (0, 0), (-1, 0), colors.white),
            ("FONTNAME", (0, 0), (-1, 0), "Helvetica-Bold"),
            ("FONTSIZE", (0, 0), (-1, -1), 8),
            ("ALIGN", (0, 0), (-1, -1), "CENTER"),
            ("VALIGN", (0, 0), (-1, -1), "MIDDLE"),
            ("BACKGROUND", (0, 1), (-1, 1), colors.HexColor("#f8fafc")),
            ("GRID", (0, 0), (-1, -1), 0.5, colors.HexColor("#cbd5e1")),
            ("TOPPADDING", (0, 0), (-1, -1), 6),
            ("BOTTOMPADDING", (0, 0), (-1, -1), 6),
        ])
    )
    elements.append(sum_table)
    elements.append(Spacer(1, 12))

    # Detailed Substitution Records Table
    elements.append(Paragraph("<b>Detailed Substitution Records</b>", styles["Heading3"]))
    elements.append(Spacer(1, 4))

    headers = [
        "ID", "Original Teacher", "Substitute Teacher", "Dept",
        "Class", "Subject", "Date", "Period", "Type", "Status", "Accepted At"
    ]
    table_rows = [headers]
    for rec in payload.records:
        table_rows.append([
            str(rec.get("substitutionId", "")),
            Paragraph(str(rec.get("originalTeacher", "")), cell_style),
            Paragraph(str(rec.get("substituteTeacher", "-")), cell_style),
            str(rec.get("department", "")),
            str(rec.get("className", "")),
            Paragraph(str(rec.get("subjectName", "")), cell_style),
            str(rec.get("date", "")),
            f"P{rec.get('period', '')}",
            str(rec.get("substitutionType", "")),
            str(rec.get("assignmentStatus", "")),
            Paragraph(str(rec.get("acceptanceTimestamp", "-")), cell_style),
        ])

    if len(table_rows) == 1:
        table_rows.append(["-", "No substitution records found for the selected filters.", "", "", "", "", "", "", "", "", ""])

    col_widths = [12 * mm, 32 * mm, 32 * mm, 14 * mm, 20 * mm, 34 * mm, 24 * mm, 14 * mm, 24 * mm, 26 * mm, 34 * mm]
    rec_table = Table(table_rows, colWidths=col_widths, repeatRows=1)
    rec_table.setStyle(
        TableStyle([
            ("BACKGROUND", (0, 0), (-1, 0), colors.HexColor("#0d6efd")),
            ("TEXTCOLOR", (0, 0), (-1, 0), colors.white),
            ("FONTNAME", (0, 0), (-1, 0), "Helvetica-Bold"),
            ("FONTSIZE", (0, 0), (-1, -1), 8),
            ("VALIGN", (0, 0), (-1, -1), "MIDDLE"),
            ("ROWBACKGROUNDS", (0, 1), (-1, -1), [colors.white, colors.HexColor("#f1f5f9")]),
            ("GRID", (0, 0), (-1, -1), 0.4, colors.HexColor("#cbd5e1")),
            ("TOPPADDING", (0, 0), (-1, -1), 5),
            ("BOTTOMPADDING", (0, 0), (-1, -1), 5),
        ])
    )
    elements.append(rec_table)

    doc.build(elements)
    pdf_bytes = buf.getvalue()
    buf.close()

    return Response(
        content=pdf_bytes,
        media_type="application/pdf",
        headers={"Content-Disposition": "attachment; filename=substitution_report.pdf"},
    )
