using System.Globalization;
using ReFrog.Server.Features.Info;

namespace ReFrog.Server.Tests.Info;

// UC-INF-view-locations extension 3a (docs/design/INF.md test row "Map universal link generation") and the
// owner's fallback decision in issue #163. Coordinates and links are sample data.
[TestClass]
public sealed class MapLinkBuilderTests
{
    private const string SamplePin = "https://maps.example.org/pins/sample-site";

    [TestMethod]
    public void CoordinatesGiveTheUniversalLinkTheUseCaseNames()
    {
        Assert.AreEqual("https://maps.google.com/?q=32.7096,-97.3628", MapLinkBuilder.Build(32.7096, -97.3628, null));
    }

    [TestMethod]
    public void CoordinatesWinOverAStoredPin()
    {
        Assert.AreEqual("https://maps.google.com/?q=32.7096,-97.3628", MapLinkBuilder.Build(32.7096, -97.3628, SamplePin));
    }

    [TestMethod]
    public void CoordinatesUseADecimalPointWhateverTheCulture()
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");

            Assert.AreEqual("https://maps.google.com/?q=32.7096,-97.3628", MapLinkBuilder.Build(32.7096, -97.3628, null));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [TestMethod]
    [DataRow(null, -97.3628, DisplayName = "latitude missing")]
    [DataRow(32.7096, null, DisplayName = "longitude missing")]
    [DataRow(91.0, -97.3628, DisplayName = "latitude out of range")]
    [DataRow(32.7096, 181.0, DisplayName = "longitude out of range")]
    [DataRow(double.NaN, -97.3628, DisplayName = "latitude not a number")]
    public void WithoutUsableCoordinatesAnHttpsPinIsUsed(double? latitude, double? longitude)
    {
        Assert.AreEqual(SamplePin, MapLinkBuilder.Build(latitude, longitude, SamplePin));
    }

    [TestMethod]
    [DataRow(null, DisplayName = "no pin")]
    [DataRow("", DisplayName = "empty pin")]
    [DataRow("http://maps.example.org/pins/sample-site", DisplayName = "plain http pin")]
    [DataRow("javascript:alert(1)", DisplayName = "script pin")]
    [DataRow("maps.example.org/pins/sample-site", DisplayName = "relative pin")]
    public void WithNeitherCoordinatesNorAnHttpsPinThereIsNoLink(string? pin)
    {
        Assert.IsNull(MapLinkBuilder.Build(null, null, pin));
    }
}
