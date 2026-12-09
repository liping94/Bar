using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace BarChip.View.Uc;

/// <summary>向 ViewModel 传递字段拖放追加请求。</summary>
public sealed record PathFieldDropRequest(string FieldKey, int SegmentIndex);

/// <summary>向 ViewModel 传递在指定间隙新建文件夹并插入字段的请求。</summary>
public sealed record PathGapFieldDropRequest(string FieldKey, int InsertAt);

/// <summary>向 ViewModel 传递文件夹拖拽/键盘重排请求。</summary>
public sealed record PathFolderMoveRequest(int FromIndex, int ToIndex);

/// <summary>路径面包屑的字段拖放、文件夹排序、单击选中、键盘操作及文本模式提交行为。</summary>
public static class PathBreadcrumbDrag
{
    private const string FieldFormat = "BarChip.Path.Field";
    private const string FolderFormat = "BarChip.Path.Folder";

    private static readonly DependencyProperty DragOriginProperty = DependencyProperty.RegisterAttached(
        "DragOrigin", typeof(Point?), typeof(PathBreadcrumbDrag));

    private static readonly DependencyPropertyKey IsDragOverPropertyKey = DependencyProperty.RegisterAttachedReadOnly(
        "IsDragOver", typeof(bool), typeof(PathBreadcrumbDrag), new PropertyMetadata(false));

    public static readonly DependencyProperty IsDragOverProperty = IsDragOverPropertyKey.DependencyProperty;

    public static readonly DependencyProperty FieldKeyProperty = DependencyProperty.RegisterAttached(
        "FieldKey", typeof(string), typeof(PathBreadcrumbDrag), new PropertyMetadata(null, OnFieldKeyChanged));

    public static readonly DependencyProperty DoubleClickInsertCommandProperty = DependencyProperty.RegisterAttached(
        "DoubleClickInsertCommand", typeof(ICommand), typeof(PathBreadcrumbDrag), new PropertyMetadata(null, OnDoubleClickInsertChanged));

    public static readonly DependencyProperty SegmentIndexProperty = DependencyProperty.RegisterAttached(
        "SegmentIndex", typeof(int?), typeof(PathBreadcrumbDrag), new PropertyMetadata(null));

    public static readonly DependencyProperty IsDraggableFolderProperty = DependencyProperty.RegisterAttached(
        "IsDraggableFolder", typeof(bool), typeof(PathBreadcrumbDrag), new PropertyMetadata(false, OnDraggableFolderChanged));

    public static readonly DependencyProperty SelectCommandProperty = DependencyProperty.RegisterAttached(
        "SelectCommand", typeof(ICommand), typeof(PathBreadcrumbDrag), new PropertyMetadata(null, OnSelectCommandChanged));

    public static readonly DependencyProperty DeleteFolderCommandProperty = DependencyProperty.RegisterAttached(
        "DeleteFolderCommand", typeof(ICommand), typeof(PathBreadcrumbDrag), new PropertyMetadata(null, OnKeyActionChanged));

    public static readonly DependencyProperty MoveFolderCommandProperty = DependencyProperty.RegisterAttached(
        "MoveFolderCommand", typeof(ICommand), typeof(PathBreadcrumbDrag), new PropertyMetadata(null, OnDropTargetChanged));

    public static readonly DependencyProperty DropFieldCommandProperty = DependencyProperty.RegisterAttached(
        "DropFieldCommand", typeof(ICommand), typeof(PathBreadcrumbDrag), new PropertyMetadata(null, OnDropTargetChanged));

    public static readonly DependencyProperty GapIndexProperty = DependencyProperty.RegisterAttached(
        "GapIndex", typeof(int?), typeof(PathBreadcrumbDrag), new PropertyMetadata(null));

    public static readonly DependencyProperty GapDropFieldCommandProperty = DependencyProperty.RegisterAttached(
        "GapDropFieldCommand", typeof(ICommand), typeof(PathBreadcrumbDrag), new PropertyMetadata(null, OnGapDropChanged));

    public static readonly DependencyProperty TextCommitCommandProperty = DependencyProperty.RegisterAttached(
        "TextCommitCommand", typeof(ICommand), typeof(PathBreadcrumbDrag), new PropertyMetadata(null, OnTextCommitChanged));

    public static bool GetIsDragOver(DependencyObject target) => (bool)target.GetValue(IsDragOverProperty);

    public static string? GetFieldKey(DependencyObject target) => (string?)target.GetValue(FieldKeyProperty);
    public static void SetFieldKey(DependencyObject target, string? value) => target.SetValue(FieldKeyProperty, value);

    public static ICommand? GetDoubleClickInsertCommand(DependencyObject target) => (ICommand?)target.GetValue(DoubleClickInsertCommandProperty);
    public static void SetDoubleClickInsertCommand(DependencyObject target, ICommand? value) => target.SetValue(DoubleClickInsertCommandProperty, value);

    public static int? GetSegmentIndex(DependencyObject target) => (int?)target.GetValue(SegmentIndexProperty);
    public static void SetSegmentIndex(DependencyObject target, int? value) => target.SetValue(SegmentIndexProperty, value);

    public static bool GetIsDraggableFolder(DependencyObject target) => (bool)target.GetValue(IsDraggableFolderProperty);
    public static void SetIsDraggableFolder(DependencyObject target, bool value) => target.SetValue(IsDraggableFolderProperty, value);

    public static ICommand? GetSelectCommand(DependencyObject target) => (ICommand?)target.GetValue(SelectCommandProperty);
    public static void SetSelectCommand(DependencyObject target, ICommand? value) => target.SetValue(SelectCommandProperty, value);

    public static ICommand? GetDeleteFolderCommand(DependencyObject target) => (ICommand?)target.GetValue(DeleteFolderCommandProperty);
    public static void SetDeleteFolderCommand(DependencyObject target, ICommand? value) => target.SetValue(DeleteFolderCommandProperty, value);

    public static ICommand? GetMoveFolderCommand(DependencyObject target) => (ICommand?)target.GetValue(MoveFolderCommandProperty);
    public static void SetMoveFolderCommand(DependencyObject target, ICommand? value) => target.SetValue(MoveFolderCommandProperty, value);

    public static ICommand? GetDropFieldCommand(DependencyObject target) => (ICommand?)target.GetValue(DropFieldCommandProperty);
    public static void SetDropFieldCommand(DependencyObject target, ICommand? value) => target.SetValue(DropFieldCommandProperty, value);

    public static int? GetGapIndex(DependencyObject target) => (int?)target.GetValue(GapIndexProperty);
    public static void SetGapIndex(DependencyObject target, int? value) => target.SetValue(GapIndexProperty, value);

    public static ICommand? GetGapDropFieldCommand(DependencyObject target) => (ICommand?)target.GetValue(GapDropFieldCommandProperty);
    public static void SetGapDropFieldCommand(DependencyObject target, ICommand? value) => target.SetValue(GapDropFieldCommandProperty, value);

    public static ICommand? GetTextCommitCommand(DependencyObject target) => (ICommand?)target.GetValue(TextCommitCommandProperty);
    public static void SetTextCommitCommand(DependencyObject target, ICommand? value) => target.SetValue(TextCommitCommandProperty, value);

    private static void OnFieldKeyChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        if (sender is not FrameworkElement el) return;
        el.PreviewMouseLeftButtonDown -= RecordOrigin;
        el.PreviewMouseMove -= StartFieldDrag;
        if (args.NewValue is not string) return;
        el.PreviewMouseLeftButtonDown += RecordOrigin;
        el.PreviewMouseMove += StartFieldDrag;
    }

    private static void OnDoubleClickInsertChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        if (sender is not FrameworkElement el) return;
        el.PreviewMouseLeftButtonDown -= InsertOnDoubleClick;
        if (args.NewValue is ICommand) el.PreviewMouseLeftButtonDown += InsertOnDoubleClick;
    }

    private static void InsertOnDoubleClick(object sender, MouseButtonEventArgs args)
    {
        if (args.ClickCount != 2 || sender is not FrameworkElement el) return;
        if (args.OriginalSource is DependencyObject orig && IsFromButton(orig, el)) return;
        if (GetFieldKey(el) is not { Length: > 0 } key) return;
        if (GetDoubleClickInsertCommand(el) is { } cmd && cmd.CanExecute(key))
        {
            el.ClearValue(DragOriginProperty);
            cmd.Execute(key);
            args.Handled = true;
        }
    }

    private static void OnDraggableFolderChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        if (sender is not FrameworkElement el) return;
        el.PreviewMouseLeftButtonDown -= RecordOrigin;
        el.PreviewMouseMove -= StartFolderDrag;
        if (args.NewValue is not true) return;
        el.PreviewMouseLeftButtonDown += RecordOrigin;
        el.PreviewMouseMove += StartFolderDrag;
    }

    private static void OnSelectCommandChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        if (sender is not FrameworkElement el) return;
        el.MouseLeftButtonUp -= SelectOnClick;
        if (args.NewValue is ICommand) el.MouseLeftButtonUp += SelectOnClick;
    }

    private static void SelectOnClick(object sender, MouseButtonEventArgs args)
    {
        if (sender is not FrameworkElement el) return;
        if (args.OriginalSource is DependencyObject orig && IsFromButton(orig, el)) return;
        if (GetSegmentIndex(el) is not { } idx) return;
        if (GetSelectCommand(el) is { } cmd && cmd.CanExecute(idx))
        {
            el.Focus();
            cmd.Execute(idx);
            args.Handled = true;
        }
    }

    private static void OnKeyActionChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        if (sender is not FrameworkElement el) return;
        el.PreviewKeyDown -= OnSegmentKeyDown;
        if (GetDeleteFolderCommand(el) is not null || GetMoveFolderCommand(el) is not null || GetSelectCommand(el) is not null)
            el.PreviewKeyDown += OnSegmentKeyDown;
    }

    private static void OnSegmentKeyDown(object sender, KeyEventArgs args)
    {
        if (sender is not FrameworkElement el || GetSegmentIndex(el) is not { } idx) return;
        if (args.Key is Key.Enter or Key.Space)
        {
            if (GetSelectCommand(el) is { } selectCmd && selectCmd.CanExecute(idx))
            {
                selectCmd.Execute(idx);
                args.Handled = true;
            }
            return;
        }
        if (args.Key == Key.Delete && GetDeleteFolderCommand(el) is { } delCmd && delCmd.CanExecute(idx))
        {
            delCmd.Execute(idx);
            args.Handled = true;
            return;
        }
        if ((Keyboard.Modifiers & ModifierKeys.Alt) == ModifierKeys.Alt && GetMoveFolderCommand(el) is { } moveCmd)
        {
            var actualKey = args.Key == Key.System ? args.SystemKey : args.Key;
            if (actualKey == Key.Left)
            {
                var req = new PathFolderMoveRequest(idx, idx - 1);
                if (moveCmd.CanExecute(req)) { moveCmd.Execute(req); args.Handled = true; }
            }
            else if (actualKey == Key.Right)
            {
                var req = new PathFolderMoveRequest(idx, idx + 1);
                if (moveCmd.CanExecute(req)) { moveCmd.Execute(req); args.Handled = true; }
            }
        }
    }

    private static void RecordOrigin(object sender, MouseButtonEventArgs args)
    {
        if (sender is not FrameworkElement el) return;
        if (args.OriginalSource is DependencyObject orig && IsFromButton(orig, el)) return;
        el.SetValue(DragOriginProperty, args.GetPosition(el));
    }

    private static void StartFieldDrag(object sender, MouseEventArgs args)
    {
        if (!TryBeginDrag(sender, args, out var el)) return;
        if (GetFieldKey(el) is not { Length: > 0 } key) return;
        DragDrop.DoDragDrop(el, new DataObject(FieldFormat, key), DragDropEffects.Copy);
    }

    private static void StartFolderDrag(object sender, MouseEventArgs args)
    {
        if (!TryBeginDrag(sender, args, out var el)) return;
        if (!GetIsDraggableFolder(el) || GetSegmentIndex(el) is not { } idx) return;
        DragDrop.DoDragDrop(el, new DataObject(FolderFormat, idx), DragDropEffects.Move);
    }

    private static bool TryBeginDrag(object sender, MouseEventArgs args, out FrameworkElement el)
    {
        el = (FrameworkElement)sender;
        if (args.LeftButton != MouseButtonState.Pressed)
        {
            el.ClearValue(DragOriginProperty);
            return false;
        }
        if (el.GetValue(DragOriginProperty) is not Point origin) return false;
        var pos = args.GetPosition(el);
        if (Math.Abs(pos.X - origin.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(pos.Y - origin.Y) < SystemParameters.MinimumVerticalDragDistance)
            return false;
        el.ClearValue(DragOriginProperty);
        return true;
    }

    private static void OnDropTargetChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        OnKeyActionChanged(sender, args);
        if (sender is not FrameworkElement target) return;
        target.DragOver -= OnSegmentDragOver;
        target.DragLeave -= ClearDragOver;
        target.Drop -= OnSegmentDrop;
        var enabled = GetDropFieldCommand(target) is not null || GetMoveFolderCommand(target) is not null;
        target.AllowDrop = enabled;
        if (!enabled) return;
        target.DragOver += OnSegmentDragOver;
        target.DragLeave += ClearDragOver;
        target.Drop += OnSegmentDrop;
    }

    private static void OnSegmentDragOver(object sender, DragEventArgs args)
    {
        var target = (FrameworkElement)sender;
        var accepted = false;
        var effect = DragDropEffects.None;

        if (GetSegmentIndex(target) is { } segIdx)
        {
            if (args.Data.GetDataPresent(FieldFormat) && args.Data.GetData(FieldFormat) is string fieldKey)
            {
                var req = new PathFieldDropRequest(fieldKey, segIdx);
                if (GetDropFieldCommand(target)?.CanExecute(req) == true)
                {
                    accepted = true;
                    effect = DragDropEffects.Copy;
                }
            }
            else if (args.Data.GetDataPresent(FolderFormat) && args.Data.GetData(FolderFormat) is int fromIdx)
            {
                var req = new PathFolderMoveRequest(fromIdx, segIdx);
                if (GetMoveFolderCommand(target)?.CanExecute(req) == true)
                {
                    accepted = true;
                    effect = DragDropEffects.Move;
                }
            }
        }

        target.SetValue(IsDragOverPropertyKey, accepted);
        args.Effects = effect;
        args.Handled = true;
    }

    private static void OnSegmentDrop(object sender, DragEventArgs args)
    {
        var target = (FrameworkElement)sender;
        target.ClearValue(IsDragOverPropertyKey);
        if (GetSegmentIndex(target) is { } segIdx)
        {
            if (args.Data.GetDataPresent(FieldFormat) && args.Data.GetData(FieldFormat) is string fieldKey)
            {
                var req = new PathFieldDropRequest(fieldKey, segIdx);
                var cmd = GetDropFieldCommand(target);
                if (cmd?.CanExecute(req) == true) cmd.Execute(req);
            }
            else if (args.Data.GetDataPresent(FolderFormat) && args.Data.GetData(FolderFormat) is int fromIdx)
            {
                var req = new PathFolderMoveRequest(fromIdx, segIdx);
                var cmd = GetMoveFolderCommand(target);
                if (cmd?.CanExecute(req) == true) cmd.Execute(req);
            }
        }
        args.Handled = true;
    }

    private static void OnGapDropChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        if (sender is not FrameworkElement target) return;
        target.DragOver -= OnGapDragOver;
        target.DragLeave -= ClearDragOver;
        target.Drop -= OnGapDrop;
        target.AllowDrop = args.NewValue is ICommand;
        if (!target.AllowDrop) return;
        target.DragOver += OnGapDragOver;
        target.DragLeave += ClearDragOver;
        target.Drop += OnGapDrop;
    }

    private static void OnGapDragOver(object sender, DragEventArgs args)
    {
        var target = (FrameworkElement)sender;
        var accepted = false;
        if (GetGapIndex(target) is { } gapIdx
            && args.Data.GetDataPresent(FieldFormat) && args.Data.GetData(FieldFormat) is string fieldKey)
        {
            var req = new PathGapFieldDropRequest(fieldKey, gapIdx);
            accepted = GetGapDropFieldCommand(target)?.CanExecute(req) == true;
        }
        target.SetValue(IsDragOverPropertyKey, accepted);
        args.Effects = accepted ? DragDropEffects.Copy : DragDropEffects.None;
        args.Handled = true;
    }

    private static void OnGapDrop(object sender, DragEventArgs args)
    {
        var target = (FrameworkElement)sender;
        target.ClearValue(IsDragOverPropertyKey);
        if (GetGapIndex(target) is { } gapIdx
            && args.Data.GetDataPresent(FieldFormat) && args.Data.GetData(FieldFormat) is string fieldKey)
        {
            var req = new PathGapFieldDropRequest(fieldKey, gapIdx);
            var cmd = GetGapDropFieldCommand(target);
            if (cmd?.CanExecute(req) == true) cmd.Execute(req);
        }
        args.Handled = true;
    }

    private static void ClearDragOver(object sender, DragEventArgs args)
        => ((FrameworkElement)sender).ClearValue(IsDragOverPropertyKey);

    private static void OnTextCommitChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        if (sender is not TextBox box) return;
        box.PreviewKeyDown -= CommitOnEnter;
        box.LostKeyboardFocus -= CommitOnBlur;
        if (args.NewValue is not ICommand) return;
        box.PreviewKeyDown += CommitOnEnter;
        box.LostKeyboardFocus += CommitOnBlur;
    }

    private static void CommitOnEnter(object sender, KeyEventArgs args)
    {
        if (args.Key != Key.Enter || sender is not TextBox box) return;
        var cmd = GetTextCommitCommand(box);
        if (cmd?.CanExecute(box.Text) == true)
            cmd.Execute(box.Text);
        args.Handled = true;
    }

    private static void CommitOnBlur(object sender, KeyboardFocusChangedEventArgs args)
    {
        if (sender is not TextBox box || !box.IsVisible) return;
        var cmd = GetTextCommitCommand(box);
        if (cmd?.CanExecute(box.Text) == true)
            cmd.Execute(box.Text);
    }

    private static bool IsFromButton(DependencyObject? current, DependencyObject stopAt)
    {
        while (current is not null && current != stopAt)
        {
            if (current is ButtonBase) return true;
            current = current switch
            {
                FrameworkContentElement content => content.Parent,
                Visual or System.Windows.Media.Media3D.Visual3D => VisualTreeHelper.GetParent(current),
                _ => LogicalTreeHelper.GetParent(current)
            };
        }
        return false;
    }
}
