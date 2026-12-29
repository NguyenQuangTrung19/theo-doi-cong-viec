using System;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;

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
                var fields = TaskDocument.Parse(ReadText(page));
                if (fields.Complete) return fields;

                // Scans and signed PDFs sometimes have only a partial text layer.
                try
                {
                    var scan = TaskDocument.Parse(Recognize(page));
                    return fields.WithFallback(scan);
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

    private static string ReadText(nint page)
    {
        var text = FPDFText_LoadPage(page);
        if (text == 0) return "";
        try
        {
            var count = Math.Min(32000, FPDFText_CountChars(text));
            if (count <= 0) return "";
            var buffer = new ushort[count + 1];
            int length = FPDFText_GetText(text, 0, count, buffer);
            return length <= 1 ? "" : new string(MemoryMarshal.Cast<ushort, char>(buffer.AsSpan(0, length - 1)));
        }
        finally { FPDFText_ClosePage(text); }
    }

    private static string Recognize(nint page)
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
                TessBaseAPISetPageSegMode(engine, 3); // Automatic layout, including two-column letterheads.
                var text = TessBaseAPIGetUTF8Text(engine);
                if (text == 0) return "";
                try { return Marshal.PtrToStringUTF8(text) ?? ""; }
                finally { TessDeleteText(text); }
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
    [DllImport(Ocr)] private static extern void TessBaseAPISetPageSegMode(nint engine, int mode);
    [DllImport(Ocr)] private static extern nint TessBaseAPIGetUTF8Text(nint engine);
    [DllImport(Ocr)] private static extern void TessDeleteText(nint text);
}
