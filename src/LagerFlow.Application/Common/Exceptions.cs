namespace LagerFlow.Application.Common;

public class NotFoundException(string resource, object key)
    : Exception($"{resource} '{key}' was not found.");

/// <summary>Someone else changed the data in the meantime (optimistic concurrency).</summary>
public class ConflictException(string message) : Exception(message);
