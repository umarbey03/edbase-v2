using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Zinnur.Application.LiveSessions.Services;
using Zinnur.Domain.Enums;
using Zinnur.IntegrationTests.Infrastructure;
using Zinnur.IntegrationTests.Recordings;

namespace Zinnur.IntegrationTests.Api;

/// <summary>
/// METODIST VA USTOZLAR GURUHI (2026-11-30).
///
/// Metodist ustoz va kuratorlarga dars o'tadi. Tinglovchilar alohida
/// ro'yxatda — o'quvchi tizimi (to'lov, oylik, ball) ularni ko'rmaydi.
/// </summary>
public sealed class StaffGroupTests(ZinnurApiFactory factory) : IClassFixture<ZinnurApiFactory>
{
    [Fact]
    public async Task StaffGroup_RequiresMethodist_AndAcceptsOnlyStaffListeners()
    {
        using var admin = await WorldBuilder.AdminClientAsync(factory);
        var teacher = await WorldBuilder.CreateUserAsync(admin, UserRole.Teacher, "sg1");

        // Oddiy ustoz ustozlar guruhini olib bora olmaydi.
        var wrongHost = await CreateStaffGroupAsync(admin, teacher.Id);
        wrongHost.StatusCode.Should().Be(HttpStatusCode.BadRequest, await WorldBuilder.Body(wrongHost));

        var world = await StaffWorldAsync(admin, "sg1b");

        // O'quvchi a'zo bo'lmaydi — na o'quvchi ro'yxatiga, na tinglovchilarga.
        var studentAsMember = await admin.PostAsJsonAsync(
            $"/api/v1/groups/{world.GroupId}/members", new { studentId = world.Student.Id });
        studentAsMember.StatusCode.Should().Be(HttpStatusCode.Conflict);

        var studentAsListener = await admin.PostAsJsonAsync(
            $"/api/v1/groups/{world.GroupId}/staff-members", new { userId = world.Student.Id });
        studentAsListener.StatusCode.Should().Be(HttpStatusCode.Conflict);

        using var methodist = await WorldBuilder.ClientAsync(factory, world.Methodist);
        var listeners = await methodist.GetFromJsonAsync<List<Listener>>(
            $"/api/v1/groups/{world.GroupId}/staff-members");
        listeners!.Select(l => l.UserId).Should().BeEquivalentTo([world.Listener.Id, world.Curator.Id]);

        // Boshqa ustoz tinglovchilarni boshqara olmaydi.
        using var listener = await WorldBuilder.ClientAsync(factory, world.Listener);
        var forbidden = await listener.GetAsync(new Uri($"/api/v1/groups/{world.GroupId}/staff-members", UriKind.Relative));
        forbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task MethodistHostsTheLesson_ListenersJoin_OutsidersCannot()
    {
        using var admin = await WorldBuilder.AdminClientAsync(factory);
        var world = await StaffWorldAsync(admin, "sg2");
        var outsider = await WorldBuilder.CreateUserAsync(admin, UserRole.Teacher, "sg2out");

        var sessionId = await RecordingWorld.AddSessionAsync(factory, world.GroupId, SessionStatus.Scheduled);

        using var methodist = await WorldBuilder.ClientAsync(factory, world.Methodist);
        var start = await methodist.PostAsync(new Uri($"/api/v1/live-sessions/{sessionId}/start", UriKind.Relative), null);
        start.StatusCode.Should().Be(HttpStatusCode.OK, await WorldBuilder.Body(start));

        var session = await methodist.GetFromJsonAsync<Session>($"/api/v1/live-sessions/{sessionId}");
        session!.IsHost.Should().BeTrue();
        session.IsStaffLesson.Should().BeTrue();

        using var listener = await WorldBuilder.ClientAsync(factory, world.Listener);
        var join = await listener.PostAsync(new Uri($"/api/v1/live-sessions/{sessionId}/token", UriKind.Relative), null);
        join.StatusCode.Should().Be(HttpStatusCode.OK, await WorldBuilder.Body(join));

        // Tinglovchi darsni o'z jadvalida ko'radi.
        var mine = await listener.GetFromJsonAsync<List<Session>>("/api/v1/live-sessions");
        mine!.Select(s => s.Id).Should().Contain(sessionId);

        using var stranger = await WorldBuilder.ClientAsync(factory, outsider);
        var denied = await stranger.PostAsync(new Uri($"/api/v1/live-sessions/{sessionId}/token", UriKind.Relative), null);
        denied.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ListenerAttendance_IsRecordedWithSegments_AndNoMoneyMoves()
    {
        using var admin = await WorldBuilder.AdminClientAsync(factory);
        var world = await StaffWorldAsync(admin, "sg3");
        var sessionId = await RecordingWorld.AddSessionAsync(factory, world.GroupId, SessionStatus.Scheduled);

        using var methodist = await WorldBuilder.ClientAsync(factory, world.Methodist);
        (await methodist.PostAsync(new Uri($"/api/v1/live-sessions/{sessionId}/start", UriKind.Relative), null))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        using (var scope = factory.Services.CreateScope())
        {
            var sessions = scope.ServiceProvider.GetRequiredService<ILiveSessionService>();
            await sessions.RegisterJoinAsync(sessionId, world.Listener.Id);
            await sessions.RegisterLeaveAsync(sessionId, world.Listener.Id);

            // Metodistning o'zi davomatga yozilmaydi.
            await sessions.RegisterJoinAsync(sessionId, world.Methodist.Id);
        }

        var sheet = await methodist.GetFromJsonAsync<Sheet>($"/api/v1/live-sessions/{sessionId}/attendance");
        sheet!.Rows.Select(r => r.StudentId).Should().BeEquivalentTo([world.Listener.Id, world.Curator.Id]);

        var row = sheet.Rows.Single(r => r.StudentId == world.Listener.Id);
        row.Status.Should().NotBeNull();
        row.Segments.Should().ContainSingle().Which.LeftAt.Should().NotBeNull();

        var end = await methodist.PostAsync(new Uri($"/api/v1/live-sessions/{sessionId}/end", UriKind.Relative), null);
        end.StatusCode.Should().Be(HttpStatusCode.OK, await WorldBuilder.Body(end));

        var money = await factory.WithDbAsync(async db =>
            await db.LessonCharges.CountAsync(c => c.SessionId == sessionId)
            + await db.SessionPayouts.CountAsync(p => p.SessionId == sessionId));
        money.Should().Be(0, "ustozlar darsi to'lov ham, oylik ham emas");
    }

    [Fact]
    public async Task Methodist_ObservesRegularLessons_Hidden()
    {
        var world = await WorldBuilder.CreateAsync(factory, "sg4");
        using var admin = await WorldBuilder.AdminClientAsync(factory);
        var methodistUser = await WorldBuilder.CreateUserAsync(admin, UserRole.Methodist, "sg4m");
        var sessionId = await RecordingWorld.AddSessionAsync(factory, world.GroupId, SessionStatus.Live);

        using var methodist = await WorldBuilder.ClientAsync(factory, methodistUser);
        var join = await methodist.PostAsync(new Uri($"/api/v1/live-sessions/{sessionId}/token", UriKind.Relative), null);
        join.StatusCode.Should().Be(HttpStatusCode.OK, await WorldBuilder.Body(join));

        var payload = await join.Content.ReadFromJsonAsync<Join>();
        payload!.IsHost.Should().BeFalse("metodist o'quvchilar darsida faqat kuzatuvchi");

        var all = await methodist.GetFromJsonAsync<List<Session>>("/api/v1/live-sessions");
        all!.Select(s => s.Id).Should().Contain(sessionId);
    }

    // ------------------------------------------------------------------ yordamchilar

    private static async Task<StaffWorld> StaffWorldAsync(HttpClient admin, string prefix)
    {
        var methodist = await WorldBuilder.CreateUserAsync(admin, UserRole.Methodist, prefix);
        var listener = await WorldBuilder.CreateUserAsync(admin, UserRole.Teacher, prefix);
        var curator = await WorldBuilder.CreateUserAsync(admin, UserRole.Assistant, prefix);
        var student = await WorldBuilder.CreateUserAsync(admin, UserRole.Student, prefix);

        var created = await CreateStaffGroupAsync(admin, methodist.Id);
        created.StatusCode.Should().Be(HttpStatusCode.Created, await WorldBuilder.Body(created));
        var groupId = (await created.Content.ReadFromJsonAsync<CreatedGroup>())!.Group.Id;

        foreach (var id in new[] { listener.Id, curator.Id })
        {
            var added = await admin.PostAsJsonAsync($"/api/v1/groups/{groupId}/staff-members", new { userId = id });
            added.StatusCode.Should().Be(HttpStatusCode.OK, await WorldBuilder.Body(added));
        }

        return new StaffWorld(groupId, methodist, listener, curator, student);
    }

    private static Task<HttpResponseMessage> CreateStaffGroupAsync(HttpClient admin, long hostId) =>
        admin.PostAsJsonAsync("/api/v1/groups", new
        {
            name = $"Ustozlar-{Guid.NewGuid().ToString("N")[..6]}",
            type = "Staff",
            startDate = "2026-01-05",
            weekdays = new[] { "Tuesday" },
            startTime = "18:00:00",
            teacherId = hostId,
            courseMonths = 1,
        });

    private sealed record StaffWorld(long GroupId, TestUser Methodist, TestUser Listener, TestUser Curator, TestUser Student);

    private sealed record CreatedGroup(GroupRef Group);

    private sealed record GroupRef(long Id);

    private sealed record Listener(long UserId, string FullName, string Role);

    private sealed record Session(long Id, bool IsHost, bool IsStaffLesson);

    private sealed record Join(bool IsHost);

    private sealed record Sheet(List<Row> Rows);

    private sealed record Row(long StudentId, string? Status, List<Segment> Segments);

    private sealed record Segment(DateTimeOffset JoinedAt, DateTimeOffset? LeftAt);
}
