using BeaverX.Admin.MooSql.Mapping;
using mooSQL.data;

namespace BeaverX.Admin.MooSql;

/// <summary>
/// 在 building 阶段注入共享 Translator 的 ClientFactory。
/// </summary>
public sealed class AdminMooSqlClientBuilder : DBClientBuilder
{
    protected override void buildingCash()
    {
        base.buildingCash();
        useClientFactory(new SharedTranslatorClientFactory(client));
    }
}
