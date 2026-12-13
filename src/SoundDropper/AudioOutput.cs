using System.Diagnostics;
using Serilog;

namespace SoundDropper;

/// <summary>Where sounds go, and the clean environment the audio tools need to run at all.</summary>
public static class AudioOutput
{
	/// <summary>The config entry key holding the chosen output.</summary>
	public const string ConfigKey = "output";

	/// <summary>Play to whatever the system's default device is.</summary>
	public const string Default = "default";

	/// <summary>Starts a value that names application inputs, written "ports:left|right".</summary>
	private const string PortsPrefix = "ports:";

	private const string VirtualSink = "sounddropper";

	/// <summary>
	/// A host shipped as an AppImage hands its library path down to us. System programs such as ffplay
	/// then load the AppImage's older libraries and die before making a sound, so take those out.
	/// </summary>
	public static void CleanEnvironment(ProcessStartInfo info)
	{
		var appDir = Environment.GetEnvironmentVariable("APPDIR");
		info.Environment.Remove("LD_PRELOAD");
		if (info.Environment.TryGetValue("LD_LIBRARY_PATH", out var paths) && paths is not null)
		{
			var kept = paths.Split(':', StringSplitOptions.RemoveEmptyEntries)
				.Where(path => !path.Contains("/.mount_", StringComparison.Ordinal)
					&& (string.IsNullOrEmpty(appDir) || !path.StartsWith(appDir, StringComparison.Ordinal)))
				.ToArray();
			if (kept.Length == 0)
			{
				info.Environment.Remove("LD_LIBRARY_PATH");
			}
			else
			{
				info.Environment["LD_LIBRARY_PATH"] = string.Join(':', kept);
			}
		}
	}

	/// <summary>The playback devices on this computer, as (name, description) pairs.</summary>
	public static IReadOnlyList<(string Name, string Description)> Devices()
	{
		var (ok, text) = Run("pactl", "list", "sinks");
		var devices = new List<(string, string)>();
		if (!ok)
		{
			return devices;
		}

		string? name = null;
		foreach (var line in text.Split('\n').Select(line => line.Trim()))
		{
			if (line.StartsWith("Name: ", StringComparison.Ordinal))
			{
				name = line[6..];
			}
			else if (name is not null && line.StartsWith("Description: ", StringComparison.Ordinal))
			{
				if (name != VirtualSink)
				{
					devices.Add((name, line[13..]));
				}

				name = null;
			}
		}

		return devices;
	}

	/// <summary>The inputs of running applications, in stereo pairs, as (value, label) pairs.</summary>
	public static IReadOnlyList<(string Value, string Label)> AppInputs()
	{
		var (ok, text) = Run("pw-link", "-i");
		return ok ? Pair(text.Split('\n'), Devices().Select(device => device.Name)) : [];
	}

	/// <summary>Groups "application:port" lines into pairs, leaving out hardware, MIDI and playback devices.</summary>
	public static IReadOnlyList<(string Value, string Label)> Pair(IEnumerable<string> lines, IEnumerable<string> devices)
	{
		var skip = devices.Append(VirtualSink).ToHashSet(StringComparer.Ordinal);
		return lines
			.Select(line => line.Trim().Split(':', 2))
			.Where(parts => parts is [var node, var port]
				&& !skip.Contains(node)
				&& !node.StartsWith("alsa_", StringComparison.Ordinal)
				&& !node.StartsWith("bluez", StringComparison.Ordinal)
				&& !node.Contains("midi", StringComparison.OrdinalIgnoreCase)
				&& !port.Contains("midi", StringComparison.OrdinalIgnoreCase))
			.GroupBy(parts => parts[0], parts => parts[1], StringComparer.Ordinal)
			.OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase)
			.SelectMany(group => group
				.OrderBy(TrailingNumber)
				.Chunk(2)
				.Select(pair => (
					$"{PortsPrefix}{group.Key}:{pair[0]}|{group.Key}:{pair[^1]}",
					$"{group.Key}: {string.Join(" + ", pair)}")))
			.ToList();
	}

	private static int TrailingNumber(string port)
	{
		var start = port.Length;
		while (start > 0 && char.IsAsciiDigit(port[start - 1]))
		{
			start--;
		}

		return int.TryParse(port.AsSpan(start), out var number) ? number : 0;
	}

	/// <summary>Points a player at the chosen output. Anything that cannot be reached plays on the default.</summary>
	public static void Route(ProcessStartInfo info, string output, ILogger logger)
	{
		string? sink = output switch
		{
			Default => null,
			_ when output.StartsWith(PortsPrefix, StringComparison.Ordinal) =>
				Connect(output[PortsPrefix.Length..].Split('|'), logger) ? VirtualSink : null,
			_ => output,
		};

		if (sink is null)
		{
			return;
		}

		// The player's PipeWire driver honours a target node. Its PulseAudio driver names the default
		// device itself, so PULSE_SINK is ignored there.
		info.Environment["SDL_AUDIODRIVER"] = "pipewire";
		info.Environment["SDL_AUDIO_DRIVER"] = "pipewire";
		info.Environment["PIPEWIRE_NODE"] = sink;
	}

	private static bool Connect(string[] inputs, ILogger logger)
	{
		if (inputs is not [var left, var right])
		{
			logger.Warning("The saved output is not a pair of inputs, playing on the default device.");
			return false;
		}

		var (listed, sinks) = Run("pactl", "list", "short", "sinks");
		if (!listed || !sinks.Split('\n').Any(line => line.Split('\t') is [_, VirtualSink, ..]))
		{
			var (made, error) = Run("pactl", "load-module", "module-null-sink", $"sink_name={VirtualSink}",
				"sink_properties=device.description=SoundDropper");
			if (!made)
			{
				logger.Warning("Could not create the SoundDropper device: {Error}", error);
				return false;
			}
		}

		(string From, string To)[] wanted = [($"{VirtualSink}:monitor_FL", left), ($"{VirtualSink}:monitor_FR", right)];
		Disconnect(wanted);
		foreach (var (from, to) in wanted)
		{
			var (linked, error) = (false, "");
			for (var attempt = 0; attempt < 5 && !linked; attempt++)
			{
				(linked, error) = Run("pw-link", from, to);
				linked |= error.Contains("File exists", StringComparison.Ordinal);
				if (!linked)
				{
					Thread.Sleep(60);
				}
			}

			if (!linked)
			{
				logger.Warning("The input {Port} is not available, playing on the default device: {Error}", to, error.Trim());
				return false;
			}
		}

		return true;
	}

	/// <summary>Removes links left from an earlier choice, so sound only reaches the chosen inputs.</summary>
	private static void Disconnect((string From, string To)[] wanted)
	{
		var (ok, text) = Run("pw-link", "-l");
		if (!ok)
		{
			return;
		}

		var source = "";
		foreach (var line in text.Split('\n'))
		{
			if (!line.StartsWith(' '))
			{
				source = line.Trim();
			}
			else if (source.StartsWith($"{VirtualSink}:monitor_", StringComparison.Ordinal)
				&& line.Trim().StartsWith("|->", StringComparison.Ordinal))
			{
				var target = line.Trim()[3..].Trim();
				if (!wanted.Contains((source, target)))
				{
					Run("pw-link", "-d", source, target);
				}
			}
		}
	}

	private static (bool Ok, string Text) Run(string program, params string[] arguments)
	{
		var info = new ProcessStartInfo(program)
		{
			UseShellExecute = false,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
		};
		foreach (var argument in arguments)
		{
			info.ArgumentList.Add(argument);
		}

		info.Environment["LC_ALL"] = "C";
		CleanEnvironment(info);
		try
		{
			using var process = Process.Start(info)!;
			var output = process.StandardOutput.ReadToEndAsync();
			var error = process.StandardError.ReadToEndAsync();
			if (!process.WaitForExit(3000))
			{
				process.Kill();
				return (false, "timed out");
			}

			return process.ExitCode == 0 ? (true, output.Result) : (false, error.Result);
		}
		catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
		{
			return (false, ex.Message);
		}
	}
}
