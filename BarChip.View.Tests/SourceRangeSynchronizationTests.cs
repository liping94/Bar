using System.IO;
using System.Windows.Controls;
using BarChip.Hardware.Abstractions;
using BarChip.View.Conditions;
using BarChip.View.Models;
using BarChip.View.Services;
using BarChip.View.ViewModels;
using Instrument.Models;
using Newtonsoft.Json;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private static void TestSourceRangeSynchronization()
    {
        WithSourceMeterFile(path =>
        {
            var root = new Grid();
            using var hardware = new HardwareService(path + "-hardware", new HardwareTestFactory());
            var a = PssHardware("原源表");
            var b = PssHardware("替换源表", "pss.13042");
            var equivalent = b.SourceRanges!.Entries.Single(r => r.Role == SourceRangeRole.Current) with { Value=1000, UnitCode="mA", IsDefault=false };
            b.SourceRanges.Entries.RemoveAll(r => r.Role == SourceRangeRole.Current);
            b.SourceRanges.Entries.Add(equivalent);
            var fallback = equivalent with { Id="replacement/current/two", Value=2, UnitCode="A", ProtocolKey="TWO", IsDefault=true };
            b.SourceRanges.Entries.Add(fallback);
            Complete(async () => { await hardware.SaveAsync(a); await hardware.SaveAsync(b); }, root);
            StationCondition Station(string name) => new()
            {
                Id=Guid.NewGuid(), Info=new() { Description=name, DeviceBindings=new() { new(Guid.NewGuid(),"smu1","源表",StationDeviceKinds.SourceMeter,a.Id) } }
            };
            var first=Station("当前工位"); var hidden=Station("未打开工位");
            var context=new AppContext(path) { Condition=new() { StationConditions=new() { first, hidden } } };
            context.BindHardware(hardware);
            Complete(()=>context.InitParam,root);
            Assert(first.LivCondition!.CurrentRange?.RangeId==a.SourceRanges!.Entries[0].Id&&hidden.EaCondition!.CurrentRangeSelection is not null,"未打开页面的条件未同步。");
            var page=new TestConditionViewModel(context,hardware);NavigatePage(page,first.Id);
            var ea=new EaConditionViewModel(context,hardware);NavigatePage(ea,first.Id);
            Complete(()=>context.SaveAsync(),root);
            Assert(!context.HasUnsavedCondition,"同步后保存仍保留修改标记。");
            var untouched=JsonConvert.SerializeObject(hidden);
            first.Info!.DeviceBindings[0]=first.Info.DeviceBindings[0] with { DeviceId=b.Id, Key="new-smu" };
            context.NotifyStationConfigurationChanged(first.Id);
            Assert(first.LivCondition.SourceDeviceKey=="new-smu"&&first.EaCondition!.SourceDeviceKey=="new-smu","单源表重命名没有同步条件 Key。");
            Assert(first.LivCondition.CurrentRange is { Value:1000, Unit:"mA" }&&first.LivCondition.CurrentRange.RangeId==equivalent.Id,
                "更换源表没有按 1 A = 1000 mA 匹配，而错误使用默认档。");
            Assert(first.EaCondition.CurrentRangeSelection?.RangeId==equivalent.Id&&first.EaCondition.EaCurrentRange=="1000 mA"&&context.HasUnsavedCondition,
                "EA 引用、显示值或修改标记没有同步。");
            Assert(JsonConvert.SerializeObject(hidden)==untouched&&page.CurrentRanges.All(r=>r.ModelId==b.ModelId)&&ea.CurrentRanges.All(r=>r.DeviceKey=="new-smu"),
                "源表替换污染其它工位或候选残留旧设备。");
            var binding=first.Info.DeviceBindings[0];
            first.Info.DeviceBindings.Clear();
            context.NotifyStationConfigurationChanged(first.Id);
            Assert(SourceRangeSelections.Enumerate(first).All(r=>r.Selection is null)&&page.CurrentRanges.Count==0&&ea.CurrentRanges.Count==0,
                "解除源表绑定后仍残留旧档位。");
            first.Info.DeviceBindings.Add(binding with { Key="source-a" });
            first.Info.DeviceBindings.Add(binding with { Id=Guid.NewGuid(), Key="source-b", DeviceId=a.Id });
            context.NotifyStationConfigurationChanged(first.Id);
            Assert(SourceRangeSelections.Enumerate(first).All(r=>r.Selection is null),"多个源表均不匹配原 Key 时不应任意选第一台。");
            first.Info.DeviceBindings.Clear();first.Info.DeviceBindings.Add(binding);
            context.NotifyStationConfigurationChanged(first.Id);
            page.SelectedCurrentRange=page.CurrentRanges.Single(r=>r.RangeId==equivalent.Id);
            ea.SelectedCurrentRange=ea.CurrentRanges.Single(r=>r.RangeId==equivalent.Id);
            Complete(()=>context.SaveAsync(),root);
            var savedCondition=File.ReadAllText(path);
            var edit=hardware.Devices.Single(d=>d.Id==b.Id).Copy();
            edit.SourceRanges!.Entries.RemoveAll(r=>r.Id==equivalent.Id);
            using(var locked=new FileStream(path+"-hardware",FileMode.Open,FileAccess.Read,FileShare.None))
                Complete(async()=>
                {
                    try { Assert(!await hardware.SaveAsync(edit),"锁定文件时保存应失败。"); }
                    catch(IOException) { }
                },root);
            Assert(first.LivCondition.CurrentRange?.RangeId==equivalent.Id&&!context.HasUnsavedCondition,"失败的硬件保存修改了条件。");
            hardware.ConfigurationGuard=new SourceRangeReferenceService(context).ValidateChangeAsync;
            Complete(async()=>Assert(await hardware.SaveAsync(edit),"移除档位保存失败。"),root);
            Assert(first.LivCondition.CurrentRange?.RangeId==fallback.Id&&first.EaCondition.CurrentRangeSelection?.RangeId==fallback.Id
                &&page.SelectedCurrentRange?.RangeId==fallback.Id&&page.CurrentRanges.Count==1,"删除选择档位后没有切换到设备默认档。");
            Assert(File.ReadAllText(path)==savedCondition&&context.HasUnsavedCondition,"硬件保存应更新参数草稿，等待统一保存。");
            // 重新加载旧参数时，不应再恢复已删除的档位。
            using(var restoredHardware=new HardwareService(path+"-hardware",new HardwareTestFactory()))
            {
                var restored=new AppContext(path);restored.BindHardware(restoredHardware);
                Complete(()=>restored.InitParam,root);
                Assert(restored.Condition!.StationConditions[0].LivCondition!.CurrentRange?.RangeId==equivalent.Id,"目录未加载前不应猜测档位。");
                Complete(restoredHardware.InitializeAsync,root);
                Assert(restored.Condition.StationConditions[0].LivCondition!.CurrentRange?.RangeId==fallback.Id&&restored.HasUnsavedCondition,"硬件目录初始化后没有同步已保存参数。");
            }
            // 同一设备的配置变化同时影响所有绑定工位；默认档调整不覆盖仍有效的手动选择。
            first.Info.DeviceBindings[0]=first.Info.DeviceBindings[0] with { DeviceId=a.Id, Key="smu1" };
            context.NotifyStationConfigurationChanged(first.Id);
            edit=hardware.Devices.Single(d=>d.Id==a.Id).Copy();
            var old=edit.SourceRanges!.Entries.Single(r=>r.Role==SourceRangeRole.Current);
            var next=old with { Id="new/current/three", Value=3, ProtocolKey="THREE", IsDefault=true };
            edit.SourceRanges.Entries.Remove(old);edit.SourceRanges.Entries.Add(old with { IsDefault=false });edit.SourceRanges.Entries.Add(next);
            Complete(()=>hardware.SaveAsync(edit),root);
            Assert(first.LivCondition.CurrentRange?.RangeId==old.Id&&hidden.LivCondition!.CurrentRange?.RangeId==old.Id,"改默认档覆盖了仍有效的条件选择。");
            edit=hardware.Devices.Single(d=>d.Id==a.Id).Copy();
            edit.SourceRanges!.Entries[edit.SourceRanges.Entries.FindIndex(r=>r.Id==old.Id)]=old with { Enabled=false, IsDefault=false };
            Complete(()=>hardware.SaveAsync(edit),root);
            Assert(first.LivCondition.CurrentRange?.RangeId==next.Id&&hidden.LivCondition!.CurrentRange?.RangeId==next.Id
                &&hidden.EaCondition!.CurrentRangeSelection?.RangeId==next.Id,"禁用档位没有更新全部工位与 EA。");
            edit=hardware.Devices.Single(d=>d.Id==a.Id).Copy();edit.SourceRanges!.Entries.Clear();
            Complete(()=>hardware.SaveAsync(edit),root);
            Assert(SourceRangeSelections.Enumerate(first).Concat(SourceRangeSelections.Enumerate(hidden)).All(r=>r.Selection is null)
                &&page.CurrentRanges.Count==0&&page.SelectedCurrentRange is null&&first.EaCondition.EaCurrentRange=="", "空配置仍残留旧量程。");
            Complete(()=>context.SaveAsync(),root);
            var persisted=JsonConvert.DeserializeObject<ProcessCondition>(File.ReadAllText(path))!;
            Assert(SourceRangeSelections.Enumerate(persisted.StationConditions[0]).All(r=>r.Selection is null),"清空的档位没有保存。");
        });
    }
}
