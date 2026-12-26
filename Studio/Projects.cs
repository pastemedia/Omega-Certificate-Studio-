using System.Windows.Threading;
using System.Windows.Controls.Primitives;
using System.Windows.Automation;
namespace Studio;

public partial class Editor
{
    readonly DispatcherTimer live = new() { Interval = TimeSpan.FromMilliseconds(230) };
    void SetupLiveEditing()
    {
        void Schedule(object? sender, RoutedEventArgs e)
        {
            if (refreshing || !IsLoaded) return;
            live.Stop(); live.Start();
        }
        AddHandler(TextBoxBase.TextChangedEvent, new TextChangedEventHandler(Schedule), true);
        foreach (var c in new[] { Bold, Italic, Auto, Locked, Fixed }) c.Click += Schedule;
        Alignment.SelectionChanged += Schedule; FontList.SelectionChanged += Schedule;
        live.Tick += (_, _) =>
        {
            live.Stop();
            try { Commit(); }
            catch (Exception ex) { Status.Text = ex.Message + "   •   Esc resets the input"; Status.SetResourceReference(ForegroundProperty, "Danger"); }
        };
    }
    void Commit(bool updateList = true)
    {
        live.Stop();
        double width = Number(PW, 25, 600), height = Number(PH, 25, 600);
        if (!int.TryParse(First.Text, out int first) || first < 0) throw new ArgumentException("Use a nonnegative first serial number.");
        bool resize = width != D.Width || height != D.Height;
        bool changed = resize || D.Start != first || D.Prefix != Prefix.Text || D.Preprinted != (Only.IsChecked == true);
        Layer? update = null;
        if (L is { } a && (Value.IsEnabled && Value.Text != a.Value || FontList.Text != a.Font || Colour.Text != a.Color || Pt.Text != N(a.Size) || Alignment.SelectedItem as string != a.Align || Bold.IsChecked != a.Bold || Italic.IsChecked != a.Italic || Auto.IsChecked != a.Fit || Fixed.IsChecked != a.Fixed || Locked.IsChecked != a.Locked || LX.Text != N(a.X) || LY.Text != N(a.Y) || LW.Text != N(a.W) || LH.Text != N(a.H) || Angle.Text != N(a.Angle)))
        {
            update = a.Copy();
            if (Value.IsEnabled) update.Value = Value.Text;
            update.Color = Colour.Text; Render.Ink(update.Color);
            if (string.IsNullOrWhiteSpace(FontList.Text)) throw new ArgumentException("Enter a font name.");
            update.Font = FontList.Text; update.Align = Alignment.SelectedItem as string ?? a.Align;
            update.Size = Number(Pt, 1, 500); update.X = Number(LX); update.Y = Number(LY);
            update.W = Number(LW, .1, 1200); update.H = Number(LH, .1, 1200); update.Angle = Number(Angle, -360, 360);
            update.Bold = Bold.IsChecked == true; update.Italic = Italic.IsChecked == true; update.Fit = Auto.IsChecked == true;
            update.Fixed = Fixed.IsChecked == true; update.Locked = Locked.IsChecked == true;
            if (System.Text.Json.JsonSerializer.Serialize(update) == System.Text.Json.JsonSerializer.Serialize(a)) update = null;
        }
        if (!changed && update == null) { if (Status.Text.Contains("Esc resets")) Paint(); return; }
        model.Remember();
        if (resize) fit = true;
        D.Width = width; D.Height = height; D.Prefix = Prefix.Text; D.Start = first; D.Preprinted = Only.IsChecked == true;
        if (update != null)
        {
            D.Layers[index] = update;
            if (updateList && Layers.SelectedItems.Count == 1 && Layers.SelectedIndex == D.Layers.Count - 1 - index)
            {
                refreshing = true;
                Layers.ItemsSource = LayerNames(); Layers.SelectedIndex = D.Layers.Count - 1 - index;
                refreshing = false;
            }
        }
        if (!Title.EndsWith(" *")) Title += " *";
        Paint();
    }

    static string Home => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CertificateStudio");
    static string RecentFile => Path.Combine(Home, "recent.txt");
    static string Drafts => Path.Combine(Home, "Recovery");
    static bool IsDraft(string file) => string.Equals(Path.GetDirectoryName(file), Drafts, StringComparison.OrdinalIgnoreCase);
    static string[] Recent() => File.Exists(RecentFile) ? File.ReadAllLines(RecentFile).Where(File.Exists).Take(8).ToArray() : [];
    static void Track(string path)
    {
        try
        {
            Directory.CreateDirectory(Home);
            File.WriteAllLines(RecentFile, Recent().Prepend(path).Distinct(StringComparer.OrdinalIgnoreCase).Take(8));
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
    string draft = NewDraft();
    static string NewDraft() => Path.Combine(Drafts, Guid.NewGuid() + ".certstudio");
    long recoveredRevision = -1;
    bool writing;
    readonly DispatcherTimer recovery = new() { Interval = TimeSpan.FromSeconds(25) };
    void StartRecovery()
    {
        recovery.Tick += async (_, _) =>
        {
            if (!model.Dirty || writing || model.Revision == recoveredRevision || drag != null || !IsActive) return;
            var snapshot = D.Snapshot(); var version = model.Revision; var target = draft; writing = true;
            try
            {
                Directory.CreateDirectory(Drafts);
                await Task.Run(() => snapshot.Save(target, false));
                if (target == draft) recoveredRevision = version;
                else File.Delete(target);
            }
            catch (Exception ex) { Status.Text = "Recovery paused • " + ex.Message; }
            finally { writing = false; }
        };
        recovery.Start();
    }
    void ClearRecovery()
    {
        string previous = draft; draft = NewDraft(); recoveredRevision = -1;
        try { File.Delete(previous); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
    bool FinishEditing()
    {
        if (!Continue()) return false;
        recovery.Stop(); ClearRecovery(); return true;
    }
    void NewDesign(int id)
    {
        ClearRecovery(); model = new() { D = Templates.Make(id) }; DataContext = model; fit = true; Refresh();
    }
    void SaveTemplate()
    {
        var dest = new SaveFileDialog { FileName = "Template.certstudio", Filter = "Certificate Studio|*.certstudio" };
        if (dest.ShowDialog(this) != true) return;
        if (File.Exists(dest.FileName)) throw new ArgumentException("Use a new name to keep recipient data out of template backups.");
        bool images = false;
        if (D.Layers.Any(l => l.Kind == "Image"))
        {
            var decision = MessageBox.Show(this, "Include all images, including signature pictures? Choose No to remove all artwork. Review any typed personal details separately.", "Template privacy", MessageBoxButton.YesNoCancel, MessageBoxImage.Warning, MessageBoxResult.No);
            if (decision == MessageBoxResult.Cancel) return;
            images = decision == MessageBoxResult.Yes;
        }
        D.Template(images).Save(dest.FileName);
        Status.Text = "Template saved without the recipient list.";
    }

    Window Popup(string title, double width, double height) => new()
    {
        Owner = OwnedWindows.OfType<Window>().FirstOrDefault(w => w.IsActive) ?? this,
        Title = title,
        Width = Math.Min(width, SystemParameters.WorkArea.Width - 20),
        Height = Math.Min(height, SystemParameters.WorkArea.Height - 20),
        WindowStartupLocation = WindowStartupLocation.CenterOwner
    };
    static TextBlock Caption(string label, int size = 14) => new() { Text = label, FontSize = size, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(6), FontWeight = FontWeights.SemiBold };
    Button ActionButton(string text, Action action, bool primary = false)
    {
        var b = new Button { Content = text, Style = (Style)FindResource(primary ? "Primary" : "Action") };
        b.Click += (_, _) => Safe(action); return b;
    }
    void Gallery(bool launch)
    {
        var win = Popup("Certificate Studio   /   Projects", 1030, 720);
        var panel = new DockPanel { Margin = new Thickness(16) };
        var head = new DockPanel();
        head.Children.Add(ActionButton("Open project or backup", () => { var file = Pick("Project|*.certstudio;*.certstudio.bak"); if (file != null && Continue()) { Open(file); win.Close(); } }, true));
        head.Children.Add(ActionButton("New blank", () => { if (Continue()) { NewDesign(12); win.Close(); } }));
        head.Children.Add(ActionButton(launch ? "Start with Achievement" : "Return to editor", win.Close));
        DockPanel.SetDock(head, Dock.Top); panel.Children.Add(head);
        var rail = new StackPanel { Width = 246 };
        void AddFile(string file, string label)
        {
            var b = ActionButton(label, () => { if (Continue()) { Open(file); win.Close(); } });
            b.ToolTip = file; b.HorizontalContentAlignment = HorizontalAlignment.Left; rail.Children.Add(b);
        }
        var drafts = Directory.Exists(Drafts) ? Directory.GetFiles(Drafts, "*.certstudio").Where(f => f != draft).OrderByDescending(File.GetLastWriteTime).ToArray() : [];
        if (drafts.Length > 0)
        {
            rail.Children.Add(Caption("Recover unsaved work", 17));
            foreach (var file in drafts) AddFile(file, File.GetLastWriteTime(file).ToString("g") + "  ·  " + Path.GetFileName(file)[..Math.Min(6, Path.GetFileName(file).Length)]);
            rail.Children.Add(ActionButton("Open recovery folder", () => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Drafts) { UseShellExecute = true })));
        }
        var example = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "Examples", "Press", "Sample.certstudio"));
        if (File.Exists(example))
        {
            rail.Children.Add(Caption("Professional printing", 17));
            rail.Children.Add(ActionButton("Open 4-up demo", () =>
            {
                if (!Continue()) return;
                var demo = Design.Load(example); ClearRecovery();
                model = new() { D = demo }; DataContext = model; fit = true; Refresh(); win.Close();
            }));
        }
        rail.Children.Add(Caption("Recent projects", 17));
        var recent = Recent();
        if (recent.Length == 0) rail.Children.Add(Caption("Saved projects appear here.", 12));
        foreach (var file in recent) AddFile(file, Path.GetFileNameWithoutExtension(file));
        rail.Children.Add(ActionButton("Clear recent list", () => { File.Delete(RecentFile); win.Close(); }));
        var scroll = new ScrollViewer { Content = rail, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        DockPanel.SetDock(scroll, Dock.Left); panel.Children.Add(scroll);
        var gallery = new WrapPanel { Margin = new Thickness(6) };
        for (int i = 0; i < 12; i++)
        {
            int id = i; var preview = new Image { Source = new DrawingImage(Render.Draw(Templates.Make(id), 0, false, new())), Width = 188, Height = 133 };
            var tile = ActionButton(Templates.Names[id], () => { if (Continue()) { NewDesign(id); win.Close(); } });
            AutomationProperties.SetName(tile, Templates.Names[id]);
            tile.Content = new StackPanel { Children = { preview, Caption(Templates.Names[id], 13) } }; gallery.Children.Add(tile);
        }
        panel.Children.Add(new ScrollViewer { Content = gallery, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        win.Content = panel; win.ShowDialog();
    }
}
