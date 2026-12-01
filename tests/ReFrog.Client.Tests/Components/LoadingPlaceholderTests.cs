using Bunit;
using ReFrog.Client.Components;

namespace ReFrog.Client.Tests.Components;

// The shared loading state (#172): one status announcement, decorative shapes (UI-wcag-aa).
[TestClass]
public sealed class LoadingPlaceholderTests
{
    [TestMethod]
    public void ScreenReadersHearTheLabelOnceAndTheShapesAreHidden()
    {
        using var context = new BunitContext();
        var cut = context.Render<LoadingPlaceholder>(parameters => parameters
            .Add(x => x.Label, "Loading sample data…")
            .Add(x => x.Lines, 4)
            .Add(x => x.Heading, true));

        Assert.HasCount(1, cut.FindAll("[role=status]"));
        Assert.AreEqual("Loading sample data…", cut.Find("[role=status]").TextContent.Trim());
        Assert.AreEqual("true", cut.Find(".placeholder-shapes").GetAttribute("aria-hidden"));
        Assert.HasCount(5, cut.FindAll(".placeholder-line"), "four lines and a heading bar");
        Assert.IsFalse(cut.Find(".placeholder").ClassList.Contains("placeholder-card"));
    }

    [TestMethod]
    public void TheCardVariantIsDrawnAsACard()
    {
        using var context = new BunitContext();
        var cut = context.Render<LoadingPlaceholder>(parameters => parameters
            .Add(x => x.Label, "Loading sample data…")
            .Add(x => x.Card, true));

        Assert.IsTrue(cut.Find(".placeholder").ClassList.Contains("placeholder-card"));
        Assert.HasCount(3, cut.FindAll(".placeholder-line"), "three lines by default");
    }
}
