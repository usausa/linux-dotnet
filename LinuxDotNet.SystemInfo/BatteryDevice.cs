namespace LinuxDotNet.SystemInfo;

using System;
using System.Text;

using static LinuxDotNet.SystemInfo.KernelFileParser;

public sealed class BatteryDevice : IDisposable
{
    private const string PowerSupplyPath = "/sys/class/power_supply";

    private readonly string path;

    private readonly KernelFile? capacityFile;

    private readonly KernelFile? statusFile;

    private readonly KernelFile? voltageFile;

    private readonly KernelFile? currentFile;

    private readonly KernelFile? powerFile;

    private readonly KernelFile? chargeFile;

    private readonly KernelFile? chargeFullFile;

    private readonly KernelFile? energyFile;

    private readonly KernelFile? energyFullFile;

    private byte[] statusBytes = [];

    private bool disposed;

    public DateTime UpdateAt { get; private set; }

    public bool Supported => !String.IsNullOrEmpty(path);

    public int? Capacity { get; private set; }

    public string Status { get; private set; } = string.Empty;

    // uV
    public long? Voltage { get; private set; }

    // uA
    public long? Current { get; private set; }

    // uW
    public long? Power { get; private set; }

    // uAh
    public long? Charge { get; private set; }

    // uAh
    public long? ChargeFull { get; private set; }

    // uWh
    public long? Energy { get; private set; }

    // uWh
    public long? EnergyFull { get; private set; }

    //--------------------------------------------------------------------------------
    // Constructor
    //--------------------------------------------------------------------------------

    private BatteryDevice(string path)
    {
        this.path = path;
        if (!Supported)
        {
            return;
        }

        capacityFile = CreateValueFile(path, "capacity");
        statusFile = CreateValueFile(path, "status");
        voltageFile = CreateValueFile(path, "voltage_now");
        currentFile = CreateValueFile(path, "current_now");
        powerFile = CreateValueFile(path, "power_now");
        chargeFile = CreateValueFile(path, "charge_now");
        chargeFullFile = CreateValueFile(path, "charge_full");
        energyFile = CreateValueFile(path, "energy_now");
        energyFullFile = CreateValueFile(path, "energy_full");
    }

    internal static BatteryDevice Create()
    {
        var instance = new BatteryDevice(FindBattery());
        instance.Update();
        return instance;
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        capacityFile?.Dispose();
        statusFile?.Dispose();
        voltageFile?.Dispose();
        currentFile?.Dispose();
        powerFile?.Dispose();
        chargeFile?.Dispose();
        chargeFullFile?.Dispose();
        energyFile?.Dispose();
        energyFullFile?.Dispose();
    }

    //--------------------------------------------------------------------------------
    // Update
    //--------------------------------------------------------------------------------

    public bool Update()
    {
        ObjectDisposedException.ThrowIf(disposed, this);

        if (statusFile is null)
        {
            return false;
        }

        var readable = statusFile.Read();
        var capacity = ReadValue(capacityFile, ref readable);
        var voltage = ReadValue(voltageFile, ref readable);
        var current = ReadValue(currentFile, ref readable);
        var power = ReadValue(powerFile, ref readable);
        var charge = ReadValue(chargeFile, ref readable);
        var chargeFull = ReadValue(chargeFullFile, ref readable);
        var energy = ReadValue(energyFile, ref readable);
        var energyFull = ReadValue(energyFullFile, ref readable);
        if (!readable)
        {
            return false;
        }

        Capacity = (int?)capacity;
        UpdateStatus(TrimEnd(statusFile.Content));
        Voltage = voltage;
        Current = current;
        Power = power;
        Charge = charge;
        ChargeFull = chargeFull;
        Energy = energy;
        EnergyFull = energyFull;

        UpdateAt = DateTime.Now;

        return true;
    }

    private static long? ReadValue(KernelFile? file, ref bool readable)
    {
        if ((file is null) || !file.Read())
        {
            return null;
        }

        readable = true;
        return ParseInt64(TrimEnd(file.Content));
    }

    private void UpdateStatus(ReadOnlySpan<byte> value)
    {
        if (value.SequenceEqual(statusBytes))
        {
            return;
        }

        statusBytes = value.ToArray();
        Status = Encoding.UTF8.GetString(value);
    }

    //--------------------------------------------------------------------------------
    // Helper
    //--------------------------------------------------------------------------------

    private static string FindBattery()
    {
        if (Directory.Exists(PowerSupplyPath))
        {
            try
            {
                foreach (var dir in Directory.GetDirectories(PowerSupplyPath).Order(StringComparer.Ordinal))
                {
                    var file = Path.Combine(dir, "type");
                    if (FileHelper.TryReadText(file, out var type) &&
                        type.AsSpan().Trim().StartsWith("Battery", StringComparison.OrdinalIgnoreCase) &&
                        (FileHelper.ReadTrimmedText(Path.Combine(dir, "scope")) != "Device"))
                    {
                        return dir;
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Ignore
            }
        }

        return string.Empty;
    }

    private static KernelFile CreateValueFile(string path, string name) =>
        new(Path.Combine(path, name), bufferSize: 64, singleRead: true);
}
