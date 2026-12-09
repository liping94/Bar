namespace BarChip.Hardware.Visa;

/// <summary>基于现代 VISA.NET 自动扫描与枚举当前系统在线仪器资源。</summary>
public static class VisaResourceDiscovery
{
    /// <summary>枚举匹配指定 VISA 过滤表达式的资源描述符（去重并排序）。</summary>
    /// <param name="filter">VISA 搜索表达式，默认 <c>?*INSTR</c>。</param>
    /// <returns>规范化去重后的资源描述符列表。</returns>
    public static IReadOnlyList<string> FindResources(string filter = "?*INSTR")
    {
        if (string.IsNullOrWhiteSpace(filter))
            throw new ArgumentException("VISA 资源过滤表达式不能为空。", nameof(filter));

        return VisaSessionManager.Find(filter.Trim())
            .Where(static name => !string.IsNullOrWhiteSpace(name))
            .Select(static name => name.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(static name => name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    /// <summary>枚举所有在线 GPIB 仪器资源（<c>GPIB?*::INSTR</c>）。</summary>
    public static IReadOnlyList<string> FindGpibResources() => FindResources("GPIB?*::INSTR");

    /// <summary>枚举所有在线 USB-TMC 仪器资源（<c>USB?*::INSTR</c>）。</summary>
    public static IReadOnlyList<string> FindUsbTmcResources() => FindResources("USB?*::INSTR");

    /// <summary>枚举所有在线 VXI-11 / TCPIP 仪器资源（<c>TCPIP?*::INSTR</c>）。</summary>
    public static IReadOnlyList<string> FindVxi11Resources() => FindResources("TCPIP?*::INSTR");

    /// <summary>枚举所有 VISA 串口资源（<c>ASRL?*::INSTR</c>）。</summary>
    public static IReadOnlyList<string> FindSerialResources() => FindResources("ASRL?*::INSTR");

    /// <summary>尝试枚举 VISA 资源；当本机未安装 VISA 运行时或扫描失败时返回 false 并输出异常，不抛出未处理异常。</summary>
    /// <param name="resources">成功时返回已发现的资源列表；失败时为空数组。</param>
    /// <param name="error">失败时返回原始异常；成功时为 null。</param>
    /// <param name="filter">VISA 搜索表达式，默认 <c>?*INSTR</c>。</param>
    public static bool TryFindResources(
        out IReadOnlyList<string> resources,
        out Exception? error,
        string filter = "?*INSTR")
    {
        if (string.IsNullOrWhiteSpace(filter))
        {
            resources = Array.Empty<string>();
            error = new ArgumentException("VISA 资源过滤表达式不能为空。", nameof(filter));
            return false;
        }

        if (!VisaSessionManager.IsAnyVisaRuntimeAvailable())
        {
            resources = Array.Empty<string>();
            error = VisaSessionManager.CreateMissingRuntimeException();
            return false;
        }

        try
        {
            resources = FindResources(filter);
            error = null;
            return true;
        }
        catch (Exception ex)
        {
            resources = Array.Empty<string>();
            error = ex;
            return false;
        }
    }
}
