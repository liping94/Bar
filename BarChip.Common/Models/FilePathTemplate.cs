using Newtonsoft.Json;

namespace BarChip.Common.Models;

/// <summary>路径解析使用的根目录来源。</summary>
public enum FilePathRootSource
{
    Local,
    Server
}

/// <summary>目标文件已存在时的命名冲突策略。</summary>
public enum FilePathConflictPolicy
{
    Overwrite,
    Sequence,
    Timestamp
}

/// <summary>运行时字段值的格式类别。</summary>
public enum FilePathFieldValueKind
{
    String,
    DateTime,
    Integer
}

/// <summary>路径模板可用的字段目录项。</summary>
public sealed record FilePathFieldDefinition(
    string Key,
    string DisplayNameKey,
    string GroupKey,
    FilePathFieldValueKind ValueKind,
    string DefaultFormat = "");

/// <summary>流程上下文中的数据存储配置接口。</summary>
public interface IDataStorageConfiguration
{
    DataStorageSettings DataStorageSettings { get; }
}

/// <summary>单条自定义文件路径模板配置。</summary>
public sealed record FilePathTemplate
{
    private static readonly string[] DefaultFolderArray =
    [
        "{{common|ModelName}}",
        "{{common|TestStartTime:yyyyMMdd}}",
        "{{common|Wafer}}"
    ];

    public static IReadOnlyList<string> DefaultFolders => DefaultFolderArray;

    private string[] _folders = DefaultFolderArray;

    public FilePathRootSource RootSource { get; init; } = FilePathRootSource.Local;

    [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
    public IReadOnlyList<string> Folders
    {
        get => _folders;
        init => _folders = value is null ? Array.Empty<string>() : value is string[] arr ? arr : value.ToArray();
    }
    public string FileName { get; init; } = "{{common|BarId}}";
    public string Extension { get; init; } = "";
    public string EmptyValue { get; init; } = "Unknown";
    public string InvalidCharReplacement { get; init; } = "_";
    public FilePathConflictPolicy Conflict { get; init; } = FilePathConflictPolicy.Sequence;

    public FilePathTemplate Normalize()
    {
        var folders = (Folders ?? Array.Empty<string>())
            .Select(folder => folder ?? "")
            .ToArray();
        return this with
        {
            Folders = folders,
            FileName = FileName ?? "",
            Extension = Extension ?? "",
            EmptyValue = EmptyValue ?? "",
            InvalidCharReplacement = InvalidCharReplacement ?? ""
        };
    }

    public bool Equals(FilePathTemplate? other)
    {
        if (ReferenceEquals(this, other)) return true;
        if (other is null) return false;
        return RootSource == other.RootSource
            && string.Equals(FileName, other.FileName, StringComparison.Ordinal)
            && string.Equals(Extension, other.Extension, StringComparison.Ordinal)
            && string.Equals(EmptyValue, other.EmptyValue, StringComparison.Ordinal)
            && string.Equals(InvalidCharReplacement, other.InvalidCharReplacement, StringComparison.Ordinal)
            && Conflict == other.Conflict
            && (Folders ?? Array.Empty<string>()).SequenceEqual(other.Folders ?? Array.Empty<string>(), StringComparer.Ordinal);
    }

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(RootSource);
        hash.Add(FileName, StringComparer.Ordinal);
        hash.Add(Extension, StringComparer.Ordinal);
        hash.Add(EmptyValue, StringComparer.Ordinal);
        hash.Add(InvalidCharReplacement, StringComparer.Ordinal);
        hash.Add(Conflict);
        if (Folders is not null)
        {
            foreach (var folder in Folders)
                hash.Add(folder, StringComparer.Ordinal);
        }
        return hash.ToHashCode();
    }
}

/// <summary>按 Key 登记的一条文件路径模板条目。</summary>
public sealed record FilePathEntry
{
    public string Key { get; init; } = "";
    public string Description { get; init; } = "";
    public FilePathTemplate Template { get; init; } = new();

    public FilePathEntry Normalize() => this with
    {
        Key = Key?.Trim() ?? "",
        Description = Description?.Trim() ?? "",
        Template = (Template ?? new FilePathTemplate()).Normalize()
    };

    public bool Equals(FilePathEntry? other)
    {
        if (ReferenceEquals(this, other)) return true;
        if (other is null) return false;
        return string.Equals(Key, other.Key, StringComparison.Ordinal)
            && string.Equals(Description, other.Description, StringComparison.Ordinal)
            && Equals(Template, other.Template);
    }

    public override int GetHashCode()
        => HashCode.Combine(
            StringComparer.Ordinal.GetHashCode(Key ?? ""),
            StringComparer.Ordinal.GetHashCode(Description ?? ""),
            Template);
}
