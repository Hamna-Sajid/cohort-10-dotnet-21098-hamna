using TaskManager.Application.Tasks.Transfer;

namespace TaskManager.Tests.Application.Transfer;

public sealed class CsvTests
{
    private static (IReadOnlyList<string> Header, IReadOnlyList<CsvRow> Rows) Read(string text) => Csv.Read(new StringReader(text));

    [Fact]
    public void Quotes_only_values_that_need_it()
    {
        var csv = Csv.Write(["A", "B", "C"], [["plain", "with, comma", "say \"hi\""], ["line\nbreak", null, ""]]);

        Assert.Equal("A,B,C\r\nplain,\"with, comma\",\"say \"\"hi\"\"\"\r\n\"line\nbreak\",,\r\n", csv);
    }

    [Fact]
    public void Reads_back_what_it_writes()
    {
        string?[][] rows = [["a,b", "\"quoted\"", "multi\r\nline"], ["", "x", "y"]];

        var (header, read) = Read(Csv.Write(["One", "Two", "Three"], rows));

        Assert.Equal(["One", "Two", "Three"], header);
        Assert.Equal(["a,b", "\"quoted\"", "multi\r\nline"], read[0].Cells);
        Assert.Equal(["", "x", "y"], read[1].Cells);
    }

    [Fact]
    public void Line_numbers_match_a_spreadsheet_even_after_multi_line_cells()
    {
        var (_, rows) = Read("Title,Notes\nfirst,\"two\nlines\"\n\nsecond,x\n");

        Assert.Equal([2, 5], rows.Select(r => r.Line));
    }

    [Fact]
    public void Handles_lf_and_crlf_and_a_missing_final_newline()
    {
        var (_, rows) = Read("Title\r\none\r\ntwo\nthree");

        Assert.Equal(["one", "two", "three"], rows.Select(r => r.Cells[0]));
    }

    [Fact]
    public void An_unclosed_quote_is_a_format_error()
    {
        var error = Assert.Throws<FormatException>(() => Read("Title\n\"never closed\nmore"));

        Assert.Contains("line 2", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_empty_file_has_no_header_or_rows()
    {
        var (header, rows) = Read("");

        Assert.Empty(header);
        Assert.Empty(rows);
    }

    [Theory]
    [InlineData("=SUM(A1:A9)")]
    [InlineData("+1")]
    [InlineData("-cmd")]
    [InlineData("@import")]
    public void Formula_like_values_are_neutralised_and_restored(string value)
    {
        var safe = Csv.Protect(value);

        Assert.Equal("'" + value, safe);
        Assert.Equal(value, Csv.Unprotect(safe));
    }

    [Theory]
    [InlineData("Normal title")]
    [InlineData("'quoted on purpose")]
    [InlineData("")]
    public void Ordinary_values_are_left_alone(string value)
    {
        Assert.Equal(value, Csv.Protect(value));
        Assert.Equal(value, Csv.Unprotect(value));
    }

    [Theory]
    [InlineData("'=x")]
    [InlineData("''+1")]
    [InlineData("'-")]
    public void Literal_apostrophes_before_a_formula_survive_a_round_trip(string value)
    {
        var safe = Csv.Protect(value);

        Assert.Equal("'" + value, safe);
        Assert.Equal(value, Csv.Unprotect(safe));
        Assert.NotEqual(Csv.Protect(value[1..]), safe); // '=x and =x no longer encode the same
    }

    [Fact]
    public void A_quoted_empty_record_is_a_row_but_a_blank_line_is_not()
    {
        var (_, rows) = Read("Title\n\"\"\n\nValid\n\"\"");

        Assert.Equal([2, 4, 5], rows.Select(r => r.Line));
        Assert.Equal([""], rows[0].Cells);
        Assert.Equal([""], rows[2].Cells);
    }
}
