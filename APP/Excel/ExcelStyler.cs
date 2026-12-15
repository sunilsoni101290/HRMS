using ClosedXML.Excel;

namespace APP.Excel
{
    /// <summary>
    /// ONE place that decides how every downloaded workbook looks. ExcelEngine uses it for all shared exports/templates,
    /// and the few hand-rolled workbooks (Employee import template / error report / employee export) call it too, so
    /// headers are readable everywhere: dark text on a light fill, bold, centred, wrapped, bordered, with a sane row height,
    /// widths clamped to a readable range, frozen header row, AutoFilter and fit-to-width printing.
    /// </summary>
    public static class ExcelStyler
    {
        // Dark navy text on light blue: high contrast, never white-on-white and still readable if the fill is ignored by a viewer.
        public static readonly XLColor HeaderTextColor = XLColor.FromHtml("#0F1F3D");
        public static readonly XLColor HeaderFillColor = XLColor.FromHtml("#DCE6F4");
        public static readonly XLColor HeaderBorderColor = XLColor.FromHtml("#7F8FA9");

        public const double MinColumnWidth = 12;
        public const double MaxColumnWidth = 45;
        public const double MinHeaderRowHeight = 25;

        public const string DateFormat = "dd-mmm-yyyy";
        public const string RupeeFormat = "[$₹-4009] #,##0.00";
        public const string NumberFormat = "#,##0.00";

        /// <summary>Styles one header cell (use when a sheet writes its header cell by cell).</summary>
        public static void StyleHeaderCell(IXLCell cell)
        {
            var s = cell.Style;
            s.Font.Bold = true;
            s.Font.FontSize = 11;
            s.Font.FontColor = HeaderTextColor;
            s.Fill.PatternType = XLFillPatternValues.Solid;
            s.Fill.BackgroundColor = HeaderFillColor;
            s.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            s.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            s.Alignment.WrapText = true;
            s.Border.OutsideBorder = XLBorderStyleValues.Thin;
            s.Border.OutsideBorderColor = HeaderBorderColor;
        }

        /// <summary>
        /// Finishes a sheet whose header is on <paramref name="headerRow"/> and data follows. Safe to call once, after all
        /// cells are written: it only touches formatting, never cell values or formulas.
        /// </summary>
        public static void FinalizeSheet(IXLWorksheet sheet, int headerRow, int columnCount, int lastRow, bool landscape = true)
        {
            if (columnCount <= 0) return;
            if (lastRow < headerRow) lastRow = headerRow;

            // Make sure nothing is hidden (template-inherited or stray settings).
            sheet.Row(headerRow).Unhide();
            for (var c = 1; c <= columnCount; c++) sheet.Column(c).Unhide();

            for (var c = 1; c <= columnCount; c++) StyleHeaderCell(sheet.Cell(headerRow, c));

            // Widths from header + content, clamped; wide headers wrap instead of making a huge column.
            var maxHeaderLines = 1;
            for (var c = 1; c <= columnCount; c++)
            {
                var col = sheet.Column(c);
                col.AdjustToContents(headerRow, lastRow);
                var width = col.Width;
                if (width < MinColumnWidth) width = MinColumnWidth;
                if (width > MaxColumnWidth) width = MaxColumnWidth;
                col.Width = width;

                var headerLen = (sheet.Cell(headerRow, c).GetString() ?? string.Empty).Length;
                var lines = (int)Math.Ceiling(headerLen * 1.15 / Math.Max(width - 2, 1));
                if (lines > maxHeaderLines) maxHeaderLines = lines;
            }
            sheet.Row(headerRow).Height = Math.Max(MinHeaderRowHeight, maxHeaderLines * 15 + 8);

            // Freeze exactly up to the header row; filter on header + data.
            sheet.SheetView.FreezeRows(headerRow);
            if (lastRow >= headerRow)
            {
                sheet.Range(headerRow, 1, lastRow, columnCount).SetAutoFilter();
            }

            sheet.PageSetup.PageOrientation = landscape && columnCount > 6 ? XLPageOrientation.Landscape : XLPageOrientation.Portrait;
            sheet.PageSetup.PaperSize = XLPaperSize.A4Paper;
            sheet.PageSetup.FitToPages(1, 0);
            sheet.PageSetup.SetRowsToRepeatAtTop(headerRow, headerRow);
        }

        /// <summary>Header-text heuristic for rupee columns. Only used for decimal/double cells; counts, days, codes and rates stay plain numbers.</summary>
        public static bool IsMoneyHeader(string? header)
        {
            var h = (header ?? string.Empty).ToLowerInvariant();
            if (h.Length == 0) return false;

            string[] never = { "day", "%", "percent", "hour", "count", "number", "no.", "code", "rate", "ratio", "year", "month", "age" };
            if (never.Any(x => h.Contains(x))) return false;

            string[] money = { "salary", "amount", "gross", "net", "pay", "deduction", "allowance", "basic", "ctc", "tax", "tds",
                               "balance", "emi", "principal", "interest", "cost", "wage", "bonus", "loan", "advance", "earning",
                               "hra", "pf", "esi", "gratuity", "overtime", "installment", "recovery", "outstanding", "total" };
            return money.Any(x => h.Contains(x));
        }

        /// <summary>Sanitises a sheet name to Excel's rules (31 chars, no : \ / ? * [ ]).</summary>
        public static string SafeSheetName(string? name, string fallback = "Data")
        {
            var n = string.IsNullOrWhiteSpace(name) ? fallback : name;
            foreach (var ch in new[] { ':', '\\', '/', '?', '*', '[', ']' }) n = n.Replace(ch, ' ');
            n = n.Trim().Trim('\'');
            if (n.Length == 0) n = fallback;
            return n.Length > 31 ? n.Substring(0, 31) : n;
        }
    }
}
