using System.Diagnostics;
using System.IO;
using BarChip.Language;
using FileOperation;

namespace BarChip.View.Services.Appearance;

/// <summary>独立保存界面语言偏好，语言资源仍由 LangService 管理。</summary>
public sealed class LanguagePreferenceService
{
    private readonly string _storageKey;

    public LanguagePreferenceService() : this("Language") { }

    internal LanguagePreferenceService(string storageKey) => _storageKey = storageKey;

    /// <summary>读取有效的语言代码。没有可用偏好时由启动入口按系统语言初始化。</summary>
    public async Task<string?> LoadAsync()
    {
        try
        {
            return FindSupportedCode(await LocalStorage.Instance.GetAsync<string>(_storageKey));
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Trace.TraceWarning("Could not read the language preference: {0}", ex.Message);
            return null;
        }
    }

    /// <summary>保存并应用所选语言，返回偏好是否成功写入。</summary>
    public async Task<bool> SetLanguageAsync(string languageCode)
    {
        var code = FindSupportedCode(languageCode)
            ?? throw new ArgumentOutOfRangeException(nameof(languageCode));
        bool saved;
        try
        {
            saved = await LocalStorage.Instance.WriteAsync(_storageKey, code);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            saved = false;
        }

        // 正常保存完成后再更新界面，避免用户看到语言已切换就退出时丢失偏好。
        LangService.Instance.SwitchLang(code);
        return saved;
    }

    private static string? FindSupportedCode(string? code) =>
        LanguageConst.Instance.LanguageInfos?
            .FirstOrDefault(language => string.Equals(language.Code, code, StringComparison.OrdinalIgnoreCase))?.Code;
}
