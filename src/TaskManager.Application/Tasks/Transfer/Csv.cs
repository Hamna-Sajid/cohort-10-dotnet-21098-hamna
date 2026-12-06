using System.Text;

namespace TaskManager.Application.Tasks.Transfer;

/// <summary>A data row from a CSV file, with its line number as a spreadsheet would show it.</summary>
public sealed record CsvRow(int Line, IReadOnlyList<string> Cells);

/// <summary>Minimal RFC 4180 CSV: quoted fields, doubled quotes, and line breaks inside quotes.</summary>
public static class Csv
{
    private static readonly char[] NeedsQuoting = [',', '"', '\r', '\n'];
    private static readonly char[] FormulaStarts = ['=', '+', '-', '@', '\t', '\r'];

    public static string Write(IReadOnlyList<string> header, IEnumerable<IReadOnlyList<string?>> rows)
    {
        ArgumentNullException.ThrowIfNull(header);
        ArgumentNullException.ThrowIfNull(rows);

        var builder = new StringBuilder();
        AppendLine(builder, header);
        foreach (var row in rows)
        {
            AppendLine(builder, row);
        }

        return builder.ToString();
    }

    /// <summary>
    /// Spreadsheet apps run cells starting with = + - @ as formulas ("CSV injection").
    /// Such values are written with a leading apostrophe, which <see cref="Unprotect"/> removes.
    /// </summary>
    public static string Protect(string value) =>
        value.Length > 0 && FormulaStarts.Contains(value[0]) ? "'" + value : value;

    public static string Unprotect(string value) =>
        value.Length > 1 && value[0] == '\'' && FormulaStarts.Contains(value[1]) ? value[1..] : value;

    /// <summary>Reads every record; the first one is the header. Blank lines are skipped.</summary>
    public static (IReadOnlyList<string> Header, IReadOnlyList<CsvRow> Rows) Read(TextReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);

        var records = new List<CsvRow>();
        var cells = new List<string>();
        var cell = new StringBuilder();
        var inQuotes = false;
        var line = 1;
        var recordLine = 1;

        void EndCell()
        {
            cells.Add(cell.ToString());
            cell.Clear();
        }

        void EndRecord()
        {
            EndCell();
            if (cells.Count > 1 || cells[0].Length > 0)
            {
                records.Add(new CsvRow(recordLine, cells.ToArray()));
            }

            cells.Clear();
        }

        int c;
        while ((c = reader.Read()) != -1)
        {
            var ch = (char)c;
            if (inQuotes)
            {
                if (ch == '"')
                {
                    if (reader.Peek() == '"')
                    {
                        reader.Read();
                        cell.Append('"');
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    if (ch == '\n')
                    {
                        line++;
                    }

                    cell.Append(ch);
                }

                continue;
            }

            switch (ch)
            {
                case '"' when cell.Length == 0:
                    inQuotes = true;
                    break;
                case ',':
                    EndCell();
                    break;
                case '\r':
                    break; // CRLF: the \n ends the record
                case '\n':
                    EndRecord();
                    line++;
                    recordLine = line;
                    break;
                default:
                    cell.Append(ch);
                    break;
            }
        }

        if (inQuotes)
        {
            throw new FormatException($"A quoted value starting on line {recordLine} is never closed.");
        }

        if (cell.Length > 0 || cells.Count > 0)
        {
            EndRecord();
        }

        return records.Count == 0
            ? ([], [])
            : (records[0].Cells, records.Skip(1).ToList());
    }

    private static void AppendLine(StringBuilder builder, IReadOnlyList<string?> cells)
    {
        for (var i = 0; i < cells.Count; i++)
        {
            if (i > 0)
            {
                builder.Append(',');
            }

            var value = cells[i] ?? string.Empty;
            if (value.IndexOfAny(NeedsQuoting) >= 0)
            {
                builder.Append('"').Append(value.Replace("\"", "\"\"", StringComparison.Ordinal)).Append('"');
            }
            else
            {
                builder.Append(value);
            }
        }

        builder.Append("\r\n");
    }
}
