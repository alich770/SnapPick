namespace SnapPick.Common.Interfaces;

// The logged-in user, as seen by the data and business layers (implemented in the API from the JWT).
public interface ICurrentUser
{
    int? Id { get; }
    string? Role { get; }
    string? Name { get; }
    bool IsAdmin { get; }
    // Admin or operations manager.
    bool IsManagement { get; }
}
