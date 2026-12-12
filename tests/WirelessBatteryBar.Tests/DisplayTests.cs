using System.Text.Json;
using WirelessBatteryBar.Core;
using Xunit;

namespace WirelessBatteryBar.Tests;

public class DisplayTests
{
    static DeviceBatteryInfo Sample(string id,string protocol="HID++") =>
        new(id,"same name",DeviceCategory.Mouse,"2.4G",protocol,51);

    [Fact]
    public void ModesCycleThroughFourChoicesAndPreserveOldValues()
    {
        var settings=new AppSettings();
        Assert.True(settings.Tray);
        Assert.Equal(DisplayMode.Rings,settings.Mode);
        foreach(var expected in new[]{DisplayMode.RingPercent,DisplayMode.Bars,DisplayMode.NestedRings,DisplayMode.Rings})
        {
            settings.CycleMode();
            Assert.Equal(expected,settings.Mode);
        }
        Assert.Equal(DisplayMode.Bars,JsonSerializer.Deserialize<AppSettings>("{\"Mode\":2}")!.Mode);
    }

    [Fact]
    public void LegacyThemeIsIgnoredWithoutLosingTheSelectedModeOrDevices()
    {
        const string json="""{"UiTheme":1,"Mode":3,"HiddenDevices":["mouse"]}""";
        var settings=JsonSerializer.Deserialize<AppSettings>(json)!;
        Assert.Equal(DisplayMode.NestedRings,settings.Mode);
        Assert.Contains("mouse",settings.HiddenDevices);
        Assert.DoesNotContain("UiTheme",JsonSerializer.Serialize(settings));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"HiddenDevices\":null}")]
    public void MissingOrNullListStartsVisible(string json)
    {
        var settings=JsonSerializer.Deserialize<AppSettings>(json)!;
        Assert.Empty(settings.HiddenDevices);
        Assert.Single(settings.Visible([Sample("one")]));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PreferencesPersistEvenWithBlockedProfile(bool blocked)
    {
        var folder=Directory.CreateTempSubdirectory("WBB-display-");
        try
        {
            var profile=Path.Combine(folder.FullName,"profile");
            if(blocked) File.WriteAllText(profile,"blocked");
            var primary=Path.Combine(profile,"settings.json");
            var fallback=Path.Combine(folder.FullName,"settings.json");
            var settings=new AppSettings{Mode=DisplayMode.NestedRings};
            settings.HiddenDevices.Add("GROUP/1");
            SettingsStore.Save(settings,primary,fallback);
            Assert.True(File.Exists(blocked?fallback:primary));
            var restored=SettingsStore.Load(primary,fallback);
            Assert.Equal(DisplayMode.NestedRings,restored.Mode);
            Assert.Empty(restored.Visible([Sample("group/1")]));
            restored.HiddenDevices.Remove("group/1");
            SettingsStore.Save(restored,primary,fallback);
            Assert.Single(SettingsStore.Load(primary,fallback).Visible([Sample("GROUP/1")]));
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public void FilteringPreservesScanOrderAndLeavesManagerSourceUntouched()
    {
        var settings=new AppSettings{Unknown=false,Mode=DisplayMode.NestedRings};
        DeviceBatteryInfo[] all=[Sample("a"),Sample("b"),Sample("c","2.4G 接收器"),Sample("d"),Sample("e"),Sample("f"),Sample("g")];
        settings.HiddenDevices.Add("b");
        var visible=settings.Visible(all);
        Assert.Equal(new[]{"a","d","e","f"},visible.Take(AppSettings.RingLimit).Select(d=>d.Id));
        Assert.Equal(1,settings.Overflow(visible.Length));
        Assert.Equal(7,all.Length);
        settings.Unknown=true;
        settings.HiddenDevices.Clear();
        Assert.Equal(all,settings.Visible(all));
        settings.HiddenDevices.UnionWith(all.Select(d=>d.Id));
        Assert.Empty(settings.Visible(all));
    }

    [Theory]
    [InlineData(0,0,true)]
    [InlineData(2,0,true)]
    [InlineData(3,0,false)]
    [InlineData(4,0,false)]
    [InlineData(5,1,true)]
    [InlineData(9,5,true)]
    public void NestedModeUsesItsOwnLimitAndHighlightsUnusualCounts(int count,int extra,bool emphasize)
    {
        var settings=new AppSettings{Mode=DisplayMode.NestedRings,Maximum=2};
        Assert.Equal(extra,settings.Overflow(count));
        Assert.Equal(emphasize,settings.EmphasizeHint(count));
        settings.Mode=DisplayMode.Rings;
        Assert.False(settings.EmphasizeHint(count));
        Assert.Equal(Math.Max(0,count-2),settings.Overflow(count));
    }
}
