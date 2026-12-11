using Meetings.Data.Repositories;
using Meetings.Services;
using Microsoft.AspNetCore.Mvc;

namespace Meetings.Controllers;

public class PostController : Controller
{
    private readonly IPostRepository _posts;
    public PostController(IPostRepository posts) => _posts = posts;

    public async Task<IActionResult> Details(int id)
    {
        var post = await _posts.GetByIdAsync(id);
        // Запланированная публикация видна только автору.
        if (post is null || (post.CreatedAt > AppClock.Now && post.AuthorId != User.GetId())) return NotFound();
        return View(post);
    }
}
