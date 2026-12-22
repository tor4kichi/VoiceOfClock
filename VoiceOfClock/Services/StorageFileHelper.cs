using System;
using System.IO;
using System.Threading.Tasks;
using Windows.Storage;
using Windows.Storage.Streams;

namespace VoiceOfClock.Services;

internal static class StorageFileHelper
{
    public static async Task<byte[]?> ReadBytesFromFileAsync(StorageFolder folder, string filePath)
    {
        ArgumentNullException.ThrowIfNull(folder);
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        StorageFile file;
        try
        {
            file = await folder.GetFileAsync(filePath);
        }
        catch (FileNotFoundException)
        {
            return null;
        }

        IBuffer buffer = await FileIO.ReadBufferAsync(file);
        using DataReader reader = DataReader.FromBuffer(buffer);
        byte[] bytes = new byte[buffer.Length];
        reader.ReadBytes(bytes);
        return bytes;
    }

    public static async Task<StorageFile> WriteBytesToFileAsync(
        StorageFolder folder,
        byte[]? bytes,
        string filePath,
        CreationCollisionOption collisionOption)
    {
        ArgumentNullException.ThrowIfNull(folder);
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentNullException.ThrowIfNull(bytes);

        StorageFile file = await folder.CreateFileAsync(filePath, collisionOption);
        await FileIO.WriteBytesAsync(file, bytes);
        return file;
    }
}
