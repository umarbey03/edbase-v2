using Zinnur.Application.LiveSessions.Services;

namespace Zinnur.UnitTests.LiveSessions;

/// <summary>
/// <see cref="BreakoutService.Split"/> — loyiha egasi qoidasi: har guruhda
/// ko'pi bilan 4 o'quvchi, avtomatik bo'lishda (2+ o'quvchi) hech kim yolg'iz
/// qolmaydi, hech kim tushib qolmaydi va takrorlanmaydi.
/// </summary>
public class BreakoutSplitTests
{
    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 1)]
    [InlineData(4, 1)]
    [InlineData(5, 2)]
    [InlineData(7, 2)]
    [InlineData(8, 2)]
    [InlineData(9, 3)]
    [InlineData(13, 4)]
    [InlineData(30, 8)]
    public void Every_student_lands_in_exactly_one_room_of_two_to_four(int students, int expectedRooms)
    {
        var ids = Enumerable.Range(1, students).Select(i => (long)i).ToList();

        var rooms = BreakoutService.Split(ids);

        rooms.Should().HaveCount(expectedRooms);
        rooms.Select(room => room.Number).Should().Equal(Enumerable.Range(1, expectedRooms));
        rooms.Should().OnlyContain(room =>
            room.StudentIds.Count >= BreakoutService.MinGroupSize
            && room.StudentIds.Count <= BreakoutService.MaxGroupSize);

        // Ikki va undan ko'p o'quvchida hech kim yolg'iz qolmaydi.
        if (students >= 2)
            rooms.Should().OnlyContain(room => room.StudentIds.Count >= 2);
        rooms.SelectMany(room => room.StudentIds).Should().BeEquivalentTo(ids);

        var sizes = rooms.Select(room => room.StudentIds.Count).ToList();
        (sizes.Max() - sizes.Min()).Should().BeLessThanOrEqualTo(1);
    }
}

/// <summary>
/// Ustoz tanlagan guruh o'lchami (2026-12-18): 2 yoki 3 tadan bo'lishda ham
/// hech kim yolg'iz qolmaydi va hech bir guruh 4 dan oshmaydi.
/// </summary>
public class BreakoutChosenSizeSplitTests
{
    [Theory]
    [InlineData(2, 4, new[] { 2, 2 })]
    [InlineData(2, 5, new[] { 3, 2 })]
    [InlineData(2, 6, new[] { 2, 2, 2 })]
    [InlineData(2, 1, new[] { 1 })]
    [InlineData(3, 6, new[] { 3, 3 })]
    [InlineData(3, 7, new[] { 3, 2, 2 })]
    [InlineData(2, 7, new[] { 3, 2, 2 })]
    [InlineData(3, 8, new[] { 3, 3, 2 })]
    [InlineData(3, 2, new[] { 2 })]
    [InlineData(4, 9, new[] { 3, 3, 3 })]
    public void Splits_into_groups_of_the_chosen_size(int size, int students, int[] expected)
    {
        var ids = Enumerable.Range(1, students).Select(i => (long)i).ToList();

        var rooms = BreakoutService.Split(ids, size);

        rooms.Select(room => room.StudentIds.Count).OrderDescending().Should().Equal(expected.OrderDescending());
        rooms.SelectMany(room => room.StudentIds).Should().BeEquivalentTo(ids);
    }

    [Theory]
    [InlineData(240, 4, 60)]
    [InlineData(300, 3, 100)]
    [InlineData(100, 3, 33)]
    [InlineData(120, 0, 120)]
    public void Turn_length_splits_the_group_time_per_student(int total, int members, int expected) =>
        BreakoutService.TurnLength(total, members).Should().Be(expected);
}
