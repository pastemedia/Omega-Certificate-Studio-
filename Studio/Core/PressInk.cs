using System.Runtime.InteropServices;
using System.Buffers.Binary;
using System.Text;

public sealed class PressInk : IDisposable
{
    const string Lib = "lcms2";
    static PressInk()
    {
        NativeLibrary.SetDllImportResolver(typeof(PressInk).Assembly, (name, asm, path) =>
            name != Lib ? IntPtr.Zero : NativeLibrary.Load(OperatingSystem.IsWindows() ?
                Path.Combine(AppContext.BaseDirectory, "liblcms2-2.dll") : "liblcms2.so.2"));
    }
    [DllImport(Lib)] static extern IntPtr cmsCreate_sRGBProfile();
    [DllImport(Lib)] static extern IntPtr cmsOpenProfileFromMem(byte[] data, uint length);
    [DllImport(Lib)] static extern int cmsCloseProfile(IntPtr profile);
    [DllImport(Lib)] static extern IntPtr cmsCreateTransform(IntPtr source, uint input, IntPtr dest, uint output, uint intent, uint flags);
    [DllImport(Lib)] static extern void cmsDoTransform(IntPtr transform, byte[] rgb, [Out] byte[] cmyk, uint pixels);
    [DllImport(Lib)] static extern void cmsDeleteTransform(IntPtr transform);
    [DllImport(Lib)] static extern uint cmsGetProfileInfoASCII(IntPtr profile, uint info, string language, string country, [Out] byte[] name, uint length);
    IntPtr transform;
    public byte[]? Profile { get; }
    public string Name { get; } = "sRGB";
    public PressInk(byte[]? profile, bool legacy = false)
    {
        if (profile == null) return;
        if (profile.Length < 132 || profile.Length > 64 * 1024 * 1024 || BinaryPrimitives.ReadUInt32BigEndian(profile) != profile.Length ||
           Encoding.ASCII.GetString(profile, 12, 8) != "prtrCMYK" || Encoding.ASCII.GetString(profile, 36, 4) != "acsp")
            throw new InvalidDataException("Choose a valid CMYK printer ICC profile.");
        if (legacy && profile[8] != 2) throw new InvalidDataException("Use an ICC v2 profile for PDF/X-1a.");
        var src = cmsCreate_sRGBProfile();
        var dst = cmsOpenProfileFromMem(profile, (uint)profile.Length);
        try
        {
            if (src == IntPtr.Zero || dst == IntPtr.Zero) throw new InvalidDataException("Cannot open ICC profile.");
            // Little CMS TYPE_RGB_8 to TYPE_CMYK_8, relative colorimetric, black point compensation.
            transform = cmsCreateTransform(src, 0x40019, dst, 0x60021, 1, 0x2000);
            if (transform == IntPtr.Zero) throw new InvalidDataException("CMYK conversion is unavailable for this profile.");
            var name = new byte[512]; cmsGetProfileInfoASCII(dst, 0, "en", "US", name, 512);
            Name = Encoding.ASCII.GetString(name).TrimEnd('\0').Trim();
            if (Name.Length == 0) Name = "Custom CMYK";
            Profile = profile;
        }
        finally { if (src != IntPtr.Zero) cmsCloseProfile(src); if (dst != IntPtr.Zero) cmsCloseProfile(dst); }
    }
    public byte[] Convert(byte[] rgb)
    {
        if (rgb.Length % 3 != 0) throw new ArgumentException("Expected RGB pixels.");
        if (Profile == null) return rgb;
        ObjectDisposedException.ThrowIf(transform == IntPtr.Zero, this);
        byte[] pixels = new byte[rgb.Length / 3 * 4];
        cmsDoTransform(transform, rgb, pixels, (uint)(rgb.Length / 3));
        return pixels;
    }
    public void Dispose() { if (transform != IntPtr.Zero) { cmsDeleteTransform(transform); transform = IntPtr.Zero; } }
}
