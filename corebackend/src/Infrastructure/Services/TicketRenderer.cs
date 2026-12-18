using Application.Entities;
using Application.Services;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using QRCoder;

namespace Infrastructure.Services;

public sealed class TicketRenderer(ApplicationDbContext db) : ITicketRenderer
{
    public async Task<byte[]> RenderAsync(Guest guest, TicketStyle template, string publicBaseUrl, CancellationToken ct = default, byte[]? background = null)
    {
        background ??= await db.Images.AsNoTracking().Where(x => x.Id == template.BackgroundImageId).Select(x => x.Data).SingleOrDefaultAsync(ct)
            ?? throw new InvalidOperationException("Подложка приглашения не найдена.");
        using var document = new PdfDocument();
        document.Info.Title = $"Приглашение — {guest.Name}";
        var page = document.AddPage();
        page.Width = XUnit.FromMillimeter(210); page.Height = XUnit.FromMillimeter(297);
        using var graphics = XGraphics.FromPdfPage(page);
        using var image = XImage.FromStream(new MemoryStream(background, 0, background.Length, false, true));
        graphics.DrawImage(image, 0, 0, page.Width.Point, page.Height.Point);
        var scale = page.Width.Point / 2480;
        var x = template.QrX * scale; var y = template.QrY * scale; var size = template.QrSize * scale;
        var radius = template.QrRadius * scale;
        if (radius > 0) graphics.DrawRoundedRectangle(XBrushes.White, x, y, size, size, radius * 2, radius * 2);
        else graphics.DrawRectangle(XBrushes.White, x, y, size, size);
        using var qr = QRCodeGenerator.GenerateQrCode($"{publicBaseUrl.TrimEnd('/')}/guest/{guest.PublicId}", QRCodeGenerator.ECCLevel.M);
        var padding = Math.Max(12, Math.Round(template.QrSize * .06)) * scale;
        var cell = (size - padding * 2) / qr.ModuleMatrix.Count;
        for (var row = 0; row < qr.ModuleMatrix.Count; row++)
        {
            var modules = qr.ModuleMatrix[row];
            for (var col = 0; col < modules.Length; col++)
            {
                if (!modules[col]) continue;
                var first = col;
                while (col + 1 < modules.Length && modules[col + 1]) col++;
                graphics.DrawRectangle(XBrushes.Black, x + padding + first * cell, y + padding + row * cell, (col - first + 1) * cell, cell);
            }
        }
        graphics.Dispose();
        using var output = new MemoryStream();
        document.Save(output, false);
        return output.ToArray();
    }
}
