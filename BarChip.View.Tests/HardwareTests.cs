using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using BarChip.View.Models;
using BarChip.View.Services;
using BarChip.View.ViewModels;
using BarChip.View.Views;
using Instrument.Interfaces;

namespace BarChip.View.Tests;

internal static partial class Program
{
   private static HardwareInfo ValidHardware(string name = "测试源表") => new()
   {
      Name = name, Model = "Keithley 2602B",
      Lan = new LanHardwareSettings { IpAddress = "127.0.0.1", Port = "5025" }
   };

   private static void TestHardwarePersistence()
   {
      WithParameterFile(path =>
      {
         using var service = new HardwareService(path, new HardwareTestFactory());
         var root = new Grid();
         var page = new HardwareViewModel(service);
         Complete(() => page.LoadedCommand.ExecuteAsync(null), root);
         Assert(service.Devices.Count == 0 && page.Devices.Count == 0, "无配置时不得生成示例设备。");
         var item = page.AddDevice(HardwareKind.SourceMeter, "源表 A");
         item.Draft.Model = "Keithley 2602B";
         item.Draft.Lan.IpAddress = "192.168.1.10"; item.Draft.Lan.Port = "5025";
         item.Draft.Serial.PortName = "COM7"; item.Draft.Serial.BaudRate = 115200;
         Complete(async () => Assert(await page.SaveDeviceAsync(item), "硬件首次保存失败。"), root);
         var id = item.Id;
         item.Draft.Name = "未保存的新名称";
         item.Draft.Lan.Port = "9999";
         Assert(service.Devices.Single().Name == "源表 A", "草稿污染了已保存目录。");
         var second = page.AddDevice(HardwareKind.Spectrometer, "光谱仪");
         page.CurrentDevice = item;
         Assert(item.Draft.Lan.Port == "9999", "切换设备丢失草稿。");
         page.RevertCommand.Execute(null);
         Assert(item.Draft.Lan.Port == "5025" && item.Draft.Name == "源表 A", "撤销未恢复快照。");
         item.Draft.ConnectionMode = HardwareConnectionMode.Serial;
         item.Draft.Lan.Port = "invalid"; // 非活动连接方式不参与校验，草稿仍需保留。
         Complete(async () => Assert(await page.SaveDeviceAsync(item), "有效串口配置被无关 LAN 字段阻止。"), root);
         using var restored = new HardwareService(path, new HardwareTestFactory());
         Complete(restored.InitializeAsync, root);
         Assert(restored.Devices.Single().Id == id && restored.Devices.Single().Serial.BaudRate == 115200
            && restored.Devices.Single().Lan.Port == "invalid", "重启丢失 ID 或其它连接方式的参数。");
         item.Draft.Name = "保存失败的修改";
         using (var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            Complete(async () => Assert(!await page.SaveDeviceAsync(item), "占用文件时应报告保存失败。"), root);
         Assert(item.IsDirty && service.Devices.Single().Name == "源表 A", "失败保存发布了草稿或清除了未保存状态。");
         Complete(() => page.RemoveDeviceAsync(second), root);
         Assert(page.Devices.Count == 1 && page.CurrentDevice == item, "删除其它设备改变了当前选择。");
         Complete(() => page.RemoveDeviceAsync(item), root);
         Assert(page.Devices.Count == 0 && page.CurrentDevice is null, "删除末项没有进入空状态。");
         using var empty = new HardwareService(path, new HardwareTestFactory());
         Complete(empty.InitializeAsync, root);
         Assert(empty.Devices.Count == 0, "空目录保存后被重新填充。");
         File.WriteAllText(path, "{broken");
         using var broken = new HardwareService(path, new HardwareTestFactory());
         AssertThrows<InvalidDataException>(() => Complete(broken.InitializeAsync, root));
         Assert(File.ReadAllText(path) == "{broken", "损坏配置被覆盖。");
      });
   }

   private static void TestHardwareConnections()
   {
      WithParameterFile(path =>
      {
         var root = new Grid();
         var factory = new HardwareTestFactory();
         using var service = new HardwareService(path, factory);
         var config = ValidHardware();
         Complete(async () =>
         {
            Assert(await service.SaveAsync(config), "测试配置保存失败。");
            await service.ConnectAsync(config.Id);
            Assert(service.GetRuntime(config.Id).Status == HardwareConnectionStatus.Connected, "未进入已连接状态。");
            await service.ConnectAsync(config.Id);
            Assert(factory.Created.Count == 1, "同一设备重复建立连接。");
            var rejected = false;
            try { await service.SaveAsync(config); } catch (InvalidOperationException) { rejected = true; }
            Assert(rejected, "运行中的通信配置可被覆盖。");
            await service.DisconnectAsync(config.Id);
            Assert(factory.Created.Single().Disposed, "断开未释放会话。");
         }, root);
         factory.Failure = new IOException("设备无响应");
         Complete(() => service.ConnectAsync(config.Id), root);
         Assert(service.GetRuntime(config.Id).Status == HardwareConnectionStatus.Failed
            && service.GetRuntime(config.Id).Message.Contains("设备无响应"), "失败状态缺少真实错误信息。");
         Assert(factory.Created.All(connection => connection.Disposed), "连接失败泄漏会话。");
         factory.Failure = null;
         factory.BlockOpen = new ManualResetEventSlim(false);
         factory.Started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
         Complete(async () =>
         {
            var pending = service.ConnectAsync(config.Id);
            await factory.Started.Task;
            service.CancelConnection(config.Id);
            Assert(service.GetRuntime(config.Id).IsCancelling, "驱动尚未返回时不能宣称已完成取消。");
            factory.BlockOpen.Set();
            await pending;
            Assert(service.GetRuntime(config.Id).Status == HardwareConnectionStatus.Disconnected, "取消后被迟到的成功覆盖。");
            Assert(factory.Created.All(connection => connection.Disposed), "取消后连接资源未释放。");
         }, root);
         factory.BlockOpen.Dispose(); factory.BlockOpen = null;
         config.AutoConnect = true;
         Complete(async () =>
         {
            Assert(await service.SaveAsync(config), "自动连接配置保存失败。");
            await service.ConnectOnStartupAsync();
            Assert(service.GetRuntime(config.Id).Status == HardwareConnectionStatus.Connected, "启动连接未生效。");
         }, root);
         service.Dispose();
         Assert(factory.Created.All(connection => connection.Disposed), "退出未释放连接。");
      });
   }

   private static void TestHardwareTcp()
   {
      WithParameterFile(path =>
      {
         var listener = new TcpListener(IPAddress.Loopback, 0);
         listener.Start();
         try
         {
            var config = ValidHardware();
            config.Lan.Port = ((IPEndPoint)listener.LocalEndpoint).Port.ToString();
            using var service = new HardwareService(path, new HardwareConnectionFactory());
            Complete(async () =>
            {
               Assert(await service.SaveAsync(config), "保存测试地址失败。");
               var accept = listener.AcceptTcpClientAsync();
               await service.ConnectAsync(config.Id);
               Assert(service.GetRuntime(config.Id).Status == HardwareConnectionStatus.Connected,
                  "真实 TCP 会话未建立：" + service.GetRuntime(config.Id).Message);
               using var remote = await accept.WaitAsync(TimeSpan.FromSeconds(2));
               Assert(!remote.GetStream().DataAvailable, "配置页不应自动发送输出或测量命令。");
               await service.DisconnectAsync(config.Id);
            }, new Grid());
         }
         finally { listener.Stop(); }
      });
   }

   private static void TestHardwareView()
   {
      WithParameterFile(path =>
      {
         using var service = new HardwareService(path, new HardwareTestFactory());
         var vm = new HardwareViewModel(service);
         var view = new HardwareView { DataContext = vm };
         var notifications = new StackPanel { Width = 360, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top };
         var surface = new Grid(); surface.Children.Add(view); surface.Children.Add(notifications);
         using var host = ThemeHost(surface);
         HandyControl.Controls.Growl.SetToken(notifications, "HomePage");
         Complete(() => vm.LoadedCommand.ExecuteAsync(null), view);
         var item = vm.AddDevice(HardwareKind.SourceMeter, "源表 A");
         item.Draft.Model = "Keithley 2602B";
         item.Draft.Lan.IpAddress = "192.168.1.20"; item.Draft.Lan.Port = "5025";
         var trace = PresentationTraceSources.DataBindingSource;
         using var errors = new BindingErrors();
         var previous = trace.Switch.Level;
         trace.Switch.Level = SourceLevels.Warning;
         trace.Listeners.Add(errors);
         try
         {
            Layout(view);
            TextBox FindInput(string name) => Descendants<TextBox>(view).Single(input => input.Name == name);
            Assert(FindInput("LanAddress").Text == "192.168.1.20", "LAN 模板绑定错误。");
            FindInput("LanPort").Text = "6000";
            Assert(item.Draft.Lan.Port == "6000" && item.IsDirty, "输入没有更新 MVVM 草稿。");
            var output = Environment.GetEnvironmentVariable("BAR_HARDWARE_PREVIEW_DIR");
            void Snapshot(string name)
            {
               if (string.IsNullOrWhiteSpace(output)) return;
               Directory.CreateDirectory(output);
               Render(view, Path.Combine(output, name + ".png"));
            }
            Snapshot("hardware-wpf-lan");
            var modeList = (ListBox)view.FindName("ConnectionModes");
            AssertColor(Descendants<TextBlock>(modeList).First(text => text.Text == "网口 LAN").Foreground,
               "#E8E8EA", "连接方式的深色主题文字");
            modeList.SelectedValue = HardwareConnectionMode.Serial;
            Layout(view);
            Assert(item.Draft.ConnectionMode == HardwareConnectionMode.Serial
               && !Descendants<TextBox>(view).Any(input => input.Name == "LanAddress"), "串口选择没有切换模板或残留 LAN 字段。");
            var serial = Descendants<ComboBox>(view).Single(input => input.Name == "SerialPort");
            serial.Text = "COM8";
            serial.GetBindingExpression(ComboBox.TextProperty)!.UpdateSource();
            Assert(item.Draft.Serial.PortName == "COM8", "串口编辑没有回写。");
            Snapshot("hardware-wpf-serial");
            var spectrum = vm.AddDevice(HardwareKind.Spectrometer, "光谱分析仪");
            spectrum.Draft.Model = "Yokogawa AQ6360";
            Layout(view);
            Assert(FindInput("GpibAddress").Text == "1", "GPIB 模板没有加载。");
            Snapshot("hardware-wpf-gpib");
            spectrum.Draft.ConnectionMode = HardwareConnectionMode.Vxi11;
            spectrum.Draft.Vxi.IpAddress = "192.168.6.100";
            Layout(view);
            Assert(FindInput("VxiInstrument").Text == "inst0"
               && !Descendants<TextBox>(view).Any(input => input.Name == "LanPort"), "VXI-11 不应展示原始 TCP 端口。");
            vm.CurrentDevice = item;
            Layout(view);
            Assert(item.Draft.Serial.PortName == "COM8", "切换设备丢失编辑。");
            Complete(() => vm.SaveCommand.ExecuteAsync(null), view);
            Assert(!item.IsDirty && !vm.SaveCommand.CanExecute(null), "保存后按钮状态未更新。");
            Layout(surface);
            Assert(Descendants<TextBlock>(notifications).Any(t => t.Text == "配置已保存。"), "保存成功没有通过 Growl 显示。");
            Assert(!Descendants<TextBlock>(view).Any(t => t.Text.Contains("配置已保存")), "保存成功仍占用硬件面板。");
            item.Draft.Name = "源表 A 修改";
            using (var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
               Complete(async () => Assert(!await vm.SaveDeviceAsync(item), "文件锁定时应保存失败。"), view);
            Layout(surface);
            Assert(item.IsDirty && Descendants<TextBlock>(notifications).Any(t => t.Text.Contains("保存失败")), "失败没有保留草稿或 Growl 提示。");
            item.Revert();
            Complete(() => vm.ToggleConnectionCommand.ExecuteAsync(null), view);
            Layout(view);
            Assert(!FindInput("HardwareName").IsEnabled && vm.CurrentDevice!.StatusText == "已连接", "连接后参数未锁定。");
            Snapshot("hardware-wpf-connected");
            Complete(() => vm.ToggleConnectionCommand.ExecuteAsync(null), view);
            var theme = new ThemeService(path + ".theme");
            try
            {
               Complete(() => theme.SetThemeAsync(ThemeMode.Light), view);
               Snapshot("hardware-wpf-light");
               Complete(() => theme.SetThemeAsync(ThemeMode.Dark), view);
               AssertColor(view.Background, "#181818", "硬件页主题切换");
            }
            finally { File.Delete(path + ".theme"); }
            Layout(view);
            Assert(errors.Messages.Count == 0, "硬件页面存在绑定错误：" + string.Join("\n", errors.Messages.Take(8)));
         }
         finally { HandyControl.Controls.Growl.SetToken(notifications, null); trace.Listeners.Remove(errors); trace.Switch.Level = previous; }
      });
   }

   private sealed class HardwareTestFactory : IHardwareConnectionFactory
   {
      public ConcurrentBag<HardwareTestConnection> Created { get; } = new();
      public Exception? Failure { get; set; }
      public ManualResetEventSlim? BlockOpen { get; set; }
      public TaskCompletionSource<bool>? Started { get; set; }
      public ICommunication Create(HardwareInfo configuration)
      {
         var connection = new HardwareTestConnection(() =>
         {
            Started?.TrySetResult(true);
            BlockOpen?.Wait();
            if (Failure is { } exception) throw exception;
         });
         Created.Add(connection);
         return connection;
      }
   }

   private sealed class HardwareTestConnection(Action open) : ICommunication
   {
      public bool IsConnected { get; private set; }
      public bool Disposed { get; private set; }
      public void Open() { open(); IsConnected = true; }
      public void Close() { IsConnected = false; Disposed = true; }
      public void Dispose() => Close();
      public void Write(string command) => throw new NotSupportedException();
      public string Read() => throw new NotSupportedException();
      public string Query(string command) => throw new NotSupportedException();
   }
}
