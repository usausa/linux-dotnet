namespace LinuxDotNet.Disk;

public static class DiskInfoExtensions
{
    private const string SysBlockPath = "/sys/block";
    private const string ProcMountInfoPath = "/proc/self/mountinfo";

    public static IEnumerable<PartitionInfo> GetPartitions(this IDiskInfo disk)
    {
        var diskName = Path.GetFileName(disk.DeviceName);
        var blockPath = Path.Combine(SysBlockPath, diskName);
        if (!Directory.Exists(blockPath))
        {
            yield break;
        }

        var mountPoints = GetMountPoints();

        var index = 0u;
        foreach (var name in Directory.GetDirectories(blockPath).Select(Path.GetFileName).Where(x => (x is not null) && IsPartition(disk.DiskType, diskName, x)).OrderBy(x => x, StringComparer.Ordinal))
        {
            var deviceName = $"/dev/{name}";
            var sectors = Helper.ReadFileAsUInt64(Path.Combine(blockPath, name!, "size")) ?? 0;
            if (!mountPoints.TryGetValue(deviceName, out var mountInfo) &&
                (Helper.ReadFile(Path.Combine(blockPath, name!, "dev")) is { } number))
            {
                mountPoints.TryGetValue(number, out mountInfo);
            }

            yield return new PartitionInfo
            {
                Index = index++,
                DeviceName = deviceName,
                Name = name!,
                Size = sectors * Helper.SectorSize,
                MountPoint = mountInfo?.MountPoint,
                FileSystem = mountInfo?.FileSystem
            };
        }
    }

    private static bool IsPartition(DiskType diskType, string deviceName, string name)
    {
        if (!name.StartsWith(deviceName, StringComparison.Ordinal) || (name.Length <= deviceName.Length))
        {
            return false;
        }

        if (diskType == DiskType.Nvme)
        {
            return (name[deviceName.Length] == 'p') && (name.Length > deviceName.Length + 1) && Char.IsAsciiDigit(name[^1]);
        }

        return Char.IsAsciiDigit(name[^1]);
    }

    private static Dictionary<string, (string MountPoint, string FileSystem)?> GetMountPoints()
    {
        const string separator = " - ";

        var result = new Dictionary<string, (string MountPoint, string FileSystem)?>(StringComparer.Ordinal);

        var mountRange = (Span<Range>)stackalloc Range[6];
        var sourceRange = (Span<Range>)stackalloc Range[3];
        using var reader = new StreamReader(ProcMountInfoPath);
        while (reader.ReadLine() is { } line)
        {
            var span = line.AsSpan();
            var index = span.IndexOf(separator);
            if (index < 0)
            {
                continue;
            }

            var mount = span[..index];
            var source = span[(index + separator.Length)..];
            if ((mount.Split(mountRange, ' ') < 6) || (source.Split(sourceRange, ' ') < 3))
            {
                continue;
            }

            var device = source[sourceRange[1]];
            if (device.StartsWith("/dev/"))
            {
                var mountInfo = (Helper.DecodeOctalEscape(mount[mountRange[4]]), Helper.DecodeOctalEscape(source[sourceRange[0]]));
                result.TryAdd(mount[mountRange[2]].ToString(), mountInfo);
                result.TryAdd(Helper.DecodeOctalEscape(device), mountInfo);
            }
        }

        return result;
    }
}
