# MatrixGrid 使用说明

`MatrixGrid` 是一个 WPF 用户控件，用于按矩阵方式排列一组数据项。它支持设置行数、列数、排列方向、起始角、数量限制和项间距，适合做工位矩阵、设备阵列、点位面板、格子状态图等界面。

## 文件组成

控件相关文件位于 `Controls` 目录：

| 文件 | 说明 |
| --- | --- |
| `MatrixGrid.xaml` | 用户控件外壳，内部使用 `ItemsControl` 承载数据项 |
| `MatrixGrid.xaml.cs` | 对外暴露依赖属性 |
| `MatrixPanel.cs` | 自定义布局面板，负责矩阵测量和排列 |
| `MatrixArrangeDirection.cs` | 排列方向枚举 |
| `MatrixStartCorner.cs` | 起始角枚举 |

## 功能特性

- 可设置矩阵行数：`RowCount`
- 可设置矩阵列数：`ColumnCount`
- 可设置排列方向：按行横向优先，或按列纵向优先
- 可设置开始位置：左上、右上、左下、右下
- 可设置填充数量：设置后按指定数量显示，不设置则按行列容量全部填充
- 可设置项间距：`ItemSpacing`
- 支持 `ItemsSource` 数据绑定
- 支持 `ItemTemplate` 自定义单元格外观
- 支持 `ItemContainerStyle` 自定义项容器样式

## 基本用法

先在 XAML 中引用命名空间：

```xml
xmlns:controls="clr-namespace:BarChip.View.Uc.UcMatrix"
```

然后使用控件：

```xml
<controls:MatrixGrid
    RowCount="3"
    ColumnCount="4"
    ArrangeDirection="RowFirst"
    StartCorner="TopLeft"
    ItemSpacing="10"
    ItemsSource="{Binding Cells}" />
```

上面的配置表示：

- 3 行 4 列
- 从左上角开始
- 按行排列，也就是先横向填充
- 单元格之间间距为 10
- 不设置 `FillCount`，所以最多填充 `3 * 4 = 12` 个位置

## 属性说明

| 属性 | 类型 | 默认值 | 说明 |
| --- | --- | --- | --- |
| `RowCount` | `int` | `1` | 行数，小于 1 时会自动修正为 1 |
| `ColumnCount` | `int` | `1` | 列数，小于 1 时会自动修正为 1 |
| `ArrangeDirection` | `MatrixArrangeDirection` | `RowFirst` | 排列方向 |
| `StartCorner` | `MatrixStartCorner` | `TopLeft` | 起始角 |
| `FillCount` | `int?` | `null` | 填充数量限制，`null` 表示按行列容量全部填充 |
| `ItemSpacing` | `double` | `8` | 单元格之间的间距，小于 0 时会自动修正为 0 |
| `ItemsSource` | `IEnumerable` | `null` | 数据源 |
| `ItemTemplate` | `DataTemplate` | `null` | 单元格模板 |
| `ItemContainerStyle` | `Style` | `null` | 项容器样式 |

## 排列方向

`MatrixArrangeDirection` 用来说明数据项的填充方向：

| 枚举值 | 说明 |
| --- | --- |
| `RowFirst` | 按行排列，横向优先。例如：左上、右侧、下一行 |
| `ColumnFirst` | 按列排列，纵向优先。例如：左上、下方、下一列 |

示例：

```xml
ArrangeDirection="RowFirst"
```

```xml
ArrangeDirection="ColumnFirst"
```

## 起始角

`MatrixStartCorner` 用来说明第一个数据项从哪个角开始：

| 枚举值 | 说明 |
| --- | --- |
| `TopLeft` | 左上 |
| `TopRight` | 右上 |
| `BottomLeft` | 左下 |
| `BottomRight` | 右下 |

示例：

```xml
StartCorner="BottomRight"
```

如果同时设置：

```xml
ArrangeDirection="RowFirst"
StartCorner="TopRight"
```

表示从右上角开始，并且按行横向优先排列。

## 填充数量

`FillCount` 用来限制实际显示的数量。

```xml
<controls:MatrixGrid
    RowCount="3"
    ColumnCount="4"
    FillCount="5"
    ItemsSource="{Binding Cells}" />
```

上面的配置表示矩阵容量是 12，但只显示前 5 个数据项。

规则如下：

| `FillCount` | 结果 |
| --- | --- |
| 不设置或为 `null` | 按 `RowCount * ColumnCount` 全部填充 |
| `0` | 不显示数据项 |
| 大于 0 | 最多显示指定数量 |
| 大于矩阵容量 | 最多显示 `RowCount * ColumnCount` 个 |

实际显示数量还会受到 `ItemsSource` 数据数量影响。最终显示数量可以理解为：

```csharp
实际显示数量 = Min(ItemsSource.Count, FillCount ?? RowCount * ColumnCount, RowCount * ColumnCount)
```

## 自定义单元格模板

可以通过 `ItemTemplate` 定义每个格子的内容：

```xml
<controls:MatrixGrid
    RowCount="3"
    ColumnCount="4"
    ArrangeDirection="RowFirst"
    StartCorner="TopLeft"
    FillCount="8"
    ItemSpacing="10"
    ItemsSource="{Binding Cells}">
    <controls:MatrixGrid.ItemTemplate>
        <DataTemplate>
            <Border
                Padding="12"
                Background="{Binding Background}"
                BorderBrush="#C9D2DE"
                BorderThickness="1"
                CornerRadius="6">
                <TextBlock
                    Text="{Binding Name}"
                    HorizontalAlignment="Center"
                    VerticalAlignment="Center" />
            </Border>
        </DataTemplate>
    </controls:MatrixGrid.ItemTemplate>
</controls:MatrixGrid>
```

如果希望每个单元格撑满格子，可以设置 `ItemContainerStyle`：

```xml
<controls:MatrixGrid.ItemContainerStyle>
    <Style TargetType="{x:Type ContentPresenter}">
        <Setter Property="HorizontalAlignment" Value="Stretch" />
        <Setter Property="VerticalAlignment" Value="Stretch" />
    </Style>
</controls:MatrixGrid.ItemContainerStyle>
```

## ViewModel 示例

```csharp
using System.Collections.ObjectModel;
using BarChip.View.Uc.UcMatrix;

public sealed class MatrixViewModel
{
    public int RowCount { get; set; } = 3;

    public int ColumnCount { get; set; } = 4;

    public int? FillCount { get; set; } = null;

    public MatrixArrangeDirection ArrangeDirection { get; set; } = MatrixArrangeDirection.RowFirst;

    public MatrixStartCorner StartCorner { get; set; } = MatrixStartCorner.TopLeft;

    public ObservableCollection<CellItem> Cells { get; } = [];
}

public sealed class CellItem
{
    public string Name { get; set; } = string.Empty;

    public string Background { get; set; } = "#EAF2FF";
}
```

对应 XAML：

```xml
<controls:MatrixGrid
    RowCount="{Binding RowCount}"
    ColumnCount="{Binding ColumnCount}"
    FillCount="{Binding FillCount}"
    ArrangeDirection="{Binding ArrangeDirection}"
    StartCorner="{Binding StartCorner}"
    ItemSpacing="10"
    ItemsSource="{Binding Cells}" />
```

## 布局说明

当前控件会根据可用宽高和设置的行列数平均计算单元格大小：

- 总宽度按 `ColumnCount` 平分
- 总高度按 `RowCount` 平分
- `ItemSpacing` 会从总宽高里扣除；有限宽度下横向实际间距不超过 `可用宽度 / (列数 × 4)`，避免列数很多时所有宽度都被间距占用，纵向间距不变
- 超过有效显示数量的数据项会被排列到 `0 x 0` 的区域，相当于隐藏

如果控件所在容器高度较小，单元格高度会被压缩。需要固定每个单元格的最小高度时，可以在 `ItemTemplate` 或 `ItemContainerStyle` 中设置 `MinHeight`，也可以后续在控件中增加专门的 `MinItemHeight` 属性。

生产页料盒把控件放在仅允许纵向滚动的 `ScrollViewer` 中，不设置矩阵最小宽度，所有列平分视口。单元内容用 `Viewbox` 等比缩小，横向留白放在其内部，不能在单元外设置固定宽度或最小宽度，否则会破坏窄列布局。鼠标选择始终使用整个单元的实际布局边界。

## 常见配置

按行、从左上开始：

```xml
<controls:MatrixGrid
    RowCount="3"
    ColumnCount="4"
    ArrangeDirection="RowFirst"
    StartCorner="TopLeft" />
```

按列、从左上开始：

```xml
<controls:MatrixGrid
    RowCount="3"
    ColumnCount="4"
    ArrangeDirection="ColumnFirst"
    StartCorner="TopLeft" />
```

按行、从右下开始，只显示 6 个：

```xml
<controls:MatrixGrid
    RowCount="3"
    ColumnCount="4"
    ArrangeDirection="RowFirst"
    StartCorner="BottomRight"
    FillCount="6" />
```

## 运行示例

当前项目已经在 `MainWindow.xaml` 中提供了演示界面，可以直接运行：

```powershell
dotnet run
```
