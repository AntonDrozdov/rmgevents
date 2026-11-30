namespace Application.Entities;

public sealed class InvitationTemplate
{
    public long Id { get; set; }
    public long EventId { get; set; }
    public string Kind { get; set; } = "email";
    public string Name { get; set; } = "";
    public long? BackgroundImageId { get; set; }
    public string Text { get; set; } = "RMG приглашает Вас на мероприятие «{eventName}»";
    public string TextColor { get; set; } = "#000000";
    public int FontSize { get; set; } = 20;
    public bool IsDefault { get; set; }
}

public sealed class ConsentDocument
{
    public long Id { get; set; }
    // Null means a global document. Existing event versions remain available for historical links.
    public long? EventId { get; set; }
    public string FileName { get; set; } = "consent.pdf";
    public byte[] Data { get; set; } = [];
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class GuestTicket
{
    public long Id { get; set; }
    public long GuestId { get; set; }
    public bool IsCurrent { get; set; } = true;
    public string TemplateSnapshot { get; set; } = "";
    public byte[] Data { get; set; } = [];
    public DateTimeOffset CreatedAt { get; set; }
}
