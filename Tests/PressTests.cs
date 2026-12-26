using System.Globalization;
using ClosedXML.Excel;

static class PressTests
{
    public static void Run(string dir, Action<bool, string> check)
    {
        string baseDir = Path.Combine(dir, "press"); Directory.CreateDirectory(baseDir);
        var paper = new PressOptions(350, 250, 3, 0, 2);
        var grid = paper.Plan(150, 100);
        check(grid.Capacity == 4 && grid.SheetCount(7) == 2, "4-up press grid and partial last sheet");
        var ids = Enumerable.Range(0, 7).ToArray();
        var stacked = (paper with { CutStack = true }).Plan(150, 100);
        check(stacked.Slots(ids, 0).Select(s => s.Row).SequenceEqual([0, 2, 4, 6]) && stacked.Slots(ids, 1).Select(s => s.Row).SequenceEqual([1, 3, 5]), "cut and stack order");
        var best = new PressOptions(210, 297, 0, 0, 0, false, false).Plan(148, 105);
        check(best.Capacity == 4 && best.Rotated, "rotation improves yield at 100 percent");
        check(Math.Abs(best.Utilisation(4) - 296d / 297) < 1e-8, "sheet utilisation");
        foreach (var layout in new[] { grid, stacked, best })
        {
            var slots = layout.Slots(ids, 0).ToArray();
            check(layout.Marks(slots).All(m => Math.Min(m.X, m.EndX) >= 0 && Math.Min(m.Y, m.EndY) >= 0 && Math.Max(m.X, m.EndX) <= layout.Width && Math.Max(m.Y, m.EndY) <= layout.Height), "marks contained");
        }
        try { paper.Plan(600, 500); throw new Exception("impossible fit"); } catch (ArgumentException) { check(true, "no silent scaling"); }
        var rng = new Random(41);
        for (int j = 0; j < 1000; j++)
        {
            var p = new PressOptions(rng.Next(320, 1000), rng.Next(320, 1000), rng.Next(0, 6), rng.Next(0, 10), rng.Next(0, 7), CutStack: j % 2 == 0).Plan(rng.Next(40, 250), rng.Next(40, 250));
            var serials = Enumerable.Range(0, rng.Next(1, 100)).ToArray();
            var slots = Enumerable.Range(0, p.SheetCount(serials.Length)).SelectMany(n => p.Slots(serials, n)).ToArray();
            if (!slots.Select(s => s.Row).Order().SequenceEqual(serials) || slots.Any(s => s.X < p.Options.Bleed || s.Y < p.Options.Bleed || s.X + p.TrimW + p.Options.Bleed > p.Width || s.Y + p.TrimH + p.Options.Bleed > p.Height) ||
            p.StepX < p.TrimW + 2 * p.Options.Bleed || p.StepY < p.TrimH + 2 * p.Options.Bleed) throw new Exception("Layout regression");
        }
        check(true, "1,000 random impositions, each row once, no overlap or off-sheet bleed");
        string photoDir = Path.Combine(dir, "fixtures");
        var xlsx = Path.Combine(baseDir, "names.xlsx");
        using (var book = new XLWorkbook())
        {
            var s = book.AddWorksheet("Proof"); s.Cell(1, 1).Value = "FullName"; s.Cell(1, 2).Value = "Portrait";
            string[] names = ["Maya Chen", "Arun Singh", "Sara Diaz", "Jon Park", "Avery Morgan", "Meera Roy", "Jo Young"];
            for (int i = 0; i < 7; i++) { s.Cell(i + 2, 1).Value = names[i]; s.Cell(i + 2, 2).Value = $"{i + 1}.jpg"; }
            book.SaveAs(xlsx);
        }
        var d = Design.Import(xlsx); d.Width = 150; d.Height = 100;
        var face = new Layer { Kind = "Photo", Value = "Portrait", X = 12, Y = 74, W = 15, H = 15 };
        d.Layers.AddRange([
            new(){Kind="Rectangle",W=150,H=100,Color="F8F6EF"},
            new(){Kind="Rectangle",W=150,H=12,Color="113F48"},
            new(){Kind="Border",X=5,Y=5,W=140,H=90,Color="C7A052"},
            new(){Kind="Ellipse",X=71,Y=17,W=8,H=8,Color="C7A052"},
            new(){Kind="Text",Value="CERTIFICATE OF MERIT",X=10,Y=27,W=130,H=14,Size=7,Color="113F48"},
            new(){Kind="Text",Value="{{FullName}}",X=15,Y=43,W=120,H=18,Size=10,Color="113F48"},
            new(){Kind="Rectangle",X=45,Y=64,W=60,H=.35,Color="C7A052"},
            new(){Kind="Text",Value="STUDIO PRESS PROOF",X=20,Y=68,W=110,H=9,Size=3.3,Color="113F48"},
            new(){Kind="Text",Value="{{Serial}}",X=30,Y=79,W=90,H=8,Size=3.4,Color="113F48"},
            new(){Kind="QR",Value="{{Serial}}",X=122,Y=71,W=20,H=20},face]);
        d.LinkPhotos("Portrait", photoDir, _ => { }, default);
        var save = Path.Combine(baseDir, "photos.certstudio"); d.Save(save, false);
        var loaded = Design.Load(save);
        check(Enumerable.Range(0, 7).All(i => loaded.Assets[loaded.PhotoKey(face, i)].SequenceEqual(File.ReadAllBytes(Path.Combine(photoDir, $"{i + 1}.jpg")))), "Excel filename mapping, seven embedded pictures survive reopening");
        var demo = d.Snapshot();
        foreach (var layer in demo.Layers)
        {
            if (!layer.Color.StartsWith("#")) layer.Color = "#" + layer.Color;
            if (layer.Kind == "Text") { layer.Size *= 72 / 25.4; layer.Font = "Arial"; }
        }
        demo.Save(Path.Combine(baseDir, "Sample.certstudio"), false);
        check(Design.Load(Path.Combine(baseDir, "Sample.certstudio")).PhotoKeys.Count == 7, "demo project artwork");
        d.Template(true).Save(save, false);
        check(Design.Load(save).Assets.Count == 0, "recipient photos excluded from template copy");
        try { Design.PhotoName("../private.jpg"); throw new Exception(); } catch (InvalidDataException) { check(true, "photo path traversal blocked"); }
        var bad = loaded.Snapshot();
        bad.Rows = loaded.Rows.Select(r => new Dictionary<string, string>(r)).ToList(); bad.Rows[0]["Portrait"] = "absent.png";
        try { bad.PhotoKey(face, 0); throw new Exception(); } catch (InvalidDataException) { check(true, "missing picture rejected"); }
        var bar = loaded.BleedLayer(loaded.Layers[1], 3);
        check(bar.X == -3 && bar.Y == -3 && bar.W == 156 && bar.H == 15, "bleed extension on three sides");
        var other = loaded.BleedLayer(loaded.Layers[2], 3);
        check(other.X == 5 && other.Y == 5, "inset border stays inside trim");
        try { new PressInk(File.ReadAllBytes("/usr/share/color/icc/ghostscript/srgb.icc")); throw new Exception(); } catch (InvalidDataException) { check(true, "RGB output profile rejected"); }
        try { new PressInk(new byte[256]); throw new Exception(); } catch (InvalidDataException) { check(true, "invalid ICC rejected"); }
        var profile = File.ReadAllBytes("/usr/share/color/icc/ghostscript/default_cmyk.icc");
        using (var engine = new PressInk(profile))
        {
            var values = engine.Convert([255, 255, 255, 255, 0, 0, 0, 0, 0]);
            check(values.Length == 12 && values.Take(4).All(b => b < 10) && values[5] > 150 && values[6] > 140 && values[11] > 120, "ICC sample patch transform");
        }
        var fontData = File.ReadAllBytes("/usr/share/fonts/truetype/liberation/LiberationSans-Regular.ttf");
        var widths = File.ReadAllLines(Path.Combine(dir, "widths.txt")).Select(line => double.Parse(line, CultureInfo.InvariantCulture)).ToArray();
        foreach (var mode in Enum.GetValues<PressStandard>())
        {
            string path = Path.Combine(baseDir, mode + ".pdf");
            var plan = mode == PressStandard.Cmyk ? stacked : grid;
            using var pdf = new PressPdf(path, plan, mode, profile);
            var font = pdf.Font("test", () => fontData);
            for (int page = 0; page < plan.SheetCount(ids.Length); page++)
            {
                pdf.AddSheet(ids, page, (canvas, r) =>
                {
                    d.DrawPress(canvas, r, paper.Bleed, c =>
                    {
                        byte[] rgb = Convert.FromHexString(c.TrimStart('#')); return (rgb[0], rgb[1], rgb[2]);
                    }, (layer, text) =>
                    {
                        var x = (layer.W - text.Sum(ch => widths[ch - 32]) * layer.Size) / 2;
                        foreach (char ch in text)
                        {
                            canvas.Glyph(font, (ushort)(ch - 29), ch.ToString(), layer.Size, x, layer.H * .5 + layer.Size * .35);
                            x += widths[ch - 32] * layer.Size;
                        }
                    }, (layer, key) =>
                    {
                        var rgb = File.ReadAllBytes(Path.Combine(dir, $"patch{r}.rgb"));
                        canvas.Image(key, () => (180, 180, rgb, mode == PressStandard.X4 ? Enumerable.Repeat((byte)235, 180 * 180).ToArray() : null), 0, 0, layer.W, layer.H);
                    });
                });
            }
            pdf.Finish();
        }
        using (var pdf = new PressPdf(Path.Combine(baseDir, "alpha-reject.tmp"), grid, PressStandard.X1a, profile))
        {
            try { pdf.AddSheet([0], 0, (c, _) => c.Image("alpha", () => (1, 1, new byte[3], new byte[1]), 0, 0, 1, 1)); throw new Exception(); }
            catch (InvalidDataException) { check(true, "legacy X-1a blocks alpha instead of losing transparency"); }
        }
    }
}
