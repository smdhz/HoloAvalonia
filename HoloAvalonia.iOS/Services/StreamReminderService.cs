using Avalonia.Controls.Notifications;
using Foundation;
using HoloAvalonia.Models;
using System;
using System.Threading.Tasks;
using UIKit;
using UserNotifications;

namespace HoloAvalonia.Services;

/// <summary>
/// Schedules local iOS notifications shortly before a stream starts.
/// </summary>
public class StreamReminderService : IScheduleReminder
{
    private static readonly TimeSpan LeadTime = TimeSpan.FromMinutes(10);
    private const string StreamUrlKey = "StreamUrl";

    private readonly UtilityService _utilityService;
    private readonly ReminderDelegate _delegate = new();

    /// <summary>
    /// Initializes the service and registers the notification delegate.
    /// </summary>
    /// <param name="utilityService">Notification sink for user feedback.</param>
    public StreamReminderService(UtilityService utilityService)
    {
        _utilityService = utilityService;
        UNUserNotificationCenter.Current.Delegate = _delegate;
    }

    /// <summary>
    /// Schedules a reminder ten minutes before the stream; replaces any earlier one for the same item.
    /// </summary>
    /// <param name="item">Schedule item to remind about.</param>
    public async Task ScheduleAsync(HololiveScheduleModel item)
    {
        var delay = item.StartDt - LeadTime - DateTimeOffset.Now;
        if (delay <= TimeSpan.Zero)
        {
            return;
        }

        var center = UNUserNotificationCenter.Current;
        var (granted, _) = await center.RequestAuthorizationAsync(
            UNAuthorizationOptions.Alert | UNAuthorizationOptions.Sound);
        if (!granted)
        {
            _utilityService.PublishNotification(
                "Notifications are disabled; no reminder was set.",
                "Reminder",
                NotificationType.Warning,
                TimeSpan.FromSeconds(4));
            return;
        }

        var content = new UNMutableNotificationContent
        {
            Title = $"{item.DisplayMemberName} starts in 10 minutes",
            Body = item.StreamTitle,
            Sound = UNNotificationSound.Default,
            UserInfo = NSDictionary.FromObjectAndKey(new NSString(item.StreamUrl), new NSString(StreamUrlKey))
        };
        var trigger = UNTimeIntervalNotificationTrigger.CreateTrigger(delay.TotalSeconds, false);
        var request = UNNotificationRequest.FromIdentifier($"stream-{item.Id:D}", content, trigger);
        await center.AddNotificationRequestAsync(request);

        _utilityService.PublishNotification(
            $"Reminder set for {item.LocalStartDt - LeadTime:MM-dd HH:mm}.",
            "Reminder",
            NotificationType.Information,
            TimeSpan.FromSeconds(3));
    }

    /// <summary>
    /// Shows reminders while the app is in the foreground and opens the stream when tapped.
    /// </summary>
    private sealed class ReminderDelegate : UNUserNotificationCenterDelegate
    {
        public override void WillPresentNotification(
            UNUserNotificationCenter center,
            UNNotification notification,
            Action<UNNotificationPresentationOptions> completionHandler) =>
            completionHandler(UNNotificationPresentationOptions.Banner
                | UNNotificationPresentationOptions.List
                | UNNotificationPresentationOptions.Sound);

        public override void DidReceiveNotificationResponse(
            UNUserNotificationCenter center,
            UNNotificationResponse response,
            Action completionHandler)
        {
            if (response.IsDefaultAction
                && response.Notification.Request.Content.UserInfo[StreamUrlKey] is NSString urlText
                && NSUrl.FromString(urlText) is { } url)
            {
                UIApplication.SharedApplication.OpenUrl(url, new UIApplicationOpenUrlOptions(), null);
            }

            completionHandler();
        }
    }
}
