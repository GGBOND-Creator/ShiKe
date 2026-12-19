using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Shike
{
    /// <summary>通过已登录的 Codex CLI 请求结构化建议。拾刻不读取、复制或保存登录凭据。</summary>
    internal static class CodexPlanner
    {
        // 使用固定参数。用户输入只经标准输入传递，永远不拼接进命令行。
        private const string Arguments = "exec --ephemeral --ignore-user-config --skip-git-repo-check " +
            "--sandbox read-only --disable shell_tool --disable apps --disable hooks --disable multi_agent " +
            "-c web_search=disabled -c model_reasoning_effort=low --color never --output-schema plan.schema.json -";

        internal static string Locate()
        {
#if NETFRAMEWORK
            // 桌面应用附带的 CLI 位于版本子目录，升级后路径会变化。
            var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "OpenAI", "Codex", "bin");
            if (Directory.Exists(root))
            {
                var bundled = new DirectoryInfo(root).GetDirectories().OrderByDescending(d => d.LastWriteTimeUtc)
                    .Select(dir => Path.Combine(dir.FullName, "codex.exe")).FirstOrDefault(File.Exists);
                if (bundled != null)
                    return bundled;
            }
            var path = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (string entry in path.Split(Path.PathSeparator))
            {
                string folder = entry.Trim().Trim('"');
                if (folder.Length < 3 || folder[1] != ':' || folder[2] != '\\' || folder.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
                    continue;
                string candidate = Path.Combine(folder, "codex.exe");
                if (File.Exists(candidate))
                    return candidate;
            }
#else
            foreach (var folder in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
            {
                if (!Path.IsPathFullyQualified(folder))
                    continue;
                string candidate = Path.Combine(folder, "codex");
                if (File.Exists(candidate))
                    return candidate;
            }
#endif
            return null;
        }

        public static Task<string> GenerateAsync(string prompt, CancellationToken cancel) =>
            Task.Run(() => Run(prompt, cancel), cancel);

        private static string Run(string prompt, CancellationToken cancel)
        {
            string exe = Locate();
            if (exe == null)
                throw new InvalidOperationException("没有找到 Codex。请安装并登录 Codex，再重新生成。");

            // 目录中只有公开的输出格式。原始需求和回复都不写临时文件。
            string folder = Path.Combine(Path.GetTempPath(), "Shike-AI-" + Guid.NewGuid().ToString("N"));
            string schema = Path.Combine(folder, "plan.schema.json");
            Directory.CreateDirectory(folder);
            try
            {
                using (var input = typeof(CodexPlanner).Assembly.GetManifestResourceStream("Shike.Ai.PlanSchema"))
                using (var file = File.Create(schema))
                    input.CopyTo(file);
                return Request(exe, folder, prompt, cancel);
            }
            finally
            {
                try
                {
                    File.Delete(schema);
                    Directory.Delete(folder);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        private static string Request(string exe, string folder, string prompt, CancellationToken cancel)
        {
            var info = new ProcessStartInfo(exe, Arguments)
            {
                WorkingDirectory = folder,
                CreateNoWindow = true,
                UseShellExecute = false,
                WindowStyle = ProcessWindowStyle.Hidden,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            using (var process = new Process { StartInfo = info })
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancel))
            {
                cancel.ThrowIfCancellationRequested();
                deadline.CancelAfter(TimeSpan.FromSeconds(120));
                process.Start();
                using (deadline.Token.Register(() => Stop(process)))
                {
                    // 同时读取两个管道，避免日志写满导致卡住。诊断信息可能回显输入，不能展示或保存。
                    var output = process.StandardOutput.ReadToEndAsync();
                    var errors = process.StandardError.ReadToEndAsync();
                    try
                    {
                        var bytes = Encoding.UTF8.GetBytes(prompt);
                        using (var input = process.StandardInput.BaseStream)
                            input.Write(bytes, 0, bytes.Length);
                    }
                    catch (IOException) { /* 进程在读取前退出，下面统一处理。 */ }
                    process.WaitForExit();
                    cancel.ThrowIfCancellationRequested();
                    if (deadline.IsCancellationRequested)
                        throw new TimeoutException("等待 AI 超过两分钟。请检查连接，或缩短需求后重试。");
                    string result = output.GetAwaiter().GetResult().Trim();
                    string diagnostics = errors.GetAwaiter().GetResult();
                    if (process.ExitCode != 0 || result.Length == 0)
                        throw new InvalidOperationException(FailureReason(diagnostics));
                    return result;
                }
            }
        }

        private static void Stop(Process process)
        {
            try
            {
                if (!process.HasExited)
#if NETFRAMEWORK
                    process.Kill();
#else
                    process.Kill(entireProcessTree: true);
#endif
            }
            catch (InvalidOperationException) { }
            catch (Win32Exception) { }
        }

        private static string FailureReason(string error)
        {
            string text = error.ToLowerInvariant();
            if (text.Contains("unexpected argument") || text.Contains("unknown feature"))
                return "当前 Codex 版本不支持规划参数。请更新 Codex 再试。";
            if (text.Contains("unauthorized") || text.Contains("not logged") || text.Contains("sign in"))
                return "请在 Codex 中登录 ChatGPT 后重试。";
            if (text.Contains("usage limit") || text.Contains("quota") || text.Contains("rate limit"))
                return "Codex 的使用额度或请求频率受限，请稍后再试。";
            return "AI 未能生成计划，请检查 Codex 登录状态和网络连接后重试。";
        }
    }
}
