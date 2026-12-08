# 02 配置模型与 WPF 开发

[返回手册目录](../BarChip开发编程手册.md)

Action、ViewModel 和后台任务分别从哪里读取这些配置，见 [各层参数及快照](06-启动顺序与参数读取.md#参数从哪一层取)。

## 测试计划、草稿与工位快照

`TestModelStore` 从计划文件名生成列表，按需读取计划、复制和启用。启用成功后写入 `.active`。计划名称参与文件定位，型号编码属于计划元数据。工位由 GUID 定位。复制计划会重建工位 GUID，重映射曲线、CSV 和工位信号引用，测量点 GUID 保留。使用当前单文件结构创建新计划。

`TestPlanFile` 在文件锁内读取、更新指定片段，再通过临时文件替换。计划文档包含条件树、工位曲线和 CSV 模板。不同页面维护自己的草稿及保存基线，`IModelDraft` 提供变更检测与保存入口，`IModelDraftCheckpoint` 可在计划切换失败时恢复草稿。统一保存依次保存模块，各模块独立提交。详见 [计划配置说明](../../BarChip.View/测试型号配置说明.md)、[TestModelStore](../../BarChip.View/Store/TestModelStore.cs)、[TestPlanFile](../../BarChip.View/Store/TestPlanFile.cs)、[AppContext](../../BarChip.View/Store/AppContext.cs)。

运行前由宿主捕获一次计划快照，供本次任务读取。

1. View 捕获 `ProcessCondition`、工位及其他本次运行所需的配置，随后把计划和机台设置通过公共上下文交给执行器。工位完整快照可用 `IStationRuntimeSettings`、`IStationHardwareBindings` 或 `IOperationStationSettings` 读取。
2. `PrepareStation` 在宿主的工位快照上准备按 `Index` 排序的测点、点计划和生产判定规则。`OperationRunData.Settings` 指向同一份测试配置，设备租约也使用这个工位的绑定。每根 Bar 各自保存结果和曲线缓冲。

快照由统一 JSON 契约创建。`ConfigurationJson` 管理允许恢复的类型，`StationTestSettings.ValidateConditions()`（通过 `IConditionValidatable` 统一收集各条件校验结果）和 `StationTestSettings.Validate()` 校验有限数、枚举、配置类别、条件点身份和各专题条件约束，保存与运行准备共用同一套规则。测点改名或重排保留 `PointId`，删除后重建会形成新身份。详情见 [ConfigurationJson](../../BarChip.Common/Serialization/ConfigurationJson.cs)、[ConditionValidation](../../BarChip.Common/Models/Conditions/ConditionValidation.cs)、[StationTestSettings](../../BarChip.Common/Models/StationTestSettings.cs)、[PointSourceCatalogue](../../BarChip.Common/Models/PointSourceCatalogue.cs)。

## 参数归属和编辑入口

| 参数 | 归属和编辑 | 关键实现 |
| --- | --- | --- |
| 公共测试参数 | 每份计划的尺寸、纠偏、首颗定位、NG 打点、合格电压与 LIV 恒流检查 | [CommonTestSettings](../../BarChip.Common/Models/CommonTestSettings.cs)、[公共参数 VM](../../BarChip.View/ViewModels/CommonTestSettingsViewModel.cs) |
| 料盒与 Bar | 计划的料盒规格、槽位排布、单 Bar Chip 数和生产模式设置 | [OperationCondition](../../BarChip.View/Conditions/OperationCondition.cs)、[料盒操作](../../BarChip.View/ViewModels/OperationViewModel.Magazine.cs)、[生产设置](../../BarChip.View/ViewModels/OperationSettingsViewModel.cs) |
| 机台测试设置 | 整台机台共用的结束模式、连续负例阈值、料盒报警、字符识别、Chip 视觉及 50/60 Hz | [MachineTestSettings](../../BarChip.Common/Models/MachineTestSettings.cs)、[机台 Store](../../BarChip.View/Store/MachineTestSettingsStore.cs) |
| 数据存储 | 机台报告本地目录及可选服务器目录 | [DataStorageViewModel](../../BarChip.View/ViewModels/DataStorageViewModel.cs)、[数据存储 Store](../../BarChip.View/Store/DataStorageSettingsStore.cs) |
| 工位基础信息 | 启用、次序、显示名、前缀、流程和设备绑定。测试设置页与工位页用同一 GUID 导航 | [StationCondition](../../BarChip.View/Conditions/StationCondition.cs)、[工位编辑](../../BarChip.View/ViewModels/StationConfigurationViewModel.Editing.cs) |
| 流程节点参数 | 一个节点的一份文本值。保存后由流程构建器按属性元数据转换 | [FlowParameterViewModel](../../BarChip.View/ViewModels/Flow/FlowParameterViewModel.cs)、[FlowNode](../../BarChip.Flow/Configuration/FlowConfiguration.cs) |

设置项落在所属模型后，Action 必须通过相应接口使用该值，才能对采集、识别或结束条件产生影响。识别、视觉和运动逻辑需要相应的动作与设备实现。

## 工位条件逐项定位

| 条件 | 编辑与模型 | 内容及连接点 |
| --- | --- | --- |
| LIV | [TestConditionViewModel](../../BarChip.View/ViewModels/TestConditionViewModel.cs)、[LivCondition](../../BarChip.Common/Models/Conditions/LivCondition.cs) | 按页签保存多组扫描条件。每组含起止与步长、连续或脉冲时序、采样延迟与积分时间、四类量程、EA／SOA 偏置和计量点。 |
| LIV 计量点 | [MeteringConditionViewModel](../../BarChip.View/ViewModels/MeteringConditionViewModel.cs)、[计量点工作台](../../BarChip.View/计量点工作台说明.md) | Ith、Rs、Io、Vf、SE、前背光 Kink、前背光功率、RsTd、前背光比和 WPE。按 `liv.Metering.Find(DataType)` 查找当前组的类别，点位模型提供扫描条件、计算规则及线性补偿。 |
| 光谱 | [SpectralConditionViewModel](../../BarChip.View/ViewModels/SpectralConditionViewModel.cs)、[SpectralCondition](../../BarChip.Common/Models/Conditions/SpectralCondition.cs)、[SpectralPointCondition](../../BarChip.Common/Models/Conditions/SpectralPointCondition.cs) | 工位保存测试模式、DFB/FP 分析、中心波长、跨度、衰减、Mask、加电时序和采样。每个光谱测试点保存分辨率和灵敏度及各自的启用状态。波长差规则引用两个稳定点，光谱 Overlap 配置另可选定扫描号。 |
| 发散角 | [DivergenceConditionViewModel](../../BarChip.View/ViewModels/DivergenceConditionViewModel.cs)、[DivergenceCondition](../../BarChip.Common/Models/Conditions/DivergenceCondition.cs) | 起止角、峰值比例、平滑点数、脉冲或连续、Ith 偏置、LD、EA、SOA 状态及前光量程。 |
| EA | [EaConditionViewModel](../../BarChip.View/ViewModels/EaConditionViewModel.cs)、[EaCondition](../../BarChip.Common/Models/Conditions/EaCondition.cs) | 按页签保存多组电压扫描条件。每组含脉冲或连续、采样与积分、LD 电流、SOA 偏置、EA 测量点及点间引用。 |
| SOA | [SoaConditionViewModel](../../BarChip.View/ViewModels/SoaConditionViewModel.cs)、[SOA 条件说明](../../BarChip.View/SOA测试条件说明.md) | 按页签保存多组电流扫描条件。每组含量程、连续或脉冲、EA 偏置、线性、Kink、电阻及按电流取值的定点。 |
| IRVR | [IrVrConditionViewModel](../../BarChip.View/ViewModels/IrVrConditionViewModel.cs)、[IRVR 条件说明](../../BarChip.View/IRVR测试条件说明.md) | Ir 和 Vr 分别维护扫描启用、起止、步长、时间、量程及按类型排列的定点。 |
| 温度 | [TemperatureViewModel](../../BarChip.View/ViewModels/TemperatureViewModel.cs)、[TemperatureCondition](../../BarChip.Common/Models/Conditions/TemperatureCondition.cs) | 温控/非温控、目标温度、上偏差和下偏差用于预检。图表显示样式单独保存在 View 的工位设置。 |
| 系统校准 | [CalibrationViewModel](../../BarChip.View/ViewModels/CalibrationViewModel.cs)、[校准说明](../../BarChip.View/系统校准页面说明.md) | 光功率校准、温度偏移及温控器现场交互。 |
| 合格与分档 | [QualificationService](../../BarChip.View/Services/Evaluation/QualificationService.cs)、[ClassificationService](../../BarChip.View/Services/Evaluation/ClassificationService.cs) | 工位指标、测量点和范围构建运行计划。指标来自公共结果元数据，界面规则与算法分离。 |
| 曲线 | [CurvilinearViewModel](../../BarChip.View/ViewModels/CurvilinearViewModel.cs)、[新增图表类型](../../BarChip.View/新增图表类型接入说明.md) | 以工位为单位维护曲线类型、Action 对应、轴、颜色、通道、对比和光谱 Overlap，运行时展开实例。 |

## 教程 给现有条件增加一个可编辑字段

以给当前计划增加「采集后等待」为例。它对当前计划的所有工位可见，单位为毫秒，默认值为 0。代码分别加入模型、界面和消费该字段的 Action。

1. 在 [CommonTestSettings](../../BarChip.Common/Models/CommonTestSettings.cs) 声明属性，沿用变更通知与序列化。在同一类的 `GetValidationErrors()` 加入下面的规则，现有保存入口会消费它。

   ```csharp
   /// <summary>采集完成后等待稳定的时间，单位为 ms。</summary>
   public int PostSampleDelayMs { get; set => SetProperty(ref field, value); }
   ```

   ```csharp
   if (PostSampleDelayMs < 0)
       yield return (nameof(PostSampleDelayMs), "CommonTestNonnegativeValue");
   ```

2. 在 [CommonTestSettingsView](../../BarChip.View/Views/CommonTestSettingsView.xaml) 对应卡片的 `StackPanel` 内加入这一行。把 `CommonTestPostSampleDelay` 添加到中英文语言资源，显示「采集后等待 (ms)」或 `Post-sample delay (ms)`。

   ```xml
   <Grid Margin="0,3">
       <Grid.ColumnDefinitions>
           <ColumnDefinition Width="165" />
           <ColumnDefinition Width="*" />
       </Grid.ColumnDefinitions>
       <TextBlock
           Text="{DynamicResource CommonTestPostSampleDelay}"
           Style="{StaticResource CommonParameterLabel}" />
       <StackPanel Grid.Column="1">
           <hc:NumericUpDown
               Style="{StaticResource ParameterNumberInput}"
               Minimum="0"
               DecimalPlaces="0"
               Value="{Binding Parameters.PostSampleDelayMs, Mode=TwoWay, UpdateSourceTrigger=PropertyChanged}" />
           <TextBlock
               Style="{StaticResource CommonParameterError}"
               Text="{Binding [PostSampleDelayMs], Mode=OneWay}" />
       </StackPanel>
   </Grid>
   ```

   `CommonTestSettingsViewModel.Parameters` 已指向当前计划的模型，索引器按字段名从 `GetValidationErrors()` 取得提示。模型变化会触发索引器刷新和计划变更通知，因此该入口可直接复用。

3. 在采集 Action 完成测量、记录结果并离开设备租约之后读取冻结参数。以下代码放在 `ExecuteAsync` 方法体。

   ```csharp
   var settings = context.GetCommonSettings<ITestPlanSettings>().CommonTestSettings;
   var delay = settings.PostSampleDelayMs;
   await context.WaitIfPausedAsync(cancellationToken);
   if (delay > 0)
       await Task.Delay(delay, cancellationToken);
   ```

4. 现有 JSON 契约保存新属性并纳入快照。如果每组 LIV 要配置不同值，将此字段放在 `LivCondition`，从 `TestConditionViewModel.Parameters` 绑定并在 `StationTestSettings.Validate()` 校验。Action 用节点的 `Index` 读取 `run.Settings.GetLivCondition(Index)`。要把工位值加入 CSV，在属性上加 `[DataField]` 并在模板设计器中验证选列。详见 [模板字段说明](../../BarChip.View/模板字段与数据填充说明.md)。
5. 保存并重新加载计划，验证 0 和一个正值，确认编辑器试运行与生产都读到保存值。再验证输入非法值、切换工位、保存后读回和运行时快照隔离。

新增整组条件时，先加 Common 模型（实现 `IConditionValidatable`）并挂载到 `StationTestSettings` 与 `ValidateConditions()` 管线，再接入 ViewModel、显示资源和条件页导航。需要可独立选择的逐点来源时，继续走 [测量集合扩展教程](05-结果图表分档与报告.md#扩展测量结果)。

## 教程 增加一个受权限控制的页面

1. 参考 [CommonTestSettingsView](../../BarChip.View/Views/CommonTestSettingsView.xaml) 和同名 VM。视图使用 `d:DataContext` 指向实际类型，设置 `IsDesignTimeCreatable=False`。ViewModel 持有用于编辑的模型和命令，并通过 Store 或业务服务保存。
2. 在所属 Prism 模块的 `RegisterTypes` 注册导航。如下是注册方法内的片段，类型名对应要创建的文件。

   ```csharp
   containerRegistry.RegisterForNavigation<SampleSettingsView, SampleSettingsViewModel>();
   ```

3. 若是条件子页，在所属目录项或 [ApplicationPermissions](../../BarChip.PermissionControl/ApplicationPermissions.cs) 的条件规格中登记。主页面才在 [menus.json](../../BarChip.View/Settings/menus.json) 增加导航项，使用相同 `code` 和已注册的 `viewName`。通过 `PermissionSession.Current` 检查页面级、命令级权限，调用区域导航时沿用当前项目的 `RegionConstant`。工位页面通过 `StationNavigation.For(stationId)` 携带身份。
4. 在 [zh-CN.xaml](../../BarChip.Language/Languages/zh-CN.xaml) 和 [en-US.xaml](../../BarChip.Language/Languages/en-US.xaml) 增加同名文本资源。复用 [共享资源](../../BarChip.Share/Resources.xaml) 及 [View 资源](../../BarChip.View/Resources/README.md)，使用动态颜色资源、可点击悬浮状态及对应的输入样式。控件级操作通过附加属性或 Behavior 接入，业务命令留在 ViewModel。
5. 通知与确认统一注入 `INotificationService`（非 DI 控件使用 `GrowlNotificationService.Default`），内部固定使用 `HomePage` Token；确认取消只关闭当前消息，不直接散落调用 `Growl.*`。检查具有权限、无权限、主题语言切换和字段校验四条路径。

样式、主题和通知的实现见 [BarChip.Share](../../BarChip.Share/README.md)，角色授权与命令接入见 [权限业务接入](../../BarChip.PermissionControl/INTEGRATION.zh-CN.md)。
