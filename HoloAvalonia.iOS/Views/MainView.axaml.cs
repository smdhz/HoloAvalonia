using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Notifications;
using Avalonia.Controls.Platform;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using HoloAvalonia.Models;
using HoloAvalonia.Services;
using System;
using System.Collections.ObjectModel;
using System.Linq;
using Foundation;
using UIKit;

namespace HoloAvalonia.Views;

public partial class MainView : UserControl
{
    private readonly HololiveService? _hololiveService;
    private readonly UtilityService? _utilityService;
    private WindowNotificationManager? _notificationManager;
    private DateTimeOffset _lastContextRequest = DateTimeOffset.MinValue;
    private readonly ObservableCollection<MemberVisibilityOption> _filterOptions = [];
    private IInsetsManager? _insetsManager;

    /// <summary>
    /// Initializes the main view.
    /// </summary>
    public MainView()
    {
        InitializeComponent();
        FilterList.ItemsSource = _filterOptions;
    }

    /// <summary>
    /// Initializes the main view with injected service and data context.
    /// </summary>
    /// <param name="hololiveService">The schedule service bound to the view.</param>
    /// <param name="utilityService">The utility service used for in-app notifications.</param>
    public MainView(HololiveService hololiveService, UtilityService utilityService) : this()
    {
        _hololiveService = hololiveService;
        _utilityService = utilityService;
        DataContext = hololiveService;
    }

    /// <summary>
    /// Hooks up safe-area padding and foreground resume once attached.
    /// </summary>
    /// <param name="e">Visual tree attachment event arguments.</param>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        var topLevel = TopLevel.GetTopLevel(this);
        _insetsManager = topLevel?.InsetsManager;
        if (_insetsManager is not null)
        {
            _insetsManager.SafeAreaChanged += InsetsManager_SafeAreaChanged;
            Padding = _insetsManager.SafeAreaPadding;
        }

        if (topLevel is not null && _notificationManager is null)
        {
            _notificationManager = new WindowNotificationManager(topLevel)
            {
                Position = NotificationPosition.TopCenter,
                MaxItems = 2,
                Margin = new Thickness(0, Padding.Top, 0, 0)
            };
        }

        if (_utilityService is not null)
        {
            _utilityService.NotificationSender = UtilityService_NotificationPublished;
        }

        if (Application.Current?.TryGetFeature<IActivatableLifetime>() is { } activatable)
        {
            activatable.Activated += Lifetime_Activated;
        }
    }

    /// <summary>
    /// Keeps content clear of the notch and home indicator.
    /// </summary>
    /// <param name="sender">The event sender.</param>
    /// <param name="e">Safe area change arguments.</param>
    private void InsetsManager_SafeAreaChanged(object? sender, SafeAreaChangedArgs e)
    {
        Padding = e.SafeAreaPadding;
        if (_notificationManager is not null)
        {
            _notificationManager.Margin = new Thickness(0, e.SafeAreaPadding.Top, 0, 0);
        }
    }

    /// <summary>
    /// Displays a notification raised by <see cref="UtilityService"/>.
    /// </summary>
    /// <param name="e">Notification payload.</param>
    private void UtilityService_NotificationPublished(UtilityService.UtilityNotificationEventArgs e)
    {
        Dispatcher.UIThread.Post(() =>
            _notificationManager?.Show(new Notification(
                e.Title,
                e.Message,
                e.Type,
                e.Expiration,
                e.OnClick,
                e.OnClose)));
    }

    /// <summary>
    /// Records a long-press menu request so the release does not also open the stream.
    /// </summary>
    /// <param name="sender">The stream card.</param>
    /// <param name="e">Context request arguments.</param>
    private void StreamCard_ContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        _lastContextRequest = DateTimeOffset.Now;
    }

    /// <summary>
    /// Reloads and reconnects after the app returns from the background.
    /// </summary>
    /// <param name="sender">The event sender.</param>
    /// <param name="e">Activation event arguments.</param>
    private void Lifetime_Activated(object? sender, ActivatedEventArgs e)
    {
        if (e.Kind == ActivationKind.Background)
        {
            _ = _hololiveService?.ResumeAsync();
        }
    }

    /// <summary>
    /// Reloads the schedule on pull-to-refresh.
    /// </summary>
    /// <param name="sender">The event sender.</param>
    /// <param name="e">Refresh request arguments.</param>
    private async void Refresher_RefreshRequested(object? sender, RefreshRequestedEventArgs e)
    {
        var deferral = e.GetDeferral();
        try
        {
            if (_hololiveService is not null)
                await _hololiveService.ResumeAsync();
        }
        finally
        {
            deferral.Complete();
        }
    }

    /// <summary>
    /// Opens the stream directly via UIKit; Avalonia's iOS launcher fails silently.
    /// </summary>
    /// <param name="sender">The clicked stream link.</param>
    /// <param name="e">Button click event arguments.</param>
    private void StreamLink_Click(object? sender, RoutedEventArgs e)
    {
        if (DateTimeOffset.Now - _lastContextRequest < TimeSpan.FromSeconds(1))
            return;

        if (sender is not Control { DataContext: HololiveScheduleModel item }
            || NSUrl.FromString(item.StreamUrl) is not { } url)
            return;

        UIApplication.SharedApplication.OpenUrl(url, new UIApplicationOpenUrlOptions(), null);
    }

    /// <summary>
    /// Opens the member filter panel with current visibility state.
    /// </summary>
    /// <param name="sender">The event sender.</param>
    /// <param name="e">Button click event arguments.</param>
    private void FilterButton_Click(object? sender, RoutedEventArgs e)
    {
        if (_hololiveService is null)
            return;

        var hiddenMembers = _hololiveService.GetHiddenMembers();

        _filterOptions.Clear();
        foreach (var member in _hololiveService.GetKnownMembers())
        {
            _filterOptions.Add(new MemberVisibilityOption
            {
                MemberName = member,
                MemberIcon = _hololiveService.GetMemberIcon(member),
                DisplayName = member,
                IsVisible = !hiddenMembers.Contains(member)
            });
        }

        SetFilterPanelVisible(true);
    }

    /// <summary>
    /// Closes the member filter panel without applying changes.
    /// </summary>
    /// <param name="sender">The event sender.</param>
    /// <param name="e">Button click event arguments.</param>
    private void FilterCancelButton_Click(object? sender, RoutedEventArgs e)
    {
        SetFilterPanelVisible(false);
    }

    /// <summary>
    /// Saves the selected member visibility state and closes the panel.
    /// </summary>
    /// <param name="sender">The event sender.</param>
    /// <param name="e">Button click event arguments.</param>
    private async void FilterSaveButton_Click(object? sender, RoutedEventArgs e)
    {
        SetFilterPanelVisible(false);

        if (_hololiveService is null)
            return;

        var hiddenMembers = _filterOptions
            .Where(x => !x.IsVisible)
            .Select(x => x.MemberName)
            .ToList();

        await _hololiveService.SaveHiddenMembersAsync(hiddenMembers);
    }

    /// <summary>
    /// Shows or hides the filter panel, hiding the floating button while it is open.
    /// </summary>
    /// <param name="visible">Whether the panel is shown.</param>
    private void SetFilterPanelVisible(bool visible)
    {
        FilterOverlay.IsVisible = visible;
        FilterButton.IsVisible = !visible;
    }
}
