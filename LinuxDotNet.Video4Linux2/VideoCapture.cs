namespace LinuxDotNet.Video4Linux2;

using System;
using System.Buffers;
using System.Runtime.InteropServices;

using static LinuxDotNet.Video4Linux2.NativeMethods;

public readonly ref struct FrameBuffer
{
    public ReadOnlySpan<byte> Span { get; }

    public int Length => Span.Length;

    public bool IsEmpty => Span.IsEmpty;

    public uint Sequence { get; }

    public TimeSpan Timestamp { get; }

    public bool IsError { get; }

    internal FrameBuffer(ReadOnlySpan<byte> span, uint sequence, TimeSpan timestamp, bool isError)
    {
        Span = span;
        Sequence = sequence;
        Timestamp = timestamp;
        IsError = isError;
    }

    public byte[] ToArray() => Span.ToArray();
}

#pragma warning disable CA1806
public sealed class VideoCapture : IDisposable
{
    private const int StopTimeout = 5000;

#pragma warning disable CA1003
    public event Action<FrameBuffer>? FrameCaptured;

    public event Action<int>? CaptureFailed;
#pragma warning restore CA1003

    private readonly Lock sync = new();

    private readonly string path;

    private int fd = -1;

    private IntPtr[] buffers = [];

    private int[] bufferLengths = [];

    private Thread? captureThread;

    private volatile bool stopRequested;

    private bool closeRequested;

    public int Width { get; private set; }

    public int Height { get; private set; }

    public PixelFormat PixelFormat { get; private set; }

    public int BytesPerLine { get; private set; }

    public int ImageSize { get; private set; }

    public double FrameRate { get; private set; }

    public int LastError { get; private set; }

    // ReSharper disable once InconsistentlySynchronizedField
    public bool IsOpen => fd >= 0;

    public bool IsCapturing => captureThread is not null;

    public VideoCapture(string path)
    {
        this.path = path;
    }

    public void Dispose()
    {
        Close();
    }

    public bool Open(int width = 640, int height = 480) => Open(width, height, PixelFormat.YUYV);

    public bool Open(int width, int height, PixelFormat pixelFormat)
    {
        lock (sync)
        {
            return OpenCore(width, height, pixelFormat);
        }
    }

    private unsafe bool OpenCore(int width, int height, PixelFormat pixelFormat)
    {
        if (IsOpen)
        {
            return false;
        }

        LastError = 0;

        fd = open(path, O_RDWR | O_CLOEXEC);
        if (fd < 0)
        {
            return OpenFailed(Marshal.GetLastPInvokeError());
        }

        // Set format
        v4l2_format format = default;
        format.type = V4L2_BUF_TYPE_VIDEO_CAPTURE;
        format.fmt.pix.width = (uint)width;
        format.fmt.pix.height = (uint)height;
        format.fmt.pix.pixelformat = (uint)pixelFormat;
        format.fmt.pix.field = V4L2_FIELD_NONE;
        format.fmt.pix.bytesperline = 0;
        format.fmt.pix.sizeimage = 0;
        if (ioctl(fd, VIDIOC_S_FMT, (IntPtr)(&format)) < 0)
        {
            return OpenFailed(Marshal.GetLastPInvokeError());
        }

        if (format.fmt.pix.pixelformat != (uint)pixelFormat)
        {
            return OpenFailed(EINVAL);
        }

        Width = (int)format.fmt.pix.width;
        Height = (int)format.fmt.pix.height;
        PixelFormat = pixelFormat;
        BytesPerLine = (int)format.fmt.pix.bytesperline;
        ImageSize = (int)format.fmt.pix.sizeimage;

        // Request buffers
        v4l2_requestbuffers requestBuffers;
        requestBuffers.count = 4;
        requestBuffers.type = V4L2_BUF_TYPE_VIDEO_CAPTURE;
        requestBuffers.memory = V4L2_MEMORY_MMAP;
        requestBuffers.reserved[0] = 0;
        requestBuffers.reserved[1] = 0;
        if (ioctl(fd, VIDIOC_REQBUFS, (IntPtr)(&requestBuffers)) < 0)
        {
            return OpenFailed(Marshal.GetLastPInvokeError());
        }

        buffers = new IntPtr[requestBuffers.count];
        bufferLengths = new int[requestBuffers.count];

        // Map buffers
        for (uint i = 0; i < requestBuffers.count; i++)
        {
            // Query buffer
            var buffer = default(v4l2_buffer);
            buffer.index = i;
            buffer.type = V4L2_BUF_TYPE_VIDEO_CAPTURE;
            buffer.memory = V4L2_MEMORY_MMAP;
            if (ioctl(fd, VIDIOC_QUERYBUF, (IntPtr)(&buffer)) < 0)
            {
                return OpenFailed(Marshal.GetLastPInvokeError());
            }

            // Memory map
            buffers[i] = mmap(IntPtr.Zero, (int)buffer.length, PROT_READ | PROT_WRITE, MAP_SHARED, fd, (int)buffer.m.offset);
            bufferLengths[i] = (int)buffer.length;
            if (buffers[i] == new IntPtr(-1))
            {
                return OpenFailed(Marshal.GetLastPInvokeError());
            }
        }

        // Frame rate
        v4l2_streamparm parm = default;
        parm.type = V4L2_BUF_TYPE_VIDEO_CAPTURE;
        if (ioctl(fd, VIDIOC_G_PARM, (IntPtr)(&parm)) >= 0)
        {
            var timePerFrame = parm.parm.capture.timeperframe;
            FrameRate = timePerFrame.numerator == 0 ? 0 : (double)timePerFrame.denominator / timePerFrame.numerator;
        }

        return true;
    }

    private bool OpenFailed(int error)
    {
        LastError = error;
        CloseInternal();
        return false;
    }

    private bool QueueAllBuffers()
    {
        for (var i = 0; i < buffers.Length; i++)
        {
            var buffer = default(v4l2_buffer);
            buffer.index = (uint)i;
            buffer.type = V4L2_BUF_TYPE_VIDEO_CAPTURE;
            buffer.memory = V4L2_MEMORY_MMAP;
            if (ioctl(fd, VIDIOC_QBUF, (IntPtr)(&buffer)) < 0)
            {
                return false;
            }
        }

        return true;
    }

    private bool StartStreaming()
    {
        var type = V4L2_BUF_TYPE_VIDEO_CAPTURE;
        if (QueueAllBuffers() && (ioctl(fd, VIDIOC_STREAMON, (IntPtr)(&type)) >= 0))
        {
            LastError = 0;
            return true;
        }

        LastError = Marshal.GetLastPInvokeError();
        StopStreaming();
        return false;
    }

    private void StopStreaming()
    {
        var type = V4L2_BUF_TYPE_VIDEO_CAPTURE;
        ioctl(fd, VIDIOC_STREAMOFF, (IntPtr)(&type));
    }

    public bool SetFrameRate(int fps)
    {
        lock (sync)
        {
            return SetFrameRateCore(fps);
        }
    }

    private bool SetFrameRateCore(int fps)
    {
        if (!IsOpen || (fps <= 0))
        {
            return false;
        }

        // Get parameters
        v4l2_streamparm parm = default;
        parm.type = V4L2_BUF_TYPE_VIDEO_CAPTURE;
        if (ioctl(fd, VIDIOC_G_PARM, (IntPtr)(&parm)) < 0)
        {
            return false;
        }

        // Set parameters
        parm.parm.capture.timeperframe.numerator = 1;
        parm.parm.capture.timeperframe.denominator = (uint)fps;
        if (ioctl(fd, VIDIOC_S_PARM, (IntPtr)(&parm)) < 0)
        {
            return false;
        }

        var timePerFrame = parm.parm.capture.timeperframe;
        FrameRate = timePerFrame.numerator == 0 ? 0 : (double)timePerFrame.denominator / timePerFrame.numerator;

        return true;
    }

    public IReadOnlyList<VideoControl> GetControls()
    {
        lock (sync)
        {
            return IsOpen ? VideoControl.Query(fd) : [];
        }
    }

    public int? GetControl(int id)
    {
        lock (sync)
        {
            return IsOpen ? VideoControl.GetValue(fd, id) : null;
        }
    }

    public bool SetControl(int id, int value)
    {
        lock (sync)
        {
            return IsOpen && VideoControl.SetValue(fd, id, value);
        }
    }

    public bool Close()
    {
        Thread? thread;
        lock (sync)
        {
            if (!IsOpen)
            {
                return true;
            }

            thread = captureThread;
            if (thread is null)
            {
                CloseInternal();
                return true;
            }

            closeRequested = true;
            stopRequested = true;
        }

        return WaitCaptureThread(thread);
    }

    private void CloseInternal()
    {
        for (var i = 0; i < buffers.Length; i++)
        {
            if ((buffers[i] != IntPtr.Zero) && (buffers[i] != new IntPtr(-1)))
            {
                munmap(buffers[i], bufferLengths[i]);
            }

            buffers[i] = IntPtr.Zero;
        }

        if (fd >= 0)
        {
            close(fd);
        }
        fd = -1;
        closeRequested = false;

        Width = 0;
        Height = 0;
        BytesPerLine = 0;
        ImageSize = 0;
        FrameRate = 0;
    }

    public bool Snapshot(IBufferWriter<byte> writer, int timeout = 5000)
    {
        lock (sync)
        {
            return SnapshotCore(writer, timeout);
        }
    }

#if NET11_0_OR_GREATER
    private bool SnapshotCore(IBufferWriter<byte> writer, int timeout)
#else
    private unsafe bool SnapshotCore(IBufferWriter<byte> writer, int timeout)
#endif
    {
        if (!IsOpen || IsCapturing)
        {
            return false;
        }

        if (!StartStreaming())
        {
            return false;
        }

        try
        {
            if (timeout > 0)
            {
                var fds = new pollfd
                {
                    fd = fd,
                    events = POLLIN
                };
                var ready = poll(ref fds, 1, timeout);
                if (ready <= 0)
                {
                    LastError = ready < 0 ? Marshal.GetLastPInvokeError() : 0;
                    return false;
                }
            }

            // De-queue buffer
            var buffer = default(v4l2_buffer);
            buffer.type = V4L2_BUF_TYPE_VIDEO_CAPTURE;
            buffer.memory = V4L2_MEMORY_MMAP;
            if (ioctl(fd, VIDIOC_DQBUF, (IntPtr)(&buffer)) < 0)
            {
                LastError = Marshal.GetLastPInvokeError();
                return false;
            }

            if (buffer.index < buffers.Length)
            {
                var source = new Span<byte>((void*)buffers[buffer.index], (int)buffer.bytesused);
                var span = writer.GetSpan(source.Length);
                source.CopyTo(span);
                writer.Advance(source.Length);
            }

            // Re-queue buffer
            var requeueBuffer = default(v4l2_buffer);
            requeueBuffer.index = buffer.index;
            requeueBuffer.type = V4L2_BUF_TYPE_VIDEO_CAPTURE;
            requeueBuffer.memory = V4L2_MEMORY_MMAP;
            ioctl(fd, VIDIOC_QBUF, (IntPtr)(&requeueBuffer));
        }
        finally
        {
            StopStreaming();
        }

        return true;
    }

    public bool StartCapture()
    {
        lock (sync)
        {
            return StartCaptureCore();
        }
    }

    private bool StartCaptureCore()
    {
        if (!IsOpen || IsCapturing)
        {
            return false;
        }

        if (!StartStreaming())
        {
            return false;
        }

        // Start capture loop
        stopRequested = false;
        captureThread = new Thread(CaptureThread)
        {
            IsBackground = true,
            Name = "V4L2 Capture"
        };
        captureThread.Start();

        return true;
    }

    public bool StopCapture()
    {
        Thread? thread;
        lock (sync)
        {
            thread = captureThread;
            if (thread is null)
            {
                return true;
            }

            stopRequested = true;
        }

        return WaitCaptureThread(thread);
    }

    private static bool WaitCaptureThread(Thread thread) =>
        (thread == Thread.CurrentThread) || thread.Join(StopTimeout);

    private void CaptureThread()
    {
        try
        {
            CaptureLoop();
        }
        finally
        {
            lock (sync)
            {
                StopStreaming();

                captureThread = null;

                if (closeRequested)
                {
                    CloseInternal();
                }
            }
        }
    }

    private void CaptureLoop()
    {
        while (!stopRequested)
        {
            var fds = new pollfd
            {
                fd = fd,
                events = POLLIN
            };
            var ready = poll(ref fds, 1, 100);
            if (ready == 0)
            {
                continue;
            }

            if (ready < 0)
            {
                var error = Marshal.GetLastPInvokeError();
                if (error == EINTR)
                {
                    continue;
                }

                CaptureFailed?.Invoke(error);
                return;
            }

            // De-queue buffer
            var buffer = default(v4l2_buffer);
            buffer.type = V4L2_BUF_TYPE_VIDEO_CAPTURE;
            buffer.memory = V4L2_MEMORY_MMAP;
            if (ioctl(fd, VIDIOC_DQBUF, (IntPtr)(&buffer)) < 0)
            {
                var error = Marshal.GetLastPInvokeError();
                if ((error == EINTR) || (error == EAGAIN))
                {
                    continue;
                }

                CaptureFailed?.Invoke(error);
                return;
            }

            if (buffer.index < buffers.Length)
            {
                // ReSharper disable once RedundantUnsafeContext
                unsafe
                {
                    FrameCaptured?.Invoke(new FrameBuffer(
                        new ReadOnlySpan<byte>((void*)buffers[buffer.index], (int)buffer.bytesused),
                        buffer.sequence,
                        TimeSpan.FromTicks((buffer.tv_sec * TimeSpan.TicksPerSecond) + (buffer.tv_usec * TimeSpan.TicksPerMicrosecond)),
                        (buffer.flags & V4L2_BUF_FLAG_ERROR) != 0));
                }
            }

            // Re-queue buffer
            var requeueBuffer = default(v4l2_buffer);
            requeueBuffer.index = buffer.index;
            requeueBuffer.type = V4L2_BUF_TYPE_VIDEO_CAPTURE;
            requeueBuffer.memory = V4L2_MEMORY_MMAP;
            ioctl(fd, VIDIOC_QBUF, (IntPtr)(&requeueBuffer));
        }
    }
}
