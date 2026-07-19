using System.Collections;
using System.Reflection;
using BeaverX.Domain.Entities;
using mooSQL.data;
using mooSQL.data.Mapping;
using mooSQL.data.model;

namespace BeaverX.Admin.MooSql.Mapping;

/// <summary>
/// 约定映射：继承 BeaverX 基类字段（Id/审计）无需 SooColumn；导航集合自动忽略。
/// </summary>
public sealed class BeaverXEntityAnalyser : BaseAttrEntityAnalyser<SooTableAttribute>
{
    public BeaverXEntityAnalyser()
    {
        InheritColumn = true;
    }

    public override EntityColumn ParseColumn(
        Type entity,
        PropertyInfo propertyInfo,
        EntityInfo entityInfo,
        EntityColumn entityColumn)
    {
        var sooColumns = propertyInfo.GetCustomAttributes<SooColumnAttribute>().ToList();
        if (sooColumns.Count > 0)
        {
            entityColumn ??= CreateColumn(entityInfo, propertyInfo);
            foreach (var attr in sooColumns)
            {
                ApplySooColumn(entityColumn, propertyInfo, attr);
            }

            return entityColumn;
        }

        if (IsNavigationProperty(propertyInfo))
        {
            entityColumn ??= CreateColumn(entityInfo, propertyInfo);
            entityColumn.IsIgnore = true;
            entityColumn.DbColumnName = string.Empty;
            entityColumn.Kind = FieldKind.Fake;
            return entityColumn;
        }

        if (!IsSimpleMappedType(propertyInfo.PropertyType))
        {
            return entityColumn!;
        }

        entityColumn ??= CreateColumn(entityInfo, propertyInfo);
        entityColumn.DbColumnName = propertyInfo.Name;
        entityColumn.Kind = FieldKind.Base;
        entityColumn.IsPrimarykey = propertyInfo.Name == nameof(Entity.Id);
        entityColumn.IsNullable = IsNullableType(propertyInfo.PropertyType)
            && !entityColumn.IsPrimarykey;
        return entityColumn;
    }

    protected override EntityInfo ReadEntityAttr(SooTableAttribute attr, Type entity, EntityInfo info)
    {
        info ??= new EntityInfo
        {
            Type = entity,
            EntityName = entity.Name
        };

        var name = string.IsNullOrWhiteSpace(attr.Name) ? entity.Name : attr.Name;
        if (!string.IsNullOrWhiteSpace(name))
        {
            info.DbTableName = name;
        }

        if (attr.Schema != null)
        {
            info.SchemaName = attr.Schema;
        }

        if (attr.Caption != null)
        {
            info.TableDescription = attr.Caption;
        }

        if (!string.IsNullOrWhiteSpace(attr.Alias))
        {
            info.Alias = attr.Alias;
        }

        info.DType = attr.Type != DBTableType.None ? attr.Type : DBTableType.Table;
        return info;
    }

    private static EntityColumn CreateColumn(EntityInfo entityInfo, PropertyInfo propertyInfo)
    {
        return new EntityColumn(entityInfo)
        {
            PropertyInfo = propertyInfo,
            PropertyName = propertyInfo.Name,
            EntityName = entityInfo.EntityName
        };
    }

    private static void ApplySooColumn(EntityColumn entityColumn, PropertyInfo propertyInfo, SooColumnAttribute attr)
    {
        entityColumn.DbColumnName = attr.Name ?? propertyInfo.Name;
        entityColumn.ColumnDescription = attr.Caption;
        if (attr.IsColumn == false)
        {
            entityColumn.IsIgnore = true;
            entityColumn.DbColumnName = string.Empty;
            entityColumn.Kind = FieldKind.Fake;
            return;
        }

        entityColumn.Length = attr.Length;
        entityColumn.IsPrimarykey = attr.IsPrimaryKey;
        entityColumn.IsNullable = attr.CanBeNull;
        if (entityColumn.IsPrimarykey)
        {
            entityColumn.IsNullable = false;
        }

        if (attr.IsIdentity)
        {
            entityColumn.IsIdentity = true;
        }

        entityColumn.Scale = attr.Scale;
        entityColumn.Precision = attr.Precision;
        entityColumn.DataType = attr.DataType;
        if (attr.Kind != FieldKind.None)
        {
            entityColumn.Kind = attr.Kind;
        }

        if (!string.IsNullOrWhiteSpace(entityColumn.DbColumnName) && entityColumn.Kind == FieldKind.None)
        {
            entityColumn.Kind = FieldKind.Base;
        }
    }

    private static bool IsNavigationProperty(PropertyInfo propertyInfo)
    {
        var type = propertyInfo.PropertyType;
        if (type != typeof(string) && typeof(IEnumerable).IsAssignableFrom(type))
        {
            return true;
        }

        if (type.IsClass && type != typeof(string) && type.Namespace?.StartsWith("BeaverX.Admin.Domain", StringComparison.Ordinal) == true)
        {
            return true;
        }

        return false;
    }

    private static bool IsSimpleMappedType(Type type)
    {
        var underlying = Nullable.GetUnderlyingType(type) ?? type;
        return underlying.IsPrimitive
            || underlying.IsEnum
            || underlying == typeof(string)
            || underlying == typeof(decimal)
            || underlying == typeof(DateTime)
            || underlying == typeof(DateTimeOffset)
            || underlying == typeof(Guid)
            || underlying == typeof(byte[]);
    }

    private static bool IsNullableType(Type type) =>
        !type.IsValueType || Nullable.GetUnderlyingType(type) != null;
}
