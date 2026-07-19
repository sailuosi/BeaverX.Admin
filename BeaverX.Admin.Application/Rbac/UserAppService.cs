using BeaverX.Admin.Application.Caching;
using BeaverX.Admin.Application.Contracts.Rbac;
using BeaverX.Admin.Application.Contracts.Rbac.Dtos;
using BeaverX.Admin.Application.Realtime;
using BeaverX.Admin.Domain.Rbac;
using BeaverX.Admin.MooSql;
using BeaverX.Core.Dependency;
using BeaverX.Domain.Repositories;
using BeaverX.Domain.Uow;
using mooSQL.data;

namespace BeaverX.Admin.Application.Rbac;

public class UserAppService : IUserAppService, IScopedDependency
{
    private readonly IRepository<User> _userRepository;
    private readonly IRepository<Role> _roleRepository;
    private readonly IRepository<UserRole> _userRoleRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IPasswordHasher _passwordHasher;
    private readonly AppCacheInvalidator _cacheInvalidator;
    private readonly RefreshTokenService _refreshTokenService;
    private readonly RealtimePublisher _realtimePublisher;
    private readonly UserAccessLoader _userAccessLoader;
    private readonly MooSqlSession _session;

    public UserAppService(
        IRepository<User> userRepository,
        IRepository<Role> roleRepository,
        IRepository<UserRole> userRoleRepository,
        IUnitOfWork unitOfWork,
        IPasswordHasher passwordHasher,
        AppCacheInvalidator cacheInvalidator,
        RefreshTokenService refreshTokenService,
        RealtimePublisher realtimePublisher,
        UserAccessLoader userAccessLoader,
        MooSqlSession session)
    {
        _userRepository = userRepository;
        _roleRepository = roleRepository;
        _userRoleRepository = userRoleRepository;
        _unitOfWork = unitOfWork;
        _passwordHasher = passwordHasher;
        _cacheInvalidator = cacheInvalidator;
        _refreshTokenService = refreshTokenService;
        _realtimePublisher = realtimePublisher;
        _userAccessLoader = userAccessLoader;
        _session = session;
    }

    public async Task<PagedResultDto<UserDto>> GetListAsync(UserQueryDto input, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var keyword = input.Keyword?.Trim();

        var page = _session.GetRepository<User>().GetPageList(input.PageSize, input.Page, (c, u) =>
        {
            if (!string.IsNullOrWhiteSpace(keyword))
            {
                c.sinkOR()
                    .whereLike(() => u.UserName, keyword)
                    .whereLike(() => u.NickName!, keyword)
                    .whereLike(() => u.Email!, keyword)
                    .rise();
            }

            if (input.IsEnabled.HasValue)
            {
                c.where(() => u.IsEnabled, input.IsEnabled.Value);
            }

            c.orderByDesc(() => u.CreationTime);
        });

        await PopulateUserRolesAsync(page.Items, cancellationToken);

        return new PagedResultDto<UserDto>
        {
            Total = page.Total,
            Items = page.Items.Select(x => RbacMapper.ToUserDto(x)).ToList()
        };
    }

    public async Task<UserDto> GetAsync(long id, CancellationToken cancellationToken = default)
    {
        var user = await FindUserWithRolesAsync(id, cancellationToken);
        return RbacMapper.ToUserDto(user);
    }

    public async Task<UserDto> CreateAsync(CreateUserDto input, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(input.UserName))
        {
            throw new BusinessException("用户名不能为空");
        }

        PasswordInputValidator.Validate(input.Password);

        if (await _userRepository.AnyAsync(x => x.UserName == input.UserName.Trim(), cancellationToken))
        {
            throw new BusinessException("用户名已存在");
        }

        var user = new User
        {
            UserName = input.UserName.Trim(),
            PasswordHash = _passwordHasher.Hash(input.Password),
            NickName = input.NickName,
            Email = input.Email,
            Phone = input.Phone,
            Avatar = input.Avatar,
            IsEnabled = input.IsEnabled
        };

        await _userRepository.InsertAsync(user, cancellationToken: cancellationToken);
        await AssignRolesAsync(user.Id, new AssignUserRolesDto { RoleIds = input.RoleIds }, cancellationToken);

        return await GetAsync(user.Id, cancellationToken);
    }

    public async Task<UserDto> UpdateAsync(long id, UpdateUserDto input, CancellationToken cancellationToken = default)
    {
        var user = await _userRepository.GetAsync(id, cancellationToken);
        var wasEnabled = user.IsEnabled;

        if (input.NickName != null) user.NickName = input.NickName;
        if (input.Email != null) user.Email = input.Email;
        if (input.Phone != null) user.Phone = input.Phone;
        if (input.Avatar != null) user.Avatar = input.Avatar;
        if (input.IsEnabled.HasValue) user.IsEnabled = input.IsEnabled.Value;

        await _userRepository.UpdateAsync(user, cancellationToken: cancellationToken);
        if (input.IsEnabled.HasValue)
        {
            await _cacheInvalidator.BumpAccessVersionAsync(cancellationToken);

            if (wasEnabled && !user.IsEnabled)
            {
                await _refreshTokenService.RevokeAllForUserAsync(id, cancellationToken);
                await _realtimePublisher.NotifyUserDisabledAsync(id, cancellationToken);
            }
        }

        return await GetAsync(id, cancellationToken);
    }

    public async Task DeleteAsync(long id, CancellationToken cancellationToken = default)
    {
        await _userRepository.DeleteAsync(id, cancellationToken: cancellationToken);
    }

    public async Task AssignRolesAsync(long id, AssignUserRolesDto input, CancellationToken cancellationToken = default)
    {
        await _userRepository.GetAsync(id, cancellationToken);
        await _unitOfWork.ExecuteAsync(async ct =>
        {
            await ReplaceUserRolesAsync(id, input.RoleIds, ct);
        }, cancellationToken);

        await _cacheInvalidator.BumpAccessVersionAsync(cancellationToken);
    }

    public async Task ResetPasswordAsync(long id, ResetPasswordDto input, CancellationToken cancellationToken = default)
    {
        PasswordInputValidator.Validate(input.NewPassword);

        var user = await _userRepository.GetAsync(id, cancellationToken);
        user.PasswordHash = _passwordHasher.Hash(input.NewPassword);
        await _userRepository.UpdateAsync(user, cancellationToken: cancellationToken);
    }

    private async Task<User> FindUserWithRolesAsync(long id, CancellationToken cancellationToken)
    {
        var user = await _userAccessLoader.FindByIdAsync(id, cancellationToken);
        if (user == null)
        {
            throw new BusinessException($"用户不存在: {id}");
        }

        return user;
    }

    private async Task PopulateUserRolesAsync(IEnumerable<User> users, CancellationToken cancellationToken)
    {
        var userList = users as IReadOnlyList<User> ?? users.ToList();
        if (userList.Count == 0)
        {
            return;
        }

        var userIds = userList.Select(x => x.Id).ToList();
        var userRoles = await _userRoleRepository.GetListAsync(x => userIds.Contains(x.UserId), cancellationToken);
        if (userRoles.Count == 0)
        {
            foreach (var user in userList)
            {
                user.UserRoles = [];
            }

            return;
        }

        var roleIds = userRoles.Select(x => x.RoleId).Distinct().ToList();
        var roles = await _roleRepository.GetListAsync(x => roleIds.Contains(x.Id), cancellationToken);
        var roleMap = roles.ToDictionary(x => x.Id);

        var rolesByUser = userRoles
            .GroupBy(x => x.UserId)
            .ToDictionary(g => g.Key, g => g.ToList());

        foreach (var user in userList)
        {
            if (!rolesByUser.TryGetValue(user.Id, out var links))
            {
                user.UserRoles = [];
                continue;
            }

            foreach (var userRole in links)
            {
                userRole.User = user;
                if (roleMap.TryGetValue(userRole.RoleId, out var role))
                {
                    userRole.Role = role;
                }
            }

            user.UserRoles = links.Where(x => x.Role != null).ToList();
        }
    }

    private async Task ReplaceUserRolesAsync(long userId, IEnumerable<long> roleIds, CancellationToken cancellationToken)
    {
        var distinctRoleIds = roleIds.Distinct().ToList();
        if (distinctRoleIds.Count > 0)
        {
            var existingRoleCount = await _roleRepository.GetCountAsync(x => distinctRoleIds.Contains(x.Id), cancellationToken);
            if (existingRoleCount != distinctRoleIds.Count)
            {
                throw new BusinessException("存在无效的角色 ID");
            }
        }

        await _userRoleRepository.DeleteManyAsync(x => x.UserId == userId, cancellationToken);

        if (distinctRoleIds.Count == 0)
        {
            return;
        }

        var userRoles = distinctRoleIds.Select(roleId => new UserRole
        {
            UserId = userId,
            RoleId = roleId
        });

        await _userRoleRepository.InsertManyAsync(userRoles, autoSave: true, cancellationToken: cancellationToken);
    }
}
