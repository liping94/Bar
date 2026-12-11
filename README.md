# BarChip / PSS BAR

面向 Bar 芯片自动化测试的 Windows WPF 桌面软件，包含测试计划、工位条件、可视化流程与 C# 脚本、硬件设备租约、实时曲线、合格与分档判定、生产追溯及 CSV 报告导出。

## 文档入口

- **唯一完整开发与类库编程手册**：[BarChip开发手册.md](BarChip开发手册.md)（架构地图、WPF 开发、Action/脚本与 `FlowEngine`、硬件租约/开关/`TcpCommunication`、**`Instrument` 源表与万用表 9 大案例**、**`Spectrometer` 光谱仪 8 大案例**、实时曲线、`[DataField]`/`MeasurementRegistry`/`FileOperation.Csv`/路径模板，以及 `BarChip.Data` 四数据库完整读写指南）
- **编码与协作规范**：[AGENTS.md](AGENTS.md)

## 技术栈与构建

- **环境**：.NET SDK 9.0.317（编译期，支持 VS 2022），目标运行时 `.NET 6 Windows Desktop Runtime (x64)`，包含 `net6.0-windows`、`net6.0` 与 `netstandard2.0` 共 19 个项目。
- **核心框架**：WPF、Prism/DryIoc、CommunityToolkit.Mvvm、HandyControl、ScottPlot.WPF、Nodify、WebView2 + Monaco、Roslyn Scripting、SqlSugar、LiteDB、Serilog、NI VISA。

```powershell
dotnet restore .\BarChip.sln
dotnet build .\BarChip.sln --no-restore
dotnet run --project .\BarChip.App\BarChip.App.csproj --no-build
```
