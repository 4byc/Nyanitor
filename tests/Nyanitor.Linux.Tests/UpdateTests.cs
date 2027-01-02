using PCHealth.Core;

namespace Nyanitor.Linux.Tests;

public class UpdateTests
{
    const string Page = "https://github.com/4byc/Nyanitor/releases/tag/v1.3.0";
    static string Json(string assets, string page = Page) => $$"""{"tag_name":"v1.3.0","html_url":"{{page}}","assets":{{assets}}}""";

    [Fact]
    public void The_number_comes_from_the_appimage_and_not_from_the_tag() =>
        Assert.Equal((new Version(0, 2, 0), Page), LinuxUpdate.Parse(Json("""[{"name":"Nyanitor-Setup.msi"},{"name":"Nyanitor-0.2.0-x86_64.AppImage"}]""")));

    [Theory]
    [InlineData("""[{"name":"Nyanitor-Setup.msi"}]""")] // a release only for Windows is no news here
    [InlineData("[]")]
    [InlineData("5")]
    [InlineData("""[5,{"name":null},{"name":"Nyanitor-new-x86_64.AppImage"}]""")]
    public void Without_a_linux_file_there_is_no_news(string assets) => Assert.Null(LinuxUpdate.Parse(Json(assets)));

    [Fact]
    public void Only_our_own_page_is_ever_opened() =>
        Assert.Null(LinuxUpdate.Parse(Json("""[{"name":"Nyanitor-0.2.0-x86_64.AppImage"}]""", "https://github.com/someone/else/releases/tag/v1")));

    [Fact]
    public void A_strange_answer_is_no_news() => Assert.Null(LinuxUpdate.Parse("not json"));
}
