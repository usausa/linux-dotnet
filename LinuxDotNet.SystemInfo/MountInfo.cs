namespace LinuxDotNet.SystemInfo;

using System.Text;

[Flags]
public enum MountOption
{
    None = 0,
    // Read/Write options
    ReadOnly = 1 << 0,
    ReadWrite = 1 << 1,
    // Security options
    NoSuid = 1 << 2,
    NoExec = 1 << 3,
    NoDev = 1 << 4,
    // Time options
    NoAccessTime = 1 << 5,
    RelativeAccessTime = 1 << 6,
    StrictAccessTime = 1 << 7,
    // Synchronization options
    Sync = 1 << 8,
    Async = 1 << 9,
    DirectorySync = 1 << 10,
    // Other common options
    NoUser = 1 << 11,
    User = 1 << 12,
    Auto = 1 << 13,
    NoAuto = 1 << 14,
    Defaults = 1 << 15
}

public static class MountOptionExtensions
{
    public static bool IsReadonly(this MountOption option) => (option & MountOption.ReadOnly) != 0;
}

public sealed class MountInfo
{
    // ReSharper disable StringLiteralTypo
    private static readonly HashSet<string> LocalFileSystems = new(StringComparer.OrdinalIgnoreCase)
    {
        "ext2", "ext3", "ext4", "xfs", "btrfs", "zfs", "ntfs", "vfat", "fat32", "exfat",
        "f2fs", "jfs", "reiserfs", "ufs", "hfs", "hfsplus", "apfs"
    };

    private static readonly HashSet<string> VirtualFileSystems = new(StringComparer.OrdinalIgnoreCase)
    {
        "sysfs", "proc", "devtmpfs", "devpts", "tmpfs", "securityfs", "cgroup", "cgroup2",
        "pstore", "bpf", "debugfs", "tracefs", "hugetlbfs", "mqueue", "configfs", "fusectl",
        "ramfs", "rpc_pipefs", "overlay", "aufs", "squashfs",
        "autofs", "binfmt_misc", "efivarfs", "nsfs", "selinuxfs", "smackfs", "apparmorfs",
        "resctrl", "cpuset", "nfsd", "rootfs",
        "fuse.lxcfs", "fuse.portal", "fuse.gvfsd-fuse", "fuse.snapfuse", "fuse.squashfuse"
    };

    private static readonly Dictionary<string, MountOption> OptionMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ro"] = MountOption.ReadOnly,
        ["rw"] = MountOption.ReadWrite,
        ["nosuid"] = MountOption.NoSuid,
        ["noexec"] = MountOption.NoExec,
        ["nodev"] = MountOption.NoDev,
        ["noatime"] = MountOption.NoAccessTime,
        ["relatime"] = MountOption.RelativeAccessTime,
        ["strictatime"] = MountOption.StrictAccessTime,
        ["sync"] = MountOption.Sync,
        ["async"] = MountOption.Async,
        ["dirsync"] = MountOption.DirectorySync,
        ["nouser"] = MountOption.NoUser,
        ["user"] = MountOption.User,
        ["auto"] = MountOption.Auto,
        ["noauto"] = MountOption.NoAuto,
        ["defaults"] = MountOption.Defaults
    };
    // ReSharper restore StringLiteralTypo

    private static readonly Dictionary<string, MountOption>.AlternateLookup<ReadOnlySpan<char>> OptionLookup = OptionMap.GetAlternateLookup<ReadOnlySpan<char>>();

    internal string DeviceNumber { get; }

    public string MountPoint { get; }

    public string FileSystem { get; }

    public string DeviceName { get; }

    public MountOption Option { get; }

    public bool IsLocal { get; }

    //--------------------------------------------------------------------------------
    // Constructor
    //--------------------------------------------------------------------------------

    private MountInfo(string deviceNumber, string mountPoint, string fileSystem, string deviceName, MountOption option)
    {
        DeviceNumber = deviceNumber;
        MountPoint = mountPoint;
        FileSystem = fileSystem;
        DeviceName = deviceName;
        Option = option;
        IsLocal = LocalFileSystems.Contains(fileSystem);
    }

    //--------------------------------------------------------------------------------
    // Factory
    //--------------------------------------------------------------------------------

    public static IReadOnlyList<MountInfo> GetMounts(bool includeVirtual = false)
    {
        return GetMountsCore(x => includeVirtual || (!VirtualFileSystems.Contains(x.FileSystem) && (x.DeviceName != "none")));
    }

    internal static IReadOnlyList<MountInfo> GetMountsForDevice(string deviceName, string deviceNumber)
    {
        var devicePath = $"/dev/{deviceName}";
        return GetMountsCore(x => (x.DeviceNumber == deviceNumber) || (x.DeviceName == devicePath));
    }

    private static List<MountInfo> GetMountsCore(Func<MountInfo, bool> filter)
    {
        const string separator = " - ";

        var list = new List<MountInfo>();

        var mountRange = (Span<Range>)stackalloc Range[7];
        var sourceRange = (Span<Range>)stackalloc Range[3];
        using var reader = new StreamReader("/proc/self/mountinfo");
        while (reader.ReadLine() is { } line)
        {
            var span = line.AsSpan();
            var index = span.IndexOf(separator);
            if (index < 0)
            {
                continue;
            }

            var target = span[..index];
            var source = span[(index + separator.Length)..];
            if ((target.Split(mountRange, ' ') < 6) || (source.Split(sourceRange, ' ') < 3))
            {
                continue;
            }

            var deviceNumber = target[mountRange[2]].ToString();
            var mountPoint = DecodeOctalEscape(target[mountRange[4]]);
            var fsType = DecodeOctalEscape(source[sourceRange[0]]);
            var device = DecodeOctalEscape(source[sourceRange[1]]);
            var option = ParseOption(target[mountRange[5]]) | ParseOption(source[sourceRange[2]]);
            if (option.IsReadonly())
            {
                option &= ~MountOption.ReadWrite;
            }

            var mount = new MountInfo(deviceNumber, mountPoint, fsType, device, option);

            if (filter(mount))
            {
                list.Add(mount);
            }
        }

        return list;
    }

    //--------------------------------------------------------------------------------
    // Helper
    //--------------------------------------------------------------------------------

    private static MountOption ParseOption(ReadOnlySpan<char> value)
    {
        var option = MountOption.None;
        while (!value.IsEmpty)
        {
            var commaIndex = value.IndexOf(',');
            var key = commaIndex >= 0 ? value[..commaIndex] : value;
            if (TryGetOption(key, out var flag))
            {
                option |= flag;
            }

            if (commaIndex < 0)
            {
                break;
            }

            value = value[(commaIndex + 1)..];
        }

        return option;
    }

    private static bool TryGetOption(ReadOnlySpan<char> key, out MountOption value)
    {
        return OptionLookup.TryGetValue(key, out value);
    }

    private static bool IsOctalDigit(char value) => value is >= '0' and <= '7';

    private static string DecodeOctalEscape(ReadOnlySpan<char> value)
    {
        var index = value.IndexOf('\\');
        if (index < 0)
        {
            return value.ToString();
        }

        var builder = new StringBuilder(value.Length);
        while (true)
        {
            builder.Append(value[..index]);

            if ((index + 3 < value.Length) &&
                IsOctalDigit(value[index + 1]) &&
                IsOctalDigit(value[index + 2]) &&
                IsOctalDigit(value[index + 3]))
            {
                var code = ((value[index + 1] - '0') * 64) + ((value[index + 2] - '0') * 8) + (value[index + 3] - '0');
                builder.Append((char)code);
                value = value[(index + 4)..];
            }
            else
            {
                builder.Append('\\');
                value = value[(index + 1)..];
            }

            index = value.IndexOf('\\');
            if (index < 0)
            {
                builder.Append(value);
                return builder.ToString();
            }
        }
    }
}
