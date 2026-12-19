using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
#if NETFRAMEWORK
using System.Web.Script.Serialization;
#else
using ScriptIgnore = System.Text.Json.Serialization.JsonIgnoreAttribute;
#endif

namespace Shike
{
    internal enum Provider
    {
        Codex, Compatible, DeepSeek
    }

    internal sealed class ApiProfile
    {
        private string address = "";
        public string Address
        {
            get => address;
            set
            {
                string next = (value ?? "").Trim().TrimEnd('/');
                if (address.Length > 0 && next != address)
                    Secret = "";
                address = next;
            }
        }
        public string Model { get; set; } = "";
        public string Secret { get; set; } = "";
        public bool Responses
        {
            get; set;
        }

        [ScriptIgnore]
        public bool OfficialDeepSeek
        {
            get; set;
        }
        public ApiProfile Copy() => (ApiProfile)MemberwiseClone();

        [ScriptIgnore]
        public Uri Endpoint
        {
            get
            {
                if (OfficialDeepSeek)
                    return new Uri("https://api.deepseek.com/chat/completions");

                if (!Uri.TryCreate(Address, UriKind.Absolute, out var uri) || string.IsNullOrEmpty(uri.Host)
                    || uri.UserInfo.Length > 0 || uri.Query.Length > 0 || uri.Fragment.Length > 0)
                    throw new FormatException("请填写完整服务地址，不能包含账号、密钥、查询参数或片段。");
                if (uri.Scheme != Uri.UriSchemeHttps && !(uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback))
                    throw new FormatException("中转站必须使用 HTTPS。只有本机地址可使用 HTTP。");
                string path = uri.AbsolutePath.TrimEnd('/');
                if (path.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase)
                    || path.EndsWith("/responses", StringComparison.OrdinalIgnoreCase))
                    return uri;
                string prefix = uri.AbsoluteUri.TrimEnd('/') + (path == "" ? "/v1" : "");
                return new Uri(prefix + (Responses ? "/responses" : "/chat/completions"));
            }
        }

        public void Validate()
        {
            var uri = Endpoint;
            if (string.IsNullOrWhiteSpace(Model) || Model.Length > 160 || Model.IndexOfAny(new[] { '\r', '\n' }) >= 0)
                throw new FormatException("请填写服务商提供的模型 ID。");
            if (!uri.IsLoopback && string.IsNullOrWhiteSpace(Secret))
                throw new FormatException("请填写当前服务商的 API Key。");
            if (Secret == null || Secret.Length > 4096 || Secret.IndexOfAny(new[] { '\r', '\n', '\t', ' ' }) >= 0)
                throw new FormatException("密钥含空格或换行，请只粘贴密钥本身。");
        }
    }

    internal sealed class AiConnections
    {
        public static string FilePath => Path.Combine(StoragePaths.Root, "ai-connections.bin");
        public Provider Active
        {
            get; set;
        }
        public AiConnections Copy() => new AiConnections { Active = Active, Relay = Relay.Copy(), DeepSeek = DeepSeek.Copy() };
        public ApiProfile Relay { get; set; } = new ApiProfile { Address = "https://api.openai.com/v1" };
        public ApiProfile DeepSeek
        {
            get; set;
        } = new ApiProfile
        {
            Address = "https://api.deepseek.com",
            Model = "deepseek-flash",
            OfficialDeepSeek = true
        };

        [ScriptIgnore]
        public ApiProfile Current => Active == Provider.DeepSeek ? DeepSeek : Relay;

        [ScriptIgnore]
        public string Label => Active == Provider.Codex ? "Codex" :
            (Active == Provider.DeepSeek ? "DeepSeek" : Relay.Endpoint.Host) + "  ·  " + Current.Model;

        public static AiConnections Load(string path)
        {
            if (!File.Exists(path))
                return new AiConnections();
#if NETFRAMEWORK
            byte[] plain = ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser);
            var config = new JavaScriptSerializer().Deserialize<AiConnections>(Encoding.UTF8.GetString(plain));
#else
            var config = Vault.Read<AiConnections>(path);
#endif
            config.DeepSeek.OfficialDeepSeek = true;
            if (!Enum.IsDefined(typeof(Provider), config.Active))
                throw new FormatException("接口设置有误。");
            if (config.Active != Provider.Codex)
                config.Current.Validate();
            return config;
        }

        public void Save(string path)
        {
            if (Active != Provider.Codex)
                Current.Validate();
#if NETFRAMEWORK
            string json = new JavaScriptSerializer().Serialize(this);
            byte[] data = ProtectedData.Protect(Encoding.UTF8.GetBytes(json), null, DataProtectionScope.CurrentUser);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + ".tmp";
            File.WriteAllBytes(temp, data);
            if (File.Exists(path))
                File.Replace(temp, path, null);
            else
                File.Move(temp, path);
#else
            Vault.Write(path, this);
#endif
        }
    }
}
