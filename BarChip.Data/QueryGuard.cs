using System.Linq.Expressions;
using System.Reflection;
using BarChip.Data.Abstractions;

namespace BarChip.Data;

internal static class QueryGuard
{
    public static Expression Strip(Expression e)
    {
        while (e is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } u) e = u.Operand;
        return e;
    }
    public static PropertyInfo Property(Expression e, ParameterExpression parameter, EntityMetadata metadata)
    {
        e = Strip(e);
        if (e is not MemberExpression { Member: PropertyInfo p } m || m.Expression != parameter
            || !metadata.Properties.Contains(p) || EntityMetadata.IsJson(p))
            throw new UnsupportedQueryException("仅支持实体普通属性，不支持嵌套成员、JSON 字段或计算属性。");
        return p;
    }
    public static void Validate<T>(QuerySpec<T> q)
    {
        if (q.Offset < 0 || q.Limit < 0) throw new ArgumentOutOfRangeException(nameof(q), "Offset 和 Limit 不能小于零。");
        var metadata = EntityMetadata.For(typeof(T));
        if (q.Predicate is not null) Predicate(q.Predicate);
        if (q.OrderBy is not null) Property(q.OrderBy.Body, q.OrderBy.Parameters[0], metadata);
    }
    public static void Predicate<T>(Expression<Func<T, bool>> predicate)
        => new Guard(predicate.Parameters[0], EntityMetadata.For(typeof(T))).Visit(predicate.Body);

    public static IReadOnlyList<PropertyInfo> Update<T>(Expression<Func<T, T>> fields)
    {
        var metadata = EntityMetadata.For(typeof(T));
        if (fields.Body is not MemberInitExpression init || init.Bindings.Count == 0)
            throw new UnsupportedQueryException("更新必须使用 x => new Entity { Property = value }。");
        var properties = new List<PropertyInfo>();
        foreach (var binding in init.Bindings)
        {
            if (binding is not MemberAssignment a || a.Member is not PropertyInfo p
                || p == metadata.Key || !metadata.Properties.Contains(p) || EntityMetadata.IsJson(p))
                throw new UnsupportedQueryException("条件更新仅支持普通字段赋值，不能修改主键或 JSON 属性。");
            if (HasParameter(a.Expression)) throw new UnsupportedQueryException("条件更新仅支持常量或捕获变量赋值。");
            properties.Add(p);
        }
        return properties;
    }

    private static bool HasParameter(Expression expression)
    {
        var finder = new ParameterFinder(); finder.Visit(expression); return finder.Found;
    }
    private sealed class ParameterFinder : ExpressionVisitor
    {
        public bool Found;
        protected override Expression VisitParameter(ParameterExpression node) { Found = true; return node; }
    }
    private sealed class Guard(ParameterExpression parameter, EntityMetadata metadata) : ExpressionVisitor
    {
        public override Expression? Visit(Expression? node)
        {
            if (node is null || !HasParameter(node)) return node;
            if (node == parameter) throw new UnsupportedQueryException("不支持对整个实体进行运算。");
            if (node is MemberExpression member)
            {
                if (member.Member.Name is "Value" or "HasValue" && member.Expression is not null
                    && Nullable.GetUnderlyingType(member.Expression.Type) is not null)
                { Property(member.Expression, parameter, metadata); return node; }
                Property(node, parameter, metadata); return node;
            }
            if (node is BinaryExpression binary && binary.NodeType is ExpressionType.AndAlso or ExpressionType.OrElse
                or ExpressionType.Equal or ExpressionType.NotEqual or ExpressionType.GreaterThan or ExpressionType.GreaterThanOrEqual
                or ExpressionType.LessThan or ExpressionType.LessThanOrEqual)
            { Visit(binary.Left); Visit(binary.Right); return node; }
            if (node is UnaryExpression unary && unary.NodeType is ExpressionType.Not or ExpressionType.Convert or ExpressionType.ConvertChecked)
            { Visit(unary.Operand); return node; }
            if (node is MethodCallExpression call && call.Method.Name == nameof(Enumerable.Contains))
            {
                var source = call.Object ?? call.Arguments.FirstOrDefault();
                var value = call.Arguments.LastOrDefault();
                if (source is not null && source.Type != typeof(string) && !HasParameter(source) && value is not null)
                { Property(value, parameter, metadata); return node; }
            }
            throw new UnsupportedQueryException($"不支持查询表达式 {node.NodeType}。请使用普通字段比较、逻辑组合或常量集合 Contains。");
        }
    }
}
