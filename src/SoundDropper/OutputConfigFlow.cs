using MacroDeck.Sdk.Actions;
using MacroDeck.Sdk.ConfigFlow;

namespace SoundDropper;

/// <summary>The plugin's one setting: which audio output every sound plays to.</summary>
internal sealed class OutputConfigFlow : IConfigFlow
{
	private const string StepId = "output";

	public Task<ConfigFlowResult> StartAsync(IConfigFlowContext context, CancellationToken cancellationToken)
		=> Task.FromResult(ConfigFlowResult.Step(BuildStep()));

	public Task<ConfigFlowResult> SubmitAsync(
		string stepId,
		IReadOnlyDictionary<string, object?> input,
		IConfigFlowContext context,
		CancellationToken cancellationToken)
	{
		var output = input.GetValueOrDefault(AudioOutput.ConfigKey)?.ToString();
		return Task.FromResult(string.IsNullOrWhiteSpace(output)
			? ConfigFlowResult.Error(BuildStep(), Strings.ConfigFlow.Output.Missing())
			: ConfigFlowResult.Complete($"SoundDropper output: {Name(output)}"));
	}

	private static string Name(string output) =>
		AudioOutput.AppInputs().Where(input => input.Value == output).Select(input => input.Label)
			.Concat(AudioOutput.Devices().Where(device => device.Name == output).Select(device => device.Description))
			.FirstOrDefault() ?? output;

	private static ConfigFlowStep BuildStep()
	{
		List<ActionParameterOption> options =
		[
			new() { Value = AudioOutput.Default, Label = Strings.ConfigFlow.Output.Default() },
		];
		options.AddRange(AudioOutput.Devices().Select(device => new ActionParameterOption
		{
			Value = device.Name,
			Label = device.Description,
		}));
		options.AddRange(AudioOutput.AppInputs().Select(input => new ActionParameterOption
		{
			Value = input.Value,
			Label = input.Label,
		}));

		return new ConfigFlowStep
		{
			StepId = StepId,
			Title = Strings.ConfigFlow.Output.Title(),
			Description = Strings.ConfigFlow.Output.Description(),
			Fields =
			[
				ActionParameter.Choice(AudioOutput.ConfigKey,
					options,
					label: Strings.ConfigFlow.Output.Label(),
					defaultValue: AudioOutput.Default,
					required: true),
			],
		};
	}
}
