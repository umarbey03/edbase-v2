using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Zinnur.Application.Common.Interfaces;
using Zinnur.Application.Scheduling.Services;
using Zinnur.Domain.Enums;
using Zinnur.IntegrationTests.Infrastructure;
using Zinnur.IntegrationTests.Recordings;

namespace Zinnur.IntegrationTests.Api;

/// <summary>
/// ESKIRGAN HOST (2026-11-30). 28-noyabr kuni guruh ustozi dars boshlanishi
/// kerak bo'lgan daqiqada almashtirildi, va o'sha dars eski ustozda qolib
/// ketdi. Yangi ustoz darsni ocha olmadi va kuzatuvchi bo'lib kirdi: na
/// "Guruhlar" tugmasi, na boshqaruv. Bu testlar ikkala himoyani ushlaydi.
/// </summary>
public sealed class StaleHostTests(ZinnurApiFactory factory) : IClassFixture<ZinnurApiFactory>
{
    [Fact]
    public async Task CurrentGroupTeacher_StartsLessonLeftOnOldTeacher_AndBecomesHost()
    {
        var world = await WorldBuilder.CreateAsync(factory, "stale1");
        using var admin = await WorldBuilder.AdminClientAsync(factory);
        var oldTeacher = await WorldBuilder.CreateUserAsync(admin, UserRole.Teacher, "stale1old");

        var sessionId = await RecordingWorld.AddSessionAsync(
            factory, world.GroupId, SessionStatus.Scheduled, hostId: oldTeacher.Id);

        using var teacher = await WorldBuilder.ClientAsync(factory, world.Teacher);
        var response = await teacher.PostAsync(
            new Uri($"/api/v1/live-sessions/{sessionId}/start", UriKind.Relative), null);

        response.StatusCode.Should().Be(HttpStatusCode.OK, await WorldBuilder.Body(response));
        (await HostOfAsync(sessionId)).Should().Be(world.Teacher.Id);
    }

    [Fact]
    public async Task SubstituteLesson_IsNotTakenBackByTheOriginalTeacher()
    {
        var world = await WorldBuilder.CreateAsync(factory, "stale2");
        using var admin = await WorldBuilder.AdminClientAsync(factory);
        var substitute = await WorldBuilder.CreateUserAsync(admin, UserRole.Teacher, "stale2sub");

        var sessionId = await RecordingWorld.AddSessionAsync(
            factory, world.GroupId, SessionStatus.Scheduled, hostId: substitute.Id);
        await factory.WithDbAsync(async db =>
        {
            var session = await db.LiveSessions.AsTracking().SingleAsync(s => s.Id == sessionId);
            session.OriginalHostId = world.Teacher.Id;
            return await db.SaveChangesAsync();
        });

        using var teacher = await WorldBuilder.ClientAsync(factory, world.Teacher);
        var response = await teacher.PostAsync(
            new Uri($"/api/v1/live-sessions/{sessionId}/start", UriKind.Relative), null);

        response.StatusCode.Should().NotBe(HttpStatusCode.OK);
        (await HostOfAsync(sessionId)).Should().Be(substitute.Id);
    }

    [Fact]
    public async Task TeacherChange_RetargetsLessonThatIsDueButNotStarted()
    {
        var world = await WorldBuilder.CreateAsync(factory, "stale3");
        using var admin = await WorldBuilder.AdminClientAsync(factory);
        var newTeacher = await WorldBuilder.CreateUserAsync(admin, UserRole.Teacher, "stale3new");

        // Boshlanish vaqti 10 daqiqa oldin o'tgan, lekin hali ochilmagan.
        var dueId = await RecordingWorld.AddSessionAsync(
            factory, world.GroupId, SessionStatus.Scheduled, hostId: world.Teacher.Id);
        var endedId = await RecordingWorld.AddSessionAsync(
            factory, world.GroupId, SessionStatus.Ended, hostId: world.Teacher.Id);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
            var group = await db.Groups.AsTracking().SingleAsync(g => g.Id == world.GroupId);
            group.TeacherId = newTeacher.Id;

            await scope.ServiceProvider.GetRequiredService<IScheduleService>().RetargetHostAsync(group);
            await db.SaveChangesAsync();
        }

        (await HostOfAsync(dueId)).Should().Be(newTeacher.Id);
        (await HostOfAsync(endedId)).Should().Be(world.Teacher.Id, "o'tgan dars tarixi o'zgarmaydi");
    }

    private Task<long?> HostOfAsync(long sessionId) =>
        factory.WithDbAsync(db => db.LiveSessions
            .Where(s => s.Id == sessionId)
            .Select(s => s.HostId)
            .SingleAsync());
}
