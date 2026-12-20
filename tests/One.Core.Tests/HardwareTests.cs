using One.Core.Models;
using One.Core.Services;

namespace One.Core.Tests;

public class HardwareTests
{
    private static readonly CatalogApp Fanatec = new() { Id = "fanatec", Name = "Fanatec App", HardwareBrand = "Fanatec", UsbIds = { "0EB7" } };
    private static readonly CatalogApp Simagic = new() { Id = "simagic", Name = "Simagic SimPro Manager", HardwareBrand = "Simagic", UsbIds = { "0483:0522", "3670" } };
    private static readonly CatalogApp SimHub = new() { Id = "simhub", Name = "SimHub" };

    [Theory]
    [InlineData(@"USB\VID_0EB7&PID_0020\5&2A1B3C4D&0&3", 0x0EB7, 0x0020)]
    [InlineData(@"HID\VID_3670&PID_0501&MI_00\7&1234&0&0000", 0x3670, 0x0501)]
    [InlineData(@"usb\vid_0483&pid_0522\0001", 0x0483, 0x0522)]
    public void ReadsWindowsInstanceIds(string id, int vendor, int product) =>
        Assert.Equal(new UsbId((ushort)vendor, (ushort)product), UsbId.FromInstanceId(id));

    [Fact]
    public void IgnoresIdsWithoutVendor() => Assert.Null(UsbId.FromInstanceId(@"ROOT\SYSTEM\0000"));

    [Fact]
    public void RecommendsTheBrandOfAConnectedWheel()
    {
        var result = HardwareMatcher.Recommend(new[] { Fanatec, Simagic, SimHub }, new[] { new UsbId(0x0EB7, 0x0020) });
        Assert.Equal("Fanatec hardware connected", Assert.Single(result).Value);
        Assert.True(result.ContainsKey("fanatec"));
    }

    [Fact]
    public void SharedVendorIdNeedsTheRightProduct()
    {
        // 0483 is STMicroelectronics: used by many devices, only 0522 is a Simagic base.
        Assert.Empty(HardwareMatcher.Recommend(new[] { Simagic }, new[] { new UsbId(0x0483, 0x5740) }));
        Assert.Single(HardwareMatcher.Recommend(new[] { Simagic }, new[] { new UsbId(0x0483, 0x0522) }));
        Assert.Single(HardwareMatcher.Recommend(new[] { Simagic }, new[] { new UsbId(0x3670, 0x0502) }));
    }

    [Fact]
    public void RecognisesBrandsByDeviceName()
    {
        var heusinkveld = new CatalogApp { Id = "heusinkveld", Name = "SmartControl", HardwareBrand = "Heusinkveld", UsbNames = { "Heusinkveld" } };
        var devices = new Dictionary<UsbId, string>
        {
            [new UsbId(0x30B7, 0x1001)] = "Heusinkveld Sim Pedals Ultimate+",
            [new UsbId(0x1234, 0x0001)] = "HID-compliant mouse",
        };
        Assert.Equal("Heusinkveld hardware connected", HardwareMatcher.Recommend(new[] { heusinkveld }, devices)["heusinkveld"]);
        Assert.Empty(HardwareMatcher.Recommend(new[] { heusinkveld }, new Dictionary<UsbId, string> { [new UsbId(1, 1)] = "USB Input Device" }));
    }
}
