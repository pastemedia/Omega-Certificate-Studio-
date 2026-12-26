# Certificate Studio

Offline WPF editor for Windows 10 and 11 x64. See Manual.txt for use and
limitations. Source builds require a .NET 10 SDK with NuGet access and NSIS 3.
Run these commands at the repository root.

    dotnet restore Studio
    dotnet publish Studio -c Release -o publish
    makensis Studio/setup.nsi

The resulting CertificateStudio-Setup.exe installs just for the current
account. Do not put user projects in its private App directory. Sign release
binaries with your organisation's code signing certificate before wider
distribution. The app's optional PDF signing is a separate feature.

## Structure

Studio/Core owns document and layer data, merge fields, projects, import,
templates, QR encoding and PDF assembly. EditorState holds the session,
selection and undo snapshots. The WPF window uses code-behind for UI events.
Render produces a DrawingGroup in device-independent units for the canvas,
printer paginator and 300 or 600 dpi bitmap exports. Export uses a separate STA
thread with staged results. Fonts are resolved locally. Office Export PDF text is
rasterised. Press writes vector text using the WPF glyph runs. No online services are required.

## Checks

Run from the source root with the .NET 10 SDK.

    dotnet run --project Tests

This creates temporary examples, checks spreadsheet import, ZIP round trips,
1,000 CSV merges and QR encodings, assembles a 1,000-page PDF using a JPEG
fixture and signs it with an ephemeral self-signed test certificate. The first
line gives the PDF path. Use pdfsig or Acrobat to check the signature. The
test issuer is intentionally untrusted. Supplying a folder argument to the
tests regenerates the example files there, replacing existing examples.

On Windows run the following PowerShell command in the source root.

    .\publish\CertificateStudio.exe --self-test

It opens the editor, renders the templates and QR layers, exercises print
pagination, checks range selection and writes a proof PDF and PNG to a fresh
temporary folder. Inspect the results. Also check these scenarios on Windows.

* Install and launch offline on Windows 10 and 11 x64 with no system SDK.
* Import Examples/Recipients.xlsx. Move and resize fields, add a local logo,
  save, move the original image, reopen and compare. Check undo and redo.
* Test a 1,000-name import with long names and Unicode. Check responsiveness,
  cancellation, first and last serials, missing fields and separate files.
* Use a test signing identity in Current User / Personal. Validate combined and
  individual PDFs in Acrobat. Verify tampering breaks the signature.
* Check an actual-size calibration sheet and a preprinted form on the target
  printer. Check that the offsets persist. Confirm the driver supports the
  chosen paper size and print margins.
* Uninstall and verify that projects saved in Documents remain accessible.

## Appearance inherited from 1.1

The WPF colours, button styles and vector paths come from pastemedia/Omega-ID-Studio,
commit ed15a905fb2b7ccaf7f6e85c67aa9262eefecb4c. Studio/Themes contains the
brush dictionaries extracted from Studio/Appearance.cs and the original
Appearance.xaml. The editor uses paths from Studio/Icons.cs. Retain private
repository access restrictions on the source package.

On Windows, the self-test now switches palettes and compares PNG output.
Also test the toggle with unsaved edits, reopen the app to confirm persistence,
check both panels, preview and export, and verify keyboard focus at 125% DPI.

## Version 1.2

Open 1.1 files with this version. Newly saved projects store image streams in
the ZIP separately. The reader permits up to 512 MiB of uncompressed entries.
The prior file is retained with a .bak suffix after successful replacement.
LocalAppData/CertificateStudio holds appearance, offset, recent and recovery
data. Never include real customer records in a release bundle.

### Extended regression suite

Run from this directory with the .NET 10 SDK. The Linux integration checks
also require Python 3 with Pillow, openpyxl and PyMuPDF, libzbar.so.0, and
Poppler pdfsig. Use at least 2 GiB of free memory for the legacy stress test.

    dotnet restore Tests
    bash Tests/extended.sh

The script generates its own 1.1-style project containing ten large scans,
checks save limits and backup behavior, checks the 1.1 synthetic hidden-row
workbook under Review, and tests 1,000 unique JPEG pages and a self-signed
test certificate. It retains the temporary evidence directory. The PDF check
isolates assembly and ordering. It does not run the WPF renderer.

### Windows release acceptance

Run the packaged app with --self-test on Windows. The smoke test also covers
simultaneous layer and serial edits, undo, selection, redo, STA preflight and
stationery persistence. Run separate interactive checks before production.

1. Upgrade 1.1 with an edited example. Check the file is unchanged. Verify
   the launch dashboard, recents, all thumbnails and both colour schemes.
2. Import Review/Hidden-row-test.xlsx. Confirm the warning and one checked
   record. Verify search, visible matches and explicit hidden inclusion.
   Cancel import and confirm the current roster is unchanged.
3. On a disposable project make an edit and wait 30 seconds with the editor
   active. Terminate only this test instance, relaunch, recover and Save as.
   Test backup reopening separately. Check no personal rows in a template.
4. Try a malformed field, an all-stationery page and rotated overflow. Confirm
   blocking messages and the explicit partial clipping option. Press F6,
   Ctrl+L and navigate with Narrator at 125 and 150 percent display scaling.
5. Try 1,000 rendered pages with photos. Cancel preflight, import and export.
   Verify destination files remain unchanged. Confirm actual size calibration,
   print queue selection and physical QR decoding. Verify a signed document
   and a changed copy in Acrobat with an authorised Windows test identity.

## Press in version 1.3

PressPlan computes the stock, sort order, trim, bleed and mark geometry for
both the WPF sheet paginator and the vector writer. PressArt and VectorArt
map layer, glyph and image data to the press canvas. PressPdf streams the
pages, embeds the output profile and writes the PDF metadata. Text in Press
requires an embeddable standalone TrueType font. Unsupported formats and
restricted fonts stop the export. Ordinary signed PDFs still use PDFsharp.

Native/liblcms2-2.dll in Studio is the 64-bit MIT-licensed Little CMS binary
from https://repo.msys2.org/mingw/ucrt64/mingw-w64-ucrt-x86_64-lcms2-2.20-1-any.pkg.tar.zst
Package SHA256 4e1d12047e72c63832f2b50c2fc87c7ec9d2e5a8bd40ce6e820ccbeedf2e7b8f
The installer includes the licence in Notices.txt. Use a printer-supplied
CMYK ICC profile at runtime. No general-purpose press profile is selected.
The Linux regression suite uses the distribution's Little CMS shared object,
Ghostscript profiles, Liberation Sans, Python fontTools and the Ghostscript
interpreter in addition to the 1.2 test dependencies. Run the extended script
from the source root. It generates temporary synthetic proof sheets.
The example pictures are emblems tied to recipient filenames for testing.
The portable package and installer put Examples next to App.

On Windows run --self-test. Check the 12 vector outputs, glyph selection,
600 dpi image dimensions and imposed sheet rendering. Run the four-up demo
in Projects. Relink Portrait to Examples/Press after reimporting names.xlsx.
Test a real sRGB picture with skin tones, a local printer profile, both PDF/X
presets, transparent artwork, printer margins and feed orientation. Use the
printer's ISO PDF/X preflight and RIP before releasing a commercial print job.
