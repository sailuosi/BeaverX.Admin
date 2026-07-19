using BeaverX.Admin.Application.Caching;
using BeaverX.Admin.Application.Contracts.Dict;
using BeaverX.Admin.Application.Contracts.Dict.Dtos;
using BeaverX.Admin.Application.Contracts.Rbac.Dtos;
using BeaverX.Admin.Application.Rbac;
using BeaverX.Admin.Domain.Dict;
using BeaverX.Admin.MooSql;
using BeaverX.Core.Dependency;
using BeaverX.Domain.Repositories;
using mooSQL.data;

namespace BeaverX.Admin.Application.Dict;

public class DictTypeAppService : IDictTypeAppService, IScopedDependency
{
    private readonly IRepository<DictType> _dictTypeRepository;
    private readonly IRepository<DictData> _dictDataRepository;
    private readonly AppCacheInvalidator _cacheInvalidator;
    private readonly MooSqlSession _session;

    public DictTypeAppService(
        IRepository<DictType> dictTypeRepository,
        IRepository<DictData> dictDataRepository,
        AppCacheInvalidator cacheInvalidator,
        MooSqlSession session)
    {
        _dictTypeRepository = dictTypeRepository;
        _dictDataRepository = dictDataRepository;
        _cacheInvalidator = cacheInvalidator;
        _session = session;
    }

    public Task<PagedResultDto<DictTypeDto>> GetListAsync(
        DictTypeQueryDto input,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var keyword = input.Keyword?.Trim();

        var page = _session.GetRepository<DictType>().GetPageList(input.PageSize, input.Page, (c, d) =>
        {
            if (!string.IsNullOrWhiteSpace(keyword))
            {
                c.sinkOR()
                    .whereLike(() => d.Code, keyword)
                    .whereLike(() => d.Name, keyword)
                    .rise();
            }

            if (input.IsEnabled.HasValue)
            {
                c.where(() => d.IsEnabled, input.IsEnabled.Value);
            }

            c.orderByDesc(() => d.CreationTime);
        });

        return Task.FromResult(new PagedResultDto<DictTypeDto>
        {
            Total = page.Total,
            Items = page.Items.Select(DictMapper.ToDictTypeDto).ToList()
        });
    }

    public async Task<DictTypeDto> GetAsync(long id, CancellationToken cancellationToken = default)
    {
        var entity = await _dictTypeRepository.GetAsync(id, cancellationToken);
        return DictMapper.ToDictTypeDto(entity);
    }

    public async Task<DictTypeDto> CreateAsync(
        CreateDictTypeDto input,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(input.Code) || string.IsNullOrWhiteSpace(input.Name))
        {
            throw new BusinessException("字典类型编码和名称不能为空");
        }

        var code = input.Code.Trim();
        if (await _dictTypeRepository.AnyAsync(x => x.Code == code, cancellationToken))
        {
            throw new BusinessException("字典类型编码已存在");
        }

        var entity = new DictType
        {
            Code = code,
            Name = input.Name.Trim(),
            Remark = input.Remark?.Trim(),
            IsEnabled = input.IsEnabled
        };

        await _dictTypeRepository.InsertAsync(entity, cancellationToken: cancellationToken);
        return DictMapper.ToDictTypeDto(entity);
    }

    public async Task<DictTypeDto> UpdateAsync(
        long id,
        UpdateDictTypeDto input,
        CancellationToken cancellationToken = default)
    {
        var entity = await _dictTypeRepository.GetAsync(id, cancellationToken);

        if (input.Name != null)
        {
            entity.Name = input.Name.Trim();
        }

        if (input.Remark != null)
        {
            entity.Remark = string.IsNullOrWhiteSpace(input.Remark) ? null : input.Remark.Trim();
        }

        if (input.IsEnabled.HasValue)
        {
            entity.IsEnabled = input.IsEnabled.Value;
        }

        await _dictTypeRepository.UpdateAsync(entity, cancellationToken: cancellationToken);
        await _cacheInvalidator.InvalidateDictOptionsAsync(entity.Code, cancellationToken);
        return DictMapper.ToDictTypeDto(entity);
    }

    public async Task DeleteAsync(long id, CancellationToken cancellationToken = default)
    {
        var entity = await _dictTypeRepository.GetAsync(id, cancellationToken);

        if (await _dictDataRepository.AnyAsync(x => x.DictTypeId == id, cancellationToken))
        {
            throw new BusinessException("请先删除该字典类型下的字典数据");
        }

        await _dictTypeRepository.DeleteAsync(id, cancellationToken: cancellationToken);
        await _cacheInvalidator.InvalidateDictOptionsAsync(entity.Code, cancellationToken);
    }
}
