using System.IO;
using BarChip.Common.Models;
using BarChip.Language;
using FileOperation;

namespace BarChip.View.Store;

/// <summary>机台设置独立保存，测试计划和试运行使用已保存的副本。</summary>
internal sealed class MachineTestSettingsStore(string storageKey)
{
    public async Task<MachineTestSettings> ReadAsync(CancellationToken cancellationToken = default)
    {
        var settings = await LocalStorage.Instance.GetAsync<MachineTestSettings>(
            storageKey, token: cancellationToken) ?? new MachineTestSettings();
        Validate(settings);
        return settings;
    }

    public Task<bool> SaveAsync(MachineTestSettings settings)
    {
        Validate(settings);
        return LocalStorage.Instance.WriteAsync(storageKey, settings);
    }

    private static void Validate(MachineTestSettings settings)
    {
        if (!settings.IsValid())
            throw new InvalidDataException(LangService.Instance.GetValue("MachineTestInvalidSettings"));
    }
}
