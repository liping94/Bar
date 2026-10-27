# BarChip.Flow.Tests

业务流程的控制台回归项目，使用 `dotnet run --project BarChip.Flow.Tests` 执行；任一断言失败返回非零退出码。

覆盖 Action 元数据发现、重复键、参数转换、图结构校验、开始结束处理、脚本替代执行、运行快照、取消、曲线身份及共用 X 多通道数据。文档动作示例也参与编译或运行验证。

测试入口在 `Program.cs`，使用测试动作和隔离数据验证行为。界面交互由 `BarChip.View.Tests` 覆盖，真实驱动与设备采集不由此项目验收。

业务模块见 [BarChip.Flow](../BarChip.Flow/README.md)，实现链路见 [综合说明](../PROJECT_GUIDE.md)。
