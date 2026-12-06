using System.Globalization;
using System.Text.Json;

namespace Ignite.ModelHosting.Harnesses;

public static class HarnessSetup
{
    public static string Codex => $"""
        model = "{HarnessEndpoint.Alias}"
        model_provider = "ignite"
        web_search = "disabled"

        [model_providers.ignite]
        name = "Ignite"
        base_url = "{HarnessEndpoint.BaseUrl}"
        wire_api = "responses"
        """ + Environment.NewLine;

    public static string DeepSeek(JsonElement models)
    {
        var model = ActiveModel(models);
        var context = PositiveTokenCount(model, "context_length") ?? PositiveTokenCount(model, "max_model_len")
            ?? throw new InvalidDataException($"The server did not report a context window for {HarnessEndpoint.Alias}.");
        var reply = ReplyAllowance(context, model);
        // Keep the indentation for pasting alongside other provider entries in cordis.patch.yml.
        return string.Create(CultureInfo.InvariantCulture, $"""
              ignite:
                displayName: Ignite
                api: openai-completions
                baseURL: {HarnessEndpoint.BaseUrl}
                apiKeyEnv: LM_STUDIO_LOCAL_API_KEY
                compat:
                  supportsDeveloperRole: false
                  maxTokensField: max_tokens
                models:
                  - id: {HarnessEndpoint.Alias}
                    name: Ignite
                    contextWindow: {context}
                    maxTokens: {reply}
                    input: [text]
        """) + Environment.NewLine;
    }

    private static JsonElement ActiveModel(JsonElement models)
    {
        if (models.ValueKind == JsonValueKind.Object && models.TryGetProperty("data", out var rows) &&
            rows.ValueKind == JsonValueKind.Array)
        {
            foreach (var row in rows.EnumerateArray())
            {
                if (row.ValueKind == JsonValueKind.Object && row.TryGetProperty("id", out var id) &&
                    id.ValueKind == JsonValueKind.String && id.GetString() == HarnessEndpoint.Alias)
                    return row;
            }
        }
        throw new InvalidDataException($"The server did not advertise {HarnessEndpoint.Alias}.");
    }

    private static int? PositiveTokenCount(JsonElement model, string field) =>
        model.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.Number &&
        value.TryGetInt32(out var tokens) && tokens > 0 ? tokens : null;

    private static int ReplyAllowance(int context, JsonElement model)
    {
        // Harness reserves this many tokens for a reply before it evaluates compaction pressure.
        var reply = Math.Max(1, context / 8);
        reply = Math.Min(reply, PositiveTokenCount(model, "max_output_tokens") ?? reply);
        return Math.Min(reply, PositiveTokenCount(model, "max_completion_tokens") ?? reply);
    }
}
