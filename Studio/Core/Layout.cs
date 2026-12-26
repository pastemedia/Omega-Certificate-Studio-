public partial class Design
{
    public static (double w, double h) Extent(Layer l)
    {
        double a = l.Angle * Math.PI / 180, c = Math.Abs(Math.Cos(a)), s = Math.Abs(Math.Sin(a));
        double b = l.Kind == "Border" ? .6 : 0;
        return (c * (l.W + b) + s * (l.H + b), s * (l.W + b) + c * (l.H + b));
    }
    public IEnumerable<string> CheckLayout(bool fields, double dx = 0, double dy = 0)
    {
        bool content = false;
        for (int i = 0; i < Layers.Count; i++)
        {
            var l = Layers[i]; if (fields && l.Fixed) continue;
            if (l.Kind is "Text" or "QR" && string.IsNullOrWhiteSpace(l.Value)) continue;
            var (w, h) = Extent(l);
            double x = l.X + dx + l.W / 2, y = l.Y + dy + l.H / 2;
            if (x + w / 2 <= 0 || y + h / 2 <= 0 || x - w / 2 >= Width || y - h / 2 >= Height)
                yield return $"Layer {i + 1} ({l.Kind}) is entirely outside the paper.";
            else
            {
                content = true;
                if (x - w / 2 < -.001 || y - h / 2 < -.001 || x + w / 2 > Width + .001 || y + h / 2 > Height + .001)
                    yield return $"Layer {i + 1} ({l.Kind}) crosses the paper edge.";
            }
        }
        if (!content) yield return "No printable layers. Check stationery mode.";
    }
    public void Arrange(int[] indices, int operation)
    {
        var items = indices.Distinct().Select(i => Layers[i]).ToList();
        if (items.Count == 0 || items.Any(l => l.Locked)) throw new InvalidOperationException("Select unlocked layers.");
        bool horizontal = operation < 3 || operation == 6;
        double Position(Layer l) => horizontal ? l.X + l.W / 2 : l.Y + l.H / 2;
        double Span(Layer l) => horizontal ? Extent(l).w : Extent(l).h;
        void Move(Layer l, double center) { if (horizontal) l.X = center - l.W / 2; else l.Y = center - l.H / 2; }
        double start = items.Count == 1 ? 0 : items.Min(l => Position(l) - Span(l) / 2);
        double end = items.Count == 1 ? (horizontal ? Width : Height) : items.Max(l => Position(l) + Span(l) / 2);
        if (operation >= 6)
        {
            if (items.Count < 3) throw new InvalidOperationException("Select at least three layers to distribute.");
            double gap = (end - start - items.Sum(Span)) / (items.Count - 1);
            if (gap < -.001) throw new InvalidOperationException("Move the outer layers farther apart first.");
            foreach (var item in items.OrderBy(Position).ToList())
            {
                Move(item, start + Span(item) / 2); start += Span(item) + gap;
            }
        }
        else foreach (var item in items) Move(item, (operation % 3) switch { 0 => start + Span(item) / 2, 1 => (start + end) / 2, _ => end - Span(item) / 2 });
    }
}
