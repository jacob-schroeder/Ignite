#:project ../../src/Ignite.ModelHosting/Ignite.ModelHosting.csproj
#:property PublishAot=false

using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using Ignite.ModelHosting.Background;
using Ignite.ModelHosting.Harnesses;
using Ignite.Models.Profiles;

// The client, supervisor, and mock Splash server each run in separate OS processes.
var self = Environment.ProcessPath!;
if (args.Length != 0)
{
    var data = Environment.GetEnvironmentVariable("IGNITE_DATA_DIR")!;
    if (args[0] == "--model-host") await ModelHostService.RunAsync(data);
    else if (args[0] == "serve") await MockSplash(data, args);
    else await ClientCommand(data, args[0]);
    return;
}

using var available = new TcpListener(IPAddress.Loopback, 0);
available.Start();
var port = ((IPEndPoint)available.LocalEndpoint).Port;
available.Stop();
var folder = Directory.CreateTempSubdirectory("ignite-background-");
Environment.SetEnvironmentVariable("IGNITE_HARNESS_PORT", port.ToString());
Environment.SetEnvironmentVariable("IGNITE_DATA_DIR", folder.FullName);
Environment.SetEnvironmentVariable("IGNITE_SPLASH_PATH", self);
Environment.SetEnvironmentVariable("SPLASH_API_KEY", null);
if (HarnessEndpoint.Port != port) throw new Exception("Test must use its private port.");
using var http = new HttpClient(new SocketsHttpHandler { UseProxy = false })
{
    BaseAddress = new Uri(HarnessEndpoint.BaseUrl + "/"),
    Timeout = TimeSpan.FromSeconds(5)
};
try
{
    await RunClient("start-and-close");
    var firstPid = int.Parse(File.ReadAllText(Path.Combine(folder.FullName, "splash.pid")));
    File.WriteAllText(Path.Combine(folder.FullName, "ready"), "");
    await VerifyChat("fixture/first", firstPid);
    await RunClient("reconnect");
    await VerifyChat("fixture/first", firstPid);

    await RunClient("switch");
    var secondPid = int.Parse(File.ReadAllText(Path.Combine(folder.FullName, "splash.pid")));
    if (firstPid == secondPid) throw new Exception("Switch did not replace the served model.");
    await VerifyChat("fixture/second", secondPid);
    await RunClient("stop");
    using var stopped = new TcpListener(IPAddress.Loopback, port);
    stopped.Start();
    await RunClient("foreign-port");
    using var probe = new TcpClient();
    await probe.ConnectAsync(IPAddress.Loopback, port);
    using var accepted = await stopped.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(3));
    Console.WriteLine("Passed background warmup, chat after client exit, reconnect, switch, explicit shutdown, and occupied-port handling.");
}
finally
{
    await RunClient("stop");
    folder.Delete(true);
}

async Task VerifyChat(string expectedModel, int expectedPid)
{
    using var response = await http.PostAsJsonAsync("chat/completions", new
    {
        model = HarnessEndpoint.Alias, messages = new[] { new { role = "user", content = "ping" } }
    });
    response.EnsureSuccessStatusCode();
    using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
    var message = json.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString();
    if (message != $"{expectedModel}:{expectedPid}") throw new Exception("The harness reached a different process.");
}

async Task RunClient(string command)
{
    using var child = Process.Start(new ProcessStartInfo(self) { UseShellExecute = false, ArgumentList = { command } })!;
    try { await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(45)); }
    catch (TimeoutException) { child.Kill(); throw; }
    if (child.ExitCode != 0) throw new Exception($"Client command {command} failed ({child.ExitCode}).");
}

async Task ClientCommand(string data, string command)
{
    // Set the optional path to exercise the packaged desktop executable's headless entry point.
    var host = Environment.GetEnvironmentVariable("IGNITE_TEST_DESKTOP_APPHOST") ?? self;
    await using var client = new ModelHostClient(data, () => new ProcessStartInfo(host)
    {
        UseShellExecute = false, ArgumentList = { "--model-host" }
    });
    await client.InitializeAsync();
    if (command == "stop")
    {
        await client.StopAsync();
        return;
    }
    var id = command == "switch" ? "fixture/second" : "fixture/first";
    var build = new ModelBuild(id, "Fixture", "Fixture", id, "", "GGUF", "", true);
    var preset = new LaunchPreset("stock", "Fixture", "Splash", false, false, [], 0);
    var profile = LaunchProfile.FromPreset(build, preset, preset.Name, "");
    if (command == "reconnect")
    {
        await Until(() => client.Status.State == "Ready");
        if (!profile.MatchesLaunch(client.Status.Profile)) throw new Exception("Reconnected to the wrong launch profile.");
    }
    var start = client.StartAsync(profile);
    if (command == "start-and-close")
    {
        await Until(() => File.Exists(Path.Combine(data, "splash.pid")) || start.IsFaulted);
        if (start.IsFaulted) await start;
        return; // Close the UI client while the server is still warming up.
    }
    await start;
    if (command == "foreign-port")
    {
        await Until(() => client.Status.State == "Error");
        if (client.Status.Error?.Contains($"Port {HarnessEndpoint.Port} is in use", StringComparison.Ordinal) != true)
            throw new Exception($"Expected an occupied-port error, got {client.Status.Error}");
        return;
    }
    await Until(() => client.Status.State == "Ready");
}

static async Task Until(Func<bool> condition)
{
    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
    while (!condition()) await Task.Delay(50, deadline.Token);
}

static async Task MockSplash(string data, string[] arguments)
{
    var model = arguments[Array.IndexOf(arguments, "--model") + 1];
    using var listener = new HttpListener();
    listener.Prefixes.Add($"http://127.0.0.1:{HarnessEndpoint.Port}/");
    listener.Start();
    File.WriteAllText(Path.Combine(data, "splash.pid"), Environment.ProcessId.ToString());
    while (true)
    {
        var ctx = await listener.GetContextAsync();
        var ready = File.Exists(Path.Combine(data, "ready"));
        object payload = ctx.Request.Url!.AbsolutePath switch
        {
            "/status" => new { ready, instance = new { model, pid = Environment.ProcessId } },
            "/v1/models" => new { data = new[] { new { id = HarnessEndpoint.Alias } } },
            "/v1/chat/completions" when ready => new
            {
                choices = new[] { new { message = new { role = "assistant", content = $"{model}:{Environment.ProcessId}" } } }
            },
            _ => throw new InvalidOperationException("Unexpected fixture request.")
        };
        ctx.Response.ContentType = "application/json";
        await JsonSerializer.SerializeAsync(ctx.Response.OutputStream, payload);
        ctx.Response.Close();
    }
}
