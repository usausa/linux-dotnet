namespace LinuxDotNet.Disk;

using System.Globalization;
using System.Text;

internal static class Helper
{
    public const uint SectorSize = 512;

    public static short KelvinToCelsius(ushort value) => (short)(value > 0 ? value - 273 : Int16.MinValue);

    private static bool TryReadTrimmedText(string path, out string value)
    {
        if (!File.Exists(path))
        {
            value = string.Empty;
            return false;
        }

        try
        {
            value = File.ReadAllText(path).Trim();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            value = string.Empty;
            return false;
        }
    }

    public static string? ReadFile(string path)
    {
        if (!TryReadTrimmedText(path, out var content))
        {
            return null;
        }

        return String.IsNullOrWhiteSpace(content) ? null : content;
    }

    public static ulong? ReadFileAsUInt64(string path)
    {
        var str = ReadFile(path);
        return (str is not null) && UInt64.TryParse(str, CultureInfo.InvariantCulture, out var value) ? value : null;
    }

    public static uint? ReadFileAsUInt32(string path)
    {
        var str = ReadFile(path);
        return (str is not null) && UInt32.TryParse(str, CultureInfo.InvariantCulture, out var value) ? value : null;
    }

    public static bool? ReadFileAsBool(string path)
    {
        var str = ReadFile(path);
        return str switch
        {
            "1" => true,
            "0" => false,
            _ => null
        };
    }

    public static string DecodeOctalEscape(ReadOnlySpan<char> value)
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

    private static bool IsOctalDigit(char value) => value is >= '0' and <= '7';
}
