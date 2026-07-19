using BeaverX.Admin.Domain.Rbac;
using BeaverX.Core.Dependency;
using BeaverX.Domain.Repositories;

namespace BeaverX.Admin.Application.Rbac;

/// <summary>
/// 分次查询组装 User → UserRoles → Role → RoleMenus，避免依赖 Ext Includes。
/// </summary>
public sealed class UserAccessLoader : IScopedDependency
{
    private readonly IRepository<User> _userRepository;
    private readonly IRepository<UserRole> _userRoleRepository;
    private readonly IRepository<Role> _roleRepository;
    private readonly IRepository<RoleMenu> _roleMenuRepository;

    public UserAccessLoader(
        IRepository<User> userRepository,
        IRepository<UserRole> userRoleRepository,
        IRepository<Role> roleRepository,
        IRepository<RoleMenu> roleMenuRepository)
    {
        _userRepository = userRepository;
        _userRoleRepository = userRoleRepository;
        _roleRepository = roleRepository;
        _roleMenuRepository = roleMenuRepository;
    }

    public async Task<User?> FindByUserNameAsync(string userName, CancellationToken cancellationToken = default)
    {
        var user = await _userRepository.FindAsync(x => x.UserName == userName, cancellationToken);
        if (user is null)
        {
            return null;
        }

        await PopulateAccessAsync(user, cancellationToken);
        return user;
    }

    public async Task<User?> FindByIdAsync(long userId, CancellationToken cancellationToken = default)
    {
        var user = await _userRepository.FindAsync(userId, cancellationToken);
        if (user is null)
        {
            return null;
        }

        await PopulateAccessAsync(user, cancellationToken);
        return user;
    }

    public async Task PopulateAccessAsync(User user, CancellationToken cancellationToken = default)
    {
        var userRoles = await _userRoleRepository.GetListAsync(x => x.UserId == user.Id, cancellationToken);
        if (userRoles.Count == 0)
        {
            user.UserRoles = [];
            return;
        }

        var roleIds = userRoles.Select(x => x.RoleId).Distinct().ToList();
        var roles = await _roleRepository.GetListAsync(x => roleIds.Contains(x.Id), cancellationToken);
        var roleMenus = await _roleMenuRepository.GetListAsync(x => roleIds.Contains(x.RoleId), cancellationToken);

        var roleMap = roles.ToDictionary(x => x.Id);
        var menusByRole = roleMenus
            .GroupBy(x => x.RoleId)
            .ToDictionary(g => g.Key, g => (ICollection<RoleMenu>)g.ToList());

        foreach (var role in roles)
        {
            role.RoleMenus = menusByRole.GetValueOrDefault(role.Id) ?? [];
            foreach (var roleMenu in role.RoleMenus)
            {
                roleMenu.Role = role;
            }
        }

        foreach (var userRole in userRoles)
        {
            if (roleMap.TryGetValue(userRole.RoleId, out var role))
            {
                userRole.Role = role;
                userRole.User = user;
            }
        }

        user.UserRoles = userRoles.Where(x => x.Role != null).ToList();
    }
}
