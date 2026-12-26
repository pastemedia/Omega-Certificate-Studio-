using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using ClosedXML.Excel;
using PdfSharp.Pdf.IO;
var folder = args.Length > 0 ? args[0] : Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
Directory.CreateDirectory(folder);
var file = Path.Combine(folder, "Recipients.xlsx");
using (var book = new XLWorkbook())
{
    var sheet = book.AddWorksheet("Awards");
    sheet.Cell(1, 1).InsertData(new[] { new[] { "FullName", "Course", "Date" }, new[] { "Alex Rivera", "Digital Photography", "14 July 2026" }, new[] { "Maya Chen", "Design Studies", "16 July 2026" }, new[] { "Nina Patel", "Creative Writing", "19 July 2026" } });
    sheet.Row(1).Style.Font.Bold = true;
    sheet.Columns(1, 3).Width = 32; book.SaveAs(file);
}
var rows = Design.ReadRows(file);
if (rows.Count != 3 || rows[1]["FullName"] != "Maya Chen") throw new Exception();
for (int i = 0; i < 12; i++)
{
    var d = Templates.Make(i); var path = Path.Combine(folder, Templates.Names[i] + ".certstudio");
    d.Save(path); if (Design.Load(path).Layers.Count != d.Layers.Count) throw new Exception();
}
var temp = Directory.CreateTempSubdirectory().FullName;
var csv = Path.Combine(temp, "list.csv");
File.WriteAllLines(csv, new[] { "FullName,Course" }.Concat(Enumerable.Range(1, 1000).Select(i => $"\"Singh, {i}\",Art")));
var design = new Design { Rows = Design.ReadRows(csv) };
using var pdf = new OutputPdf();
for (int i = 0; i < 1000; i++)
{
    var value = design.Resolve("{{FullName}} {{Serial}}", i, new HashSet<string>());
    if (value != $"Singh, {i + 1} CS-{i + 1:D5}") throw new Exception(value);
    if (Design.Code(value).Length < 50) throw new Exception(); pdf.Add(File.ReadAllBytes("Tests/sheet.jpg"), 297, 210);
}
using var rsa = RSA.Create(2048);
var req = new CertificateRequest("CN=Studio Test", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
using var cert = req.CreateSelfSigned(DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddDays(1));
var output = Path.Combine(temp, "signed.pdf");
pdf.Save(output, cert);
using var check = PdfReader.Open(output, PdfDocumentOpenMode.Import);
if (check.PageCount != 1000) throw new Exception();
Console.WriteLine(output);

void Check(bool condition, string label)
{
    if (!condition) throw new Exception("Failed " + label);
    Console.WriteLine("PASS " + label);
}
var roster = Design.Import("Review/Hidden-row-test.xlsx");
Check(roster.Hidden.SetEquals([1]) && roster.SelectedRows().SequenceEqual([0]) && roster.SourceLines.SequenceEqual([2, 3]), "hidden Excel row excluded, source rows preserved");
roster.Excluded.Clear();
roster.Preprinted = true;
roster.Start = 500;
var project = Path.Combine(temp, "qa.certstudio");
roster.Save(project);
var reopened = Design.Load(project);
Check(reopened.Preprinted && reopened.Serial(1) == "CS-00501" && reopened.Hidden.Contains(1) && reopened.SelectedRows().Length == 2, "explicit inclusion and stationery round trip");
foreach (var bad in new[] { "{{FullName}", "{{}}", "{{ }}", "{{bad}}", "{{FullName}}}", "{{{{Name}}", "A}", "{" })
{
    var missing = new HashSet<string>(); roster.Resolve(bad, 0, missing); Check(missing.Count > 0, "reject " + bad);
}
var clean = new HashSet<string>();
Check(roster.Resolve(@"\{\{literal\}\} {{Serial}}", 0, clean) == "{{literal}} CS-00500" && clean.Count == 0, "escaped braces");
for (int k = 0; k < 12; k++)
{
    var t = Design.Load(Path.Combine("Examples", Templates.Names[k] + ".certstudio"));
    Check(!t.CheckLayout(false).Any() && !t.CheckLayout(true).Any(), Templates.Names[k] + " full and preprinted bounds");
    t.Width = 210; if (!t.CheckLayout(false).Any()) throw new Exception("Portrait");
}
var sample = new Design { Layers = [new() { X = 0, Y = 0, W = 20, H = 10, Angle = 45, Value = "A", Fixed = true }] };
Check(sample.CheckLayout(false).Any() && sample.CheckLayout(true).Any(), "rotated and empty stationery checks");
sample.Layers = [new() { X = 10, Y = 0, W = 10, H = 10 }, new() { X = 21, Y = 20, W = 10, H = 10 }, new() { X = 70, Y = 60, W = 10, H = 10 }];
sample.Arrange([0, 1, 2], 6);
Check(sample.Layers[1].X == 40, "equal gaps");
sample.Arrange([0, 1, 2], 3);
Check(sample.Layers.All(l => l.Y == 0), "top alignment");
sample.Arrange([1], 1);
Check(sample.Layers[1].X == 143.5, "single item page centring");
var invalid = roster.Snapshot(); invalid.Width = 0;
try { invalid.Save(project); throw new Exception("Bad project saved"); } catch (InvalidDataException) { }
Check(Design.Load(project).Start == 500, "invalid staged save preserves working file");
roster.Start = 700; roster.Save(project);
roster.Start = 800; roster.Save(project);
Check(Design.Load(project + ".bak").Start == 700 && Design.Load(project).Start == 800, "rolling backup on repeated overwrite");
roster.Layers.Add(new() { Kind = "Image", Value = "sig" });
roster.Assets["sig"] = File.ReadAllBytes("Tests/sheet.jpg");
roster.Template(false).Save(project + "-template");
var redacted = Design.Load(project + "-template");
Check(redacted.Assets.Count == 0 && redacted.Rows.Count == 0 && redacted.Hidden.Count == 0 && redacted.Sheet == "", "redacted reusable template");
var cancel = new CancellationToken(true);
try { Design.Import(file, cancel); throw new Exception("cancel ignored"); } catch (OperationCanceledException) { Check(true, "cancel import"); }
if (Environment.GetEnvironmentVariable("QA_LARGE") is string legacy)
{
    var big = Design.Load(legacy);
    Check(big.Layers.Count == 10, "recover previously unreadable 1.1 project");
    var largePath = Path.Combine(temp, "large.certstudio");
    big.Save(largePath);
    Check(Design.Load(largePath).Assets.Count == 10, "ten 3000x2400 BMP layers reopen");
    for (int i = 0; i < 15; i++) { string key = "duplicate" + i; big.Layers.Add(new() { Kind = "Image", Value = key }); big.Assets.Add(key, big.Assets.First().Value); }
    try { big.Save(largePath); throw new Exception("oversized save"); } catch (InvalidDataException) { }
    Check(Design.Load(largePath).Assets.Count == 10, "expanded limit failure leaves original intact");
}
var hidden = Design.Import("Review/Hidden-row-test.xlsx");
Check(hidden.OutputRows("").SequenceEqual([0]) && Design.ReadRows("Review/Hidden-row-test.xlsx").Count == 1, "default output and flat import exclude hidden rows");
foreach (string range in new[] { "1-2", "2", "0", "1,2", "3", "4-1", "-1", "bad" })
{
    try { hidden.OutputRows(range); throw new Exception("unexpected output " + range); } catch (ArgumentException) { Check(true, "blocked range " + range); }
}
hidden.Excluded.Clear();
Check(hidden.OutputRows("2,1,2").SequenceEqual([1, 0]), "explicit selection order and duplicates");
hidden.Excluded.UnionWith([0, 1]);
try { hidden.OutputRows(""); throw new Exception("empty batch"); } catch (ArgumentException) { Check(true, "empty batch blocked"); }
try { roster.Save(project, true, cancel); throw new Exception("cancel ignored"); } catch (OperationCanceledException) { Check(Design.Load(project).Start == 800, "cancel preserves prior project"); }
Check(Directory.GetFiles(temp, "*.tmp").Length == 0, "no staging files");
foreach (var op in new[] { 0, 1, 2, 3, 4, 5 })
{
    var aligned = new Design { Width = 100, Height = 100, Layers = [new() { X = 5, Y = 5, W = 20, H = 30, Angle = 90, Value = "Label" }] };
    aligned.Arrange([0], op); Check(!aligned.CheckLayout(false).Any(), "rotated alignment " + op);
}
var distribution = new Design { Layers = [new() { Y = 5, H = 10 }, new() { Y = 17, H = 30 }, new() { Y = 85, H = 20 }] };
distribution.Arrange([0, 1, 2], 7);
Check(distribution.Layers[1].Y == 35, "vertical equal gaps with unequal heights");
var png = Design.Code("CS-00001"); Check(png.Length > 60, "QR encoding");
if (Environment.GetEnvironmentVariable("QA_BATCH") is string folder12)
{
    using var unique = new OutputPdf();
    for (int i = 1; i <= 1000; i++) unique.Add(File.ReadAllBytes(Path.Combine(folder12, "fixtures", i + ".jpg")), 297, 210);
    unique.Save(Path.Combine(folder12, "batch.pdf"), cert);
    foreach (var (name, value) in new[] { ("serial", "CS-00001"), ("url", "https://example.org/verify/CS-00001"), ("local", "ꯃꯤꯡ কলম") })
        File.WriteAllBytes(Path.Combine(folder12, name + ".png"), Design.Code(value));
}
if (Environment.GetEnvironmentVariable("PRESS_QA") is string pressDir) PressTests.Run(pressDir, Check);
