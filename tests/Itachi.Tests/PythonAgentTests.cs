using Itachi.Service;

namespace Itachi.Tests;

public class PythonAgentTests
{
    [Fact]
    public void Child_process_is_hidden_uses_redirected_standard_streams_and_receives_only_the_shared_key_environment_variable()
    {
        var directory = Path.Combine(Path.GetTempPath(), "itachi-python-agent-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var script = Path.Combine(directory, "gemini_ai_assistant.py");
        File.WriteAllText(script, "# test placeholder --itachi-bridge");
        const string apiKey = "test-gemini-key-not-for-arguments";
        try
        {
            var info = PythonAgent.StartInfo(script, apiKey);
            Assert.True(info.CreateNoWindow);
            Assert.True(info.RedirectStandardInput);
            Assert.True(info.RedirectStandardOutput);
            Assert.True(info.RedirectStandardError);
            Assert.False(info.UseShellExecute);
            Assert.Equal(apiKey, info.Environment["GEMINI_API_KEY"]);
            Assert.DoesNotContain(apiKey, string.Join(" ", info.ArgumentList));
            Assert.Contains("--itachi-bridge", info.ArgumentList);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Explicit_agent_script_path_is_resolved()
    {
        var directory = Path.Combine(Path.GetTempPath(), "itachi-python-agent-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var script = Path.Combine(directory, "gemini_ai_assistant.py");
        File.WriteAllText(script, "# test placeholder --itachi-bridge");
        try
        {
            Assert.Equal(Path.GetFullPath(script), PythonAgent.ResolveScript(script));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
