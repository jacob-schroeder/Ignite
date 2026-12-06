#:project ../../src/Ignite.ModelHosting/Ignite.ModelHosting.csproj
#:property PublishAot=false

using System.Text.Json;
using Ignite.ModelHosting.Harnesses;

var models = """
    {"data":[
      {"id":"unrelated","context_length":2048},
      {"id":"ignite-active","context_length":1048576}
    ]}
    """;
CheckBudget(models, 1_048_576, 131_072);
CheckBudget("""{"data":[{"id":"ignite-active","max_model_len":16384,"max_output_tokens":1024}]}""", 16_384, 1_024);
CheckBudget("""{"data":[{"id":"ignite-active","context_length":8192,"max_completion_tokens":256}]}""", 8_192, 256);
ExpectNoProvider("""{"data":[{"id":"unrelated","context_length":65536}]}""");
ExpectNoProvider("""{"data":[{"id":"ignite-active","context_length":0},{"id":"other","context_length":65536}]}""");
Console.WriteLine("Passed advertised context, per-reply reservation, output capability, and missing metadata checks.");

static string Provider(string models)
{
    using var document = JsonDocument.Parse(models);
    return HarnessSetup.DeepSeek(document.RootElement);
}

static void CheckBudget(string models, int context, int reply)
{
    var fields = Provider(models).Split('\n', StringSplitOptions.TrimEntries);
    if (!fields.Contains($"contextWindow: {context}") || !fields.Contains($"maxTokens: {reply}"))
        throw new Exception("Provider settings did not match the served model.");
}

static void ExpectNoProvider(string models)
{
    try { Provider(models); }
    catch (InvalidDataException) { return; }
    throw new Exception("Generated a provider without a valid context window for the served alias.");
}
