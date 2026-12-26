using System.Printing;
using System.Windows.Documents;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Windows.Threading;
namespace Studio;

public partial class Editor
{
    void Preview()
    {
        var win = new Window { Owner = this, WindowState = WindowState.Maximized, Title = "Print preview", Background = (Brush)FindResource("Canvas") };
        var root = new DockPanel { Margin = new Thickness(24) };
        var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        DockPanel.SetDock(bar, Dock.Bottom); root.Children.Add(bar);
        var image = new Image { Margin = new Thickness(16) };
        root.Children.Add(image);
        var label = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Foreground = (Brush)FindResource("Ink"), Margin = new Thickness(16) };
        int i = row;
        void ShowPage()
        {
            var issues = new HashSet<string>();
            image.Source = new DrawingImage(Render.Draw(D, i, Only.IsChecked == true, issues));
            label.Text = $"{i + 1} / {Math.Max(1, D.Rows.Count)}    {D.Serial(i)}    " + string.Join(", ", issues);
        }
        foreach (var title in new[] { "Previous", "Next", "Close   Esc" })
        {
            var b = new Button { Content = title }; bar.Children.Add(b); if (title == "Previous") bar.Children.Add(label);
            b.Click += (_, _) => Safe(() => { if (title.StartsWith("Close")) win.Close(); else { i = Math.Clamp(i + (title == "Next" ? 1 : -1), 0, Math.Max(0, D.Rows.Count - 1)); ShowPage(); } });
        }
        win.KeyDown += (_, e) => { if (e.Key == Key.Escape) win.Close(); };
        ShowPage(); win.Content = root; win.ShowDialog(); row = i; Paint();
    }
    static string Settings => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CertificateStudio", "offsets.json");
    static Dictionary<string, double[]> Offsets() => File.Exists(Settings) ? JsonSerializer.Deserialize<Dictionary<string, double[]>>(File.ReadAllText(Settings)) ?? new() : new();
    void Output(bool print)
    {
        int count = Math.Max(1, D.Rows.Count);
        var dialog = Popup(print ? "Print certificates" : "Export certificates", 490, 550);
        var panel = new StackPanel { Margin = new Thickness(22) }; dialog.Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        void Note(string text) => panel.Children.Add(new TextBlock { Text = text, Margin = new Thickness(4, 8, 4, 4), TextWrapping = TextWrapping.Wrap });
        Note($"{N(D.Width)} × {N(D.Height)} mm   •   " + (Only.IsChecked == true ? "Preprinted paper" : "Full design"));
        var selected = D.SelectedRows();
        Note($"{selected.Length} of {count} selected. Leave blank to use the selection, or narrow it by original number (e.g. 1, 3-7).");
        var range = new TextBox(); panel.Children.Add(range);
        System.Windows.Automation.AutomationProperties.SetName(range, "Optional subset of selected recipient numbers");
        var format = new ComboBox { ItemsSource = new[] { "Combined PDF", "One PDF per recipient", "PNG images", "JPEG images" }, SelectedIndex = 0 };
        var dpi = new ComboBox { ItemsSource = new[] { "300 dpi", "600 dpi" }, SelectedIndex = 0 };
        System.Windows.Automation.AutomationProperties.SetName(dpi, "Raster resolution");
        var sign = new CheckBox { Content = "Digitally sign PDF files" };
        var certificates = new ComboBox { IsEnabled = false };
        var certs = new List<X509Certificate2>();
        var calibration = new CheckBox { Content = "Print one calibration sheet with 20 mm marks" };
        var dx = new TextBox { Text = "0" }; var dy = new TextBox { Text = "0" };
        System.Windows.Automation.AutomationProperties.SetName(format, "Output format");
        System.Windows.Automation.AutomationProperties.SetName(certificates, "Signing identity");
        System.Windows.Automation.AutomationProperties.SetName(dx, "Horizontal print offset");
        System.Windows.Automation.AutomationProperties.SetName(dy, "Vertical print offset");
        var printer = new PrintDialog();
        if (print)
        {
            var ticket = printer.PrintTicket;
            ticket.PageOrientation = D.Width > D.Height ? PageOrientation.Landscape : PageOrientation.Portrait;
            ticket.PageMediaSize = new PageMediaSize(Math.Min(D.Width, D.Height) * Render.U, Math.Max(D.Width, D.Height) * Render.U);
            ticket.PageScalingFactor = 100;
            printer.PrintTicket = ticket;
            if (printer.ShowDialog() != true) return;
            var name = printer.PrintQueue.FullName;
            Note(name + "   •   Confirm actual size and matching paper in printer settings.");
            var offsets = Offsets(); if (offsets.TryGetValue(name, out var pair)) { dx.Text = N(pair[0]); dy.Text = N(pair[1]); }
            Note("Horizontal offset in mm (+ right)"); panel.Children.Add(dx);
            Note("Vertical offset in mm (+ down)"); panel.Children.Add(dy); panel.Children.Add(calibration);
        }
        else
        {
            Note("Raster output. For selectable text, CMYK and PDF/X, use Press."); panel.Children.Add(format); panel.Children.Add(dpi); panel.Children.Add(sign); panel.Children.Add(certificates);
            using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser); store.Open(OpenFlags.ReadOnly);
            certs = store.Certificates.Cast<X509Certificate2>().Where(c => c.HasPrivateKey && c.NotBefore <= DateTime.Now && c.NotAfter >= DateTime.Now && c.Extensions.OfType<X509KeyUsageExtension>().All(k => (k.KeyUsages & (X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation)) != 0)).ToList();
            certificates.ItemsSource = certs.Select(c => $"{c.GetNameInfo(X509NameType.SimpleName, false)} • {c.NotAfter:d} • {c.Thumbprint[^8..]}").ToList();
            sign.Checked += (_, _) => certificates.IsEnabled = true; sign.Unchecked += (_, _) => certificates.IsEnabled = false;
            format.SelectionChanged += (_, _) => { sign.IsEnabled = format.SelectedIndex < 2; if (!sign.IsEnabled) sign.IsChecked = false; };
            Note(certs.Count == 0 ? "No current signing certificate in Windows Personal." : "Signing uses your Windows private key. Verify trust in your PDF reader.");
        }
        var go = new Button { Content = "Continue to proof", Style = (Style)FindResource("Primary"), Margin = new Thickness(3, 20, 3, 5) };
        panel.Children.Add(go); int[] rows = [];
        go.Click += (_, _) => Safe(() =>
        {
            if (sign.IsChecked == true && certificates.SelectedIndex < 0) throw new ArgumentException("Choose a signing certificate.");
            Number(dx, -100, 100); Number(dy, -100, 100);
            rows = calibration.IsChecked == true ? [0] : D.OutputRows(range.Text);
            dialog.DialogResult = true;
        });
        if (dialog.ShowDialog() != true) return;
        bool fields = D.Preprinted;
        double x = Number(dx), y = Number(dy);
        bool test = calibration.IsChecked == true;
        if (!test && (!Preflight(rows, x, y) || !Proof(rows, print ? "print" : sign.IsChecked == true ? "signed export" : "export", x, y))) return;
        if (print)
        {

            var offsets = Offsets(); offsets[printer.PrintQueue.FullName] = [x, y];
            Directory.CreateDirectory(Path.GetDirectoryName(Settings)!); File.WriteAllText(Settings, JsonSerializer.Serialize(offsets));
            var queueName = printer.PrintQueue.Name;
            var host = printer.PrintQueue.HostingPrintServer.Name;
            var ticketBytes = printer.PrintTicket.GetXmlStream().ToArray();
            var snapshot = D.Snapshot();
            Job("Print preparation", (stop, report) =>
            {
                using PrintServer server = string.IsNullOrEmpty(host) || host.TrimStart((char)92).Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase) ? new LocalPrintServer() : new PrintServer(host);
                using var queue = server.GetPrintQueue(queueName);
                using var stream = new MemoryStream(ticketBytes);
                var job = new PrintDialog { PrintQueue = queue, PrintTicket = new PrintTicket(stream) };
                stop.ThrowIfCancellationRequested();
                job.PrintDocument(new Pages(snapshot, rows, fields, x, y, test, stop, report), "Certificate Studio");
            });
            return;
        }
        int type = format.SelectedIndex; string dest;
        if (type == 0)
        {
            var box = new SaveFileDialog { FileName = "Certificates.pdf", Filter = "PDF|*.pdf" };
            if (box.ShowDialog(this) != true) return; dest = box.FileName;
        }
        else
        {
            var folder = new OpenFolderDialog(); if (folder.ShowDialog(this) != true) return;
            dest = Path.Combine(folder.FolderName, "Certificates-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N")[..5]);
        }
        Export(D.Snapshot(), rows, fields, type, dest, dpi.SelectedIndex == 1 ? 600 : 300, sign.IsChecked == true ? certs[certificates.SelectedIndex] : null);
    }
    static DrawingGroup CheckedPage(Design design, int r, bool fields)
    {
        var issues = new HashSet<string>(); var group = Render.Draw(design, r, fields, issues);
        if (issues.Count > 0) throw new InvalidOperationException($"Recipient {r + 1} needs attention. " + string.Join(", ", issues));
        return group;
    }
    void Export(Design design, int[] rows, bool fields, int type, string dest, int dpi, X509Certificate2? cert)
    {
        var label = new TextBlock { Text = "Preparing pages…", Margin = new Thickness(10) };
        var bar = new ProgressBar { Minimum = 0, Maximum = rows.Length, Height = 8, Margin = new Thickness(10) };
        var cancel = new Button { Content = "Cancel" };
        var win = new Window { Title = "Export", Owner = this, Width = 410, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = new StackPanel { Margin = new Thickness(20), Children = { label, bar, cancel } } };
        var stop = new CancellationTokenSource(); bool finished = false;
        cancel.Click += (_, _) => stop.Cancel(); win.Closing += (_, e) => { if (!finished) { stop.Cancel(); e.Cancel = true; label.Text = "Cancelling…"; } };
        var thread = new Thread(() =>
        {
            var temp = dest + "." + Guid.NewGuid() + ".tmp"; string message = "Saved to " + dest;
            try
            {
                if (type != 0) Directory.CreateDirectory(temp);
                using var all = new OutputPdf();
                int n = 0;
                foreach (var r in rows)
                {
                    stop.Token.ThrowIfCancellationRequested();
                    var bytes = Render.Encode(design, CheckedPage(design, r, fields), type == 2, dpi);
                    var file = Path.Combine(temp, $"Certificate-{r + 1:D5}");
                    if (type == 0) all.Add(bytes, design.Width, design.Height);
                    else if (type == 1) { using var pdf = new OutputPdf(); pdf.Add(bytes, design.Width, design.Height); pdf.Save(file + ".pdf", cert); }
                    else File.WriteAllBytes(file + (type == 2 ? ".png" : ".jpg"), bytes);
                    int done = ++n; Dispatcher.InvokeAsync(() => { label.Text = $"{done} of {rows.Length} rendered"; bar.Value = done; });
                }
                if (type == 0) all.Save(temp, cert);
                stop.Token.ThrowIfCancellationRequested();
                if (type == 0) File.Move(temp, dest, true); else Directory.Move(temp, dest);
            }
            catch (OperationCanceledException) { message = "Export cancelled."; }
            catch (Exception e) { message = "Export failed. " + e.Message; }
            finally
            {
                try { if (type == 0) File.Delete(temp); else if (Directory.Exists(temp)) Directory.Delete(temp, true); } catch { message += " Check the temporary output at " + temp; }
                Dispatcher.InvokeAsync(() => { finished = true; win.Close(); MessageBox.Show(this, message, "Certificate Studio"); });
                Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
        })
        { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); win.Loaded += (_, _) => thread.Start(); win.ShowDialog();
    }
}
class Pages(Design d, int[] rows, bool fields, double x, double y, bool calibration, CancellationToken stop = default, Action<string>? report = null) : DocumentPaginator
{
    public override bool IsPageCountValid => true;
    public override int PageCount => rows.Length;
    public override Size PageSize { get; set; } = new(d.Width * Render.U, d.Height * Render.U);
    public override IDocumentPaginatorSource Source => null!;
    public override DocumentPage GetPage(int i)
    {
        stop.ThrowIfCancellationRequested();
        report?.Invoke($"Sending {i + 1} of {PageCount}. Sent pages may still print.");
        if (i < 0 || i >= PageCount) return DocumentPage.Missing;
        var visual = new DrawingVisual();
        using (var g = visual.RenderOpen())
        {
            g.PushTransform(new TranslateTransform(x * Render.U, y * Render.U));
            if (calibration)
            {
                var pen = new Pen(Brushes.Black, 1);
                foreach (var a in new[] { 20, d.Width - 20 }) foreach (var b in new[] { 20, d.Height - 20 })
                    {
                        var p = new Point(a * Render.U, b * Render.U);
                        g.DrawLine(pen, p - new Vector(12, 0), p + new Vector(12, 0)); g.DrawLine(pen, p - new Vector(0, 12), p + new Vector(0, 12));
                    }
            }
            else g.DrawDrawing(Render.Draw(d, rows[i], fields, new()));
            g.Pop();
        }
        var box = new Rect(PageSize); return new DocumentPage(visual, PageSize, box, box);
    }
}
