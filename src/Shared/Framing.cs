using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace ClassroomControl.Shared;

// TCP bir akıştır; mesajların nerede bittiğini kendimiz işaretlemeliyiz.
// Her mesaj: 4 baytlık uzunluk + o kadar baytlık JSON gövdesi.
public static class Framing
{
    public static async Task WriteAsync<T>(NetworkStream stream, T message, CancellationToken ct)
    {
        var json = JsonSerializer.SerializeToUtf8Bytes(message);
        var len = BitConverter.GetBytes(json.Length);
        await stream.WriteAsync(len, ct);
        await stream.WriteAsync(json, ct);
        await stream.FlushAsync(ct);
    }

    public static async Task<string?> ReadRawAsync(NetworkStream stream, CancellationToken ct)
    {
        var lenBuf = new byte[4];
        if (!await ReadExactAsync(stream, lenBuf, ct)) return null;
        var len = BitConverter.ToInt32(lenBuf);
        if (len <= 0 || len > 20_000_000) return null; // bozuk ya da aşırı büyük
        var body = new byte[len];
        if (!await ReadExactAsync(stream, body, ct)) return null;
        return Encoding.UTF8.GetString(body);
    }

    private static async Task<bool> ReadExactAsync(NetworkStream stream, byte[] buffer, CancellationToken ct)
    {
        var read = 0;
        while (read < buffer.Length)
        {
            var n = await stream.ReadAsync(buffer.AsMemory(read), ct);
            if (n == 0) return false; // bağlantı kapandı
            read += n;
        }
        return true;
    }
}
