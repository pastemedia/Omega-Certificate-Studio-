namespace Studio;

public partial class Editor
{
    void CheckAppearance()
    {
        var app = (App)Application.Current;
        bool original = app.Dark;
        bool dirty = model.Dirty;
        byte[]? proof = null;
        try
        {
            foreach (bool dark in new[] { false, true, false })
            {
                app.SetAppearance(dark);
                UpdateModeLabel();
                Paint();
                UpdateLayout();
                var expected = dark ? "#151517" : "#E9EDF4";
                if (Workspace.Background is not SolidColorBrush canvas ||
                    canvas.Color != ((SolidColorBrush)Render.Ink(expected)).Color ||
                    ModeText.Text != (dark ? "Light mode" : "Dark mode") || model.Dirty != dirty)
                    throw new Exception("Interface mode test failed.");
                var bytes = Render.Encode(D, CheckedPage(D, row, false), true);
                if (proof != null && !proof.SequenceEqual(bytes))
                    throw new Exception("Interface mode changed the certificate artwork.");
                proof = bytes;
            }
        }
        finally
        {
            app.SetAppearance(original);
            UpdateModeLabel();
            Paint();
        }
    }

    void SmokeTest()
    {
        string path = Path.Combine(Path.GetTempPath(), "CertificateStudio-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        try
        {
            CheckAppearance();
            try
            {
                index = D.Layers.FindIndex(l => l.Value == "{{FullName}}"); Refresh();
                First.Text = "500"; Prefix.Text = "Award-"; Value.Text = "Name  {{FullName}}"; Only.IsChecked = true;
                Commit();
                if (!D.Preprinted || L?.Value != "Name  {{FullName}}" || D.Serial(0) != "Award-00500") throw new Exception("Pending edits lost");
                var save = Path.Combine(path, "test.certstudio"); D.Save(save);
                if (!Design.Load(save).Preprinted) throw new Exception("Stationery mode lost");
                Run("Undo");
                if (D.Preprinted || D.Start != 1) throw new Exception("Undo failed");
                Layers.SelectedIndex = 0;
                if (model.Redo.Count == 0) throw new Exception("Selection cleared redo");
                Run("Redo");
                if (D.Start != 500) throw new Exception("Redo failed");
                if (!Job("Self-test", (token, progress) => CheckedPage(D, 0, true), false))
                    throw new Exception("STA preflight failed");
            }
            finally { NewDesign(0); }
            if (Design.ParseRows("1,3-5,4", 5).Length != 4) throw new Exception("Range test failed");
            using var pdf = new OutputPdf();
            for (int i = 0; i < 12; i++)
            {
                var design = Templates.Make(i);
                design.Layers.Add(new() { Kind = "QR", Value = "{{Serial}}", X = 29, Y = 20, W = 20, H = 20 });
                var group = CheckedPage(design, 0, false);
                var data = Render.Encode(design, group, false);
                if (Render.Bitmap(data).PixelWidth < 3500) throw new Exception("Page resolution");
                pdf.Add(data, design.Width, design.Height);
                var page = new Pages(design, [0], true, 0, 0, false).GetPage(0);
                if (page.Visual == null) throw new Exception("Print page");
                var plan = new PressOptions(450, 650).Plan(design.Width, design.Height);
                var sheet = SheetArt.Draw(design, plan, [0], 0);
                if (sheet.Bounds.Width < 400 * Render.U) throw new Exception("Imposition preview failed");
                WriteSheets(Path.Combine(path, $"Vector-{i + 1}.pdf"), design, plan, PressStandard.Vector, null, [0], default, _ => { });
                if (i == 0) File.WriteAllBytes(Path.Combine(path, "Preview.png"), Render.Encode(design, group, true));
            }
            var small = new Design { Width = 50.8, Height = 25.4, Layers = [new Layer { Value = "600 dpi", W = 50, H = 25 }] };
            var raster = Render.Bitmap(Render.Encode(small, CheckedPage(small, 0, false), true, 600));
            if (Math.Abs(raster.PixelWidth - 1200) > 1 || Math.Abs(raster.PixelHeight - 600) > 1) throw new Exception("600 dpi size failed");
            pdf.Save(Path.Combine(path, "Templates.pdf"));
            MessageBox.Show("12 templates passed. Review results in " + path); Application.Current.Shutdown(0);
        }
        catch (Exception e) { File.WriteAllText(Path.Combine(path, "failure.txt"), e.ToString()); MessageBox.Show(e.Message + " See " + path); Application.Current.Shutdown(1); }
    }
}
