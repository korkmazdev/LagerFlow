namespace LagerFlow.Domain.Common;

/// <summary>
/// Thrown when a business rule is broken. The API maps this to 400/409
/// so we don't leak stack traces for things that are really user errors.
/// </summary>
public class DomainException(string message) : Exception(message);
