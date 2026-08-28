using System.Linq.Expressions;
using CsvHelper.Configuration;

namespace FileModule;

public sealed class DynamicClassMap<T> : ClassMap<T>
{
   public DynamicClassMap(IEnumerable<ColumnConfig> configs)
   {
      foreach (var config in configs)
      {
         //动态构建表达式树:p=>(object)p.Customer.Address.City
         var expression = GetMemberExpression<T>(config.Property);
         //利用Csv的泛型Map
         var memberMap = Map(expression);
         //设置表头
         memberMap.Name(config.Header);
         //处理格式化
         if (!string.IsNullOrEmpty(config.Format))
            memberMap.TypeConverterOption.Format(config.Format);
      }
   }

   private Expression<Func<TData, object>> GetMemberExpression<TData>(string path)
   {
      var parameter = Expression.Parameter(typeof(TData), "p");
      Expression body = parameter;
      //递归构建属性访问链 p.Customer.Address.City
      foreach (var member in path.Split(new[] { '.' }, StringSplitOptions.RemoveEmptyEntries))
      {
         body = Expression.PropertyOrField(body, member);
      }
      //统一转换为object 供csvhelper使用
      //内部访问过程依旧是强类型逻辑
      var conversion = Expression.Convert(body, typeof(object));
      return Expression.Lambda<Func<TData, object>>(conversion, parameter);
   }
}