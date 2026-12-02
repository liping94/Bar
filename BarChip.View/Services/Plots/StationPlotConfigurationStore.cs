using System.IO;
using BarChip.View.Models;
using BarChip.View.Store;
using FileOperation;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BarChip.View.Services.Plots;

/// <summary>
/// 按工位独立保存曲线库，只读取当前结构。
/// </summary>
/// <param name="storageKey">曲线配置的存储键。</param>
public sealed class StationPlotConfigurationStore(string storageKey)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private Dictionary<Guid, PlotTypeLibrary> _libraries = new();
    private bool _loaded;
    /// <summary>
    /// 生成工位曲线配置文件使用的存储键。
    /// </summary>
    /// <param name="storageKey">曲线配置的存储键。</param>
    /// <returns>工位曲线配置文件使用的存储键。</returns>
    public static string StorageKey(string storageKey) => TestPlanFile.IsPlanPath(storageKey) ? storageKey : storageKey + "-stations.json";
    /// <summary>
    /// 解析配置文件的完整路径。
    /// </summary>
    /// <param name="key">用于查找或绑定的键。</param>
    /// <returns>配置文件的完整路径。</returns>
    private static string FullPath(string key) => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Pss", "Storage", key);

    /// <summary>
    /// 加载工位独立曲线库，各工位只使用独立的新结构。
    /// </summary>
    /// <param name="stationIds">工位标识集合。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    public async Task InitializeAsync(IEnumerable<Guid> stationIds)
    {
        await _gate.WaitAsync();
        try
        {
            if (_loaded) return;
            var path = FullPath(StorageKey(storageKey));
            if (File.Exists(path))
            {
                // 计划内的曲线库与测试参数共用一个文件，仍按工位分别验证。
                var document = TestPlanFile.IsPlanPath(path)
                    ? ReadPlanDocument(await TestPlanFile.ReadAsync(path))
                    : JsonConvert.DeserializeObject<Document>(await File.ReadAllTextAsync(path))
                        ?? throw new InvalidDataException(Language.LangService.Instance.GetValue("UiStationChartConfigurationIsEmpty"));
                ApplyDocument(document);
            }
            _loaded = true;
        }
        finally { _gate.Release(); }
    }

    /// <summary>在曲线库发布前使用同一份计划快照初始化。</summary>
    internal void InitializeFromPlan(JObject plan)
    {
        ApplyDocument(ReadPlanDocument(plan));
        _loaded = true;
    }

    private static Document ReadPlanDocument(JObject plan) => new()
    {
        Stations = plan["StationPlots"] is JObject section
            ? section.ToObject<Dictionary<Guid, PlotTypeLibrary>>()!
            : throw new InvalidDataException(Language.LangService.Instance.GetValue("UiStationChartConfigurationIsEmpty"))
    };

    private void ApplyDocument(Document document)
    {
        if (document.Version != 1 || document.Stations is null)
            throw new InvalidDataException(Language.LangService.Instance.GetValue("UiInvalidStationChartConfigurationVersion"));
        foreach (var entry in document.Stations)
            if (entry.Key == Guid.Empty || entry.Value is null || PlotTypeConfigurationService.ValidateLibrary(entry.Value, true) is not null)
                throw new InvalidDataException(Language.LangService.Instance.GetValue("UiInvalidStationChartConfiguration"));
        _libraries = document.Stations;
    }

    /// <summary>
    /// 读取指定工位的曲线库副本，隔离调用方对缓存的修改。
    /// </summary>
    /// <param name="stationId">工位的稳定标识。</param>
    /// <returns>指定工位曲线库的独立副本；未保存的工位返回空库。</returns>
    public PlotTypeLibrary Read(Guid stationId)
    {
        if (!_loaded) throw new InvalidOperationException(Language.LangService.Instance.GetValue("UiStationChartConfigurationIsNotInitialized"));
        return _libraries.TryGetValue(stationId, out var library) ? Clone(library) : new();
    }

    /// <summary>
    /// 判断是否具有类型集合。
    /// </summary>
    /// <param name="stationId">工位的稳定标识。</param>
    /// <returns>具有类型集合的判断结果。</returns>
    public bool HasTypes(Guid stationId) => Read(stationId).Types.Length > 0;

    /// <summary>
    /// 验证并保存指定工位的曲线库，写入成功后更新内存状态。
    /// </summary>
    /// <param name="stationId">工位的稳定标识。</param>
    /// <param name="library">配置库。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    public async Task SaveAsync(Guid stationId, PlotTypeLibrary library)
    {
        if (!_loaded || stationId == Guid.Empty) throw new InvalidOperationException(Language.LangService.Instance.GetValue("UiStationChartConfigurationIsNotInitialized"));
        if (PlotTypeConfigurationService.ValidateLibrary(library, true) is { } error) throw new InvalidDataException(error);
        await _gate.WaitAsync();
        try
        {
            var next = new Dictionary<Guid, PlotTypeLibrary>(_libraries) { [stationId] = Clone(library) };
            await WriteAsync(next);
            _libraries = next;
        }
        finally { _gate.Release(); }
    }

    /// <summary>
    /// 向指定目标写入数据。
    /// </summary>
    /// <param name="libraries">按工位标识保存的曲线库。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    private async Task WriteAsync(Dictionary<Guid, PlotTypeLibrary> libraries)
    {
        if (TestPlanFile.IsPlanPath(storageKey))
        {
            await TestPlanFile.UpdateAsync(FullPath(storageKey), document => document["StationPlots"] = JObject.FromObject(libraries));
            return;
        }
        if (!await LocalStorage.Instance.WriteAsync(StorageKey(storageKey), new Document { Stations = libraries }))
            throw new IOException(Language.LangService.Instance.GetValue("UiFailedToSaveStationChartSettingsTheOriginalConfiguration"));
    }

    /// <summary>
    /// 复制曲线库中的类型、坐标轴和 Series 配置。
    /// </summary>
    /// <param name="library">配置库。</param>
    /// <returns>当前对象的副本。</returns>
    private static PlotTypeLibrary Clone(PlotTypeLibrary library)
        => library with { Types = library.Types.Select(type => type.Snapshot()).ToArray() };

    private sealed class Document
    {
        /// <summary>
        /// 数据或组件版本。
        /// </summary>
        [JsonProperty(Required = Required.Always)]
        public int Version { get; set; } = 1;
        /// <summary>
        /// 工位集合。
        /// </summary>
        [JsonProperty(Required = Required.Always)]
        public Dictionary<Guid, PlotTypeLibrary> Stations { get; set; } = new();
    }
}
