using BeaverX.Admin.Domain.Shared.Rbac;
using BeaverX.Domain.Entities;
using mooSQL.data;

namespace BeaverX.Admin.Domain.Rbac;

[SooTable("sys_menus")]
public class Menu : FullAuditedEntity
{
    public long? ParentId { get; set; }
    public string Name { get; set; } = null!;
    public MenuType MenuType { get; set; }
    /// <summary>鏉冮檺鏍囪瘑</summary>
    public string? Perms { get; set; }
    public string? Path { get; set; }
    public string? Component { get; set; }
    public string? Icon { get; set; }
    public int Sort { get; set; }
    public bool IsVisible { get; set; } = true;
    public bool IsEnabled { get; set; } = true;
    public bool IsExternal { get; set; }

    public Menu? Parent { get; set; }
    public ICollection<Menu> Children { get; set; } = [];
    public ICollection<RoleMenu> RoleMenus { get; set; } = [];
}
