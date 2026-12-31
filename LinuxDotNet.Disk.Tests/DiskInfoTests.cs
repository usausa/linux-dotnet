namespace LinuxDotNet.Disk;

public sealed class DiskInfoTests
{
    [Theory]
    [InlineData("sda", DiskType.Scsi)]
    [InlineData("sdq", DiskType.Scsi)]
    [InlineData("sdaa", DiskType.Scsi)]
    [InlineData("hda", DiskType.Ide)]
    [InlineData("nvme0n1", DiskType.Nvme)]
    [InlineData("mmcblk0", DiskType.Mmc)]
    [InlineData("vda", DiskType.Virtual)]
    [InlineData("xvda", DiskType.Virtual)]
    [InlineData("sr0", DiskType.Unknown)]
    public void DiskTypeIsDeterminedByName(string name, DiskType expected) =>
        Assert.Equal(expected, DiskInfo.GetDiskType(name));

    [Theory]
    [InlineData("sda", true)]
    [InlineData("sdaa", true)]
    [InlineData("nvme0n1", true)]
    [InlineData("vda", true)]
    [InlineData("xvda", true)]
    [InlineData("mmcblk0", true)]
    [InlineData("sda1", false)]
    [InlineData("nvme0n1p1", false)]
    [InlineData("vda1", false)]
    [InlineData("mmcblk0p1", false)]
    [InlineData("loop0", false)]
    [InlineData("ram0", false)]
    [InlineData("dm-0", false)]
    [InlineData("sr0", false)]
    public void PhysicalDiskIsDeterminedByName(string name, bool expected) =>
        Assert.Equal(expected, DiskInfo.IsPhysicalDisk(name));
}
