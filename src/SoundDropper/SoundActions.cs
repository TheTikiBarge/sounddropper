using System.Globalization;
using MacroDeck.Localization;
using MacroDeck.Sdk;
using MacroDeck.Sdk.Actions;

namespace SoundDropper;

/// <summary>Shared parameter reading for the sound actions.</summary>
internal static class SoundParameters
{
	public const string FileKey = "file";
	public const string VolumeKey = "volume";

	public static ActionParameter FileParameter() => ActionParameter.File(
		FileKey,
		label: Strings.Parameters.File.Label(),
		description: Strings.Parameters.File.Description(),
		required: true);

	public static ActionParameter VolumeParameter() => ActionParameter.Slider(
		VolumeKey,
		0,
		100,
		label: Strings.Parameters.Volume.Label(),
		defaultValue: 100);

	public static string? ReadPath<T>(IReadOnlyDictionary<string, T> parameters) =>
		parameters.TryGetValue(FileKey, out var value) && value?.ToString() is { } path && !string.IsNullOrWhiteSpace(path)
			? SoundEngine.NormalizePath(path)
			: null;

	public static int ReadVolume<T>(IReadOnlyDictionary<string, T> parameters) =>
		parameters.TryGetValue(VolumeKey, out var value)
		&& double.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out var volume)
			? (int)Math.Clamp(volume, 0, 100)
			: 100;

	/// <summary>Returns a failure when the file or the player is not usable, otherwise null.</summary>
	public static ActionResult? Check(string? path)
	{
		if (path is null)
		{
			return ActionResult.Failed(
				ActionErrorCodes.InvalidParameter,
				MacroDeckStrings.Validation.Required(Strings.Parameters.File.Label()));
		}

		if (!SoundEngine.PlayerInstalled())
		{
			return ActionResult.Failed(ActionErrorCodes.Unavailable, Strings.Errors.PlayerMissing());
		}

		if (!File.Exists(path))
		{
			return ActionResult.Failed(ActionErrorCodes.NotFound, Strings.Errors.FileNotFound());
		}

		return null;
	}
}

/// <summary>Plays one file instantly. It ends and closes on its own and never cuts off other sounds.</summary>
public sealed class PlaySoundAction(SoundEngine engine) : IActionDefinition, IStateProviderActionDefinition
{
	private static readonly IReadOnlyList<ActionStateDefinition> States =
	[
		new("off", MacroDeckStrings.States.Off()),
		new("on", MacroDeckStrings.States.On()),
	];

	public string Id => "play-sound";

	public LocalizedText Name => Strings.Actions.PlaySound.Name();

	public LocalizedText Description => Strings.Actions.PlaySound.Description();

	public IReadOnlyList<ActionParameter> Parameters { get; } =
	[
		SoundParameters.FileParameter(),
		SoundParameters.VolumeParameter(),
	];

	public MacroDeckPlatform Platforms => MacroDeckPlatform.All;

	public TimeSpan StatePollInterval => TimeSpan.FromMilliseconds(500);

	public IActionExecutor CreateExecutor() => new Executor(engine);

	public Task<ActionStateSnapshot?> GetActionStateAsync(
		IReadOnlyDictionary<string, object?> parameters,
		CancellationToken cancellationToken)
	{
		var path = SoundParameters.ReadPath(parameters);
		return Task.FromResult<ActionStateSnapshot?>(path is null
			? null
			: new ActionStateSnapshot(States, engine.IsPlaying(path) ? "on" : "off"));
	}

	private sealed class Executor(SoundEngine engine) : IActionExecutor
	{
		public Task<ActionResult> ExecuteAsync(ActionExecutionContext context)
		{
			var path = SoundParameters.ReadPath(context.Parameters);
			var problem = SoundParameters.Check(path);
			if (problem is not null)
			{
				return Task.FromResult(problem);
			}

			engine.PlayOnce(path!, SoundParameters.ReadVolume(context.Parameters));
			return ActionResult.SucceededTask;
		}
	}
}

/// <summary>A loop switch for one file: press to start looping, press again to stop.</summary>
public sealed class LoopSoundAction(SoundEngine engine) : IActionDefinition, IStateProviderActionDefinition
{
	private static readonly IReadOnlyList<ActionStateDefinition> States =
	[
		new("off", MacroDeckStrings.States.Off()),
		new("on", MacroDeckStrings.States.On()),
	];

	public string Id => "loop-sound";

	public LocalizedText Name => Strings.Actions.LoopSound.Name();

	public LocalizedText Description => Strings.Actions.LoopSound.Description();

	public IReadOnlyList<ActionParameter> Parameters { get; } =
	[
		SoundParameters.FileParameter(),
		SoundParameters.VolumeParameter(),
	];

	public MacroDeckPlatform Platforms => MacroDeckPlatform.All;

	public TimeSpan StatePollInterval => TimeSpan.FromSeconds(1);

	public IActionExecutor CreateExecutor() => new Executor(engine);

	public Task<ActionStateSnapshot?> GetActionStateAsync(
		IReadOnlyDictionary<string, object?> parameters,
		CancellationToken cancellationToken)
	{
		var path = SoundParameters.ReadPath(parameters);
		if (path is null)
		{
			return Task.FromResult<ActionStateSnapshot?>(null);
		}

		return Task.FromResult<ActionStateSnapshot?>(new ActionStateSnapshot(States, engine.IsLooping(path) ? "on" : "off"));
	}

	private sealed class Executor(SoundEngine engine) : IActionExecutor
	{
		public Task<ActionResult> ExecuteAsync(ActionExecutionContext context)
		{
			var path = SoundParameters.ReadPath(context.Parameters);
			// Turning a loop off must work even if the file has since gone, so only check on the way in.
			if (path is not null && engine.IsLooping(path))
			{
				engine.ToggleLoop(path, 100);
				return ActionResult.SucceededTask;
			}

			var problem = SoundParameters.Check(path);
			if (problem is not null)
			{
				return Task.FromResult(problem);
			}

			engine.ToggleLoop(path!, SoundParameters.ReadVolume(context.Parameters));
			return ActionResult.SucceededTask;
		}
	}
}

/// <summary>Stops every sound that is playing. Map it to any button.</summary>
public sealed class StopAllAction(SoundEngine engine) : IActionDefinition
{
	public string Id => "stop-all";

	public LocalizedText Name => Strings.Actions.StopAll.Name();

	public LocalizedText Description => Strings.Actions.StopAll.Description();

	public IReadOnlyList<ActionParameter> Parameters { get; } = [];

	public MacroDeckPlatform Platforms => MacroDeckPlatform.All;

	public IActionExecutor CreateExecutor() => new Executor(engine);

	private sealed class Executor(SoundEngine engine) : IActionExecutor
	{
		public Task<ActionResult> ExecuteAsync(ActionExecutionContext context)
		{
			engine.StopAll();
			return ActionResult.SucceededTask;
		}
	}
}
