using mooSQL.data;

namespace BeaverX.Admin.MooSql;

/// <summary>
/// 让仓储 / SQLBuilder / Savable 共用同一已配置的 EntityTranslator。
/// </summary>
public sealed class SharedTranslatorClientFactory : DBClientFactory
{
    private readonly MooClient _client;

    public SharedTranslatorClientFactory(MooClient client)
    {
        _client = client;
    }

    public override EntityTranslator getEntityTranslator() => _client.Translator;
}
