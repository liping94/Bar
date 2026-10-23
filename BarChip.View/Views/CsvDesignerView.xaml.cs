using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using BarChip.View.ViewModels;

namespace BarChip.View.Views;

public partial class CsvDesignerView : UserControl
{
    private Point _dragStart;
    private CsvFieldEditor? _dragField;
    private IInputElement? _previousFocus;
    private CsvDesignerViewModel? Model => DataContext as CsvDesignerViewModel;
    public CsvDesignerView() => InitializeComponent();
    private void ContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is CsvDesignerViewModel old) PropertyChangedEventManager.RemoveHandler(old, ModelChanged, "");
        if (e.NewValue is CsvDesignerViewModel model) PropertyChangedEventManager.AddHandler(model, ModelChanged, "");
    }
    private void ModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CsvDesignerViewModel.IsPreviewOpen))
        {
            if (Model?.IsPreviewOpen == true) { _previousFocus = Keyboard.FocusedElement; Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => PreviewContent.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)))); }
            else Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => { if (_previousFocus is UIElement { IsVisible: true, IsEnabled: true } element) element.Focus(); else OpenPreviewButton.Focus(); }));
        }
        if (e.PropertyName == nameof(CsvDesignerViewModel.IsConditionsOpen))
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => { if (Model?.IsConditionsOpen == true) ConditionsOverlay.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)); else OpenPreviewButton.Focus(); }));
        }
        if (e.PropertyName == nameof(CsvDesignerViewModel.IsPreviewFullscreen) && Model?.IsPreviewFullscreen == true)
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => PreviewContent.MoveFocus(new TraversalRequest(FocusNavigationDirection.First))));
    }
    private void ViewUnloaded(object sender, RoutedEventArgs e) { if (Model is { } model) { model.IsPreviewOpen = false; model.IsPreviewFullscreen = false; model.IsConditionsOpen = false; } ClearDrop(); }
    private void EditorLostFocus(object sender, KeyboardFocusChangedEventArgs e) => Model?.EndEdit();
    private void AddClicked(object sender, RoutedEventArgs e) => Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
    {
        if (Model?.SelectedField is not { } field) return;
        FieldList.ScrollIntoView(field); FieldList.UpdateLayout();
        if (FieldList.ItemContainerGenerator.ContainerFromItem(field) is ListBoxItem row) FindChild<TextBox>(row)?.Focus();
    }));
    private void GripMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: CsvFieldEditor field }) return;
        _dragStart = e.GetPosition(FieldList); _dragField = field;
        if (Model is { } model) model.SelectedField = field;
    }
    private void FieldMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed) { _dragField = null; return; }
        if (_dragField is null) return;
        var now = e.GetPosition(FieldList);
        if (Math.Abs(now.X - _dragStart.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(now.Y - _dragStart.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        var field = _dragField; _dragField = null;
        try { DragDrop.DoDragDrop(FieldList, new DataObject(typeof(CsvFieldEditor), field), DragDropEffects.Move); }
        finally { ClearDrop(); }
    }
    private ListBoxItem? RowAt(DragEventArgs e) => ItemsControl.ContainerFromElement(FieldList, e.OriginalSource as DependencyObject) as ListBoxItem;
    private void FieldDragOver(object sender, DragEventArgs e)
    {
        ClearDrop(); e.Effects = DragDropEffects.None;
        if (e.Data.GetData(typeof(CsvFieldEditor)) is not CsvFieldEditor field || Model?.Fields.Contains(field) != true) return;
        e.Handled = true; e.Effects = DragDropEffects.Move;
        if (RowAt(e)?.DataContext is CsvFieldEditor target && !ReferenceEquals(field, target)) target.IsDropTarget = true;
        if (FindChild<ScrollViewer>(FieldList) is { } scroll)
        {
            var p = e.GetPosition(FieldList); if (p.Y < 30) scroll.ScrollToVerticalOffset(scroll.VerticalOffset - 14); else if (p.Y > FieldList.ActualHeight - 30) scroll.ScrollToVerticalOffset(scroll.VerticalOffset + 14);
        }
    }
    private void FieldDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(typeof(CsvFieldEditor)) is not CsvFieldEditor field || Model is not { } model || !model.Fields.Contains(field)) return;
        var row = RowAt(e); var target = row?.DataContext as CsvFieldEditor;
        if (target is not null && !ReferenceEquals(target, field))
        {
            var from = model.Fields.IndexOf(field); var to = model.Fields.IndexOf(target);
            var after = e.GetPosition(row).Y >= row!.ActualHeight / 2;
            model.MoveField(field, to + (after ? 1 : 0) - (from < to ? 1 : 0));
            FieldList.ScrollIntoView(field);
        }
        ClearDrop(); e.Handled = true;
    }
    private void FieldDragLeave(object sender, DragEventArgs e) => ClearDrop();
    private void FieldQueryContinueDrag(object sender, QueryContinueDragEventArgs e) { if (e.EscapePressed) { e.Action = DragAction.Cancel; ClearDrop(); e.Handled = true; } }
    private void ClearDrop() { if (Model is { } model) foreach (var field in model.Fields) field.IsDropTarget = false; }
    private static T? FindChild<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++) { var child = VisualTreeHelper.GetChild(parent, i); if (child is T result) return result; if (FindChild<T>(child) is { } nested) return nested; }
        return null;
    }
}
