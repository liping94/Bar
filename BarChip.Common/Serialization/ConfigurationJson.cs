using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;

namespace BarChip.Common.Serialization;

/// <summary>磁盘配置只允许 DTO 类型；不加载 JSON 指定的外部程序集或系统服务类型。</summary>
public static class ConfigurationJson
{
    public static JsonSerializerSettings CreateSettings() => new()
    {
        TypeNameHandling = TypeNameHandling.Auto, SerializationBinder = Binder.Instance,
        MaxDepth = 64, Formatting = Formatting.Indented
    };

    private sealed class Binder : ISerializationBinder
    {
        public static Binder Instance { get; } = new();
        private static readonly HashSet<Type> Containers = [typeof(List<>), typeof(Dictionary<,>), typeof(System.Collections.ObjectModel.ObservableCollection<>)];
        private static bool Allowed(Type type)
        {
            if (type.IsArray) return Allowed(type.GetElementType()!);
            if (type.IsGenericType) return Containers.Contains(type.GetGenericTypeDefinition()) && type.GenericTypeArguments.All(Allowed);
            if (type.IsPrimitive || type == typeof(string) || type == typeof(Guid) || type == typeof(decimal) || type == typeof(DateTime) || type == typeof(DateTimeOffset)) return true;
            var name = type.Namespace ?? "";
            return (type.Assembly.GetName().Name is "BarChip.Common" && name.StartsWith("BarChip.Common.Models", StringComparison.Ordinal))
                || (type.Assembly.GetName().Name is "BarChip.View" && (name.StartsWith("BarChip.View.Conditions", StringComparison.Ordinal) || name.StartsWith("BarChip.View.Models", StringComparison.Ordinal)))
                || type.IsEnum && type.Assembly.GetName().Name is "Instrument" or "Spectrometer" or "TcpCommunication";
        }
        public Type BindToType(string? assemblyName, string typeName)
        {
            // 仅解析已加载程序集，避免配置文件触发任意程序集加载。
            var type = Type.GetType(typeName + ", " + assemblyName,
                name => AppDomain.CurrentDomain.GetAssemblies().SingleOrDefault(a => a.GetName().Name == name.Name),
                (assembly, name, ignoreCase) => assembly?.GetType(name, false, ignoreCase), false);
            if (type is null || !Allowed(type)) throw new JsonSerializationException($"配置类型不在白名单：{typeName}。");
            return type;
        }
        public void BindToName(Type serializedType, out string? assemblyName, out string? typeName)
        {
            if (!Allowed(serializedType)) throw new JsonSerializationException($"配置类型不在白名单：{serializedType.FullName}。");
            assemblyName = serializedType.Assembly.GetName().Name;
            typeName = serializedType.FullName;
        }
    }
}
