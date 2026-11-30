namespace Application.Entities;

// Legacy CLR name retained for API compatibility: this entity is an event participation.
public sealed class Guest
{
    public long Id { get; set; }
    public long PersonId { get; set; }
    public GuestPerson Person { get; set; } = new();
    public Guid PublicId { get; set; } = Guid.NewGuid();
    public long EventId { get; set; }
    public long GroupId { get; set; }
    public long? ParentGuestId { get; set; }
    public long? PlacementId { get; set; }
    public int? PlacementSeatNumber { get; set; }
    public long CreatedByUserId { get; set; }
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public required string Name { get => Person.Name; set => Person.Name = value; }
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public string? Email { get => Person.Email; set => Person.Email = value; }
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public string? Phone { get => Person.Phone; set => Person.Phone = value; }
    public string Status { get; set; } = "saved";
    public string? Meta { get; set; } // JSON metadata
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    public bool ManagerApproved { get; set; }
    public string? InvitationTokenHash { get; set; }
    public string? InvitationEmail { get; set; }
    public string? InvitationPageSnapshot { get; set; }
    public string? InvitationTicketSnapshot { get; set; }
    public DateTimeOffset? InvitationSentAt { get; set; }
    public DateTimeOffset? InvitationResponseAt { get; set; }
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public DateTimeOffset? ConsentAcceptedAt { get => Person.ConsentAcceptedAt; set => Person.ConsentAcceptedAt = value; }
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public long? ConsentDocumentId { get => Person.ConsentDocumentId; set => Person.ConsentDocumentId = value; }
    public long? DeliveryOwnerGuestId { get; set; }
    public DateTimeOffset? TicketSentAt { get; set; }
    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public long? DeletedByUserId { get; set; }
    
    // Navigation properties
    public Event? Event { get; set; }
    public Group? Group { get; set; }
    public Guest? ParentGuest { get; set; }
    public ICollection<Guest> Companions { get; set; } = [];
    public User? CreatedByUser { get; set; }
    public User? DeletedByUser { get; set; }
    public GuestCategory? GuestCategory { get; set; }
    public ICollection<GuestTag> GuestTags { get; set; } = [];
    public ICollection<GuestDecision> Decisions { get; set; } = [];
}
