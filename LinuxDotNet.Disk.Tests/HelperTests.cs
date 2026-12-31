namespace LinuxDotNet.Disk;

public sealed class HelperTests
{
    [Theory]
    [InlineData("/mnt/disk", "/mnt/disk")]
    [InlineData("/mnt/my\\040disk", "/mnt/my disk")]
    [InlineData("/mnt/a\\011b\\134c", "/mnt/a\tb\\c")]
    [InlineData("/mnt/a\\04", "/mnt/a\\04")]
    public void OctalEscapeIsDecoded(string value, string expected) =>
        Assert.Equal(expected, Helper.DecodeOctalEscape(value));
}
