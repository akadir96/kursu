namespace ClassroomControl.Shared;

// Dosyaları parçalara bölme ve gelen parçaları yeniden birleştirme (iki yönde de kullanılır).
public static class FileTransfer
{
    public const int ChunkBytes = 512 * 1024;           // base64 ile ~700 KB'lık mesaj
    public const long MaxFileBytes = 500L * 1024 * 1024; // tek dosya üst sınırı

    // Dosyayı parça parça oku. Bellekte yalnız bir parça tutulur.
    public static IEnumerable<FileChunk> Split(string path, string? agentId = null, string? purpose = null)
    {
        var info = new FileInfo(path);
        if (info.Length > MaxFileBytes) throw new IOException($"Dosya çok büyük (en çok {MaxFileBytes / 1024 / 1024} MB): {info.Name}");
        var id = Guid.NewGuid().ToString("N");
        var count = Math.Max(1, (int)((info.Length + ChunkBytes - 1) / ChunkBytes));
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var buf = new byte[ChunkBytes];
        for (var i = 0; i < count; i++)
        {
            var n = fs.Read(buf, 0, buf.Length);
            yield return new FileChunk(id, info.Name, i, count, Convert.ToBase64String(buf, 0, n), agentId, purpose);
        }
    }

    // Dosya adını güvenli hâle getir: klasör yolu ve Windows'ta yasak karakterler atılır.
    public static string SafeName(string? name)
    {
        var n = Path.GetFileName(name ?? "");
        foreach (var c in Path.GetInvalidFileNameChars()) n = n.Replace(c, '_');
        n = n.Trim().TrimEnd('.');
        return string.IsNullOrEmpty(n) ? "dosya" : n;
    }
}

// Gelen parçaları hedef klasörde birleştirir. Parçalar sırayla gelmelidir (TCP sırayı korur).
public sealed class FileAssembler
{
    private readonly Dictionary<string, (FileStream fs, string tmp, string name, int next)> _open = new();
    private readonly object _lock = new();

    // Parçayı yaz. Dosya tamamlanınca son yolunu döner, yoksa null.
    // overwrite=false: aynı adda dosya varsa "ad (2).uzantı" gibi yeni ad verilir.
    public string? Add(FileChunk c, string targetDir, bool overwrite)
    {
        lock (_lock)
        {
            if (!_open.TryGetValue(c.TransferId, out var st))
            {
                if (c.Index != 0) return null; // başını kaçırdık
                Directory.CreateDirectory(targetDir);
                var tmp = Path.Combine(targetDir, $".{c.TransferId}.parca");
                st = (new FileStream(tmp, FileMode.Create, FileAccess.Write), tmp, FileTransfer.SafeName(c.FileName), 0);
            }
            if (c.Index != st.next) { Abort(c.TransferId, st); return null; } // sıra bozuldu

            var bytes = Convert.FromBase64String(c.DataBase64);
            st.fs.Write(bytes, 0, bytes.Length);
            st.next++;

            if (st.next < c.Count) { _open[c.TransferId] = st; return null; }

            // Tamamlandı
            st.fs.Dispose();
            _open.Remove(c.TransferId);
            var final = Path.Combine(targetDir, st.name);
            if (!overwrite) final = UniquePath(final);
            File.Move(st.tmp, final, overwrite: true);
            return final;
        }
    }

    private void Abort(string id, (FileStream fs, string tmp, string name, int next) st)
    {
        try { st.fs.Dispose(); File.Delete(st.tmp); } catch { }
        _open.Remove(id);
    }

    // Bağlantı koparsa yarım kalanları temizle.
    public void AbortAll()
    {
        lock (_lock)
        {
            foreach (var (id, st) in _open.ToList()) Abort(id, st);
        }
    }

    private static string UniquePath(string path)
    {
        if (!File.Exists(path)) return path;
        var dir = Path.GetDirectoryName(path)!;
        var stem = Path.GetFileNameWithoutExtension(path);
        var ext = Path.GetExtension(path);
        for (var i = 2; ; i++)
        {
            var p = Path.Combine(dir, $"{stem} ({i}){ext}");
            if (!File.Exists(p)) return p;
        }
    }
}
