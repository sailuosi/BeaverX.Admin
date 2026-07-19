using BeaverX.Domain.Entities;
using mooSQL.data;

namespace BeaverX.Admin.Domain.Rbac;

[SooTable("sys_user_roles")]
public class UserRole : Entity
{
    public long UserId { get; set; }
    public long RoleId { get; set; }

    public User User { get; set; } = null!;
    public Role Role { get; set; } = null!;
}
