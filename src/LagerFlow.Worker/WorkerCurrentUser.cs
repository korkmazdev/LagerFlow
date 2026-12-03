using LagerFlow.Application.Abstractions;

namespace LagerFlow.Worker;

public class WorkerCurrentUser : ICurrentUser
{
    public string Name => "erp-import";
}
