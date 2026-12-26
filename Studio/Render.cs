global using System.IO;
global using System.Windows;
global using System.Windows.Controls;
global using System.Windows.Media;
global using System.Windows.Media.Imaging;
global using System.Windows.Input;
global using System.Globalization;
global using Microsoft.Win32;
using System.Runtime.CompilerServices;

static class Render
{
    public const double U = 96 / 25.4;
    static readonly ConditionalWeakTable<byte[], BitmapSource> cache = new();
    public static BitmapSource Bitmap(byte[] data)
    {
        using var s = new MemoryStream(data);
        var b = new BitmapImage();
        b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.StreamSource = s; b.EndInit(); b.Freeze(); return b;
    }
    public static Brush Ink(string color) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
    public static FormattedText Text(string text, string font, double size, Brush brush, bool bold = false, bool italic = false) =>
    new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily(font), italic ? FontStyles.Italic : FontStyles.Normal, bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal), size, brush, 1);
    public static DrawingGroup Draw(Design d, int row, bool fields, HashSet<string> errors, double bleed = 0)
    {
        var group = new DrawingGroup();
        using var g = group.Open();
        var page = new Rect(-bleed * U, -bleed * U, (d.Width + 2 * bleed) * U, (d.Height + 2 * bleed) * U);
        g.PushClip(new RectangleGeometry(page)); g.DrawRectangle(Brushes.White, null, page);
        foreach (var original in d.Layers)
        {
            var l = d.BleedLayer(original, bleed);
            if (fields && l.Fixed) continue;
            double w = l.W * U, h = l.H * U;
            var box = new Rect(0, 0, w, h);
            g.PushTransform(new TranslateTransform(l.X * U, l.Y * U)); g.PushTransform(new RotateTransform(l.Angle, w / 2, h / 2));
            var color = Ink(l.Color);
            switch (l.Kind)
            {
                case "Rectangle": g.DrawRectangle(color, null, box); break;
                case "Border": g.DrawRectangle(null, new Pen(color, 0.6 * U), box); break;
                case "Ellipse": g.DrawEllipse(color, null, new Point(w / 2, h / 2), w / 2, h / 2); break;
                case "Text":
                    var value = d.Resolve(l.Value, row, errors);
                    var ft = Text(value, l.Font, l.Size * 96 / 72, color, l.Bold, l.Italic);
                    var ratio = Math.Min(1, Math.Min(w / Math.Max(.001, ft.WidthIncludingTrailingWhitespace), h / ft.Height));
                    if (ratio < .999 && (!l.Fit || l.Size * ratio < 6)) errors.Add("Overflow or tiny text in " + l.Value);
                    var scale = l.Fit ? ratio : 1;
                    var extra = w - ft.WidthIncludingTrailingWhitespace * scale;
                    g.PushClip(new RectangleGeometry(box));
                    g.PushTransform(new TranslateTransform(l.Align == "Left" ? 0 : l.Align == "Right" ? extra : extra / 2, (h - ft.Height * scale) / 2));
                    g.PushTransform(new ScaleTransform(scale, scale)); g.DrawText(ft, new Point()); g.Pop(); g.Pop(); g.Pop(); break;
                case "Photo":
                case "Image":
                case "QR":
                    BitmapSource img;
                    try { img = l.Kind == "QR" ? Bitmap(Design.Code(d.Resolve(l.Value, row, errors))) : Picture(d.Assets[l.Kind == "Photo" ? d.PhotoKey(l, row) : l.Value]); }
                    catch (InvalidDataException ex) when (l.Kind == "Photo")
                    {
                        errors.Add(ex.Message);
                        g.DrawRectangle(null, new Pen(Brushes.Firebrick, 1), box);
                        g.DrawLine(new Pen(Brushes.Firebrick, 1), box.TopLeft, box.BottomRight);
                        break;
                    }
                    bool cover = l.Kind == "Image" && bleed > 0 && d.IsBackground(original);
                    double fit = cover ? Math.Max(w / img.PixelWidth, h / img.PixelHeight) : Math.Min(w / img.PixelWidth, h / img.PixelHeight), iw = img.PixelWidth * fit, ih = img.PixelHeight * fit;
                    g.PushClip(new RectangleGeometry(box)); g.DrawImage(img, new Rect((w - iw) / 2, (h - ih) / 2, iw, ih)); g.Pop(); break;
            }
            g.Pop(); g.Pop();
        }
        g.Pop(); return group;
    }
    public static BitmapSource Picture(byte[] data) => cache.GetValue(data, Bitmap);
    public static byte[] Encode(Design d, DrawingGroup drawing, bool png, int dpi = 300)
    {
        if (dpi is not (300 or 600) || d.Width * d.Height * dpi * dpi / (25.4 * 25.4) > 100_000_000)
            throw new InvalidOperationException("Image exceeds 100 megapixels. Use 300 dpi or vector output.");
        var visual = new DrawingVisual(); using (var g = visual.RenderOpen()) g.DrawDrawing(drawing);
        var target = new RenderTargetBitmap((int)Math.Ceiling(d.Width * dpi / 25.4), (int)Math.Ceiling(d.Height * dpi / 25.4), dpi, dpi, PixelFormats.Pbgra32);
        target.Render(visual);
        BitmapEncoder enc = png ? new PngBitmapEncoder() : new JpegBitmapEncoder { QualityLevel = 96 };
        enc.Frames.Add(BitmapFrame.Create(target)); using var s = new MemoryStream(); enc.Save(s); return s.ToArray();
    }
}
