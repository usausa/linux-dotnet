namespace LinuxDotNet.SystemInfo;

using System.Globalization;

public sealed class KernelInfo
{
    public string OsType { get; }

    public string OsRelease { get; }

    public string KernelVersion { get; }

    public string? OsProductVersion { get; private set; }

    public string? OsName { get; private set; }

    public string? OsPrettyName { get; private set; }

    public string? OsId { get; private set; }

    public long MaxProcesses { get; }

    public long MaxFiles { get; }

    public long MaxFilesPerProcess { get; }

    public DateTimeOffset BootTime { get; private set; }

    //--------------------------------------------------------------------------------
    // Constructor
    //--------------------------------------------------------------------------------

    // ReSharper disable StringLiteralTypo
    private KernelInfo()
    {
        OsType = ReadProcFile("sys/kernel/ostype");
        OsRelease = ReadProcFile("sys/kernel/osrelease");
        KernelVersion = ReadProcFile("sys/kernel/version");

        ParseOsRelease();

        MaxProcesses = ReadProcFileAsInt64("sys/kernel/pid_max");
        MaxFiles = ReadProcFileAsInt64("sys/fs/file-max");
        MaxFilesPerProcess = ReadProcFileAsInt64("sys/fs/nr_open");

        ParseBootTime();
    }
    // ReSharper restore StringLiteralTypo

    internal static KernelInfo Create() => new();

    //--------------------------------------------------------------------------------
    // Helper
    //--------------------------------------------------------------------------------

    private void ParseOsRelease()
    {
        var path = "/etc/os-release";
        if (!File.Exists(path))
        {
            path = "/usr/lib/os-release";
            if (!File.Exists(path))
            {
                return;
            }
        }

        try
        {
            using var reader = new StreamReader(path);
            while (reader.ReadLine() is { } line)
            {
                var span = line.AsSpan();

                var index = span.IndexOf('=');
                if (index < 0)
                {
                    continue;
                }

                switch (span[..index])
                {
                    case "VERSION_ID":
                        OsProductVersion = ExtractValue(line, index);
                        break;
                    case "NAME":
                        OsName = ExtractValue(line, index);
                        break;
                    case "PRETTY_NAME":
                        OsPrettyName = ExtractValue(line, index);
                        break;
                    case "ID":
                        OsId = ExtractValue(line, index);
                        break;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Ignore
        }

        return;

        static string ExtractValue(ReadOnlySpan<char> span, int index) => span[(index + 1)..].Trim('"').ToString();
    }

    // ReSharper disable StringLiteralTypo
    private void ParseBootTime()
    {
        using var reader = new StreamReader("/proc/stat");
        while (reader.ReadLine() is { } line)
        {
            var span = line.AsSpan();
            if (span.StartsWith("btime"))
            {
                BootTime = DateTimeOffset.FromUnixTimeSeconds(ExtractInt64(span));
                return;
            }
        }

        BootTime = DateTimeOffset.MinValue;

        return;

        static long ExtractInt64(ReadOnlySpan<char> span)
        {
            var range = (Span<Range>)stackalloc Range[3];
            return (span.Split(range, ' ', StringSplitOptions.RemoveEmptyEntries) > 1) && Int64.TryParse(span[range[1]], CultureInfo.InvariantCulture, out var result) ? result : 0;
        }
    }
    // ReSharper restore StringLiteralTypo

    private static string ReadProcFile(string file)
    {
        return FileHelper.ReadTrimmedText($"/proc/{file}");
    }

    private static long ReadProcFileAsInt64(string file)
    {
        var value = ReadProcFile(file);
        return Int64.TryParse(value, CultureInfo.InvariantCulture, out var result) ? result : 0;
    }
}
