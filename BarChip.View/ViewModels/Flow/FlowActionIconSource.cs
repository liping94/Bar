using BarChip.Flow.Metadata;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace BarChip.View.ViewModels.Flow;

/// <summary>
/// 将流程图标转换成动作库和画布共用的 WPF 图形。
/// </summary>
public sealed class FlowActionIconSource
{
   private static readonly ConditionalWeakTable<FlowActionDescriptor, FlowActionIconSource> Cache = new();
   /// <summary>
   /// 矢量图形。
   /// </summary>
   public Geometry? Geometry { get; }
   /// <summary>
   /// 图像资源。
   /// </summary>
   public ImageSource? Image { get; }
   /// <summary>
   /// 是否配置了图像。
   /// </summary>
   public bool HasImage => Image is not null;
   /// <summary>
   /// 初始化图标的 WPF 显示数据。
   /// </summary>
   /// <param name="geometry">矢量图形。</param>
   /// <param name="image">图像资源。</param>
   private FlowActionIconSource(Geometry? geometry, ImageSource? image = null)
   { Geometry = geometry; Image = image; }

   /// <summary>
   /// 将路径数据解析为有可见面积的 WPF 图形。
   /// </summary>
   /// <param name="data">矢量路径数据。</param>
   /// <returns>从几何路径文本解析的图标。</returns>
   private static Geometry Parse(string data)
   {
      var geometry = Geometry.Parse(data);
      if (geometry.Bounds.IsEmpty || geometry.Bounds.Width <= 0 || geometry.Bounds.Height <= 0)
         throw new FormatException(Language.LangService.Instance.GetValue("UiIconPathHasNoVisibleArea"));
      geometry.Freeze();
      return geometry;
   }
   /// <summary>
   /// 通用动作图标。
   /// </summary>
   public static FlowActionIconSource Generic { get; } = new(Parse(FlowActionIcon.GenericGeometry));
   /// <summary>
   /// 开始节点图标。
   /// </summary>
   public static FlowActionIconSource Start { get; } = new(Parse(FlowActionIcon.StartGeometry));
   /// <summary>
   /// 结束节点图标。
   /// </summary>
   public static FlowActionIconSource End { get; } = new(Parse(FlowActionIcon.EndGeometry));
   /// <summary>
   /// 获取当前动作的图标，复用已解析的图形或图像。
   /// </summary>
   /// <param name="descriptor">类型或设备的元数据描述。</param>
   /// <returns>动作节点使用的图标信息。</returns>
   public static FlowActionIconSource For(FlowActionDescriptor? descriptor) => descriptor is null ? Generic : Cache.GetValue(descriptor, Load);

   /// <summary>
   /// 加载元数据选中的矢量路径或嵌入图片，失败时回退到通用图标。
   /// </summary>
   /// <param name="descriptor">类型或设备的元数据描述。</param>
   /// <returns>动作节点使用的图标信息。</returns>
   private static FlowActionIconSource Load(FlowActionDescriptor descriptor)
   {
      try
      {
         var (source, isEmbeddedResource) = FlowActionIcon.Resolve(descriptor.Metadata);
         if (!isEmbeddedResource)
            return source == FlowActionIcon.GenericGeometry ? Generic : new(Parse(source));

         using var stream = descriptor.ActionType.Assembly.GetManifestResourceStream(source)
             ?? throw new FileNotFoundException(Language.LangService.Instance.Format("UiEmbeddedImageNotFound0", source));
         var decoder = new PngBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
         var bitmap = decoder.Frames[0];
         bitmap.Freeze();
         return new(null, bitmap);
      }
      catch (Exception ex) when (ex is IOException or FormatException or ArgumentException or NotSupportedException or InvalidOperationException)
      {
         System.Diagnostics.Trace.TraceWarning("动作 {0} 的图标加载失败：{1}", descriptor.Id, ex);
         return Generic;
      }
   }
}
