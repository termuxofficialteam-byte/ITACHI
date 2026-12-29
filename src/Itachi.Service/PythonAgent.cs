using System.Diagnostics;
using System.Text.Json;

namespace Itachi.Service;

/// <summary>Runs the bundled Python operator as a hidden, short-lived child process. The key is passed only in its environment.</summary>
internal static class PythonAgent
{
    const string PreferredScript = @"D:\Gemini-Agent-main\Gemini-Agent-main\gemini_ai_assistant.py";
    const int OutputLimit = 24_000;

    internal static string ResolveScript(string? configured = null)
    {
        var candidates = new[]
        {
            configured ?? Environment.GetEnvironmentVariable("ITACHI_PYTHON_AGENT"),
            PreferredScript,
            Path.Combine(AppContext.BaseDirectory, "gemini_ai_assistant.py"),
            Path.Combine(AppContext.BaseDirectory, "Background", "gemini_ai_assistant.py"),
        };
        foreach (var candidate in candidates.Where(x => !string.IsNullOrWhiteSpace(x)))
        {
            var full = Path.GetFullPath(candidate!);
            if (!File.Exists(full)) continue;
            try
            {
                // The requested D:\ copy may be the original interactive-only script.
                // Never feed it bridge JSON and leave a hidden terminal waiting for input.
                if (File.ReadAllText(full).Contains("--itachi-bridge", StringComparison.Ordinal)) return full;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        throw new FileNotFoundException("No bridge-capable Python agent script was found. Use the bundled bridge-enabled script or set ITACHI_PYTHON_AGENT to a script that supports --itachi-bridge.");
    }

    internal static ProcessStartInfo StartInfo(string script, string apiKey)
    {
        var info = new ProcessStartInfo
        {
            FileName = Environment.GetEnvironmentVariable("ITACHI_PYTHON") is { Length: > 0 } python ? python : OperatingSystem.IsWindows() ? "python.exe" : "python3",
            WorkingDirectory = Path.GetDirectoryName(Path.GetFullPath(script))!,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        info.ArgumentList.Add(Path.GetFullPath(script));
        info.ArgumentList.Add("--itachi-bridge");
        info.Environment["GEMINI_API_KEY"] = apiKey;
        info.Environment["PYTHONIOENCODING"] = "utf-8";
        // The parent has already obtained owner approval for this exact delegated task through ITACHI's Guardian.
        info.Environment["ITACHI_BRIDGE_APPROVED"] = "1";
        return info;
    }

    internal static async Task<string> Run(string task, string apiKey, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(apiKey)) throw new InvalidOperationException("Add a Gemini API key in ITACHI settings before using the Python agent.");
        var script = ResolveScript();
        var info = StartInfo(script, apiKey);
        using var process = new Process { StartInfo = info, EnableRaisingEvents = true };
        if (!process.Start()) throw new InvalidOperationException("The Python agent process could not be started.");

        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        try
        {
            await process.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new { task }));
            process.StandardInput.Close();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromMinutes(10));
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            if (cancellationToken.IsCancellationRequested) throw;
            throw new TimeoutException("The Python agent did not finish within ten minutes.");
        }

        var output = await stdout;
        var diagnostic = (await stderr).Replace(apiKey, "[redacted]", StringComparison.Ordinal);
        if (process.ExitCode != 0 && string.IsNullOrWhiteSpace(output))
            throw new InvalidOperationException(UsefulError(diagnostic, process.ExitCode));

        try
        {
            using var document = JsonDocument.Parse(output.Trim());
            var root = document.RootElement;
            var text = root.TryGetProperty("text", out var value) ? value.GetString() ?? "" : "";
            text = text.Replace(apiKey, "[redacted]", StringComparison.Ordinal);
            if (text.Length > OutputLimit) text = text[..OutputLimit] + "\n[Response truncated by ITACHI.]";
            if (root.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True && text.Length > 0) return text;
            throw new InvalidOperationException(text.Length > 0 ? text : UsefulError(diagnostic, process.ExitCode));
        }
        catch (JsonException)
        {
            throw new InvalidOperationException("The Python agent returned an invalid bridge response. " + UsefulError(diagnostic, process.ExitCode));
        }
    }

    static string UsefulError(string stderr, int exitCode)
    {
        var detail = string.Join(" ", stderr.Split('\n', StringSplitOptions.RemoveEmptyEntries).TakeLast(8)).Trim();
        if (detail.Length > 1200) detail = detail[^1200..];
        if (detail.Contains("No module named 'rich'", StringComparison.OrdinalIgnoreCase) || detail.Contains("No module named \"rich\"", StringComparison.OrdinalIgnoreCase))
            return "Python package 'rich' is required. Install it with: python -m pip install rich";
        return detail.Length == 0 ? $"The Python agent exited with code {exitCode}. Install Python 3 and the agent's required packages, then try again." : detail;
    }
}
