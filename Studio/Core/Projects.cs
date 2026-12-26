using System.IO.Compression;
using System.Text.Json;
using System.Text;
using ClosedXML.Excel;
using Microsoft.VisualBasic.FileIO;

public partial class Design
{
    public bool Preprinted { get; set; }
    public string Sheet { get; set; } = "";
    public HashSet<int> Hidden { get; set; } = [];
    public HashSet<int> Excluded { get; set; } = [];
    public List<int> SourceLines { get; set; } = [];
    public List<string> AssetKeys { get; set; } = [];
    public int[] SelectedRows() => Enumerable.Range(0, Math.Max(1, Rows.Count)).Where(i => !Excluded.Contains(i)).ToArray();

    // Imported rows and image bytes are immutable. Imports replace the entire collection.
    public Design Snapshot() => new()
    {
        Width = Width,
        Height = Height,
        Prefix = Prefix,
        Start = Start,
        Rows = Rows,
        Assets = new(Assets),
        PhotoKeys = new(PhotoKeys),
        Layers = Layers.Select(x => x.Copy()).ToList(),
        Preprinted = Preprinted,
        Sheet = Sheet,
        Hidden = Hidden,
        Excluded = new(Excluded),
        SourceLines = SourceLines
    };
    public Design Template(bool keepArtwork)
    {
        var d = Snapshot();
        d.PhotoKeys.Clear(); d.Rows = []; d.SourceLines = []; d.Sheet = ""; d.Hidden = []; d.Excluded = [];
        if (!keepArtwork) { d.Layers.RemoveAll(l => l.Kind == "Image"); d.Assets.Clear(); }
        return d;
    }

    public string Resolve(string text, int i, ISet<string> missing)
    {
        var result = new StringBuilder();
        for (int j = 0; j < text.Length;)
        {
            if (text[j] == '\\' && j + 1 < text.Length && text[j + 1] is '{' or '}')
            {
                result.Append(text[j + 1]); j += 2; continue;
            }
            if (text[j] != '{')
            {
                if (text[j] == '}') missing.Add("Unexpected }");
                result.Append(text[j++]); continue;
            }
            int end = text.IndexOf("}}", j + 1, StringComparison.Ordinal);
            if (j + 1 >= text.Length || text[j + 1] != '{' || end < 0)
            {
                missing.Add("Incomplete field"); result.Append(text.AsSpan(j)); break;
            }
            string key = text[(j + 2)..end].Trim();
            if (key.Length == 0 || key.Contains('{') || key.Contains('}'))
            {
                missing.Add("Malformed field"); result.Append(text[j..(end + 2)]);
            }
            else if (key == "Serial") result.Append(Serial(i));
            else if (i >= 0 && i < Rows.Count && Rows[i].TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value)) result.Append(value);
            else { missing.Add("Missing " + key); result.Append(text[j..(end + 2)]); }
            j = end + 2;
        }
        return result.ToString();
    }

    const long ExpandedLimit = 512L * 1024 * 1024;
    public void Save(string path, bool backup = true, CancellationToken stop = default)
    {
        var temp = path + "." + Guid.NewGuid() + ".tmp";
        try
        {
            var copy = Snapshot();
            copy.AssetKeys = Layers.Where(l => l.Kind == "Image").Select(l => l.Value).Distinct().ToList();
            var usedNames = Layers.Where(l => l.Kind == "Photo").SelectMany(l => Rows.Select(r => l.Value + "\0" + r.GetValueOrDefault(l.Value, "").Trim().ToUpperInvariant())).ToHashSet();
            copy.PhotoKeys = PhotoKeys.Where(p => usedNames.Contains(p.Key)).ToDictionary();
            copy.AssetKeys.AddRange(copy.PhotoKeys.Values.Except(copy.AssetKeys).ToArray());
            copy.Assets.Clear();
            if (copy.AssetKeys.Sum(k => Assets[k].LongLength) > ExpandedLimit)
                throw new InvalidDataException("Artwork exceeds 512 MiB. Reduce image sizes.");
            using (var file = File.Create(temp))
            {
                using (var zip = new ZipArchive(file, ZipArchiveMode.Create, true))
                {
                    using (var stream = zip.CreateEntry("design.json").Open()) JsonSerializer.Serialize(stream, copy);
                    for (int i = 0; i < copy.AssetKeys.Count; i++)
                    {
                        stop.ThrowIfCancellationRequested();
                        using var stream = zip.CreateEntry($"images/{i}", CompressionLevel.Fastest).Open();
                        stream.Write(Assets[copy.AssetKeys[i]]);
                    }
                }
                file.Flush(true);
            }
            // Exercise the reader and verify the artwork before touching the old revision.
            var verified = Load(temp);
            foreach (var key in copy.AssetKeys)
                if (!verified.Assets[key].AsSpan().SequenceEqual(Assets[key])) throw new InvalidDataException("Image verification failed.");
            stop.ThrowIfCancellationRequested();
            if (File.Exists(path)) File.Replace(temp, path, backup ? path + ".bak" : null);
            else File.Move(temp, path);
        }
        finally { File.Delete(temp); }
    }
    public static Design Load(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        var entry = zip.GetEntry("design.json") ?? throw new InvalidDataException("Project manifest missing.");
        if (zip.Entries.Sum(e => e.Length) > ExpandedLimit) throw new InvalidDataException("Project exceeds 512 MiB expanded. Reduce the image sizes or open a backup.");
        Design d;
        using (var stream = entry.Open()) d = JsonSerializer.Deserialize<Design>(stream) ?? throw new InvalidDataException();
        for (int i = 0; i < d.AssetKeys.Count; i++)
        {
            var asset = zip.GetEntry($"images/{i}") ?? throw new InvalidDataException("Missing artwork.");
            using var data = asset.Open();
            byte[] bytes = new byte[(int)asset.Length]; data.ReadExactly(bytes);
            d.Assets.Add(d.AssetKeys[i], bytes);
        }
        d.AssetKeys.Clear();
        if (d.PhotoKeys.Values.Any(key => !d.Assets.ContainsKey(key))) throw new InvalidDataException("Missing project photos.");
        if (d.Width is < 25 or > 600 || d.Height is < 25 or > 600 || d.Start < 0 ||
           d.Layers.Any(l => l.W <= 0 || l.H <= 0 || l.W > 1200 || l.H > 1200 || l.Size <= 0 || l.Size > 500 ||
           l.Kind == "Image" && !d.Assets.ContainsKey(l.Value))) throw new InvalidDataException("Invalid page or layer.");
        return d;
    }

    public static List<Dictionary<string, string>> ReadRows(string path)
    {
        var roster = Import(path); return roster.SelectedRows().Select(i => roster.Rows[i]).ToList();
    }
    public static Design Import(string path, CancellationToken stop = default)
    {
        stop.ThrowIfCancellationRequested();
        var d = new Design();
        string[]? keys = null;
        void Row(string[] cells, int number, bool hidden)
        {
            stop.ThrowIfCancellationRequested();
            if (cells.All(string.IsNullOrWhiteSpace)) return;
            if (keys == null)
            {
                keys = cells.Select(k => k.Trim()).ToArray();
                if (keys.Any(k => k == "" || k == "Serial" || k.Contains('{') || k.Contains('}')) || keys.Distinct().Count() != keys.Length)
                    throw new InvalidDataException("Use unique nonempty headers without braces. Serial is reserved.");
                if (keys.Length == 1 && keys[0].Contains(';')) throw new InvalidDataException("Save as comma-separated CSV.");
                return;
            }
            if (cells.Length > keys.Length) throw new InvalidDataException($"Extra values at row {number}.");
            if (hidden) { d.Hidden.Add(d.Rows.Count); d.Excluded.Add(d.Rows.Count); }
            d.SourceLines.Add(number);
            d.Rows.Add(keys.Select((k, i) => (k, v: cells.ElementAtOrDefault(i) ?? "")).ToDictionary(p => p.k, p => p.v));
        }
        if (Path.GetExtension(path).Equals(".csv", StringComparison.OrdinalIgnoreCase))
        {
            d.Sheet = "CSV"; using var reader = new TextFieldParser(path); reader.SetDelimiters(",");
            while (!reader.EndOfData) { var n = (int)reader.LineNumber; Row(reader.ReadFields()!, n, false); }
        }
        else
        {
            using var book = new XLWorkbook(path); var sheet = book.Worksheet(1); d.Sheet = sheet.Name;
            int n = sheet.LastColumnUsed()?.ColumnNumber() ?? 0;
            foreach (var row in sheet.RowsUsed())
                Row(Enumerable.Range(1, n).Select(i => row.Cell(i).GetFormattedString()).ToArray(), row.RowNumber(), row.IsHidden);
        }
        if (d.Rows.Count == 0) throw new InvalidDataException("Include headers and at least one nonempty recipient.");
        return d;
    }
    public void ReplaceRoster(Design roster)
    {
        PhotoKeys.Clear(); Rows = roster.Rows; Hidden = roster.Hidden; Sheet = roster.Sheet;
        SourceLines = roster.SourceLines; Excluded = new(roster.Excluded);
    }
}
