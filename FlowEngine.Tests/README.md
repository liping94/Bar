# FlowEngine.Tests

通用流程引擎的控制台回归项目。运行 `dotnet run --project FlowEngine.Tests`，断言失败返回非零退出码。

验证工位与动作顺序、运行数据隔离、配置上下文、日志、失败传播以及暂停、恢复和协作取消。执行控制验证使用测试动作，不需要 WPF 或现场设备。

引擎契约及示例见 [FlowEngine](../FlowEngine/README.md)，详细场景见 [多线程与流程控制测试案例](../FlowEngine/多线程与流程控制测试案例.md)。
