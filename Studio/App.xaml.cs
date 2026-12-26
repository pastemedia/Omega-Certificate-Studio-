namespace Studio;

public partial class App : Application
{
    static readonly string Preference = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "CertificateStudio", "appearance.txt");

    ResourceDictionary? palette;
    public bool Dark { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        bool dark = false;
        try { dark = File.ReadAllText(Preference).Trim() == "dark"; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        SetAppearance(dark);
        base.OnStartup(e);
    }

    public void SetAppearance(bool dark, bool persist = false)
    {
        var name = dark ? "dark" : "light";
        var next = new ResourceDictionary
        {
            Source = new Uri($"/CertificateStudio;component/Themes/{name}.xaml", UriKind.Relative)
        };
#pragma warning disable WPF0001
        ThemeMode = dark ? System.Windows.ThemeMode.Dark : System.Windows.ThemeMode.Light;
#pragma warning restore WPF0001
        var dictionaries = Resources.MergedDictionaries;
        dictionaries.Add(next);
        if (palette != null) dictionaries.Remove(palette);
        palette = next;
        Dark = dark;
        if (!persist) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Preference)!);
            File.WriteAllText(Preference, name);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show("The mode changed for this session. Unable to save your preference. " + ex.Message,
                "Certificate Studio");
        }
    }
}
