# <img src="docs/images/ignite-icon.png" width="40" align="center" alt=""> Ignite

Ignite runs local AI models with Splash and lets you use them in Codex CLI, DeepSeek Harness, or another compatible client.

![Ignite’s desktop model library with launch controls and connection details](docs/images/ignite-desktop.png)

## Get started

Install [Splash](https://github.com/incoai/splash) and download a model and draft that it supports. Open **Ignite.app** on macOS, or run this command from the repository root with the .NET 11 SDK.

```sh
dotnet run --project src/Ignite.Desktop
```

1. Find your model in **Model library**. Ignite scans Splash, Hugging Face, and LM Studio model folders automatically. For weights stored elsewhere, choose **Add model folder…**.
2. Choose a configuration, click **Start**, and wait for **Ready for Harness**.
3. Open **Harness setup** for Codex CLI or DeepSeek Harness settings. For another compatible client, use the base URL `http://127.0.0.1:8100/v1` and model name `ignite-active` from **Connection details**.

You can close Ignite while the model is running. To unload it, reopen Ignite and click **Stop**.

The [launcher guide](docs/launcher-workflow.md) covers custom configurations, switching models, and client setup.
