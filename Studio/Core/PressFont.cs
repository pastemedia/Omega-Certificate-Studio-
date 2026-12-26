using System.Text;
using System.Buffers.Binary;

// Keep each original glyph ID and its Unicode cluster separate. A ligature can map to several characters.
public sealed class PressFont
{
    public string Name { get; }
    public byte[] Bytes { get; }
    public string Descriptor { get; }
    public int ObjectId { get; }
    public string Key => "F" + ObjectId;
    readonly Dictionary<(ushort, string), int> codes = [];
    readonly List<(ushort gid, string text, int width)> glyphs = [];
    readonly int metrics, hmtx, units, glyphCount;
    int U(int p) => BinaryPrimitives.ReadUInt16BigEndian(Bytes.AsSpan(p));
    int S(int p) => BinaryPrimitives.ReadInt16BigEndian(Bytes.AsSpan(p));
    int Scale(int n) => (int)Math.Round(1000d * n / units);
    public PressFont(byte[] bytes, int id)
    {
        ObjectId = id; Bytes = bytes;
        if (bytes.Length < 32 || U(0) != 1 || U(2) != 0) throw new InvalidDataException("Choose a standalone TrueType (.ttf) font for press output.");
        var tables = Enumerable.Range(0, U(4)).Select(i => 12 + i * 16).ToDictionary(p => Encoding.ASCII.GetString(bytes, p, 4), p => BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(p + 8)));
        if (!tables.ContainsKey("glyf") || !tables.ContainsKey("OS/2")) throw new InvalidDataException("This font cannot be embedded.");
        var fs = U(tables["OS/2"] + 8);
        if ((fs & 0x202) != 0) throw new InvalidDataException("The font license restricts embedding. Choose another typeface.");
        int head = tables["head"], hhea = tables["hhea"], post = tables["post"], names = tables["name"];
        units = U(head + 18); hmtx = tables["hmtx"]; metrics = U(hhea + 34); glyphCount = U(tables["maxp"] + 4);
        int entry = Enumerable.Range(0, U(names + 2)).Select(i => names + 6 + i * 12).Where(p => U(p + 6) == 6).OrderByDescending(p => U(p) == 3).First();
        var encoding = U(entry) == 1 ? Encoding.ASCII : Encoding.BigEndianUnicode;
        Name = encoding.GetString(bytes, names + U(names + 4) + U(entry + 10), U(entry + 8));
        if (!System.Text.RegularExpressions.Regex.IsMatch(Name, @"^[A-Za-z0-9._+-]+$")) throw new InvalidDataException("Invalid font PostScript name.");
        int ascent = Scale(S(hhea + 4)), descent = Scale(S(hhea + 6)), angle = S(post + 4);
        int cap = U(tables["OS/2"]) >= 2 ? Scale(S(tables["OS/2"] + 88)) : ascent;
        Descriptor = $"/FontName /{Name} /Flags {(angle == 0 ? 4 : 68)} /FontBBox [{Scale(S(head + 36))} {Scale(S(head + 38))} {Scale(S(head + 40))} {Scale(S(head + 42))}] /ItalicAngle {angle} /Ascent {ascent} /Descent {descent} /CapHeight {cap} /StemV 80";
    }
    public int Code(ushort glyph, string text)
    {
        if (glyph == 0 || glyph >= glyphCount) throw new InvalidDataException($"Missing glyph in {Name}. Choose another font.");
        if (codes.TryGetValue((glyph, text), out int cid)) return cid;
        if (glyphs.Count >= 65534) throw new InvalidDataException("Too many glyph mappings. Split the batch.");
        glyphs.Add((glyph, text, Scale(U(hmtx + Math.Min(glyph, metrics - 1) * 4))));
        return codes[(glyph, text)] = glyphs.Count;
    }
    public void Write(PressPdf doc)
    {
        int file = doc.Stream($"/Length1 {Bytes.Length}", Bytes);
        int desc = doc.Obj($"<< /Type /FontDescriptor {Descriptor} /FontFile2 {file} 0 R >>");
        var map = new byte[(glyphs.Count + 1) * 2];
        var cm = new StringBuilder("/CIDInit /ProcSet findresource begin\n12 dict begin\nbegincmap\n/CIDSystemInfo << /Registry (Adobe) /Ordering (UCS) /Supplement 0 >> def\n/CMapName /Adobe-Identity-UCS def\n/CMapType 2 def\n1 begincodespacerange\n<0000> <FFFF>\nendcodespacerange\n");
        for (int i = 0; i < glyphs.Count; i++)
        {
            var g = glyphs[i]; BinaryPrimitives.WriteUInt16BigEndian(map.AsSpan((i + 1) * 2), g.gid);
            if (i % 100 == 0) cm.AppendLine($"{Math.Min(100, glyphs.Count - i)} beginbfchar");
            var hex = Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(g.text.Length == 0 ? "\u200B" : g.text));
            cm.AppendLine($"<{i + 1:X4}> <{hex}>");
            if (i % 100 == 99 || i == glyphs.Count - 1) cm.AppendLine("endbfchar");
        }
        cm.Append("endcmap\nCMapName currentdict /CMap defineresource pop\nend end\n");
        int uni = doc.Stream("", Encoding.ASCII.GetBytes(cm.ToString())), mapping = doc.Stream("", map);
        int cid = doc.Obj($"<< /Type /Font /Subtype /CIDFontType2 /BaseFont /{Name} /CIDSystemInfo << /Registry (Adobe) /Ordering (Identity) /Supplement 0 >> /FontDescriptor {desc} 0 R /CIDToGIDMap {mapping} 0 R /W [1 [{string.Join(' ', glyphs.Select(g => g.width))}]] >>");
        doc.Set(ObjectId, $"<< /Type /Font /Subtype /Type0 /BaseFont /{Name} /Encoding /Identity-H /DescendantFonts [{cid} 0 R] /ToUnicode {uni} 0 R >>");
    }
}
