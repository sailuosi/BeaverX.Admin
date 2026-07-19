using System.Linq.Expressions;
using BeaverX.Domain.Entities;
using BeaverX.Domain.Repositories;
using mooSQL.data;
using mooSQL.linq;

namespace BeaverX.Admin.MooSql.Repositories;

public sealed class MooRepository<TEntity> : IRepository<TEntity>
    where TEntity : class, IEntity<long>, new()
{
    private readonly MooSqlSession _session;
    private readonly IServiceProvider _services;

    public MooRepository(MooSqlSession session, IServiceProvider services)
    {
        _session = session;
        _services = services;
    }

    private SooRepository<TEntity> Repo => _session.GetRepository<TEntity>();

    public IQueryable<TEntity> GetQueryable()
    {
        // 过渡期：返回 Ext LINQ；Application 需将 EF Include → Includes，并去掉 ExecuteUpdateAsync 等 EF API。
        IQueryable<TEntity> query = _session.Db.useQueryable<TEntity>();
        if (typeof(ISoftDelete).IsAssignableFrom(typeof(TEntity)))
        {
            return query.Where(x => !((ISoftDelete)x).IsDeleted);
        }

        return query;
    }

    public Task<TEntity?> FindAsync(long id, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var entity = Repo.GetById(id);
        if (entity is null || entity is ISoftDelete { IsDeleted: true })
        {
            return Task.FromResult<TEntity?>(null);
        }

        return Task.FromResult<TEntity?>(entity);
    }

    public async Task<TEntity> GetAsync(long id, CancellationToken cancellationToken = default)
    {
        var entity = await FindAsync(id, cancellationToken);
        if (entity is null)
        {
            throw new InvalidOperationException($"Entity {typeof(TEntity).Name} with id {id} was not found.");
        }

        return entity;
    }

    public Task<TEntity?> FindAsync(
        Expression<Func<TEntity, bool>> predicate,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var filtered = BeaverXEntityTranslatorSetup.CombineSoftDelete(predicate)!;
        return Task.FromResult<TEntity?>(Repo.GetFirst(filtered));
    }

    public Task<List<TEntity>> GetListAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var soft = BeaverXEntityTranslatorSetup.CombineSoftDelete<TEntity>(null);
        return Task.FromResult(soft == null ? Repo.GetList() : Repo.GetList(soft));
    }

    public Task<List<TEntity>> GetListAsync(
        Expression<Func<TEntity, bool>> predicate,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var filtered = BeaverXEntityTranslatorSetup.CombineSoftDelete(predicate)!;
        return Task.FromResult(Repo.GetList(filtered));
    }

    public Task<long> GetCountAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var soft = BeaverXEntityTranslatorSetup.CombineSoftDelete<TEntity>(null);
        var count = soft == null ? Repo.Count(x => true) : Repo.Count(soft);
        return Task.FromResult((long)count);
    }

    public Task<long> GetCountAsync(
        Expression<Func<TEntity, bool>> predicate,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var filtered = BeaverXEntityTranslatorSetup.CombineSoftDelete(predicate)!;
        return Task.FromResult((long)Repo.Count(filtered));
    }

    public Task<bool> AnyAsync(
        Expression<Func<TEntity, bool>> predicate,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var filtered = BeaverXEntityTranslatorSetup.CombineSoftDelete(predicate)!;
        return Task.FromResult(Repo.IsAny(filtered));
    }

    public Task<TEntity> InsertAsync(
        TEntity entity,
        bool autoSave = false,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_session.UnitOfWork is { } uow)
        {
            uow.Insert(entity);
        }
        else
        {
            Repo.Insert(entity);
        }

        return Task.FromResult(entity);
    }

    public Task<TEntity> UpdateAsync(
        TEntity entity,
        bool autoSave = false,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_session.UnitOfWork is { } uow)
        {
            uow.Update(entity);
        }
        else
        {
            Repo.Update(entity);
        }

        return Task.FromResult(entity);
    }

    public Task DeleteAsync(
        TEntity entity,
        bool autoSave = false,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (entity is ISoftDelete)
        {
            BeaverXEntityTranslatorSetup.ApplySoftDelete(entity, _services);
            return UpdateAsync(entity, autoSave, cancellationToken);
        }

        if (_session.UnitOfWork is { } uow)
        {
            uow.Delete(entity);
        }
        else
        {
            Repo.Delete(entity);
        }

        return Task.CompletedTask;
    }

    public async Task DeleteAsync(
        long id,
        bool autoSave = false,
        CancellationToken cancellationToken = default)
    {
        var entity = await FindAsync(id, cancellationToken);
        if (entity is null)
        {
            return;
        }

        await DeleteAsync(entity, autoSave, cancellationToken);
    }

    public Task InsertManyAsync(
        IEnumerable<TEntity> entities,
        bool autoSave = false,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_session.UnitOfWork is { } uow)
        {
            uow.InsertRange(entities);
        }
        else
        {
            Repo.InsertRange(entities);
        }

        return Task.CompletedTask;
    }

    public Task UpdateManyAsync(
        IEnumerable<TEntity> entities,
        bool autoSave = false,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        foreach (var entity in entities)
        {
            UpdateAsync(entity, autoSave, cancellationToken).GetAwaiter().GetResult();
        }

        return Task.CompletedTask;
    }

    public Task DeleteManyAsync(
        IEnumerable<TEntity> entities,
        bool autoSave = false,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        foreach (var entity in entities)
        {
            DeleteAsync(entity, autoSave, cancellationToken).GetAwaiter().GetResult();
        }

        return Task.CompletedTask;
    }

    public Task DeleteManyAsync(
        Expression<Func<TEntity, bool>> predicate,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var list = Repo.GetList(predicate);
        return DeleteManyAsync(list, autoSave: false, cancellationToken);
    }
}
