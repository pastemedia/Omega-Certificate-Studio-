using System.Windows.Controls.Primitives;
using System.Windows.Shapes;
using System.ComponentModel;
using Path = System.IO.Path;
namespace Studio;

public class EditorState
{
    public Design D = Templates.Make(0);
    public readonly Stack<Design> Undo = new(), Redo = new();
    public int Selected = -1, Row;
    public bool Dirty;
    public long Revision;
    public string? FileName;
    public Layer? Current => D.Layers.ElementAtOrDefault(Selected);
    public void Remember() { Undo.Push(D.Snapshot()); Redo.Clear(); Dirty = true; Revision++; }
    public void History(bool back)
    {
        var source = back ? Undo : Redo; if (!source.TryPop(out var item)) return;
        (back ? Redo : Undo).Push(D); D = item; Selected = -1; Row = 0; Dirty = true; Revision++;
    }
}
public partial class Editor : Window
{
    EditorState model = new();
    Design D => model.D;
    Layer? L => model.Current;
    int index { get => model.Selected; set => model.Selected = value; }
    int row { get => model.Row; set => model.Row = value; }
    double zoom = 1;
    const double pad = 34;
    double factor => zoom * Render.U;
    bool refreshing, fit = true;
    public Editor()
    {
        InitializeComponent(); DataContext = model;
        UpdateModeLabel();
        ArrangeChoice.ItemsSource = new[] { "Align left", "Centre horizontally", "Align right", "Align top", "Centre vertically", "Align bottom", "Space horizontally", "Space vertically" };
        ArrangeChoice.SelectedIndex = 1;
        SetupLiveEditing();
        Paper.ItemsSource = new[] { "A4", "A3", "Letter", "Legal", "Custom" };
        Alignment.ItemsSource = new[] { "Left", "Center", "Right" };
        FontList.ItemsSource = Fonts.SystemFontFamilies.Select(f => f.Source).Order().ToList();
        Loaded += (_, _) =>
        {
            Refresh();
            var args = Environment.GetCommandLineArgs();
            if (args.Length == 2 && args[1] == "--self-test") { SmokeTest(); return; }
            if (args.Length > 1) Safe(() => Open(args[1]));
            else Safe(() => Gallery(true));
            StartRecovery();
        };
    }
    void UpdateModeLabel()
    {
        bool dark = ((App)Application.Current).Dark;
        ModeText.Text = dark ? "Light mode" : "Dark mode";
        Sun.Visibility = dark ? Visibility.Visible : Visibility.Collapsed;
        Moon.Visibility = dark ? Visibility.Collapsed : Visibility.Visible;
        System.Windows.Automation.AutomationProperties.SetName(ModeButton, ModeText.Text);
    }

    void ToggleAppearance(object sender, RoutedEventArgs e)
    {
        var app = (App)Application.Current;
        app.SetAppearance(!app.Dark, persist: true);
        UpdateModeLabel();
        Paint();
    }

    void Safe(Action action) { try { action(); } catch (Exception e) { MessageBox.Show(this, e.Message, "Certificate Studio", MessageBoxButton.OK, MessageBoxImage.Warning); } }
    static string N(double x) => x.ToString("0.###", CultureInfo.CurrentCulture);
    static double Number(TextBox t, double min = -1200, double max = 1200)
    {
        if (!double.TryParse(t.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out double v) || !double.IsFinite(v) || v < min || v > max) throw new ArgumentException($"Enter a number from {min} to {max} in {t.Name}.");
        return v;
    }
    void Refresh()
    {
        refreshing = true;
        Title = "Certificate Studio  •  " + (model.FileName == null ? "Untitled" : Path.GetFileName(model.FileName)) + (model.Dirty ? " *" : "");
        PW.Text = N(D.Width); PH.Text = N(D.Height); Prefix.Text = D.Prefix; First.Text = D.Start.ToString();
        Only.IsChecked = D.Preprinted;
        RosterButton.Content = D.Rows.Count == 0 ? "Review recipients" : $"Review recipients  ·  {D.SelectedRows().Length}/{D.Rows.Count}";
        Paper.SelectedIndex = 4;
        Fields.ItemsSource = (D.Rows.FirstOrDefault()?.Keys.AsEnumerable() ?? Enumerable.Empty<string>()).Append("Serial").ToList(); Fields.SelectedIndex = 0;
        Layers.ItemsSource = LayerNames();
        Layers.SelectedIndex = index < 0 ? -1 : D.Layers.Count - 1 - index;
        if (Layers.SelectedItem != null) Layers.ScrollIntoView(Layers.SelectedItem);
        InspectSelection();
    }
    void InspectSelection()
    {
        refreshing = true;
        Inspector.IsEnabled = L != null && Layers.SelectedItems.Count == 1;
        var a = L ?? new Layer(); Value.IsEnabled = a.Kind is "Text" or "QR"; Value.Text = Value.IsEnabled ? a.Value : "";
        FontList.Text = a.Font; Pt.Text = N(a.Size); Alignment.SelectedItem = a.Align; Colour.Text = a.Color;
        Bold.IsChecked = a.Bold; Italic.IsChecked = a.Italic; Auto.IsChecked = a.Fit; Fixed.IsChecked = a.Fixed; Locked.IsChecked = a.Locked;
        Coords(a); refreshing = false; Paint();
    }
    void Coords(Layer a) { LX.Text = N(a.X); LY.Text = N(a.Y); LW.Text = N(a.W); LH.Text = N(a.H); Angle.Text = N(a.Angle); }
    List<string> LayerNames() => D.Layers.Select((l, i) => $"{i + 1}   {(l.Locked ? "• " : "")}{(l.Kind is "Text" or "QR" ? l.Value.Replace("\n", " ") : l.Kind == "Photo" ? "Photo · " + l.Value : l.Kind)}").Reverse().ToList();
    void Choose(object s, SelectionChangedEventArgs e)
    {
        if (refreshing) return;
        int target = Layers.SelectedIndex < 0 ? -1 : D.Layers.Count - 1 - Layers.SelectedIndex;
        try
        {
            Commit(false); index = target; InspectSelection();
        }
        catch (Exception error)
        {
            refreshing = true; Layers.SelectedIndex = index < 0 ? -1 : D.Layers.Count - 1 - index;
            MessageBox.Show(this, error.Message);
        }
        finally { refreshing = false; }
    }
    void Resized(object s, SizeChangedEventArgs e) { if (IsLoaded) Paint(); }
    void ModeChanged(object s, RoutedEventArgs e) => Safe(() => { Commit(); Paint(); });
    void PaperChanged(object s, SelectionChangedEventArgs e)
    {
        if (refreshing || Paper.SelectedIndex is < 0 or > 3) return;
        var (w, h) = new[] { (297d, 210d), (420, 297), (279.4, 215.9), (355.6, 215.9) }[Paper.SelectedIndex];
        PW.Text = N(w); PH.Text = N(h);
    }
    void Paint()
    {
        if (!IsLoaded) return;
        if (fit) zoom = Math.Clamp(Math.Min((Workspace.ActualWidth - 80) / (D.Width * Render.U), (Workspace.ActualHeight - 80) / (D.Height * Render.U)), .08, 3);
        ZoomLabel.Content = $"{zoom:P0}";
        Board.Children.Clear(); Board.Width = D.Width * factor + 2 * pad; Board.Height = D.Height * factor + 2 * pad;
        var errors = new HashSet<string>();
        foreach (var warning in D.CheckLayout(D.Preprinted)) errors.Add(warning);
        var visual = new DrawingGroup();
        using (var g = visual.Open())
        {
            g.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, Board.Width, Board.Height));
            g.PushTransform(new TranslateTransform(pad, pad));
            var pen = new Pen((Brush)FindResource("Muted"), 1);
            for (int axis = 0; axis < 2; axis++)
            {
                int step = factor < 1 ? 50 : factor < 2.8 ? 20 : 10;
                for (int k = 0; k <= (axis == 0 ? D.Width : D.Height); k += step)
                {
                    double v = k * factor;
                    g.DrawLine(pen, axis == 0 ? new(v, -5) : new(-5, v), axis == 0 ? new(v, 0) : new(0, v));
                    g.DrawText(Render.Text(k.ToString(), "Segoe UI", 10, (Brush)FindResource("Muted")), axis == 0 ? new(v - 4, -21) : new(-27, v - 7));
                }
            }
            g.PushTransform(new ScaleTransform(zoom, zoom));
            try { g.DrawDrawing(Render.Draw(D, row, Only.IsChecked == true, errors)); } catch (Exception e) { errors.Add(e.Message); }
            g.Pop();
            foreach (var name in Layers.SelectedItems.Cast<string>())
            {
                var selected = D.Layers.Count - 1 - Layers.Items.IndexOf(name);
                if (selected < 0 || selected >= D.Layers.Count) continue;
                var l = D.Layers[selected];
                if (D.Preprinted && l.Fixed) continue;
                g.PushTransform(new RotateTransform(l.Angle, (l.X + l.W / 2) * factor, (l.Y + l.H / 2) * factor));
                var r = new Rect(l.X * factor, l.Y * factor, l.W * factor, l.H * factor);
                var blue = new Pen((Brush)FindResource("Link"), 1.5);
                g.DrawRectangle(null, blue, r); g.DrawRectangle((Brush)FindResource("Surface"), blue, new Rect(r.Right - 5, r.Bottom - 5, 10, 10));
                g.Pop();
            }
            g.Pop();
        }
        Board.Children.Add(new Image { Source = new DrawingImage(visual), Width = Board.Width, Height = Board.Height, IsHitTestVisible = false });
        Status.SetResourceReference(TextBlock.ForegroundProperty, errors.Count > 0 ? "Danger" : "Muted");
        Status.Text = errors.Count > 0 ? "Check design • " + string.Join(", ", errors) : $"{N(D.Width)} × {N(D.Height)} mm    •    " + D.Serial(row) + (Only.IsChecked == true ? "    •    Preprinted" : "");
        Status.ToolTip = Status.Text;
        Position.Text = $"Recipient {row + 1} of {Math.Max(1, D.Rows.Count)}" + (D.Excluded.Contains(row) ? "  •  unchecked" : "");
    }
    Point origin;
    Layer? drag;
    bool sizing;
    Point PagePoint(MouseEventArgs e) { var p = e.GetPosition(Board); return new((p.X - pad) / factor, (p.Y - pad) / factor); }
    static Point Local(Point p, Layer a) => new RotateTransform(-a.Angle, a.X + a.W / 2, a.Y + a.H / 2).Transform(p);
    void Down(object s, MouseButtonEventArgs e)
    {
        try { Commit(); } catch (Exception error) { MessageBox.Show(error.Message); return; }
        Board.Focus(); origin = PagePoint(e); sizing = false;
        bool Hit(Layer l)
        {
            if (l.Locked || Only.IsChecked == true && l.Fixed) return false;
            var p = Local(origin, l); sizing = (p - new Point(l.X + l.W, l.Y + l.H)).Length < 9 / factor;
            return sizing || new Rect(l.X, l.Y, l.W, l.H).Contains(p);
        }
        if (L == null || !Hit(L)) index = D.Layers.FindLastIndex(Hit);
        dragging = false; drag = L?.Copy(); if (drag != null) Board.CaptureMouse();
        Refresh();
    }
    bool dragging;
    void MoveLayer(object s, MouseEventArgs e)
    {
        if (drag == null || L == null || e.LeftButton != MouseButtonState.Pressed) return;
        var delta = PagePoint(e) - origin;
        if (!dragging && delta.Length * factor < 3) return;
        var candidate = L.Copy();
        double R(double x) => Snap.IsChecked == true ? Math.Round(x) : x;
        if (sizing)
        {
            var v = Local(PagePoint(e), drag) - Local(origin, drag);
            candidate.W = Math.Clamp(R(drag.W + v.X), 1, 1200); candidate.H = Math.Clamp(R(drag.H + v.Y), 1, 1200);
        }
        else
        {
            candidate.X = Math.Clamp(R(drag.X + delta.X), -candidate.W, D.Width); candidate.Y = Math.Clamp(R(drag.Y + delta.Y), -candidate.H, D.Height);
            if (Snap.IsChecked == true)
            {
                if (Math.Abs(candidate.X + candidate.W / 2 - D.Width / 2) < 1.5) candidate.X = (D.Width - candidate.W) / 2;
                if (Math.Abs(candidate.Y + candidate.H / 2 - D.Height / 2) < 1.5) candidate.Y = (D.Height - candidate.H) / 2;
            }
        }
        if ((L.X, L.Y, L.W, L.H) == (candidate.X, candidate.Y, candidate.W, candidate.H)) return;
        if (!dragging) { model.Remember(); dragging = true; }
        D.Layers[index] = candidate;
        refreshing = true; Coords(candidate); refreshing = false; Paint();

    }
    void Up(object s, MouseButtonEventArgs e) { drag = null; Board.ReleaseMouseCapture(); }
    bool Continue()
    {
        Commit();
        if (!model.Dirty) return true;
        var answer = MessageBox.Show(this, "Save the current project first?", "Certificate Studio", MessageBoxButton.YesNoCancel);
        return answer == MessageBoxResult.No || answer == MessageBoxResult.Yes && Save(false);
    }
    void ClosingEditor(object? sender, CancelEventArgs e) { e.Cancel = true; Safe(() => e.Cancel = !FinishEditing()); }
    bool Save(bool choose)
    {
        var path = model.FileName;
        if (path == null || choose)
        {
            var box = new SaveFileDialog { Filter = "Certificate Studio|*.certstudio", DefaultExt = ".certstudio" }; if (box.ShowDialog(this) != true) return false; path = box.FileName;
        }
        var snapshot = D.Snapshot();
        if (!Job("Save project", (stop, progress) => { progress("Verifying artwork and saving…"); snapshot.Save(path, true, stop); }, false)) return false;
        Track(path); ClearRecovery(); model.FileName = path; model.Dirty = false; Refresh(); return true;
    }
    void Open(string path)
    {
        Design? loaded = null;
        if (!Job("Open project", (stop, progress) => { progress("Reading project and artwork…"); loaded = Design.Load(path); })) return;
        var design = loaded!;
        Render.Draw(design, 0, false, new());
        bool copy = path.EndsWith(".bak", StringComparison.OrdinalIgnoreCase) || IsDraft(path);
        ClearRecovery();
        model = new() { D = design, FileName = copy ? null : path, Dirty = copy }; DataContext = model;
        if (!copy) Track(path);
        fit = true; Refresh();
    }
    string? Pick(string filter) { var box = new OpenFileDialog { Filter = filter }; return box.ShowDialog(this) == true ? box.FileName : null; }
    void Command(object sender, RoutedEventArgs e) { if (e.OriginalSource is Button { Tag: string tag }) Safe(() => Run(tag)); }
    void Keys(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { live.Stop(); Refresh(); Board.Focus(); e.Handled = true; return; }
        bool ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        if (ctrl && e.Key == Key.L) { Layers.Focus(); e.Handled = true; return; }
        if (e.Key == Key.F6)
        {
            if (Board.IsKeyboardFocusWithin) Layers.Focus();
            else if (Layers.IsKeyboardFocusWithin && Inspector.IsEnabled) LX.Focus();
            else Board.Focus();
            e.Handled = true; return;
        }
        if (e.OriginalSource is TextBox && ((!ctrl && e.Key != Key.F5) || e.Key is Key.Z or Key.Y)) return;
        string? tag = ctrl ? e.Key switch { Key.S => Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? "SaveAs" : "Save", Key.G => "Gallery", Key.R => "Review", Key.E => "Export", Key.I => "Import", Key.F5 => "Check", Key.O => "Open", Key.P => Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? "Press" : "Print", Key.N => "New", Key.Z => "Undo", Key.Y => "Redo", Key.D => "Duplicate", Key.Enter => "Apply", _ => null } : e.Key switch { Key.Delete when Board.IsKeyboardFocusWithin || Layers.IsKeyboardFocusWithin => "Delete", Key.F5 => "Preview", _ => null };
        if (tag != null) { e.Handled = true; Safe(() => Run(tag)); }
        else if (Board.IsKeyboardFocusWithin && L is { Locked: false } l && e.Key is Key.Left or Key.Right or Key.Up or Key.Down)
        {
            model.Remember(); double step = ctrl ? .1 : 1;
            l.X += e.Key == Key.Left ? -step : e.Key == Key.Right ? step : 0; l.Y += e.Key == Key.Up ? -step : e.Key == Key.Down ? step : 0; Refresh(); e.Handled = true;
        }
    }
    void Run(string tag)
    {
        Commit();
        if (Layers.SelectedItems.Count > 1 && tag is "Delete" or "Duplicate" or "Lower" or "Raise")
            throw new ArgumentException("Select a single layer for this command.");
        switch (tag)
        {
            case "New":

                if (!Continue()) return;
                NewDesign(12); return;
            case "Save": case "SaveAs": Save(tag == "SaveAs"); return;
            case "Open": if (Pick("Certificate Studio projects and backups|*.certstudio;*.certstudio.bak") is string path && Continue()) Open(path); return;
            case "Undo": case "Redo": model.History(tag == "Undo"); break;
            case "Prev": case "Next": row = Math.Clamp(row + (tag == "Next" ? 1 : -1), 0, Math.Max(0, D.Rows.Count - 1)); Paint(); return;
            case "Plus": case "Minus": case "Fit": fit = tag == "Fit"; zoom = Math.Clamp(zoom * (tag == "Plus" ? 1.2 : 1 / 1.2), .08, 4); Paint(); return;
            case "Swap": (PW.Text, PH.Text) = (PH.Text, PW.Text); Commit(); break;
            case "Apply": break;
            case "Gallery": Gallery(false); return;
            case "TemplateCopy": SaveTemplate(); return;
            case "Import": ImportRoster(); return;
            case "Review": ReviewRows(D, false); return;
            case "Press": Press(); return;
            case "Photos": LinkPhotos(); return;
            case "Check": Preflight(D.SelectedRows(), 0, 0, true); return;
            case "Arrange":
                var indices = Layers.SelectedItems.Cast<string>().Select(name => D.Layers.Count - 1 - Layers.Items.IndexOf(name)).ToArray();
                var arranged = D.Snapshot(); arranged.Arrange(indices, ArrangeChoice.SelectedIndex);
                model.Remember(); model.D = arranged; break;
            case "Delete" when L != null: model.Remember(); D.Layers.RemoveAt(index); index = -1; break;
            case "Duplicate" when L != null: var clone = L.Copy(); clone.X += 3; clone.Y += 3; model.Remember(); D.Layers.Add(clone); index = D.Layers.Count - 1; break;
            case "Raise" or "Lower" when L != null:
                int next = Math.Clamp(index + (tag == "Raise" ? 1 : -1), 0, D.Layers.Count - 1); model.Remember(); (D.Layers[index], D.Layers[next]) = (D.Layers[next], D.Layers[index]); index = next; break;
            case "Text" or "Image" or "Backdrop" or "QR" or "Field" or "Rectangle" or "Ellipse" or "Border":
                var item = new Layer { Kind = tag == "Field" ? "Text" : tag, Value = tag == "Field" ? "{{" + Fields.SelectedItem + "}}" : tag == "QR" ? "{{Serial}}" : "Your text" };
                if (item.Kind != "Text") item.W = item.H = 32;
                if (tag is "Image" or "Backdrop")
                {
                    if (Pick("Artwork|*.png;*.jpg;*.jpeg;*.bmp;*.tif;*.tiff") is not string file) return;
                    var bytes = File.ReadAllBytes(file); var image = Render.Bitmap(bytes);
                    item.Kind = "Image"; item.Value = Guid.NewGuid().ToString(); item.W = Math.Min(D.Width, 32d * image.PixelWidth / image.PixelHeight);
                    D.Assets[item.Value] = bytes;
                }
                item.X = (D.Width - item.W) / 2; item.Y = (D.Height - item.H) / 2;
                model.Remember();
                if (tag == "Backdrop")
                {
                    item.X = item.Y = 0; item.W = D.Width; item.H = D.Height; item.Fixed = item.Locked = true;
                    index = D.Layers.FindLastIndex(l => l.Fixed) + 1; D.Layers.Insert(index, item);
                }
                else { D.Layers.Add(item); index = D.Layers.Count - 1; }
                break;
            case "Preview": Preview(); return;
            case "Print": case "Export": Output(tag == "Print"); return;
            default: return;
        }
        Refresh();
    }
}
