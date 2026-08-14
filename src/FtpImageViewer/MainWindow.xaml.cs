using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using FtpImageViewer.Models;
using FtpImageViewer.ViewModels;
using Wpf.Ui;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace FtpImageViewer;

public partial class MainWindow : FluentWindow
{
    private bool _imageAIsActive = true;
    private readonly SnackbarService _snackbarService = new();
    private Point _favoriteDragStartPoint;

    private MainViewModel ViewModel => (MainViewModel)DataContext;

    public MainWindow()
    {
        InitializeComponent();
        _snackbarService.SetSnackbarPresenter(RootSnackbarPresenter);
        ViewModel.PropertyChanged += ViewModel_PropertyChanged;
        ViewModel.NotificationRequested += ViewModel_NotificationRequested;
        ViewModel.ThemeChanged += ViewModel_ThemeChanged;
        ImageScrollViewer.SizeChanged += (_, _) => RecomputeFitScale();
        Loaded += async (_, _) => await ViewModel.InitializeAsync();
    }

    private void ViewModel_NotificationRequested(string title, string message, bool isError)
    {
        _snackbarService.Show(
            title,
            message,
            isError ? ControlAppearance.Danger : ControlAppearance.Success,
            icon: new SymbolIcon(isError ? SymbolRegular.ErrorCircle24 : SymbolRegular.CheckmarkCircle24),
            timeout: TimeSpan.FromSeconds(isError ? 4 : 2.5));
    }

    private static void ViewModel_ThemeChanged(AppThemeMode mode)
    {
        ApplicationThemeManager.Apply(
            mode == AppThemeMode.Dark ? ApplicationTheme.Dark : ApplicationTheme.Light,
            WindowBackdropType.None,
            updateAccent: true);
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.CurrentImage))
        {
            CrossfadeTo(ViewModel.CurrentImage);
            RecomputeFitScale();
        }
        else if (e.PropertyName == nameof(MainViewModel.RotationDegrees))
        {
            RecomputeFitScale();
        }
    }

    /// <summary>
    /// Computes the scale that makes the current image fit the ScrollViewer's actual viewport —
    /// the counterpart, on the view side, to ViewModel.EffectiveZoomScale. Needed because the
    /// Image controls use Stretch="None" (see MainWindow.xaml): a ScrollViewer gives its content
    /// unconstrained measure space, so Stretch="Uniform" alone can't "fit" anything inside one.
    /// </summary>
    private void RecomputeFitScale()
    {
        if (ViewModel.CurrentImage is not { } image || ImageScrollViewer.ActualWidth <= 0 || ImageScrollViewer.ActualHeight <= 0)
        {
            return;
        }

        const double imageMargin = 40; // Image.Margin="20" in MainWindow.xaml, applied on every side.
        var availableWidth = Math.Max(1, ImageScrollViewer.ActualWidth - imageMargin);
        var availableHeight = Math.Max(1, ImageScrollViewer.ActualHeight - imageMargin);

        double imageWidth = image.PixelWidth;
        double imageHeight = image.PixelHeight;
        if (ViewModel.RotationDegrees is 90 or 270)
        {
            (imageWidth, imageHeight) = (imageHeight, imageWidth);
        }

        if (imageWidth <= 0 || imageHeight <= 0)
        {
            return;
        }

        ViewModel.CurrentFitScale = Math.Min(availableWidth / imageWidth, availableHeight / imageHeight);
    }

    /// <summary>
    /// Smoothly dissolves between the two overlapping Image controls instead of a hard swap,
    /// so slideshow/manual navigation reads as a continuous transition rather than a flicker.
    /// </summary>
    private void CrossfadeTo(BitmapImage? image)
    {
        var incoming = _imageAIsActive ? ImageB : ImageA;
        var outgoing = _imageAIsActive ? ImageA : ImageB;

        incoming.Source = image;

        var easing = new QuadraticEase { EasingMode = EasingMode.EaseInOut };
        var duration = TimeSpan.FromMilliseconds(350);

        incoming.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, duration) { EasingFunction = easing });
        outgoing.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, duration) { EasingFunction = easing });

        _imageAIsActive = !_imageAIsActive;
    }

    private void EntriesListView_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (EntriesListView.SelectedItem is FtpEntry entry)
        {
            ViewModel.OpenEntryCommand.Execute(entry);
        }
    }

    private void EntryTile_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: FtpEntry entry })
        {
            ViewModel.OpenEntryCommand.Execute(entry);
        }
    }

    private void FilmstripListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (FilmstripListBox.SelectedItem is FtpEntry entry)
        {
            ViewModel.JumpToImageCommand.Execute(entry);
        }

        // Reset immediately so clicking the same thumbnail again still raises SelectionChanged
        // next time. The filmstrip's highlight is driven by CurrentImageName via
        // SameNameToBrushConverter, not by ListBox selection state, so there's no selection to
        // preserve here — this re-entrant call just no-ops since SelectedItem is already null.
        FilmstripListBox.SelectedIndex = -1;
    }

    private void RenameTextBox_KeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Enter:
                ViewModel.ConfirmRenameCurrentImageCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.Escape:
                ViewModel.CancelRenameCurrentImageCommand.Execute(null);
                e.Handled = true;
                break;
        }
    }

    private async void DeleteConnectionButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: ConnectionProfile profile })
        {
            return;
        }

        var confirm = new Wpf.Ui.Controls.MessageBox
        {
            Title = "Delete connection?",
            Content = $"Remove '{profile.Name}' and any favorites saved under it? This can't be undone.",
            PrimaryButtonText = "Delete",
            CloseButtonText = "Cancel",
        };

        var result = await confirm.ShowDialogAsync();
        if (result == Wpf.Ui.Controls.MessageBoxResult.Primary)
        {
            await ViewModel.DeleteConnectionCommand.ExecuteAsync(profile);
        }
    }

    private async void ClearAllConnectionsButton_Click(object sender, RoutedEventArgs e)
    {
        var confirm = new Wpf.Ui.Controls.MessageBox
        {
            Title = "Clear all saved connections?",
            Content = "This removes every saved connection and any securely-stored passwords. This can't be undone.",
            PrimaryButtonText = "Clear all",
            CloseButtonText = "Cancel",
        };

        var result = await confirm.ShowDialogAsync();
        if (result == Wpf.Ui.Controls.MessageBoxResult.Primary)
        {
            await ViewModel.ClearAllConnectionsCommand.ExecuteAsync(null);
        }
    }

    private async void BatchDeleteButton_Click(object sender, RoutedEventArgs e)
    {
        if (!await ConfirmDeleteAsync($"Delete {ViewModel.SelectedEntries.Count} selected item(s)? This can't be undone."))
        {
            return;
        }

        await ViewModel.BatchDeleteCommand.ExecuteAsync(null);
    }

    private async void DeleteCurrentImageButton_Click(object sender, RoutedEventArgs e)
    {
        if (!await ConfirmDeleteAsync($"Delete '{ViewModel.CurrentImageName}'? This can't be undone."))
        {
            return;
        }

        await ViewModel.DeleteCurrentImageCommand.ExecuteAsync(null);
    }

    /// <summary>Gates on the "confirm before delete" setting — skips the dialog entirely when off.</summary>
    private async Task<bool> ConfirmDeleteAsync(string message)
    {
        if (!ViewModel.ConfirmBeforeDelete)
        {
            return true;
        }

        var confirm = new Wpf.Ui.Controls.MessageBox
        {
            Title = "Delete?",
            Content = message,
            PrimaryButtonText = "Delete",
            CloseButtonText = "Cancel",
        };

        var result = await confirm.ShowDialogAsync();
        return result == Wpf.Ui.Controls.MessageBoxResult.Primary;
    }

    private void FavoriteFolderItem_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _favoriteDragStartPoint = e.GetPosition(null);
    }

    private void FavoriteFolderItem_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || sender is not FrameworkElement { DataContext: FavoriteItem item } element)
        {
            return;
        }

        var diff = _favoriteDragStartPoint - e.GetPosition(null);
        if (Math.Abs(diff.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(diff.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        DragDrop.DoDragDrop(element, item, DragDropEffects.Move);
    }

    private async void FavoriteFolderItem_Drop(object sender, DragEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: FavoriteItem targetItem }
            || e.Data.GetData(typeof(FavoriteItem)) is not FavoriteItem draggedItem
            || ReferenceEquals(draggedItem, targetItem))
        {
            return;
        }

        var oldIndex = ViewModel.FavoriteFolders.IndexOf(draggedItem);
        var newIndex = ViewModel.FavoriteFolders.IndexOf(targetItem);
        if (oldIndex >= 0 && newIndex >= 0)
        {
            await ViewModel.MoveFavoriteFolderAsync(oldIndex, newIndex);
        }
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (!ViewModel.IsViewerOpen)
        {
            // Outside the viewer, don't hijack keys while the user is typing in a text field
            // (e.g. editing a connection or a search box).
            return;
        }

        if (ViewModel.IsRenamingCurrentImage)
        {
            // The rename TextBox owns its own keys (see RenameTextBox_KeyDown for Enter/Escape) —
            // don't let arrow keys navigate images out from under the user while they're typing.
            return;
        }

        switch (e.Key)
        {
            case Key.Right:
                if (ViewModel.NextImageCommand.CanExecute(null))
                {
                    ViewModel.NextImageCommand.Execute(null);
                }
                e.Handled = true;
                break;
            case Key.Left:
                if (ViewModel.PreviousImageCommand.CanExecute(null))
                {
                    ViewModel.PreviousImageCommand.Execute(null);
                }
                e.Handled = true;
                break;
            case Key.Escape:
                ViewModel.CloseViewerCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.Space:
                ViewModel.ToggleSlideshowCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.Add:
            case Key.OemPlus:
                if (ViewModel.ZoomInCommand.CanExecute(null))
                {
                    ViewModel.ZoomInCommand.Execute(null);
                }
                e.Handled = true;
                break;
            case Key.Subtract:
            case Key.OemMinus:
                if (ViewModel.ZoomOutCommand.CanExecute(null))
                {
                    ViewModel.ZoomOutCommand.Execute(null);
                }
                e.Handled = true;
                break;
            case Key.D0:
            case Key.NumPad0:
                ViewModel.SetFitToWindowCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.R:
                ViewModel.RotateImageCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.Delete:
                DeleteCurrentImageButton_Click(sender, e);
                e.Handled = true;
                break;
        }
    }
}
