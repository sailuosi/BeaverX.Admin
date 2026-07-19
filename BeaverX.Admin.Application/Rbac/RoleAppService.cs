using BeaverX.Admin.Application.Caching;
using BeaverX.Admin.Application.Contracts.Rbac;
using BeaverX.Admin.Application.Contracts.Rbac.Dtos;
using BeaverX.Admin.Domain.Rbac;
using BeaverX.Admin.MooSql;
using BeaverX.Core.Dependency;
using BeaverX.Domain.Repositories;
using BeaverX.Domain.Uow;
using mooSQL.data;

namespace BeaverX.Admin.Application.Rbac;

public class RoleAppService : IRoleAppService, IScopedDependency
{
    private readonly IRepository<Role> _roleRepository;
    private readonly IRepository<Menu> _menuRepository;
    private readonly IRepository<RoleMenu> _roleMenuRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly AppCacheInvalidator _cacheInvalidator;
    private readonly MooSqlSession _session;

    public RoleAppService(
        IRepository<Role> roleRepository,
        IRepository<Menu> menuRepository,
        IRepository<RoleMenu> roleMenuRepository,
        IUnitOfWork unitOfWork,
        AppCacheInvalidator cacheInvalidator,
        MooSqlSession session)
    {
        _roleRepository = roleRepository;
        _menuRepository = menuRepository;
        _roleMenuRepository = roleMenuRepository;
        _unitOfWork = unitOfWork;
        _cacheInvalidator = cacheInvalidator;
        _session = session;
    }

    public async Task<PagedResultDto<RoleDto>> GetListAsync(RoleQueryDto input, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var keyword = input.Keyword?.Trim();

        var page = _session.GetRepository<Role>().GetPageList(input.PageSize, input.Page, (c, r) =>
        {
            if (!string.IsNullOrWhiteSpace(keyword))
            {
                c.sinkOR()
                    .whereLike(() => r.Code, keyword)
                    .whereLike(() => r.Name, keyword)
                    .rise();
            }

            if (input.IsEnabled.HasValue)
            {
                c.where(() => r.IsEnabled, input.IsEnabled.Value);
            }

            c.orderBy(() => r.Sort)
                .orderByDesc(() => r.CreationTime);
        });

        await PopulateRoleMenusAsync(page.Items, cancellationToken);

        var roleDtos = new List<RoleDto>();
        foreach (var item in page.Items)
        {
            roleDtos.Add(await ToRoleDtoAsync(item, cancellationToken));
        }

        return new PagedResultDto<RoleDto>
        {
            Total = page.Total,
            Items = roleDtos
        };
    }

    public async Task<RoleDto> GetAsync(long id, CancellationToken cancellationToken = default)
    {
        var role = await FindRoleWithRelationsAsync(id, cancellationToken);
        return await ToRoleDtoAsync(role, cancellationToken);
    }

    public async Task<RoleDto> CreateAsync(CreateRoleDto input, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(input.Code) || string.IsNullOrWhiteSpace(input.Name))
        {
            throw new BusinessException("角色编码和名称不能为空");
        }

        if (await _roleRepository.AnyAsync(x => x.Code == input.Code.Trim(), cancellationToken))
        {
            throw new BusinessException("角色编码已存在");
        }

        var role = new Role
        {
            Code = input.Code.Trim(),
            Name = input.Name.Trim(),
            Description = input.Description,
            Sort = input.Sort,
            IsEnabled = input.IsEnabled
        };

        await _roleRepository.InsertAsync(role, cancellationToken: cancellationToken);
        return RbacMapper.ToRoleDto(role);
    }

    public async Task<RoleDto> UpdateAsync(long id, UpdateRoleDto input, CancellationToken cancellationToken = default)
    {
        var role = await _roleRepository.GetAsync(id, cancellationToken);

        if (input.Name != null) role.Name = input.Name;
        if (input.Description != null) role.Description = input.Description;
        if (input.Sort.HasValue) role.Sort = input.Sort.Value;
        if (input.IsEnabled.HasValue) role.IsEnabled = input.IsEnabled.Value;

        await _roleRepository.UpdateAsync(role, cancellationToken: cancellationToken);
        if (input.IsEnabled.HasValue)
        {
            await _cacheInvalidator.BumpAccessVersionAsync(cancellationToken);
        }

        return await GetAsync(id, cancellationToken);
    }

    public async Task DeleteAsync(long id, CancellationToken cancellationToken = default)
    {
        await _roleRepository.DeleteAsync(id, cancellationToken: cancellationToken);
        await _cacheInvalidator.BumpAccessVersionAsync(cancellationToken);
    }

    public async Task AssignMenusAsync(long id, AssignRoleMenusDto input, CancellationToken cancellationToken = default)
    {
        var role = await _roleRepository.GetAsync(id, cancellationToken);
        var menuIds = RbacRoleHelper.IsSuperAdminRole(role.Code)
            ? await GetAllMenuIdsAsync(cancellationToken)
            : input.MenuIds;

        await _unitOfWork.ExecuteAsync(async ct =>
        {
            await ReplaceRoleMenusAsync(id, menuIds, ct);
        }, cancellationToken);

        await _cacheInvalidator.BumpAccessVersionAsync(cancellationToken);
    }

    private async Task<Role> FindRoleWithRelationsAsync(long id, CancellationToken cancellationToken)
    {
        var role = await _roleRepository.FindAsync(x => x.Id == id, cancellationToken);
        if (role == null)
        {
            throw new BusinessException($"角色不存在: {id}");
        }

        await PopulateRoleMenusAsync([role], cancellationToken);
        return role;
    }

    private async Task PopulateRoleMenusAsync(IEnumerable<Role> roles, CancellationToken cancellationToken)
    {
        var roleList = roles as IReadOnlyList<Role> ?? roles.ToList();
        if (roleList.Count == 0)
        {
            return;
        }

        var roleIds = roleList.Select(x => x.Id).ToList();
        var roleMenus = await _roleMenuRepository.GetListAsync(x => roleIds.Contains(x.RoleId), cancellationToken);
        var menusByRole = roleMenus
            .GroupBy(x => x.RoleId)
            .ToDictionary(g => g.Key, g => (ICollection<RoleMenu>)g.ToList());

        foreach (var role in roleList)
        {
            role.RoleMenus = menusByRole.GetValueOrDefault(role.Id) ?? [];
        }
    }

    private async Task<RoleDto> ToRoleDtoAsync(Role role, CancellationToken cancellationToken)
    {
        var dto = RbacMapper.ToRoleDto(role);
        if (RbacRoleHelper.IsSuperAdminRole(role.Code))
        {
            dto.MenuIds = await GetAllMenuIdsAsync(cancellationToken);
        }

        return dto;
    }

    private async Task<List<long>> GetAllMenuIdsAsync(CancellationToken cancellationToken) =>
        (await _menuRepository.GetListAsync(cancellationToken))
            .Select(x => x.Id)
            .ToList();

    private async Task ReplaceRoleMenusAsync(long roleId, IEnumerable<long> menuIds, CancellationToken cancellationToken)
    {
        var distinctIds = menuIds.Distinct().ToList();
        if (distinctIds.Count > 0)
        {
            var count = await _menuRepository.GetCountAsync(x => distinctIds.Contains(x.Id), cancellationToken);
            if (count != distinctIds.Count)
            {
                throw new BusinessException("存在无效的菜单 ID");
            }
        }

        await _roleMenuRepository.DeleteManyAsync(x => x.RoleId == roleId, cancellationToken);

        if (distinctIds.Count == 0)
        {
            return;
        }

        var items = distinctIds.Select(menuId => new RoleMenu
        {
            RoleId = roleId,
            MenuId = menuId
        });

        await _roleMenuRepository.InsertManyAsync(items, autoSave: true, cancellationToken: cancellationToken);
    }
}
