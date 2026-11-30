namespace Application.Entities;

/// <summary>A person shared by independent event participations.</summary>
public sealed class GuestPerson
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ConsentAcceptedAt { get; set; }
    public long? ConsentDocumentId { get; set; }
    public ICollection<Guest> Participations { get; set; } = [];
}
