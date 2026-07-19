using BeaverX.Admin.Application.Caching;
using BeaverX.Admin.Application.Contracts.Caching;
using BeaverX.Admin.Application.Contracts.Dict;
using BeaverX.Admin.Application.Contracts.Dict.Dtos;
using BeaverX.Admin.Domain.Dict;
using BeaverX.Core.Dependency;
using BeaverX.Domain.Repositories;

namespace BeaverX.Admin.Application.Dict;

public class DictDataAppService : IDictDataAppService, IScopedDependency
{
    private readonly IRepository<DictType> _dictTypeRepository;
    private readonly IRepository<DictData> _dictDataRepository;
    private readonly ICacheService _cache;
    private readonly AppCacheInvalidator _cacheInvalidator;

    public DictDataAppService(
        IRepository<DictType> dictTypeRepository,
        IRepository<DictData> dictDataRepository,
        ICacheService cache,
        AppCacheInvalidator cacheInvalidator)
    {
        _dictTypeRepository = dictTypeRepository;
        _dictDataRepository = dictDataRepository;
        _cache = cache;
        _cacheInvalidator = cacheInvalidator;
    }

    public async Task<List<DictDataDto>> GetListAsync(
        DictDataQueryDto input,
        CancellationToken cancellationToken = default)
    {
        long? dictTypeId = input.DictTypeId;
        if (!dictTypeId.HasValue && !string.IsNullOrWhiteSpace(input.TypeCode))
        {
            var typeCode = input.TypeCode.Trim();
            var dictType = await _dictTypeRepository.FindAsync(x => x.Code == typeCode, cancellationToken);
            if (dictType == null)
            {
                return [];
            }

            dictTypeId = dictType.Id;
        }

        var keyword = input.Keyword?.Trim();
        var items = await _dictDataRepository.GetListAsync(
            x =>
                (!dictTypeId.HasValue || x.DictTypeId == dictTypeId.Value) &&
                (string.IsNullOrWhiteSpace(keyword) ||
                 x.Label.Contains(keyword) ||
                 x.Value.Contains(keyword)) &&
                (!input.IsEnabled.HasValue || x.IsEnabled == input.IsEnabled.Value),
            cancellationToken);

        await PopulateDictTypesAsync(items, cancellationToken);

        return items
            .OrderBy(x => x.Sort)
            .ThenByDescending(x => x.CreationTime)
            .Select(DictMapper.ToDictDataDto)
            .ToList();
    }

    public Task<List<DictOptionDto>> GetOptionsByTypeCodeAsync(
        string typeCode,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(typeCode))
        {
            throw new BusinessException("字典类型编码不能为空");
        }

        var code = typeCode.Trim();
        return _cache.GetOrSetAsync(
            CacheKeys.DictOptions(code),
            async ct =>
            {
                var dictType = await _dictTypeRepository.FindAsync(x => x.Code == code, ct);
                if (dictType == null || !dictType.IsEnabled)
                {
                    return [];
                }

                var items = await _dictDataRepository.GetListAsync(
                    x => x.DictTypeId == dictType.Id && x.IsEnabled,
                    ct);

                return items
                    .OrderBy(x => x.Sort)
                    .ThenBy(x => x.Id)
                    .Select(x => new DictOptionDto
                    {
                        Label = x.Label,
                        Value = x.Value,
                        ListClass = x.ListClass
                    })
                    .ToList();
            },
            CacheDurations.Dict,
            cancellationToken);
    }

    public async Task<DictDataDto> GetAsync(long id, CancellationToken cancellationToken = default)
    {
        var entity = await FindWithTypeAsync(id, cancellationToken);
        return DictMapper.ToDictDataDto(entity);
    }

    public async Task<DictDataDto> CreateAsync(
        CreateDictDataDto input,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(input.Label) || string.IsNullOrWhiteSpace(input.Value))
        {
            throw new BusinessException("字典标签和值不能为空");
        }

        await EnsureDictTypeExistsAsync(input.DictTypeId, cancellationToken);

        var value = input.Value.Trim();
        if (await _dictDataRepository.AnyAsync(
                x => x.DictTypeId == input.DictTypeId && x.Value == value,
                cancellationToken))
        {
            throw new BusinessException("该字典类型下已存在相同的字典值");
        }

        var entity = new DictData
        {
            DictTypeId = input.DictTypeId,
            Label = input.Label.Trim(),
            Value = value,
            Sort = input.Sort,
            IsEnabled = input.IsEnabled,
            CssClass = input.CssClass?.Trim(),
            ListClass = input.ListClass?.Trim(),
            Remark = input.Remark?.Trim()
        };

        await _dictDataRepository.InsertAsync(entity, cancellationToken: cancellationToken);
        var result = DictMapper.ToDictDataDto(await FindWithTypeAsync(entity.Id, cancellationToken));
        await _cacheInvalidator.InvalidateDictOptionsAsync(result.DictTypeCode, cancellationToken);
        return result;
    }

    public async Task<DictDataDto> UpdateAsync(
        long id,
        UpdateDictDataDto input,
        CancellationToken cancellationToken = default)
    {
        var entity = await FindWithTypeAsync(id, cancellationToken);
        var typeCode = entity.DictType.Code;

        if (input.Label != null)
        {
            entity.Label = input.Label.Trim();
        }

        if (input.Value != null)
        {
            var value = input.Value.Trim();
            if (await _dictDataRepository.AnyAsync(
                    x => x.DictTypeId == entity.DictTypeId && x.Value == value && x.Id != id,
                    cancellationToken))
            {
                throw new BusinessException("该字典类型下已存在相同的字典值");
            }

            entity.Value = value;
        }

        if (input.Sort.HasValue)
        {
            entity.Sort = input.Sort.Value;
        }

        if (input.IsEnabled.HasValue)
        {
            entity.IsEnabled = input.IsEnabled.Value;
        }

        if (input.CssClass != null)
        {
            entity.CssClass = string.IsNullOrWhiteSpace(input.CssClass) ? null : input.CssClass.Trim();
        }

        if (input.ListClass != null)
        {
            entity.ListClass = string.IsNullOrWhiteSpace(input.ListClass) ? null : input.ListClass.Trim();
        }

        if (input.Remark != null)
        {
            entity.Remark = string.IsNullOrWhiteSpace(input.Remark) ? null : input.Remark.Trim();
        }

        await _dictDataRepository.UpdateAsync(entity, cancellationToken: cancellationToken);
        await _cacheInvalidator.InvalidateDictOptionsAsync(typeCode, cancellationToken);
        return DictMapper.ToDictDataDto(entity);
    }

    public async Task DeleteAsync(long id, CancellationToken cancellationToken = default)
    {
        var entity = await FindWithTypeAsync(id, cancellationToken);
        var typeCode = entity.DictType.Code;
        await _dictDataRepository.DeleteAsync(id, cancellationToken: cancellationToken);
        await _cacheInvalidator.InvalidateDictOptionsAsync(typeCode, cancellationToken);
    }

    private async Task EnsureDictTypeExistsAsync(long dictTypeId, CancellationToken cancellationToken)
    {
        if (!await _dictTypeRepository.AnyAsync(x => x.Id == dictTypeId, cancellationToken))
        {
            throw new BusinessException("字典类型不存在");
        }
    }

    private async Task<DictData> FindWithTypeAsync(long id, CancellationToken cancellationToken)
    {
        var entity = await _dictDataRepository.FindAsync(x => x.Id == id, cancellationToken);
        if (entity == null)
        {
            throw new BusinessException($"字典数据不存在: {id}");
        }

        await PopulateDictTypesAsync([entity], cancellationToken);
        return entity;
    }

    private async Task PopulateDictTypesAsync(IReadOnlyList<DictData> items, CancellationToken cancellationToken)
    {
        if (items.Count == 0)
        {
            return;
        }

        var typeIds = items.Select(x => x.DictTypeId).Distinct().ToList();
        var types = await _dictTypeRepository.GetListAsync(x => typeIds.Contains(x.Id), cancellationToken);
        var typeMap = types.ToDictionary(x => x.Id);

        foreach (var item in items)
        {
            if (typeMap.TryGetValue(item.DictTypeId, out var dictType))
            {
                item.DictType = dictType;
            }
        }
    }
}
