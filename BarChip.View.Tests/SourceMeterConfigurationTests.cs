using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using BarChip.Hardware.Abstractions;
using BarChip.View.Conditions;
using BarChip.View.Models;
using BarChip.View.Services;
using BarChip.View.ViewModels;
using BarChip.View.Views;
using Instrument.Metadata;
using Instrument.Models;
using Instrument.Units;
using Newtonsoft.Json;
using AppContext=BarChip.View.Store.AppContext;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private static void WithSourceMeterFile(Action<string> action) => WithParameterFile(path =>
    {
        try { action(path); }
        finally { foreach (var suffix in new[] { "-hardware", "-theme", "-hardware.tmp", "-theme.tmp" }) File.Delete(path + suffix); }
    });
    private static HardwareInfo PssHardware(string name="PSS 测试",string model="pss.13043")
    {
        var info=ValidHardware(name);info.ModelId=model;info.Model=InstrumentModelCatalog.BuiltIn.Find(model)!.DisplayName;
        info.SourceRanges=new(){ModelId=model,CapabilityVersion="pending"};
        foreach(var role in SourceRangeRoles.All)
            info.SourceRanges.Entries.Add(new(){Id=$"{model}/{role.Role}/one",Role=role.Role,Value=1,UnitCode=UnitCatalog.BaseUnit(role.Quantity).Code,ProtocolKey=$"{role.Role}_ONE",IsDefault=true});
        return info;
    }
    private static void TestSourceMeterProfiles()
    {
        WithSourceMeterFile(path=>
        {
            using var hardware=new HardwareService(path,new HardwareTestFactory());var root=new Grid();
            var model=new HardwareViewModel(hardware);Complete(()=>model.LoadedCommand.ExecuteAsync(null),root);
            var item=model.AddDevice(HardwareKind.SourceMeter,"源表配置");item.SelectedSourceModel=InstrumentModelCatalog.BuiltIn.Find("pss.13043");
            item.Draft.Lan.IpAddress="127.0.0.1";item.Draft.Lan.Port="5025";
            Assert(item.Draft.SourceRanges!.Entries.Count==0,"PSS 不得填入演示量程。");
            var editor=item.Ranges;editor.SelectedUnit=UnitCatalog.Get(UnitId.Milliampere);editor.InputValue="1000";
            Assert(editor.UnitPreview.Contains("1 A"),"单位预览没有归一化。");editor.AddManualCommand.Execute(null);
            Assert(editor.Rows.Count==1&&item.IsDirty,"新增档位未进入独立设备草稿。");
            Complete(async()=>Assert(!await model.SaveDeviceAsync(item),"缺少默认档不能保存。"),root);
            editor.Rows[0].IsDefault=true;
            Complete(async()=>Assert(await model.SaveDeviceAsync(item),"档位保存失败。"),root);
            Assert(hardware.Devices[0].SourceRanges!.Revision==1,"保存版本未更新。");
            Assert(hardware.Devices[0].SourceRanges!.Entries[0].ProtocolKey=="","未知协议档位键应允许留空。");
            editor.InputValue="1";editor.SelectedUnit=UnitCatalog.Get(UnitId.Ampere);editor.AddManualCommand.Execute(null);
            Assert(editor.Rows.Count==1&&editor.Message.Contains("已存在"),"等值单位没有去重。");
            editor.InputValue="2";editor.AddManualCommand.Execute(null);
            Assert(hardware.Devices[0].SourceRanges!.Entries.Count==1,"档位草稿污染已保存目录。");
            item.Revert();Assert(editor.Rows.Count==1,"撤销没有恢复档位。");
            using var restored=new HardwareService(path,new HardwareTestFactory());Complete(restored.InitializeAsync,root);
            Assert(restored.Devices[0].ModelId=="pss.13043"&&restored.Devices[0].SourceRanges!.Entries[0].UnitCode=="mA","型号或单位存储代码丢失。");
            editor.InputValue="3";editor.AddManualCommand.Execute(null);
            using(var locked=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.None))Complete(async()=>Assert(!await model.SaveDeviceAsync(item),"文件占用时应失败。"),root);
            Assert(item.IsDirty&&hardware.Devices[0].SourceRanges!.Entries.Count==1,"失败保存发布了档位草稿。");
            item.Runtime.IsInUse=true;editor.InputValue="4";editor.AddManualCommand.Execute(null);
            Assert(editor.Rows.Count==2,"运行占用期间允许添加档位。");item.Runtime.IsInUse=false;
            var changed=hardware.Devices[0].Copy();changed.SourceRanges!.Entries[0]=changed.SourceRanges.Entries[0] with{Value=999};
            AssertThrows<InvalidOperationException>(()=>Complete(()=>hardware.SaveAsync(changed),root));
            var malformed=hardware.Devices[0].Copy();malformed.SourceRanges!.Entries[0]=malformed.SourceRanges.Entries[0] with{UnitCode="unknown"};
            var invalidFile=JsonConvert.SerializeObject(new[]{malformed});File.WriteAllText(path,invalidFile);
            using var invalidHardware=new HardwareService(path,new HardwareTestFactory());
            AssertThrows<InvalidDataException>(()=>Complete(invalidHardware.InitializeAsync,root));
            Assert(File.ReadAllText(path)==invalidFile&&invalidHardware.Devices.Count==0,"损坏档位文件被重写或部分发布。");
        });
    }

    private static void TestSourceMeterSelectionsAndReferences()
    {
        static void SelectConfiguredRanges(SourceRangeConditionViewModel page,string modelId)
        {
            page.SelectedCurrentRange=page.CurrentRanges.SingleOrDefault(r=>r.ModelId==modelId);
            page.SelectedVoltageRange=page.VoltageRanges.SingleOrDefault(r=>r.ModelId==modelId);
            page.SelectedPowerRange=page.PowerRanges.SingleOrDefault(r=>r.ModelId==modelId);
            page.SelectedBacklightRange=page.BacklightRanges.SingleOrDefault(r=>r.ModelId==modelId);
        }
        WithSourceMeterFile(path=>
        {
            using var hardware=new HardwareService(path+"-hardware",new HardwareTestFactory());var root=new Grid();
            var a=PssHardware("源表 A"); var b=PssHardware("源表 B","pss.13041");
            Complete(async()=>{await hardware.SaveAsync(a);await hardware.SaveAsync(b);},root);
            var context=new AppContext(path){Condition=new()};
            var station=new StationCondition{Id=Guid.NewGuid(),Info=new(){Description="工位 01",DeviceBindings=new(){new(Guid.NewGuid(),"smu1","源表",StationDeviceKinds.SourceMeter,a.Id)}}};
            context.Condition.StationConditions.Add(station);Complete(()=>context.InitParam,root);
            var page=new TestConditionViewModel(context,hardware);NavigatePage(page,station.Id);SelectConfiguredRanges(page,a.ModelId);
            Assert(station.LivCondition!.CurrentRange.RangeId==a.SourceRanges!.Entries[0].Id,"选择档位未应用稳定 ID。");
            var selected=station.LivCondition.CurrentRange;station.Info.DeviceBindings[0]=station.Info.DeviceBindings[0] with{DeviceId=b.Id};context.NotifyStationConfigurationChanged(station.Id);
            Assert(station.LivCondition.CurrentRange?.ModelId==b.ModelId&&page.CurrentRanges.All(r=>r.ModelId==b.ModelId),"更换源表后仍保留旧型号档位。");
            page.SelectedCurrentRange=page.CurrentRanges.Single(r=>r.ModelId==b.ModelId);
            Assert(station.LivCondition.CurrentRange.ModelId==b.ModelId,"选择新型号档位失败。");
            station.Info.DeviceBindings[0]=station.Info.DeviceBindings[0] with{DeviceId=a.Id};context.NotifyStationConfigurationChanged(station.Id);SelectConfiguredRanges(page,a.ModelId);
            var ea=new EaConditionViewModel(context,hardware);NavigatePage(ea,station.Id);SelectConfiguredRanges(ea,a.ModelId);
            var restoredEa=JsonConvert.DeserializeObject<EaCondition>(JsonConvert.SerializeObject(station.EaCondition))!;
            Assert(restoredEa.FrontRangeSelection?.RangeId==station.EaCondition!.FrontRangeSelection?.RangeId&&restoredEa.FrontRangeSelection is not null,"EA 字符串兼容字段清除了稳定引用。");
            Complete(()=>context.SaveAsync(),root);
            var guard=new SourceRangeReferenceService(context);hardware.ConfigurationGuard=guard.ValidateChangeAsync;
            var edit=hardware.Devices.Single(d=>d.Id==a.Id).Copy();edit.SourceRanges!.Entries.RemoveAll(r=>r.Role==SourceRangeRole.Current);
            Complete(async()=>Assert(await hardware.SaveAsync(edit),"删除已引用档位后没有同步条件。"),root);
            Assert(station.LivCondition.CurrentRange is null&&station.EaCondition!.CurrentRangeSelection is null&&page.CurrentRanges.Count==0,"删除最后一个电流档位后未清空条件。");
            station.Info.DeviceBindings.Clear(); // 已保存文件仍有引用，必须继续保护。
            AssertThrows<InvalidOperationException>(()=>Complete(()=>hardware.DeleteAsync(a.Id),root));
            Assert(SourceRangeSelections.Validate(a,"smu1",SourceRangeRole.Current,selected,true).Contains("待驱动协议验证"),"未验证量程可以用于测量。");
            var old=SourceRangeSelections.ParseLegacy("1000 µA");Assert(old is not null&&old.DecimalValue==1000m,"旧单位别名不能解析。");
        });
        WithSourceMeterFile(path=>
        {
            var modelFolder=path+"-models";
            try
            {
                using var hardware=new HardwareService(path+"-hardware",new HardwareTestFactory());var root=new Grid();
                var device=PssHardware();
                var store=new BarChip.View.Store.TestModelStore(modelFolder,path+"-legacy");
                var context=new AppContext(path,modelStore:store);
                context.BindHardware(hardware);
                Complete(async()=>
                {
                    await hardware.SaveAsync(device);await context.InitParam;
                    var original=context.ActiveModel!;
                    context.Condition!.StationConditions.Clear();
                    context.Condition.StationConditions.Add(new(){Id=Guid.NewGuid(),Info=new(){Description="未激活型号的工位",DeviceBindings=new(){new(Guid.NewGuid(),"smu1","源表",StationDeviceKinds.SourceMeter,device.Id)}}});
                    Assert(await context.SaveAsync(),"保存来源型号失败。");
                    var next=await store.CreateAsync("无源表引用型号","NO_SOURCE",null,BarChip.View.Store.ModelCopyModule.None);
                    await context.SwitchModelAsync(next.Info.Id);
                    var updated=hardware.Devices.Single().Copy();
                    updated.SourceRanges!.Entries.RemoveAll(r=>r.Role==SourceRangeRole.Current);
                    updated.SourceRanges.Entries.Add(new(){Id="model-sync/current",Role=SourceRangeRole.Current,Value=5,UnitCode="A",IsDefault=true});
                    await hardware.SaveAsync(updated);
                    await context.SwitchModelAsync(original.Id);
                    Assert(context.Condition!.StationConditions.Single().LivCondition!.CurrentRange?.RangeId=="model-sync/current"&&context.HasUnsavedCondition,
                        "重新打开测试型号后没有按最新硬件配置同步档位。");
                    await context.SwitchModelAsync(next.Info.Id);
                    File.WriteAllText(next.PlotPath,"invalid plot data");
                    var references=new SourceRangeReferenceService(context);hardware.ConfigurationGuard=references.ValidateChangeAsync;
                    var found=await references.ReadAsync(device.Id);
                    Assert(found.Any(r=>r.Location.StartsWith(original.Name+" / "))&&context.ActiveModel!.Id==next.Info.Id,"未扫描非当前测试型号，或扫描切换了型号。");
                    try{await hardware.DeleteAsync(device.Id);throw new Exception("非当前测试型号的设备引用未被保护。");}
                    catch(InvalidOperationException ex){Assert(ex.Message.Contains(original.Name),ex.Message);}
                },root);
            }
            finally{if(Directory.Exists(modelFolder))Directory.Delete(modelFolder,true);}
        });
    }

    private static void TestSourceMeterWpf()
    {
        WithSourceMeterFile(path=>
        {
            var root=new Grid();using var hardware=new HardwareService(path,new HardwareTestFactory());var model=new HardwareViewModel(hardware);
            Complete(()=>model.LoadedCommand.ExecuteAsync(null),root);
            var item=model.AddDevice(HardwareKind.SourceMeter,"测试源表 PSS 13043");item.SelectedSourceModel=InstrumentModelCatalog.BuiltIn.Find("pss.13043");
            item.Draft.Lan.IpAddress="192.168.1.103";item.Draft.Lan.Port="5025";
            var view=new HardwareView{DataContext=model,Width=1120,Height=860,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top};
            var trace=PresentationTraceSources.DataBindingSource;var level=trace.Switch.Level;var errors=new BindingErrors();trace.Switch.Level=SourceLevels.Warning;trace.Listeners.Add(errors);
            var shell=new UserControl{Content=new HandyControl.Controls.DialogContainer{Child=view},Width=1120,Height=860,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top};
            HandyControl.Controls.Dialog.SetToken(shell,"HomePage");
            var host=new Window{Content=shell,Width=1180,Height=940,Left=-32000,Top=-32000,WindowStartupLocation=WindowStartupLocation.Manual,ShowActivated=false,ShowInTaskbar=false};
            host.Show();
            try
            {
                Layout(view);var editor=Descendants<SourceMeterRangesView>(view).Single();
                Assert(editor.IsVisible&&((FrameworkElement)view.FindName("DeviceConnectionSection")).IsVisible,"设备通信和档位没有同时显示。");
                Assert(!Descendants<RadioButton>(view).Any(b=>Equals(b.Content,"设备与通信")||Equals(b.Content,"档位配置")),"硬件详情仍有分页入口。");
                Assert(editor.FindName("RangeValue") is null,"主页面仍有内嵌新增表单。");
                Assert(((Button)editor.FindName("AddRangeButton")).Command==item.Ranges.AddRangeCommand,"添加按钮未绑定弹窗命令。");
                Task pending=Task.CompletedTask;Complete(()=>{pending=item.Ranges.AddRangeCommand.ExecuteAsync(null);return Task.CompletedTask;},shell);Layout(shell);
                var form=Descendants<SourceRangeDialogView>(host).Single();
                var dialog=(SourceRangeDialogViewModel)form.DataContext;
                ((TextBox)form.FindName("RangeValue")).Text="1000";
                ((ComboBox)form.FindName("RangeUnit")).SelectedItem=UnitCatalog.Get(UnitId.Milliampere);Layout(shell);
                Assert(((TextBlock)form.FindName("UnitConversionPreview")).Text.Contains("1 A"),"弹窗单位控件没有联动。");
                Assert(item.Ranges.Rows.Count==0,"确认前新增了档位。");
                dialog.CloseCommand.Execute(null);Complete(()=>pending,shell);
                Assert(item.Ranges.Rows.Count==0,"取消添加修改了档位。");
                Complete(()=>{pending=item.Ranges.AddRangeCommand.ExecuteAsync(null);return Task.CompletedTask;},shell);Layout(shell);
                form=Descendants<SourceRangeDialogView>(host).Single();dialog=(SourceRangeDialogViewModel)form.DataContext;
                Assert(item.Ranges.InputValue=="","重新打开没有清空取消的输入。");
                item.Ranges.InputValue="1000";item.Ranges.SelectedUnit=UnitCatalog.Get(UnitId.Milliampere);
                var previewDir=Environment.GetEnvironmentVariable("BAR_SOURCE_PREVIEW_DIR");var previewTheme=new ThemeService(path+"-theme");
                foreach(var mode in new[]{ThemeMode.Light,ThemeMode.Dark})
                {
                    Complete(()=>previewTheme.SetThemeAsync(mode),shell);Layout(shell);
                    if(!string.IsNullOrWhiteSpace(previewDir)){Directory.CreateDirectory(previewDir);SourceMeterPreview(shell,Path.Combine(previewDir,$"source-add-{mode}.png"));}
                }
                dialog.ConfirmCommand.Execute(null);Complete(()=>pending,shell);
                Assert(dialog.Result&&item.Ranges.Rows.Count==1,"弹窗确认未添加档位。");
                Complete(()=>{pending=item.Ranges.AddRangeCommand.ExecuteAsync(null);return Task.CompletedTask;},shell);Layout(shell);
                dialog=(SourceRangeDialogViewModel)Descendants<SourceRangeDialogView>(host).Single().DataContext;
                item.Ranges.InputValue="1";dialog.ConfirmCommand.Execute(null);
                Assert(!pending.IsCompleted&&dialog.Error.Contains("已存在")&&item.Ranges.Rows.Count==1,"重复量程没有留在弹窗内报错。");
                dialog.CloseCommand.Execute(null);Complete(()=>pending,shell);
                item.Ranges.Rows[0].IsDefault=true;Layout(view);
                Assert(!Descendants<TextBlock>(editor).Any(t=>t.Text.Contains("协议")||t.Text.Contains("已加入草稿")),"档位页仍有内部协议或操作说明。");
                Assert(!Descendants<RadioButton>(view).Any(b=>Equals(b.Content,"工位引用"))
                    && !Descendants<TextBlock>(view).Any(t=>t.Text.Contains("连接记录")),"硬件页仍有工位引用或连接记录。");
                for(var i=2;i<=20;i++){item.Ranges.InputValue=i.ToString();item.Ranges.AddManualCommand.Execute(null);}
                var theme=new ThemeService(path+"-theme");var dir=Environment.GetEnvironmentVariable("BAR_SOURCE_PREVIEW_DIR");
                foreach(var mode in new[]{ThemeMode.Light,ThemeMode.Dark})
                {
                    Complete(()=>theme.SetThemeAsync(mode),view);Layout(view);
                    Assert(Descendants<Border>(editor).Where(b=>b.TemplatedParent is null&&b.CornerRadius.TopLeft>0).All(b=>b.BorderThickness==new Thickness(0)),"档位分组出现描边。");
                    var footer=(FrameworkElement)view.FindName("HardwareFooter");
                    Assert(footer.TranslatePoint(new Point(0,footer.ActualHeight),view).Y<=view.ActualHeight,"保存操作超出可视区域。");
                    foreach(var width in new[]{1024,1366,1716,1920})
                    {
                        view.Width=shell.Width=width;view.Height=shell.Height=width>=1716?900:720;host.Width=width+60;host.Height=view.Height+80;Layout(shell);
                        var scroll=(ScrollViewer)editor.FindName("RangeRowsScroll");
                        Assert(scroll.ComputedVerticalScrollBarVisibility==Visibility.Visible,"长列表没有滚动条。");
                        var scrollbar=(FrameworkElement)scroll.Template.FindName("PART_VerticalScrollBar",scroll);
                        var barLeft=scrollbar.TranslatePoint(new Point(),view).X;
                        var content=(FrameworkElement)view.FindName("HardwareEditorContent");
                        var contentRight=content.TranslatePoint(new Point(content.ActualWidth,0),view).X;
                        var connection=(Border)view.FindName("DeviceConnectionSection");
                        var ranges=(Border)view.FindName("DeviceRangesSection");
                        Assert(Math.Abs(ranges.TranslatePoint(new Point(ranges.ActualWidth,0),view).X-contentRight)<2,"档位卡片没有延伸至编辑区右侧。");
                        Assert(((SolidColorBrush)ranges.Background).Color==((SolidColorBrush)view.FindResource("SurfaceAltBrush")).Color
                            &&ranges.BorderThickness==new Thickness(0)&&ranges.Padding==new Thickness(16),"档位区缺少主题底色和内边距，或出现描边。");
                        var connectionOrigin=connection.TranslatePoint(new Point(),view);
                        var rangesOrigin=ranges.TranslatePoint(new Point(),view);
                        Assert(Math.Abs(connection.ActualWidth-ranges.ActualWidth)<=2&&Math.Abs(connectionOrigin.Y-rangesOrigin.Y)<1
                            &&rangesOrigin.X>=connectionOrigin.X+connection.ActualWidth+23,"左右卡片没有等宽并排。");
                        Assert(Math.Abs(connection.ActualHeight-content.ActualHeight)<1&&Math.Abs(ranges.ActualHeight-content.ActualHeight)<1,"卡片没有撑满内容区高度。");
                        Assert(connection.Background==ranges.Background,"左右卡片主题底色不一致。");
                        Assert(((TextBox)view.FindName("HardwareName")).ActualWidth<=280.5,"设备名称过度拉伸。");
                        if(!string.IsNullOrWhiteSpace(dir)){Directory.CreateDirectory(dir);SourceMeterPreview(view,Path.Combine(dir,$"source-equal-{width}-{mode}.png"));}
                        foreach(var input in Descendants<TextBox>(editor).Where(t=>t.Name=="RangeAlias"))
                            Assert(input.ActualWidth>=40&&input.ActualWidth<=242&&input.TranslatePoint(new Point(input.ActualWidth,0),view).X<barLeft-8,$"名称输入框过宽或被滚动条覆盖：窗口 {width}，输入框 {input.ActualWidth}，右边界 {input.TranslatePoint(new Point(input.ActualWidth,0),view).X}，滚动条 {barLeft}。");
                        foreach(var button in Descendants<Button>(editor).Where(b=>Equals(b.Content,"移除")))
                        {
                            var buttonRight=button.TranslatePoint(new Point(button.ActualWidth,0),view).X;
                            Assert(buttonRight<barLeft-8&&buttonRight>barLeft-28,"移除按钮被滚动条覆盖或表格未铺满卡片。");
                        }
                        var fixedTop=connection.TranslatePoint(new Point(),view);
                        scroll.ScrollToEnd();Layout(view);
                        var last=Descendants<Button>(editor).Last(b=>Equals(b.Content,"移除"));
                        Assert(last.TranslatePoint(new Point(0,last.ActualHeight),scroll).Y<=scroll.ActualHeight,"滚动到底仍无法操作最后一项。");
                        Assert(connection.TranslatePoint(new Point(),view)==fixedTop,"档位滚动影响了左侧设备表单。");
                        scroll.ScrollToTop();Layout(view);
                    }
                }
                var picker=(ComboBox)view.FindName("SourceModelPicker");Assert(picker.Items.Count==4,"型号目录未绑定。");
                model.AddDevice(HardwareKind.Spectrometer,"光谱仪");Layout(view);
                Assert(!editor.IsVisible&&((FrameworkElement)view.FindName("DeviceConnectionSection")).IsVisible,"非源表设备保留了档位区域。");
                Assert(Math.Abs(((FrameworkElement)view.FindName("DeviceConnectionSection")).ActualWidth-((FrameworkElement)view.FindName("HardwareEditorContent")).ActualWidth)<2,"非源表设备仍留有空档位列。");
                model.CurrentDevice=item;Layout(view);
                Assert(editor.IsVisible&&item.Ranges.Rows.Count==20,"切换设备后档位或草稿丢失。");
                Assert(errors.Messages.Count==0,string.Join("\n",errors.Messages));
            }
            finally{host.Close();trace.Listeners.Remove(errors);trace.Switch.Level=level;}
        });
    }

    private static void SourceMeterPreview(FrameworkElement view,string path)
    {
        var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap((int)view.ActualWidth,(int)view.ActualHeight,96,96,PixelFormats.Pbgra32);
        var visual=new DrawingVisual();
        using(var drawing=visual.RenderOpen())
            drawing.DrawRectangle(new VisualBrush(view){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(0,0,view.ActualWidth,view.ActualHeight)},null,new Rect(0,0,view.ActualWidth,view.ActualHeight));
        bitmap.Render(visual);var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));using var output=File.Create(path);encoder.Save(output);
    }
}
