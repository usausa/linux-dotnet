namespace LinuxDotNet.SystemInfo;

public sealed class PartitionInfoTests
{
    // ReSharper disable StringLiteralTypo
    private static ReadOnlySpan<byte> Content =>
        "major minor  #blocks  name\n"u8 +
        "\n"u8 +
        "   7        0      65536 loop0\n"u8 +
        "   8        0  500107608 sda\n"u8 +
        "   8        1     524288 sda1\n"u8 +
        "  65        0  500107608 sdq\n"u8 +
        " 254        0   20971520 vda\n"u8 +
        " 259        3    1048576 mmcblk0p8\n"u8;
    // ReSharper restore StringLiteralTypo

    [Fact]
    public void HeaderIsSkipped()
    {
        // Act
        var partitions = PartitionInfo.Parse(Content, true);

        // Assert
        Assert.Equal(["loop0", "sda", "sda1", "sdq", "vda", "mmcblk0p8"], partitions.Select(static x => x.Name));
    }
}
