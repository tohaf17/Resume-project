using System.Buffers.Binary;

namespace ResumeMaker.Infrastructure.Services;

internal static class ImageValidator
{
    public const long MaxPhotoSizeBytes = 5 * 1024 * 1024;

    public static async Task<(string NormalizedContentType, int Width, int Height)> ValidateAndReadDimensionsAsync(
        Stream stream,
        long declaredSize,
        CancellationToken cancellationToken)
    {
        if (declaredSize <= 0 || declaredSize > MaxPhotoSizeBytes)
        {
            throw new ArgumentException("Розмір фото має бути від 1 байта до 5 МБ.");
        }

        using var ms = new MemoryStream();
        await stream.CopyToAsync(ms, cancellationToken);
        var bytes = ms.ToArray();

        if (bytes.Length == 0 || bytes.Length > MaxPhotoSizeBytes)
        {
            throw new ArgumentException("Розмір фото не може перевищувати 5 МБ.");
        }

        if (bytes.Length >= 24 &&
            bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47 &&
            bytes[4] == 0x0D && bytes[5] == 0x0A && bytes[6] == 0x1A && bytes[7] == 0x0A)
        {
            int width = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16, 4));
            int height = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20, 4));

            if (width <= 0 || height <= 0)
                throw new ArgumentException("Пошкоджений PNG-файл.");

            return ("image/png", width, height);
        }

        if (bytes.Length >= 4 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
        {
            int index = 2;
            while (index + 9 < bytes.Length)
            {
                if (bytes[index] != 0xFF)
                {
                    index++;
                    continue;
                }

                byte marker = bytes[index + 1];
                if (marker == 0xD8 || marker == 0xD9 || marker == 0x01 || (marker >= 0xD0 && marker <= 0xD7))
                {
                    index += 2;
                    continue;
                }

                int segmentLength = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(index + 2, 2));
                if (segmentLength < 2 || index + 2 + segmentLength > bytes.Length)
                    break;

                // SOF0..SOF3, SOF5..SOF7, SOF9..SOF11, SOF13..SOF15
                bool isSof = (marker >= 0xC0 && marker <= 0xC3) ||
                             (marker >= 0xC5 && marker <= 0xC7) ||
                             (marker >= 0xC9 && marker <= 0xCB) ||
                             (marker >= 0xCD && marker <= 0xCF);

                if (isSof && index + 9 <= bytes.Length)
                {
                    int height = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(index + 5, 2));
                    int width = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(index + 7, 2));

                    if (width <= 0 || height <= 0)
                        throw new ArgumentException("Пошкоджений JPEG-файл.");

                    return ("image/jpeg", width, height);
                }

                index += 2 + segmentLength;
            }

            throw new ArgumentException("Не вдалося прочитати розміри JPEG-зображення.");
        }

        throw new ArgumentException("Підтримуються лише валідні зображення у форматі JPG або PNG.");
    }
}