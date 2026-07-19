namespace BeaverX.Admin.MooSql;

/// <summary>
/// 将写入数据库的 DateTime 统一转为 UTC，兼容 BeaverX 审计字段使用的 DateTime.Now（Local）。
/// </summary>
public static class UtcDateTimeNormalizer
{
    public static DateTime ToUtc(DateTime value) =>
        value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
        };

    public static DateTime? ToUtc(DateTime? value) =>
        value.HasValue ? ToUtc(value.Value) : null;

    public static void NormalizeEntity(object entity)
    {
        foreach (var property in entity.GetType().GetProperties())
        {
            if (!property.CanRead || !property.CanWrite)
            {
                continue;
            }

            if (property.PropertyType == typeof(DateTime))
            {
                var current = (DateTime)property.GetValue(entity)!;
                property.SetValue(entity, ToUtc(current));
            }
            else if (property.PropertyType == typeof(DateTime?))
            {
                var current = (DateTime?)property.GetValue(entity);
                if (current.HasValue)
                {
                    property.SetValue(entity, ToUtc(current.Value));
                }
            }
        }
    }
}
