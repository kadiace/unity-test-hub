using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using UnityTestHub.Telemetry;

var root = Path.Combine(Path.GetTempPath(), "unity-hub-integration-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
using var probe = new TcpListener(IPAddress.Loopback, 0);
probe.Start();
var port = ((IPEndPoint)probe.LocalEndpoint).Port;
probe.Stop();
var baseUrl = $"http://127.0.0.1:{port}";
var collectorProject = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../unity-collector/Collector.csproj"));
using var process = Process.Start(new ProcessStartInfo("dotnet")
{
    ArgumentList = { "run", "--no-launch-profile", "--project", collectorProject, "--", "--urls", baseUrl, "--Collector:DataDirectory", Path.Combine(root, "data") },
    UseShellExecute = false,
    CreateNoWindow = true,
}) ?? throw new Exception("Collector failed to start");
using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
try
{
    await Until(async () =>
    {
        if (process.HasExited) throw new Exception("Collector exited during startup: " + process.ExitCode);
        try { return (await http.GetAsync(baseUrl + "/health")).IsSuccessStatusCode; }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException) { return false; }
    }, "collector health");

    var spool = Path.Combine(root, "spool");
    var options = new TelemetryOptions
    {
        DirectoryPath = spool,
        Endpoint = baseUrl + "/api/v1/logs/batches",
        ProjectId = "integration-game",
        BuildId = "integration-build",
        Version = "1.0",
        Gzip = true,
        BatchSize = 100,
        RetryBaseMilliseconds = 100,
        RetryMaxMilliseconds = 200,
    };
    var client = new TelemetryClient(options);
    try
    {
        if (!client.Log("player fired", "info", "combat") || !client.Event("raid.retried", "{\"count\":2}"))
            throw new Exception("SDK refused log/event");
        await Until(() => Task.FromResult(client.DeliveredBatchCount > 0), "SDK initial 201 acknowledgment");
        if (client.RejectedBatchCount != 0 || Directory.GetDirectories(spool, "*.batch").Length != 0)
            throw new Exception("Delivered batch remained pending");
        using var document = JsonDocument.Parse(await http.GetStringAsync(baseUrl + "/api/v1/sessions?project_id=integration-game&build_id=integration-build"));
        var sessions = document.RootElement.GetProperty("sessions");
        if (sessions.GetArrayLength() != 1 || sessions[0].GetProperty("log_count").GetInt32() != 2)
            throw new Exception("Collector did not classify SDK session");
        var session = sessions[0].GetProperty("session_id").GetString();
        using var logs = JsonDocument.Parse(await http.GetStringAsync(baseUrl + $"/api/v1/sessions/{session}/logs?project_id=integration-game&build_id=integration-build"));
        var records = logs.RootElement.GetProperty("logs");
        if (records.GetArrayLength() != 2 || records[1].GetProperty("event_name").GetString() != "raid.retried" ||
            records[1].GetProperty("data_json").GetString() != "{\"count\":2}")
            throw new Exception("SDK event payload was not preserved in Collector");
        var invalid = System.Text.Json.Nodes.JsonNode.Parse(records[0].GetRawText())!;
        invalid["kind"] = "unsupported";
        using var bad = new HttpRequestMessage(HttpMethod.Post, baseUrl + "/api/v1/logs/batches")
        {
            Content = new StringContent(invalid.ToJsonString() + "\n", System.Text.Encoding.UTF8, "application/x-ndjson")
        };
        bad.Headers.Add("X-Project-Id", options.ProjectId);
        bad.Headers.Add("X-Build-Id", options.BuildId);
        bad.Headers.Add("X-Session-Id", session);
        bad.Headers.Add("X-Batch-Id", "invalid-kind");
        if ((await http.SendAsync(bad)).StatusCode != HttpStatusCode.BadRequest)
            throw new Exception("Collector accepted invalid log kind");
        Console.WriteLine("PASS: SDK gzip upload -> Collector 201 -> acknowledged spool -> scoped session/event query");
    }
    finally
    {
        client.Dispose();
        await Until(() => Task.FromResult(client.IsStopped), "SDK worker shutdown");
    }
}
finally
{
    if (!process.HasExited) { process.Kill(entireProcessTree: true); process.WaitForExit(10000); }
    Directory.Delete(root, true);
}

static async Task Until(Func<Task<bool>> condition, string description)
{
    var deadline = Stopwatch.StartNew();
    while (!await condition())
    {
        if (deadline.Elapsed > TimeSpan.FromSeconds(25)) throw new Exception("Timed out: " + description);
        await Task.Delay(100);
    }
}
