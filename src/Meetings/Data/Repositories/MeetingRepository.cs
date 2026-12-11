using Meetings.Models;
using Microsoft.Data.SqlClient;

namespace Meetings.Data.Repositories;

public interface IMeetingRepository
{
    Task<List<Meeting>> SearchUpcomingAsync(string? category, string? search, string? country);
    Task<List<Meeting>> UpcomingAsync(int count, string? country);
    Task<List<Meeting>> UpcomingByCommunityAsync(int communityId);
    Task<List<Meeting>> InRangeAsync(DateTime from, DateTime to, string? category, string? country);
    Task<List<Meeting>> ByOrganizerAsync(int organizerId);
    Task<Meeting?> GetByIdAsync(int id);
    Task<int> CreateAsync(Meeting meeting);
    Task<bool> UpdateAsync(Meeting meeting);
    Task<bool> DeleteAsync(int id, int organizerId);
    Task<bool> OrganizerActiveInCommunityAsync(int organizerId, int communityId);
    Task<List<Meeting>> FandomAsync(string? country, int? tagId);
}

public class MeetingRepository : IMeetingRepository
{
    private const string Select = @"
        SELECT m.Id, m.Title, m.Description, m.Category, m.EventDate, m.Location, m.CoverImageUrl, m.AdditionalInfo,
               m.CommunityId, m.OrganizerId, m.CreatedAt,
               c.Name AS CommunityName, c.Country AS Country, u.Username AS OrganizerName, u.AvatarUrl AS OrganizerAvatarUrl, u.Bio AS OrganizerBio,
               (SELECT COUNT(*) FROM dbo.Registrations r WHERE r.MeetingId = m.Id) AS RegistrationCount,
               " + TagListSql + @"
        FROM dbo.Meetings m
        JOIN dbo.Communities c ON c.Id = m.CommunityId
        JOIN dbo.Users u ON u.Id = m.OrganizerId ";
    /// <summary>Теги мероприятия одной строкой «id:имя|id:имя». Нужен псевдоним m для dbo.Meetings.</summary>
    internal const string TagListSql = @"(SELECT STRING_AGG(CONCAT(t.Id, ':', t.Name), '|') WITHIN GROUP (ORDER BY t.Name)
                  FROM dbo.MeetingTags mt JOIN dbo.Tags t ON t.Id = mt.TagId WHERE mt.MeetingId = m.Id) AS TagList";
    private readonly DatabaseConnection _db;
    public MeetingRepository(DatabaseConnection db) => _db = db;

    internal static Meeting Map(SqlDataReader r) => new()
    {
        Id = r.Int("Id"), Title = r.Str("Title"), Description = r.Str("Description"), Category = r.Str("Category"),
        EventDate = r.Date("EventDate"), Location = r.Str("Location"), CoverImageUrl = r.Str("CoverImageUrl"),
        AdditionalInfo = r.StrN("AdditionalInfo"), CommunityId = r.Int("CommunityId"), OrganizerId = r.Int("OrganizerId"),
        CreatedAt = r.Date("CreatedAt"), CommunityName = r.Str("CommunityName"), Country = r.Str("Country"), OrganizerName = r.Str("OrganizerName"),
        OrganizerAvatarUrl = r.StrN("OrganizerAvatarUrl"), OrganizerBio = r.StrN("OrganizerBio"),
        RegistrationCount = r.Int("RegistrationCount"), Tags = Tag.ParseList(r.StrN("TagList")),
    };

    public Task<List<Meeting>> SearchUpcomingAsync(string? category, string? search, string? country) => _db.QueryAsync(
        Select + @"WHERE m.EventDate >= @now AND (@cat IS NULL OR m.Category = @cat) AND (@country IS NULL OR c.Country = @country)
                     AND (@q IS NULL OR m.Title LIKE @q OR m.Location LIKE @q OR c.Name LIKE @q
                          OR EXISTS (SELECT 1 FROM dbo.MeetingTags mt JOIN dbo.Tags t ON t.Id = mt.TagId
                                     WHERE mt.MeetingId = m.Id AND t.Name LIKE @q))
                   ORDER BY m.EventDate", Map,
        ("@cat", string.IsNullOrWhiteSpace(category) ? null : category),
        ("@q", string.IsNullOrWhiteSpace(search) ? null : search.Trim().Like()), ("@country", country));

    public Task<List<Meeting>> UpcomingAsync(int count, string? country) => _db.QueryAsync(
        Select.Replace("SELECT m.Id", "SELECT TOP (@n) m.Id") + "WHERE m.EventDate >= @now AND (@country IS NULL OR c.Country = @country) ORDER BY m.EventDate",
        Map, ("@n", count), ("@country", country));

    public Task<List<Meeting>> UpcomingByCommunityAsync(int communityId) => _db.QueryAsync(
        Select + "WHERE m.CommunityId = @c AND m.EventDate >= @now ORDER BY m.EventDate", Map, ("@c", communityId));

    public Task<List<Meeting>> InRangeAsync(DateTime from, DateTime to, string? category, string? country) => _db.QueryAsync(
        Select + @"WHERE m.EventDate >= @f AND m.EventDate < @t AND (@cat IS NULL OR m.Category = @cat)
                     AND (@country IS NULL OR c.Country = @country) ORDER BY m.EventDate", Map,
        ("@f", from), ("@t", to), ("@cat", string.IsNullOrWhiteSpace(category) ? null : category), ("@country", country));

    public Task<List<Meeting>> ByOrganizerAsync(int organizerId) => _db.QueryAsync(
        Select + "WHERE m.OrganizerId = @o ORDER BY m.EventDate DESC", Map, ("@o", organizerId));

    public Task<Meeting?> GetByIdAsync(int id) => _db.QuerySingleAsync(Select + "WHERE m.Id = @id", Map, ("@id", id));

    public Task<int> CreateAsync(Meeting m) => _db.ScalarIntAsync(
        @"INSERT INTO dbo.Meetings (Title, Description, Category, EventDate, Location, CoverImageUrl, AdditionalInfo, CommunityId, OrganizerId, CreatedAt)
          OUTPUT INSERTED.Id VALUES (@t, @d, @cat, @dt, @l, @img, @info, @c, @o, @now)",
        ("@t", m.Title), ("@d", m.Description), ("@cat", m.Category), ("@dt", m.EventDate), ("@l", m.Location),
        ("@img", m.CoverImageUrl), ("@info", m.AdditionalInfo), ("@c", m.CommunityId), ("@o", m.OrganizerId));

    // OrganizerId в WHERE: чужую запись запрос не изменит, даже если проверка в контроллере пропущена.
    public async Task<bool> UpdateAsync(Meeting m) => await _db.ExecuteAsync(
        @"UPDATE dbo.Meetings SET Title = @t, Description = @d, Category = @cat, EventDate = @dt, Location = @l,
                 CoverImageUrl = @img, AdditionalInfo = @info, CommunityId = @c
          WHERE Id = @id AND OrganizerId = @o",
        ("@t", m.Title), ("@d", m.Description), ("@cat", m.Category), ("@dt", m.EventDate), ("@l", m.Location),
        ("@img", m.CoverImageUrl), ("@info", m.AdditionalInfo), ("@c", m.CommunityId), ("@id", m.Id), ("@o", m.OrganizerId)) > 0;

    // Регистрации удаляются каскадно (FK_Registrations_Meetings).
    public async Task<bool> DeleteAsync(int id, int organizerId) =>
        await _db.ExecuteAsync("DELETE FROM dbo.Meetings WHERE Id = @id AND OrganizerId = @o", ("@id", id), ("@o", organizerId)) > 0;

    public Task<List<Meeting>> FandomAsync(string? country, int? tagId) => _db.QueryAsync(
        Select + @"WHERE m.EventDate >= @now AND (@country IS NULL OR c.Country = @country)
                     AND (@tag IS NULL OR EXISTS (SELECT 1 FROM dbo.MeetingTags mt WHERE mt.MeetingId = m.Id AND mt.TagId = @tag))
                   ORDER BY m.EventDate", Map, ("@country", country), ("@tag", tagId));

    public async Task<bool> OrganizerActiveInCommunityAsync(int organizerId, int communityId) =>
        await _db.ScalarIntAsync("SELECT COUNT(*) FROM dbo.Meetings WHERE OrganizerId = @o AND CommunityId = @c",
            ("@o", organizerId), ("@c", communityId)) > 0;
}
