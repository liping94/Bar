using System.Reflection;
using System.Runtime.InteropServices;
using Ivi.Visa;

namespace BarChip.Hardware.Visa;

/// <summary>统一路由 VISA 会话打开与资源枚举：优先使用厂商中立的 IVI GlobalResourceManager，不可用时回退至 NI-VISA ResourceManager。</summary>
internal static class VisaSessionManager
{
    private const string IviConflictManagerLibrary = "visaConfMgr.dll";
    private static string NiVisaLibrary => Environment.Is64BitProcess ? "nivisa64.dll" : "visa32.dll";

    /// <summary>检测 IVI GlobalResourceManager 所需的本机冲突管理器库是否可加载。未安装 IVI Shared Components 时提前跳过，避免 ConflictManager 构造失败后在 GC 终结器线程再次 P/Invoke 触发未处理异常。</summary>
    internal static bool IsIviGlobalResourceManagerAvailable()
        => CanLoadNativeLibrary(IviConflictManagerLibrary, typeof(GlobalResourceManager).Assembly);

    /// <summary>检测本机 NI-VISA 原生运行时是否可加载。</summary>
    internal static bool IsNiVisaAvailable()
        => CanLoadNativeLibrary(NiVisaLibrary, typeof(NationalInstruments.Visa.ResourceManager).Assembly);

    /// <summary>检测当前进程是否存在任一可用的本机 VISA 运行时。</summary>
    internal static bool IsAnyVisaRuntimeAvailable()
        => IsIviGlobalResourceManagerAvailable() || IsNiVisaAvailable();

    /// <summary>构造缺少本机 VISA 运行时的统一异常。</summary>
    internal static DllNotFoundException CreateMissingRuntimeException()
        => new($"未检测到本机 VISA 运行时（无法加载 {IviConflictManagerLibrary} 或 {NiVisaLibrary}）。请安装 IVI Shared Components 或 NI-VISA。");

    public static IVisaSession Open(string resourceName, int connectTimeoutMs)
    {
        if (IsIviGlobalResourceManagerAvailable())
        {
            try
            {
                return GlobalResourceManager.Open(resourceName, AccessModes.None, connectTimeoutMs);
            }
            catch (Exception error) when (ShouldFallbackToVendorManager(error) && IsNiVisaAvailable())
            {
                return OpenWithNiVisa(resourceName, connectTimeoutMs);
            }
        }

        if (IsNiVisaAvailable())
            return OpenWithNiVisa(resourceName, connectTimeoutMs);

        throw CreateMissingRuntimeException();
    }

    public static IEnumerable<string> Find(string filter)
    {
        if (IsIviGlobalResourceManagerAvailable())
        {
            try
            {
                return GlobalResourceManager.Find(filter);
            }
            catch (NativeVisaException error) when (error.ErrorCode == NativeErrorCode.ResourceNotFound)
            {
                return Array.Empty<string>();
            }
            catch (Exception error) when (ShouldFallbackToVendorManager(error) && IsNiVisaAvailable())
            {
                return FindWithNiVisa(filter);
            }
        }

        if (IsNiVisaAvailable())
            return FindWithNiVisa(filter);

        throw CreateMissingRuntimeException();
    }

    private static IVisaSession OpenWithNiVisa(string resourceName, int connectTimeoutMs)
    {
        using var niManager = new NationalInstruments.Visa.ResourceManager();
        return niManager.Open(resourceName, AccessModes.None, connectTimeoutMs);
    }

    private static IEnumerable<string> FindWithNiVisa(string filter)
    {
        using var niManager = new NationalInstruments.Visa.ResourceManager();
        try
        {
            return niManager.Find(filter);
        }
        catch (NativeVisaException niError) when (niError.ErrorCode == NativeErrorCode.ResourceNotFound)
        {
            return Array.Empty<string>();
        }
    }

    private static bool CanLoadNativeLibrary(string libraryName, Assembly assembly)
    {
        if (!NativeLibrary.TryLoad(libraryName, assembly, searchPath: null, out var handle))
            return false;

        NativeLibrary.Free(handle);
        return true;
    }

    private static bool ShouldFallbackToVendorManager(Exception error)
        => error is TypeInitializationException or FileNotFoundException or DllNotFoundException
            || error is VisaException and not NativeVisaException and not IOTimeoutException;
}
