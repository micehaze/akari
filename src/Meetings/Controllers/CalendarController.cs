using Meetings.Data.Repositories;
using Meetings.Models;
using Meetings.Models.ViewModels;
using Meetings.Services;
using Microsoft.AspNetCore.Mvc;

namespace Meetings.Controllers;

public class CalendarController : Controller
{
    private readonly IMeetingRepository _meetings;
    public CalendarController(IMeetingRepository meetings) => _meetings = meetings;

    public async Task<IActionResult> Index() =>
        View(new CalendarViewModel { Upcoming = await _meetings.UpcomingAsync(6, HttpContext.SelectedCountry()) });

    /// <summary>Мероприятия месяца из таблицы Meetings, новое мероприятие появляется здесь сразу.</summary>
    [HttpGet]
    public async Task<IActionResult> Events(int year, int month, string? category)
    {
        if (year is < 2000 or > 2100 || month is < 1 or > 12) return BadRequest();
        var from = new DateTime(year, month, 1);
        var items = await _meetings.InRangeAsync(from, from.AddMonths(1), category, HttpContext.SelectedCountry());
        return Json(items.Select(m =>
        {
            var c = Categories.Find(m.Category);
            return new
            {
                id = m.Id, title = m.Title, day = m.EventDate.Day, time = m.EventDate.ToString("HH:mm"),
                location = m.Location, category = c.Short, slug = c.Slug, color = c.Color,
                url = Url.Action("Details", "Meeting", new { id = m.Id }),
            };
        }));
    }
}
