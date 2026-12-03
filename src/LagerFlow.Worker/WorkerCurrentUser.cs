using LagerFlow.Application.Abstractions;

namespace LagerFlow.Worker;

public class WorkerCurrentUser : ICurrentUser
{
    public string Name => "erp-import";
    public Guid? UserId => null;
    public string? IpAddress => null;
    public string? UserAgent => null;
}
