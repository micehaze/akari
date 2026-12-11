using Meetings.Data.Repositories;
using Meetings.Models;
using Meetings.Models.ViewModels;
using Meetings.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Meetings.Controllers;

/// <summary>
/// Админка: сообщества, статьи «Культуры», факты дня, теги и роли пользователей.
/// Доступна только роли Admin.
/// </summary>
[Authorize(Roles = Roles.Admin)]
public class AdminController : Controller
{
    private const string DefaultCommunityCover = "/images/covers/c1.svg";
    private const string DefaultArticleCover = "/images/culture/a1.svg";
    private readonly IStatsRepository _stats;
    private readonly ICommunityRepository _communities;
    private readonly ICultureRepository _culture;
    private readonly IDailyFactRepository _facts;
    private readonly ITagRepository _tags;
    private readonly IUserRepository _users;
    private readonly IImageUploadService _uploads;
    private readonly IPasswordService _passwords;

    public AdminController(IStatsRepository stats, ICommunityRepository communities, ICultureRepository culture,
        IDailyFactRepository facts, ITagRepository tags, IUserRepository users, IImageUploadService uploads, IPasswordService passwords)
    {
        _stats = stats; _communities = communities; _culture = culture; _facts = facts;
        _tags = tags; _users = users; _uploads = uploads; _passwords = passwords;
    }

    public async Task<IActionResult> Index() => View(new AdminIndexViewModel { Stats = await _stats.GetAsync() });

    // ---------- Сообщества ----------

    public async Task<IActionResult> Communities() => View(await _communities.SearchAsync(null, null, null));

    [HttpGet]
    public IActionResult CreateCommunity() => View("CommunityForm", new CommunityFormViewModel());

    [HttpPost]
    public async Task<IActionResult> CreateCommunity(CommunityFormViewModel model)
    {
        ValidateCommunity(model);
        var cover = await SaveImageAsync(model.Cover, "communities", nameof(model.Cover));
        if (!ModelState.IsValid) { _uploads.Delete(cover); return View("CommunityForm", model); }
        var id = await _communities.CreateAsync(ToCommunity(model, cover ?? DefaultCommunityCover));
        TempData["Ok"] = "Сообщество создано.";
        return RedirectToAction("Details", "Community", new { id });
    }

    [HttpGet]
    public async Task<IActionResult> EditCommunity(int id)
    {
        var c = await _communities.GetByIdAsync(id);
        if (c is null) return NotFound();
        return View("CommunityForm", new CommunityFormViewModel
        {
            Id = c.Id, Name = c.Name, Category = c.Category, Country = c.Country, ShortDescription = c.ShortDescription,
            Description = c.Description, CurrentCoverUrl = c.CoverImageUrl,
        });
    }

    [HttpPost]
    public async Task<IActionResult> EditCommunity(int id, CommunityFormViewModel model)
    {
        var existing = await _communities.GetByIdAsync(id);
        if (existing is null) return NotFound();
        model.Id = id;
        model.CurrentCoverUrl = existing.CoverImageUrl;
        ValidateCommunity(model);
        var cover = await SaveImageAsync(model.Cover, "communities", nameof(model.Cover));
        if (!ModelState.IsValid) { _uploads.Delete(cover); return View("CommunityForm", model); }
        var community = ToCommunity(model, cover ?? existing.CoverImageUrl);
        community.Id = id;
        await _communities.UpdateAsync(community);
        if (cover is not null) _uploads.Delete(existing.CoverImageUrl);
        TempData["Ok"] = "Сообщество сохранено.";
        return RedirectToAction(nameof(Communities));
    }

    [HttpPost]
    public async Task<IActionResult> DeleteCommunity(int id)
    {
        var existing = await _communities.GetByIdAsync(id);
        if (existing is null) return NotFound();
        if (await _communities.DeleteAsync(id))
        {
            _uploads.Delete(existing.CoverImageUrl);
            TempData["Ok"] = $"Сообщество «{existing.Name}» удалено.";
        }
        else TempData["Error"] = "У сообщества есть мероприятия. Сначала их должны удалить организаторы.";
        return RedirectToAction(nameof(Communities));
    }

    private void ValidateCommunity(CommunityFormViewModel model)
    {
        if (!Categories.IsValid(model.Category)) ModelState.AddModelError(nameof(model.Category), "Выберите категорию из списка.");
        if (!Countries.IsValid(model.Country)) ModelState.AddModelError(nameof(model.Country), "Выберите страну из списка.");
    }

    private static Community ToCommunity(CommunityFormViewModel f, string cover) => new()
    {
        Name = f.Name.Trim(), Category = f.Category, Country = f.Country, ShortDescription = f.ShortDescription.Trim(),
        Description = f.Description.Trim(), CoverImageUrl = cover,
    };

    // ---------- Статьи «Культуры» ----------

    public async Task<IActionResult> Articles() => View(await _culture.ListAsync(null, null));

    [HttpGet]
    public IActionResult CreateArticle() => View("ArticleForm", new ArticleFormViewModel());

    [HttpPost]
    public async Task<IActionResult> CreateArticle(ArticleFormViewModel model)
    {
        ValidateArticle(model);
        var cover = await SaveImageAsync(model.Cover, "culture", nameof(model.Cover));
        if (!ModelState.IsValid) { _uploads.Delete(cover); return View("ArticleForm", model); }
        var id = await _culture.CreateAsync(ToArticle(model, cover ?? DefaultArticleCover));
        TempData["Ok"] = "Статья опубликована.";
        return RedirectToAction("Details", "Culture", new { id });
    }

    [HttpGet]
    public async Task<IActionResult> EditArticle(int id)
    {
        var a = await _culture.GetByIdAsync(id);
        if (a is null) return NotFound();
        return View("ArticleForm", new ArticleFormViewModel
        {
            Id = a.Id, Title = a.Title, Category = a.Category, Country = a.Country, Content = a.Content, CurrentCoverUrl = a.CoverImageUrl,
        });
    }

    [HttpPost]
    public async Task<IActionResult> EditArticle(int id, ArticleFormViewModel model)
    {
        var existing = await _culture.GetByIdAsync(id);
        if (existing is null) return NotFound();
        model.Id = id;
        model.CurrentCoverUrl = existing.CoverImageUrl;
        ValidateArticle(model);
        var cover = await SaveImageAsync(model.Cover, "culture", nameof(model.Cover));
        if (!ModelState.IsValid) { _uploads.Delete(cover); return View("ArticleForm", model); }
        var article = ToArticle(model, cover ?? existing.CoverImageUrl);
        article.Id = id;
        await _culture.UpdateAsync(article);
        if (cover is not null) _uploads.Delete(existing.CoverImageUrl);
        TempData["Ok"] = "Статья сохранена.";
        return RedirectToAction(nameof(Articles));
    }

    [HttpPost]
    public async Task<IActionResult> DeleteArticle(int id)
    {
        var existing = await _culture.GetByIdAsync(id);
        if (existing is null) return NotFound();
        await _culture.DeleteAsync(id);
        _uploads.Delete(existing.CoverImageUrl);
        TempData["Ok"] = "Статья удалена.";
        return RedirectToAction(nameof(Articles));
    }

    private void ValidateArticle(ArticleFormViewModel model)
    {
        if (!Categories.CultureSections.Contains(model.Category)) ModelState.AddModelError(nameof(model.Category), "Выберите рубрику из списка.");
        if (!Countries.IsValid(model.Country)) ModelState.AddModelError(nameof(model.Country), "Выберите страну из списка.");
    }

    private static CultureArticle ToArticle(ArticleFormViewModel f, string cover) => new()
    {
        Title = f.Title.Trim(), Category = f.Category, Country = f.Country, Content = f.Content.Trim(), CoverImageUrl = cover,
    };

    // ---------- Факты дня ----------

    public async Task<IActionResult> Facts() => View(await _facts.ListAsync());

    [HttpGet]
    public IActionResult CreateFact() => View("FactForm", new FactFormViewModel());

    [HttpPost]
    public async Task<IActionResult> CreateFact(FactFormViewModel model)
    {
        var image = await SaveImageAsync(model.Image, "facts", nameof(model.Image));
        if (!ModelState.IsValid) { _uploads.Delete(image); return View("FactForm", model); }
        await _facts.CreateAsync(new DailyFact { Title = model.Title.Trim(), Content = model.Content.Trim(), Category = model.Category.Trim(), ImageUrl = image });
        TempData["Ok"] = "Факт добавлен. Он появится на главной, когда до него дойдёт очередь.";
        return RedirectToAction(nameof(Facts));
    }

    [HttpGet]
    public async Task<IActionResult> EditFact(int id)
    {
        var f = await _facts.GetByIdAsync(id);
        if (f is null) return NotFound();
        return View("FactForm", new FactFormViewModel
        {
            Id = f.Id, Title = f.Title, Content = f.Content, Category = f.Category, CurrentImageUrl = f.ImageUrl,
        });
    }

    [HttpPost]
    public async Task<IActionResult> EditFact(int id, FactFormViewModel model)
    {
        var existing = await _facts.GetByIdAsync(id);
        if (existing is null) return NotFound();
        model.Id = id;
        model.CurrentImageUrl = existing.ImageUrl;
        var image = await SaveImageAsync(model.Image, "facts", nameof(model.Image));
        if (!ModelState.IsValid) { _uploads.Delete(image); return View("FactForm", model); }
        await _facts.UpdateAsync(new DailyFact
        {
            Id = id, Title = model.Title.Trim(), Content = model.Content.Trim(), Category = model.Category.Trim(),
            ImageUrl = image ?? existing.ImageUrl,
        });
        if (image is not null) _uploads.Delete(existing.ImageUrl);
        TempData["Ok"] = "Факт сохранён.";
        return RedirectToAction(nameof(Facts));
    }

    [HttpPost]
    public async Task<IActionResult> DeleteFact(int id)
    {
        var existing = await _facts.GetByIdAsync(id);
        if (existing is null) return NotFound();
        await _facts.DeleteAsync(id);
        _uploads.Delete(existing.ImageUrl);
        TempData["Ok"] = "Факт удалён.";
        return RedirectToAction(nameof(Facts));
    }

    // ---------- Теги ----------

    public async Task<IActionResult> Tags() => View(await _tags.AllAsync());

    [HttpPost]
    public async Task<IActionResult> CreateTag(string? name)
    {
        var parsed = Tag.ParseNames(name).FirstOrDefault();
        if (parsed is null) TempData["Error"] = "Тег: от 2 до 30 символов, без знака |.";
        else if (await _tags.CreateAsync(parsed)) TempData["Ok"] = $"Тег «{parsed}» добавлен.";
        else TempData["Error"] = "Такой тег уже есть.";
        return RedirectToAction(nameof(Tags));
    }

    [HttpPost]
    public async Task<IActionResult> DeleteTag(int id)
    {
        await _tags.DeleteAsync(id);
        TempData["Ok"] = "Тег удалён и снят со всех мероприятий.";
        return RedirectToAction(nameof(Tags));
    }

    // ---------- Пользователи ----------

    public async Task<IActionResult> Users(string? q) =>
        View(new AdminUsersViewModel { Users = await _users.ListAsync(q), Search = q });

    /// <summary>Новая роль начинает действовать, когда пользователь войдёт заново.</summary>
    [HttpPost]
    public async Task<IActionResult> SetRole(int id, string role)
    {
        if (!Roles.All.Contains(role)) return BadRequest();
        if (id == User.RequireId()) TempData["Error"] = "Свою роль изменить нельзя: так можно случайно потерять доступ к админке.";
        else
        {
            await _users.SetRoleAsync(id, role);
            TempData["Ok"] = $"Роль изменена на «{Roles.Label(role)}». Она заработает после повторного входа пользователя.";
        }
        return RedirectToAction(nameof(Users));
    }

    /// <summary>Временный пароль для пользователя, который забыл свой и не создал код восстановления.</summary>
    [HttpPost]
    public async Task<IActionResult> ResetPassword(int id)
    {
        var user = (await _users.ListAsync(null)).FirstOrDefault(u => u.Id == id);
        if (user is null) return NotFound();
        if (id == User.RequireId()) { TempData["Error"] = "Свой пароль меняйте в настройках аккаунта."; return RedirectToAction(nameof(Users)); }
        var temp = RecoveryCodes.Generate();
        await _users.UpdatePasswordAsync(id, _passwords.Hash(temp));
        TempData["TempPassword"] = $"{user.Username}: {temp}";
        return RedirectToAction(nameof(Users));
    }

    private async Task<string?> SaveImageAsync(IFormFile? file, string folder, string field)
    {
        if (file is null || !ModelState.IsValid) return null;
        var result = await _uploads.SaveAsync(file, folder);
        if (result.Url is null) ModelState.AddModelError(field, result.Error!);
        return result.Url;
    }
}
