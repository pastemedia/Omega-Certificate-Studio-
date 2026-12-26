using System.ComponentModel;
using System.Windows.Automation;
using System.Windows.Data;
using System.Windows.Threading;

namespace Studio;

public partial class Editor
{
    // Run WPF drawing and printer jobs on a separate apartment, keeping the progress UI responsive.
    bool Job(string title, Action<CancellationToken, Action<string>> work, bool cancellable = true)
    {
        var label = Caption("Preparing…");
        var win = Popup(title, 455, 185);
        using var stop = new CancellationTokenSource();
        bool finished = false;
        var cancel = ActionButton("Cancel", () => stop.Cancel());
        if (!cancellable) cancel.Visibility = Visibility.Collapsed;
        win.Closing += (_, e) => { if (!finished) { e.Cancel = true; if (cancellable) stop.Cancel(); } };
        using var subscription = stop.Token.Register(() => { cancel.IsEnabled = false; label.Text = "Cancelling…"; });
        win.Content = new StackPanel { Margin = new Thickness(15), Children = { label, new ProgressBar { Height = 6, IsIndeterminate = true, Margin = new Thickness(6) }, cancel } };
        Exception? error = null;
        var worker = new Thread(() =>
        {
            try
            {
                work(stop.Token, s => Dispatcher.InvokeAsync(() => { if (!finished && !stop.IsCancellationRequested) label.Text = s; }));
            }
            catch (Exception ex) { error = ex; }
            finally
            {
                Dispatcher.InvokeAsync(() => { finished = true; win.Close(); });
                Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
        })
        { IsBackground = true };
        worker.SetApartmentState(ApartmentState.STA);
        win.ContentRendered += (_, _) => { if (worker.ThreadState.HasFlag(ThreadState.Unstarted)) worker.Start(); };
        win.ShowDialog();
        if (stop.IsCancellationRequested) { Status.Text = title + " cancelled"; return false; }
        if (error != null) throw new InvalidOperationException(error.Message, error);
        return true;
    }
    void ImportRoster()
    {
        if (Pick("Recipient list|*.xlsx;*.csv") is not string file) return;
        Design? imported = null;
        if (!Job("Import recipients", (stop, progress) =>
        {
            progress("Reading " + Path.GetFileName(file)); imported = Design.Import(file, stop);
        })) return;
        var proposed = D.Snapshot(); proposed.ReplaceRoster(imported!);
        ReviewRows(proposed, true);
    }
    public sealed class Recipient : INotifyPropertyChanged
    {
        public int Index { get; init; }
        public int No => Index + 1;
        public int Line { get; init; }
        public string Serial { get; init; } = "";
        public string State { get; init; } = "";
        public string[] Cells { get; init; } = [];
        public string Search { get; init; } = "";
        bool selected;
        public bool Selected
        {
            get => selected;
            set { if (value == selected) return; selected = value; PropertyChanged?.Invoke(this, new(nameof(Selected))); }
        }
        public event PropertyChangedEventHandler? PropertyChanged;
    }
    void ReviewRows(Design target, bool importing)
    {
        if (target.Rows.Count == 0) throw new ArgumentException("Import an Excel or CSV list first.");
        var window = Popup("Review recipients", 960, 630);
        var panel = new DockPanel { Margin = new Thickness(15) };
        var top = new StackPanel(); DockPanel.SetDock(top, Dock.Top); panel.Children.Add(top);
        var footer = new WrapPanel(); DockPanel.SetDock(footer, Dock.Bottom); panel.Children.Add(footer);
        var keys = target.Rows[0].Keys.ToArray();
        var entries = target.Rows.Select((r, i) => new Recipient
        {
            Index = i,
            Line = target.SourceLines.ElementAtOrDefault(i),
            State = target.Hidden.Contains(i) ? "Hidden" : "",
            Serial = target.Serial(i),
            Selected = !target.Excluded.Contains(i),
            Cells = keys.Select(k => r.GetValueOrDefault(k, "")).ToArray(),
            Search = string.Join(" ", r.Values) + " " + target.Serial(i) + " " + (i + 1)
        }).ToList();
        var summary = Caption("", 16);
        top.Children.Add(summary);
        if (target.Hidden.Count > 0)
        {
            var warning = Caption($"Excel hid {target.Hidden.Count} recipient(s). Only tick hidden rows if you intend to issue them.", 13);
            warning.SetResourceReference(TextBlock.ForegroundProperty, "Danger");
            top.Children.Add(warning);
        }
        top.Children.Add(Caption("Search by name, serial or any column. Bulk selection skips hidden rows. Unchecked rows remain in the project.", 12));
        var search = new TextBox(); AutomationProperties.SetName(search, "Search recipients"); top.Children.Add(search);
        var list = new ListView { ItemsSource = entries, SelectionMode = SelectionMode.Single };
        AutomationProperties.SetName(list, "Recipient list");
        var grid = new GridView(); list.View = grid;
        var check = new FrameworkElementFactory(typeof(CheckBox));
        check.SetBinding(CheckBox.IsCheckedProperty, new Binding("Selected") { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
        check.SetBinding(AutomationProperties.NameProperty, new Binding("Serial") { StringFormat = "Include {0}" });
        grid.Columns.Add(new GridViewColumn { Header = "Issue", CellTemplate = new DataTemplate { VisualTree = check }, Width = 58 });
        void Column(string title, string property, double width) => grid.Columns.Add(new GridViewColumn { Header = title, DisplayMemberBinding = new Binding(property), Width = width });
        Column("No.", "No", 58); Column("Source", "Line", 65); Column("Excel", "State", 75); Column("Serial", "Serial", 110);
        for (int k = 0; k < keys.Length; k++) Column(keys[k], $"Cells[{k}]", 164);
        panel.Children.Add(list);
        var view = CollectionViewSource.GetDefaultView(entries);
        bool bulk = false;
        void Update()
        {
            summary.Text = $"{target.Sheet}   •   {entries.Count} rows   •   {target.Hidden.Count} hidden   •   {entries.Count(e => e.Selected)} selected   •   {list.Items.Count} shown";
        }
        foreach (var entry in entries) entry.PropertyChanged += (_, _) => { if (!bulk) Update(); };
        search.TextChanged += (_, _) =>
        {
            view.Filter = o => ((Recipient)o).Search.Contains(search.Text.Trim(), StringComparison.CurrentCultureIgnoreCase);
            Update();
        };
        void SelectShown(bool yes)
        {
            bulk = true;
            foreach (Recipient e in list.Items) if (!yes || e.State == "") e.Selected = yes;
            bulk = false; Update();
        }
        footer.Children.Add(ActionButton("Select visible matches", () => SelectShown(true)));
        footer.Children.Add(ActionButton("Uncheck matches", () => SelectShown(false)));
        footer.Children.Add(ActionButton("Cancel", window.Close));
        footer.Children.Add(ActionButton(importing ? "Import list" : "Use selection", () =>
        {
            if (entries.Any(e => e.State != "" && e.Selected) && MessageBox.Show(window, "Include checked hidden recipients in output?", "Hidden rows", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            var excluded = entries.Where(e => !e.Selected).Select(e => e.Index).ToHashSet();
            if (importing || !excluded.SetEquals(D.Excluded))
            {
                model.Remember();
                if (importing) D.ReplaceRoster(target);
                D.Excluded = excluded;
            }
            row = list.SelectedItem is Recipient selected && selected.Selected ? selected.Index : D.SelectedRows().FirstOrDefault();
            window.DialogResult = true;
        }, true));
        Update(); window.Content = panel;
        if (window.ShowDialog() == true) Refresh();
    }
    bool Preflight(int[] rows, double x = 0, double y = 0, bool standalone = false)
    {
        if (rows.Length == 0) throw new ArgumentException("Select at least one recipient in Review recipients.");
        var d = D.Snapshot();
        var layout = d.CheckLayout(d.Preprinted, x, y).ToArray();
        bool canBleed = layout.Length > 0 && layout.All(i => i.EndsWith("crosses the paper edge."));
        var issues = new List<string>();
        if (!Job("Check certificates", (stop, progress) =>
        {
            for (int i = 0; i < rows.Length; i++)
            {
                stop.ThrowIfCancellationRequested();
                int r = rows[i];
                if (i % 10 == 0) progress($"Checking {i + 1} of {rows.Length}");
                var errors = new HashSet<string>();
                try { Render.Draw(d, r, d.Preprinted, errors); }
                catch (Exception ex) { errors.Add(ex.Message); }
                if (errors.Count > 0) issues.Add($"Recipient {r + 1}  ·  {d.Serial(r)}  —  " + string.Join(", ", errors));
            }
        })) return false;
        if (layout.Length == 0 && issues.Count == 0)
        {
            if (standalone) MessageBox.Show(this, $"Checked {rows.Length} certificates. No layout or data errors found.", "Preflight");
            return true;
        }
        var win = Popup("Check before output", 700, 460);
        var panel = new DockPanel { Margin = new Thickness(16) };
        var title = Caption($"{layout.Length} layout warnings  •  {issues.Count} affected recipients");
        DockPanel.SetDock(title, Dock.Top); panel.Children.Add(title);
        var footer = new WrapPanel(); DockPanel.SetDock(footer, Dock.Bottom); panel.Children.Add(footer);
        footer.Children.Add(ActionButton("Back to editor", win.Close));
        if (!standalone && canBleed && issues.Count == 0)
            footer.Children.Add(ActionButton("Allow intentional clipping for this job", () => win.DialogResult = true));
        panel.Children.Add(new TextBox { Text = string.Join(Environment.NewLine, layout.Concat(issues)), TextWrapping = TextWrapping.Wrap, IsReadOnly = true, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        win.Content = panel; return win.ShowDialog() == true;
    }
    bool Proof(int[] rows, string action, double dx, double dy)
    {
        var window = Popup("Final proof", 800, 650);
        var panel = new DockPanel { Margin = new Thickness(12) };
        var header = Caption($"{action}  •  {rows.Length} selected  •  {(D.Preprinted ? "Preprinted paper" : "Full design")}  •  {rows.Count(D.Hidden.Contains)} hidden included", 16);
        DockPanel.SetDock(header, Dock.Top); panel.Children.Add(header);
        var list = new ComboBox { ItemsSource = rows.Select(r => $"{r + 1}   {D.Serial(r)}   " + (D.Rows.Count == 0 ? "" : D.Rows[r].GetValueOrDefault("FullName", D.Rows[r].Values.FirstOrDefault() ?? ""))).ToList() };
        AutomationProperties.SetName(list, "Proof recipient"); DockPanel.SetDock(list, Dock.Top); panel.Children.Add(list);
        var controls = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center }; DockPanel.SetDock(controls, Dock.Bottom); panel.Children.Add(controls);
        var image = new Image { Margin = new Thickness(12) };
        list.SelectionChanged += (_, _) =>
        {
            if (list.SelectedIndex < 0) return;
            var paper = new Rect(0, 0, D.Width * Render.U, D.Height * Render.U);
            var drawing = new DrawingGroup();
            using (var g = drawing.Open())
            {
                g.PushClip(new RectangleGeometry(paper)); g.DrawRectangle(Brushes.White, null, paper);
                g.PushTransform(new TranslateTransform(dx * Render.U, dy * Render.U));
                g.DrawDrawing(Render.Draw(D, rows[list.SelectedIndex], D.Preprinted, new()));
                g.Pop(); g.Pop();
            }
            image.Source = new DrawingImage(drawing);
        };
        list.SelectedIndex = 0; panel.Children.Add(image);
        controls.Children.Add(ActionButton("Previous", () => list.SelectedIndex = Math.Max(0, list.SelectedIndex - 1)));
        controls.Children.Add(ActionButton("Next", () => list.SelectedIndex = Math.Min(rows.Length - 1, list.SelectedIndex + 1)));
        controls.Children.Add(ActionButton("Cancel", window.Close));
        controls.Children.Add(ActionButton("Confirm " + action, () => window.DialogResult = true, true));
        window.Content = panel; return window.ShowDialog() == true;
    }
}
