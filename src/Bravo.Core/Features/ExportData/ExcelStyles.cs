using System.Drawing;
using LargeXlsx;

namespace Bravo.Core.Features.ExportData;

internal static class ExcelStyles
{
    public static XlsxStyle Bold { get; } = XlsxStyle.Default.With(XlsxStyle.Default.Font.WithBold());

    public static XlsxStyle Date { get; } = XlsxStyle.Default.With(new XlsxNumberFormat("yyyy-mm-dd hh:mm:ss"));

    public static XlsxStyle Header { get; } = XlsxStyle.Default
        .With(XlsxStyle.Default.Font.WithBold().With(Color.White))
        .With(new XlsxFill(Color.FromArgb(0x00, 0x45, 0x86)));

    /// <summary>
    /// Gets the style for a whole number of 12 digits or more, which Excel would show as 1.23457E+11.
    /// </summary>
    public static XlsxStyle LongNumber { get; } = XlsxStyle.Default.With(XlsxNumberFormat.Integer);

    public static XlsxStyle Time { get; } = XlsxStyle.Default.With(new XlsxNumberFormat("hh:mm:ss"));

    public static XlsxStyle Truncated { get; } = XlsxStyle.Default
        .With(new XlsxFill(Color.FromArgb(0xFF, 0xFF, 0x88)))
        .With(XlsxBorder.Around(new XlsxBorder.Line(Color.DeepPink, XlsxBorder.Style.Dashed)));
}
