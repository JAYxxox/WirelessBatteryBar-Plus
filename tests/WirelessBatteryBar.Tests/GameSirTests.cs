using WirelessBatteryBar.Core;
using Xunit;

namespace WirelessBatteryBar.Tests;

public sealed class GameSirTests
{
    static readonly Endpoint VerifiedDongle = new(
        @"\\?\hid#vid_3537&pid_103e&mi_01&col04#test",
        "gamesir-group",
        "GameSir-Dongle",
        0x3537,
        0x103e,
        0xffa0,
        0x0001,
        64,
        32,
        0);

    [Fact]
    public void MatchesOnlyVerifiedGameSirSapjoyEndpoint()
    {
        Assert.True(GameSirSapjoyHidProvider.Matches(VerifiedDongle));
        Assert.False(GameSirSapjoyHidProvider.Matches(VerifiedDongle with { Pid = 0xeeee }));
        Assert.False(GameSirSapjoyHidProvider.Matches(VerifiedDongle with { Usage = 0xdead }));
        Assert.False(GameSirSapjoyHidProvider.Matches(VerifiedDongle with { Page = 0xff00 }));
        Assert.False(GameSirSapjoyHidProvider.Matches(VerifiedDongle with { Output = 64 }));
        Assert.False(GameSirSapjoyHidProvider.Matches(VerifiedDongle with { Input = 32 }));
        Assert.False(GameSirSapjoyHidProvider.Matches(VerifiedDongle with { Vid = 0x1234 }));
    }

    [Fact]
    public void BuildQueryMatchesSapjoyGetDeviceInfoFrame()
    {
        var query = GameSirSapjoyHidProvider.BuildQuery();
        Assert.Equal(32, query.Length);
        Assert.Equal(new byte[] { 0x07, 0x03, 0x0a, 0x01 }, query[..4]);
        Assert.All(query[4..], b => Assert.Equal((byte)0, b));
    }

    [Fact]
    public void ParseHandlesCapturedHardwareFrameAndChargingByte()
    {
        // Real captured 64-byte reply from 3537:103E (FFA0:0001): battery = 0x64 (100%).
        var live = new byte[64];
        byte[] header = [0x06, 0x0e, 0x0a, 0x01, 0x03, 0x01, 0x11, 0xd9, 0x1d, 0x59, 0x5f, 0x5a, 0xa0, 0x64, 0x00];
        header.CopyTo(live, 0);
        var parsed = GameSirSapjoyHidProvider.Parse(live);
        Assert.NotNull(parsed);
        Assert.Equal(100, parsed.Value.percent);
        Assert.Equal("放电中", parsed.Value.state);

        // 0xFF indicates charging with unknown exact percentage.
        var charging = (byte[])live.Clone();
        charging[13] = 0xff;
        var parsedCharging = GameSirSapjoyHidProvider.Parse(charging);
        Assert.NotNull(parsedCharging);
        Assert.Null(parsedCharging.Value.percent);
        Assert.Equal("充电中", parsedCharging.Value.state);
    }

    [Fact]
    public void ParseRejectsIdleZeroInvalidLengthAndOutOfRangeFrames()
    {
        Assert.Null(GameSirSapjoyHidProvider.Parse(new byte[64]));
        Assert.Null(GameSirSapjoyHidProvider.Parse([0x06, 0x0e, 0x0a, 0x01]));

        var idle = new byte[64];
        idle[0] = 0x06;
        Assert.Null(GameSirSapjoyHidProvider.Parse(idle));

        var badLen = new byte[64];
        badLen[0] = 0x06; badLen[1] = 10; badLen[2] = 0x0a; badLen[3] = 0x01; badLen[4] = 3; badLen[13] = 80;
        Assert.Null(GameSirSapjoyHidProvider.Parse(badLen));

        var unlinked = new byte[64];
        unlinked[0] = 0x06; unlinked[1] = 14; unlinked[2] = 0x0a; unlinked[3] = 0x01;
        Assert.Null(GameSirSapjoyHidProvider.Parse(unlinked));

        var outOfRange = new byte[64];
        outOfRange[0] = 0x06; outOfRange[1] = 14; outOfRange[2] = 0x0a; outOfRange[3] = 0x01; outOfRange[4] = 3; outOfRange[13] = 150;
        Assert.Null(GameSirSapjoyHidProvider.Parse(outOfRange));
    }

    [Fact]
    public void ReceiverCachePreservesChargingStateWhenGameSirReportsUnknownPercentCharging()
    {
        var dir = Directory.CreateTempSubdirectory("WBB-gamesir-");
        try
        {
            var cache = new ReceiverCache(Path.Combine(dir.FullName, "cache.json"));
            var known = GameSirSapjoyHidProvider.Describe(VerifiedDongle, 82, "放电中");
            Assert.Equal("GameSir 2.4G 手柄", known.Name);
            Assert.Equal(DeviceCategory.Gamepad, known.Category);
            cache.Apply([VerifiedDongle], [known]);

            var charging = GameSirSapjoyHidProvider.Describe(VerifiedDongle, null, "充电中");
            var shownCharging = Assert.Single(cache.Apply([VerifiedDongle], [charging]));
            Assert.Equal(82, shownCharging.BatteryPercent);
            Assert.Equal("充电中", shownCharging.State);

            var sleepingPlaceholder = GameSirSapjoyHidProvider.Describe(VerifiedDongle, null, "子设备未返回电量");
            var shownSleeping = Assert.Single(cache.Apply([VerifiedDongle], [sleepingPlaceholder]));
            Assert.Equal(82, shownSleeping.BatteryPercent);
            Assert.Equal(DeviceBatteryInfo.Sleeping, shownSleeping.State);
        }
        finally
        {
            Directory.Delete(dir.FullName, true);
        }
    }
}
