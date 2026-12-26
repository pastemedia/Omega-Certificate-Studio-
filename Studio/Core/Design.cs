using ClosedXML.Excel;
using Microsoft.VisualBasic.FileIO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.IO.Compression;
using System.Security.Cryptography.X509Certificates;
using PdfSharp.Pdf;
using PdfSharp.Drawing;
using PdfSharp.Pdf.Signatures;
using QRCoder;

public class Layer
{
    public string Kind { get; set; } = "Text";
    public string Value { get; set; } = "";
    public string Color { get; set; } = "#152D48";
    public string Font { get; set; } = "Georgia";
    public string Align { get; set; } = "Center";
    public double X { get; set; }
    public double Y { get; set; }
    public double W { get; set; } = 90;
    public double H { get; set; } = 14;
    public double Angle { get; set; }
    public double Size { get; set; } = 22;
    public bool Bold { get; set; }
    public bool Italic { get; set; }
    public bool Fit { get; set; } = true;
    public bool Fixed { get; set; }
    public bool Locked { get; set; }
    public Layer Copy() => (Layer)MemberwiseClone();
}
public partial class Design
{
    public double Width { get; set; } = 297;
    public double Height { get; set; } = 210;
    public string Prefix { get; set; } = "CS-";
    public int Start { get; set; } = 1;
    public List<Layer> Layers { get; set; } = [];
    public Dictionary<string, byte[]> Assets { get; set; } = [];
    public List<Dictionary<string, string>> Rows { get; set; } = [];
    public string Serial(int i) => Prefix + ((long)Start + i).ToString("D5");
    public static byte[] Code(string value) => PngByteQRCodeHelper.GetQRCode(value, QRCodeGenerator.ECCLevel.M, 8);
}
public class OutputPdf : IDisposable
{
    readonly PdfDocument doc = new();
    public void Add(byte[] bytes, double w, double h)
    {
        var page = doc.AddPage(); page.Width = XUnit.FromMillimeter(w); page.Height = XUnit.FromMillimeter(h);
        using var g = XGraphics.FromPdfPage(page);
        using var stream = new MemoryStream(bytes, 0, bytes.Length, false, true);
        using var img = XImage.FromStream(stream);
        g.DrawImage(img, 0, 0, page.Width.Point, page.Height.Point);
    }
    public void Save(string path, X509Certificate2? cert = null)
    {
        if (cert != null)
        {
            if (!cert.HasPrivateKey || DateTime.Now < cert.NotBefore || DateTime.Now > cert.NotAfter) throw new InvalidOperationException("Select a current certificate with a private key.");
            DigitalSignatureHandler.ForDocument(doc, new PdfSharpDefaultSigner(cert, PdfMessageDigestType.SHA256), new DigitalSignatureOptions { Reason = "Certificate issuance", AppName = "Certificate Studio" });
        }
        doc.Save(path);
    }
    public void Dispose() => doc.Dispose();
}
