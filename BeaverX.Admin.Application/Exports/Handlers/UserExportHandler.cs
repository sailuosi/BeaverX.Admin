using System.Text.Json;
using BeaverX.Admin.Application.Contracts.Exports;
using BeaverX.Admin.Domain.Rbac;
using BeaverX.Admin.Domain.Shared.Exports;
using BeaverX.Core.Dependency;
using BeaverX.Domain.Repositories;
using MiniExcelLibs;

namespace BeaverX.Admin.Application.Exports.Handlers;

public class UserExportHandler : IExportHandler, IScopedDependency
{
    private const int MaxRows = 100_000;

    private readonly IRepository<User> _userRepository;
    private readonly IRepository<UserRole> _userRoleRepository;
    private readonly IRepository<Role> _roleRepository;

    public UserExportHandler(
        IRepository<User> userRepository,
        IRepository<UserRole> userRoleRepository,
        IRepository<Role> roleRepository)
    {
        _userRepository = userRepository;
        _userRoleRepository = userRoleRepository;
        _roleRepository = roleRepository;
    }

    public string ExportType => ExportTypes.SystemUser;

    public string DisplayName => "用户列表";

    public async Task<ExportHandlerResult> ExportAsync(
        string? parametersJson,
        CancellationToken cancellationToken = default)
    {
        string? keyword = null;
        bool? isEnabled = null;

        if (!string.IsNullOrWhiteSpace(parametersJson))
        {
            var parameters = JsonSerializer.Deserialize<UserExportParameters>(
                parametersJson,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

            keyword = parameters?.Keyword?.Trim();
            isEnabled = parameters?.IsEnabled;
        }

        var users = await _userRepository.GetListAsync(
            x =>
                (string.IsNullOrWhiteSpace(keyword) ||
                 x.UserName.Contains(keyword) ||
                 (x.NickName != null && x.NickName.Contains(keyword)) ||
                 (x.Email != null && x.Email.Contains(keyword))) &&
                (!isEnabled.HasValue || x.IsEnabled == isEnabled.Value),
            cancellationToken);

        users = users
            .OrderByDescending(x => x.CreationTime)
            .Take(MaxRows)
            .ToList();

        var userIds = users.Select(x => x.Id).ToList();
        var userRoles = userIds.Count == 0
            ? []
            : await _userRoleRepository.GetListAsync(x => userIds.Contains(x.UserId), cancellationToken);
        var roleIds = userRoles.Select(x => x.RoleId).Distinct().ToList();
        var roles = roleIds.Count == 0
            ? []
            : await _roleRepository.GetListAsync(x => roleIds.Contains(x.Id), cancellationToken);
        var roleMap = roles.ToDictionary(x => x.Id);
        var roleNamesByUser = userRoles
            .GroupBy(x => x.UserId)
            .ToDictionary(
                g => g.Key,
                g => string.Join("、", g
                    .Select(x => roleMap.GetValueOrDefault(x.RoleId)?.Name)
                    .Where(name => !string.IsNullOrWhiteSpace(name))));

        var rows = users.Select(x => new
        {
            账号 = x.UserName,
            昵称 = x.NickName ?? string.Empty,
            邮箱 = x.Email ?? string.Empty,
            手机 = x.Phone ?? string.Empty,
            角色 = roleNamesByUser.GetValueOrDefault(x.Id) ?? string.Empty,
            状态 = x.IsEnabled ? "启用" : "禁用",
            创建时间 = x.CreationTime.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss")
        }).ToList();

        var stream = new MemoryStream();
        await stream.SaveAsAsync(rows, cancellationToken: cancellationToken);
        stream.Position = 0;

        return new ExportHandlerResult
        {
            Content = stream,
            FileName = $"{DisplayName}_{DateTime.Now:yyyyMMddHHmmss}.xlsx"
        };
    }

    private sealed class UserExportParameters
    {
        public string? Keyword { get; set; }
        public bool? IsEnabled { get; set; }
    }
}
