using System.Reflection;
using BarChip.Flow.Actions;
using BarChip.Flow.Configuration;
using FlowEngine;
using System.Globalization;
using System.ComponentModel;

namespace BarChip.Flow.Metadata;

public sealed class FlowParameterDescriptor
{
    /// <summary>
    /// 初始化 FlowParameterDescriptor 实例。
    /// </summary>
    /// <param name="property">属性元数据。</param>
    /// <param name="metadata">声明的元数据。</param>
    internal FlowParameterDescriptor(PropertyInfo property, FlowParameterAttribute metadata)
    {
        Property = property;
        Metadata = metadata;
    }

    /// <summary>
    /// 属性元数据。
    /// </summary>
    public PropertyInfo Property { get; }
    /// <summary>
    /// 声明的元数据。
    /// </summary>
    public FlowParameterAttribute Metadata { get; }
    /// <summary>
    /// 动作参数的属性名称。
    /// </summary>
    public string Key => Property.Name;
    /// <summary>
    /// 值类型。
    /// </summary>
    public Type ValueType => Nullable.GetUnderlyingType(Property.PropertyType) ?? Property.PropertyType;
    /// <summary>
    /// 是否为布尔类型。
    /// </summary>
    public bool IsBoolean => ValueType == typeof(bool);
    /// <summary>
    /// 是否为枚举类型。
    /// </summary>
    public bool IsEnum => ValueType.IsEnum;
    /// <summary>
    /// 可选项。
    /// </summary>
    public IReadOnlyList<string> Choices => IsEnum ? Enum.GetNames(ValueType) : [];
    /// <summary>获取枚举值对应的界面标签；未声明说明时显示枚举名称。</summary>
    public string GetChoiceLabel(string value) => ValueType.GetField(value)?.GetCustomAttribute<DescriptionAttribute>()?.Description ?? value;
    /// <summary>
    /// 默认值的文本表示。
    /// </summary>
    public string? DefaultText => Metadata.DefaultValue is { } value
        ? Convert.ToString(value, CultureInfo.InvariantCulture)
        : ValueType == typeof(string) || Nullable.GetUnderlyingType(Property.PropertyType) is not null ? ""
        : IsEnum ? Choices.FirstOrDefault() : IsBoolean ? "False" : "0";

    /// <summary>
    /// 尝试将参数文本转换为声明的参数类型。
    /// </summary>
    /// <param name="text">文本内容。</param>
    /// <param name="value">待处理的值。</param>
    /// <param name="error">错误信息。</param>
    /// <returns>尝试将参数文本转换为声明的参数类型是否成功。</returns>
    public bool TryConvert(string? text, out object? value, out string? error)
    {
        value = null;
        error = null;
        try
        {
            if (string.IsNullOrWhiteSpace(text) && Metadata.Required)
                throw new FormatException("不能为空");
            if (ValueType == typeof(string)) value = text ?? "";
            else if (string.IsNullOrWhiteSpace(text) && Nullable.GetUnderlyingType(Property.PropertyType) is not null)
                value = null;
            else if (IsEnum)
            {
                if (!Enum.TryParse(ValueType, text, false, out value) || !Enum.IsDefined(ValueType, value!))
                    throw new FormatException("请选择有效的枚举值");
            }
            else value = Convert.ChangeType(text, ValueType, CultureInfo.InvariantCulture);

            if (value is not null && !IsBoolean && !IsEnum && ValueType != typeof(string))
            {
                var number = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                if (!double.IsFinite(number) || number < Metadata.Minimum || number > Metadata.Maximum)
                    throw new FormatException($"应在 {Metadata.Minimum} 至 {Metadata.Maximum} 之间");
            }
            return true;
        }
        catch (Exception ex) when (ex is FormatException or InvalidCastException or OverflowException or ArgumentException)
        {
            error = $"{Metadata.Title}：{ex.Message}";
            return false;
        }
    }

    /// <summary>
    /// 判断参数类型是否受流程编辑器支持。
    /// </summary>
    /// <param name="type">类型。</param>
    /// <returns>参数类型是否受流程编辑器支持的判断结果。</returns>
    internal static bool IsSupported(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        return type.IsEnum || type == typeof(string) || type == typeof(bool)
            || type == typeof(byte) || type == typeof(sbyte) || type == typeof(short)
            || type == typeof(ushort) || type == typeof(int) || type == typeof(uint)
            || type == typeof(long) || type == typeof(ulong) || type == typeof(float)
            || type == typeof(double) || type == typeof(decimal);
    }
}

public sealed class FlowActionDescriptor
{
    /// <summary>
    /// 初始化 FlowActionDescriptor 实例。
    /// </summary>
    /// <param name="type">类型。</param>
    /// <param name="metadata">声明的元数据。</param>
    /// <param name="parameters">配置参数。</param>
    internal FlowActionDescriptor(Type type, FlowActionAttribute metadata, IReadOnlyList<FlowParameterDescriptor> parameters)
    { ActionType = type; Metadata = metadata; Parameters = parameters; }
    /// <summary>
    /// Action 的 CLR 类型。
    /// </summary>
    public Type ActionType { get; }
    /// <summary>
    /// 声明的元数据。
    /// </summary>
    public FlowActionAttribute Metadata { get; }
    /// <summary>
    /// 稳定标识。
    /// </summary>
    public string Id => Metadata.Id;
    /// <summary>
    /// 名称。
    /// </summary>
    public string Name => Metadata.Name;
    /// <summary>
    /// 界面说明文字。
    /// </summary>
    public string Display => Metadata.Display;
    /// <summary>
    /// 是否支持脚本执行。
    /// </summary>
    public bool SupportsScript => Metadata.SupportsScript;
    /// <summary>
    /// 是否为开始或结束节点。
    /// </summary>
    public bool IsBoundary => ActionType == typeof(StartAction) || ActionType == typeof(EndAction);
    public bool SupportsScope(FlowActionScope scope) => (Metadata.Scope & scope) == scope;
    /// <summary>
    /// 配置参数。
    /// </summary>
    public IReadOnlyList<FlowParameterDescriptor> Parameters { get; }

    /// <summary>检查参数是否满足其声明的显示条件。</summary>
    public bool IsParameterVisible(FlowParameterDescriptor parameter, FlowNode node)
    {
        var dependencyKey = parameter.Metadata.VisibleWhen;
        if (string.IsNullOrWhiteSpace(dependencyKey)) return true;
        var dependency = Parameters.FirstOrDefault(item => item.Key == dependencyKey);
        var value = node.Parameters?.TryGetValue(dependencyKey, out var saved) == true
            ? saved : dependency?.DefaultText;
        return string.Equals(value, parameter.Metadata.VisibleWhenValue, StringComparison.Ordinal);
    }

    /// <summary>
    /// 根据动作元数据创建流程节点及其默认参数。
    /// </summary>
    /// <param name="x">横坐标。</param>
    /// <param name="y">纵坐标。</param>
    /// <returns>带有默认参数的流程节点配置。</returns>
    public FlowNode CreateNode(double x, double y) => new()
    {
        ActionId = Id, Name = Name, X = x, Y = y,
        Kind = ActionType == typeof(StartAction) ? FlowNodeKind.Start
            : ActionType == typeof(EndAction) ? FlowNodeKind.End : FlowNodeKind.Action,
        Parameters = Parameters.ToDictionary(parameter => parameter.Key, parameter => parameter.DefaultText)
    };
}

/// <summary>
/// 扫描显式注册的程序集；扫描过程不调用 Action 构造函数。
/// </summary>
public sealed class ActionCatalog
{
    private readonly Dictionary<string, FlowActionDescriptor> _byId = new(StringComparer.Ordinal);
    /// <summary>
    /// 可用动作集合。
    /// </summary>
    public IReadOnlyList<FlowActionDescriptor> Actions { get; }
    /// <summary>
    /// 诊断信息集合。
    /// </summary>
    public IReadOnlyList<string> Diagnostics { get; }

    public const string LoadErrorMessage = "部分流程动作无法加载，请联系维护人员。";
    /// <summary>
    /// 用于发现动作的程序集。
    /// </summary>
    public IReadOnlyList<Assembly> Assemblies { get; }

    /// <summary>
    /// 初始化 ActionCatalog 实例。
    /// </summary>
    /// <param name="assemblies">用于发现动作的程序集。</param>
    public ActionCatalog(params Assembly[] assemblies)
    {
        Assemblies = [.. assemblies.Append(typeof(StartAction).Assembly).Distinct()];
        var diagnostics = new List<string>();
        var descriptors = new List<FlowActionDescriptor>();
        foreach (var assembly in Assemblies)
        {
            IEnumerable<Type> types;
            try { types = assembly.GetTypes(); }
            catch (ReflectionTypeLoadException ex)
            {
                types = ex.Types.OfType<Type>();
                diagnostics.Add($"程序集 {assembly.GetName().Name} 部分类型加载失败：{ex.LoaderExceptions.FirstOrDefault()?.Message}");
            }
            foreach (var type in types)
            {
                if (!type.IsClass || type.IsAbstract || type.ContainsGenericParameters || !typeof(IFlowAction).IsAssignableFrom(type)) continue;
                var metadata = type.GetCustomAttribute<FlowActionAttribute>(false);
                if (metadata is null) continue;
                if (string.IsNullOrWhiteSpace(metadata.Id) || string.IsNullOrWhiteSpace(metadata.Name))
                { diagnostics.Add($"{type.FullName} 的 Action ID 或名称为空。"); continue; }
                var parameters = new List<FlowParameterDescriptor>();
                var valid = true;
                foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
                {
                    var attribute = property.GetCustomAttribute<FlowParameterAttribute>();
                    if (attribute is null) continue;
                    if (property.GetMethod?.IsPublic != true || property.SetMethod?.IsPublic != true
                        || property.GetIndexParameters().Length != 0 || !FlowParameterDescriptor.IsSupported(property.PropertyType))
                    { diagnostics.Add($"{metadata.Name}.{property.Name} 必须是可读写的受支持参数类型。"); valid = false; continue; }
                    var descriptor = new FlowParameterDescriptor(property, attribute);
                    if (!descriptor.TryConvert(descriptor.DefaultText, out _, out var error) && !attribute.Required)
                    { diagnostics.Add($"{metadata.Name} 默认参数无效：{error}"); valid = false; }
                    parameters.Add(descriptor);
                }
                foreach (var parameter in parameters.Where(item => !string.IsNullOrWhiteSpace(item.Metadata.VisibleWhen)))
                {
                    if (parameter.Metadata.VisibleWhenValue is not null
                        && parameters.Any(item => item.Key == parameter.Metadata.VisibleWhen)) continue;
                    diagnostics.Add($"{metadata.Name}.{parameter.Key} 的显示条件引用了未声明的参数。");
                    valid = false;
                }
                if (valid) descriptors.Add(new FlowActionDescriptor(type, metadata,
                   [.. parameters.OrderBy(p => p.Metadata.Order).ThenBy(p => p.Key)]));
            }
        }
        foreach (var group in descriptors.GroupBy(item => item.Id, StringComparer.Ordinal))
        {
            if (group.Count() != 1)
                diagnostics.Add($"Action ID 重复：{group.Key}（{string.Join("、", group.Select(item => item.ActionType.FullName))}）。");
            else _byId.Add(group.Key, group.Single());
        }
        Actions = [.. _byId.Values.OrderBy(item => item.Name, StringComparer.Ordinal)];
        Diagnostics = diagnostics;
    }

    /// <summary>
    /// 按稳定标识查找匹配的条目。
    /// </summary>
    /// <param name="id">稳定标识。</param>
    /// <returns>匹配的动作元数据；未找到时为 null。</returns>
    public FlowActionDescriptor? Find(string? id) => id is not null && _byId.TryGetValue(id, out var value) ? value : null;
}
