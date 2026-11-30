using Zinnur.Domain.Entities;

namespace Zinnur.UnitTests.Entities;

/// <summary>Kirish-chiqish oraliqlari (2026-11-30): darsning qaysi qismida bo'lgani.</summary>
public class AttendanceSegmentTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 30, 14, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Join_and_leave_make_one_segment()
    {
        var a = new Zinnur.Domain.Entities.Attendance();

        a.RegisterJoin(T0);
        a.RegisterLeave(T0.AddMinutes(20));

        a.Segments.Should().Equal(new AttendanceSegment(T0, T0.AddMinutes(20)));
        a.DurationSeconds.Should().Be(20 * 60);
    }

    [Fact]
    public void Short_reconnect_continues_the_same_segment()
    {
        var a = new Zinnur.Domain.Entities.Attendance();

        a.RegisterJoin(T0);
        a.RegisterLeave(T0.AddMinutes(10));
        a.RegisterJoin(T0.AddMinutes(10).AddSeconds(20));
        a.RegisterLeave(T0.AddMinutes(30));

        a.Segments.Should().Equal(new AttendanceSegment(T0, T0.AddMinutes(30)));
    }

    [Fact]
    public void Real_absence_starts_a_new_segment()
    {
        var a = new Zinnur.Domain.Entities.Attendance();

        a.RegisterJoin(T0);
        a.RegisterLeave(T0.AddMinutes(10));
        a.RegisterJoin(T0.AddMinutes(25));
        a.Finalize(T0.AddMinutes(40));

        a.Segments.Should().Equal(
            new AttendanceSegment(T0, T0.AddMinutes(10)),
            new AttendanceSegment(T0.AddMinutes(25), T0.AddMinutes(40)));
    }

    [Fact]
    public void Second_tab_does_not_split_the_segment()
    {
        var a = new Zinnur.Domain.Entities.Attendance();

        a.RegisterJoin(T0);
        a.RegisterJoin(T0.AddMinutes(5));
        a.RegisterLeave(T0.AddMinutes(15));

        a.Segments.Should().Equal(new AttendanceSegment(T0, T0.AddMinutes(15)));
    }

    [Fact]
    public void Flapping_connection_is_capped()
    {
        var a = new Zinnur.Domain.Entities.Attendance();

        for (var i = 0; i < 200; i++)
        {
            a.RegisterJoin(T0.AddMinutes(i * 2));
            a.RegisterLeave(T0.AddMinutes(i * 2 + 1));
        }

        a.Segments.Count.Should().BeLessThanOrEqualTo(Zinnur.Domain.Entities.Attendance.MaxSegments);
        a.Segments[^1].LeftAt.Should().Be(T0.AddMinutes(399));
    }
}
