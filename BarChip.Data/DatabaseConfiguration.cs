using System.Collections;
using BarChip.Data.Abstractions;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Linq;

namespace BarChip.Data;

public static class DatabaseConfiguration
{
    /// <summary>
    /// 读取数据库配置，并应用 PSS_BAR_Database__ 前缀的环境变量覆盖。
    /// </summary>
    /// <param name="path">属性访问路径。</param>
    /// <returns>数据库连接与默认提供程序配置。</returns>
    public static DatabaseOptions Load(string? path = null)
    {
        path ??= Path.Combine(AppContext.BaseDirectory, "database.json");
        try
        {
            var settings = new JsonSerializerSettings { MissingMemberHandling = MissingMemberHandling.Error };
            settings.Converters.Add(new StringEnumConverter { AllowIntegerValues = false });
            var root = File.Exists(path) ? JObject.Parse(File.ReadAllText(path))
                : JObject.FromObject(new { Database = DatabaseOptions.CreateDefault() }, JsonSerializer.Create(settings));
            foreach (DictionaryEntry entry in Environment.GetEnvironmentVariables())
            {
                var key = (string)entry.Key;
                const string prefix = "PSS_BAR_Database__";
                if (!key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                var parts = ("Database__" + key[prefix.Length..]).Split("__", StringSplitOptions.None);
                var valid = parts.Length == 2 && parts[1].Equals("DefaultConnection", StringComparison.OrdinalIgnoreCase)
                    || parts.Length == 4 && parts[1].Equals("Connections", StringComparison.OrdinalIgnoreCase);
                if (!valid || parts.Any(string.IsNullOrWhiteSpace))
                    throw new DatabaseConfigurationException("数据库环境变量应为 PSS_BAR_Database__DefaultConnection 或 PSS_BAR_Database__Connections__连接名__属性名。");
                JObject current = root;
                foreach (var part in parts[..^1])
                {
                    if (string.IsNullOrWhiteSpace(part)) throw new DatabaseConfigurationException("数据库配置键不能为空。");
                    var property = current.Property(part, StringComparison.OrdinalIgnoreCase);
                    if (property is null) { current[part] = new JObject(); property = current.Property(part)!; }
                    current = property.Value as JObject ?? throw new DatabaseConfigurationException("数据库配置结构无效。");
                }
                var name = current.Property(parts[^1], StringComparison.OrdinalIgnoreCase)?.Name ?? parts[^1];
                current[name] = Convert.ToString(entry.Value);
            }
            return ReadOptions(root);
        }
        catch (DatabaseConfigurationException) { throw; }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or ArgumentException)
        { throw new DatabaseConfigurationException("无法读取数据库配置，请检查 database.json 的格式、访问权限及环境变量。"); }
    }

    /// <summary>
    /// 解析已准备好的配置；编辑器使用原文件，运行时先应用环境变量再调用这里。
    /// </summary>
    /// <param name="root">数据库配置根对象。</param>
    /// <returns>未打开连接的配置选项。</returns>
    internal static DatabaseOptions ReadOptions(JObject root)
    {
        try
        {
            var settings = new JsonSerializerSettings { MissingMemberHandling = MissingMemberHandling.Error };
            settings.Converters.Add(new StringEnumConverter { AllowIntegerValues = false });
            var section = root.GetValue("Database", StringComparison.OrdinalIgnoreCase)
                ?? throw new DatabaseConfigurationException("缺少 Database 配置节。");
            if (section is not JObject sectionObject || sectionObject.GetValue("Connections", StringComparison.OrdinalIgnoreCase) is not JObject connections || connections.Properties().Any(p =>
                    p.Value is not JObject value || value.GetValue("Provider", StringComparison.OrdinalIgnoreCase)?.Type != JTokenType.String))
                throw new DatabaseConfigurationException("每个命名连接必须声明 Provider 字符串。");
            if (sectionObject.GetValue("DefaultConnection", StringComparison.OrdinalIgnoreCase) is { } defaultConnection
                && defaultConnection.Type != JTokenType.String)
                throw new DatabaseConfigurationException("DefaultConnection 必须为连接名字符串。");
            if (sectionObject.GetValue("EntityConnections", StringComparison.OrdinalIgnoreCase) is not null)
                throw new DatabaseConfigurationException("请移除 EntityConnections；现在通过工厂创建固定连接的实例，不再按实体自动切库。");
            return section.ToObject<DatabaseOptions>(JsonSerializer.Create(settings))
                ?? throw new DatabaseConfigurationException("Database 配置不能为空。");
        }
        catch (DatabaseConfigurationException) { throw; }
        catch (Exception ex) when (ex is JsonException or ArgumentException)
        { throw new DatabaseConfigurationException("数据库配置结构或字段类型无效。"); }
    }
}
