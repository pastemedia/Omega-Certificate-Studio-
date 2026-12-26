public enum PressStandard { Vector, Cmyk, X1a, X4 }
public record PressOptions(double StockW = 0, double StockH = 0, double Bleed = 3, double Margin = 0, double Gap = 0,
    bool Crops = true, bool Registration = true, bool Rotate = true, bool CutStack = false, int Dpi = 300)
{
    public SheetPlan Plan(double w, double h)
    {
        if (new[] { StockW, StockH, Bleed, Margin, Gap, w, h }.Any(n => !double.IsFinite(n) || n < 0 || n > 1500) ||
           w < 1 || h < 1 || Bleed > 25 || Dpi is not (300 or 600) || (StockW == 0) != (StockH == 0))
            throw new ArgumentException("Check sheet dimensions, bleed and resolution.");
        double edge = Bleed + (Crops ? 5 : 0);
        double outer = Margin + (Registration ? 7 : 0);
        double sw = StockW == 0 ? w + 2 * (outer + edge) : StockW, sh = StockH == 0 ? h + 2 * (outer + edge) : StockH;
        SheetPlan Layout(bool rotated)
        {
            double tw = rotated ? h : w, th = rotated ? w : h;
            double pitchX = tw + edge * 2 + Gap, pitchY = th + edge * 2 + Gap;
            int cols = Math.Max(0, (int)Math.Floor((sw - 2 * outer + Gap + 1e-7) / pitchX));
            int rows = Math.Max(0, (int)Math.Floor((sh - 2 * outer + Gap + 1e-7) / pitchY));
            return new(this, sw, sh, tw, th, cols, rows, rotated, pitchX, pitchY,
                (sw - (cols - 1) * pitchX - tw) / 2, (sh - (rows - 1) * pitchY - th) / 2);
        }
        var normal = Layout(false); var turned = Layout(true);
        var best = Rotate && turned.Capacity > normal.Capacity ? turned : normal;
        if (best.Capacity == 0) throw new ArgumentException("Sheet too small at actual size. Increase stock size or reduce margins and marks.");
        return best;
    }
}
public record Slot(int Row, double X, double Y);
public record Mark(double X, double Y, double EndX, double EndY);
public record SheetPlan(PressOptions Options, double Width, double Height, double TrimW, double TrimH,
    int Columns, int Rows, bool Rotated, double StepX, double StepY, double Left, double Top)
{
    public int Capacity => Columns * Rows;
    public int SheetCount(int count) => (count + Capacity - 1) / Capacity;
    public double Utilisation(int count) => count * TrimW * TrimH / (SheetCount(count) * Width * Height);
    public IEnumerable<Slot> Slots(int[] records, int page)
    {
        int pages = SheetCount(records.Length);
        if (page < 0 || page >= pages) throw new ArgumentOutOfRangeException(nameof(page));
        for (int i = 0; i < Capacity; i++)
        {
            int pos = Options.CutStack ? i * pages + page : page * Capacity + i;
            if (pos >= records.Length) yield break;
            yield return new(records[pos], Left + i % Columns * StepX, Top + i / Columns * StepY);
        }
    }
    public IEnumerable<Mark> Marks(Slot[] slots)
    {
        double b = Options.Bleed;
        if (Options.Crops) foreach (var s in slots)
                foreach (int u in new[] { -1, 1 }) foreach (int v in new[] { -1, 1 })
                    {
                        double x = s.X + (u > 0 ? TrimW : 0), y = s.Y + (v > 0 ? TrimH : 0);
                        yield return new(x + u * (b + 1), y, x + u * (b + 4.5), y);
                        yield return new(x, y + v * (b + 1), x, y + v * (b + 4.5));
                    }
        if (Options.Registration)
        {
            double offset = Options.Margin + 3.5;
            foreach (var (x, y) in new[] { (offset, Height / 2), (Width - offset, Height / 2), (Width / 2, offset), (Width / 2, Height - offset) })
            {
                yield return new(x - 2.7, y, x + 2.7, y);
                yield return new(x, y - 2.7, x, y + 2.7);
                for (int j = 0; j < 32; j++)
                {
                    double a = Math.PI * j / 16, c = Math.PI * (j + 1) / 16;
                    yield return new(x + 1.6 * Math.Cos(a), y + 1.6 * Math.Sin(a), x + 1.6 * Math.Cos(c), y + 1.6 * Math.Sin(c));
                }
            }
        }
    }
}

public partial class Design
{
    // Only explicitly selected local files are embedded. Project strings never trigger file reads.
    public Dictionary<string, string> PhotoKeys { get; set; } = new();
    public static string PhotoName(string value)
    {
        string file = value.Trim();
        if (file.Length == 0 || file.Contains('/') || file.Contains('\\') || file.Contains(':') || file is "." or "..")
            throw new InvalidDataException("Photo cells must contain a file name only.");
        return file.ToUpperInvariant();
    }
    static string PhotoBinding(string column, string file) => column + "\0" + PhotoName(file);
    public string PhotoKey(Layer layer, int row)
    {
        if (row >= Rows.Count || !Rows[row].TryGetValue(layer.Value, out var name) || string.IsNullOrWhiteSpace(name))
            throw new InvalidDataException($"Missing photo column or value: {layer.Value}");
        if (!PhotoKeys.TryGetValue(PhotoBinding(layer.Value, name), out var key) || !Assets.ContainsKey(key))
            throw new InvalidDataException($"Photo missing: {name}. Link the photo folder again.");
        return key;
    }
    public void LinkPhotos(string column, string folder, Action<byte[]> validate, CancellationToken stop)
    {
        if (Rows.Count == 0 || !Rows[0].ContainsKey(column)) throw new InvalidDataException("Select an imported photo column.");
        var next = new Dictionary<string, string>(PhotoKeys);
        var additions = new Dictionary<string, byte[]>();

        long total = 0;
        foreach (var file in Rows.Select(r => r.GetValueOrDefault(column, "")).Where(n => !string.IsNullOrWhiteSpace(n)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            stop.ThrowIfCancellationRequested();
            string key = PhotoBinding(column, file), path = Path.Combine(folder, file.Trim());
            next.Remove(key);
            if (Path.GetExtension(key) is not (".JPG" or ".JPEG" or ".PNG" or ".BMP" or ".TIF" or ".TIFF") ||
               !File.Exists(path) || (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) { continue; }
            total += new FileInfo(path).Length;
            if (total > ExpandedLimit) throw new InvalidDataException("Photo set exceeds 512 MiB. Reduce resolution or split the job.");
            var data = File.ReadAllBytes(path); validate(data);
            string id = Guid.NewGuid().ToString("N"); next[key] = id; additions.Add(id, data);
        }
        stop.ThrowIfCancellationRequested();
        if (additions.Count == 0) throw new InvalidDataException("No matching pictures in the chosen folder. Check filenames and extensions.");
        PhotoKeys = next; foreach (var pair in additions) Assets.Add(pair.Key, pair.Value);
    }
}
