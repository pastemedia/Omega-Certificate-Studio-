using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Security;

// Streaming PDF writer for the restricted press drawing primitives.
// Pages use points in the file and a millimetre, top-left coordinate space in content.
public sealed class PressPdf : IDisposable
{
    readonly FileStream output;
    readonly List<long> offsets = [0];
    readonly Dictionary<string, PressFont> fonts = [];
    readonly Dictionary<string, int> images = [];
    readonly List<int> pages = [];
    readonly PressInk ink;
    readonly PressStandard standard;
    readonly SheetPlan plan;
    readonly int catalog, tree;
    bool Cmyk => standard != PressStandard.Vector;
    bool Legacy => standard == PressStandard.X1a;
    bool Exchange => Legacy || standard == PressStandard.X4;
    const double Pt = 72 / 25.4;
    static string Num(double x) => x.ToString("0.######", CultureInfo.InvariantCulture);
    static string Literal(string s) => "(" + s.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)").Replace("\r", " ").Replace("\n", " ") + ")";
    void Raw(string s) => output.Write(Encoding.Latin1.GetBytes(s));
    int Reserve() { offsets.Add(0); return offsets.Count - 1; }
    void Begin(int id) { offsets[id] = output.Position; Raw($"{id} 0 obj\n"); }
    internal void Set(int id, string s) { Begin(id); Raw(s + "\nendobj\n"); }
    internal int Obj(string s) { int id = Reserve(); Set(id, s); return id; }
    internal int Stream(string dict, byte[] bytes, bool compress = true)
    {
        int id = Reserve();
        if (compress)
        {
            using var buffer = new MemoryStream();
            using (var z = new ZLibStream(buffer, CompressionLevel.Fastest, true)) z.Write(bytes);
            bytes = buffer.ToArray(); dict += " /Filter /FlateDecode";
        }
        Begin(id); Raw($"<< {dict} /Length {bytes.Length} >>\nstream\n"); output.Write(bytes); Raw("\nendstream\nendobj\n"); return id;
    }
    public PressPdf(string path, SheetPlan layout, PressStandard mode, byte[]? profile)
    {
        plan = layout; standard = mode;
        if (Cmyk && profile == null) throw new InvalidDataException("Select the printer's CMYK profile.");
        ink = new PressInk(Cmyk ? profile : null, Legacy);
        try { output = new FileStream(path, FileMode.CreateNew, FileAccess.Write); }
        catch { ink.Dispose(); throw; }
        Raw("%PDF-" + (Legacy ? "1.3" : "1.6") + "\n%âãÏÓ\n"); catalog = Reserve(); tree = Reserve();
    }
    public void Dispose() { output.Dispose(); ink.Dispose(); }
    public PressFont Font(string key, Func<byte[]> load)
    {
        if (!fonts.TryGetValue(key, out var font)) fonts[key] = font = new PressFont(load(), Reserve());
        return font;
    }
    public sealed class Canvas(PressPdf doc)
    {
        internal readonly StringBuilder Commands = new();
        internal readonly HashSet<int> Pictures = [];
        internal readonly HashSet<PressFont> Fonts = [];
        void Cmd(string s) => Commands.AppendLine(s);
        public void Push() => Cmd("q");
        public void Pop() => Cmd("Q");
        public void Transform(double a, double b, double c, double d, double x, double y) => Cmd($"{Num(a)} {Num(b)} {Num(c)} {Num(d)} {Num(x)} {Num(y)} cm");
        public void Move(double x, double y) => Transform(1, 0, 0, 1, x, y);
        public void Rotate(double angle, double x, double y)
        {
            if (angle == 0) return;
            double a = angle * Math.PI / 180;
            Move(x, y); Transform(Math.Cos(a), Math.Sin(a), -Math.Sin(a), Math.Cos(a), 0, 0); Move(-x, -y);
        }
        public void Colour(byte r, byte g, byte b, bool stroke = false)
        {
            if (doc.Cmyk && r == 0 && g == 0 && b == 0) { Cmd(stroke ? "0 0 0 1 K" : "0 0 0 1 k"); return; }
            var values = doc.ink.Convert([r, g, b]);
            Cmd(string.Join(" ", values.Select(v => Num(v / 255d))) + (doc.Cmyk ? (stroke ? " K" : " k") : (stroke ? " RG" : " rg")));
        }
        public void Rect(double x, double y, double w, double h, string mode = "f")
        {
            if (mode is not ("f" or "S" or "W n")) throw new ArgumentException();
            Cmd($"{Num(x)} {Num(y)} {Num(w)} {Num(h)} re {mode}");
        }
        internal void Module(double x, double y, double w, double h) => Cmd($"{Num(x)} {Num(y)} {Num(w)} {Num(h)} re");
        internal void FillModules() => Cmd("f");
        public void LineWidth(double mm) => Cmd(Num(mm) + " w");
        public void Ellipse(double w, double h)
        {
            const double k = .552284749831;
            double a = w / 2, b = h / 2, u = a * k, v = b * k;
            Cmd($"{Num(w)} {Num(b)} m");
            void Curve(params double[] coords) => Cmd(string.Join(" ", coords.Select(Num)) + " c");
            Curve(w, b + v, a + u, h, a, h); Curve(a - u, h, 0, b + v, 0, b);
            Curve(0, b - v, a - u, 0, a, 0); Curve(a + u, 0, w, b - v, w, b); Cmd("h f");
        }
        public void Glyph(PressFont font, ushort glyph, string text, double size, double x, double y, bool bold = false, bool italic = false)
        {
            Fonts.Add(font);
            int id = font.Code(glyph, text);
            Cmd($"BT /{font.Key} {Num(size)} Tf {(bold ? "2" : "0")} Tr 1 0 {(italic ? "0.2" : "0")} -1 {Num(x)} {Num(y)} Tm <{id:X4}> Tj ET");
        }
        public void Image(string key, Func<(int width, int height, byte[] rgb, byte[]? alpha)> load, double x, double y, double w, double h)
        {
            if (!doc.images.TryGetValue(key, out int id))
            {
                var (width, height, rgb, alpha) = load();
                if (rgb.LongLength != 3L * width * height || width <= 0 || height <= 0) throw new InvalidDataException("Invalid image dimensions.");
                string attrs = $"/Type /XObject /Subtype /Image /Width {width} /Height {height} /BitsPerComponent 8";
                string mask = "";
                if (alpha != null)
                {
                    if (doc.Legacy) throw new InvalidDataException("PDF/X-1a requires opaque artwork. Flatten transparent pictures before import or use PDF/X-4.");
                    if (alpha.Length != width * height) throw new InvalidDataException("Invalid image mask.");
                    mask = $" /SMask {doc.Stream(attrs + " /ColorSpace /DeviceGray", alpha)} 0 R";
                }
                doc.images[key] = id = doc.Stream(attrs + mask + " /ColorSpace /" + (doc.Cmyk ? "DeviceCMYK" : "DeviceRGB"), doc.ink.Convert(rgb));
            }
            Pictures.Add(id); Push(); Transform(w, 0, 0, -h, x, y + h); Cmd($"/I{id} Do"); Pop();
        }
        internal void MarkLines(IEnumerable<Mark> marks)
        {
            Cmd("/Reg CS 1 SCN 0.09 w");
            foreach (var m in marks) Cmd($"{Num(m.X)} {Num(m.Y)} m {Num(m.EndX)} {Num(m.EndY)} l S");
        }
    }
    public void AddSheet(int[] records, int index, Action<Canvas, int> draw)
    {
        var slots = plan.Slots(records, index).ToArray();
        var c = new Canvas(this);
        c.Push(); c.Transform(Pt, 0, 0, -Pt, 0, plan.Height * Pt);
        foreach (var slot in slots)
        {
            c.Push(); c.Move(slot.X, slot.Y);
            double b = plan.Options.Bleed;
            c.Rect(-b, -b, plan.TrimW + 2 * b, plan.TrimH + 2 * b, "W n");
            if (plan.Rotated) c.Transform(0, 1, -1, 0, plan.TrimW, 0);
            draw(c, slot.Row); c.Pop();
        }
        c.MarkLines(plan.Marks(slots)); c.Pop();
        int content = Stream("", Encoding.ASCII.GetBytes(c.Commands.ToString()));
        string Box(double insetX, double insetY) => $"[{Num(insetX * Pt)} {Num(insetY * Pt)} {Num((plan.Width - insetX) * Pt)} {Num((plan.Height - insetY) * Pt)}]";
        string fontsUsed = string.Join(" ", c.Fonts.Select(f => $"/{f.Key} {f.ObjectId} 0 R"));
        string imagesUsed = string.Join(" ", c.Pictures.Select(id => $"/I{id} {id} 0 R"));
        const string reg = "[/Separation /All /DeviceCMYK << /FunctionType 2 /Domain [0 1] /C0 [0 0 0 0] /C1 [1 1 1 1] /N 1 >>]";
        string resources = $"<< /ProcSet [/PDF /Text /ImageB /ImageC] /Font << {fontsUsed} >> /XObject << {imagesUsed} >> /ColorSpace << /Reg {reg} >> >>";
        string group = standard == PressStandard.X4 ? " /Group << /Type /Group /S /Transparency /CS /DeviceCMYK >>" : "";
        pages.Add(Obj($"<< /Type /Page /Parent {tree} 0 R /MediaBox {Box(0, 0)} /TrimBox {Box(plan.Left, plan.Top)} /BleedBox {Box(plan.Left - plan.Options.Bleed, plan.Top - plan.Options.Bleed)} /Resources {resources} /Contents {content} 0 R{group} >>"));
    }
    public void Finish()
    {
        if (pages.Count == 0) throw new InvalidDataException("Empty press run.");
        foreach (var f in fonts.Values) f.Write(this);
        Set(tree, $"<< /Type /Pages /Count {pages.Count} /Kids [{string.Join(" ", pages.Select(p => $"{p} 0 R"))}] >>");
        const string title = "Certificate Studio press sheets", producer = "Certificate Studio 1.3";
        string extra = "", version = Legacy ? "PDF/X-1:2001" : "PDF/X-4";
        var now = DateTime.UtcNow;
        string date = now.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture) + "Z";
        string iso = now.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
        var id = Guid.NewGuid(); var instance = Guid.NewGuid();
        if (Cmyk)
        {
            int icc = Stream("/N 4", ink.Profile!);
            int intent = Obj($"<< /Type /OutputIntent /S /GTS_PDFX /OutputConditionIdentifier (Custom) /OutputCondition {Literal(ink.Name)} /Info {Literal(ink.Name)} /DestOutputProfile {icc} 0 R >>");
            extra += $" /OutputIntents [{intent} 0 R]";
        }
        if (standard == PressStandard.X4)
        {
            string xmp = $"""
<?xpacket begin="﻿" id="W5M0MpCehiHzreSzNTczkc9d"?>
<x:xmpmeta xmlns:x="adobe:ns:meta/">
<rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
<rdf:Description rdf:about="" xmlns:pdfxid="http://www.npes.org/pdfx/ns/id/" xmlns:pdf="http://ns.adobe.com/pdf/1.3/" xmlns:xmp="http://ns.adobe.com/xap/1.0/" xmlns:xmpMM="http://ns.adobe.com/xap/1.0/mm/" xmlns:dc="http://purl.org/dc/elements/1.1/">
<pdfxid:GTS_PDFXVersion>PDF/X-4</pdfxid:GTS_PDFXVersion>
<dc:title><rdf:Alt><rdf:li xml:lang="x-default">{title}</rdf:li></rdf:Alt></dc:title>
<dc:format>application/pdf</dc:format><pdf:Producer>{producer}</pdf:Producer><pdf:Trapped>False</pdf:Trapped>
<xmp:CreateDate>{iso}</xmp:CreateDate><xmp:ModifyDate>{iso}</xmp:ModifyDate><xmp:MetadataDate>{iso}</xmp:MetadataDate>
<xmpMM:DocumentID>uuid:{id}</xmpMM:DocumentID><xmpMM:InstanceID>uuid:{instance}</xmpMM:InstanceID>
</rdf:Description></rdf:RDF></x:xmpmeta>
<?xpacket end="w"?>
""";
            extra += $" /Metadata {Stream("/Type /Metadata /Subtype /XML", Encoding.UTF8.GetBytes(xmp), false)} 0 R";
        }
        Set(catalog, $"<< /Type /Catalog /Pages {tree} 0 R{extra} >>");
        string conformance = Exchange ? $" /GTS_PDFXVersion ({version})" : "";
        if (Legacy) conformance += " /GTS_PDFXConformance (PDF/X-1a:2001)";
        int info = Obj($"<< /Producer ({producer}) /Title ({title}) /CreationDate (D:{date}) /ModDate (D:{date}) /Trapped /False{conformance} >>");
        var xref = output.Position; Raw($"xref\n0 {offsets.Count}\n0000000000 65535 f \n");
        foreach (long pos in offsets.Skip(1))
        {
            if (pos <= 0 || pos > 9999999999L) throw new InvalidDataException("Invalid PDF offset. Split the run.");
            Raw(pos.ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
        }
        Raw($"trailer\n<< /Size {offsets.Count} /Root {catalog} 0 R /Info {info} 0 R /ID [<{id:N}><{instance:N}>] >>\nstartxref\n{xref}\n%%EOF\n");
        output.Flush(true);
    }
}
