using System.Threading;
using mooSQL.data;

namespace BeaverX.Admin.MooSql;

/// <summary>
/// 提供默认库连接，并在 IUnitOfWork 作用域内把写操作绑定到同一 SooUnitOfWork 批事务。
/// </summary>
public sealed class MooSqlSession
{
    private static readonly AsyncLocal<SooUnitOfWork?> CurrentUow = new();

    private readonly DBInsCash _cash;
    private readonly int _position;

    public MooSqlSession(DBInsCash cash, int position = 0)
    {
        _cash = cash;
        _position = position;
    }

    public DBInstance Db => _cash.getInstance(_position);

    public SooUnitOfWork? UnitOfWork => CurrentUow.Value;

    public SooRepository<T> GetRepository<T>() where T : class, new() => Db.useRepo<T>();

    public IDisposable BeginUnitOfWork(out SooUnitOfWork uow)
    {
        if (CurrentUow.Value != null)
        {
            throw new InvalidOperationException("Nested BeaverX IUnitOfWork is not supported on the mooSQL adapter.");
        }

        var created = Db.useWork();
        CurrentUow.Value = created;
        uow = created;
        return new UowScope(created);
    }

    private sealed class UowScope : IDisposable
    {
        private readonly SooUnitOfWork _uow;
        private int _disposed;

        public UowScope(SooUnitOfWork uow) => _uow = uow;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            if (ReferenceEquals(CurrentUow.Value, _uow))
            {
                CurrentUow.Value = null;
            }

            _uow.Dispose();
        }
    }
}
