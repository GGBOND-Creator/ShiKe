using System;
using System.Security.Cryptography;
using System.IO;
using System.Runtime.Serialization.Json;

namespace Shike
{
    public static class Vault
    {
        public static void Save(string file, Journal j)
        {
            byte[] raw;
            using (var m = new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(Journal)).WriteObject(m, j);
                raw = ProtectedData.Protect(m.ToArray(), null, DataProtectionScope.CurrentUser);
            }
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            string temp = file + ".tmp";
            using (var fs = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                fs.Write(raw, 0, raw.Length);
                fs.Flush(true);
            }
            if (File.Exists(file))
                File.Replace(temp, file, file + ".old");
            else
                File.Move(temp, file);
        }
        public static Journal Load(string file)
        {
            if (!File.Exists(file))
                return new Journal();
            using (var m = new MemoryStream(ProtectedData.Unprotect(File.ReadAllBytes(file), null, DataProtectionScope.CurrentUser)))
                return (Journal)new DataContractJsonSerializer(typeof(Journal)).ReadObject(m);
        }
    }
}
