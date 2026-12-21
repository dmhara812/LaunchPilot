using System.Diagnostics;
using System.Text.Json;

if (args.Length < 2)
{
    return 2;
}

var resultPath = args[0];
var releasePath = args[1];

var payload = new ProbePayload(
    Environment.ProcessId,
    Directory.GetCurrentDirectory(),
    args[2..]);

// Publish the result only after the JSON has been fully written.
var temporaryPath = resultPath + ".tmp";
File.WriteAllText(temporaryPath, JsonSerializer.Serialize(payload));
File.Move(temporaryPath, resultPath);

// Give the integration test time to inspect the process.
// Exit automatically even if the test runner stops unexpectedly.
var timer = Stopwatch.StartNew();

while (!File.Exists(releasePath) &&
       timer.Elapsed < TimeSpan.FromSeconds(30))
{
    await Task.Delay(50);
}

return 0;

internal sealed record ProbePayload(
    int ProcessId,
    string WorkingDirectory,
    string[] Arguments);