using ITPE3200.Core.Workflows;

namespace ITPE3200.UnitTests.Workflows;

public sealed class StudyRoomPolicyTests
{
    [Fact]
    public void Text_trims_surrounding_whitespace()
    {
        var result = StudyRoomPolicy.Text("  Group study  ", 100, "subject");

        Assert.Equal("Group study", result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Text_rejects_missing_values(string? value)
    {
        var exception = Assert.Throws<BusinessRuleException>(() =>
            StudyRoomPolicy.Text(value, 100, "subject"));

        Assert.Equal(RuleFailure.InvalidInput, exception.Failure);
        Assert.Equal("invalid_subject", exception.Code);
    }

    [Fact]
    public void Text_rejects_values_longer_than_the_limit()
    {
        var exception = Assert.Throws<BusinessRuleException>(() =>
            StudyRoomPolicy.Text("four", 3, "topic"));

        Assert.Equal("invalid_topic", exception.Code);
    }

    [Fact]
    public void Skip_calculates_the_offset_for_the_requested_page()
    {
        Assert.Equal(20, StudyRoomPolicy.Skip(page: 3, pageSize: 10));
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(1, 101)]
    [InlineData(1000001, 10)]
    public void Skip_rejects_out_of_range_pagination(int page, int pageSize)
    {
        var exception = Assert.Throws<BusinessRuleException>(() =>
            StudyRoomPolicy.Skip(page, pageSize));

        Assert.Equal("invalid_page", exception.Code);
    }

    [Fact]
    public void Capacity_rejects_a_room_that_cannot_fit_the_owner_and_participants()
    {
        var exception = Assert.Throws<BusinessRuleException>(() =>
            StudyRoomPolicy.Capacity(participantsExcludingOwner: 3, capacity: 3));

        Assert.Equal(RuleFailure.Conflict, exception.Failure);
        Assert.Equal("room_too_small", exception.Code);
    }
}
