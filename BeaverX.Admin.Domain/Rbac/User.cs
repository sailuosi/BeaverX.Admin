using BeaverX.Domain.Entities;
using mooSQL.data;

namespace BeaverX.Admin.Domain.Rbac;

[SooTable("sys_users")]
public class User : FullAuditedEntity
{
    public string UserName { get; set; } = null!;
    public string PasswordHash { get; set; } = null!;
    public string? NickName { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? Avatar { get; set; }
    public bool IsEnabled { get; set; } = true;

    public ICollection<UserRole> UserRoles { get; set; } = [];
}
