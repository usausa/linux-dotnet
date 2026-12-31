namespace LinuxDotNet.InputEvent;

using System.IO;
using System.Runtime.InteropServices;
using System.Text;

using Microsoft.Win32.SafeHandles;

using static LinuxDotNet.InputEvent.NativeMethods;

public sealed unsafe class EventDevice : IDisposable
{
    private static readonly int BufferSize = sizeof(input_event);

    private readonly Lock sync = new();

    private readonly string path;

    private FileStream? stream;

    public bool IsOpen => stream is not null;

    public EventDevice(string path)
    {
        this.path = path;
    }

    public void Dispose()
    {
        Close();
    }

    public string? GetDeviceName()
    {
        lock (sync)
        {
            if (stream is null)
            {
                return null;
            }

            var fd = (int)stream.SafeFileHandle.DangerousGetHandle();
            Span<byte> buff = stackalloc byte[256];
            fixed (byte* ptr = buff)
            {
                var result = ioctl(fd, EVIOCGNAME, ptr);
                if (result >= 0)
                {
                    return Encoding.UTF8.GetString(buff[..result]).TrimEnd('\0');
                }
            }

            return null;
        }
    }

    public bool Open(bool grab = false)
    {
        lock (sync)
        {
            if (stream is not null)
            {
                return false;
            }

            stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 0, false);

            if (grab)
            {
                var fd = (int)stream.SafeFileHandle.DangerousGetHandle();
                var result = ioctl(fd, EVIOCGRAB, 1);
                if (result < 0)
                {
                    var error = Marshal.GetLastPInvokeError();
                    stream.Dispose();
                    stream = null;
                    throw new IOException($"Grab failed. error=[{error}]");
                }
            }

            return true;
        }
    }

    public void Close()
    {
        lock (sync)
        {
            if (stream is null)
            {
                return;
            }

            var fd = (int)stream.SafeFileHandle.DangerousGetHandle();
            _ = ioctl(fd, EVIOCREVOKE, 0);

            stream.Dispose();
            stream = null;
        }
    }

    public bool Read(out EventResult result, int timeout = -1)
    {
        result = default;

        FileStream current;
        SafeFileHandle handle;
        var referenced = false;
        lock (sync)
        {
            if (stream is null)
            {
                return false;
            }

            current = stream;
            handle = current.SafeFileHandle;
            handle.DangerousAddRef(ref referenced);
        }

        try
        {
            var fd = (int)handle.DangerousGetHandle();

            var pollFd = new pollFd
            {
                fd = fd,
                events = POLLIN,
                revents = 0
            };

            var pollResult = poll(ref pollFd, 1, timeout);
            var error = Marshal.GetLastPInvokeError();

            lock (sync)
            {
                if (stream != current)
                {
                    return false;
                }

                if (pollResult == 0)
                {
                    // Timeout
                    return false;
                }

                if (pollResult < 0)
                {
                    if (error == EINTR)
                    {
                        // Interrupted
                        return false;
                    }

                    throw new IOException($"Poll failed. error=[{error}]");
                }

                if ((pollFd.revents & (POLLERR | POLLHUP | POLLNVAL)) != 0)
                {
                    throw new IOException($"Poll device error. revents=[{pollFd.revents}]");
                }

                if ((pollFd.revents & POLLIN) == 0)
                {
                    // No data
                    return false;
                }

                Span<byte> buffer = stackalloc byte[BufferSize];
                var bytesRead = current.Read(buffer);
                if (bytesRead < BufferSize)
                {
                    throw new IOException("Device disconnected or stream ended unexpectedly.");
                }

                fixed (byte* ptr = buffer)
                {
                    var ie = (input_event*)ptr;
                    result = new EventResult
                    {
                        Timestamp = new TimeSpan((ie->tv_sec * 10000000) + (ie->tv_usec * 10)),
                        Type = (EventType)ie->type,
                        Code = ie->code,
                        Value = ie->value
                    };
                }

                return true;
            }
        }
        finally
        {
            if (referenced)
            {
                handle.DangerousRelease();
            }
        }
    }
}
