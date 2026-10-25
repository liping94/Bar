using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using BarChip.Flow;

namespace BarChip.View.Services;

/// <summary>只在界面层解析图标，失败不影响 Action 发现及执行。</summary>
public sealed class FlowActionIcon
{
   private static readonly ConditionalWeakTable<FlowActionDescriptor, FlowActionIcon> Cache = new();
   public Geometry? Geometry { get; }
   public ImageSource? Image { get; }
   public string? Warning { get; }
   public bool HasImage => Image is not null;
   private FlowActionIcon(Geometry? geometry, ImageSource? image = null, string? warning = null)
   { Geometry = geometry; Image = image; Warning = warning; }

   private static Geometry Parse(string data)
   {
      var geometry = System.Windows.Media.Geometry.Parse(data);
      if (geometry.Bounds.IsEmpty || geometry.Bounds.Width <= 0 || geometry.Bounds.Height <= 0)
         throw new FormatException("图标路径没有可见面积。");
      geometry.Freeze();
      return geometry;
   }
   public static FlowActionIcon Generic { get; } = new(Parse("M2,2 H16 V16 H2 Z M6,6 H12 V12 H6 Z"));
   public static FlowActionIcon Start { get; } = new(Parse("M4,2 L16,9 4,16 Z"));
   public static FlowActionIcon End { get; } = new(Parse("M3,3 H15 V15 H3 Z"));
   public static FlowActionIcon For(FlowActionDescriptor? descriptor) => descriptor is null ? Generic : Cache.GetValue(descriptor, Resolve);

   private static FlowActionIcon Resolve(FlowActionDescriptor descriptor)
   {
      var metadata = descriptor.Metadata;
      try
      {
         if (!string.IsNullOrWhiteSpace(metadata.IconGeometry)) return new(Parse(metadata.IconGeometry));
         if (!string.IsNullOrWhiteSpace(metadata.IconResource))
         {
            using var stream = descriptor.ActionType.Assembly.GetManifestResourceStream(metadata.IconResource)
                ?? throw new FileNotFoundException($"找不到嵌入图片：{metadata.IconResource}");
            var decoder = new PngBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            var bitmap = decoder.Frames[0];
            bitmap.Freeze();
            return new(null, bitmap);
         }
         return metadata.Icon switch
         {
            "Clock" => new(Parse("M9,1 A8,8 0 1 1 8.99,1 Z M9,4 V9 H13")),
            "Log" => new(Parse("M3,1 H12 L16,5 V17 H3 Z M12,1 V5 H16 M6,8 H13 M6,11 H13 M6,14 H11")),
            "Liv" => new(Parse("M4 8V6a2 2 0 0 1 2-2h2M16 4h2a2 2 0 0 1 2 2v2M20 16v2a2 2 0 0 1-2 2h-2M8 20H6a2 2 0 0 1-2-2v-2M3 12h18")),
            "Osa" => new FlowActionIcon(Parse("M4 8V6a2 2 0 0 1 2-2h2M16 4h2a2 2 0 0 1 2 2v2M20 16v2a2 2 0 0 1-2 2h-2M8 20H6a2 2 0 0 1-2-2v-2M3 12h1.5l1-4 1.5 8 1.5-6 1.5 3 1.5-2 1.5 4 1.5-5 1.5 6 1.5-4 1.5 2 1.5-1H21")),
            "Monitor" => new FlowActionIcon(Parse("M4 8V6a2 2 0 0 1 2-2h2M16 4h2a2 2 0 0 1 2 2v2M20 16v2a2 2 0 0 1-2 2h-2M8 20H6a2 2 0 0 1-2-2v-2M5 16c2-6 5-8 8-8s5 3 7 7M16 12l4 3-1 4")),
            "Ea" => new FlowActionIcon(Parse("M1,3 H15 V13 H1 Z M4,6 A1.5,1.5 0 1 1 3.99,6 Z M8,6 A1.5,1.5 0 1 1 7.99,6 Z M12,6 A1.5,1.5 0 1 1 11.99,6 Z M4,10 A1.5,1.5 0 1 1 3.99,10 Z M8,10 A1.5,1.5 0 1 1 7.99,10 Z M12,10 A1.5,1.5 0 1 1 11.99,10 Z")),
            "IrVr" => new FlowActionIcon(Parse("M1,3 H15 V13 H1 Z M3,5 H13 M3,8 H13 M3,11 H13 M7,3 V13")),
            "GradeCharge"=>new FlowActionIcon(Parse("M1,3 H15 V13 H1 Z M4,8 L7,11 L12,5")),
            "Action" or "" or null => Generic,
            _ => new(Generic.Geometry, warning: $"未识别内置图标“{metadata.Icon}”，已使用通用图标。")
         };
      }
      catch (Exception ex) when (ex is IOException or FormatException or ArgumentException or NotSupportedException or InvalidOperationException)
      { return new(Generic.Geometry, warning: $"图标加载失败，已使用通用图标：{ex.Message}"); }
   }
}
