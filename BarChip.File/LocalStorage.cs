using System.Collections.Concurrent;
using System.IO;
using System.Reflection;
using Newtonsoft.Json;

namespace FileModule;

public class LocalStorage
{
    /// <summary>
    /// 保存路径为%localappdata%下的Pss/Storage下 这里用户有读写权限并且不会跟随项目改变以及不会被误删除
    /// </summary>
    private static readonly string BasePath =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Pss", "Storage");

    private static readonly Lazy<LocalStorage> Lazy = new(() =>
    {
        if (!Directory.Exists(BasePath))
            Directory.CreateDirectory(BasePath);
        return new LocalStorage();
    });

    public static LocalStorage Instance => Lazy.Value;

    private readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = new();

    /// <summary>
    /// Newtonsoft.Json 序列化配置
    /// </summary>
    private readonly JsonSerializerSettings _jsonSettings = new()
    {
        Formatting = Formatting.Indented, // 格式化输出

        // 【优势1】：Newtonsoft.Json 默认就不会将中文转义为 \uXXXX，天然支持中文，无需额外配置 Encoder。
        // 【注意】：Newtonsoft.Json 默认是【区分大小写】的。如果你的 JSON 数据属性名大小写不一致，
        // 需要额外配置 ContractResolver。通常自己序列化的数据保持一致即可。
        //这一行必须加上，解决列表中基类和派生类序列化与反序列化的问题，比如我的List<基类> =[派生类1，派生类2]，如果不加则全部会序列化成基类，丢失派生类数据
        TypeNameHandling = TypeNameHandling.Auto 
    };

    private SemaphoreSlim GetLock(string name)
    {
        var fullPath = Path.Combine(BasePath, name);
        return _locks.GetOrAdd(fullPath, _ => new SemaphoreSlim(1, 1));
    }

    private string GetFullPath(string key) => Path.Combine(BasePath, key);

    /// <summary>
    /// 将信息写入本地文件
    /// </summary>
    /// <param name="key">文件名</param>
    /// <param name="data">写入数据</param>
    /// <param name="cts">令牌</param>
    /// <typeparam name="T">待写入对象类型</typeparam>
    /// <returns></returns>
    public async Task<bool> WriteAsync<T>(string key, T data, CancellationToken? cts = null)
    {
        var path = GetFullPath(key);
        var token = cts ?? CancellationToken.None;
        var slim = GetLock(path);
        await slim.WaitAsync(token);
        var tempPath = $"{path}.tmp";
        try
        {
            {
                // 开启 useAsync: true，即使上层调用同步方法，底层缓冲和磁盘写入依然是异步友好的
                await using var stream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None,
                    4096, useAsync: true);
                await using var writer = new StreamWriter(stream);
                await using var jsonWriter = new JsonTextWriter(writer);

                var serializer = JsonSerializer.Create(_jsonSettings);

                // 【修正】：使用同步的 Serialize 方法。
                // 优势：Newtonsoft 会自动探测 data 及其内部 List<基类> 的真实运行时类型，完美保留派生类属性。
                serializer.Serialize(jsonWriter, data);

                // 【关键】：异步将缓冲区内容真正刷入磁盘
                await writer.FlushAsync();
            }

            File.Move(tempPath, path, true);
            return true;
        }
        catch (Exception e)
        {
            if (File.Exists(tempPath))
                File.Delete(tempPath);

            if (e is OperationCanceledException)
            {
                // 取消操作
            }

            return false;
        }
        finally
        {
            slim.Release();
        }
    }

    /// <summary>
    /// 读取本地文件内容
    /// </summary>
    /// <typeparam name="T">文本内容转换数据类型</typeparam>
    /// <param name="key">文件名</param>
    /// <param name="func">默认值工厂</param>
    /// <param name="token">令牌</param>
    /// <returns></returns>
    public async Task<T?> GetAsync<T>(string key, Func<T?>? func = null, CancellationToken? token = null)
    {
        var ct = token ?? CancellationToken.None;
        var path = GetFullPath(key);
        var slim = GetLock(path);
        var isLoaded = false;
        T? result = default;

        await slim.WaitAsync(ct);
        try
        {
            if (File.Exists(path))
            {
                await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096,
                    useAsync: true);
                if (stream.Length > 0)
                {
                    try
                    {
                        using var reader = new StreamReader(stream);
                        await using var jsonReader = new JsonTextReader(reader);
                        var serializer = JsonSerializer.Create(_jsonSettings);

                        // 反序列化
                        result = serializer.Deserialize<T>(jsonReader);
                        isLoaded = true;
                    }
                    catch (JsonException)
                    {
                        isLoaded = false;
                    }
                    catch (Exception)
                    {
                        isLoaded = false;
                    }
                }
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

#region System.Text.Json

// using System.Collections.Concurrent;
// using System.IO;
// using System.Reflection;
// using System.Text.Json;
//
//
// namespace FileModule;
//
// public class LocalStorage
// {
//    private static readonly string BasePath =
//       Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().FullName)!, "Storage");
//    private static readonly Lazy<LocalStorage> Lazy = new(() =>
//    {
//       if (!Directory.Exists(BasePath))
//          Directory.CreateDirectory(BasePath);
//       return new LocalStorage();
//    });
//    public static LocalStorage Instance => Lazy.Value;
//
//    private readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = new();
//
//    /// <summary>
//    /// 序列化选项
//    /// </summary>
//    private readonly JsonSerializerOptions _jsonOptions = new()
//    {
//       WriteIndented = true,//格式化输出
//       PropertyNameCaseInsensitive = true,//忽略大小写
//       Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping //允许中文不被编码
//    };
//
//    private SemaphoreSlim GetLock(string name)
//    {
//       var fullPath = Path.Combine(BasePath, name);
//       return _locks.GetOrAdd(fullPath, _ => new SemaphoreSlim(1, 1));
//    }
//
//    private string GetFullPath(string key) => Path.Combine(BasePath, key);
//
//    /// <summary>
//    /// 内容写入本地文件
//    /// </summary>
//    /// <typeparam name="T">待写入的数据类型</typeparam>
//    /// <param name="key">文件名</param>
//    /// <param name="data">写入的数据</param>
//    /// <param name="cts">令牌</param>
//    /// <returns></returns>
//    public async Task<bool> WriteAsync<T>(string key, T data, CancellationToken? cts = null)
//    {
//       var path = GetFullPath(key);
//       cts ??= CancellationToken.None;
//       var slim = GetLock(path);
//       await slim.WaitAsync(cts.Value);
//       var tempPath = $"{path}.tmp";
//       try
//       {
//          //作用域的作用是，在执行Move之前释放stream对象
//          {
//             await using var stream =
//                new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 4096, useAsync: true);
//             var runtimeType = data.GetType();
//             await JsonSerializer.SerializeAsync(stream, data, runtimeType, _jsonOptions, cts.Value);
//             //确保缓冲区内容刷入磁盘
//             await stream.FlushAsync(cts.Value);
//          }
//          //使用临时文件替换正式文件
//          File.Move(tempPath, path, true);
//          return true;
//       }
//       catch (Exception e)
//       {
//          if (File.Exists(tempPath))
//             File.Delete(tempPath);
//          if (e is OperationCanceledException)
//          {
//             //取消操作
//          }
//          return false;
//       }
//       finally
//       {
//          slim.Release();
//       }
//    }
//
//    /// <summary>
//    /// 读取本地文件内容
//    /// </summary>
//    /// <typeparam name="T">文本内容转换数据类型</typeparam>
//    /// <param name="key">文件名</param>
//    /// <param name="func">默认值</param>
//    /// <param name="token">令牌</param>
//    /// <returns></returns>
//    public async Task<T?> GetAsync<T>(string key, Func<T?>? func = null,CancellationToken? token = null)
//    {
//       token ??= CancellationToken.None;
//       var path = GetFullPath(key);
//       var slim = GetLock(path);
//       var isLoaded = false;
//       T? result = default;
//       await slim.WaitAsync(token.Value);
//       try
//       {
//          if (File.Exists(path))
//          {
//             await using var stream = new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,4096,useAsync:true);
//             if (stream.Length > 0)
//             {
//                try
//                {
//                   result = await JsonSerializer.DeserializeAsync<T>(stream, _jsonOptions, token.Value);
//                   isLoaded = true;
//                }
//                catch (JsonException)
//                {
//                   isLoaded = false;
//                }
//                catch (Exception)
//                {
//                   isLoaded = false;
//                }
//             }
//          }
//       }
//       finally
//       {
//          slim.Release();
//       }
//
//       if (isLoaded && result is not null)
//          return result;
//       return func != null ? func() : default;
//    }
// }

#endregion