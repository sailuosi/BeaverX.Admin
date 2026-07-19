using BeaverX.Admin.Domain;
using BeaverX.Admin.MooSql.Mapping;
using BeaverX.Admin.MooSql.Repositories;
using BeaverX.Core.Modules;
using BeaverX.Domain.IdGeneration;
using BeaverX.Domain.Repositories;
using BeaverX.Domain.Uow;
using IdGen.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using mooSQL.data;

namespace BeaverX.Admin.MooSql;

[DependsOn(typeof(BeaverXAdminDomainModule))]
public class BeaverXAdminMooSqlModule : BeaverXModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        var services = context.Services;
        var configuration = context.Configuration;

        var idGenOptions = configuration.GetSection(IdGenOptions.SectionName).Get<IdGenOptions>()
            ?? new IdGenOptions();
        services.Configure<IdGenOptions>(configuration.GetSection(IdGenOptions.SectionName));
        services.AddIdGen(idGenOptions.GeneratorId);
        services.AddSingleton<IIdGenerator<long>, SnowflakeEntityIdGenerator>();

        services.AddSingleton<DBInsCash>(sp =>
        {
            var connectionString = configuration.GetConnectionString("Default")
                ?? throw new InvalidOperationException("Connection string 'Default' is required.");
            var idGenerator = sp.GetRequiredService<IIdGenerator<long>>();

            var cash = new AdminMooSqlClientBuilder()
                .useEntityAnalyser(new BeaverXEntityAnalyser())
                .useEntityTranslate(et => BeaverXEntityTranslatorSetup.Configure(et, idGenerator, sp))
                .useDataBase(0, () => new DataBase
                {
                    dbType = DataBaseType.PostgreSQL,
                    DBConnectStr = connectionString,
                    name = "default",
                    index = 0
                })
                .doBuild();

#if DEBUG
            var logger = sp.GetService<ILoggerFactory>()?.CreateLogger("BeaverX.Admin.MooSql.SchemaSync");
            MooSqlSchemaSync.EnsureTables(cash.getInstance(0), logger);
#endif

            return cash;
        });

        services.AddScoped<MooSqlSession>();
        services.AddScoped(typeof(IRepository<>), typeof(MooRepository<>));
        services.AddScoped<IUnitOfWork, MooUnitOfWork>();
    }
}
