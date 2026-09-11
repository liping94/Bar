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

    [DllImport("kernel32", CharSet = CharSet.Unicode)]
    private static extern long WritePrivateProfileString(string section, string key, string value, string filePath);

    [DllImport("kernel32", CharSet = CharSet.Unicode)]
    private static extern int GetPrivateProfileString(string section, string key, string defaultValue, StringBuilder retVal, int size, string filePath);

    // 私有构造
    private IniFile(string path)
    {
        _path = path;
        if (!File.Exists(_path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, "", Encoding.Unicode);
        }
    }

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