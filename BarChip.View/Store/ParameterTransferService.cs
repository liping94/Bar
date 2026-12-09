using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using BarChip.Common.Models;
using BarChip.Common.Serialization;
using BarChip.Data;
using BarChip.View.Conditions;
using BarChip.View.Models;
using BarChip.View.Models.Operation;
using BarChip.View.Services.Appearance;
using BarChip.View.Services.Devices;
using BarChip.View.Services.Plots;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BarChip.View.Store;

public sealed record ParameterTransferModule(string Id, string NameKey, string ContentKey, bool DefaultSelected);
public sealed record ParameterTransferFile(string Module, string Path, string Sha256);
public sealed record ParameterTransferManifest(int Version, DateTimeOffset CreatedAt, string ApplicationVersion,
    IReadOnlyList<ParameterTransferFile> Files);
public sealed record ParameterTransferPreview(ParameterTransferManifest Manifest, IReadOnlyDictionary<string, byte[]> Contents);

/// <summary>只迁移登记的配置。运行期间暂存导入包，在下次启动读取配置之前提交。</summary>
public sealed class ParameterTransferService
{
    public static IReadOnlyList<ParameterTransferModule> Modules { get; } = new[]
    {
        new ParameterTransferModule("plans", "TransferPlans", "TransferPlansContent", true),
        new ParameterTransferModule("hardware", "UiHardwareSettings", "TransferHardwareContent", true),
        new ParameterTransferModule("machine", "MachineTestSettings", "TransferMachineContent", true),
        new ParameterTransferModule("appearance", "TransferAppearance", "TransferAppearanceContent", true),
        new ParameterTransferModule("storage", "UiDataStorage", "TransferStorageContent", false),
        new ParameterTransferModule("database", "DbConfiguration", "TransferDatabaseContent", false)
    };

    private const long MaxFileBytes = 32 * 1024 * 1024;
    private const long MaxPackageBytes = 256 * 1024 * 1024;
    private const int MaxFiles = 2048;
    private readonly string _storageRoot;
    private readonly string _applicationRoot;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private string WorkRoot => Path.Combine(_storageRoot, "ParameterTransfer");
    private string PendingPath => Path.Combine(WorkRoot, "pending.barparams");
    private string JournalPath => Path.Combine(WorkRoot, "transaction.json");

    public ParameterTransferService() : this(Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData), "Pss", "Storage"), System.AppContext.BaseDirectory) { }

    // 独立目录便于临时回归验证，不接触真实机台参数。
    public ParameterTransferService(string storageRoot, string applicationRoot)
    {
        _storageRoot = Path.GetFullPath(storageRoot);
        _applicationRoot = Path.GetFullPath(applicationRoot);
    }

    public bool HasPendingImport => File.Exists(PendingPath);
    public bool HasUnfinishedTransaction => File.Exists(JournalPath);

    public IReadOnlyDictionary<string, int> CountLocalFiles() => EnumerateFiles()
        .GroupBy(file => file.Module).ToDictionary(group => group.Key, group => group.Count());

    private IEnumerable<(string Module, string Path)> EnumerateFiles()
    {
        var plans = Path.Combine(_storageRoot, "TestPlans");
        if (Directory.Exists(plans))
        {
            foreach (var path in Directory.EnumerateFiles(plans, "*" + TestPlanFile.Extension).OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
                yield return ("plans", "TestPlans/" + Path.GetFileName(path));
            if (File.Exists(Path.Combine(plans, ".active"))) yield return ("plans", "TestPlans/.active");
        }
        foreach (var (module, paths) in new[]
        {
            ("hardware", new[] { "Hardware" }),
            ("machine", new[] { "MachineTestSettings.json" }),
            ("appearance", new[] { "Theme", "Language", "OperationChipColors", "OperationResultPalette" }),
            ("storage", new[] { "DataStorageSettings.json" }),
            ("database", new[] { "database.json" })
        })
            foreach (var path in paths)
                if (File.Exists(Target(module, path))) yield return (module, path);
    }

    /// <summary>读取最后保存的文件，完整验证后原子生成参数包。</summary>
    public async Task ExportAsync(string destination, IEnumerable<string> selectedModules)
    {
        var selected = ValidateSelection(selectedModules);
        var files = new List<ParameterTransferFile>();
        var contents = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in EnumerateFiles().Where(file => selected.Contains(file.Module)))
        {
            var path = Target(file.Module, file.Path);
            if (new FileInfo(path).Length > MaxFileBytes) throw InvalidPackage();
            var bytes = await File.ReadAllBytesAsync(path).ConfigureAwait(false);
            files.Add(new(file.Module, file.Path, Hash(bytes)));
            contents.Add(file.Path, bytes);
        }
        var manifest = new ParameterTransferManifest(1, DateTimeOffset.Now,
            System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version?.ToString() ?? "", files);
        ValidateContents(manifest, contents);
        // 禁止把导出目标放进受管配置目录，避免误覆盖正在使用的配置或待导入包。
        var fullDestination = Path.GetFullPath(destination);
        if (fullDestination.StartsWith(_storageRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            || EnumerateFiles().Any(file => string.Equals(Target(file.Module, file.Path), fullDestination, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("TransferDestinationInvalid");
        await WritePackageAsync(fullDestination, manifest, contents).ConfigureAwait(false);
    }

    public async Task<ParameterTransferPreview> PreviewAsync(string path)
    {
        using var archive = ZipFile.OpenRead(path);
        if (archive.Entries.Count is < 2 or > MaxFiles + 1 || archive.Entries.Sum(entry => entry.Length) > MaxPackageBytes)
            throw InvalidPackage();
        var entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in archive.Entries)
            if (entry.Length > MaxFileBytes || !entries.TryAdd(entry.FullName, entry)) throw InvalidPackage();
        if (!entries.TryGetValue("manifest.json", out var manifestEntry)) throw InvalidPackage();
        var manifestBytes = await ReadEntryAsync(manifestEntry).ConfigureAwait(false);
        var manifest = JsonConvert.DeserializeObject<ParameterTransferManifest>(Encoding.UTF8.GetString(manifestBytes))
            ?? throw InvalidPackage();
        if (manifest.Version != 1 || manifest.Files is null || manifest.Files.Count == 0 || manifest.Files.Count > MaxFiles
            || entries.Count != manifest.Files.Count + 1) throw InvalidPackage();
        var contents = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in manifest.Files)
        {
            if (file is null || !IsAllowed(file.Module, file.Path) || !entries.TryGetValue("files/" + file.Path, out var entry)
                || contents.ContainsKey(file.Path)) throw InvalidPackage();
            contents.Add(file.Path, await ReadEntryAsync(entry).ConfigureAwait(false));
        }
        ValidateContents(manifest, contents);
        return new(manifest, contents);
    }

    /// <summary>重新读取并校验源包，仅暂存用户选中的模块。</summary>
    public async Task StageImportAsync(string source, IEnumerable<string> selectedModules, ParameterTransferManifest? expected = null)
    {
        var selected = ValidateSelection(selectedModules);
        var preview = await PreviewAsync(source).ConfigureAwait(false);
        if (expected is not null && JsonConvert.SerializeObject(expected) != JsonConvert.SerializeObject(preview.Manifest))
            throw new InvalidOperationException("TransferPackageChanged");
        var files = preview.Manifest.Files.Where(file => selected.Contains(file.Module)).ToArray();
        if (selected.Any(id => !files.Any(file => file.Module == id))) throw InvalidPackage();
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            Directory.CreateDirectory(WorkRoot);
            await WritePackageAsync(PendingPath, preview.Manifest with { Files = files }, preview.Contents).ConfigureAwait(false);
        }
        finally { _gate.Release(); }
    }

    public void CancelPendingImport()
    {
        _gate.Wait();
        try { File.Delete(PendingPath); }
        finally { _gate.Release(); }
    }

    /// <summary>先备份全部目标再提交；异常或上次启动中断时恢复原文件。成功备份留在 Backups 下。</summary>
    public async Task<bool> ApplyPendingAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (File.Exists(JournalPath)) await RecoverAsync().ConfigureAwait(false);
            if (!HasPendingImport) return false;
            var preview = await PreviewAsync(PendingPath).ConfigureAwait(false);
            var backup = Path.Combine(WorkRoot, "Backups", DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(backup);
            var originals = new List<OriginalFile>();
            foreach (var file in preview.Manifest.Files)
            {
                var target = Target(file.Module, file.Path);
                var index = originals.Count.ToString();
                var existed = File.Exists(target);
                if (existed) File.Copy(target, Path.Combine(backup, index));
                originals.Add(new(file.Module, file.Path, index, existed));
            }
            var transaction = new Transaction(backup, originals, false);
            await WriteAtomicAsync(Path.Combine(backup, "rollback.json"), JsonBytes(transaction)).ConfigureAwait(false);
            await WriteAtomicAsync(JournalPath, JsonBytes(transaction)).ConfigureAwait(false);
            try
            {
                foreach (var file in preview.Manifest.Files)
                    await WriteAtomicAsync(Target(file.Module, file.Path), preview.Contents[file.Path]).ConfigureAwait(false);
                // 提交标记持久化之后才移除待导入包；下次启动不会回滚已完成的事务。
                await WriteAtomicAsync(JournalPath, JsonBytes(transaction with { Committed = true })).ConfigureAwait(false);
            }
            catch
            {
                await RecoverAsync().ConfigureAwait(false);
                throw;
            }
            File.Delete(PendingPath);
            File.Delete(JournalPath);
            return true;
        }
        finally { _gate.Release(); }
    }

    private async Task RecoverAsync()
    {
        var transaction = JsonConvert.DeserializeObject<Transaction>(await File.ReadAllTextAsync(JournalPath).ConfigureAwait(false))
            ?? throw InvalidPackage();
        if (!Path.GetFullPath(transaction.Backup).StartsWith(Path.Combine(WorkRoot, "Backups") + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase)) throw InvalidPackage();
        if (!transaction.Committed)
        {
            // 不删除备份；恢复中断后下次仍能重复恢复。恢复失败则保留日志并终止启动。
            foreach (var file in transaction.Files)
            {
                if (!IsAllowed(file.Module, file.Path) || file.Index.Length == 0 || file.Index.Any(c => c is < '0' or > '9')) throw InvalidPackage();
                var target = Target(file.Module, file.Path);
                if (file.Existed)
                    await WriteAtomicAsync(target, await File.ReadAllBytesAsync(Path.Combine(transaction.Backup, file.Index)).ConfigureAwait(false)).ConfigureAwait(false);
                else File.Delete(target);
            }
        }
        else File.Delete(PendingPath);
        File.Delete(JournalPath);
    }

    private string Target(string module, string path)
    {
        if (!IsAllowed(module, path)) throw InvalidPackage();
        var root = module == "database" ? _applicationRoot : _storageRoot;
        var target = Path.GetFullPath(Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar)));
        // 拒绝链接目录，确保归档中的文件始终写到登记目录内部。
        for (var current = target; current is not null; current = Path.GetDirectoryName(current))
        {
            if ((File.Exists(current) || Directory.Exists(current)) && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw InvalidPackage();
            if (string.Equals(current, root, StringComparison.OrdinalIgnoreCase)) break;
        }
        return target;
    }

    private static bool IsAllowed(string? module, string? path)
    {
        if (string.IsNullOrEmpty(path)) return false;
        if (module == "plans")
        {
            if (!path.StartsWith("TestPlans/", StringComparison.Ordinal)) return false;
            var name = path[10..];
            if (name == ".active") return true;
            if (!name.EndsWith(TestPlanFile.Extension, StringComparison.Ordinal) || name.Contains('/') || name.Contains('\\')) return false;
            try { TestModelStore.ValidatePlanName(name[..^TestPlanFile.Extension.Length]); return true; }
            catch (ArgumentException) { return false; }
        }
        return module switch
        {
            "hardware" => path == "Hardware",
            "machine" => path == "MachineTestSettings.json",
            "appearance" => path is "Theme" or "Language" or "OperationChipColors" or "OperationResultPalette",
            "storage" => path == "DataStorageSettings.json",
            "database" => path == "database.json",
            _ => false
        };
    }

    private static void ValidateContents(ParameterTransferManifest manifest, IReadOnlyDictionary<string, byte[]> contents)
    {
        if (manifest.Files.Count is < 1 or > MaxFiles || manifest.Files.Sum(file => (long)contents[file.Path].Length) > MaxPackageBytes)
            throw InvalidPackage();
        foreach (var file in manifest.Files)
        {
            var bytes = contents[file.Path];
            if (!IsAllowed(file.Module, file.Path) || bytes.Length > MaxFileBytes || !string.Equals(Hash(bytes), file.Sha256, StringComparison.OrdinalIgnoreCase))
                throw InvalidPackage();
            var text = Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF');
            if (file.Path == "TestPlans/.active")
            {
                if (!manifest.Files.Any(plan => plan.Module == "plans" && plan.Path == "TestPlans/" + text.Trim())) throw InvalidPackage();
                continue;
            }
            var token = JToken.Parse(text, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            if (token.Type == JTokenType.Null) throw InvalidPackage();
            if (file.Module == "plans")
            {
                if (token is not JObject plan || plan["Version"]?.Type != JTokenType.Integer
                    || plan.Value<int>("Version") != 1 || plan["Condition"] is not JObject condition) throw InvalidPackage();
                var model = condition.ToObject<ProcessCondition>(JsonSerializer.Create(ConfigurationJson.CreateSettings())) ?? throw InvalidPackage();
                model.NormalizeStations();
                model.ValidateCommonTestSettings();
                new StationPlotConfigurationStore(file.Path).InitializeFromPlan(plan);
                if (plan["CsvTemplate"] is { Type: not JTokenType.Null } template)
                    _ = FileOperation.Csv.CsvDocumentJson.Deserialize(template.ToString());
            }
            else if (file.Module == "machine" && token.ToObject<MachineTestSettings>()?.IsValid() != true) throw InvalidPackage();
            else if (file.Module == "storage")
            {
                var settings = token.ToObject<DataStorageSettings>() ?? throw InvalidPackage();
                if (DataStorageSettingsStore.NormalizeDirectory(settings.LocalPath) is null
                    || settings.ServerEnabled && DataStorageSettingsStore.NormalizeDirectory(settings.ServerPath) is null
                    || !FilePathTemplateEngine.ValidateEntries(settings.PathTemplates)) throw InvalidPackage();
            }
            else if (file.Module == "database") _ = new DatabaseConfigurationFile().Parse(text);
            else if (file.Module == "hardware")
                HardwareService.ValidateCatalog(token.ToObject<List<HardwareInfo>>(JsonSerializer.Create(ConfigurationJson.CreateSettings())) ?? throw InvalidPackage());
            else if (file.Path == "Theme" && (token.Type != JTokenType.String
                || !Enum.TryParse<ThemeMode>(token.Value<string>(), out var theme) || !Enum.IsDefined(typeof(ThemeMode), theme))) throw InvalidPackage();
            else if (file.Path == "Language" && token.Value<string>() is not ("zh-CN" or "en-US")) throw InvalidPackage();
            else if (file.Path == "OperationChipColors" && token.ToObject<ChipResultColorSettings>()?.IsValid() != true) throw InvalidPackage();
            else if (file.Path == "OperationResultPalette")
            {
                var palette = token.ToObject<OperationResultPalette>() ?? throw InvalidPackage();
                if (!OperationResultPalette.ValidColor(palette.PassColor) || !OperationResultPalette.ValidColor(palette.FailColor)
                    || !OperationResultPalette.ValidColor(palette.NeutralColor)) throw InvalidPackage();
            }
        }
    }

    private static HashSet<string> ValidateSelection(IEnumerable<string> selectedModules)
    {
        var selected = selectedModules.ToHashSet(StringComparer.Ordinal);
        if (selected.Count == 0 || selected.Any(id => !Modules.Any(module => module.Id == id))) throw InvalidPackage();
        return selected;
    }

    private static async Task<byte[]> ReadEntryAsync(ZipArchiveEntry entry)
    {
        await using var stream = entry.Open();
        using var memory = new MemoryStream();
        var buffer = new byte[81920];
        int count;
        while ((count = await stream.ReadAsync(buffer).ConfigureAwait(false)) != 0)
        {
            if (memory.Length + count > MaxFileBytes) throw InvalidPackage();
            memory.Write(buffer, 0, count);
        }
        return memory.ToArray();
    }

    private static async Task WritePackageAsync(string path, ParameterTransferManifest manifest, IReadOnlyDictionary<string, byte[]> contents)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var archive = ZipFile.Open(temporary, ZipArchiveMode.Create))
            {
                await using (var stream = archive.CreateEntry("manifest.json").Open())
                    await stream.WriteAsync(JsonBytes(manifest)).ConfigureAwait(false);
                foreach (var file in manifest.Files)
                {
                    await using var stream = archive.CreateEntry("files/" + file.Path, CompressionLevel.Optimal).Open();
                    await stream.WriteAsync(contents[file.Path]).ConfigureAwait(false);
                }
            }
            File.Move(temporary, path, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private static async Task WriteAtomicAsync(string path, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await stream.WriteAsync(bytes).ConfigureAwait(false);
                stream.Flush(true);
            }
            File.Move(temporary, path, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private static byte[] JsonBytes(object value) => Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(value, Formatting.Indented));
    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
    private static InvalidDataException InvalidPackage() => new("TransferInvalidPackage");
    private sealed record OriginalFile(string Module, string Path, string Index, bool Existed);
    private sealed record Transaction(string Backup, IReadOnlyList<OriginalFile> Files, bool Committed);
}
