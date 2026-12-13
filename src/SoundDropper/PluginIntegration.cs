using MacroDeck.Sdk;
using MacroDeck.Sdk.Actions;
using MacroDeck.Sdk.ConfigFlow;
using Serilog;

namespace SoundDropper;

/// <summary>
/// The plugin's one integration. It declares a single example action: add more to <see cref="Actions"/>,
/// and opt into a capability by implementing its interface here (<c>IVariableProvider</c>,
/// <c>IEventProvider</c>, <c>IConfigFlowProvider</c>, and so on).
/// </summary>
public sealed class PluginIntegration : IPluginIntegration, IConfigFlowProvider, IDisposable
{
	private readonly ILogger _logger;
	private readonly SoundEngine _engine;

	// Built by DI, so anything the container knows can be taken here: IHttpClientFactory, IOptions<T>,
	// PluginMetadata, IPluginCatalogNotifier.
	public PluginIntegration(ILogger logger)
	{
		_logger = logger.ForContext<PluginIntegration>();
		_engine = new SoundEngine(logger);
		Actions = [new PlaySoundAction(_engine), new LoopSoundAction(_engine), new StopAllAction(_engine)];
	}

	public IReadOnlyList<IActionDefinition> Actions { get; }

	/// <summary>
	/// Runs once the session is established, and again after a non-resume reconnect or a configuration
	/// change, so it has to be safe to run repeatedly against an already-initialized process.
	/// </summary>
	public async Task InitializeAsync(IIntegrationContext context)
	{
		var entries = await context.Config.GetEntriesAsync();
		var output = entries.Count > 0
			? await context.Config.GetStringAsync(entries[0].Id, AudioOutput.ConfigKey)
			: null;
		_engine.Output = string.IsNullOrWhiteSpace(output) ? AudioOutput.Default : output;
		_logger.Information("Initialized. Output: {Output}", _engine.Output);
	}

	public IConfigFlow CreateConfigFlow() => new OutputConfigFlow();

	public bool AllowsMultipleConfigurations => false;

	public void Dispose() => _engine.Dispose();

	public Task ShutdownAsync()
	{
		_engine.StopAll();
		return Task.CompletedTask;
	}
}
