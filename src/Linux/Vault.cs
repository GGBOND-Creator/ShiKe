using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

[assembly: System.Runtime.Versioning.SupportedOSPlatform("linux")]

namespace Shike;

// Linux 不使用 Windows DPAPI。密钥保存在用户配置目录，数据目录单独备份时不含密钥。
internal static class Vault
{
    private const UnixFileMode PrivateFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private const UnixFileMode PrivateFolder = PrivateFile | UnixFileMode.UserExecute;
    private const int NonceSize = 12, TagSize = 16;
    private static readonly byte[] Header = "SHIKE-L1"u8.ToArray();
    private static readonly JsonSerializerOptions Options = new() { IncludeFields = true };
    private static readonly string KeyPath = Path.Combine(
        Environment.GetEnvironmentVariable("SHIKE_DATA_HOME") ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData,
            Environment.SpecialFolderOption.DoNotVerify), "shike"), "local.key");

    public static void Prepare() => Directory.CreateDirectory(StoragePaths.Root, PrivateFolder);

    private static FileStream NewFile(string path) => new(path, new FileStreamOptions
    {
        Access = FileAccess.Write, Mode = FileMode.CreateNew, Share = FileShare.None, UnixCreateMode = PrivateFile
    });

    private static byte[] Key(bool create)
    {
        if (create && !File.Exists(KeyPath))
        {
            if (File.Exists(StoragePaths.Agenda) || File.Exists(AiConnections.FilePath) ||
                Directory.Exists(StoragePaths.InboxFolder) && Directory.EnumerateFiles(StoragePaths.InboxFolder, "*.queue").Any())
                throw new CryptographicException("缺少原密钥，已停止写入。");
            Directory.CreateDirectory(Path.GetDirectoryName(KeyPath), PrivateFolder);
            // 命令行与桌面版可能同时首次启动。只发布已完整写出的密钥。
            string pending = KeyPath + "." + Guid.NewGuid().ToString("N");
            try
            {
                using (var stream = NewFile(pending))
                {
                    stream.Write(RandomNumberGenerator.GetBytes(32));
                    stream.Flush(true);
                }
                try { File.Move(pending, KeyPath); }
                catch (IOException) when (File.Exists(KeyPath)) { }
            }
            finally { File.Delete(pending); }
        }
        if (File.ResolveLinkTarget(KeyPath, false) != null || (File.GetUnixFileMode(KeyPath) & ~PrivateFile) != 0)
            throw new IOException("请将 local.key 权限设为 600，并使用普通文件。");
        var key = File.ReadAllBytes(KeyPath);
        if (key.Length != 32)
            throw new CryptographicException("密钥长度不正确。");
        return key;
    }

    public static Journal Load(string path) => File.Exists(path) ? Read<Journal>(path) : new Journal { PreferToday = true };
    public static void Save(string path, Journal book) => Write(path, book);

    public static T Read<T>(string path)
    {
        byte[] data = File.ReadAllBytes(path);
        int offset = Header.Length + NonceSize + TagSize;
        if (data.Length < offset || !data.AsSpan(0, Header.Length).SequenceEqual(Header))
            throw new InvalidDataException("不兼容的拾刻数据文件。");
        byte[] plain = new byte[data.Length - offset];
        using var aes = new AesGcm(Key(false), TagSize);
        aes.Decrypt(data.AsSpan(Header.Length, NonceSize), data.AsSpan(offset),
            data.AsSpan(offset - TagSize, TagSize), plain, Encoding.UTF8.GetBytes(typeof(T).Name));
        return JsonSerializer.Deserialize<T>(plain, Options) ?? throw new InvalidDataException("存档为空。");
    }

    public static void Write<T>(string path, T value)
    {
        byte[] plain = JsonSerializer.SerializeToUtf8Bytes(value, Options);
        byte[] nonce = RandomNumberGenerator.GetBytes(NonceSize);
        byte[] tag = new byte[TagSize], cipher = new byte[plain.Length];
        using var aes = new AesGcm(Key(true), TagSize);
        aes.Encrypt(nonce, plain, cipher, tag, Encoding.UTF8.GetBytes(typeof(T).Name));
        Directory.CreateDirectory(Path.GetDirectoryName(path), PrivateFolder);
        string pending = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = NewFile(pending))
            {
                file.Write(Header);
                file.Write(nonce);
                file.Write(tag);
                file.Write(cipher);
                file.Flush(true);
            }
            if (File.Exists(path))
                File.Replace(pending, path, typeof(T) == typeof(Journal) ? path + ".old" : null);
            else
                File.Move(pending, path);
        }
        finally { File.Delete(pending); }
    }
}
