using BarChip.Common.Models;
using FlowEngine;

namespace BarChip.Flow.Operation;

/// <summary>为 Action 和 C# 脚本提供按 Key 读取及解析自定义文件路径的扩展方法。</summary>
public static class FilePathContextExtensions
{
    extension(IProcessContext context)
    {
        /// <summary>从当前任务冻结的存储配置中按 Key 查找自定义路径模板。</summary>
        public FilePathEntry? FindFilePathTemplate(string key)
        {
            ArgumentNullException.ThrowIfNull(context);
            return TryGetDataStorage(context)?.FindPathTemplate(key);
        }

        /// <summary>按 Key 结合当前运行数据（Bar、工位、Chip、测点索引等）解析完整文件路径。</summary>
        public string ResolveFilePath(
            string key,
            int? actionIndex = null,
            IReadOnlyDictionary<string, object?>? extras = null,
            bool applyConflictPolicy = true,
            bool ensureDirectory = false)
        {
            ArgumentNullException.ThrowIfNull(context);
            var storage = TryGetDataStorage(context)
                ?? throw new InvalidOperationException("当前流程上下文未加载系统数据存储配置。");
            var runData = context.GetData<OperationRunData>();
            var values = runData.BuildPathValues(actionIndex, extras);
            return FilePathTemplateEngine.ResolvePath(storage, key, values, applyConflictPolicy, ensureDirectory);
        }

        /// <summary>安全尝试按 Key 解析路径；未配置该 Key 或上下文缺少存储配置时返回 false。</summary>
        public bool TryResolveFilePath(
            string key,
            out string? path,
            int? actionIndex = null,
            IReadOnlyDictionary<string, object?>? extras = null,
            bool applyConflictPolicy = true,
            bool ensureDirectory = false)
        {
            ArgumentNullException.ThrowIfNull(context);
            path = null;
            var storage = TryGetDataStorage(context);
            if (storage?.FindPathTemplate(key) is null)
                return false;

            var runData = context.GetData<OperationRunData>();
            var values = runData.BuildPathValues(actionIndex, extras);
            path = FilePathTemplateEngine.ResolvePath(storage, key, values, applyConflictPolicy, ensureDirectory);
            return true;
        }
    }

    private static DataStorageSettings? TryGetDataStorage(IProcessContext context)
    {
        try
        {
            return context.GetCommonSettings<IDataStorageConfiguration>().DataStorageSettings;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }
}
