using BeaverX.Domain.Entities;
using mooSQL.data;

namespace BeaverX.Admin.Domain.Dict;

[SooTable("sys_dict_types")]
public class DictType : FullAuditedEntity
{
    public string Code { get; set; } = null!;
    public string Name { get; set; } = null!;
    public string? Remark { get; set; }
    public bool IsEnabled { get; set; } = true;

    public ICollection<DictData> DictData { get; set; } = [];
}
