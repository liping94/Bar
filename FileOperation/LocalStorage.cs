using System;
using System.Collections.Concurrent;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace FileOperation;

public class LocalStorage
{
    /// <summary>
    /// 保存路径为%localappdata%下的Pss/Storage下 这里用户有读写权限并且不会跟随项目改变以及不会被误删除
    /// </summary>
    private static readonly string BasePath =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Pss", "Storage");

    private static readonly Lazy<LocalStorage> Lazy = new(() =>
    {
        if (!Directory.Exists(BasePath))
            Directory.CreateDirectory(BasePath);
        return new LocalStorage();
    });

    /// <summary>
    /// 共享实例。
    /// </summary>
    public static LocalStorage Instance => Lazy.Value;

    private readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = new();

    /// <summary>
    /// Newtonsoft.Json 序列化配置
    /// </summary>
    private readonly JsonSerializerSettings _jsonSettings = BarChip.Common.Serialization.ConfigurationJson.CreateSettings();

    /// <summary>
    /// 获取文件读写锁。
    /// </summary>
    /// <param name="name">名称。</param>
    /// <returns>目标文件对应的互斥锁。</returns>
    private SemaphoreSlim GetLock(string name)
    {
        var fullPath = Path.Combine(BasePath, name);
        return _locks.GetOrAdd(fullPath, _ => new SemaphoreSlim(1, 1));
    }

    /// <summary>
    /// 获取文件完整路径。
    /// </summary>
    /// <param name="key">用于查找或绑定的键。</param>
    /// <param name="path">属性访问路径。</param>
    /// <returns>文件完整路径。</returns>
    private string GetFullPath(string key,string? path) => Path.Combine(BasePath, $"{(string.IsNullOrEmpty(path)?key :$"{path}/{key}")}");

   /// <summary>
   /// 将信息写入本地文件
   /// </summary>
   /// <param name="key">文件名</param>
   /// <param name="data">写入数据</param>
   /// <param name="relativePath">相对路径</param>
   /// <param name="cts">令牌</param>
   /// <returns>将信息写入本地文件是否成功。</returns>
   /// <typeparam name="T">待写入对象类型</typeparam>
   public async Task<bool> WriteAsync<T>(string key, T data, string? relativePath = "", CancellationToken? cts = null)
    {
        var path = GetFullPath(key,relativePath);
        var token = cts ?? CancellationToken.None;
        // 在等待文件锁前固定内容，避免排队期间继续修改传入对象。
        var json = JsonConvert.SerializeObject(data, _jsonSettings);
        var slim = GetLock(path);
        await slim.WaitAsync(token);
        var tempPath = $"{path}.tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            {
                // 开启 useAsync: true，即使上层调用同步方法，底层缓冲和磁盘写入依然是异步友好的
                using var stream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None,
                    4096, useAsync: true);
                using var writer = new StreamWriter(stream);
                await writer.WriteAsync(json.AsMemory(), token);

                // 【关键】：异步将缓冲区内容真正刷入磁盘
                await writer.FlushAsync();
            }

            File.Move(tempPath, path, overwrite: true);
            return true;
        }
        catch (Exception e)
        {
            if (File.Exists(tempPath))
                File.Delete(tempPath);

            if (e is OperationCanceledException) throw;
            throw new IOException($"写入配置失败：{path}。原文件已保留。", e);
        }
        finally
        {
            slim.Release();
        }
    }

   /// <summary>
   /// 读取本地文件内容
   /// </summary>
   /// <param name="key">文件名</param>
   /// <param name="func">默认值工厂</param>
   /// <param name="relativePath">相对路径</param>
   /// <param name="token">令牌</param>
   /// <returns>异步返回匹配的目标对象；不存在时为 null。</returns>
   /// <typeparam name="T">文本内容转换数据类型</typeparam>
   public async Task<T?> GetAsync<T>(string key, Func<T?>? func = null,string? relativePath = "", CancellationToken? token = null)
    {
        var ct = token ?? CancellationToken.None;
        var path = GetFullPath(key, relativePath);
        var slim = GetLock(path);
        var isLoaded = false;
        T? result = default;

        await slim.WaitAsync(ct);
        try
        {
            if (File.Exists(path))
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096,
                    useAsync: true);
                if (stream.Length > 0)
                {
                    try
                    {
                        using var reader = new StreamReader(stream);
                        using var jsonReader = new JsonTextReader(reader);
                        var serializer = JsonSerializer.Create(_jsonSettings);

                        // 反序列化
                        result = serializer.Deserialize<T>(jsonReader);
                        if (result is null) throw new JsonSerializationException("配置根对象不能为空。");
                        isLoaded = true;
                    }
                    catch (JsonException ex)
                    {
                        throw new InvalidDataException($"配置格式无效：{path}。原文件已保留。", ex);
                    }
                    catch (Exception ex)
                    {
                        throw new IOException($"读取配置失败：{path}", ex);
                    }
                }
                else throw new InvalidDataException($"配置文件为空：{path}。原文件已保留。");
            }
        }
        finally
        {
            slim.Release();
        }

        if (isLoaded && result is not null)
            return result;

        return func != null ? func() : default;
    }
}
