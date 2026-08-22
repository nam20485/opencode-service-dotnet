using Bunit;
using Bunit.JSInterop;
using Bunit.TestDoubles;
using opencode_service_dotnet.Web.Components;
using opencode_service_dotnet.Web.Components.Layout;
using opencode_service_dotnet.Web.Components.Pages;

namespace opencode_service_dotnet.Tests;

public class ComponentTests : IDisposable
{
    private readonly BunitContext _ctx = new();

    public ComponentTests()
    {
        _ctx.JSInterop.Mode = JSRuntimeMode.Loose;
    }

    public void Dispose() => _ctx.Dispose();

    [Fact]
    public void HomeRenders()
    {
        // Act
        var cut = _ctx.Render<Home>();

        // Assert — the template home page renders its heading.
        Assert.Contains("Hello, world!", cut.Markup, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void CounterIncrementsOnButtonClick()
    {
        // Arrange
        var cut = _ctx.Render<Counter>();

        // Act
        cut.Find("button").Click();
        cut.Find("button").Click();

        // Assert
        cut.Find("p").MarkupMatches("<p role=\"status\">Current count: 2</p>");
    }

    [Fact]
    public void NavMenuContainsHomeLink()
    {
        // Act
        var cut = _ctx.Render<NavMenu>();

        // Assert
        Assert.Contains("href=\"\"", cut.Markup, StringComparison.OrdinalIgnoreCase);
    }
}
