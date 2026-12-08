using BarChip.Common.Models.Conditions;
using BarChip.View.Conditions;
using BarChip.View.Models;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.Services.Devices;

/// <summary>
/// 检查保存的全部测试型号与当前编辑草稿。失败时保守阻止变更，不读取设备或发送命令。
/// </summary>
/// <param name="context">应用型号与测试参数上下文。</param>
public sealed class SourceRangeReferenceService(AppContext context)
{
    /// <summary>
    /// 检查设备修改是否破坏已有型号的档位引用。
    /// </summary>
    /// <param name="previous">上一个对象或状态。</param>
    /// <param name="next">准备替换的新内容。</param>
    /// <returns>破坏已有引用时的说明；允许保存时为空文本。</returns>
    public async Task<string> ValidateChangeAsync(HardwareInfo? previous, HardwareInfo? next)
    {
        // 档位修改由同步服务更新条件；仅保留删除整台设备的工位引用保护。
        if (previous is null || next is not null) return "";
        var references = await ReadAsync(previous.StationEndpointIds());
        if (references.Count > 0) return Language.LangService.Instance.Format("UiDeviceIsStillReferencedBy0ReplaceStationDevices", references[0].Location);
        return "";
    }
    /// <summary>
    /// 读取指定来源的数据。
    /// </summary>
    /// <param name="deviceId">设备配置标识。</param>
    /// <returns>异步返回的已保存配置中的档位引用信息集合。</returns>
    public Task<IReadOnlyList<SourceRangeReference>> ReadAsync(Guid deviceId) => ReadAsync([deviceId]);

    private async Task<IReadOnlyList<SourceRangeReference>> ReadAsync(IReadOnlyCollection<Guid> deviceIds)
    {
        await context.InitParam;
        var result = new List<SourceRangeReference>();
        if (context.Condition is { } live) Add(live,Language.LangService.Instance.GetValue("UiCurrentDraft"),deviceIds,result);
        foreach (var (name,condition) in await context.ReadSavedHardwareConditionsAsync()) Add(condition,name,deviceIds,result);
        return result;
    }
    /// <summary>
    /// 添加一个配置条目。
    /// </summary>
    /// <param name="condition">测试条件。</param>
    /// <param name="name">名称。</param>
    /// <param name="deviceIds">实际可绑定的设备配置标识。</param>
    /// <param name="result">操作结果。</param>
    private static void Add(ProcessCondition condition,string name,IReadOnlyCollection<Guid> deviceIds,List<SourceRangeReference> result)
    {
        foreach (var station in condition.StationConditions)
        {
            foreach (var binding in station.Info?.DeviceBindings.Where(b => b.DeviceId is { } id && deviceIds.Contains(id)) ?? Enumerable.Empty<Hardware.Abstractions.StationDeviceBinding>())
            {
                var location=$"{name} / {station.Info?.Description} / {binding.Key}";
                result.Add(new(location,binding.Key,Instrument.Models.SourceRangeRole.Current,null));
                result.AddRange(SourceRangeSelections.Enumerate(station).Where(r=>r.Key==binding.Key).Select(r=>new SourceRangeReference(location+" / "+r.Title,r.Key,r.Role,r.Selection)));
            }
        }
    }
}
/// <summary>
/// 已保存条件中的源表档位引用。
/// </summary>
/// <param name="Location">节点在画布中的位置。</param>
/// <param name="Key">用于查找或绑定的键。</param>
/// <param name="Role">角色信息。</param>
/// <param name="Selection">当前选择。</param>
public sealed record SourceRangeReference(string Location,string Key,Instrument.Models.SourceRangeRole Role,InstrumentRange? Selection)
{
    /// <summary>
    /// 摘要信息。
    /// </summary>
    public string Summary => Selection is null ? Location : $"{Location} · {Selection.DisplayText}";
}
