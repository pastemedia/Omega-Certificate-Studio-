namespace Studio;

static class VectorArt
{
    public static void Draw(PressPdf doc, PressPdf.Canvas page, Design design, int row, PressOptions options)
    {
        design.DrawPress(page, row, options.Bleed, value =>
        {
            var c = ((SolidColorBrush)Render.Ink(value)).Color;
            if (c.A != 255) throw new InvalidDataException("Choose opaque colours for vector text and shapes.");
            return (c.R, c.G, c.B);
        }, (layer, text) => Text(doc, page, layer, text), (layer, key) =>
        {
            var src = Render.Picture(design.Assets[key]);
            bool cover = layer.Kind == "Image" && options.Bleed > 0 && layer.X == -options.Bleed && layer.Y == -options.Bleed;
            double factor = cover ? Math.Max(layer.W / src.PixelWidth, layer.H / src.PixelHeight) : Math.Min(layer.W / src.PixelWidth, layer.H / src.PixelHeight);
            double w = src.PixelWidth * factor, h = src.PixelHeight * factor;
            double ratio = Math.Min(1, factor * options.Dpi / 25.4);
            int pw = Math.Max(1, (int)Math.Ceiling(ratio * src.PixelWidth)), ph = Math.Max(1, (int)Math.Ceiling(ratio * src.PixelHeight));
            page.Rect(0, 0, layer.W, layer.H, "W n");
            page.Image($"{key}/{pw}/{ph}", () => Pixels(src, pw, ph), (layer.W - w) / 2, (layer.H - h) / 2, w, h);
        });
    }
    static (int, int, byte[], byte[]?) Pixels(BitmapSource source, int w, int h)
    {
        if (w * (long)h > 100_000_000) throw new InvalidDataException("Picture exceeds 100 megapixels.");
        if (w != source.PixelWidth || h != source.PixelHeight)
            source = new TransformedBitmap(source, new ScaleTransform((double)w / source.PixelWidth, (double)h / source.PixelHeight));
        w = source.PixelWidth; h = source.PixelHeight;
        var bitmap = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        var pixels = new byte[w * h * 4]; bitmap.CopyPixels(pixels, w * 4, 0);
        var rgb = new byte[w * h * 3]; byte[]? alpha = null;
        for (int i = 0; i < w * h; i++)
        {
            rgb[3 * i] = pixels[4 * i + 2]; rgb[3 * i + 1] = pixels[4 * i + 1]; rgb[3 * i + 2] = pixels[4 * i];
            if (pixels[4 * i + 3] != 255 && alpha == null) { alpha = new byte[w * h]; Array.Fill(alpha, (byte)255); }
            if (alpha != null) alpha[i] = pixels[4 * i + 3];
        }
        return (w, h, rgb, alpha);
    }
    static byte[] ReadFont(GlyphTypeface face)
    {
        using var input = face.GetFontStream(); using var target = new MemoryStream();
        input.CopyTo(target); return target.ToArray();
    }
    static void Text(PressPdf doc, PressPdf.Canvas page, Layer l, string value)
    {
        var ft = Render.Text(value, l.Font, l.Size * 96 / 72, Brushes.Black, l.Bold, l.Italic);
        var ratio = Math.Min(1, Math.Min(l.W * Render.U / Math.Max(.001, ft.WidthIncludingTrailingWhitespace), l.H * Render.U / ft.Height));
        double s = (l.Fit ? ratio : 1) / Render.U;
        double extra = l.W - ft.WidthIncludingTrailingWhitespace * s;
        page.Move(l.Align == "Left" ? 0 : l.Align == "Right" ? extra : extra / 2, (l.H - ft.Height * s) / 2);
        page.Transform(s, 0, 0, s, 0, 0);
        var visual = new DrawingGroup(); using (var g = visual.Open()) g.DrawText(ft, new Point());
        int drawn = 0;
        void Visit(Drawing drawing)
        {
            if (drawing is DrawingGroup group)
            {
                page.Push();
                if (group.Transform != null)
                {
                    var t = group.Transform.Value; page.Transform(t.M11, t.M12, t.M21, t.M22, t.OffsetX, t.OffsetY);
                }
                foreach (var child in group.Children) Visit(child);
                page.Pop(); return;
            }
            if (drawing is not GlyphRunDrawing gr) throw new InvalidDataException("Unsupported text drawing. Choose a TrueType typeface.");
            var run = gr.GlyphRun; var face = run.GlyphTypeface;
            PressFont font;
            try { font = doc.Font(face.FontUri.ToString(), () => ReadFont(face)); }
            catch (Exception ex) { throw new InvalidDataException($"Cannot embed {l.Font}. {ex.Message}", ex); }
            var clusters = new string[run.GlyphIndices.Count];
            if (run.Characters is { Count: > 0 } chars)
            {
                for (int i = 0; i < chars.Count; i++)
                {
                    int glyph = run.ClusterMap is { Count: > 0 } ? run.ClusterMap[i] : i;
                    if (glyph < clusters.Length) clusters[glyph] += chars[i];
                }
            }
            else
            {
                var wanted = run.GlyphIndices.ToHashSet();
                var reverse = face.CharacterToGlyphMap.Where(x => wanted.Contains(x.Value)).GroupBy(x => x.Value).ToDictionary(x => x.Key, x => char.ConvertFromUtf32(x.First().Key));
                for (int i = 0; i < clusters.Length; i++)
                    clusters[i] = reverse.TryGetValue(run.GlyphIndices[i], out var letter) ? letter : throw new InvalidDataException("No Unicode mapping for this glyph. Choose a different TrueType font.");
            }
            bool rtl = (run.BidiLevel & 1) != 0, bold = face.StyleSimulations.HasFlag(StyleSimulations.BoldSimulation);
            if (bold) page.LineWidth(run.FontRenderingEmSize * .025);
            double x = run.BaselineOrigin.X;
            for (int i = 0; i < run.GlyphIndices.Count; i++)
            {
                var offset = run.GlyphOffsets is { Count: > 0 } ? run.GlyphOffsets[i] : new Point();
                double advance = run.AdvanceWidths[i];
                if (rtl) x -= advance;
                page.Glyph(font, run.GlyphIndices[i], clusters[i] ?? "", run.FontRenderingEmSize,
                    x + (rtl ? -offset.X : offset.X), run.BaselineOrigin.Y - offset.Y, bold, face.StyleSimulations.HasFlag(StyleSimulations.ItalicSimulation));
                if (!rtl) x += advance;
                drawn++;
            }
        }
        Visit(visual);
        if (drawn == 0 && !string.IsNullOrWhiteSpace(value)) throw new InvalidDataException("No glyphs in text layer.");
    }
}
