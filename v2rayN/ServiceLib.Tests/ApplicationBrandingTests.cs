namespace ServiceLib.Tests;

public class ApplicationBrandingTests
{
    [Test]
    [Arguments("zh-CN", "关于")]
    [Arguments("zh-TW", "關於")]
    [Arguments("fr-FR", "About")]
    public async Task AboutMenu_UsesLocalizedResourcesAndFallsBackToEnglish(string cultureName, string title)
    {
        var culture = System.Globalization.CultureInfo.GetCultureInfo(cultureName);
        var menuTitle = ResUI.ResourceManager.GetString("menuAbout", culture);
        var upstream = ResUI.ResourceManager.GetString("menuAboutUpstream", culture);

        await menuTitle.Should().BeEqualTo(title);
        await upstream.Should().NotBeNull();
        await upstream!.Should().Contain("v2rayN");
        await upstream.Should().Contain("GitHub");
    }

    [Test]
    [Arguments("v2rayN+.exe", "v2rayN.exe")]
    [Arguments("V2RAYN+.EXE", "v2rayN.exe")]
    [Arguments("v2rayN.exe", "v2rayN.exe")]
    [Arguments("custom.exe", "custom.exe")]
    public async Task GetInstancePath_SharesIdentityOnlyForBrandedAlias(string executable, string expected)
    {
        var directory = Path.Combine("apps", "v2rayN");

        await Utils.GetInstancePath(Path.Combine(directory, executable))
            .Should().BeEqualTo(Path.Combine(directory, expected));
    }

    [Test]
    public async Task GetVersion_UsesDisplayNameOnlyForFullVersion()
    {
        var version = Utils.GetVersionInfo();

        await Utils.GetVersion().Should().BeEqualTo($"v2rayN+ - V{version} - {RuntimeInformation.ProcessArchitecture}");
        await Utils.GetVersion(false).Should().BeEqualTo($"v2rayN/{version}");
    }

    [Test]
    [Arguments(ECoreType.v2rayN, false, "v2rayN+", "v2rayN")]
    [Arguments(ECoreType.Xray, false, "Xray", "Xray")]
    [Arguments(null, true, "GeoFiles", "GeoFiles")]
    public async Task CheckUpdateModel_KeepsStoredCoreTypeIndependentOfDisplayName(
        ECoreType? coreType, bool isGeoFile, string displayName, string storageName)
    {
        var model = new CheckUpdateModel { CoreType = coreType, IsGeoFile = isGeoFile };

        await model.CoreTypeDisplayName.Should().BeEqualTo(displayName);
        await model.CoreTypeForStorage.Should().BeEqualTo(storageName);
    }
}
