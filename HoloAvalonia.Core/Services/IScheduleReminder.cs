using System.Threading.Tasks;
using HoloAvalonia.Models;

namespace HoloAvalonia.Services;

/// <summary>
/// Platform hook that sets a reminder after a schedule item was added to the calendar.
/// </summary>
public interface IScheduleReminder
{
    /// <summary>
    /// Schedules a reminder for the given item.
    /// </summary>
    /// <param name="item">Schedule item that was added to the calendar.</param>
    Task ScheduleAsync(HololiveScheduleModel item);
}
