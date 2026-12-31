using BugStencil.Application.Accounts;
using BugStencil.Application.Errors;
using BugStencil.Application.Projects;
using BugStencil.Application.Reports;

namespace BugStencil.Application.Tests;

public class OtherValidatorTests
{
    private const string GoodPassword = "a long test phrase";

    [Theory]
    [InlineData("dev@example.com")]
    [InlineData("  first.last+tag@sub.example.co.in ")]
    [InlineData("o'brien@example.com")]
    public void Valid_emails_are_accepted(string email) =>
        Assert.True(new RegisterAccountValidator().Validate(new RegisterAccount(email, GoodPassword)).IsValid);

    [Theory]
    [InlineData(null, FieldCodes.Required)]
    [InlineData(" ", FieldCodes.Required)]
    [InlineData("dev", FieldCodes.InvalidFormat)]
    [InlineData("dev@", FieldCodes.InvalidFormat)]
    [InlineData("Dev <dev@example.com>", FieldCodes.InvalidFormat)]
    [InlineData("a@example.com, b@example.com", FieldCodes.InvalidFormat)]
    [InlineData("de v@example.com", FieldCodes.InvalidFormat)]
    public void Invalid_emails_are_refused(string? email, string code)
    {
        var error = Assert.Single(new RegisterAccountValidator().Validate(new RegisterAccount(email, GoodPassword)).Errors);
        Assert.Equal(("Email", code), (error.PropertyName, error.ErrorCode));
    }

    [Theory]
    [InlineData(11, false)]
    [InlineData(12, true)]
    [InlineData(128, true)]
    [InlineData(129, false)]
    public void Password_length_is_12_to_128(int length, bool valid) => Assert.Equal(
        valid, new RegisterAccountValidator().Validate(new RegisterAccount("dev@example.com", new string('p', length))).IsValid);

    [Theory]
    [InlineData(" ", false)]
    [InlineData("A", true)]
    public void Project_name_is_required(string name, bool valid) =>
        Assert.Equal(valid, new CreateProjectValidator().Validate(new CreateProject(name)).IsValid);

    [Fact]
    public void Project_name_has_at_most_100_characters()
    {
        Assert.True(new RenameProjectValidator().Validate(new RenameProject(Guid.NewGuid(), new string('a', 100))).IsValid);
        Assert.False(new RenameProjectValidator().Validate(new RenameProject(Guid.NewGuid(), new string('a', 101))).IsValid);
    }

    [Theory]
    [InlineData(null, null, 1, 20, true)]
    [InlineData("InProgress", "Critical", 3, 50, true)]
    [InlineData("In Progress", null, 1, 20, false)]
    [InlineData(null, "high", 1, 20, false)]
    [InlineData(null, null, 0, 20, false)]
    [InlineData(null, null, 1, 0, false)]
    [InlineData(null, null, 1, 51, false)]
    public void List_filters_are_checked(string? status, string? severity, int page, int pageSize, bool valid) =>
        Assert.Equal(valid, new ListReportsValidator().Validate(new ListReports(null, status, severity, page, pageSize)).IsValid);

    [Theory]
    [InlineData("AAAAAAAAB9E=", true)]
    [InlineData("AAAA", false)]
    [InlineData("not base64!", false)]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAA==", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Version_must_be_a_row_version(string? version, bool valid) =>
        Assert.Equal(valid, new ChangeStatusValidator().Validate(new ChangeStatus(1, "Open", version)).IsValid);
}
