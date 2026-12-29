using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace DangUy;

// PDFium is process-global and must not be called concurrently. All document
// handles and the backing buffer are released before returning to the editor.
internal static class TaskPdfReader
{
    private static readonly object Gate = new();

    internal static TaskDocument Read(byte[] bytes)
    {
        lock (Gate)
        {
            FPDF_InitLibrary();
            var pin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            nint document = 0, page = 0;
            try
            {
                document = FPDF_LoadMemDocument(pin.AddrOfPinnedObject(), bytes.Length, 0);
                if (document == 0)
                    throw new InvalidDataException(FPDF_GetLastError() == 4 ? "PDF có mật khẩu. Hãy chọn bản không khóa." : "Không mở được tệp PDF.");
                page = FPDF_LoadPage(document, 0);
                if (page == 0) throw new InvalidDataException("Không đọc được trang đầu của PDF.");
                // Include the appearance of form fields and stamps in our in-memory
                // copy only. Reload so the new page objects are visible to PDFium.
                if (FPDFPage_GetAnnotCount(page) > 0 && FPDFPage_Flatten(page, 0) == 1)
                {
                    FPDF_ClosePage(page);
                    page = FPDF_LoadPage(document, 0);
                    if (page == 0) throw new InvalidDataException("Không đọc được trang đầu sau khi ghép chữ ký số.");
                }
                var fields = ReadText(page);
                if (fields.Complete) return fields;

                // Scans and signed PDFs sometimes have only a partial text layer.
                try
                {
                    return Recognize(page, fields);
                }
                catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or InvalidDataException)
                {
                    if (fields.Any) return fields;
                    throw new InvalidDataException("Không nhận dạng được chữ trên bản quét. Hãy thử bản PDF có lớp chữ hoặc Word.", e);
                }
            }
            finally
            {
                if (page != 0) FPDF_ClosePage(page);
                if (document != 0) FPDF_CloseDocument(document);
                pin.Free();
                FPDF_DestroyLibrary();
            }
        }
    }

    private static TaskDocument ReadText(nint page)
    {
        var text = FPDFText_LoadPage(page);
        if (text == 0) return new("", "", null);
        try
        {
            var count = Math.Min(32000, FPDFText_CountChars(text));
            if (count <= 0) return new("", "", null);
            var buffer = new ushort[count + 1];
            int length = FPDFText_GetText(text, 0, count, buffer);
            var fields = TaskDocument.Parse(length <= 1 ? "" : new string(MemoryMarshal.Cast<ushort, char>(buffer.AsSpan(0, length - 1))));
            if (fields.Code.Length > 0 && fields.Issued.HasValue) return fields;

            // Signed documents can append the number, day and month after all
            // the body text. Recover their positions without reordering the title.
            var layout = TaskDocument.Parse(ReadHeaderRows(text, count, FPDF_GetPageHeightF(page)));
            return fields with
            {
                Code = fields.Code.Length == 0 ? layout.Code : fields.Code,
                Issued = fields.Issued ?? layout.Issued
            };
        }
        finally { FPDFText_ClosePage(text); }
    }

    private readonly record struct Glyph(char Value, double X, double Y, double Right);

    private static string ReadHeaderRows(nint text, int count, double height)
    {
        var glyphs = new List<Glyph>();
        for (int i = 0; i < count; i++)
        {
            uint value = FPDFText_GetUnicode(text, i);
            if (value is < 33 or > 0xffff || char.IsSurrogate((char)value) ||
                FPDFText_GetCharOrigin(text, i, out var x, out var y) == 0 || y < height * .58 ||
                FPDFText_GetCharBox(text, i, out _, out var right, out _, out _) == 0) continue;
            glyphs.Add(new Glyph((char)value, x, y, right));
        }

        var rows = new StringBuilder();
        glyphs.Sort((a, b) => b.Y.CompareTo(a.Y));
        for (int start = 0; start < glyphs.Count;)
        {
            int end = start + 1;
            // A stamped digit's baseline is often a few points above the text.
            while (end < glyphs.Count && glyphs[start].Y - glyphs[end].Y < 6) end++;
            double previous = double.PositiveInfinity;
            foreach (var glyph in glyphs.GetRange(start, end - start).OrderBy(g => g.X))
            {
                if (glyph.X - previous > 2) rows.Append(' ');
                rows.Append(glyph.Value);
                previous = glyph.Right;
            }
            rows.AppendLine();
            start = end;
        }
        return rows.ToString();
    }

    private static TaskDocument Recognize(nint page, TaskDocument fields)
    {
        double w = FPDF_GetPageWidthF(page), h = FPDF_GetPageHeightF(page);
        if (!(w > 0 && h > 0 && double.IsFinite(w + h))) throw new InvalidDataException("Kích thước trang không hợp lệ.");
        double scale = Math.Min(3.5, Math.Min(5000 / Math.Max(w, h), Math.Sqrt(6500000 / (w * h))));
        int width = (int)Math.Ceiling(w * scale), height = (int)Math.Ceiling(h * scale);
        var bitmap = FPDFBitmap_Create(width, height, 0);
        if (bitmap == 0) throw new InvalidDataException("Không tạo được ảnh trang PDF.");
        try
        {
            FPDFBitmap_FillRect(bitmap, 0, 0, width, height, 0xffffffff);
            const int annotations = 1, grayscale = 8;
            FPDF_RenderPageBitmap(bitmap, page, 0, 0, width, height, 0, annotations | grayscale);
            var engine = TessBaseAPICreate();
            if (engine == 0) throw new InvalidDataException("Không khởi tạo được nhận dạng tiếng Việt.");
            try
            {
                using var resource = typeof(TaskPdfReader).Assembly.GetManifestResourceStream("DangUy.vie.traineddata.gz")!;
                using var compressed = new GZipStream(resource, CompressionMode.Decompress);
                using var data = new MemoryStream();
                compressed.CopyTo(data);
                if (TessBaseAPIInit5(engine, data.GetBuffer(), (int)data.Length, "vie", 1, 0, 0, 0, 0, 0, 0) != 0)
                    throw new InvalidDataException("Không nạp được dữ liệu tiếng Việt.");
                TessBaseAPISetImage(engine, FPDFBitmap_GetBuffer(bitmap), width, height, 4, FPDFBitmap_GetStride(bitmap));
                TessBaseAPISetSourceResolution(engine, Math.Clamp((int)(scale * 72), 70, 300));
                TaskDocument Scan(int mode, int left, int right, int bottom)
                {
                    TessBaseAPISetRectangle(engine, left, 0, right - left, bottom);
                    TessBaseAPISetPageSegMode(engine, mode);
                    var text = TessBaseAPIGetUTF8Text(engine);
                    if (text == 0) return new("", "", null);
                    try { return TaskDocument.Parse(Marshal.PtrToStringUTF8(text) ?? ""); }
                    finally { TessDeleteText(text); }
                }

                // Automatic layout can discard short lines in either column.
                // Retry just the missing fields as individual blocks.
                var result = fields.WithFallback(Scan(3, 0, width, height));
                int bottom = Math.Max(1, (int)(height * .36));
                if (result.Code.Length == 0)
                    result = result with { Code = Scan(6, 0, (int)Math.Ceiling(width * .52), bottom).Code };
                if (!result.Issued.HasValue)
                    result = result with { Issued = Scan(6, (int)(width * .40), width, bottom).Issued };
                return result with { UsedOcr = result != fields };
            }
            finally { TessBaseAPIDelete(engine); }
        }
        finally { FPDFBitmap_Destroy(bitmap); }
    }

    private const string Pdf = "pdfium";
    private const string Ocr = "tesseract55";
    [DllImport(Pdf)] private static extern void FPDF_InitLibrary();
    [DllImport(Pdf)] private static extern void FPDF_DestroyLibrary();
    [DllImport(Pdf)] private static extern nint FPDF_LoadMemDocument(nint data, int length, nint password);
    [DllImport(Pdf)] private static extern uint FPDF_GetLastError();
    [DllImport(Pdf)] private static extern void FPDF_CloseDocument(nint document);
    [DllImport(Pdf)] private static extern nint FPDF_LoadPage(nint document, int index);
    [DllImport(Pdf)] private static extern void FPDF_ClosePage(nint page);
    [DllImport(Pdf)] private static extern int FPDFPage_GetAnnotCount(nint page);
    [DllImport(Pdf)] private static extern int FPDFPage_Flatten(nint page, int flag);
    [DllImport(Pdf)] private static extern uint FPDFText_GetUnicode(nint text, int index);
    [DllImport(Pdf)] private static extern int FPDFText_GetCharOrigin(nint text, int index, out double x, out double y);
    [DllImport(Pdf)] private static extern int FPDFText_GetCharBox(nint text, int index, out double left, out double right, out double bottom, out double top);
    [DllImport(Pdf)] private static extern nint FPDFText_LoadPage(nint page);
    [DllImport(Pdf)] private static extern int FPDFText_CountChars(nint text);
    [DllImport(Pdf)] private static extern int FPDFText_GetText(nint text, int start, int count, [Out] ushort[] buffer);
    [DllImport(Pdf)] private static extern void FPDFText_ClosePage(nint text);
    [DllImport(Pdf)] private static extern float FPDF_GetPageWidthF(nint page);
    [DllImport(Pdf)] private static extern float FPDF_GetPageHeightF(nint page);
    [DllImport(Pdf)] private static extern nint FPDFBitmap_Create(int width, int height, int alpha);
    [DllImport(Pdf)] private static extern int FPDFBitmap_FillRect(nint image, int x, int y, int width, int height, uint color);
    [DllImport(Pdf)] private static extern void FPDF_RenderPageBitmap(nint image, nint page, int x, int y, int width, int height, int rotate, int flags);
    [DllImport(Pdf)] private static extern nint FPDFBitmap_GetBuffer(nint image);
    [DllImport(Pdf)] private static extern int FPDFBitmap_GetStride(nint image);
    [DllImport(Pdf)] private static extern void FPDFBitmap_Destroy(nint image);
    [DllImport(Ocr)] private static extern nint TessBaseAPICreate();
    [DllImport(Ocr)] private static extern void TessBaseAPIDelete(nint engine);
    [DllImport(Ocr)] private static extern int TessBaseAPIInit5(nint engine, byte[] data, int length, string language, int mode,
        nint configs, int count, nint variables, nint values, int size, int nonDebug);
    [DllImport(Ocr)] private static extern void TessBaseAPISetImage(nint engine, nint buffer, int w, int h, int channels, int stride);
    [DllImport(Ocr)] private static extern void TessBaseAPISetSourceResolution(nint engine, int dpi);
    [DllImport(Ocr)] private static extern void TessBaseAPISetRectangle(nint engine, int left, int top, int width, int height);
    [DllImport(Ocr)] private static extern void TessBaseAPISetPageSegMode(nint engine, int mode);
    [DllImport(Ocr)] private static extern nint TessBaseAPIGetUTF8Text(nint engine);
    [DllImport(Ocr)] private static extern void TessDeleteText(nint text);
}
