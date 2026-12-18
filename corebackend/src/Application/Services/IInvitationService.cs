using Application.Entities;
using Application.Repositories;

namespace Application.Services;

public sealed record MailFile(string Name, string ContentType, byte[] Data, string? ContentId = null);
public interface IEmailSender
{
    void ValidateConfiguration();
    Task SendAsync(string email, string subject, string text, string html, IReadOnlyList<MailFile> files, CancellationToken ct = default);
}
public interface ITicketRenderer
{
    Task<byte[]> RenderAsync(Guest guest, TicketStyle template, string publicBaseUrl, CancellationToken ct = default, byte[]? background = null);
}
public sealed record TicketStyle(long Id, long BackgroundImageId, int QrX, int QrY, int QrSize, int QrRadius, string? BackgroundSha256 = null);
public sealed record InvitationRow(long Id, string Name, string? Email, long? ParentGuestId, string Delivery, string? Error);
public sealed record InvitationPreview(List<InvitationRow> Guests, int EmailCount, int CompanionCount);
public sealed record InvitationSkip(long GuestId, string Name, string Reason, string Message);
public sealed record InvitationSendResult(int SentCount, int CompanionCount, List<string> Errors)
{
    public int Total { get; init; }
    public List<long> JobIds { get; init; } = [];
    public List<InvitationSkip> Skipped { get; init; } = [];
}
public sealed record InvitationPage(string EventName, string Name, string Status, InvitationTemplate Template, long ConsentDocumentId, bool TicketSent, List<InvitationTicket> Tickets, bool ConsentRequired = true, string? Surname = null, string? FirstName = null, string? Patronymic = null, string? Email = null, string? Phone = null);
public sealed record InvitationTicket(long GuestId, string Name);
public sealed record InvitationResponse(bool Registered, bool TicketSent, string? DeliveryError, List<InvitationTicket> Tickets, long? JobId = null);
public interface IInvitationService
{
    Task<InvitationPreview> PreviewAsync(long eventId, long loginId, GuestSelection selection);
    Task<InvitationSendResult> SendAsync(long eventId, long loginId, GuestSelection selection, CancellationToken ct = default, bool bulk = false);
    Task<InvitationPage> GetPageAsync(string code);
    Task<InvitationResponse> AcceptAsync(string code, string name, bool consent, CancellationToken ct = default, long? consentDocumentId = null, GuestNameParts? nameParts = null, string? email = null, string? phone = null);
    Task DeclineAsync(string code);
    Task<InvitationResponse> RetryTicketsAsync(string code, CancellationToken ct = default);
    Task<byte[]> GetPublicTicketAsync(string code, long guestId, CancellationToken ct = default);
    Task<byte[]> GetTicketAsync(long eventId, long guestId, long loginId, long? templateId, CancellationToken ct = default);
    Task<ConsentDocument> GetConsentAsync(string code);
}
