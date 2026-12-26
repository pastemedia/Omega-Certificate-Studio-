using System.Printing;
using System.Windows.Documents;
using System.Windows.Automation;

namespace Studio;

public partial class Editor
{
    void LinkPhotos()
    {
        if (Fields.SelectedItem is not string column || column == "Serial")
            throw new ArgumentException("Import a roster, then choose its photo filename column above this button.");
        var folder = new OpenFolderDialog { Title = $"Select local pictures for {column}" };
        if (folder.ShowDialog(this) != true) return;
        var source = folder.FolderName;
        var next = D.Snapshot();
        if (!Job("Link recipient photos", (stop, progress) =>
        {
            progress("Checking local images for " + column);
            next.LinkPhotos(column, source, bytes => Render.Picture(bytes), stop);
        })) return;
        var photo = next.Layers.FirstOrDefault(l => l.Kind == "Photo" && l.Value == column);
        if (photo == null)
        {
            photo = new Layer { Kind = "Photo", Value = column, X = (D.Width - 30) / 2, Y = (D.Height - 36) / 2, W = 30, H = 36 };
            next.Layers.Add(photo);
        }
        int missing = 0;
        foreach (int i in next.SelectedRows())
        {
            try { next.PhotoKey(photo, i); } catch (InvalidDataException) { missing++; }
        }
        model.Remember(); model.D = next; index = D.Layers.IndexOf(photo); Refresh();
        MessageBox.Show(this, $"Linked the {column} layer. {missing} selected recipients are missing a picture. Review the list and link again if needed. Saving embeds the linked pictures, including unchecked records.", "Recipient photos");
    }
    void Press()
    {
        var win = Popup("Press   •   Imposition and colour", 1020, 740);
        var panel = new DockPanel { Margin = new Thickness(14) };
        var tools = new StackPanel { Width = 303 };
        var scroll = new ScrollViewer { Content = tools, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 0, 14, 0) };
        DockPanel.SetDock(scroll, Dock.Left); panel.Children.Add(scroll);
        var footer = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
        DockPanel.SetDock(footer, Dock.Bottom); panel.Children.Add(footer);
        var summary = Caption("", 15); DockPanel.SetDock(summary, Dock.Top); panel.Children.Add(summary);
        var status = Caption("", 12); DockPanel.SetDock(status, Dock.Bottom); panel.Children.Add(status);
        var proof = new Image { Margin = new Thickness(14) };
        var surround = new Border { Child = proof }; surround.SetResourceReference(Border.BackgroundProperty, "Canvas"); panel.Children.Add(surround);
        var version = new ComboBox { ItemsSource = new[] { "Vector PDF  •  RGB", "CMYK PDF", "PDF/X-1a:2001  •  CMYK", "PDF/X-4  •  CMYK" }, SelectedIndex = 0 };
        var stock = new ComboBox { ItemsSource = new[] { "Single certificate + trim area", "A4", "A3", "SRA3", "12 × 18 in", "13 × 19 in", "A2", "Custom sheet" }, SelectedIndex = 0 };
        var orientation = new CheckBox { Content = "Landscape stock" };
        var rotate = new CheckBox { Content = "Rotate for best yield", IsChecked = true };
        var cuts = new CheckBox { Content = "Crop marks", IsChecked = true };
        var reg = new CheckBox { Content = "Registration targets", IsChecked = true };
        var stack = new CheckBox { Content = "Cut and stack order" };
        var dpi = new ComboBox { ItemsSource = new[] { "300 dpi", "600 dpi" }, SelectedIndex = 0 };
        var icc = Caption("Choose the ICC file supplied by the print shop for CMYK or PDF/X.", 12);
        var profileButton = new Button { Content = "Choose CMYK profile…" };
        var sizes = new[] { (0d, 0d), (210, 297), (297, 420), (320, 450), (304.8, 457.2), (330.2, 482.6), (420, 594) };
        var optimise = new Button { Content = "Find lowest-waste preset" };
        var range = new TextBox();
        void Field(string name, Control control)
        {
            AutomationProperties.SetName(control, name); tools.Children.Add(Caption(name, 12)); tools.Children.Add(control);
        }
        TextBox Mm(string label, string value)
        {
            var number = new TextBox { Text = value, Width = 84, VerticalContentAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(number, label + " millimetres");
            var line = new DockPanel(); DockPanel.SetDock(number, Dock.Right); line.Children.Add(number);
            line.Children.Add(Caption(label + " (mm)", 13)); tools.Children.Add(line); return number;
        }
        tools.Children.Add(Caption("Sheet setup", 19)); Field("Stock", stock);
        tools.Children.Add(orientation); tools.Children.Add(optimise);
        var width = Mm("Width", "320"); var height = Mm("Height", "450");
        var bleed = Mm("Bleed per side", "3"); var margin = Mm("Outer margin", "0"); var gap = Mm("Extra gutter", "0");
        foreach (var box in new[] { cuts, reg, rotate, stack }) tools.Children.Add(box);
        Field("Selected recipients • blank for all checked", range);
        Field("PDF standard", version); Field("Picture resolution limit", dpi);
        tools.Children.Add(profileButton); tools.Children.Add(icc);
        tools.Children.Add(Caption("Screen proof shows layout only. The PDF uses the selected colour space. Direct printing uses the Windows driver.", 12));
        tools.Children.Add(Caption("Edge rectangles and full-page backgrounds extend to bleed. Check image cropping and edge artwork. PDF/X-1a requires opaque images.", 12));
        byte[]? profile = null;
        SheetPlan? plan = null;
        int[] records = []; int page = 0;
        var previous = new Button { Content = "Previous" };
        var next = new Button { Content = "Next" };
        var print = new Button { Content = "Print sheets" };
        var save = new Button { Content = "Save press PDF", Style = (Style)FindResource("Primary") };
        print.Click += (_, _) => Safe(() => Issue(true));
        save.Click += (_, _) => Safe(() => Issue(false));
        previous.Click += (_, _) => { page--; Update(); };
        next.Click += (_, _) => { page++; Update(); };
        profileButton.Click += (_, _) => Safe(SelectProfile);
        optimise.Click += (_, _) => Safe(() =>
        {
            int count = D.OutputRows(range.Text).Length;
            var candidates = new List<(double area, int sheets, int index, bool wide)>();
            var basis = new PressOptions(Bleed: Number(bleed, 0, 25), Margin: Number(margin, 0, 200), Gap: Number(gap, 0, 100),
                Crops: cuts.IsChecked == true, Registration: reg.IsChecked == true, Rotate: rotate.IsChecked == true);
            for (int i = 1; i < sizes.Length; i++) foreach (var wide in new[] { false, true })
                {
                    var (a, b) = sizes[i];
                    try
                    {
                        var choice = (basis with { StockW = wide ? b : a, StockH = wide ? a : b }).Plan(D.Width, D.Height);
                        int sheets = choice.SheetCount(count);
                        candidates.Add((a * b * sheets, sheets, i, wide));
                    }
                    catch (ArgumentException) { }
                }
            if (candidates.Count == 0) throw new ArgumentException("No preset fits. Use a custom sheet.");
            var best = candidates.Min(); orientation.IsChecked = best.wide; stock.SelectedIndex = best.index; Update();
        });
        foreach (var b in new[] { previous, next, print, save }) footer.Children.Add(b);

        void SelectProfile()
        {
            var picker = new OpenFileDialog { Filter = "ICC printer profiles|*.icc;*.icm", Title = "Select the press and paper ICC profile" };
            if (picker.ShowDialog(win) != true) return;
            string file = picker.FileName;
            if (new FileInfo(file).Length > 64 * 1024 * 1024) throw new InvalidDataException("Profile exceeds 64 MiB.");
            var bytes = File.ReadAllBytes(file);
            using var converter = new PressInk(bytes, version.SelectedIndex == 2);
            profile = bytes; icc.Text = converter.Name + "   •   " + Path.GetFileName(file); Update();
        }
        void Update()
        {
            try
            {
                bool custom = stock.SelectedIndex == 7;
                width.IsEnabled = height.IsEnabled = custom;
                orientation.IsEnabled = stock.SelectedIndex is > 0 and < 7;
                profileButton.IsEnabled = icc.IsEnabled = version.SelectedIndex > 0;
                var (sw, sh) = custom ? (Number(width, 25, 1500), Number(height, 25, 1500)) :
                    sizes[stock.SelectedIndex];
                if (orientation.IsEnabled && orientation.IsChecked == true) (sw, sh) = (sh, sw);
                plan = new PressOptions(sw, sh, Number(bleed, 0, 25), Number(margin, 0, 200), Number(gap, 0, 100),
                    cuts.IsChecked == true, reg.IsChecked == true, rotate.IsChecked == true, stack.IsChecked == true, dpi.SelectedIndex == 1 ? 600 : 300).Plan(D.Width, D.Height);
                records = D.OutputRows(range.Text);
                int pages = plan.SheetCount(records.Length); page = Math.Clamp(page, 0, pages - 1);
                previous.IsEnabled = page > 0; next.IsEnabled = page + 1 < pages;
                summary.Text = $"{N(plan.Width)} × {N(plan.Height)} mm   •   {plan.Columns} × {plan.Rows} per sheet{(plan.Rotated ? "   •   rotated" : "")}   •   {plan.Utilisation(records.Length):P1} trim yield";
                var group = SheetArt.Draw(D, plan, records, page);
                proof.Source = new DrawingImage(group);
                var slots = plan.Slots(records, page).ToArray();
                status.Text = $"Sheet {page + 1} of {pages}   •   {records.Length} recipients ({records.Count(D.Hidden.Contains)} hidden)   •   {(D.Preprinted ? "Preprinted" : "Full artwork")}\n" +
                    string.Join("   ", slots.Take(8).Select(s => D.Serial(s.Row))) + (slots.Length > 8 ? " …" : "");
                print.IsEnabled = true; save.IsEnabled = version.SelectedIndex == 0 || profile != null;
                if (!save.IsEnabled) status.Text += "\nChoose a CMYK output profile to save.";
            }
            catch (Exception e)
            {
                status.Text = e.Message; proof.Source = null; summary.Text = "Check the sheet or recipient settings";
                save.IsEnabled = print.IsEnabled = false;
            }
        }
        void Issue(bool direct)
        {
            if (plan == null) return;
            var standard = (PressStandard)version.SelectedIndex;
            if (!direct && standard != PressStandard.Vector)
            {
                if (profile == null) throw new InvalidDataException("Choose a CMYK profile.");
                using var validation = new PressInk(profile, standard == PressStandard.X1a);
            }
            if (!Preflight(records)) return;
            if (MessageBox.Show(win, $"{records.Length} certificates on {plan.SheetCount(records.Length)} sheets. " +
                (direct ? "Print at actual size using driver colour management?" : $"Export {version.Text}? Confirm final PDF/X compliance in your printer's preflight software."), "Confirm press run", MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
            if (direct) { PrintSheets(plan, records); return; }
            var destination = new SaveFileDialog { FileName = "Press-sheets.pdf", Filter = "PDF|*.pdf" };
            if (destination.ShowDialog(win) != true) return;
            string path = destination.FileName;
            var design = D.Snapshot();
            if (Job("Export press sheets", (stop, report) => WriteSheets(path, design, plan, standard, profile, records, stop, report)))
                MessageBox.Show(win, "Saved " + path, "Press PDF");
        }
        if (D.Sheet == "Proof" && D.Width == 150 && D.Height == 100)
        {
            stock.SelectedIndex = 7; width.Text = "350"; height.Text = "250"; gap.Text = "2";
        }
        foreach (var field in new[] { width, height, bleed, margin, gap, range }) field.TextChanged += (_, _) => { page = 0; Update(); };
        foreach (var choice in new[] { version, stock, dpi }) choice.SelectionChanged += (_, _) => { page = 0; Update(); };
        foreach (var check in new[] { orientation, cuts, reg, rotate, stack }) check.Click += (_, _) => { page = 0; Update(); };
        win.Content = panel; Update(); win.ShowDialog();
    }
    static void WriteSheets(string path, Design design, SheetPlan plan, PressStandard standard, byte[]? profile, int[] records, CancellationToken stop, Action<string> report)
    {
        var staged = path + "." + Guid.NewGuid() + ".tmp";
        try
        {
            using (var pdf = new PressPdf(staged, plan, standard, profile))
            {
                int total = plan.SheetCount(records.Length);
                for (int i = 0; i < total; i++)
                {
                    stop.ThrowIfCancellationRequested(); report($"Sheet {i + 1} of {total}");
                    pdf.AddSheet(records, i, (canvas, r) =>
                    {
                        stop.ThrowIfCancellationRequested();
                        try { VectorArt.Draw(pdf, canvas, design, r, plan.Options); }
                        catch (Exception ex) { throw new InvalidDataException($"Recipient {r + 1}: {ex.Message}", ex); }
                    });
                }
                pdf.Finish();
            }
            stop.ThrowIfCancellationRequested(); File.Move(staged, path, true);
        }
        finally { File.Delete(staged); }
    }
    void PrintSheets(SheetPlan layout, int[] records)
    {
        var dialog = new PrintDialog(); var ticket = dialog.PrintTicket;
        ticket.PageOrientation = layout.Width > layout.Height ? PageOrientation.Landscape : PageOrientation.Portrait;
        ticket.PageMediaSize = new PageMediaSize(Math.Min(layout.Width, layout.Height) * Render.U, Math.Max(layout.Width, layout.Height) * Render.U);
        ticket.PageScalingFactor = 100; dialog.PrintTicket = ticket;
        if (dialog.ShowDialog() != true) return;
        var printer = dialog.PrintQueue; var host = printer.HostingPrintServer.Name; var queueName = printer.Name;
        var size = dialog.PrintTicket.PageMediaSize;
        if (size?.Width is double w && size.Height is double h &&
           (Math.Abs(Math.Min(w, h) / Render.U - Math.Min(layout.Width, layout.Height)) > 1 ||
            Math.Abs(Math.Max(w, h) / Render.U - Math.Max(layout.Width, layout.Height)) > 1))
            throw new InvalidOperationException("The driver paper differs from the proof. Select matching stock.");
        if (dialog.PrintTicket.PageScalingFactor is int scale && scale != 100) throw new InvalidOperationException("Choose 100% scaling.");
        var snapshot = D.Snapshot(); var ticketBytes = dialog.PrintTicket.GetXmlStream().ToArray();
        Job("Print sheets", (stop, report) =>
        {
            using PrintServer server = string.IsNullOrEmpty(host) || host.TrimStart((char)92).Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase) ? new LocalPrintServer() : new PrintServer(host);
            using var queue = server.GetPrintQueue(queueName); using var xml = new MemoryStream(ticketBytes);
            var job = new PrintDialog { PrintQueue = queue, PrintTicket = new PrintTicket(xml) };
            stop.ThrowIfCancellationRequested();
            job.PrintDocument(new SheetArt(snapshot, layout, records, stop, report), "Certificate Studio press sheets");
        });
    }
}

sealed class SheetArt(Design design, SheetPlan plan, int[] records, CancellationToken stop, Action<string> progress) : DocumentPaginator
{
    public override int PageCount => plan.SheetCount(records.Length);
    public override bool IsPageCountValid => true;
    public override Size PageSize { get; set; } = new(plan.Width * Render.U, plan.Height * Render.U);
    public override IDocumentPaginatorSource Source => null!;
    public override DocumentPage GetPage(int index)
    {
        if (index < 0 || index >= PageCount) return DocumentPage.Missing;
        stop.ThrowIfCancellationRequested(); progress($"Sending sheet {index + 1} of {PageCount}");
        var visual = new DrawingVisual();
        using (var g = visual.RenderOpen()) g.DrawDrawing(Draw(design, plan, records, index));
        return new DocumentPage(visual, PageSize, new Rect(PageSize), new Rect(PageSize));
    }
    public static DrawingGroup Draw(Design d, SheetPlan plan, int[] records, int index)
    {
        const double U = Render.U;
        var visual = new DrawingGroup(); using var g = visual.Open();
        g.DrawRectangle(Brushes.White, null, new Rect(0, 0, plan.Width * U, plan.Height * U));
        var slots = plan.Slots(records, index).ToArray();
        foreach (var slot in slots)
        {
            g.PushTransform(new TranslateTransform((slot.X + (plan.Rotated ? plan.TrimW : 0)) * U, slot.Y * U));
            if (plan.Rotated) g.PushTransform(new RotateTransform(90));
            g.DrawDrawing(Render.Draw(d, slot.Row, d.Preprinted, new(), plan.Options.Bleed));
            if (plan.Rotated) g.Pop(); g.Pop();
        }
        var pen = new Pen(Brushes.Black, .09 * U);
        foreach (var mark in plan.Marks(slots)) g.DrawLine(pen, new Point(mark.X * U, mark.Y * U), new Point(mark.EndX * U, mark.EndY * U));
        return visual;
    }
}
