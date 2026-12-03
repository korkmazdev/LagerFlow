namespace LagerFlow.Application.Abstractions;

/// <summary>
/// Who is doing the current operation. The API reads it from the JWT,
/// the worker is always "erp-import". Used for audit fields.
/// </summary>
public interface ICurrentUser
{
    string Name { get; }
}
