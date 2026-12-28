using Dokoon.BuildingBlocks.Application.Exports;

namespace Dokoon.BuildingBlocks.Application.Tests;

public sealed class SpreadsheetCellsTests
{
    [Theory]
    [InlineData("=1+1")]
    [InlineData("+1")]
    [InlineData("-1")]
    [InlineData("@SUM(A1)")]
    [InlineData("\t=1")]
    [InlineData("\r=1")]
    [InlineData("\n=1")]
    public void Text_that_a_spreadsheet_could_run_is_quoted(string value)
        => SpreadsheetCells.Row(value).ShouldHaveSingleItem().ShouldBe("'" + value);

    [Fact]
    public void Plain_text_numbers_and_nulls_are_unchanged()
        => SpreadsheetCells.Row("Cafe = bar", "", null, -5_000L, 3).ShouldBe(["Cafe = bar", "", null, -5_000L, 3]);
}
