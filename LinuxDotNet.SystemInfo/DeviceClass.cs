namespace LinuxDotNet.SystemInfo;

public enum DeviceClass
{
    Unknown = 0,
    IdeHdd = 3,
    ScsiDisk = 8,
    ScsiCdrom = 11,
    Mmc = 179,
    XenVirtual = 202,
    VirtualBlock = 252,
    DeviceMapper = 253,
    MdRaid = 254,
    Nvme = 259
}

internal static class DeviceClassExtensions
{
    public static bool IsPhysicalStorage(this DeviceClass deviceClass) =>
        deviceClass switch
        {
            DeviceClass.IdeHdd => true,
            DeviceClass.ScsiDisk => true,
            DeviceClass.Mmc => true,
            DeviceClass.XenVirtual => true,
            DeviceClass.VirtualBlock => true,
            DeviceClass.Nvme => true,
            _ => false
        };

    // ReSharper disable StringLiteralTypo
    public static DeviceClass Parse(ReadOnlySpan<byte> name)
    {
        if (name.StartsWith("nvme"u8))
        {
            return DeviceClass.Nvme;
        }

        if (name.StartsWith("mmcblk"u8))
        {
            return DeviceClass.Mmc;
        }

        if (name.StartsWith("xvd"u8))
        {
            return DeviceClass.XenVirtual;
        }

        if (name.StartsWith("dm-"u8))
        {
            return DeviceClass.DeviceMapper;
        }

        if (name.StartsWith("md"u8))
        {
            return DeviceClass.MdRaid;
        }

        if (name.StartsWith("sr"u8))
        {
            return DeviceClass.ScsiCdrom;
        }

        if ((name.Length < 3) || (name[1] != (byte)'d') || (name[2] is not (>= (byte)'a' and <= (byte)'z')))
        {
            return DeviceClass.Unknown;
        }

        return name[0] switch
        {
            (byte)'s' => DeviceClass.ScsiDisk,
            (byte)'h' => DeviceClass.IdeHdd,
            (byte)'v' => DeviceClass.VirtualBlock,
            _ => DeviceClass.Unknown
        };
    }
    // ReSharper restore StringLiteralTypo
}
