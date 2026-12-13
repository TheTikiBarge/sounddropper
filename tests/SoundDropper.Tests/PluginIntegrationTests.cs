using MacroDeck.Plugin.Testing;
using NUnit.Framework;

namespace SoundDropper.Tests;

/// <summary>
/// Behaviour tests through <see cref="PluginTestHarness"/>: the plugin's own capability handlers run,
/// but nothing crosses a socket. This is where you test what your integration does.
/// </summary>
[TestFixture]
public sealed class PluginIntegrationTests
{
	private static PluginTestHarness CreateHarness() =>
		PluginTestHarness.Create(builder => builder
			.UseLocalization(Strings.LocalizationCatalog)
			.RegisterIntegration<PluginIntegration>());

	[Test]
	public async Task The_plugin_builds_and_initializes()
	{
		await using var harness = CreateHarness();

		Assert.DoesNotThrowAsync(harness.InitializeIntegrationsAsync);
	}

	private static async Task<bool> IsOnAsync(PluginTestHarness harness, Dictionary<string, object?> parameters)
	{
		var state = await harness.Actions.GetActionStateAsync("loop-sound", parameters);
		return state.Data!.Value.GetProperty("activeStateId").GetString() == "on";
	}

	private static string MakeSilentWav()
	{
		var path = Path.Combine(Path.GetTempPath(), $"sounddropper-test-{Guid.NewGuid():N}.wav");
		const int rate = 8000;
		var data = new byte[rate * 2];
		using var stream = File.Create(path);
		using var writer = new BinaryWriter(stream);
		writer.Write("RIFF"u8.ToArray());
		writer.Write(36 + data.Length);
		writer.Write("WAVEfmt "u8.ToArray());
		writer.Write(16);
		writer.Write((short)1);
		writer.Write((short)1);
		writer.Write(rate);
		writer.Write(rate * 2);
		writer.Write((short)2);
		writer.Write((short)16);
		writer.Write("data"u8.ToArray());
		writer.Write(data.Length);
		writer.Write(data);
		return path;
	}

	[Test]
	public async Task The_plugin_offers_play_loop_and_stop_all()
	{
		await using var harness = CreateHarness();
		await harness.InitializeIntegrationsAsync();

		var outcome = await harness.Actions.ExecuteAsync("stop-all", new Dictionary<string, object?>());

		Assert.That(outcome.Succeeded, Is.True);
	}

	[Test]
	public async Task Play_sound_fails_when_no_file_is_set()
	{
		await using var harness = CreateHarness();
		await harness.InitializeIntegrationsAsync();

		var outcome = await harness.Actions.ExecuteAsync("play-sound", new Dictionary<string, object?> { ["file"] = "  " });

		Assert.That(outcome.Succeeded, Is.False);
	}

	[Test]
	public async Task Play_sound_fails_when_the_file_is_missing()
	{
		Assume.That(SoundEngine.PlayerInstalled(), "ffplay is not installed here");
		await using var harness = CreateHarness();
		await harness.InitializeIntegrationsAsync();

		var outcome = await harness.Actions.ExecuteAsync(
			"play-sound",
			new Dictionary<string, object?> { ["file"] = "/nonexistent/none.wav" });

		Assert.That(outcome.Succeeded, Is.False);
	}

	[Test]
	public async Task Play_sound_plays_a_real_file()
	{
		Assume.That(SoundEngine.PlayerInstalled(), "ffplay is not installed here");
		var file = MakeSilentWav();
		try
		{
			await using var harness = CreateHarness();
			await harness.InitializeIntegrationsAsync();

			var outcome = await harness.Actions.ExecuteAsync(
				"play-sound",
				new Dictionary<string, object?> { ["file"] = file, ["volume"] = 0 });

			Assert.That(outcome.Succeeded, Is.True);
			await harness.Actions.ExecuteAsync("stop-all", new Dictionary<string, object?>());
		}
		finally
		{
			File.Delete(file);
		}
	}

	[Test]
	public async Task Play_sound_reports_on_only_while_it_plays()
	{
		Assume.That(SoundEngine.PlayerInstalled(), "ffplay is not installed here");
		var file = MakeSilentWav();
		try
		{
			await using var harness = CreateHarness();
			await harness.InitializeIntegrationsAsync();
			var parameters = new Dictionary<string, object?> { ["file"] = file, ["volume"] = 0 };

			async Task<string?> StateAsync() => (await harness.Actions.GetActionStateAsync("play-sound", parameters))
				.Data!.Value.GetProperty("activeStateId").GetString();

			Assert.That(await StateAsync(), Is.EqualTo("off"));
			await harness.Actions.ExecuteAsync("play-sound", parameters);
			Assert.That(await StateAsync(), Is.EqualTo("on"));
			await harness.Actions.ExecuteAsync("stop-all", new Dictionary<string, object?>());
			Assert.That(await StateAsync(), Is.EqualTo("off"));
		}
		finally
		{
			File.Delete(file);
		}
	}

	[Test]
	public async Task Loop_sound_turns_on_and_off_and_stop_all_ends_it()
	{
		Assume.That(SoundEngine.PlayerInstalled(), "ffplay is not installed here");
		var file = MakeSilentWav();
		try
		{
			await using var harness = CreateHarness();
			await harness.InitializeIntegrationsAsync();
			var parameters = new Dictionary<string, object?> { ["file"] = file, ["volume"] = 0 };

			Assert.That((await harness.Actions.ExecuteAsync("loop-sound", parameters)).Succeeded, Is.True);
			Assert.That(await IsOnAsync(harness, parameters), Is.True);

			Assert.That((await harness.Actions.ExecuteAsync("loop-sound", parameters)).Succeeded, Is.True);
			Assert.That(await IsOnAsync(harness, parameters), Is.False);

			await harness.Actions.ExecuteAsync("loop-sound", parameters);
			await harness.Actions.ExecuteAsync("stop-all", new Dictionary<string, object?>());
			Assert.That(await IsOnAsync(harness, parameters), Is.False);
		}
		finally
		{
			File.Delete(file);
		}
	}
}

/// <summary>
/// The localization set is generated from <c>Localization/*.resx</c>, so these guard the wiring rather
/// than any wording: a missing catalog registration leaves every label showing its raw key.
/// </summary>
[TestFixture]
public sealed class LocalizationTests
{
	[Test]
	public void The_catalog_is_scoped_to_the_plugin_id()
	{
		Assert.That(Strings.LocalizationCatalog.Scope, Is.EqualTo("plugin:com.labtopiafarms.sounddropper"));
	}

	[Test]
	public void English_is_the_default_culture()
	{
		Assert.That(Strings.LocalizationCatalog.DefaultCulture, Is.EqualTo("en"));
		Assert.That(Strings.LocalizationCatalog.Cultures, Does.Contain("en"));
	}

	[Test]
	public void The_action_strings_come_from_the_catalog()
	{
		Assert.That(Strings.LocalizationCatalog.KeysOf("en"), Does.Contain("Actions.PlaySound.Name"));
	}

	[Test]
	public void Every_key_the_default_culture_declares_resolves_to_text()
	{
		foreach (var key in Strings.LocalizationCatalog.KeysOf("en"))
		{
			Assert.That(Strings.LocalizationCatalog.TryGetTemplate("en", key, out var text), Is.True);
			Assert.That(text, Is.Not.Empty);
		}
	}
}
