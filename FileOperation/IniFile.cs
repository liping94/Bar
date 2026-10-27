using System;
using System.Collections.Concurrent;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Windows.Win32;

namespace FileOperation;

public class IniFile
{
    // 使用线程字典存储不同路径的实例，确保同一文件全局唯一
    private static readonly ConcurrentDictionary<string, IniFile> Instances = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 获取 IniFile 实例（根据路径自动实现单例）
    /// </summary>
    /// <param name="path">属性访问路径。</param>
    /// <returns>指定 INI 文件的访问实例。</returns>
    public static IniFile GetInstance(string path)
    {
        if (string.IsNullOrEmpty(path))
            throw new ArgumentException("路径不能为空", nameof(path));
        var absolute = !Path.IsPathRooted(path) ? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, path) : path;
        var fullPath = Path.GetFullPath(absolute);
        return Instances.GetOrAdd(fullPath, p => new IniFile(p));
    }

    private readonly string _path;
    private readonly ReaderWriterLockSlim _lock = new();

    /// <summary>
    /// 调用 Windows API 写入 INI 配置项。
    /// </summary>
    /// <param name="section">INI 配置节名称。</param>
    /// <param name="key">用于查找或绑定的键。</param>
    /// <param name="value">待处理的值。</param>
    /// <param name="filePath">文件完整路径。</param>
    /// <returns>Windows API 返回的写入状态。</returns>
    [DllImport("kernel32", CharSet = CharSet.Unicode)]
    private static extern long WritePrivateProfileString(string section, string key, string value, string filePath);

    /// <summary>
    /// 调用 Windows API 读取 INI 配置项。
    /// </summary>
    /// <param name="section">INI 配置节名称。</param>
    /// <param name="key">用于查找或绑定的键。</param>
    /// <param name="defaultValue">缺省值。</param>
    /// <param name="retVal">接收读取内容的缓冲区。</param>
    /// <param name="size">缓冲区或绘制区域的尺寸。</param>
    /// <param name="filePath">文件完整路径。</param>
    /// <returns>实际写入缓冲区的字符数。</returns>
    [DllImport("kernel32", CharSet = CharSet.Unicode)]
    private static extern int GetPrivateProfileString(string section, string key, string defaultValue, StringBuilder retVal, int size, string filePath);

    // 私有构造
    /// <summary>
    /// 初始化 IniFile 实例。
    /// </summary>
    /// <param name="path">属性访问路径。</param>
    private IniFile(string path)
    {
        _path = path;
        if (!File.Exists(_path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, "", Encoding.Unicode);
        }
    }

    /// <summary>
    /// 向指定目标写入数据。
    /// </summary>
    /// <param name="section">INI 配置节名称。</param>
    /// <param name="key">用于查找或绑定的键。</param>
    /// <param name="value">待处理的值。</param>
    public void Write<T>(string section, string key, T value)
    {
        _lock.EnterWriteLock();
        try
        {
            Win32Api.WritePrivateProfileString(section, key, value?.ToString(), _path);
            //WritePrivateProfileString(section, key, value?.ToString()!, _path);
            // 刷新缓冲区
            //WritePrivateProfileString(null, null, null, _path);
            Win32Api.WritePrivateProfileString(null, null, null, _path);
        }
        finally
        {
            _lock.ExitWriteLock();
        }
    }

    /// <summary>
    /// 读取指定来源的数据。
    /// </summary>
    /// <param name="section">INI 配置节名称。</param>
    /// <param name="key">用于查找或绑定的键。</param>
    /// <param name="defaultValue">缺省值。</param>
    /// <returns>读取到的设备响应文本。</returns>
    public T? Read<T>(string section, string key, T? defaultValue = default)
    {
        _lock.EnterReadLock();
        try
        {
            //var sb = new StringBuilder(1024);
            Span<char> data = new Span<char>();
            //GetPrivateProfileString(section, key, "", sb, 1024, _path);
            Win32Api.GetPrivateProfileString(section, key, "", data, _path);

            if (data.IsEmpty) return defaultValue;

            var converter = TypeDescriptor.GetConverter(typeof(T));
            return (T)converter.ConvertFromString(data.ToString())!;
        }
        catch
        {
            return defaultValue;
        }
        finally
        {
            _lock.ExitReadLock();
        }
    }
}