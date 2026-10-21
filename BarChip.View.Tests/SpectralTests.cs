using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Interop;
using BarChip.Common.Enums;
using BarChip.Common.Models;
using BarChip.Share.Uc;
using BarChip.View.Enums;
using BarChip.View.Uc.UcMetering.Views;
using BarChip.View.ViewModels;
using BarChip.View.Views;
using AppContext = BarChip.View.Store.AppContext;
using NumericUpDown = HandyControl.Controls.NumericUpDown;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private static void TestSpectralConditions()
    {
        WithParameterFile(path =>
        {
            var context = new AppContext(path) { Condition = CreateContext().Condition };
            var a = context.Condition!.StationConditions[0];
            var b = context.Condition.StationConditions[1];
            a.SpectralCondition = null;
            b.SpectralCondition!.ConditionItems = null!;
            var page = new SpectralConditionViewModel(context);
            NavigatePage(page, a.Id);
            var card = page.SpectralMetering!;
            Assert(ReferenceEquals(card.Condition, a.SpectralCondition)
                   && card.Condition.Title == "光谱测试" && card.Condition.Type == DataType.Osa,
                "缺失的光谱模型应补齐并直接挂在当前工位上。");
            foreach (var option in card.AddFunItems)
                card.AddSectionCommand.Execute(option);
            var current = (SingleConditionWithIth)card.Condition.ConditionItems[0];
            current.Value = 12.5;
            current.IthEnable = true;
            var power = (CustomConditionItem)card.Condition.ConditionItems[1];
            power.Name = "光功率";
            power.Value = 7.5;
            card.Condition.Title = "自定义光谱";
            Assert(current.Name == "Spectral0" && power.GetType() == typeof(CustomConditionItem),
                "光谱行应使用光谱名称，功率行不应包含 Ith。");

            NavigatePage(page, b.Id);
            var other = page.SpectralMetering!;
            Assert(ReferenceEquals(other.Condition, b.SpectralCondition)
                   && !ReferenceEquals(other.Condition, card.Condition)
                   && other.Condition.ConditionItems.Count == 0, "切换工位应切换模型并恢复空集合。");
            other.AddSectionCommand.Execute(other.AddFunItems.Single(item => item.AddMode == FuncAddMode.SpecifiedPower));
            ((CustomConditionItem)other.Condition.ConditionItems[0]).Value = 99;
            NavigatePage(page, a.Id);
            NavigatePage(page, a.Id);
            Assert(ReferenceEquals(page.SpectralMetering!.Condition, card.Condition)
                   && card.Condition.ConditionItems.Count == 2 && card.Condition.Title == "自定义光谱",
                "重复进入光谱页不能复制参数或覆盖已有标题。");

            Assert(context.SaveAsync().GetAwaiter().GetResult(), "光谱保存失败。");
            var restored = new AppContext(path);
            restored.InitParam.GetAwaiter().GetResult();
            var reopened = new SpectralConditionViewModel(restored);
            NavigatePage(reopened, a.Id);
            var saved = reopened.SpectralMetering!.Condition;
            Assert(saved.Title == "自定义光谱" && saved.Type == DataType.Osa
                   && saved.ConditionItems.Count == 2
                   && saved.ConditionItems[0] is SingleConditionWithIth
                       { Value: 12.5, IthEnable: true, AddFunItem.AddMode: FuncAddMode.SpecifiedCur }
                   && saved.ConditionItems[1].GetType() == typeof(CustomConditionItem)
                   && saved.ConditionItems[1] is CustomConditionItem
                       { Name: "光功率", Value: 7.5, AddFunItem.AddMode: FuncAddMode.SpecifiedPower },
                "光谱保存读取后应保留标题、派生行类型、数值和 Ith 选项。");
            NavigatePage(reopened, b.Id);
            Assert(reopened.SpectralMetering!.Condition.ConditionItems.Single() is CustomConditionItem { Value: 99 },
                "第二工位的光谱参数未独立保存。");

            Assert(context.RemoveStation(b) && ReferenceEquals(page.Station, a)
                   && page.SpectralMetering is not null, "删除其它工位不应清空当前光谱页。");
            Assert(context.RemoveStation(a) && page.Station is null && page.SpectralMetering is null,
                "删除当前工位必须清空光谱页。");
        });
    }

    private static void TestSpectralViewBindings()
    {
        WithParameterFile(path =>
        {
            var context = new AppContext(path) { Condition = CreateContext().Condition };
            var station = context.Condition!.StationConditions[0];
            var page = new SpectralConditionViewModel(context);
            NavigatePage(page, station.Id);
            var card = page.SpectralMetering!;
            using var listener = new BindingErrors();
            var source = PresentationTraceSources.DataBindingSource;
            var oldLevel = source.Switch.Level;
            source.Switch.Level = SourceLevels.Warning;
            source.Listeners.Add(listener);
            try
            {
                var view = new SpectralConditionView { DataContext = page };
                using var host = new HwndSource(new HwndSourceParameters("SpectralBindingTests")
                {
                    Width = 1000, Height = 700, PositionX = -32000, PositionY = -32000,
                    WindowStyle = unchecked((int)0x80000000)
                });
                host.RootVisual = view;
                Layout(view);
                var editor = Descendants<IthMeteringView>(view).Single();
                Assert(ReferenceEquals(editor.DataContext, card), "光谱 Content 应选择模板并复用已有 ViewModel。");
                Assert(Descendants<ContainerFrame>(view).Single().Title == "光谱测试", "光谱标题未绑定。");

                var popup = Descendants<Popup>(editor).Single();
                Layout((FrameworkElement)popup.Child);
                var buttons = Descendants<Button>(popup.Child)
                    .Where(button => button.CommandParameter is AddFunItem).ToArray();
                Assert(buttons.Length == 2, "光谱添加菜单应只有指定电流和指定功率。");
                foreach (var button in buttons)
                {
                    Assert(ReferenceEquals(button.Command, card.AddSectionCommand), "光谱添加菜单命令未绑定。");
                    button.Command!.Execute(button.CommandParameter);
                }
                Layout(view);
                var current = card.Condition.ConditionItems.OfType<SingleConditionWithIth>().Single();
                var power = (CustomConditionItem)card.Condition.ConditionItems.Single(row => row.GetType() == typeof(CustomConditionItem));
                var name = Descendants<TextBox>(editor).Single(box => ReferenceEquals(box.DataContext, power)
                    && BindingOperations.GetBinding(box, TextBox.TextProperty)?.Path.Path == "Name");
                name.SetCurrentValue(TextBox.TextProperty, "界面光功率");
                foreach (var row in new CustomConditionItem[] { current, power })
                {
                    var input = Descendants<NumericUpDown>(editor).Single(control => ReferenceEquals(control.DataContext, row)
                        && BindingOperations.GetBinding(control, NumericUpDown.ValueProperty)?.Path.Path == "Value");
                    input.SetCurrentValue(NumericUpDown.ValueProperty, row == current ? 23.5 : 8.5);
                }
                var ith = Descendants<CheckBox>(editor).Single(box => ReferenceEquals(box.DataContext, current));
                ith.SetCurrentValue(ToggleButton.IsCheckedProperty, true);
                Assert(power.Name == "界面光功率" && power.Value == 8.5 && current.Value == 23.5 && current.IthEnable,
                    "光谱名称、数值或 Ith 编辑未即时写回模型。");
                Assert(!Descendants<CheckBox>(editor).Any(box => ReferenceEquals(box.DataContext, power)),
                    "指定功率不应显示 Ith 选项。");
                Assert(context.SaveAsync().GetAwaiter().GetResult(), "界面光谱参数保存失败。");
                var restored = new AppContext(path);
                restored.InitParam.GetAwaiter().GetResult();
                var saved = restored.Condition!.StationConditions[0].SpectralCondition!.ConditionItems;
                Assert(saved.OfType<SingleConditionWithIth>().Single() is { Value: 23.5, IthEnable: true }
                       && saved.OfType<CustomConditionItem>().Any(row => row.Name == "界面光功率" && row.Value == 8.5),
                    "界面编辑的光谱参数未保存恢复。");

                var delete = Descendants<Button>(editor).Single(button => ReferenceEquals(button.CommandParameter, power));
                Assert(ReferenceEquals(delete.Command, card.DeleteItemCommand), "功率行删除命令未绑定当前卡片。");
                delete.Command!.Execute(delete.CommandParameter);
                Layout(view);
                Assert(card.Condition.ConditionItems.Count == 1 && !card.Condition.ConditionItems.Contains(power),
                    "功率行删除按钮未更新工位配置。");
                Assert(context.SaveAsync().GetAwaiter().GetResult(), "删除光谱参数后保存失败。");
                var afterDelete = new AppContext(path);
                afterDelete.InitParam.GetAwaiter().GetResult();
                Assert(afterDelete.Condition!.StationConditions[0].SpectralCondition!.ConditionItems.Single()
                    is SingleConditionWithIth, "重新读取时恢复了已删除的功率行。");

                context.RemoveStation(station);
                Layout(view);
                Assert(!Descendants<IthMeteringView>(view).Any(), "删除当前工位后仍显示旧光谱卡片。");
                Assert(listener.Messages.Count == 0, string.Join(Environment.NewLine, listener.Messages));
            }
            finally
            {
                source.Listeners.Remove(listener);
                source.Switch.Level = oldLevel;
            }
        });
    }
}
