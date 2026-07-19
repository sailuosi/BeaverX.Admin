using System.Linq.Expressions;
using BeaverX.Domain.Entities;
using BeaverX.Domain.IdGeneration;
using BeaverX.Domain.Users;
using mooSQL.data;

namespace BeaverX.Admin.MooSql;

public static class BeaverXEntityTranslatorSetup
{
    public static void Configure(
        EntityTranslator translator,
        IIdGenerator<long> idGenerator,
        IServiceProvider services)
    {
        translator.OnLoadPKValue(_ => idGenerator.Generate());

        translator.OnBeforeInsertEntity((_, entity, _, _) =>
        {
            if (entity is null)
            {
                return;
            }

            ApplyInsertAudit(entity, services);
            UtcDateTimeNormalizer.NormalizeEntity(entity);
        });

        translator.OnBeforeUpdateEntity((_, entity, _, _) =>
        {
            if (entity is null)
            {
                return;
            }

            ApplyUpdateAudit(entity, services);
            UtcDateTimeNormalizer.NormalizeEntity(entity);
        });

        translator.OnBeforeBuildQueryCondition((_, en, kit) =>
        {
            if (en?.Type == null || !typeof(ISoftDelete).IsAssignableFrom(en.Type))
            {
                return;
            }

            var field = string.IsNullOrWhiteSpace(en.Alias) ? "IsDeleted" : $"{en.Alias}.IsDeleted";
            kit.where(field, false);
        });
    }

    private static void ApplyInsertAudit(object entity, IServiceProvider services)
    {
        var userId = ResolveUserId(services);
        var now = UtcDateTimeNormalizer.ToUtc(DateTime.Now);

        if (entity is AuditedEntity audited)
        {
            if (audited.CreationTime == default)
            {
                audited.CreationTime = now;
            }

            if (audited.CreatorId is null && userId.HasValue)
            {
                audited.CreatorId = userId;
            }
        }

        if (entity is FullAuditedEntity full)
        {
            full.IsDeleted = false;
        }
    }

    private static void ApplyUpdateAudit(object entity, IServiceProvider services)
    {
        var userId = ResolveUserId(services);
        var now = UtcDateTimeNormalizer.ToUtc(DateTime.Now);

        if (entity is AuditedEntity audited)
        {
            audited.LastModificationTime = now;
            if (userId.HasValue)
            {
                audited.LastModifierId = userId;
            }
        }
    }

    public static void ApplySoftDelete(object entity, IServiceProvider services)
    {
        var userId = ResolveUserId(services);
        var now = UtcDateTimeNormalizer.ToUtc(DateTime.Now);

        if (entity is ISoftDelete softDelete)
        {
            softDelete.IsDeleted = true;
        }

        if (entity is FullAuditedEntity full)
        {
            full.IsDeleted = true;
            full.DeletionTime = now;
            if (userId.HasValue)
            {
                full.DeleterId = userId;
            }
        }
    }

    private static long? ResolveUserId(IServiceProvider services)
    {
        try
        {
            return (services.GetService(typeof(ICurrentUser)) as ICurrentUser)?.Id;
        }
        catch
        {
            return null;
        }
    }

    public static Expression<Func<T, bool>>? CombineSoftDelete<T>(Expression<Func<T, bool>>? predicate)
        where T : class
    {
        if (!typeof(ISoftDelete).IsAssignableFrom(typeof(T)))
        {
            return predicate;
        }

        Expression<Func<T, bool>> softDelete = x => !((ISoftDelete)x).IsDeleted;
        return predicate == null ? softDelete : AndAlso(softDelete, predicate);
    }

    private static Expression<Func<T, bool>> AndAlso<T>(
        Expression<Func<T, bool>> left,
        Expression<Func<T, bool>> right)
    {
        var parameter = Expression.Parameter(typeof(T), "x");
        var leftBody = new ReplaceParameterVisitor(left.Parameters[0], parameter).Visit(left.Body)!;
        var rightBody = new ReplaceParameterVisitor(right.Parameters[0], parameter).Visit(right.Body)!;
        return Expression.Lambda<Func<T, bool>>(Expression.AndAlso(leftBody, rightBody), parameter);
    }

    private sealed class ReplaceParameterVisitor(ParameterExpression from, ParameterExpression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) =>
            node == from ? to : base.VisitParameter(node);
    }
}
