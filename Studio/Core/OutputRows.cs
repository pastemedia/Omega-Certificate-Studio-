public partial class Design
{
    public static int[] ParseRows(string input, int count)
    {
        var rows = new List<int>();
        foreach (var part in input.Split(','))
        {
            var ends = part.Split('-');
            if (ends.Length > 2 || !int.TryParse(ends[0], out var start) || !int.TryParse(ends[^1], out var end) || start < 1 || end > count || end < start) throw new ArgumentException("Check recipient numbers and ranges.");
            rows.AddRange(Enumerable.Range(start - 1, end - start + 1));
        }
        return rows.Distinct().ToArray();
    }
    public int[] OutputRows(string range)
    {
        int[] rows = string.IsNullOrWhiteSpace(range) ? SelectedRows() : ParseRows(range, Math.Max(1, Rows.Count));
        if (rows.Length == 0 || rows.Any(Excluded.Contains))
            throw new ArgumentException("Some recipients are unchecked. Change the range or use Review recipients first.");
        return rows;
    }
}
