using System.Diagnostics;
using System.IO;
using System.Threading;
using FileOperation;

namespace BarChip.View.ViewModels;

public partial class OperationViewModel
{
   private const string ManualDebugPreferencesKey = "OperationManualDebugSelection";
   private readonly object _manualDebugPreferencesLock = new();
   private readonly SemaphoreSlim _manualDebugPreferencesSaveGate = new(1, 1);
   private Dictionary<string, bool> _manualDebugPreferences = new(StringComparer.Ordinal);
   private Task? _manualDebugPreferencesInitialization;

   internal bool TryGetManualDebugSelection(string preferenceKey, out bool isSelected)
   {
      lock (_manualDebugPreferencesLock)
         return _manualDebugPreferences.TryGetValue(preferenceKey, out isSelected);
   }

   internal void SaveManualDebugSelection(string preferenceKey, bool isSelected)
   {
      lock (_manualDebugPreferencesLock)
         _manualDebugPreferences[preferenceKey] = isSelected;

      _ = PersistManualDebugPreferencesAsync();
   }

   private async Task LoadManualDebugPreferencesAsync()
   {
      try
      {
         var saved = await LocalStorage.Instance.GetAsync<Dictionary<string, bool>>(ManualDebugPreferencesKey);
         if (saved is null) return;

         lock (_manualDebugPreferencesLock)
            _manualDebugPreferences = new Dictionary<string, bool>(saved, StringComparer.Ordinal);
      }
      catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
      {
         Trace.TraceWarning("Could not load manual debug selections: {0}", error.Message);
      }
   }

   private async Task PersistManualDebugPreferencesAsync()
   {
      await _manualDebugPreferencesSaveGate.WaitAsync();
      try
      {
         Dictionary<string, bool> snapshot;
         lock (_manualDebugPreferencesLock)
            snapshot = new Dictionary<string, bool>(_manualDebugPreferences, StringComparer.Ordinal);

         if (!await LocalStorage.Instance.WriteAsync(ManualDebugPreferencesKey, snapshot))
            Trace.TraceWarning("Could not save manual debug selections.");
      }
      catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
      {
         Trace.TraceWarning("Could not save manual debug selections: {0}", error.Message);
      }
      finally
      {
         _manualDebugPreferencesSaveGate.Release();
      }
   }
}
