using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace Bravo.Tests.Shared;

/// <summary>
/// Reads what the tests check in an Excel workbook, which is a ZIP file with XML files in it.
/// </summary>
internal sealed class SavedWorkbook
{
    private static readonly XNamespace s_namespace = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private readonly XElement _styles;

    public SavedWorkbook(Stream stream)
    {
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        _styles = ReadPart(archive, "xl/styles.xml");
        // The library numbers the files of the sheets in the order of the workbook.
        var names = ReadPart(archive, "xl/workbook.xml")
            .Descendants(s_namespace + "sheet")
            .Select(sheet => Unescape(sheet.Attribute("name")!.Value));
        Sheets =
        [
            .. names.Select((name, index) =>
                new Sheet(this, name, ReadPart(archive, $"xl/worksheets/sheet{index + 1}.xml"))),
        ];
    }

    public IReadOnlyList<Sheet> Sheets { get; }

    public static SavedWorkbook Open(string path)
    {
        using var stream = File.OpenRead(path);

        return new SavedWorkbook(stream);
    }

    private static XElement ReadPart(ZipArchive archive, string name)
    {
        using var stream = archive.GetEntry(name)!.Open();

        return XElement.Load(stream, LoadOptions.PreserveWhitespace);
    }

    /// <summary>
    /// Restores the characters that XML doesn't allow, which a workbook writes as _x0001_.
    /// </summary>
    private static string Unescape(string text)
    {
        return XmlConvert.DecodeName(text);
    }

    internal sealed class Sheet(SavedWorkbook workbook, string name, XElement content)
    {
        private readonly XElement _content = content;
        private readonly SavedWorkbook _workbook = workbook;

        public string Name { get; } = name;

        /// <summary>
        /// Gets the cells that the filter covers, such as A1:B3, or <see langword="null"/> without a filter.
        /// </summary>
        public string? Filter => (string?)_content.Element(s_namespace + "autoFilter")?.Attribute("ref");

        /// <summary>
        /// Gets the number of rows that stay in view when the user scrolls.
        /// </summary>
        public int FrozenRowCount =>
            (int?)_content.Descendants(s_namespace + "pane").SingleOrDefault()?.Attribute("ySplit") ?? 0;

        /// <summary>
        /// Gets the values of the cells, one array for each row that isn't empty.
        /// </summary>
        public IReadOnlyList<string[]> Rows { get; } =
        [
            .. content.Descendants(s_namespace + "row")
                .Select(row => row.Elements(s_namespace + "c").Select(GetValue).ToArray()),
        ];

        /// <summary>
        /// Returns the width of a column, counted from 1, or <see langword="null"/> if it has the default one.
        /// </summary>
        public double? GetColumnWidth(int number)
        {
            var column = _content.Descendants(s_namespace + "col")
                .SingleOrDefault(column => (int)column.Attribute("min")! == number);

            return (double?)column?.Attribute("width");
        }

        /// <summary>
        /// Returns the background color of a cell, such as FF004586, or <see langword="null"/> if it has none.
        /// </summary>
        public string? GetFill(string reference)
        {
            var index = (int)GetStyle(reference).Attribute("fillId")!;
            var pattern = _workbook._styles.Element(s_namespace + "fills")!
                .Descendants(s_namespace + "patternFill")
                .ElementAt(index);

            return (string?)pattern.Attribute("patternType") == "solid"
                ? (string?)pattern.Element(s_namespace + "fgColor")!.Attribute("rgb")
                : null;
        }

        /// <summary>
        /// Returns the color of the text in a cell, such as FFFFFFFF, followed by "bold" if it's bold.
        /// </summary>
        public string GetFont(string reference)
        {
            var index = (int)GetStyle(reference).Attribute("fontId")!;
            var font = _workbook._styles.Element(s_namespace + "fonts")!.Elements(s_namespace + "font").ElementAt(index);
            var color = font.Element(s_namespace + "color")!.Attribute("rgb")!.Value;

            return font.Element(s_namespace + "b") is null ? color : $"{color} bold";
        }

        /// <summary>
        /// Returns the format of a cell, or its number if it's one that Excel defines: 0 is "General", and 1 is "0".
        /// </summary>
        public string GetNumberFormat(string reference)
        {
            var id = GetStyle(reference).Attribute("numFmtId")!.Value;
            var format = _workbook._styles.Descendants(s_namespace + "numFmt")
                .SingleOrDefault(format => format.Attribute("numFmtId")!.Value == id);

            return (string?)format?.Attribute("formatCode") ?? id;
        }

        /// <summary>
        /// Returns the type and the content of a cell, such as "number 1.5" or "text a". An empty cell is "blank".
        /// </summary>
        private static string GetValue(XElement cell)
        {
            if (cell.Element(s_namespace + "is") is { } text)
            {
                return $"text {Unescape(text.Value)}";
            }

            return cell.Element(s_namespace + "v") is { } number ? $"number {number.Value}" : "blank";
        }

        private XElement GetStyle(string reference)
        {
            var cell = _content.Descendants(s_namespace + "c")
                .Single(cell => cell.Attribute("r")!.Value == reference);
            var index = (int?)cell.Attribute("s") ?? 0;

            return _workbook._styles.Element(s_namespace + "cellXfs")!.Elements().ElementAt(index);
        }
    }
}
