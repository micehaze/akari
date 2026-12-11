using Meetings.Data.Repositories;
using Meetings.Models;
using Meetings.Models.ViewModels;
using Meetings.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Meetings.Controllers;

public class MeetingController : Controller
{
    private readonly IMeetingRepository _meetings;
    private readonly IRegistrationRepository _registrations;
    private readonly IFavoriteRepository _favorites;

    public MeetingController(IMeetingRepository meetings, IRegistrationRepository registrations, IFavoriteRepository favorites)
    {
        _meetings = meetings; _registrations = registrations; _favorites = favorites;
    }

    public async Task<IActionResult> Index(string? category, string? q) => View(new MeetingCatalogViewModel
    {
        Meetings = await _meetings.SearchUpcomingAsync(category, q, HttpContext.SelectedCountry()), Category = category, Search = q,
    });

    public async Task<IActionResult> Details(int id)
    {
        var meeting = await _meetings.GetByIdAsync(id);
        if (meeting is null) return NotFound();
        var userId = User.GetId();
        return View(new MeetingDetailsViewModel
        {
            Meeting = meeting,
            IsRegistered = userId is int uid && await _registrations.IsRegisteredAsync(uid, id),
            IsFavorite = userId is int fid && await _favorites.IsFavoriteAsync(fid, id),
            IsOwner = userId == meeting.OrganizerId,
        });
    }

    [HttpPost, Authorize]
    public async Task<IActionResult> Register(int id)
    {
        var meeting = await _meetings.GetByIdAsync(id);
        if (meeting is null) return NotFound();
        if (meeting.IsPast) return Reply(id, false, "Это мероприятие уже прошло.", await _registrations.CountAsync(id), false);

        var created = await _registrations.RegisterAsync(User.RequireId(), id);
        return Reply(id, true, created ? "Вы записаны!" : "Вы уже записаны.", await _registrations.CountAsync(id), true);
    }

    [HttpPost, Authorize]
    public async Task<IActionResult> Cancel(int id)
    {
        var meeting = await _meetings.GetByIdAsync(id);
        if (meeting is null) return NotFound();
        if (meeting.IsPast) return Reply(id, false, "Прошедшее мероприятие отменить нельзя.", await _registrations.CountAsync(id), true);

        await _registrations.CancelAsync(User.RequireId(), id);
        return Reply(id, true, "Запись отменена.", await _registrations.CountAsync(id), false);
    }

    /// <summary>JSON для jQuery AJAX; без JavaScript та же форма работает через редирект.</summary>
    private IActionResult Reply(int id, bool ok, string message, int count, bool registered)
    {
        if (Request.Headers.XRequestedWith == "XMLHttpRequest")
            return ok ? Json(new { ok, message, count, registered }) : BadRequest(new { ok, message, count, registered });
        TempData[ok ? "Ok" : "Error"] = message;
        return RedirectToAction(nameof(Details), new { id });
    }
}
