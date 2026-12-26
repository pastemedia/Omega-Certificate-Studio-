public static class Templates
{
    public static readonly string[] Names = ["Achievement", "Participation", "Appreciation", "Course Completion", "Academic Excellence", "Sports Merit", "Training", "Volunteer Service", "Recognition", "Graduation", "Leadership", "Attendance", "Blank"];
    public static Design Make(int i)
    {
        var d = new Design(); if (i == 12) return d;
        d.Rows.Add(new() { { "FullName", "Avery Morgan" }, { "Course", "Creative Leadership Workshop" }, { "Date", "15 June 2026" } });
        var ink = new[] { "#162D48", "#145752", "#6D243C", "#343156", "#1E394B", "#183A72", "#254441", "#5B354A", "#262E41", "#233C59", "#203B38", "#383562" }[i];
        var gold = new[] { "#B08438", "#BA834A", "#B09352", "#967CBE", "#338185", "#CE622E", "#B99046", "#A66356", "#A37C3B", "#B58749", "#AF7E38", "#447C93" }[i];
        void Box(string kind, double x, double y, double w, double h, string color, double angle = 0) => d.Layers.Add(new() { Kind = kind, X = x, Y = y, W = w, H = h, Color = color, Angle = angle, Fixed = true, Locked = true });
        void Label(string s, double x, double y, double w, double h, double pt, string col, bool serif = false, bool bold = false, bool italic = false) => d.Layers.Add(new() { Value = s, X = x, Y = y, W = w, H = h, Size = pt, Color = col, Font = serif ? "Georgia" : "Segoe UI", Bold = bold, Italic = italic, Fixed = !s.Contains("{{") });
        Box("Rectangle", 0, 0, 297, 210, i % 3 == 0 ? "#FFFCF4" : "#FFFFFF");
        switch (i % 4)
        {
            case 0:
                Box("Border", 7, 7, 283, 196, ink); Box("Border", 9, 9, 279, 192, gold);
                foreach (var x in new[] { 9, 276 }) foreach (var y in new[] { 9, 189 }) Box("Rectangle", x, y, 12, 12, ink, 45); break;
            case 1: Box("Rectangle", 0, 0, 15, 210, ink); Box("Rectangle", 17, 0, 2, 210, gold); Box("Rectangle", 278, 0, 19, 210, ink); break;
            case 2: Box("Rectangle", 0, 0, 297, 10, ink); Box("Rectangle", 0, 200, 297, 10, ink); Box("Border", 6, 6, 285, 198, gold); break;
            case 3: Box("Border", 6, 6, 285, 198, gold); foreach (var x in new[] { 6, 259 }) foreach (var y in new[] { 6, 194 }) Box("Rectangle", x, y, 32, 10, ink); break;
        }
        Box("Ellipse", 141, 15, 15, 15, gold); Box("Ellipse", 142, 16, 13, 13, ink);
        Label("✦", 141, 15, 15, 15, 23, "#FFFFFF");
        Label("N O R T H F I E L D    A C A D E M Y", 45, 31, 207, 8, 11, ink, false, true);
        Label("CERTIFICATE", 28, 41, 241, 25, 48, ink, i % 2 == 0, true);
        Label("OF  " + Names[i].ToUpperInvariant(), 34, 66, 229, 12, 19, gold, false, true);
        Label("Proudly presented to", 35, 83, 227, 10, 15, ink, true, false, true);
        Label("{{FullName}}", 30, 95, 237, 26, 38, ink, true, false, true);
        Box("Rectangle", 67, 123, 163, .4, gold);
        Label("In recognition of outstanding commitment to", 35, 129, 227, 10, 14, ink, true);
        Label("{{Course}}", 25, 140, 247, 12, 19, ink, false, true);
        Label("{{Date}}", 35, 162, 70, 11, 14, ink, true);
        Label("Director", 192, 162, 70, 11, 14, ink, true, false, true);
        foreach (int x in new[] { 35, 192 }) Box("Rectangle", x, 175, 70, .4, gold);
        Label("D A T E", 35, 177, 70, 8, 10, ink); Label("S I G N A T U R E", 192, 177, 70, 8, 10, ink);
        Label("{{Serial}}", 113, 184, 71, 8, 10, ink);
        return d;
    }
}
