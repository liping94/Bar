using System.IO;
using System.Windows;
using BarChip.Language;
using BarChip.View.Services.Plots;
using HandyControl.Controls;
using HandyControl.Data;
using Microsoft.Win32;
using ScottPlot;
using ScottPlot.WPF;

namespace BarChip.View.Uc;

/// <summary>为图表右键菜单提供与屏幕布局无关的图片导出。</summary>
internal static class OperationPlotImageExport
{
   private const int ImageWidth = 1920;
   private const int ImageHeight = 1080;
   private const string ImageFilter = "PNG (*.png)|*.png|JPEG (*.jpg, *.jpeg)|*.jpg;*.jpeg|BMP (*.bmp)|*.bmp" +
      "|WebP (*.webp)|*.webp|SVG (*.svg)|*.svg";

   internal static void Attach(WpfPlot control, Func<Plot> capture)
   {
      if (control.Menu is not WpfPlotMenu menu) return;

      // 按原命令定位菜单项，保留 ScottPlot 的菜单顺序和其它操作。
      ReplaceAction(menu, menu.OpenSaveImageDialog,
         _ => SaveWithDialog(control, capture, menu.DefaultSaveImageFilename));
      ReplaceAction(menu, menu.OpenInNewWindow,
         plot => OpenViewer(control, plot, capture));
   }

   private static void ReplaceAction(WpfPlotMenu menu, Action<Plot> original, Action<Plot> replacement)
   {
      var index = menu.ContextMenuItems.FindIndex(item => item.OnInvoke == original);
      if (index < 0) return;
      menu.ContextMenuItems[index] = new ContextMenuItem { Label = menu.ContextMenuItems[index].Label, OnInvoke = replacement };
   }

   private static void SaveWithDialog(WpfPlot control, Func<Plot> capture, string suggestedFileName)
   {
      var language = LangService.Instance;
      try
      {
         // 文件对话框打开期间可能继续采集，先保留点击时显示的曲线和坐标范围。
         using var imagePlot = capture();
         var dialog = new SaveFileDialog
         {
            Title = language.GetValue("UiSaveChartImage"),
            FileName = Path.ChangeExtension(suggestedFileName, null),
            AddExtension = true,
            Filter = ImageFilter
         };
         var owner = System.Windows.Window.GetWindow(control);
         if ((owner is null ? dialog.ShowDialog() : dialog.ShowDialog(owner)) == true)
            Save(imagePlot, dialog.FileName);
      }
      catch (Exception ex)
      {
         Serilog.Log.Warning(ex, "保存图表图片失败");
         Growl.Error(new GrowlInfo
         {
            Message = language.GetValue("UiSaveChartImageFailed"), Token = "HomePage", ShowDateTime = false
         });
      }
   }

   internal static void Save(Plot imagePlot, string fileName) =>
      OperationChartImageExporter.SavePlot(imagePlot, fileName, ImageWidth, ImageHeight, ImageFormats.FromFilename(fileName));

   private static void OpenViewer(WpfPlot parent, Plot plot, Func<Plot> capture)
   {
      // 保留原独立窗口与主图共享交互范围的行为，给新窗口接上同一套导出菜单。
      var previousControl = plot.PlotControl;
      var viewer = new WpfPlot();
      Attach(viewer, capture);
      try
      {
         viewer.Reset(plot);
         var window = new System.Windows.Window
         {
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Width = 600,
            Height = 400,
            Title = "Interactive Plot",
            Content = viewer
         };
         window.ShowDialog();
      }
      finally
      {
         plot.PlotControl = previousControl;
         parent.Refresh();
      }
   }
}
