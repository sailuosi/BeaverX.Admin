using BeaverX.Admin.Domain.Exports;
using BeaverX.Admin.Domain.Shared.Exports;
using BeaverX.Admin.MooSql;
using BeaverX.Core.Dependency;
using BeaverX.Domain.Repositories;
using mooSQL.data;
using mooSQL.linq;

namespace BeaverX.Admin.Application.Exports;

/// <summary>
/// 导出任务消费侧编排：认领、重试恢复等，幂等由 export_tasks 状态保证。
/// </summary>
public class ExportTaskMessageService : IScopedDependency
{
    private readonly IRepository<ExportTask> _exportTaskRepository;
    private readonly MooSqlSession _session;

    public ExportTaskMessageService(
        IRepository<ExportTask> exportTaskRepository,
        MooSqlSession session)
    {
        _exportTaskRepository = exportTaskRepository;
        _session = session;
    }

    public async Task<bool> TryClaimForProcessingAsync(
        long taskId,
        CancellationToken cancellationToken = default)
    {
        var task = await _exportTaskRepository.FindAsync(x => x.Id == taskId, cancellationToken);
        if (task == null)
        {
            return false;
        }

        if (task.Status is ExportTaskStatus.Completed or ExportTaskStatus.Failed)
        {
            return false;
        }

        if (task.Status == ExportTaskStatus.Processing)
        {
            return false;
        }

        cancellationToken.ThrowIfCancellationRequested();
        var claimed = _session.Db.useDbBus<ExportTask>()
            .Where(x => x.Id == taskId && x.Status == ExportTaskStatus.Pending)
            .Set(x => x.Status, ExportTaskStatus.Processing)
            .DoUpdate();

        return claimed > 0;
    }

    public async Task ResetForRetryAsync(long taskId, CancellationToken cancellationToken = default)
    {
        var task = await _exportTaskRepository.FindAsync(x => x.Id == taskId, cancellationToken);
        if (task == null || task.Status != ExportTaskStatus.Processing)
        {
            return;
        }

        task.Status = ExportTaskStatus.Pending;
        await _exportTaskRepository.UpdateAsync(task, cancellationToken: cancellationToken);
    }

    public Task ResetStuckProcessingAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _session.Db.useDbBus<ExportTask>()
            .Where(x => x.Status == ExportTaskStatus.Processing)
            .Set(x => x.Status, ExportTaskStatus.Pending)
            .DoUpdate();

        return Task.CompletedTask;
    }

    public async Task<List<long>> GetRepublishTaskIdsAsync(CancellationToken cancellationToken = default)
    {
        var items = await _exportTaskRepository.GetListAsync(
            x => x.Status == ExportTaskStatus.Pending,
            cancellationToken);

        return items
            .OrderBy(x => x.Id)
            .Select(x => x.Id)
            .ToList();
    }
}
