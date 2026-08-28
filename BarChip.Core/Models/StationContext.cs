namespace BarChip.Core.Models;

public class StationContext
{
   private readonly Dictionary<string, object?> _items = new(StringComparer.OrdinalIgnoreCase);

   public IReadOnlyDictionary<string, object?> Items => _items;

   public void SetValue(string key, object? value)
   {
      if (string.IsNullOrWhiteSpace(key))
      {
         throw new ArgumentException("上下文键不能为空。", nameof(key));
      }

      _items[key] = value;
   }

   public bool TryGetValue<T>(string key, out T? value)
   {
      if (_items.TryGetValue(key, out var raw) && raw is T typedValue)
      {
         value = typedValue;
         return true;
      }

      value = default;
      return false;
   }

   public bool RemoveValue(string key)
   {
      if (string.IsNullOrWhiteSpace(key))
      {
         throw new ArgumentException("上下文键不能为空。", nameof(key));
      }

      return _items.Remove(key);
   }

   public void Clear()
   {
      _items.Clear();
   }
}

