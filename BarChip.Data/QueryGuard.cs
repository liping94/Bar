using System.Linq.Expressions;
using System.Reflection;
using BarChip.Data.Abstractions;

namespace BarChip.Data;

internal static class QueryGuard
{
    /// <summary>
    /// 移除表达式外层的类型转换节点。
    /// </summary>
    /// <param name="e">事件参数。</param>
    /// <returns>处理后的表达式节点。</returns>
    public static Expression Strip(Expression e)
    {
        while (e is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } u) e = u.Operand;
        return e;
    }
    /// <summary>
    /// 解析表达式引用的实体属性。
    /// </summary>
    /// <param name="e">事件参数。</param>
    /// <param name="parameter">转换或调用参数。</param>
    /// <param name="metadata">声明的元数据。</param>
    /// <returns>表达式对应的属性元数据。</returns>
    public static PropertyInfo Property(Expression e, ParameterExpression parameter, EntityMetadata metadata)
    {
        e = Strip(e);
        if (e is not MemberExpression { Member: PropertyInfo p } m || m.Expression != parameter
            || !metadata.Properties.Contains(p) || EntityMetadata.IsJson(p))
            throw new UnsupportedQueryException("仅支持实体普通属性，不支持嵌套成员、JSON 字段或计算属性。");
        return p;
    }
    /// <summary>
    /// 检查配置的内容和引用是否有效。
    /// </summary>
    /// <param name="q">查询配置。</param>
    public static void Validate<T>(QuerySpec<T> q)
    {
        if (q.Offset < 0 || q.Limit < 0) throw new ArgumentOutOfRangeException(nameof(q), "Offset 和 Limit 不能小于零。");
        var metadata = EntityMetadata.For(typeof(T));
        if (q.Predicate is not null) Predicate(q.Predicate);
        if (q.OrderBy is not null) Property(q.OrderBy.Body, q.OrderBy.Parameters[0], metadata);
        if (q.SelectFields is { } select)
        {
            if (select.Body is not MemberInitExpression init || init.Bindings.Count == 0)
                throw new UnsupportedQueryException("字段投影必须使用 x => new Entity { Property = x.Property }。");
            foreach (var binding in init.Bindings)
                if (binding is not MemberAssignment { Expression: MemberExpression source } assignment
                    || source.Expression != select.Parameters[0] || source.Member != assignment.Member
                    || assignment.Member is not PropertyInfo property || !metadata.Properties.Contains(property))
                    throw new UnsupportedQueryException("字段投影只能从实体读取同名的已映射属性。");
        }
    }
    /// <summary>
    /// 验证筛选表达式是否属于支持的操作范围。
    /// </summary>
    /// <param name="predicate">筛选条件表达式。</param>
    public static void Predicate<T>(Expression<Func<T, bool>> predicate)
        => new Guard(predicate.Parameters[0], EntityMetadata.For(typeof(T))).Visit(predicate.Body);

    /// <summary>
    /// 检查更新表达式是否只引用允许写入的实体字段。
    /// </summary>
    /// <param name="fields">字段集合。</param>
    /// <returns>表达式对应的属性元数据集合。</returns>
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

    /// <summary>
    /// 判断表达式是否引用目标参数。
    /// </summary>
    /// <param name="expression">待分析的表达式。</param>
    /// <returns>表达式是否引用目标参数的判断结果。</returns>
    private static bool HasParameter(Expression expression)
    {
        var finder = new ParameterFinder(); finder.Visit(expression); return finder.Found;
    }
    private sealed class ParameterFinder : ExpressionVisitor
    {
        public bool Found;
        /// <summary>
        /// 记录表达式访问到的参数节点。
        /// </summary>
        /// <param name="node">流程节点。</param>
        /// <returns>处理后的表达式节点。</returns>
        protected override Expression VisitParameter(ParameterExpression node) { Found = true; return node; }
    }
    /// <summary>
    /// 初始化 Guard 实例。
    /// </summary>
    /// <param name="parameter">转换或调用参数。</param>
    /// <param name="metadata">声明的元数据。</param>
    private sealed class Guard(ParameterExpression parameter, EntityMetadata metadata) : ExpressionVisitor
    {
        /// <summary>
        /// 分批读取匹配记录并交给回调处理。
        /// </summary>
        /// <param name="node">流程节点。</param>
        /// <returns>访问后的表达式节点。</returns>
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
