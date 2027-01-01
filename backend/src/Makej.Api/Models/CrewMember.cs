namespace Makej.Api.Models;

public class CrewMember
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public string Name { get; private set; }
    public string? Nickname { get; private set; }

    public CrewMember(string name, string? nickname = null)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException(
                "Crew member name cant be empty", nameof(name)
            );

        if (name.Trim().Length > 100)
            throw new ArgumentException(
                "Crew member name cant be longer than 100 chars", nameof(name)
            );

        if (!string.IsNullOrWhiteSpace(nickname) && nickname.Trim().Length > 50)
            throw new ArgumentException(
                "Crew member nickname cant be longer than 50 chars", nameof(nickname)
            );

        Name = name.Trim();
        Nickname = string.IsNullOrWhiteSpace(nickname) ? null : nickname.Trim();
    }
}
