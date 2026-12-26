using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Zinnur.Application.LiveSessions.Services;
using Zinnur.Domain.Entities;
using Zinnur.Domain.Enums;
using Zinnur.Infrastructure.Persistence;

namespace Zinnur.IntegrationTests.Jobs;

/// <summary>Dars eslatmalari: vaqt, takror, bekor qilish va guruh sharti.</summary>
public sealed class LessonReminderTests(BillingJobFactory factory) : IClassFixture<BillingJobFactory>
{
    // Toshkent = UTC+5. Har test O'Z kunida ishlaydi — bitta bazada aralashmasin.
    private static DateTimeOffset Tashkent(int day, int hour, int minute) =>
        new DateTimeOffset(2027, 3, day, hour, minute, 0, TimeSpan.FromHours(5)).ToUniversalTime();

    private async Task<(long Student, long Group)> CreateAsync(bool active = true, long? telegram = null, DateTimeOffset? at = null)
    {
        var (student, group) = await factory.CreateBillableStudentAsync("eslatma");
        await factory.WithDbAsync(async db =>
        {
            var user = await db.Users.AsTracking().SingleAsync(u => u.Id == student);
            user.FullName = "Zuhra Karimova";
            user.TelegramId = telegram ?? Random.Shared.NextInt64(1_000_000_000, 9_000_000_000);
            if (active)
            {
                var start = (at ?? Tashkent(1, 9, 0)).AddDays(-3);
                db.LiveSessions.Add(Lesson(group, start, SessionStatus.Ended, start));
            }

            return await db.SaveChangesAsync();
        });
        return (student, group);
    }

    private static LiveSession Lesson(
        long group, DateTimeOffset start, SessionStatus status = SessionStatus.Scheduled, DateTimeOffset? actual = null) => new()
    {
        GroupId = group,
        ScheduledStart = start,
        ScheduledEnd = start.AddMinutes(80),
        Status = status,
        ActualStart = actual,
        RoomName = LiveSession.GenerateRoomName(),
    };

    private Task<int> AddAsync(params LiveSession[] lessons) => factory.WithDbAsync(async db =>
    {
        db.LiveSessions.AddRange(lessons);
        return await db.SaveChangesAsync();
    });

    private Task<int> RunAsync(DateTimeOffset now)
    {
        factory.Clock.Set(now);
        return factory.WithScopeAsync(sp => sp.GetRequiredService<ILessonReminderService>().RunAsync());
    }

    private Task<List<MessageOutbox>> MessagesAsync(long student) => factory.WithDbAsync(db =>
        db.MessageOutbox.AsNoTracking().Where(m => m.RecipientUserId == student).OrderBy(m => m.Id).ToListAsync());

    [Fact]
    public async Task Morning_and_soon_reminders_go_once_each_at_the_right_time()
    {
        var (student, group) = await CreateAsync(at: Tashkent(1, 9, 0));
        await AddAsync(Lesson(group, Tashkent(1, 14, 0)));

        await RunAsync(Tashkent(1, 8, 59));
        (await MessagesAsync(student)).Should().BeEmpty();

        await RunAsync(Tashkent(1, 9, 0));
        await RunAsync(Tashkent(1, 9, 1));
        var morning = (await MessagesAsync(student)).Should().ContainSingle().Subject;
        morning.TemplateKey.Should().Be("lesson_today");
        morning.Body.Should().Contain("Zuhra opa").And.Contain("14:00");

        await RunAsync(Tashkent(1, 13, 29));
        (await MessagesAsync(student)).Should().HaveCount(1);

        await RunAsync(Tashkent(1, 13, 30));
        await RunAsync(Tashkent(1, 13, 31));
        var all = await MessagesAsync(student);
        all.Should().HaveCount(2);
        all[1].TemplateKey.Should().Be("lesson_soon");
        all[1].Body.Should().Contain("30 daqiqadan keyin").And.Contain("14:00");
    }

    [Fact]
    public async Task Cancelled_lesson_gets_no_reminder()
    {
        var (student, group) = await CreateAsync(at: Tashkent(3, 9, 0));
        await AddAsync(Lesson(group, Tashkent(3, 14, 0), SessionStatus.Cancelled));

        await RunAsync(Tashkent(3, 9, 0));
        await RunAsync(Tashkent(3, 13, 30));

        (await MessagesAsync(student)).Should().BeEmpty();
    }

    [Fact]
    public async Task Rescheduled_lesson_is_reminded_at_the_new_time_only()
    {
        var (student, group) = await CreateAsync(at: Tashkent(5, 9, 0));
        var lesson = Lesson(group, Tashkent(5, 14, 0));
        await AddAsync(lesson);
        await factory.WithDbAsync(db => db.LiveSessions.Where(s => s.Id == lesson.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.ScheduledStart, Tashkent(5, 18, 0))));

        await RunAsync(Tashkent(5, 13, 30));
        (await MessagesAsync(student)).Should().BeEmpty();

        await RunAsync(Tashkent(5, 17, 30));
        (await MessagesAsync(student)).Should().ContainSingle().Which.Body.Should().Contain("18:00");
    }

    [Fact]
    public async Task Two_lessons_on_one_day_make_one_morning_message()
    {
        var (student, group) = await CreateAsync(at: Tashkent(7, 9, 0));
        await AddAsync(Lesson(group, Tashkent(7, 14, 0)), Lesson(group, Tashkent(7, 19, 0)));

        await RunAsync(Tashkent(7, 9, 5));

        (await MessagesAsync(student)).Should().ContainSingle()
            .Which.Body.Should().Contain("14:00").And.Contain("19:00");
    }

    [Fact]
    public async Task Group_that_never_starts_lessons_here_is_skipped()
    {
        var (student, group) = await CreateAsync(active: false);
        await AddAsync(Lesson(group, Tashkent(9, 14, 0)));

        await RunAsync(Tashkent(9, 9, 0));
        await RunAsync(Tashkent(9, 13, 30));

        (await MessagesAsync(student)).Should().BeEmpty();
    }
}
