using AccraRoadAttendance.Models;

namespace AccraRoadAttendance.Tests;

public class MemberTests
{
    [Theory]
    [InlineData("Kwame", "Kofi Kwame Mensah")]
    [InlineData(null, "Kofi Mensah")]
    [InlineData("", "Kofi Mensah")]
    [InlineData("   ", "Kofi Mensah")]
    public void FullName_JoinsPresentNamePartsWithSingleSpaces(string? otherNames, string expected)
    {
        var member = new Member
        {
            FirstName = "Kofi",
            LastName = "Mensah",
            OtherNames = otherNames,
            Sex = Member.Gender.Male
        };

        Assert.Equal(expected, member.FullName);
    }
}
