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
    /// A value that already starts with apostrophes before a formula character (e.g. <c>'=x</c>)
    /// gets one more, so <see cref="Unprotect"/> always gives back exactly the original text.
    /// </summary>
    public static string Protect(string value) =>
        NeedsPrefix(value) ? "'" + value : value;

    public static string Unprotect(string value) =>
        value.Length > 1 && value[0] == '\'' && NeedsPrefix(value[1..]) ? value[1..] : value;

    /// <summary>True when the value, after any leading apostrophes, starts with a formula character.</summary>
    private static bool NeedsPrefix(string value)
    {
        var rest = value.TrimStart('\'');
        return rest.Length > 0 && FormulaStarts.Contains(rest[0]);
    }

    /// <summary>Reads every record; the first one is the header. Blank lines are skipped.</summary>
    public static (IReadOnlyList<string> Header, IReadOnlyList<CsvRow> Rows) Read(TextReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);

        var records = new CsvReader(reader).ReadAll();
        return records.Count == 0
            ? ([], [])
            : (records[0].Cells, records.Skip(1).ToList());
    }

    /// <summary>Character-by-character RFC 4180 state machine.</summary>
    private sealed class CsvReader(TextReader reader)
    {
        private readonly List<CsvRow> _records = [];
        private readonly List<string> _cells = [];
        private readonly StringBuilder _cell = new();
        private bool _inQuotes;
        private bool _recordHasQuotes;
        private int _line = 1;
        private int _recordLine = 1;

        public List<CsvRow> ReadAll()
        {
            int c;
            while ((c = reader.Read()) != -1)
            {
                if (_inQuotes)
                {
                    ReadQuoted((char)c);
                }
                else
                {
                    ReadPlain((char)c);
                }
            }

            if (_inQuotes)
            {
                throw new FormatException($"A quoted value starting on line {_recordLine} is never closed.");
            }

            if (_cell.Length > 0 || _cells.Count > 0 || _recordHasQuotes)
            {
                EndRecord();
            }

            return _records;
        }

        private void ReadQuoted(char ch)
        {
            if (ch != '"')
            {
                if (ch == '\n')
                {
                    _line++;
                }

                _cell.Append(ch);
            }
            else if (reader.Peek() == '"')
            {
                reader.Read(); // "" inside quotes is a literal quote
                _cell.Append('"');
            }
            else
            {
                _inQuotes = false;
            }
        }

        private void ReadPlain(char ch)
        {
            switch (ch)
            {
                case '"' when _cell.Length == 0:
                    _inQuotes = true;
                    _recordHasQuotes = true;
                    break;
                case ',':
                    EndCell();
                    break;
                case '\r':
                    break; // CRLF: the \n ends the record
                case '\n':
                    EndRecord();
                    _line++;
                    _recordLine = _line;
                    break;
                default:
                    _cell.Append(ch);
                    break;
            }
        }

        private void EndCell()
        {
            _cells.Add(_cell.ToString());
            _cell.Clear();
        }

        private void EndRecord()
        {
            EndCell();

            // Only truly blank lines are skipped; a quoted empty record ("") is a real row
            // and must reach validation (for example, to report its missing title).
            if (_cells.Count > 1 || _cells[0].Length > 0 || _recordHasQuotes)
            {
                _records.Add(new CsvRow(_recordLine, [.. _cells]));
            }

            _cells.Clear();
            _recordHasQuotes = false;
        }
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
