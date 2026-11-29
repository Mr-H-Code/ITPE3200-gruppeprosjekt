using System.Diagnostics;
using System.Text;

namespace Subapp2.AcceptanceTests;

internal sealed class FrontendServer(Process process) : IAsyncDisposable
{
    private const string ReadyPrefix = "SPA_TEST_READY ";
    public string BaseUrl { get; private set; } = null!;

    public static async Task<FrontendServer> StartAsync(string apiUrl)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "spa", "frontend", "package.json")))
            root = root.Parent;
        if (root is null) throw new InvalidOperationException("Cannot find the repository's SPA frontend.");

        var frontend = Path.Combine(root.FullName, "spa", "frontend");
        if (!File.Exists(Path.Combine(frontend, "node_modules", "vite", "dist", "node", "index.js")))
            throw new InvalidOperationException("Frontend dependencies are missing. Run npm --prefix spa/frontend install from the repository root.");
        var info = new ProcessStartInfo(Environment.GetEnvironmentVariable("SPA_TEST_NODE") ?? "node")
        {
            WorkingDirectory = frontend, UseShellExecute = false,
            RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true
        };
        info.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "start_frontend.mjs"));
        info.ArgumentList.Add(frontend);
        info.Environment["API_PROXY_TARGET"] = apiUrl;

        var process = new Process { StartInfo = info, EnableRaisingEvents = true };
        var ready = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var log = new StringBuilder();
        var logLock = new object();
        process.OutputDataReceived += (_, args) =>
        {
            if (args.Data?.StartsWith(ReadyPrefix, StringComparison.Ordinal) == true)
                ready.TrySetResult(args.Data[ReadyPrefix.Length..]);
            else
            {
                lock (logLock) log.AppendLine(args.Data);
            }
        };
        process.ErrorDataReceived += (_, args) => { lock (logLock) log.AppendLine(args.Data); };
        process.Exited += (_, _) => ready.TrySetException(new InvalidOperationException("Vite exited before readiness."));
        try { process.Start(); }
        catch { process.Dispose(); throw; }

        var server = new FrontendServer(process);
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        try
        {
            server.BaseUrl = await ready.Task.WaitAsync(TimeSpan.FromSeconds(30));
            return server;
        }
        catch (Exception error)
        {
            await server.DisposeAsync();
            string details;
            lock (logLock) details = log.ToString();
            throw new InvalidOperationException($"Could not start the test frontend: {details}", error);
        }
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (process.HasExited) return;
            process.StandardInput.Close();
            try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5)); }
            catch (TimeoutException)
            {
                if (!process.HasExited) process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
            }
        }
        finally { process.Dispose(); }
    }
}
