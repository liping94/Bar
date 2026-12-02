using AutoMapper;
using BarChip.View.Services.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Prism.Ioc;
using Serilog;
using System.IO;
using BarChip.View.Profiles;

namespace BarChip.View.Extensions;

public static class ContainerRegistryExtension
{
   extension(IContainerRegistry registry)
   {
      /// <summary>
      /// 添加日志功能
      /// </summary>
      public void AddLogger()
      {
         // 写入和查询都使用 log.json 中的 File 配置，按名称查找输出目标。
         var configuration = new ConfigurationBuilder().SetBasePath(System.AppContext.BaseDirectory)
            .AddJsonFile("log.json", false, true).Build();
         var logFiles = configuration.GetSection("Serilog:WriteTo").GetChildren()
            .Where(sink => string.Equals(sink["Name"], "File", StringComparison.OrdinalIgnoreCase))
            .Select(sink => sink.GetSection("Args"))
            .Where(args => !string.IsNullOrWhiteSpace(args["path"]))
            .Select(args => (
               Path.GetFullPath(Environment.ExpandEnvironmentVariables(args["path"]!)),
               Enum.Parse<RollingInterval>(Environment.ExpandEnvironmentVariables(
                  args["rollingInterval"] ?? nameof(RollingInterval.Infinite)), ignoreCase: true)));
         registry.RegisterInstance(new LogFileReader(logFiles));
         Log.Logger = new LoggerConfiguration().ReadFrom.Configuration(configuration).CreateLogger();
         //创建ILoggerFactory 并接入Serilog
         var loggerFactory = new LoggerFactory().AddSerilog();
         //注入Logger
         registry.RegisterInstance(loggerFactory);
      }

      /// <summary>
      /// 注入AutoMapper
      /// </summary>
      public void AddAutoMapper()
      {
         //创建AutoMapperConfiguration
         var config = new MapperConfiguration(cfg =>
         {
            cfg.AddProfile<MappingProfile>();
         }, NullLoggerFactory.Instance);
         //检查配置是否有效
         // config.AssertConfigurationIsValid();
         var mapper = config.CreateMapper();
         registry.RegisterSingleton<IMapper>(_ => mapper);
      }
     
   }
}