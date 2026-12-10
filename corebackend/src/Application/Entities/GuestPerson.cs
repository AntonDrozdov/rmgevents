namespace Application.Entities;

/// <summary>A person shared by independent event participations.</summary>
public sealed class GuestPerson
{
    public long Id { get; set; }
    private string _name = "";
    public string Name
    {
        get => _name;
        set
        {
            if (_name == value) return;
            var tokens = value.Split((char[]?)null, 3, StringSplitOptions.RemoveEmptyEntries);
            _name = value;
            Surname = tokens.ElementAtOrDefault(0) ?? "";
            FirstName = tokens.ElementAtOrDefault(1) ?? "";
            Patronymic = tokens.ElementAtOrDefault(2) ?? "";
        }
    }
    public string Surname { get; private set; } = "";
    public string FirstName { get; private set; } = "";
    public string Patronymic { get; private set; } = "";

    public void SetName(GuestNameParts parts)
    {
        var surname = parts.Surname?.Trim() ?? "";
        var firstName = parts.FirstName?.Trim() ?? "";
        var patronymic = parts.Patronymic?.Trim() ?? "";
        var name = string.Join(" ", new[] { surname, firstName, patronymic }.Where(part => part.Length > 0));
        if (name.Length is 0 or > 255 || name.Any(char.IsControl))
            throw new InvalidOperationException("Проверьте ФИО гостя. Допустимая длина — до 255 символов.");

        _name = name;
        Surname = surname;
        FirstName = firstName;
        Patronymic = patronymic;
    }

    public string? Email { get; set; }
    public string? Phone { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ConsentAcceptedAt { get; set; }
    public long? ConsentDocumentId { get; set; }
    public ICollection<Guest> Participations { get; set; } = [];
}

public sealed record GuestNameParts(string? Surname, string? FirstName, string? Patronymic);
