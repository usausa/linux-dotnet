namespace LinuxDotNet.GameInput;

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

using static LinuxDotNet.GameInput.NativeMethods;

public sealed class GameController : IDisposable
{
    private const int DevicePollTimeout = 100;

#pragma warning disable CA1003
    public event Action<byte, bool>? ButtonChanged;

    public event Action<byte, short>? AxisChanged;

    public event Action<bool>? ConnectionChanged;
#pragma warning restore CA1003

    private static readonly TimeSpan ReconnectInterval = TimeSpan.FromSeconds(2);

    private static readonly TimeSpan StopWait = TimeSpan.FromSeconds(5);

    private readonly object sync = new();

    private readonly string deviceFile;

    private bool disposed;

    private Thread? processingThread;

    private volatile bool stopRequested;

    private bool connected;

    private readonly bool[] buttonInitialized = new bool[256];
    private readonly bool[] axisInitialized = new bool[256];
    private readonly bool[] buttons = new bool[256];
    private readonly short[] axis = new short[256];
    private readonly short[] axisRest = new short[256];

    public bool IsConnected => Volatile.Read(ref connected);

    public GameController(string deviceFile = "/dev/input/js0")
    {
        this.deviceFile = deviceFile;
    }

    public void Start()
    {
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(disposed, this);

            if (processingThread is not null)
            {
                return;
            }

            stopRequested = false;
            processingThread = new Thread(ProcessThread)
            {
                IsBackground = true,
                Name = "Game Controller"
            };
            processingThread.Start();
        }
    }

    public bool Stop()
    {
        Thread? thread;
        lock (sync)
        {
            thread = processingThread;
            if (thread is null)
            {
                return true;
            }

            stopRequested = true;
            Monitor.PulseAll(sync);
        }

        return (thread == Thread.CurrentThread) || thread.Join(StopWait);
    }

    public void Dispose()
    {
        lock (sync)
        {
            disposed = true;
        }

        Stop();
    }

    public bool GetButtonPressed(byte address) => Volatile.Read(ref buttons[address]);

    public short GetAxisValue(byte address) => Volatile.Read(ref axis[address]);

#pragma warning disable CA1031
    private void RaiseButtonChanged(byte address, bool value)
    {
        try
        {
            ButtonChanged?.Invoke(address, value);
        }
        catch
        {
            // Ignore
        }
    }

    private void RaiseAxisChanged(byte address, short value)
    {
        try
        {
            AxisChanged?.Invoke(address, value);
        }
        catch
        {
            // Ignore
        }
    }

    private void RaiseConnectionChanged(bool value)
    {
        try
        {
            ConnectionChanged?.Invoke(value);
        }
        catch
        {
            // Ignore
        }
    }
#pragma warning restore CA1031

    private void UpdateConnectionState(bool value)
    {
        if (connected == value)
        {
            return;
        }

        Volatile.Write(ref connected, value);

        if (value)
        {
            for (var i = 0; i < buttons.Length; i++)
            {
                Volatile.Write(ref buttons[i], false);
            }
            for (var i = 0; i < axis.Length; i++)
            {
                Volatile.Write(ref axis[i], 0);
            }
            axisRest.AsSpan().Clear();
            buttonInitialized.AsSpan().Clear();
            axisInitialized.AsSpan().Clear();
        }
        else
        {
            for (var i = 0; i < buttons.Length; i++)
            {
                if (buttons[i])
                {
                    Volatile.Write(ref buttons[i], false);
                    RaiseButtonChanged((byte)i, false);
                }
            }
            for (var i = 0; i < axis.Length; i++)
            {
                if (axis[i] != axisRest[i])
                {
                    Volatile.Write(ref axis[i], axisRest[i]);
                    RaiseAxisChanged((byte)i, axisRest[i]);
                }
            }
        }

        RaiseConnectionChanged(value);
    }

    private void ProcessThread()
    {
        try
        {
            while (!stopRequested)
            {
                ProcessDevice();

                // Retry wait
                lock (sync)
                {
                    if (!stopRequested)
                    {
                        Monitor.Wait(sync, ReconnectInterval);
                    }
                }
            }
        }
        finally
        {
            lock (sync)
            {
                processingThread = null;
            }
        }
    }

    private void ProcessDevice()
    {
        using var stream = OpenDevice();
        if (stream is null)
        {
            return;
        }

        // Connected
        UpdateConnectionState(true);

        ProcessMessages(stream);

        // Disconnected
        UpdateConnectionState(false);
    }

    private FileStream? OpenDevice()
    {
        if (!File.Exists(deviceFile))
        {
            return null;
        }

        try
        {
            return new FileStream(deviceFile, FileMode.Open, FileAccess.Read, FileShare.Read, 0, false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private void ProcessMessages(FileStream stream)
    {
        const int messageSize = 8;
        var message = ArrayPool<byte>.Shared.Rent(messageSize);
        try
        {
            var fd = (int)stream.SafeFileHandle.DangerousGetHandle();

            while (!stopRequested)
            {
                var pollFd = new pollFd
                {
                    fd = fd,
                    events = POLLIN
                };
                var result = poll(ref pollFd, 1, DevicePollTimeout);

                if (result == 0)
                {
                    // Timeout & retry
                    continue;
                }
                if (result < 0)
                {
                    var error = Marshal.GetLastPInvokeError();
                    if (error == EINTR)
                    {
                        // Interrupted & retry
                        continue;
                    }

                    return;
                }

                if ((pollFd.revents & (POLLERR | POLLHUP | POLLNVAL)) != 0)
                {
                    return;
                }

                if ((pollFd.revents & POLLIN) == 0)
                {
                    // No data & retry
                    continue;
                }

                if (!TryReadMessage(stream, message.AsSpan(0, messageSize)))
                {
                    return;
                }

                var address = GetAddress(message);
                if (HasConfiguration(message))
                {
                    if (IsButton(message))
                    {
                        buttonInitialized[address] = true;
                        buttons[address] = IsButtonPressed(message);
                    }
                    if (IsAxis(message))
                    {
                        axisInitialized[address] = true;
                        axis[address] = GetAxisValue(message);
                        axisRest[address] = axis[address];
                    }
                }
                else
                {
                    if (IsButton(message))
                    {
                        var newValue = IsButtonPressed(message);
                        if (!buttonInitialized[address] || (buttons[address] != newValue))
                        {
                            buttonInitialized[address] = true;
                            Volatile.Write(ref buttons[address], newValue);

                            RaiseButtonChanged(address, newValue);
                        }
                    }
                    if (IsAxis(message))
                    {
                        var newValue = GetAxisValue(message);
                        if (!axisInitialized[address] || (axis[address] != newValue))
                        {
                            axisInitialized[address] = true;
                            Volatile.Write(ref axis[address], newValue);

                            RaiseAxisChanged(address, newValue);
                        }
                    }
                }
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(message);
        }
    }

    private static bool TryReadMessage(FileStream stream, Span<byte> message)
    {
        try
        {
            return stream.Read(message) == message.Length;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool HasConfiguration(ReadOnlySpan<byte> message) => IsFlagSet(message[6], 0x80);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsButton(ReadOnlySpan<byte> message) => IsFlagSet(message[6], 0x01);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsAxis(ReadOnlySpan<byte> message) => IsFlagSet(message[6], 0x02);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsButtonPressed(ReadOnlySpan<byte> message) => message[4] == 0x01;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte GetAddress(ReadOnlySpan<byte> message) => message[7];

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static short GetAxisValue(ReadOnlySpan<byte> message) => BinaryPrimitives.ReadInt16LittleEndian(message[4..6]);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsFlagSet(byte value, byte flag) => (value & flag) == flag;
}
