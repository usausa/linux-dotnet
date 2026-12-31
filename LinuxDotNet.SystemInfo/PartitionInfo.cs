namespace LinuxDotNet.SystemInfo;

using System.Globalization;
using System.Text;

using static LinuxDotNet.SystemInfo.KernelFileParser;

public sealed class PartitionInfo
{
    internal string DeviceNumber { get; init; } = string.Empty;

    public string Name { get; init; } = default!;

    public DeviceClass DeviceClass { get; init; }

    public int No { get; init; }

    public ulong Blocks { get; init; }

    //--------------------------------------------------------------------------------
    // Factory
    //--------------------------------------------------------------------------------

    internal static IReadOnlyList<PartitionInfo> GetPartitions(bool includeAll = false) =>
        Parse(File.ReadAllBytes("/proc/partitions"), includeAll);

    internal static IReadOnlyList<PartitionInfo> Parse(ReadOnlySpan<byte> content, bool includeAll)
    {
        var partitions = new List<PartitionInfo>();

        _ = TryReadLine(ref content, out _);
        while (TryReadLine(ref content, out var line))
        {
            var major = ParseInt32(NextToken(ref line));
            var minor = ParseInt32(NextToken(ref line));
            var blocks = ParseUInt64(NextToken(ref line));
            var name = NextToken(ref line);
            if (name.IsEmpty)
            {
                continue;
            }

            var deviceClass = DeviceClassExtensions.Parse(name);
            if (!includeAll && !deviceClass.IsPhysicalStorage())
            {
                continue;
            }

            partitions.Add(new PartitionInfo
            {
                DeviceNumber = String.Create(CultureInfo.InvariantCulture, $"{major}:{minor}"),
                Name = Encoding.UTF8.GetString(name),
                DeviceClass = deviceClass,
                No = minor,
                Blocks = blocks
            });
        }

        return partitions;
    }

    //--------------------------------------------------------------------------------
    // Mount
    //--------------------------------------------------------------------------------

    public IReadOnlyList<MountInfo> GetMounts() => MountInfo.GetMountsForDevice(Name, DeviceNumber);
}
