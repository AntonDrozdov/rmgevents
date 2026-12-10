using Application.Entities;
using Application.Services;
using Infrastructure.Data;
using Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using System.Text.RegularExpressions;

namespace Api.Controllers;

public sealed record InvitationTemplateInput(string Kind, string Name, long? BackgroundImageId, string Text, string TextColor, int FontSize);
[ApiController, Authorize(Policy = "CanCreateEvent"), Route("api/events/{eventId:long}/invitation-templates")]
public sealed class InvitationTemplatesController(ApplicationDbContext db, PlacementService placements, IEventStateGuard guard) : ControllerBase
{
    [HttpGet] public async Task<IActionResult> List(long eventId) => Ok(await db.InvitationTemplates.AsNoTracking().Where(x => x.EventId == eventId).OrderBy(x => x.Id).ToListAsync());
    private async Task Validate(long eventId, InvitationTemplateInput input)
    {
        await guard.EnsureActiveAsync(eventId);
        if (input.Kind is not ("email" or "page") || string.IsNullOrWhiteSpace(input.Name) || input.Name.Trim().Length > 120
            || string.IsNullOrWhiteSpace(input.Text) || input.Text.Length > 4000 || !Regex.IsMatch(input.TextColor ?? "", "\\A#[0-9a-fA-F]{6}\\z") || input.FontSize is < 12 or > 72)
            throw new InvalidOperationException("Проверьте название (до 120 символов), текст (до 4000), цвет и размер шрифта (12–72).");
        if (input.BackgroundImageId.HasValue && !await db.Images.AnyAsync(x => x.Id == input.BackgroundImageId && (x.ContentType == "image/png" || x.ContentType == "image/jpeg")))
            throw new InvalidOperationException("Подложка должна быть PNG или JPEG.");
    }
    private async Task<IActionResult> Save(long eventId, long? id, InvitationTemplateInput input)
    {
        try
        {
            await Validate(eventId, input);
            return await placements.Transaction<IActionResult>(eventId, async () =>
            {
                var item = id.HasValue ? await db.InvitationTemplates.SingleOrDefaultAsync(x => x.Id == id && x.EventId == eventId) : new InvitationTemplate { EventId = eventId };
                if (item is null) return NotFound();
                if (id.HasValue && item.Kind != input.Kind) throw new InvalidOperationException("Тип шаблона менять нельзя.");
                item.Kind = input.Kind; item.Name = input.Name.Trim(); item.BackgroundImageId = input.BackgroundImageId;
                item.Text = input.Text; item.TextColor = input.TextColor; item.FontSize = input.FontSize;
                if (!id.HasValue) { item.IsDefault = !await db.InvitationTemplates.AnyAsync(x => x.EventId == eventId && x.Kind == input.Kind); db.Add(item); }
                await db.SaveChangesAsync(); return Ok(item);
            });
        }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }
    [HttpPost] public Task<IActionResult> Create(long eventId, InvitationTemplateInput input) => Save(eventId, null, input);
    [HttpPut("{id:long}")] public Task<IActionResult> Update(long eventId, long id, InvitationTemplateInput input) => Save(eventId, id, input);
    [HttpPost("{id:long}/default")] public async Task<IActionResult> Default(long eventId, long id)
    {
        await guard.EnsureActiveAsync(eventId);
        return await placements.Transaction<IActionResult>(eventId, async () =>
        {
            var selected = await db.InvitationTemplates.SingleOrDefaultAsync(x => x.Id == id && x.EventId == eventId);
            if (selected is null) return NotFound();
            await db.InvitationTemplates.Where(x => x.EventId == eventId && x.Kind == selected.Kind).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsDefault, false));
            selected.IsDefault = true; db.Entry(selected).Property(x => x.IsDefault).IsModified = true; await db.SaveChangesAsync(); return NoContent();
        });
    }
    [HttpDelete("{id:long}")] public async Task<IActionResult> Delete(long eventId, long id)
    {
        await guard.EnsureActiveAsync(eventId);
        return await placements.Transaction<IActionResult>(eventId, async () =>
        {
            var item = await db.InvitationTemplates.SingleOrDefaultAsync(x => x.Id == id && x.EventId == eventId);
            if (item is null) return NotFound();
            db.Remove(item); await db.SaveChangesAsync();
            if (item.IsDefault) { var next = await db.InvitationTemplates.FirstOrDefaultAsync(x => x.EventId == eventId && x.Kind == item.Kind); if (next is not null) { next.IsDefault = true; await db.SaveChangesAsync(); } }
            return NoContent();
        });
    }
}

[ApiController, Authorize(Policy = "CanCreateEvent"), Route("api/settings/consent-document")]
public sealed class ConsentDocumentsController(ApplicationDbContext db) : ControllerBase
{
    [HttpGet("{id:long}/download")]
    public async Task<IActionResult> Download(long id)
    {
        var document = await db.ConsentDocuments.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == id && item.EventId == null);
        return document is null ? NotFound() : File(document.Data, "application/pdf", document.FileName);
    }

    [HttpGet] public async Task<IActionResult> Current() => Ok(await db.ConsentDocuments.AsNoTracking().Where(x => x.EventId == null).OrderByDescending(x => x.Id).Select(x => new { x.Id, x.FileName, x.CreatedAt }).FirstOrDefaultAsync());
    [HttpPost, RequestSizeLimit(11 * 1024 * 1024)]
    public async Task<IActionResult> Upload([FromForm] IFormFile file)
    {
        if (file is null || file.Length is < 5 or > 10 * 1024 * 1024) return BadRequest(new { message = "Выберите PDF-документ до 10 МБ." });
        using var buffer = new MemoryStream(); await file.CopyToAsync(buffer);
        var bytes = buffer.ToArray();
        if (!bytes.AsSpan(0, 5).SequenceEqual("%PDF-"u8)) return BadRequest(new { message = "Документ должен быть PDF." });
        var name = Path.GetFileName(file.FileName); if (name.Length > 255) name = name[^255..];
        var doc = new ConsentDocument { EventId = null, FileName = name, Data = bytes, CreatedAt = DateTimeOffset.UtcNow };
        db.Add(doc); await db.SaveChangesAsync(); return Ok(new { doc.Id, doc.FileName, doc.CreatedAt });
    }
}
