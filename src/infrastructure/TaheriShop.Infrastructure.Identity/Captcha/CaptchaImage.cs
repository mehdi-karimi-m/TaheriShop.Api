using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace TaheriShop.Infrastructure.Identity.Captcha;

public static class CaptchaImage
{
    private static readonly string[] Digits =
    [
        "01110100011001110101110011000101110", "00100011000010000100001000010001110",
        "01110100010000100010001000100011111", "11110000010000101110000010000111110",
        "00010001100101010010111110001000010", "11111100001000011110000010000111110",
        "01110100001000011110100011000101110", "11111000010001000100010000100001000",
        "01110100011000101110100011000101110", "01110100011000101111000010000101110"
    ];

    public static byte[] Render(string answer)
    {
        const int width = 220, height = 60;
        var rgb = Enumerable.Repeat((byte)245, width * height * 3).ToArray();
        void Pixel(int x, int y, byte shade)
        {
            if (x < 0 || y < 0 || x >= width || y >= height) return;
            var index = (y * width + x) * 3;
            rgb[index] = shade; rgb[index + 1] = shade; rgb[index + 2] = shade;
        }
        for (var index = 0; index < 1300; index++)
            Pixel(RandomNumberGenerator.GetInt32(width), RandomNumberGenerator.GetInt32(height), (byte)RandomNumberGenerator.GetInt32(130, 230));
        for (var digit = 0; digit < answer.Length; digit++)
        {
            var pattern = Digits[answer[digit] - '0'];
            var yOffset = RandomNumberGenerator.GetInt32(7, 17);
            for (var row = 0; row < 7; row++)
                for (var col = 0; col < 5; col++)
                    if (pattern[row * 5 + col] == '1')
                        for (var dy = 0; dy < 4; dy++)
                            for (var dx = 0; dx < 4; dx++)
                                Pixel(12 + digit * 33 + col * 4 + dx + row / 2, yOffset + row * 4 + dy, 35);
        }

        using var output = new MemoryStream();
        output.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(0, 4), width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4, 4), height);
        header[8] = 8; header[9] = 2;
        WriteChunk(output, "IHDR", header);
        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            for (var row = 0; row < height; row++)
            {
                zlib.WriteByte(0);
                zlib.Write(rgb, row * width * 3, width * 3);
            }
        }
        WriteChunk(output, "IDAT", compressed.ToArray());
        WriteChunk(output, "IEND", []);
        return output.ToArray();
    }

    private static void WriteChunk(Stream stream, string name, byte[] data)
    {
        Span<byte> size = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(size, data.Length);
        stream.Write(size);
        var type = Encoding.ASCII.GetBytes(name);
        stream.Write(type); stream.Write(data);
        uint crc = 0xffffffff;
        foreach (var value in type.Concat(data))
        {
            crc ^= value;
            for (var bit = 0; bit < 8; bit++) crc = (crc >> 1) ^ ((crc & 1) == 1 ? 0xedb88320u : 0);
        }
        BinaryPrimitives.WriteUInt32BigEndian(size, ~crc);
        stream.Write(size);
    }
}
