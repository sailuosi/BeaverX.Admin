using BeaverX.Admin.Application.Caching;
using BeaverX.Admin.Application.Contracts.Caching;
using BeaverX.Admin.Application.Contracts.Config;
using BeaverX.Admin.Application.Contracts.Config.Dtos;
using BeaverX.Admin.Application.Contracts.Rbac.Dtos;
using BeaverX.Admin.Application.Rbac;
using BeaverX.Admin.Domain.Config;
using BeaverX.Admin.MooSql;
using BeaverX.Core.Dependency;
using BeaverX.Domain.Repositories;
using mooSQL.data;

namespace BeaverX.Admin.Application.Config;

public class ConfigAppService : IConfigAppService, IScopedDependency
{
    private readonly IRepository<SysConfig> _configRepository;
    private readonly ICacheService _cache;
    private readonly AppCacheInvalidator _cacheInvalidator;
    private readonly MooSqlSession _session;

    public ConfigAppService(
        IRepository<SysConfig> configRepository,
        ICacheService cache,
        AppCacheInvalidator cacheInvalidator,
        MooSqlSession session)
    {
        _configRepository = configRepository;
        _cache = cache;
        _cacheInvalidator = cacheInvalidator;
        _session = session;
    }

    public Task<PagedResultDto<ConfigDto>> GetListAsync(
        ConfigQueryDto input,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var keyword = input.Keyword?.Trim();
        var group = input.Group?.Trim();

        var page = _session.GetRepository<SysConfig>().GetPageList(input.PageSize, input.Page, (c, x) =>
        {
            if (!string.IsNullOrWhiteSpace(keyword))
            {
                c.sinkOR()
                    .whereLike(() => x.Key, keyword)
                    .whereLike(() => x.Label, keyword)
                    .whereLike(() => x.Value, keyword)
                    .rise();
            }

            if (!string.IsNullOrWhiteSpace(group))
            {
                c.where(() => x.Group!, group);
            }

            if (input.IsEnabled.HasValue)
            {
                c.where(() => x.IsEnabled, input.IsEnabled.Value);
            }

            c.orderBy(() => x.Group!)
                .orderBy(() => x.Sort)
                .orderByDesc(() => x.CreationTime);
        });

        return Task.FromResult(new PagedResultDto<ConfigDto>
        {
            Total = page.Total,
            Items = page.Items.Select(ToDto).ToList()
        });
    }

    public Task<List<string>> GetGroupsAsync(CancellationToken cancellationToken = default) =>
        _cache.GetOrSetAsync(
            CacheKeys.ConfigGroups,
            async ct =>
            {
                var items = await _configRepository.GetListAsync(ct);
                return items
                    .Where(x => x.Group != null && x.Group != string.Empty)
                    .Select(x => x.Group!)
                    .Distinct()
                    .OrderBy(x => x)
                    .ToList();
            },
            CacheDurations.Config,
            cancellationToken);

    public async Task<ConfigDto> GetAsync(long id, CancellationToken cancellationToken = default)
    {
        var entity = await FindAsync(id, cancellationToken);
        return ToDto(entity);
    }

    public async Task<ConfigDto?> GetByKeyAsync(string key, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            throw new BusinessException("配置键不能为空");
        }

        var normalizedKey = key.Trim();
        return await _cache.GetOrSetAsync(
            CacheKeys.ConfigByKey(normalizedKey),
            async ct =>
            {
                var entity = await _configRepository.FindAsync(x => x.Key == normalizedKey, ct);
                return entity == null ? null : ToDto(entity);
            },
            CacheDurations.Config,
            cancellationToken);
    }

    public async Task<ConfigDto> CreateAsync(
        CreateConfigDto input,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(input.Key) ||
            string.IsNullOrWhiteSpace(input.Value) ||
            string.IsNullOrWhiteSpace(input.Label))
        {
            throw new BusinessException("配置键、标签和值不能为空");
        }

        var key = input.Key.Trim();
        if (await _configRepository.AnyAsync(x => x.Key == key, cancellationToken))
        {
            throw new BusinessException("配置键已存在");
        }

        var entity = new SysConfig
        {
            Key = key,
            Value = input.Value.Trim(),
            Label = input.Label.Trim(),
            Group = NormalizeGroup(input.Group),
            Remark = input.Remark?.Trim(),
            Sort = input.Sort,
            IsEnabled = input.IsEnabled
        };

        await _configRepository.InsertAsync(entity, cancellationToken: cancellationToken);
        await _cacheInvalidator.InvalidateConfigAsync(key, cancellationToken);
        return ToDto(entity);
    }

    public async Task<ConfigDto> UpdateAsync(
        long id,
        UpdateConfigDto input,
        CancellationToken cancellationToken = default)
    {
        var entity = await FindAsync(id, cancellationToken);

        if (input.Value != null)
        {
            entity.Value = input.Value.Trim();
        }

        if (input.Label != null)
        {
            entity.Label = input.Label.Trim();
        }

        if (input.Group != null)
        {
            entity.Group = NormalizeGroup(input.Group);
        }

        if (input.Remark != null)
        {
            entity.Remark = string.IsNullOrWhiteSpace(input.Remark) ? null : input.Remark.Trim();
        }

        if (input.Sort.HasValue)
        {
            entity.Sort = input.Sort.Value;
        }

        if (input.IsEnabled.HasValue)
        {
            entity.IsEnabled = input.IsEnabled.Value;
        }

        await _configRepository.UpdateAsync(entity, cancellationToken: cancellationToken);
        await _cacheInvalidator.InvalidateConfigAsync(entity.Key, cancellationToken);
        return ToDto(entity);
    }

    public async Task DeleteAsync(long id, CancellationToken cancellationToken = default)
    {
        var entity = await FindAsync(id, cancellationToken);
        await _configRepository.DeleteAsync(id, cancellationToken: cancellationToken);
        await _cacheInvalidator.InvalidateConfigAsync(entity.Key, cancellationToken);
    }

    private async Task<SysConfig> FindAsync(long id, CancellationToken cancellationToken)
    {
        var entity = await _configRepository.FindAsync(x => x.Id == id, cancellationToken);
        if (entity == null)
        {
            throw new BusinessException($"配置不存在: {id}");
        }

        return entity;
    }

    private static string? NormalizeGroup(string? group)
    {
        return string.IsNullOrWhiteSpace(group) ? null : group.Trim();
    }

    private static ConfigDto ToDto(SysConfig entity) => new()
    {
        Id = entity.Id,
        Key = entity.Key,
        Value = entity.Value,
        Label = entity.Label,
        Group = entity.Group,
        Remark = entity.Remark,
        Sort = entity.Sort,
        IsEnabled = entity.IsEnabled,
        CreationTime = entity.CreationTime
    };
}
