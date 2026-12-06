# Ignite launcher workflow

Open **Ignite** from Applications. The Afterglow window shows the local model library, one row per model, and the configurations available for each model. Opening Ignite scans the library. Model loading begins when you choose **Start**.

## Find models and builds

Ignite reads installed Splash model records, Hugging Face snapshots, and the downloads folder configured in LM Studio. Use **Add model folder…** for a model stored elsewhere, including on an external drive. Ignite remembers the folder and reads the weights in place.

The catalog checks supported GGUF and MLX weight layouts, groups related builds, and resolves links back to shared files. It watches the library folders for changes. **Rescan** refreshes the list on demand. A model can be present on disk even if Splash lacks support for its architecture or needs a compatible draft. The model row reports engine errors when a configuration cannot start.

## Choose a configuration

A **build** is a set of model weights. A **configuration** selects the build, the engine that serves it, and settings such as draft selection and context size. Ignite currently launches Splash. Splash loads the target and a compatible DFlash2 draft, which proposes tokens for the target to verify. A harness connects to the HTTP endpoint that Splash serves. [Splash model and draft documentation](https://github.com/incoai/splash#models)

Every discovered build gets a stock configuration. A matching recipe can name and tune that configuration or add an installed experimental engine. For example, the Qwen4-35B-A3B row on the original Mac offers these presets.

| Configuration | Build | Runtime settings |
| --- | --- | --- |
| Standard Q6 | Unsloth UD-Q6_K GGUF | Stock Splash with the registered draft and vision projector. |
| Fast 4-bit | MLX 4-bit text | Stock Splash with the local DFlash2 draft, text input, full-row verification, and resident tables. |
| Experimental Q6 Prefill | The same UD-Q6_K weights | Fuses eligible feed-forward combine and normalization work while processing the prompt. |
| Experimental Q6 Decode | The same UD-Q6_K weights | Verifies runs of copied tokens directly on Metal during full-file edits. |
| Experimental Q6 Combined | The same UD-Q6_K weights | Combines the prompt fusion and dense projection cache with verified copying during generation. Splash supplies the registered DFlash2 draft. |

For **Experimental Q6 Decode** or **Experimental Q6 Combined**, start the configuration and send a single request to `ignite-active` at `http://127.0.0.1:8100/v1`. Set the request temperature to zero, disable thinking, and include the original file. Long unchanged spans are eligible for direct copy verification. Sampled requests use the ordinary speculative decoder.

**Create configuration…** opens the editor. Choose a configuration to copy, name the new one, and set its context size, persistent cache, or explicit local draft where supported. An empty context field uses the engine default. Splash selects a compatible draft automatically for registered GGUF builds. On macOS, Ignite saves custom configurations under `~/Library/Application Support/Ignite/profiles/` and additional library folders in the adjacent `folders.json`.

### Preset and benchmark files

To add or change model-specific tuning, place a `splash-presets.json` array in Ignite’s data directory and click **Rescan**. Entries identify the exact `modelId` and weight `format`. A local entry replaces the bundled entry with the same model ID and preset key (`stock`, `prefill`, `decode`, or `combined`). Each entry has a display `name` and can specify `sortOrder`, `useModelDirectory`, `languageOnly`, `verifyRows`, `activations`, or `pleMemory`. Saved configurations inherit tuning from their base preset and retain their own context, draft selection, and cache settings. The bundled recipes show the configurations in the table. [Bundled recipes](../src/Ignite.ModelLibrary/Presets/splash-presets.json)

Benchmarks appear on the configuration that was measured. Ignite reads one `ignite.benchmark.v1` JSON record per file from the `benchmarks/` folder in its data directory, or the directory named by `IGNITE_BENCHMARK_DIR`. It matches the `modelId`, `buildId`, `profileId`, and resolved `settings`, including tuning flags. The newest matching record by `measuredOn` supplies the hardware, runtime, workload, and any recorded speed or quality checks. A copied configuration can have its own measurements. See the [record fields](../src/Ignite.ModelLibrary/Benchmarks/BenchmarkReport.cs) and [example records in the matching test](../tests/Benchmarks/report-matching.cs).

## Start, switch, and stop

1. Choose a configuration and click **Start**. The row shows **Starting…** while Splash loads the model.
2. **Ready for Harness** means the server reports ready with the expected process and model identity, and its API advertises `ignite-active`. The status badge contains only the state’s text.
3. Selecting a different configuration leaves the current server running. Click **Restart** to apply it. If you edit a running preset’s launch settings and rescan, **Restart** applies those changes too. To move to a different model, click **Switch and start**. Ignite serves one configuration at a time.
4. You can close or quit Ignite while a model loads or serves requests. Its background host keeps the harness endpoint available. Reopening Ignite reconnects to that host and selects the running configuration.
5. Click **Stop** to shut down the model, including during startup. If another process occupies port 8100, Ignite reports the conflict and leaves that process running.

## Connect a harness

Use **Connection details** to copy the base URL and model name. **Harness setup** also copies a ready-to-paste Codex profile or DeepSeek provider entry. Select Ignite in each harness that should use the running configuration.

| Setting | Value |
| --- | --- |
| Base URL | `http://127.0.0.1:8100/v1` |
| Model name | `ignite-active` |
| DeepSeek Harness protocol | OpenAI Chat Completions |
| Codex CLI protocol | OpenAI Responses |

For **DeepSeek Harness**, start the model, wait for **Ready for Harness**, then choose **Harness setup → Copy DeepSeek provider**. Paste the entry under the existing `llm-pi-ai` plugin’s `config.providers` in the desktop profile and select Ignite in Harness. The entry uses the context length advertised for `ignite-active` and allows up to one eighth of that window for a single reply, subject to any smaller output limit the server reports. Copy the entry again after switching to a model or configuration with a different capacity. The entry below illustrates the Qwen Q6 server that advertised 1,048,576 tokens on this Mac.

The provider uses a local credential variable for the Harness client. On a new setup, set that variable to a nonempty placeholder when the loopback server uses no authentication.

```yaml
ignite:
  displayName: Ignite
  api: openai-completions
  baseURL: http://127.0.0.1:8100/v1
  apiKeyEnv: LM_STUDIO_LOCAL_API_KEY
  compat:
    supportsDeveloperRole: false
    maxTokensField: max_tokens
  models:
    - id: ignite-active
      name: Ignite
      contextWindow: 1048576
      maxTokens: 131072
      input: [text]
```

In Harness Standard mode, automatic context compaction summarizes older history and keeps recent messages when the active context approaches capacity. A conversation can accumulate many windows of tokens over successive turns. Files remain the source of exact code if summarization drops a detail. The separate output budget applies to one model response. Standard mode’s default compaction policy works with the Qwen window above. For smaller windows, the reply reservation plus the default 65,536 tokens of compaction headroom must fit in the window. Harness supports a smaller per-model `headroomTokens` in the compaction policy for those routes. [Harness compaction reference](https://github.com/deepseek-ai/deepseek-harness/blob/master/packages/compaction/compaction-basic/README.md)

For **Codex CLI**, a named profile lets you select Ignite for a local session. Save the following as `~/.codex/ignite.config.toml`, start a model in Ignite, then open Codex with `codex --profile ignite`. [Codex configuration guide](https://learn.chatgpt.com/docs/config-file/config-advanced#custom-model-providers)

```toml
model = "ignite-active"
model_provider = "ignite"
web_search = "disabled"

[model_providers.ignite]
name = "Ignite"
base_url = "http://127.0.0.1:8100/v1"
wire_api = "responses"
```

Other local harnesses can use the same address and alias if their API, streaming, and tool requirements are supported by the selected build.

## Build and runtime

Open [Ignite.slnx](../src/Ignite.slnx) in your IDE. Build from the repository root with `dotnet build src/Ignite.slnx -c Release`. On a Mac, `packaging/macos/package.sh ~/Applications` creates a self-contained Finder app for the Mac’s architecture. The inference engine and weights are installed separately.

Ignite locates Splash on PATH or in the usual Homebrew locations. `IGNITE_SPLASH_PATH` can point to another Splash executable. For the optional prefill variant, place or link the built prototype directory at `prefill/` in Ignite’s data directory, or set `IGNITE_PREFILL_LAUNCHER` to a compatible launcher. Set `IGNITE_DATA_DIR` to an absolute path to use a different Ignite data directory.

For Q6 decode on Apple Silicon, place or link the built `qwen4-q6-decode` directory at `decode/` in Ignite’s data directory and click **Rescan**. The directory contains `serve.sh` and `.build/copy/candidate/build/` with the native engine and its two Metal libraries. An explicit compatible launcher can also be selected with `IGNITE_DECODE_LAUNCHER`.

For the combined preset, link the built `qwen4-q6-combined` directory at `combined/` in Ignite’s data directory and click **Rescan**. The launcher uses its bundled engine, Metal libraries and `half_cache.metal` shader under `.build/host/build/`. Set `IGNITE_COMBINED_LAUNCHER` to select a compatible alternative launcher.

The [Afterglow mockup](mockups/afterglow.html) records the approved design. The [Daylight mockup](mockups/daylight.html) preserves the alternate concept.
