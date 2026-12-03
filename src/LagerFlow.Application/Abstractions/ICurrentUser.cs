namespace LagerFlow.Application.Abstractions;

/// <summary>
/// Who is doing the current operation and from where. The API reads it from the
/// JWT and the HTTP request, the worker is always "erp-import". Used for audit fields.
/// </summary>
public interface ICurrentUser
{
    string Name { get; }
    Guid? UserId { get; }
    string? IpAddress { get; }
    string? UserAgent { get; }
}
