namespace LinuxDotNet.Video4Linux2;

using Example.Video4Linux2.ConsoleApp;

public sealed class ImageHelperTests
{
    private const int Width = 4;

    private const int Height = 2;

    private const int Size = Width * Height * 4;

    private const int Guard = 256;

    [Fact]
    public void RowPaddingIsSkipped()
    {
        // Arrange
        const int stride = (Width * 2) + 8;
        var source = new byte[stride * Height];
        source.AsSpan().Fill(0xFF);
        for (var y = 0; y < Height; y++)
        {
            FillGray(source.AsSpan(y * stride, Width * 2));
        }

        var output = new byte[Size + Guard];

        // Act
        ImageHelper.ConvertYUYV2RGBA(source, output.AsSpan(0, Size), Width, Height, stride);

        // Assert
        Assert.All(output[..Size].Chunk(4), static x => Assert.Equal([128, 128, 128, 255], x));
        Assert.All(output[Size..], static x => Assert.Equal(0, x));
    }

    [Fact]
    public void BytesAfterImageAreIgnored()
    {
        // Arrange
        const int stride = Width * 2;
        var source = new byte[(stride * Height) + 64];
        FillGray(source);
        var output = new byte[Size + Guard];

        // Act
        ImageHelper.ConvertYUYV2RGBA(source, output.AsSpan(0, Size), Width, Height, stride);

        // Assert
        Assert.All(output[..Size].Chunk(4), static x => Assert.Equal([128, 128, 128, 255], x));
        Assert.All(output[Size..], static x => Assert.Equal(0, x));
    }

    [Fact]
    public void SmallOutputIsRejected()
    {
        // Arrange
        const int stride = Width * 2;
        var source = new byte[stride * Height];
        var output = new byte[Size - 1];

        // Act & Assert
        Assert.Throws<ArgumentException>(() => ImageHelper.ConvertYUYV2RGBA(source, output, Width, Height, stride));
    }

    private static void FillGray(Span<byte> yuyv)
    {
        for (var i = 0; i < yuyv.Length; i += 2)
        {
            yuyv[i] = 126;
            yuyv[i + 1] = 128;
        }
    }
}
