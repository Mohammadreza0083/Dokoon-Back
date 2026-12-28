namespace Dokoon.BuildingBlocks.Application.Exports;

/// <summary>Builds one row of an export table that is safe to open in a spreadsheet program.</summary>
public static class SpreadsheetCells
{
    /// <summary>
    /// Keeps numbers, dates and nulls as they are and puts an apostrophe before text that a spreadsheet
    /// program could otherwise run as a formula.
    /// </summary>
    public static object?[] Row(params object?[] cells)
    {
        ArgumentNullException.ThrowIfNull(cells);
        return Array.ConvertAll(cells, cell => cell is string { Length: > 0 } text
            && text[0] is '=' or '+' or '-' or '@' or '\t' or '\r' or '\n' ? "'" + text : cell);
    }
}
