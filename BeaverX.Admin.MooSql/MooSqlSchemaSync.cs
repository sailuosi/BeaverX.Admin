using BeaverX.Admin.Domain.Config;
using BeaverX.Admin.Domain.Dict;
using BeaverX.Admin.Domain.Exports;
using BeaverX.Admin.Domain.Messages;
using BeaverX.Admin.Domain.Messaging;
using BeaverX.Admin.Domain.Payment;
using BeaverX.Admin.Domain.Rbac;
using BeaverX.Admin.Domain.Scheduling;
using BeaverX.Admin.Domain.Ticket;
using Microsoft.Extensions.Logging;
using mooSQL.data;

namespace BeaverX.Admin.MooSql;

/// <summary>
/// DEBUG 下按实体自动建表/补列（createAuto）。库本身须事先存在。
/// </summary>
public static class MooSqlSchemaSync
{
    public static void EnsureTables(DBInstance db, ILogger? logger = null)
    {
        var creator = new DBTableCreator { DBLive = db }.autoMode();
        creator
            .createTable<User>()
            .createTable<Role>()
            .createTable<Menu>()
            .createTable<UserRole>()
            .createTable<RoleMenu>()
            .createTable<UserRefreshToken>()
            .createTable<DictType>()
            .createTable<DictData>()
            .createTable<SysConfig>()
            .createTable<UserMessage>()
            .createTable<LocalMessageOutbox>()
            .createTable<ExportTask>()
            .createTable<PaymentChannel>()
            .createTable<PaymentOrder>()
            .createTable<PaymentRefund>()
            .createTable<PaymentNotifyLog>()
            .createTable<ScheduledJob>()
            .createTable<ScheduledJobLog>()
            .createTable<WorkTicket>();

        logger?.LogInformation(
            "mooSQL DEBUG schema sync finished.{NewLine}{Progress}",
            Environment.NewLine,
            creator.WorkingProgress);
    }
}
