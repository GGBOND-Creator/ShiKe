using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
#if NETFRAMEWORK
using System.Web.Script.Serialization;
#else
using JavaScriptSerializer = Shike.PlanJson;
#endif

namespace Shike
{
    /// <summary>模型只返回计划数据。不同服务共享拾刻的格式校验、冲突检测和确认流程。</summary>
    internal static class ApiPlanner
    {
        private const string FormatInstruction =
            "你是日程助手。请仅返回一个 JSON 对象，不要使用 Markdown。结构示例 " +
            "{\"summary\":\"安排说明\",\"events\":[{\"title\":\"讨论\",\"date\":\"2030-05-06\"," +
            "\"time\":\"14:30\",\"minutes\":30,\"category\":\"科研\",\"location\":\"\",\"detail\":\"\",\"remind\":15,\"repeat\":\"none\"}]}。" +
            "日期必须取自用户需求，示例日期无效。每项字段齐全，time、location、detail 可用空字符串。repeat 仅允许 none、daily、weekly、weekdays。" +
            "只有用户明确要求长期重复时才设置重复，date 为首次发生日，必须有具体时间。无法明确安排时 events 返回空数组。";

        private static string Body(ApiProfile profile, string prompt, bool responses)
        {
            var fields = new Dictionary<string, object> { ["model"] = profile.Model, ["stream"] = false };
            if (responses)
            {
                fields["instructions"] = FormatInstruction;
                fields["input"] = prompt;
                fields["store"] = false;
            }
            else
            {
                fields["messages"] = new[]
                {
                    new { role = "system", content = FormatInstruction },
                    new { role = "user", content = prompt }
                };
                // 一些中转站不接受 response_format。通用模式仅依靠格式提示和本机校验。
                if (profile.OfficialDeepSeek)
                    fields["response_format"] = new
                    {
                        type = "json_object"
                    };
            }
            return new JavaScriptSerializer().Serialize(fields);
        }

        public static async Task<string> SendAsync(ApiProfile profile, string prompt, CancellationToken cancel,
            HttpMessageHandler handler = null)
        {
            profile.Validate();
            Uri endpoint = profile.Endpoint;
            bool responses = endpoint.AbsolutePath.EndsWith("/responses", StringComparison.OrdinalIgnoreCase);
            var transport = handler ?? new HttpClientHandler
            {
                AllowAutoRedirect = false,
                UseCookies = false,
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
            };
            using (var client = new HttpClient(transport, handler == null))
            using (var request = new HttpRequestMessage(HttpMethod.Post, endpoint))
            {
                client.MaxResponseContentBufferSize = 1024 * 1024;
                client.Timeout = TimeSpan.FromMinutes(2);
                if (!string.IsNullOrEmpty(profile.Secret))
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", profile.Secret);
                request.Content = new StringContent(Body(profile, prompt, responses), Encoding.UTF8, "application/json");
                try
                {
                    using (var reply = await client.SendAsync(request, cancel).ConfigureAwait(false))
                    {
                        if (!reply.IsSuccessStatusCode)
                            throw new InvalidOperationException(Explain((int)reply.StatusCode));
                        string raw = await reply.Content.ReadAsStringAsync().ConfigureAwait(false);
                        return Extract(raw, responses);
                    }
                }
                catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
                {
                    throw new TimeoutException("接口两分钟内未响应，请检查网络或切换模型。");
                }
                catch (HttpRequestException)
                {
                    throw new InvalidOperationException("无法连接接口，请核对域名、网络和证书。");
                }
            }
        }

        private static object Field(object value, string name) =>
            value is Dictionary<string, object> fields && fields.TryGetValue(name, out var field) ? field : null;

        private static object[] Items(object value, string name) => Field(value, name) as object[] ?? Array.Empty<object>();

        internal static string Extract(string raw, bool responses)
        {
            object json;
            try
            {
                json = new JavaScriptSerializer { RecursionLimit = 32 }.DeserializeObject(raw);
            }
            catch (Exception) { throw new InvalidOperationException("接口未返回 JSON。请核对完整请求地址和协议。"); }
            string result;
            if (responses)
            {
                if (Field(json, "status") as string == "incomplete")
                    throw new InvalidOperationException("模型输出不完整，请缩短规划范围。");
                result = Field(json, "output_text") as string ?? string.Concat(Items(json, "output")
                    .Where(row => Field(row, "type") as string == "message")
                    .SelectMany(row => Items(row, "content"))
                    .Where(part => Field(part, "type") as string == "output_text")
                    .Select(part => Field(part, "text") as string));
            }
            else
            {
                var choice = Items(json, "choices").FirstOrDefault();
                if (Field(choice, "finish_reason") as string == "length")
                    throw new InvalidOperationException("模型输出被截断，请缩短规划范围。");
                var content = Field(choice, "message");
                result = Field(content, "content") as string ?? string.Concat(Items(content, "content")
                    .Select(part => Field(part, "text") as string));
            }
            if (string.IsNullOrWhiteSpace(result))
                throw new InvalidOperationException("未收到计划正文。请检查模型名称及接口协议。");
            result = result.Trim();
            if (result.StartsWith("\x60\x60\x60") && result.EndsWith("\x60\x60\x60") && result.IndexOf('\n') >= 0)
            {
                int start = result.IndexOf('\n') + 1;
                if (start <= result.Length - 3)
                    result = result.Substring(start, result.Length - 3 - start).Trim();
            }
            return result;
        }

        // 服务端错误页可能回显密钥或输入内容。只展示状态码及本地说明。
        private static string Explain(int code)
        {
            string reason;
            switch (code)
            {
                case 401:
                case 403:
                    reason = "请检查密钥或模型访问权限。";
                    break;
                case 402:
                    reason = "服务商提示账户余额不足。";
                    break;
                case 404:
                    reason = "请核对 Base URL、协议和模型 ID。";
                    break;
                case 429:
                    reason = "请求受限，请稍后再试或检查额度。";
                    break;
                default:
                    reason = code >= 300 && code < 400 ? "已阻止重定向，请填最终地址。" : "请核对协议和模型设置。";
                    break;
            }
            return $"HTTP {code}，{reason}";
        }
    }
}
