# CSV 表头设计器

> 早期界面设计记录。当前模板版本、字段库和取值规则见[模板字段与数据填充](../BarChip.View/模板字段与数据填充说明.md)。

入口：**测试参数 → 公共参数 → CSV 导出**。无需工位或设备即可进入，切换公共参数页签会保留当前编辑草稿。

## 界面

- 使用原生 WPF 实现，沿用当前深浅主题。面板、字段、选中状态及下拉选项以底色区分，无分区描边。
- 测试参数容器与 CSV 编辑区共用连续底色，移除重复外边距及字段区卡片外壳。底部预览入口为单层色条，抽屉贴齐工作区底边，避免多层深色间隙。
- 左侧设置导出模式、分隔符、连接符、前缀与预览次数；右侧集中编辑表头、取值属性和数据来源。
- 拖动字段手柄排序；也可点击上移 / 下移，或选择字段后使用 Alt + ↑ / ↓。拖拽支持边缘自动滚动与 Escape 取消。
- 预览默认收成底部浮条。展开后悬浮覆盖编辑区，不重新分配编辑区高度。
- “全屏”将预览铺满当前工作区。Escape 先还原抽屉，再次按下收起抽屉。全屏时底层编辑控件不可获取焦点。
- 抽屉包含表格、CSV 文本与配置 JSON，可复制表头及导出带 BOM 的示例 CSV。示例数据不代表生产数据；未定义在演示对象中的属性输出空值。
- 支持新增、删除、撤销、重做、JSON 导入导出、保存配置。自定义分隔符导入后会作为额外选项反显。

## 数据与保存

`CsvExport.PreviewHeaders` 直接调用导出器已有的普通 / 聚合布局生成逻辑，返回只读列信息。编辑器不另行实现区块展开算法，因此字段排序、连续测试区块、前缀复用、条件后缀与重复表头均遵循实际导出规则。

配置导出文件仅包含 `CsvProfile` 的 `splitChar`、`headerJoinChar`、`prefix` 与 `items`。可交给现有 `ExportAsync` / `ExportAggregateAsync` 调用，调用方负责提供具有对应公开属性的业务对象。

点击“保存配置”保存编辑器状态到 `%LocalAppData%/Pss/Storage/CsvHeaderDesigner.json`，其中另外保存预览模式、测试次数和条件后缀。该文件是编辑器状态，不能直接作为 `CsvProfile` 文件传入导出器；应使用界面“导出 JSON”生成配置。首次打开只加载示例，不自动覆盖任何文件。

保存使用同目录临时文件替换，失败保留旧文件和未保存状态。导入失败保留现有草稿。外部 JSON 不解析类型元数据。编辑器上限为 100 个配置字段、20 次预览测试和 1 MB 导入文件，与后端可接受范围无关。

本次接入配置编辑与预览，生产运行页已有的 CSV 汇总导出入口没有改用此配置。

## 验证

```powershell
dotnet build BarChip.View.Tests/BarChip.View.Tests.csproj --no-restore
$env:BAR_CSV_PREVIEW_DIR = 'D:\git\Bar\docs\previews\csv-designer'
dotnet BarChip.View.Tests/bin/Debug/net6.0-windows/BarChip.View.Tests.dll --filter Csv
```

覆盖：

- 预览与真实 `CsvExport` 文件的表头和示例数据一致，包括区块拆分、条件后缀、CSV 引号转义和 BOM。
- 编辑、排序、撤销重做、无效输入、原子导入、保存恢复与文件占用失败。
- 真实 WPF 绑定、下拉点击区域、无描边样式、悬浮不占位、全屏、深浅主题、自定义分隔符和小窗口滚动。
- Prism 公共参数导航，无工位进入、离开关闭浮层、返回保留草稿。

真实 WPF 截图位于 `docs/previews/csv-designer`。HTML 原型同步保留在 `docs/prototypes/csv-header-designer.html`，可离线打开。
