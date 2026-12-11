using Meetings.Models;
using Microsoft.Data.SqlClient;

namespace Meetings.Data.Repositories;

public interface IRegistrationRepository
{
    Task<bool> IsRegisteredAsync(int userId, int meetingId);
    Task<bool> RegisterAsync(int userId, int meetingId);
    Task<bool> CancelAsync(int userId, int meetingId);
    Task<int> CountAsync(int meetingId);
    Task<List<Meeting>> ForUserAsync(int userId, bool upcoming);
    Task<List<Registration>> ParticipantsAsync(int meetingId);
    Task<int> TotalForOrganizerAsync(int organizerId);
    Task<HashSet<int>> MeetingIdsForUserAsync(int userId);
}

public class RegistrationRepository : IRegistrationRepository
{
    private const int UniqueIndexViolation = 2601;
    private const int UniqueConstraintViolation = 2627;
    private readonly DatabaseConnection _db;
    public RegistrationRepository(DatabaseConnection db) => _db = db;

    public async Task<bool> IsRegisteredAsync(int userId, int meetingId) =>
        await _db.ScalarIntAsync("SELECT COUNT(*) FROM dbo.Registrations WHERE UserId = @u AND MeetingId = @m",
            ("@u", userId), ("@m", meetingId)) > 0;

    /// <summary>Возвращает false, если запись уже есть. Двойной клик ловит уникальное ограничение.</summary>
    public async Task<bool> RegisterAsync(int userId, int meetingId)
    {
        try
        {
            await _db.ExecuteAsync("INSERT INTO dbo.Registrations (UserId, MeetingId, RegistrationDate) VALUES (@u, @m, @now)",
                ("@u", userId), ("@m", meetingId));
            return true;
        }
        catch (SqlException e) when (e.Number is UniqueIndexViolation or UniqueConstraintViolation)
        {
            return false;
        }
    }

    public async Task<bool> CancelAsync(int userId, int meetingId) =>
        await _db.ExecuteAsync("DELETE FROM dbo.Registrations WHERE UserId = @u AND MeetingId = @m",
            ("@u", userId), ("@m", meetingId)) > 0;

    public Task<int> CountAsync(int meetingId) =>
        _db.ScalarIntAsync("SELECT COUNT(*) FROM dbo.Registrations WHERE MeetingId = @m", ("@m", meetingId));

    public Task<List<Meeting>> ForUserAsync(int userId, bool upcoming)
    {
        // Подставляются только эти константы, значения пользователя идут через параметры.
        var comparison = upcoming ? ">=" : "<";
        var direction = upcoming ? "ASC" : "DESC";
        return _db.QueryAsync($@"SELECT m.Id, m.Title, m.Description, m.Category, m.EventDate, m.Location, m.CoverImageUrl, m.AdditionalInfo,
                  m.CommunityId, m.OrganizerId, m.CreatedAt, c.Name AS CommunityName, c.Country AS Country, u.Username AS OrganizerName,
                  u.AvatarUrl AS OrganizerAvatarUrl, u.Bio AS OrganizerBio,
                  (SELECT COUNT(*) FROM dbo.Registrations x WHERE x.MeetingId = m.Id) AS RegistrationCount,
                  {MeetingRepository.TagListSql}
           FROM dbo.Registrations r
           JOIN dbo.Meetings m ON m.Id = r.MeetingId
           JOIN dbo.Communities c ON c.Id = m.CommunityId
           JOIN dbo.Users u ON u.Id = m.OrganizerId
           WHERE r.UserId = @u AND m.EventDate {comparison} @now
           ORDER BY m.EventDate {direction}",
            MeetingRepository.Map, ("@u", userId));
    }

    public Task<List<Registration>> ParticipantsAsync(int meetingId) => _db.QueryAsync(
        @"SELECT r.Id, r.UserId, r.MeetingId, r.RegistrationDate, u.Username, u.Email, u.AvatarUrl
          FROM dbo.Registrations r JOIN dbo.Users u ON u.Id = r.UserId
          WHERE r.MeetingId = @m ORDER BY r.RegistrationDate",
        r => new Registration
        {
            Id = r.Int("Id"), UserId = r.Int("UserId"), MeetingId = r.Int("MeetingId"), RegistrationDate = r.Date("RegistrationDate"),
            Username = r.Str("Username"), Email = r.Str("Email"), AvatarUrl = r.StrN("AvatarUrl"),
        }, ("@m", meetingId));

    public async Task<HashSet<int>> MeetingIdsForUserAsync(int userId) =>
        (await _db.QueryAsync("SELECT MeetingId FROM dbo.Registrations WHERE UserId = @u", r => r.Int("MeetingId"), ("@u", userId))).ToHashSet();

    public Task<int> TotalForOrganizerAsync(int organizerId) => _db.ScalarIntAsync(
        "SELECT COUNT(*) FROM dbo.Registrations r JOIN dbo.Meetings m ON m.Id = r.MeetingId WHERE m.OrganizerId = @o",
        ("@o", organizerId));
}
