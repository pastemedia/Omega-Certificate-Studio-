using QRCoder;
public partial class Design
{
    public bool IsBackground(Layer l) => l.Kind is "Rectangle" or "Image" && l.Angle == 0 && l.X == 0 && l.Y == 0 && Math.Abs(l.W - Width) < .001 && Math.Abs(l.H - Height) < .001;
    public Layer BleedLayer(Layer l, double bleed)
    {
        if (bleed <= 0 || l.Angle != 0 || !(l.Kind == "Rectangle" || IsBackground(l))) return l;
        var a = l.Copy();
        if (Math.Abs(l.X) < .001) { a.X -= bleed; a.W += bleed; }
        if (Math.Abs(l.Y) < .001) { a.Y -= bleed; a.H += bleed; }
        if (Math.Abs(l.X + l.W - Width) < .001) a.W += bleed;
        if (Math.Abs(l.Y + l.H - Height) < .001) a.H += bleed;
        return a;
    }
    public void DrawPress(PressPdf.Canvas page, int row, double bleed,
        Func<string, (byte r, byte g, byte b)> colour, Action<Layer, string> text, Action<Layer, string> image)
    {
        var missing = new HashSet<string>();
        foreach (var l in Layers)
        {
            if (Preprinted && l.Fixed) continue;
            var a = BleedLayer(l, bleed);
            page.Push(); page.Move(a.X, a.Y); page.Rotate(a.Angle, a.W / 2, a.H / 2);
            if (a.Kind is not ("Image" or "Photo" or "QR"))
            {
                var c = colour(a.Color); page.Colour(c.r, c.g, c.b); page.Colour(c.r, c.g, c.b, true);
            }
            switch (a.Kind)
            {
                case "Text":
                    var value = Resolve(a.Value, row, missing);
                    if (value.Length != 0)
                    {
                        page.Rect(0, 0, a.W, a.H, "W n"); text(a, value);
                    }
                    break;
                case "Border": page.LineWidth(.6); page.Rect(0, 0, a.W, a.H, "S"); break;
                case "Rectangle": page.Rect(0, 0, a.W, a.H); break;
                case "Ellipse": page.Ellipse(a.W, a.H); break;
                case "Image": case "Photo": image(a, l.Kind == "Photo" ? PhotoKey(l, row) : l.Value); break;
                case "QR":
                    using (var code = QRCodeGenerator.GenerateQrCode(Resolve(a.Value, row, missing), QRCodeGenerator.ECCLevel.M))
                    {
                        var bits = code.ModuleMatrix;
                        double side = Math.Min(a.W, a.H), m = side / bits.Count;
                        page.Move((a.W - side) / 2, (a.H - side) / 2);
                        page.Colour(255, 255, 255); page.Rect(0, 0, side, side); page.Colour(0, 0, 0);
                        for (int y = 0; y < bits.Count; y++)
                            for (int x = 0; x < bits.Count; x++)
                            {
                                if (!bits[y][x]) continue;
                                int start = x;
                                while (x + 1 < bits.Count && bits[y][x + 1]) x++;
                                page.Module(start * m, y * m, (x - start + 1) * m, m);
                            }
                        page.FillModules();
                    }
                    break;
                default: throw new InvalidDataException("Unknown layer " + a.Kind);
            }
            page.Pop();
        }
        if (missing.Count > 0) throw new InvalidDataException(string.Join(", ", missing));
    }
}
