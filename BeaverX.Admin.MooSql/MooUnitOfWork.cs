using BeaverX.Domain.Uow;
using mooSQL.data;

namespace BeaverX.Admin.MooSql;

public sealed class MooUnitOfWork : IUnitOfWork
{
    private readonly MooSqlSession _session;

    public MooUnitOfWork(MooSqlSession session)
    {
        _session = session;
    }

    public async Task ExecuteAsync(
        Func<CancellationToken, Task> action,
        CancellationToken cancellationToken = default)
    {
        using var scope = _session.BeginUnitOfWork(out SooUnitOfWork uow);
        try
        {
            await action(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            uow.Commit();
        }
        catch
        {
            throw;
        }
    }

    public void Dispose()
    {
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
