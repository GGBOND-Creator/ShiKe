using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Web.Script.Serialization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Shike
{
    static partial class Check
    {
        private sealed class TestService : HttpMessageHandler
        {
            internal string Address, Authorization, Body;
            internal string Response;
            internal HttpStatusCode Status = HttpStatusCode.OK;

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                Address = request.RequestUri.AbsoluteUri;
                Authorization = request.Headers.Authorization?.ToString();
                Body = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                return new HttpResponseMessage(Status) { Content = new StringContent(Response, Encoding.UTF8, "application/json") };
            }
        }

        // 在本机临时端口验证 HTTP 路径、中文请求体、结构化回复和周期写入，不访问外网。
        private static void ApiRoundTrip()
        {
            var server = new TcpListener(IPAddress.Loopback, 0);
            server.Start();
            try
            {
                var port = ((IPEndPoint)server.LocalEndpoint).Port;
                var api = new ApiProfile
                {
                    Address = $"http://127.0.0.1:{port}/tenant/v1",
                    Model = "sample",
                    Secret = "test-only"
                };
                var sample = new
                {
                    summary = "安排每周读书会",
                    events = new[] { new { title = "读书会", date = "2026-12-23", time = "19:00", minutes = 40,
                        detail = "", remind = 0, category = "学习", repeat = "weekly" } }
                };
                var json = new JavaScriptSerializer();
                var response = json.Serialize(new
                {
                    choices = new[] { new { message = new { content = json.Serialize(sample) } } }
                });
                var serve = Task.Run(() => ReplyOnce(server, response));
                var book = new Journal();
                var request = new AiRequest("每周三晚上七点读书会", now, 7, book, false);
                using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10)))
                {
                    string raw = ApiPlanner.SendAsync(api, request.Prompt, timeout.Token).GetAwaiter().GetResult();
                    var batch = AiBatch.Parse(request, raw);
                    Must(serve.GetAwaiter().GetResult(), "real HTTP post to local relay, Bearer header and UTF-8");
                    var rows = batch.Preview(book, now);
                    Must(!batch.TryWrite(book, rows, now, () => false, out _) && !book.Series.Any()
                        && !book.Items.Any(), "failed write rolls back entire series");
                    Must(batch.TryWrite(book, rows, now, () => true, out _) && book.Series.Count == 1
                        && book.Items.Any(x => x.At == new DateTime(2026, 12, 30, 19, 0, 0)), "API to weekly schedule");
                    bool blocked = false;
                    try
                    {
                        AiBatch.Parse(new AiRequest("明天读书", now, 7, new Journal(), false), raw);
                    }
                    catch (FormatException) { blocked = true; }
                    Must(blocked, "reject model-invented long-term recurrence");
                }
            }
            finally { server.Stop(); }
        }

        private static bool ReplyOnce(TcpListener server, string response)
        {
            using (var socket = server.AcceptTcpClient())
            using (var stream = socket.GetStream())
            {
                stream.ReadTimeout = 8000;
                var header = new StringBuilder();
                while (header.Length < 16384 && !header.ToString().EndsWith("\r\n\r\n"))
                {
                    int next = stream.ReadByte();
                    if (next == -1)
                        throw new EndOfStreamException();
                    header.Append((char)next);
                }
                var lines = header.ToString().Split('\n');
                var length = int.Parse(lines.First(line => line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)).Split(':')[1]);
                if (length > 32768)
                    throw new InvalidDataException();
                if (header.ToString().Contains("100-continue"))
                {
                    byte[] ready = Encoding.ASCII.GetBytes("HTTP/1.1 100 Continue\r\n\r\n");
                    stream.Write(ready, 0, ready.Length);
                }
                string body = Encoding.UTF8.GetString(new BinaryReader(stream).ReadBytes(length));
                byte[] reply = Encoding.UTF8.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/json; charset=utf-8\r\n"
                    + "Connection: close\r\nContent-Length: " + Encoding.UTF8.GetByteCount(response) + "\r\n\r\n" + response);
                stream.Write(reply, 0, reply.Length);
                return lines[0].Contains("POST /tenant/v1/chat/completions ") && header.ToString().Contains("Bearer test-only")
                    && body.Contains("每周三晚上七点读书会") && !body.Contains("test-only");
            }
        }

        private static void ApiChecks()
        {
            var config = new AiConnections { Active = Provider.Compatible };
            var relay = config.Relay;
            relay.Address = "https://relay.example.org/personal/v1/";
            relay.Model = "my-planner";
            relay.Secret = "sample-for-unit-tests";
            Must(relay.Endpoint.AbsoluteUri == "https://relay.example.org/personal/v1/chat/completions", "relay sub-path");
            var fake = new TestService { Response = "{\"choices\":[{\"message\":{\"content\":\"\x60\x60\x60json\\n{}\\n\x60\x60\x60\"}}]}" };
            string Call() => ApiPlanner.SendAsync(config.Current, "日程测试", CancellationToken.None, fake).GetAwaiter().GetResult();
            Must(Call() == "{}" && fake.Body.Contains("my-planner") && fake.Body.Contains("messages")
                && fake.Authorization == "Bearer " + relay.Secret, "Chat Completions request and fenced JSON");
            config.Active = Provider.DeepSeek;
            config.DeepSeek.Secret = "separate-profile";
            Must(Call() == "{}" && fake.Address == "https://api.deepseek.com/chat/completions"
                && fake.Body.Contains("json_object") && fake.Authorization == "Bearer separate-profile", "DeepSeek headers and format");
            config.Active = Provider.Compatible;
            relay.Address = "https://other.example.com/custom/responses";
            Must(string.IsNullOrEmpty(relay.Secret), "changing target drops previous credential");
            relay.Secret = "new-site-key";
            fake.Response = "{\"output\":[{\"type\":\"reasoning\"},{\"type\":\"message\",\"content\":[{\"type\":\"output_text\",\"text\":\"{}\"}]}]}";
            Must(Call() == "{}" && fake.Address == relay.Address && fake.Body.Contains("\"input\"")
                && !fake.Body.Contains("messages"), "Responses output after reasoning");
            var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".bin");
            try
            {
                config.Save(path);
                var saved = AiConnections.Load(path);
                Must(!Encoding.UTF8.GetString(File.ReadAllBytes(path)).Contains(relay.Secret) && saved.Relay.Secret == relay.Secret
                    && saved.DeepSeek.Secret == "separate-profile" && saved.Active == Provider.Compatible, "encrypted profile round trip");
            }
            finally { if (File.Exists(path)) File.Delete(path); }
            foreach (var bad in new[] { "http://relay.example.org", "https://user:pass@example.org/", "https://example.org?key=test", "file:///c:/test" })
            {
                relay.Address = bad;
                bool blocked = false;
                try
                {
                    _ = relay.Endpoint;
                }
                catch (FormatException) { blocked = true; }
                Must(blocked, "no cleartext remote hosts or credentials in URLs");
            }
            relay.Address = "http://127.0.0.1:11434/v1/chat/completions";
            Must(relay.Endpoint.AbsoluteUri == relay.Address, "loopback HTTP supported");
            fake.Status = HttpStatusCode.Unauthorized;
            fake.Response = "do-not-echo";
            try
            {
                Call();
                Must(false, "reject HTTP errors");
            }
            catch (InvalidOperationException e) { Must(e.Message.Contains("401") && !e.Message.Contains(fake.Response), "safe error"); }
        }
    }
}
