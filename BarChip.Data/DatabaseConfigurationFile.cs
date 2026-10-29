using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using BarChip.Data.Abstractions;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Linq;

namespace BarChip.Data;

/// <summary>记录原文件内容和版本，用于发现编辑期间的外部修改。</summary>
/// <param name="Text">原文件内容；文件缺失时为空。</param>
/// <param name="Version">原始字节的摘要；文件缺失时为空。</param>
public sealed record DatabaseConfigurationSnapshot(string? Text, string? Version);

/// <summary>读取和原子保存 database.json，不应用环境变量，不打开数据库。</summary>
public sealed class DatabaseConfigurationFile
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>创建配置文件服务；测试可传入隔离文件路径。</summary>
    /// <param name="path">配置文件路径，默认使用应用运行目录。</param>
    public DatabaseConfigurationFile(string? path = null) => FilePath = Path.GetFullPath(path ?? Path.Combine(AppContext.BaseDirectory, "database.json"));

    /// <summary>当前编辑的应用配置文件。</summary>
    public string FilePath { get; }
    /// <summary>最近一次成功保存前的备份。</summary>
    public string BackupPath => FilePath + ".bak";

    /// <summary>读取原始快照；即使 JSON 损坏，也能记录版本供用户导入修复。</summary>
    /// <returns>包含文件字节摘要的快照。</returns>
    public async Task<DatabaseConfigurationSnapshot> ReadAsync()
    {
        byte[] bytes;
        try { bytes = await File.ReadAllBytesAsync(FilePath).ConfigureAwait(false); }
        catch (FileNotFoundException) { return new(null, null); }
        catch (DirectoryNotFoundException) { return new(null, null); }
        using var reader = new StreamReader(new MemoryStream(bytes), Encoding.UTF8, true);
        return new(await reader.ReadToEndAsync().ConfigureAwait(false), Convert.ToHexString(SHA256.HashData(bytes)));
    }

    /// <summary>解析并校验文件，保留原字段大小写、额外根配置节和省略的可选字段。</summary>
    /// <param name="text">JSON 文本；空引用表示首次创建默认配置。</param>
    /// <returns>可以安全编辑的原始 JSON 对象。</returns>
    public JObject Parse(string? text)
    {
        try
        {
            var root = text is null
                ? JObject.FromObject(new { Database = DatabaseOptions.CreateDefault() },
                    JsonSerializer.Create(new JsonSerializerSettings { Converters = { new StringEnumConverter() } }))
                : JObject.Parse(text, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            Validate(root);
            return root;
        }
        catch (JsonException) { throw new DatabaseConfigurationException("JSON 格式错误或包含重复字段，请检查配置文件。"); }
    }

    /// <summary>使用现有工厂规则校验参数和本地路径，不创建数据服务或数据库文件。</summary>
    /// <param name="root">待校验的配置。</param>
    public void Validate(JObject root)
    {
        CheckCaseDuplicates(root);
        var options = DatabaseConfiguration.ReadOptions(root);
        foreach (var pair in options.Connections)
        {
            try { _ = new DbConnectionStringBuilder { ConnectionString = pair.Value.ConnectionString }; }
            catch (ArgumentException) { throw new DatabaseConfigurationException($"连接“{pair.Key}”的连接字符串格式无效。"); }
        }
        using var factory = new DatabaseServiceFactory(options, Path.GetDirectoryName(FilePath));
    }

    /// <summary>保存前校验版本，以同目录临时文件原子替换并保留原文件备份。</summary>
    /// <param name="root">待保存的完整配置。</param>
    /// <param name="expectedVersion">页面读取时的文件版本。</param>
    /// <param name="ensureAllowed">提交前再次检查调用者权限。</param>
    /// <returns>保存后的新快照。</returns>
    public async Task<DatabaseConfigurationSnapshot> SaveAsync(JObject root, string? expectedVersion, Action? ensureAllowed = null)
    {
        var copy = (JObject)root.DeepClone();
        Validate(copy);
        var text = copy.ToString(Formatting.Indented) + Environment.NewLine;
        var bytes = new UTF8Encoding(false).GetBytes(text);
        await _gate.WaitAsync().ConfigureAwait(false);
        string? temporary = null;
        try
        {
            ensureAllowed?.Invoke();
            var current = await ReadAsync().ConfigureAwait(false);
            if (current.Version != expectedVersion) throw new DatabaseConfigurationConflictException();
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            temporary = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous))
            {
                await stream.WriteAsync(bytes).ConfigureAwait(false);
                stream.Flush(true);
            }
            // 写临时文件期间仍可能有外部修改；最后一步前再检查，禁止静默覆盖。
            if ((await ReadAsync().ConfigureAwait(false)).Version != expectedVersion) throw new DatabaseConfigurationConflictException();
            ensureAllowed?.Invoke();
            if (expectedVersion is null) File.Move(temporary, FilePath);
            else File.Replace(temporary, FilePath, BackupPath);
            temporary = null;
            return new(text, Convert.ToHexString(SHA256.HashData(bytes)));
        }
        finally
        {
            if (temporary is not null)
            {
                try { File.Delete(temporary); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            _gate.Release();
        }
    }

    /// <summary>拒绝不区分大小写的重复配置键，避免读取和保存选中不同字段。</summary>
    private static void CheckCaseDuplicates(JObject root)
    {
        static void Check(JObject value)
        {
            if (value.Properties().GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1))
                throw new DatabaseConfigurationException("数据库配置包含不区分大小写的重复字段或连接名称。");
        }
        Check(root);
        if (root.GetValue("Database", StringComparison.OrdinalIgnoreCase) is not JObject section) return;
        Check(section);
        if (section.GetValue("Connections", StringComparison.OrdinalIgnoreCase) is not JObject connections) return;
        Check(connections);
        foreach (var item in connections.Properties()) if (item.Value is JObject connection) Check(connection);
    }
}

/// <summary>编辑期间原文件发生变化，需要重新读取后再保存。</summary>
public sealed class DatabaseConfigurationConflictException : IOException
{
    /// <summary>创建不包含连接字符串或凭据的冲突提示。</summary>
    public DatabaseConfigurationConflictException() : base("配置文件已被其它程序修改，请重新读取后再保存。") { }
}
