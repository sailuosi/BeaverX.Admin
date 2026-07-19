using BeaverX.Domain.Entities;
using mooSQL.data;

namespace BeaverX.Admin.Domain.Rbac;

[SooTable("sys_role_menus")]
public class RoleMenu : Entity
{
    public long RoleId { get; set; }
    public long MenuId { get; set; }

    public Role Role { get; set; } = null!;
    public Menu Menu { get; set; } = null!;
}
