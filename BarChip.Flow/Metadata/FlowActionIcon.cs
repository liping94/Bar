using FlowEngine;

namespace BarChip.Flow.Metadata;

/// <summary>提供内置动作图标的路径数据，并按动作声明选择图标来源。</summary>
public static class FlowActionIcon
{
   public const string GenericGeometry = "M2,2 H16 V16 H2 Z M6,6 H12 V12 H6 Z";
   public const string StartGeometry = "M4,2 L16,9 4,16 Z";
   public const string EndGeometry = "M3,3 H15 V15 H3 Z";

   /// <summary>依次选择自定义矢量路径、PNG 资源名称和内置图标。</summary>
   /// <returns>路径数据或 Action 程序集中的嵌入资源名称。</returns>
   public static (string Source, bool IsEmbeddedResource) Resolve(FlowActionAttribute metadata)
   {
      if (!string.IsNullOrWhiteSpace(metadata.IconGeometry))
         return (metadata.IconGeometry, false);
      if (!string.IsNullOrWhiteSpace(metadata.IconResource))
         return (metadata.IconResource, true);

      var geometry = metadata.Icon switch
      {
         "Clock" => "M9,1 A8,8 0 1 1 8.99,1 Z M9,4 V9 H13",
         "Wait" => "M9,1 A8,8 0 1 1 8.99,1 Z M6,5 V13 M12,5 V13",
         "Publish" => "M2,8 H16 M10,2 L16,8 L10,14 M2,3 V13",
         "Condition" => "M9,1 L17,9 L9,17 L1,9 Z M7,6 Q7,3 10,5 Q12,7 9,9 V11 M9,13 V14",
         "Log" => "M3,1 H12 L16,5 V17 H3 Z M12,1 V5 H16 M6,8 H13 M6,11 H13 M6,14 H11",
         "Liv" => "M4 8V6a2 2 0 0 1 2-2h2M16 4h2a2 2 0 0 1 2 2v2M20 16v2a2 2 0 0 1-2 2h-2M8 20H6a2 2 0 0 1-2-2v-2M3 12h18",
         "Osa" => "M4 8V6a2 2 0 0 1 2-2h2M16 4h2a2 2 0 0 1 2 2v2M20 16v2a2 2 0 0 1-2 2h-2M8 20H6a2 2 0 0 1-2-2v-2M3 12h1.5l1-4 1.5 8 1.5-6 1.5 3 1.5-2 1.5 4 1.5-5 1.5 6 1.5-4 1.5 2 1.5-1H21",
         "Monitor" => "M4 8V6a2 2 0 0 1 2-2h2M16 4h2a2 2 0 0 1 2 2v2M20 16v2a2 2 0 0 1-2 2h-2M8 20H6a2 2 0 0 1-2-2v-2M5 16c2-6 5-8 8-8s5 3 7 7M16 12l4 3-1 4",
         "Ea" => "M1,3 H15 V13 H1 Z M4,6 A1.5,1.5 0 1 1 3.99,6 Z M8,6 A1.5,1.5 0 1 1 7.99,6 Z M12,6 A1.5,1.5 0 1 1 11.99,6 Z M4,10 A1.5,1.5 0 1 1 3.99,10 Z M8,10 A1.5,1.5 0 1 1 7.99,10 Z M12,10 A1.5,1.5 0 1 1 11.99,10 Z",
         "IrVr" => "M1,3 H15 V13 H1 Z M3,5 H13 M3,8 H13 M3,11 H13 M7,3 V13",
         "GradeCharge" => "M1,3 H15 V13 H1 Z M4,8 L7,11 L12,5",
         "CsvExport" => "M3,2 H10 L13,5 V14 H3 Z M8,6 V11 M6,9 L8,11 L10,9",
         "SourceData" => "M1,3 H15 V13 H1 Z M3,5 h1.5 v1.5 h-1.5 z M6,6 h1.5 v1.5 h-1.5 z M4,9 h1.5 v1.5 h-1.5 z M7,10 h1.5 v1.5 h-1.5 z M10,8 H13 M11.5,6.5 L13,8 L11.5,9.5",
         "Mes" => "M1,3 H15 V13 H1 Z M4,6 A3.5,1.5 0 0,0 11,6 A3.5,1.5 0 0,0 4,6 Z M4,6 V10 A3.5,1.5 0 0,0 11,10 V6 M13,11 V6 M11.5,7.5 L13,6 L14.5,7.5",
         "Calc" => "M0,80 L10,75 L20,78 L30,60 L40,65 L50,50 L60,55 L70,40 L80,45 L90,30 L100,35 M0,20 L100,20 M0,40 L100,40 M0,60 L100,60 M0,80 L100,80",
         "Soa" => "M0,100 C20,100 30,98 40,85 C45,75 48,60 50,50 C52,40 55,25 60,15 C70,2 80,0 100,0",
         "Angle" => "M10,50 C40,48 60,35 90,20 M10,50 C40,52 60,65 90,80 M10,50 m-3,0 a3,3 0 1,0 6,0 a3,3 0 1,0 -6,0",
         "FirstChip" => "M50,10 V90 M10,50 H90 M50,50 m-8,0 a8,8 0 1,0 16,0 a8,8 0 1,0 -16,0 M50,50 m-3,0 a3,3 0 1,0 6,0 a3,3 0 1,0 -6,0",
         "OCr" => "M20,30 H180 V70 H20 Z M20,50 H180 M20,30 L15,25 M180,30 L185,25 M20,70 L15,75 M180,70 L185,75",
         _ => GenericGeometry
      };
      return (geometry, false);
   }
}
