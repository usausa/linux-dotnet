namespace LinuxDotNet.SystemInfo;

public sealed class DeviceClassTests
{
    // ReSharper disable StringLiteralTypo
    [Theory]
    [InlineData("nvme0n1", DeviceClass.Nvme, true)]
    [InlineData("nvme0n1p1", DeviceClass.Nvme, true)]
    [InlineData("mmcblk0p8", DeviceClass.Mmc, true)]
    [InlineData("sda", DeviceClass.ScsiDisk, true)]
    [InlineData("sda16", DeviceClass.ScsiDisk, true)]
    [InlineData("sdq", DeviceClass.ScsiDisk, true)]
    [InlineData("sdaa", DeviceClass.ScsiDisk, true)]
    [InlineData("hda", DeviceClass.IdeHdd, true)]
    [InlineData("vda", DeviceClass.VirtualBlock, true)]
    [InlineData("xvda1", DeviceClass.XenVirtual, true)]
    [InlineData("sr0", DeviceClass.ScsiCdrom, false)]
    [InlineData("dm-0", DeviceClass.DeviceMapper, false)]
    [InlineData("md127", DeviceClass.MdRaid, false)]
    [InlineData("loop0", DeviceClass.Unknown, false)]
    [InlineData("ram0", DeviceClass.Unknown, false)]
    [InlineData("zram0", DeviceClass.Unknown, false)]
    [InlineData("nbd0", DeviceClass.Unknown, false)]
    [InlineData("fd0", DeviceClass.Unknown, false)]
    [InlineData("", DeviceClass.Unknown, false)]
    public void ClassIsDeterminedByName(string name, DeviceClass expected, bool physical)
    {
        // Act
        var deviceClass = DeviceClassExtensions.Parse(System.Text.Encoding.UTF8.GetBytes(name));

        // Assert
        Assert.Equal(expected, deviceClass);
        Assert.Equal(physical, deviceClass.IsPhysicalStorage());
    }

    // ReSharper restore StringLiteralTypo
}
