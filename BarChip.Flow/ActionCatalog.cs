using System.Globalization;
using System.Reflection;
using FlowEngine;
using BarChip.Flow.Actions;

namespace BarChip.Flow;

public sealed class FlowParameterDescriptor
{
    internal FlowParameterDescriptor(PropertyInfo property, FlowParameterAttribute metadata)
    {
        Property = property;
        Metadata = metadata;
    }

    public PropertyInfo Property { get; }
    public FlowParameterAttribute Metadata { get; }
    public string Key => Property.Name;
    public Type ValueType => Nullable.GetUnderlyingType(Property.PropertyType) ?? Property.PropertyType;
    public bool IsBoolean => ValueType == typeof(bool);
    public bool IsEnum => ValueType.IsEnum;
    public IReadOnlyList<string> Choices => IsEnum ? Enum.GetNames(ValueType) : Array.Empty<string>();
    public string? DefaultText => Metadata.DefaultValue is { } value
        ? Convert.ToString(value, CultureInfo.InvariantCulture)
        : ValueType == typeof(string) || Nullable.GetUnderlyingType(Property.PropertyType) is not null ? ""
        : IsEnum ? Choices.FirstOrDefault() : IsBoolean ? "False" : "0";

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
    internal FlowActionDescriptor(Type type, FlowActionAttribute metadata, IReadOnlyList<FlowParameterDescriptor> parameters)
    { ActionType = type; Metadata = metadata; Parameters = parameters; }
    public Type ActionType { get; }
    public FlowActionAttribute Metadata { get; }
    public string Id => Metadata.Id;
    public string Name => Metadata.Name;
    public string Display => Metadata.Display;
    public bool SupportsScript => Metadata.SupportsScript;
    public bool IsBoundary => ActionType == typeof(StartAction) || ActionType == typeof(EndAction);
    public IReadOnlyList<FlowParameterDescriptor> Parameters { get; }

    public FlowNode CreateNode(double x, double y) => new()
    {
        ActionId = Id, Name = Name, X = x, Y = y,
        Kind = ActionType == typeof(StartAction) ? FlowNodeKind.Start
            : ActionType == typeof(EndAction) ? FlowNodeKind.End : FlowNodeKind.Action,
        Parameters = Parameters.ToDictionary(parameter => parameter.Key, parameter => parameter.DefaultText)
    };
}

/// <summary>扫描显式注册的程序集；扫描过程不调用 Action 构造函数。</summary>
public sealed class ActionCatalog
{
    private readonly Dictionary<string, FlowActionDescriptor> _byId = new(StringComparer.Ordinal);
    public IReadOnlyList<FlowActionDescriptor> Actions { get; }
    public IReadOnlyList<string> Diagnostics { get; }
    public IReadOnlyList<Assembly> Assemblies { get; }

    public ActionCatalog(params Assembly[] assemblies)
    {
        Assemblies = assemblies.Append(typeof(StartAction).Assembly).Distinct().ToArray();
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
                if (valid) descriptors.Add(new FlowActionDescriptor(type, metadata,
                    parameters.OrderBy(p => p.Metadata.Order).ThenBy(p => p.Key).ToArray()));
            }
        }
        foreach (var group in descriptors.GroupBy(item => item.Id, StringComparer.Ordinal))
        {
            if (group.Count() != 1)
                diagnostics.Add($"Action ID 重复：{group.Key}（{string.Join("、", group.Select(item => item.ActionType.FullName))}）。");
            else _byId.Add(group.Key, group.Single());
        }
        Actions = _byId.Values.OrderBy(item => item.Name, StringComparer.Ordinal).ToArray();
        Diagnostics = diagnostics;
    }

    public FlowActionDescriptor? Find(string? id) => id is not null && _byId.TryGetValue(id, out var value) ? value : null;
}
