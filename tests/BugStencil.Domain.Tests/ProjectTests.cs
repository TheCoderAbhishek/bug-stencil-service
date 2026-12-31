using BugStencil.Domain.Projects;

namespace BugStencil.Domain.Tests;

public class ProjectTests
{
    [Fact]
    public void A_new_project_is_trimmed_and_has_no_link()
    {
        var project = Project.Create(Guid.NewGuid(), "  Acme Store ", DateTime.UtcNow);
        Assert.Equal("Acme Store", project.Name);
        Assert.False(project.LinkEnabled);
    }

    [Fact]
    public void A_new_link_replaces_the_old_one_and_can_be_disabled()
    {
        var project = Project.Create(Guid.NewGuid(), "Acme Store", DateTime.UtcNow);
        var first = LinkToken.Generate();
        var second = LinkToken.Generate();

        project.UseLink(first);
        project.UseLink(second);
        Assert.Equal(second.Hash, project.LinkHash);

        project.DisableLink();
        Assert.Null(project.LinkHash);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void A_blank_name_is_refused(string name) =>
        Assert.Throws<ArgumentException>(() => Project.Create(Guid.NewGuid(), name, DateTime.UtcNow));

    [Fact]
    public void A_name_can_have_100_characters_but_not_101()
    {
        var project = Project.Create(Guid.NewGuid(), new string('a', 100), DateTime.UtcNow);
        Assert.Throws<ArgumentException>(() => project.Rename(new string('a', 101)));
        Assert.Equal(100, project.Name.Length);
    }
}
